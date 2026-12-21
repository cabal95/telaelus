using System.Linq;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Target practice: a Patrol spawned ahead of the player that flies a box (straight 10 s, a 90°
/// turn, and on round) at a share of its top speed, and never fights.
/// </summary>
public class TargetPracticeTests
{
    private static readonly Vector3 North = Vector3.Forward;

    private static StarSystem PlayerInOpenSpace()
    {
        var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        system.MoveShip(Duel.Open, Duel.Facing(North), Vector3.Zero);
        return system;
    }

    private static void Run(StarSystem system, float seconds, System.Action? eachTick = null)
    {
        int ticks = (int)Mathf.Round(seconds / Duel.Tick);
        for (int i = 0; i < ticks; i++)
        {
            system.Intent = new ShipIntent();
            system.Step(Duel.Tick);
            eachTick?.Invoke();
        }
    }

    [Fact]
    public void ItSpawnsAhead_AtItsSpeedShare_ScaledAndDeep()
    {
        using StarSystem system = PlayerInOpenSpace();

        AiShip ai = system.SpawnPracticeTarget(3f, 1_000f, 0.5f)!;

        Ship body = ai.Ship!;
        Assert.Equal(1_000.0, SpacePos.Distance(body.Position, Duel.Open), 1.0);
        Assert.True((body.Position - Duel.Open).Normalized().Dot(North) > 0.999f, "not ahead of the player");
        Assert.Equal(200f, body.Velocity.Length(), 1f);
        Assert.Equal(ShipDef.Patrol.HalfExtents * 3f, ai.Def.HalfExtents);
        Assert.Equal(3f, ai.Def.ModelScale);
        Assert.Equal(TargetPractice.PracticeHull, ai.Hull);
        Assert.Equal(1f, ShipDef.Patrol.ModelScale);
    }

    [Fact]
    public void ItFliesStraight_ThenTurnsAQuarter_AndClosesItsBox()
    {
        using StarSystem system = PlayerInOpenSpace();
        AiShip ai = system.SpawnPracticeTarget(1f, 1_000f, 0.5f)!;
        SpacePos start = ai.Ship!.Position;

        Run(system, 9f);
        Vector3 firstLeg = ai.Ship!.Velocity.Normalized();
        Assert.True(firstLeg.Dot(North) > 0.99f, $"the first leg wandered: {firstLeg}");

        Run(system, 8f);
        Vector3 secondLeg = ai.Ship!.Velocity.Normalized();
        Assert.True(Mathf.Abs(secondLeg.Dot(North)) < 0.1f, $"no quarter turn after the first leg: {secondLeg}");
        Assert.Equal(200f, ai.Ship!.Velocity.Length(), 20f);

        // Four legs from the spawn, it is back near where it began (the turns round the corners).
        Run(system, 40f - 17f);
        double fromStart = SpacePos.Distance(ai.Ship!.Position, start);
        Assert.True(fromStart < 600.0, $"{fromStart:F0} m from where its box began (a side is 2 km)");
    }

    [Fact]
    public void Hit_ItNeitherFiresNorFights()
    {
        using StarSystem system = PlayerInOpenSpace();
        AiShip ai = system.SpawnPracticeTarget(1f, 300f, 0.3f)!;
        Vector3 heading = ai.Practice!.Heading;

        system.Provoke(ai, Blackboard.PlayerTarget);
        int fired = 0;
        Run(system, 5f, () => fired += system.Bolts.Count(b => b.Owner != Blackboard.PlayerTarget));

        Assert.Equal(0, fired);
        Assert.Equal(heading, ai.Practice!.Heading);
        Assert.True(ai.Ship!.Velocity.Normalized().Dot(heading) > 0.99f, "it left its leg");
    }

    [Fact]
    public void TheSpeedShare_IsSetOnEveryPracticeTarget()
    {
        using StarSystem system = PlayerInOpenSpace();
        AiShip first = system.SpawnPracticeTarget(1f, 1_000f, 0.5f)!;
        AiShip second = system.SpawnPracticeTarget(2f, 1_500f, 0.5f)!;

        Assert.Equal(2, system.SetPracticeSpeed(0.2f));
        Run(system, 8f);

        Assert.Equal(0.2f, first.Practice!.SpeedShare);
        Assert.Equal(80f, first.Ship!.Velocity.Length(), 8f);
        Assert.Equal(80f, second.Ship!.Velocity.Length(), 8f);
    }

    [Fact]
    public void WithTheShipNotInSpace_NothingSpawns()
    {
        using var system = new StarSystem(7);

        Assert.Null(system.SpawnPracticeTarget(1f, 1_000f, 0.5f));
    }
}
