using Godot;

namespace Telaelus.Sim.Space.Ai;

/// <summary>
/// Who has the advantage in a fight. Space has no up, so every test is an angle between two
/// directions in 3D, and every "within N degrees" is a cone: a dive from above, a climb from below,
/// and a run from the side are judged alike. See "The geometry of a fight" in docs/blueprints/space.md.
/// </summary>
public static class FightGeometry
{
    /// <summary>A threat this near (m), its nose on me, makes me Defensive.</summary>
    public const float DefensiveRange = 2_000f;

    /// <summary>Defensive is left past this range (m).</summary>
    public const float DefensiveLeaveRange = 2_500f;

    /// <summary>Its nose within this of me (degrees) makes me Defensive ...</summary>
    public const float ThreatNoseEnter = 30f;

    /// <summary>... and past this I am no longer.</summary>
    public const float ThreatNoseLeave = 45f;

    /// <summary>Defensive needs my nose not within this of it; Offensive needs it within.</summary>
    public const float MyNoseEnter = 60f;

    /// <summary>Defensive is left once my nose comes within this of it.</summary>
    public const float MyNoseDefensiveLeave = 45f;

    /// <summary>Offensive is left once my nose is past this off it.</summary>
    public const float MyNoseOffensiveLeave = 80f;

    /// <summary>Offensive needs me within this of its tail ...</summary>
    public const float TailEnter = 90f;

    /// <summary>... and is left past this.</summary>
    public const float TailLeave = 100f;

    /// <summary>A situation, once entered, holds at least this long (s).</summary>
    public const double CommitSeconds = 2.0;

    /// <summary>The three angles between two ships, in degrees, and their distance.</summary>
    public readonly record struct Angles(float ItsNoseOnMe, float MyNoseOnIt, float OffItsTail, float Distance);

    /// <summary>The angles between me and a target, from positions and noses.</summary>
    public static Angles Measure(SpacePos me, Vector3 myNose, SpacePos it, Vector3 itsNose)
    {
        Vector3 toMe = me - it;
        float distance = toMe.Length();
        Vector3 line = distance > 1e-3f ? toMe / distance : Vector3.Forward;
        return new Angles(
            Mathf.RadToDeg(itsNose.AngleTo(line)),
            Mathf.RadToDeg(myNose.AngleTo(-line)),
            Mathf.RadToDeg((-itsNose).AngleTo(line)),
            distance);
    }

    /// <summary>The situation these angles put me in from scratch: Defensive first, then Offensive, else Neutral.</summary>
    public static Situation Enter(Angles a)
    {
        if (a.Distance < DefensiveRange && a.ItsNoseOnMe < ThreatNoseEnter && a.MyNoseOnIt > MyNoseEnter)
        {
            return Situation.Defensive;
        }
        if (a.MyNoseOnIt < MyNoseEnter && a.OffItsTail < TailEnter)
        {
            return Situation.Offensive;
        }
        return Situation.Neutral;
    }

    /// <summary>
    /// The situation after this look, with hysteresis: one entered less than
    /// <see cref="CommitSeconds"/> ago holds; Defensive holds until its nose is past 45°, it is past
    /// 2.5 km, or my nose comes within 45° of it; Offensive holds until my nose is past 80° or I am
    /// past 100° off its tail, unless I become Defensive; otherwise the situation is chosen afresh.
    /// </summary>
    public static Situation Next(Situation current, double since, double now, Angles a, double commitSeconds = CommitSeconds)
    {
        if (now - since < commitSeconds)
        {
            return current;
        }
        switch (current)
        {
            case Situation.Defensive:
                if (a.ItsNoseOnMe < ThreatNoseLeave && a.Distance < DefensiveLeaveRange && a.MyNoseOnIt > MyNoseDefensiveLeave)
                {
                    return Situation.Defensive;
                }
                break;
            case Situation.Offensive:
                Situation fresh = Enter(a);
                if (fresh == Situation.Defensive)
                {
                    return fresh;
                }
                if (a.MyNoseOnIt < MyNoseOffensiveLeave && a.OffItsTail < TailLeave)
                {
                    return Situation.Offensive;
                }
                return fresh;
        }
        return Enter(a);
    }

    /// <summary>
    /// The break direction from a line of sight (unit, from the threat to me) and my velocity: square
    /// to the line, the one nearest my velocity, so the break needs the least turning. Null when the
    /// velocity runs (nearly) along the line, where no square direction is nearest.
    /// </summary>
    public static Vector3? BreakDirection(Vector3 lineOfSight, Vector3 velocity)
    {
        Vector3 across = velocity - lineOfSight * velocity.Dot(lineOfSight);
        float speed = velocity.Length();
        if (across.Length() < 0.2f * Mathf.Max(speed, 1f))
        {
            return null;
        }
        return across.Normalized();
    }

    /// <summary>A direction square to a line, from a random direction (falling back to another axis when they nearly match).</summary>
    public static Vector3 Square(Vector3 line, Vector3 random)
    {
        Vector3 across = random - line * random.Dot(line);
        if (across.LengthSquared() < 1e-4f)
        {
            Vector3 axis = Mathf.Abs(line.Y) < 0.9f ? Vector3.Up : Vector3.Right;
            across = axis - line * axis.Dot(line);
        }
        return across.Normalized();
    }
}
