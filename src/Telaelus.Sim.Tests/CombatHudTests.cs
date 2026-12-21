using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Combat HUD (the sim's part): bolts leave the wingtip guns in turn and converge on the line of
/// the nose at the target's distance, or 600 m with none; the player's target is the AI ship
/// nearest the nose within 30° and laser range, or the one F matches.
/// </summary>
public class CombatHudTests
{
    private static readonly Vector3 North = Vector3.Forward;

    private static StarSystem PlayerAtRest()
    {
        var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        system.MoveShip(Duel.Open, Duel.Facing(North), Vector3.Zero);
        return system;
    }

    /// <summary>Holds the trigger for some ticks; returns the player's bolts fired, oldest first, as each was first seen.</summary>
    private static List<(int Side, SpacePos At, Vector3 Velocity)> Fire(StarSystem system, int ticks, int? focus = null, Vector3? aimFrom = null, Vector3? aimAlong = null)
    {
        var seen = new Dictionary<long, (int, SpacePos, Vector3)>();
        for (int i = 0; i < ticks; i++)
        {
            system.Intent = new ShipIntent
            {
                Fire = true,
                Focus = focus,
                AimFrom = aimFrom,
                AimAlong = aimAlong
            };
            system.Step(Duel.Tick);
            foreach (Bolt bolt in system.Bolts.Where(b => b.Owner == Blackboard.PlayerTarget))
            {
                seen.TryAdd(bolt.Id, (bolt.Side, bolt.PreviousPosition, bolt.Velocity));
            }
        }
        return seen.OrderBy(b => b.Key).Select(b => b.Value).ToList();
    }

    /// <summary>How far ahead of the player (m, along north) a bolt crosses the line of the nose (x = 0).</summary>
    private static float CrossesNoseLine(SpacePos at, Vector3 velocity)
    {
        Vector3 from = at - Duel.Open;
        float t = -from.X / velocity.X;
        return -(from + velocity * t).Z;
    }

    [Fact]
    public void Bolts_LeaveTheWingtips_LeftThenRight_FourASecond()
    {
        using StarSystem system = PlayerAtRest();

        List<(int Side, SpacePos At, Vector3 Velocity)> bolts = Fire(system, 30);

        Assert.Equal(new[] { -1, 1, -1, 1 }, bolts.Select(b => b.Side));
        foreach ((int side, SpacePos at, Vector3 velocity) in bolts)
        {
            // Out at the wing's gun (the bolt has flown one tick on), not from the nose.
            Assert.Equal(side * ShipDef.Scout.GunPoint.X, (at - Duel.Open).X, 0.3f);
            Assert.Equal(Laser.BoltSpeed, velocity.Length(), 1f);
        }
    }

    [Fact]
    public void WithNoTarget_EitherGunsBolt_CrossesTheNoseLine600mAhead()
    {
        using StarSystem system = PlayerAtRest();

        List<(int Side, SpacePos At, Vector3 Velocity)> bolts = Fire(system, 10);

        Assert.Null(system.GunTarget());
        Assert.Equal(2, bolts.Count);
        foreach ((int _, SpacePos at, Vector3 velocity) in bolts)
        {
            Assert.Equal(Laser.DefaultConvergence, CrossesNoseLine(at, velocity), 3f);
        }
    }

    [Fact]
    public void WithATargetAhead_TheBoltsConvergeAtItsDistance_AndHitIt()
    {
        using StarSystem system = PlayerAtRest();
        AiShip target = system.SpawnPracticeTarget(1f, 900f, 0.05f)!;
        system.SetPracticeSpeed(0.0001f);

        Assert.Same(target, system.GunTarget());
        List<(int Side, SpacePos At, Vector3 Velocity)> bolts = Fire(system, 10);
        foreach ((int _, SpacePos at, Vector3 velocity) in bolts)
        {
            Assert.Equal(900f, CrossesNoseLine(at, velocity), 15f);
        }
        float hull = target.Hull;
        Fire(system, 30);
        Assert.True(target.Hull < hull, "the bolts missed the ship they converged on");
    }

    [Fact]
    public void TheTarget_IsTheShipNearestTheNose_Within30Degrees_AndLaserRange()
    {
        using StarSystem system = PlayerAtRest();
        Patrol wide = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + new Vector3(-800f, 0f, -800f), Quaternion.Identity, Vector3.Zero, 0f);
        Assert.Null(system.GunTarget());

        Patrol far = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + North * 3_500f, Quaternion.Identity, Vector3.Zero, 0f);
        Assert.Null(system.GunTarget());

        Patrol off = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + new Vector3(300f, 0f, -1_000f), Quaternion.Identity, Vector3.Zero, 0f);
        Patrol near = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open + new Vector3(60f, 0f, -2_000f), Quaternion.Identity, Vector3.Zero, 0f);
        Assert.Same(near.Ships[0], system.GunTarget());

        // The ship F matches wins, while it is within range, even outside the cone.
        Assert.Same(wide.Ships[0], system.GunTarget(wide.Ships[0].TargetId));
        Assert.Same(near.Ships[0], system.GunTarget(far.Ships[0].TargetId));
        Assert.NotSame(off.Ships[0], system.GunTarget());
    }

    [Fact]
    public void WithAnAimLine_EitherGunsBolt_CrossesThatLine_AtTheConvergenceDistance()
    {
        using StarSystem system = PlayerAtRest();
        // The chase camera's place: 7.2 m above and 35.2 m behind, looking along the nose.
        var from = new Vector3(0f, 7.2f, 35.2f);

        List<(int Side, SpacePos At, Vector3 Velocity)> bolts = Fire(system, 10, aimFrom: from, aimAlong: Vector3.Forward);

        Assert.Equal(2, bolts.Count);
        foreach ((int _, SpacePos at, Vector3 velocity) in bolts)
        {
            // Where the bolt is 600 m ahead of the ship: on the aim line, 7.2 m above the nose line.
            Vector3 start = at - Duel.Open;
            Vector3 there = start + velocity * ((-Laser.DefaultConvergence - start.Z) / velocity.Z);
            Assert.Equal(0f, there.X, 0.2f);
            Assert.Equal(7.2f, there.Y, 0.2f);
        }
    }

    [Fact]
    public void AnAimLineFarOffTheNose_SwingsTheGunsOnlyTenDegrees()
    {
        using StarSystem system = PlayerAtRest();
        Vector3 along = Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(20f));

        List<(int Side, SpacePos At, Vector3 Velocity)> bolts = Fire(system, 10, aimFrom: Vector3.Zero, aimAlong: along);

        Assert.Equal(2, bolts.Count);
        foreach ((int _, SpacePos _, Vector3 velocity) in bolts)
        {
            Assert.Equal(Laser.GunSwing, Mathf.RadToDeg(velocity.AngleTo(North)), 0.2f);
        }
    }

    [Fact]
    public void AnAiShip_FiresFromItsWingtipsInTurn_ConvergingOnItsTarget()
    {
        SpacePos at = Duel.Open;
        // The patrol 500 m behind the player, nose on it, both flying north.
        using var duel = new Duel(Duel.Armed, at + -North * 500f, Duel.Facing(North), North * 60f,
            at, Duel.Facing(North), North * 60f, routeSpeed: 0f);
        duel.Ai.Settings = duel.Ai.Settings with
        {
            AimErrorDegrees = 0f
        };
        duel.Provoke();

        var sides = new List<int>();
        var seen = new HashSet<long>();
        duel.Run(3f, () =>
        {
            foreach (Bolt bolt in duel.System.Bolts.Where(b => b.Owner == duel.Ai.TargetId && seen.Add(b.Id)))
            {
                sides.Add(bolt.Side);
            }
        });

        Assert.True(sides.Count >= 4, $"only {sides.Count} shots");
        for (int i = 1; i < sides.Count; i++)
        {
            Assert.Equal(-sides[i - 1], sides[i]);
        }
        Assert.True(duel.Player.Def.Hull > duel.System.Hull, "its converging bolts never hit");
    }
}
