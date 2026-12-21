using System.Linq;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Dogfight Tuning: the pilot turns at a share of its rate, breaks hard only when a nose is on it
/// in gun range, extends between breaks, and the player can match a ship's speed.
/// </summary>
public class DogfightTuningTests
{
    private static readonly Vector3 North = Vector3.Forward;

    /// <summary>A little over the cap, for the angular thrust settling onto it.</summary>
    private const float SpinSlack = 1.03f;


    [Fact]
    public void Attacking_ItsSpin_StaysWithinItsTurnEffort()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at + -North * 400f, Duel.Facing(North), North * 200f,
            at, Duel.Facing(North), North * 200f);
        duel.PlayerTurn = new Vector3(0f, 0.3f, 0f);
        duel.Provoke();

        float cap = Duel.Armed.TurnRate * duel.Ai.Settings.TurnEffort * SpinSlack;
        float most = 0f;
        duel.Run(15f, () =>
        {
            if (duel.Ai.Board.Situation != Situation.Turning && duel.System.Time >= duel.Ai.Board.HardBreakUntil)
            {
                most = Mathf.Max(most, duel.AiBody.Spin.Length());
            }
        });
        Assert.True(most > 0.1f, "the patrol never turned");
        Assert.True(most <= cap, $"spin {most:F2} rad/s over the cap {cap:F2}");
    }

    [Fact]
    public void ANoseOnItInRange_StartsAHardBreak_AtTheFullRate_ThatEndsAndCoolsDown()
    {
        // The player 600 m behind the patrol, nose on it.
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), North * 300f,
            at + -North * 600f, Duel.Facing(North), North * 300f);
        duel.Provoke();

        var starts = new System.Collections.Generic.List<(double At, double Until)>();
        double lastUntil = double.NegativeInfinity;
        float most = 0f;
        duel.Run(12f, () =>
        {
            Blackboard board = duel.Ai.Board;
            if (board.HardBreakUntil != lastUntil)
            {
                starts.Add((duel.System.Time, board.HardBreakUntil));
                lastUntil = board.HardBreakUntil;
            }
            if (duel.System.Time < board.HardBreakUntil)
            {
                most = Mathf.Max(most, duel.AiBody.Spin.Length());
            }
        });
        Assert.NotEmpty(starts);
        Assert.True(most > Duel.Armed.TurnRate * duel.Ai.Settings.TurnEffort * SpinSlack, $"the hard break turned only {most:F2} rad/s");
        foreach ((double start, double until) in starts)
        {
            Assert.True(until - start <= AiPilot.HardBreakSeconds + 0.05, $"a hard break of {until - start:F2} s");
        }
        for (int i = 1; i < starts.Count; i++)
        {
            Assert.True(starts[i].At - starts[i - 1].Until >= AiPilot.HardBreakCooldown - 0.05, "a hard break before the last cooled down");
        }
    }

    [Fact]
    public void ANoseOnItOutOfRange_NeverBreaksHard()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), North * 300f,
            at + -North * 1_600f, Duel.Facing(North), North * 300f);
        duel.Provoke();

        duel.Run(3f, () =>
        {
            if (duel.Angles.Distance >= AiGunner.GunRange)
            {
                Assert.False(duel.System.Time < duel.Ai.Board.HardBreakUntil, $"a hard break at {duel.Angles.Distance:F0} m");
            }
        });
    }

    [Fact]
    public void Evading_ItBreaks_ThenExtendsNearStraight()
    {
        // The arena's chase: a Scout on the Patrol's tail keeps it evading.
        using var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        system.MoveShip(Duel.Open + new Vector3(0f, 40_000f, 0f), Quaternion.Identity, Vector3.Zero);
        ArenaFight fight = Arena.Place(system, ArenaTeams.ChaseTeams, Duel.Open, Arena.FightSeed(1, 1), personality: false);
        AiShip patrol = fight.Sides[0].Ships[0];

        int extending = 0;
        int breaking = 0;
        float widest = 0f;
        for (int i = 0; i < 30 * 20 && patrol.Ship is not null; i++)
        {
            system.Step(Duel.Tick);
            if (patrol.Board.Goal != GoalKind.Evade || patrol.Ship is not Ship ship)
            {
                continue;
            }
            bool hard = system.Time < patrol.Board.HardBreakUntil;
            if (AiPilot.Extending(patrol, system.Time) && !hard && patrol.Board.ExtendHeading != Vector3.Zero)
            {
                extending++;
                widest = Mathf.Max(widest, Mathf.RadToDeg(ship.Velocity.AngleTo(patrol.Board.ExtendHeading)));
            }
            else
            {
                breaking++;
            }
        }
        Assert.True(extending > 60, $"only {extending} ticks extending");
        Assert.True(breaking > 60, $"only {breaking} ticks breaking");
        // The break's swing carries the path about 12° on before it holds.
        Assert.True(widest <= 15f, $"the extension wandered {widest:F1}° off its heading");
    }

    [Fact]
    public void MatchingSpeed_PicksTheShipAhead_WithinReach()
    {
        SpacePos at = Duel.Open;
        using var ahead = new Duel(Duel.Unarmed, at + North * 800f, Duel.Facing(North), North * 220f,
            at, Duel.Facing(North), North * 300f);
        ahead.System.Step(Duel.Tick);
        Assert.Same(ahead.Ai, SpeedMatch.Candidate(ahead.System));

        using var behind = new Duel(Duel.Unarmed, at + -North * 800f, Duel.Facing(North), North * 220f,
            at, Duel.Facing(North), North * 300f);
        behind.System.Step(Duel.Tick);
        Assert.Null(SpeedMatch.Candidate(behind.System));

        using var far = new Duel(Duel.Unarmed, at + North * 3_000f, Duel.Facing(North), North * 220f,
            at, Duel.Facing(North), North * 300f);
        far.System.Step(Duel.Tick);
        Assert.Null(SpeedMatch.Candidate(far.System));
    }

    [Fact]
    public void AMatchSpeed_HoldsTheThrottleAtIt_UntilTheThrottleIsTakenBack()
    {
        using var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        system.MoveShip(Duel.Open, Duel.Facing(North), North * 400f);
        for (int i = 0; i < 90; i++)
        {
            system.Intent = new ShipIntent
            {
                MatchSpeed = 220f
            };
            system.Step(Duel.Tick);
        }
        Assert.Equal(220f, system.Ship!.Throttle, 0.5f);

        // W held takes the throttle back: it climbs past the match.
        for (int i = 0; i < 30; i++)
        {
            system.Intent = new ShipIntent
            {
                MatchSpeed = 220f,
                ThrottleChange = 1f
            };
            system.Step(Duel.Tick);
        }
        Assert.True(system.Ship!.Throttle > 230f, $"throttle {system.Ship.Throttle:F0}");
    }
}
