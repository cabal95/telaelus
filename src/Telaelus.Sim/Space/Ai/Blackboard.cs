using Godot;

namespace Telaelus.Sim.Space.Ai;

/// <summary>Who has the advantage in a fight, as the ship sees it (<see cref="FightGeometry"/>).</summary>
public enum Situation
{
    Neutral,
    Defensive,
    Offensive,

    /// <summary>Offensive but stuck: its nose has not come near the target for a while (a turning fight it cannot win by turning).</summary>
    Turning
}

/// <summary>What the pilot is doing: the goal the tree last set.</summary>
public enum GoalKind
{
    /// <summary>Keep station on the ship's own place in its patrol's loop (patrolling, and rejoining it).</summary>
    Follow,

    /// <summary>Get behind the target and stay there (lag pursuit).</summary>
    Pursue,

    /// <summary>Break across the threat's line of sight, jinking.</summary>
    Evade,

    /// <summary>A neutral start: pass to one side, then turn onto the target's tail.</summary>
    SetUp,

    /// <summary>Full throttle away from the threat.</summary>
    Flee,

    /// <summary>Break a turning fight: tighten the turn at the turn speed, then pull out of its plane.</summary>
    BreakCircle
}

/// <summary>
/// A deterministic random stream (SplitMix64) whose whole state is one number, so a save keeps it
/// and a loaded game draws the same numbers the unsaved one would.
/// </summary>
public struct AiRandom
{
    public AiRandom(ulong state)
    {
        State = state;
    }

    public ulong State;

    public ulong Next()
    {
        unchecked
        {
            State += 0x9E3779B97F4A7C15UL;
            ulong z = State;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>A number from 0 up to (not including) 1.</summary>
    public float NextFloat()
    {
        return (Next() >> 40) / (float)(1UL << 24);
    }

    /// <summary>A number from -1 up to 1.</summary>
    public float NextSigned()
    {
        return NextFloat() * 2f - 1f;
    }

    /// <summary>A whole number from 0 up to (not including) n.</summary>
    public int NextInt(int n)
    {
        return (int)(Next() % (ulong)n);
    }

    /// <summary>A unit direction, evenly spread over the sphere.</summary>
    public Vector3 NextDirection()
    {
        float z = NextSigned();
        float angle = NextFloat() * Mathf.Tau;
        float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(r * Mathf.Cos(angle), r * Mathf.Sin(angle), z);
    }
}

/// <summary>
/// An AI ship's memory: everything its tree's conditions read and its actions write. The tree keeps
/// no state, so this is all a save needs to carry a ship's mind across.
/// </summary>
public sealed class Blackboard
{
    /// <summary>No target.</summary>
    public const int NoTarget = -1;

    /// <summary>The player's ship, as a target id; an AI ship's id is its <see cref="AiShip.Id"/> plus one.</summary>
    public const int PlayerTarget = 0;

    /// <summary>The ship it holds a grudge against (<see cref="NoTarget"/>, <see cref="PlayerTarget"/>, or an AI ship's id plus one).</summary>
    public int Target = NoTarget;

    /// <summary>The system clock (s) the grudge runs out at.</summary>
    public double GrudgeUntil;

    /// <summary>The fight's situation, and the clock (s) it began at.</summary>
    public Situation Situation = Situation.Neutral;

    public double SituationSince;

    /// <summary>The ship's own random stream: jinks, break directions, setup sides, aim error, salvage.</summary>
    public AiRandom Random;

    /// <summary>The pilot's goal, set by the tree.</summary>
    public GoalKind Goal = GoalKind.Follow;

    /// <summary>The jink the pilot adds to its strafe (each axis -1 to 1), and the clock (s) it changes at.</summary>
    public Vector2 Jink;

    public double JinkUntil;

    /// <summary>The direction the ship broke in when the line of sight gave none (kept while evading).</summary>
    public Vector3 BreakDirection;

    /// <summary>The gunner's aim error (radians on two axes square to the lead), and the clock (s) it is drawn again at.</summary>
    public Vector2 AimError;

    public double AimUntil;

    /// <summary>While attacking: the clock (s) the current progress window began, its looks, and those with the nose near the target; and whether it is in a turning fight (Turning).</summary>
    public double NoseWindowStart;

    public int NoseLooks;

    public int NoseOn;

    public bool Stuck;

    /// <summary>Breaking a turning fight: pull out of the circle's plane until this clock (s), to the side drawn as Turning began (1 or -1).</summary>
    public double PullUntil;

    public float PullSign = 1f;

    /// <summary>The clock (s) evading began, the break turn it is on (one every <see cref="AiSettings.BreakSeconds"/>), and that break's direction.</summary>
    public double BreakStarted;

    public int BreakTurn;

    public Vector3 EvadeDirection;

    /// <summary>How near me the threat's nose was as the current break began (degrees): a break reverses only if the nose has followed.</summary>
    public float BreakNose = 180f;

    /// <summary>A hard break at the full turn rate runs until this time; the next may start from <see cref="HardBreakReady"/>.</summary>
    public double HardBreakUntil = double.NegativeInfinity;

    public double HardBreakReady;

    /// <summary>The heading an evading ship holds while it extends between breaks.</summary>
    public Vector3 ExtendHeading;

    /// <summary>The target's velocity as a late pilot sees it (<see cref="AiSettings.ReactionSeconds"/>); not saved.</summary>
    public Vector3 LaggedVelocity;

    /// <summary>The pilot's goal last tick (to see a goal begin).</summary>
    public GoalKind LastGoal = GoalKind.Follow;

    /// <summary>The target's velocity last tick (and which target it was), and its acceleration as seen, smoothed: the lead bends with it.</summary>
    public Vector3 TargetVelocity;

    public int TrackedTarget = NoTarget;

    public Vector3 TargetAccel;

    /// <summary>The direction the pilot aimed at last tick (zero when it was not aiming), so the nose can turn with the aim.</summary>
    public Vector3 LastAim;

    /// <summary>The nose at the gunner's last look, so a nose sweeping through the aim between two ticks still fires.</summary>
    public Vector3 LastForward;

    /// <summary>The path of the branch the tree ran last ("Grudge/Respond/Fight/Attack/Pursue").</summary>
    public string Branch = "";

    /// <summary>Whether it holds a grudge at the given clock.</summary>
    public bool HasGrudge(double now) => Target != NoTarget && now < GrudgeUntil;

    /// <summary>Forgets the grudge and the fight.</summary>
    public void Forgive()
    {
        Target = NoTarget;
        GrudgeUntil = 0;
        Situation = Situation.Neutral;
    }
}
