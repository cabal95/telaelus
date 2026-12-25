using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>Patrols: generated from the seed, on rails far away, woken near the player, grudges, the AI's cost, and saves.</summary>
public class PatrolTests
{
    private const float Tick = Duel.Tick;

    private static void Step(StarSystem system, float seconds, Action? eachTick = null)
    {
        for (int i = 0; i < (int)MathF.Round(seconds / Tick); i++)
        {
            system.Step(Tick);
            eachTick?.Invoke();
        }
    }

    /// <summary>A system with the player's ship (at rest) some way from Field A's patrol's leader, straight up the field's up.</summary>
    private static StarSystem NearFieldA(float distance, out Patrol patrol)
    {
        var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        patrol = system.Patrols[0];
        SpacePos leader = patrol.Route.Station(0, system.Time).Position;
        system.MoveShip(leader + patrol.Route.Up * distance, Quaternion.Identity, Vector3.Zero);
        return system;
    }

    // ---- Patrols in the system ---------------------------------------------

    [Fact]
    public void EveryField_HasOnePatrol_OfOneToThreeShips_FieldAOne_TheSameForASeed()
    {
        var counts = new HashSet<int>();
        for (int seed = 1; seed <= 40; seed++)
        {
            using var system = new StarSystem(seed);
            using var again = new StarSystem(seed);
            Assert.Equal(system.Layout.Fields.Count, system.Patrols.Count);
            for (int i = 0; i < system.Patrols.Count; i++)
            {
                Patrol patrol = system.Patrols[i];
                Assert.Equal(i, patrol.Field);
                Assert.InRange(patrol.Ships.Count, 1, i == 0 ? 1 : 3);
                Assert.False(patrol.Awake);
                counts.Add(patrol.Ships.Count);
                Assert.Equal(patrol.Ships.Count, again.Patrols[i].Ships.Count);
                Assert.Equal(patrol.Route.Waypoints, again.Patrols[i].Route.Waypoints);
                Assert.Equal(patrol.Route.Phase, again.Patrols[i].Route.Phase);
            }
        }
        Assert.Equal(new[] { 1, 2, 3 }, counts.OrderBy(c => c));
    }

    [Fact]
    public void ARoute_LoopsRoundItsFieldOutsideTheRocks()
    {
        using var system = new StarSystem(7);
        foreach (Patrol patrol in system.Patrols)
        {
            AsteroidField field = system.Layout.Fields[patrol.Field];
            Quaternion inverse = field.Rotation.Inverse();
            for (double d = 0; d < patrol.Route.Length; d += 100)
            {
                Vector3 local = inverse * (patrol.Route.At(d).Position - field.Center);
                bool insideBox = MathF.Abs(local.X) < SystemGenerator.FieldSize.X / 2f
                    && MathF.Abs(local.Y) < SystemGenerator.FieldSize.Y / 2f
                    && MathF.Abs(local.Z) < SystemGenerator.FieldSize.Z / 2f;
                Assert.False(insideBox, $"patrol {patrol.Index} enters its field's box {d:F0} m along");
            }
        }
    }

    // ---- Rails -------------------------------------------------------------

    [Fact]
    public void OnRails_APatrolIsAFormulaOfTime()
    {
        using var system = new StarSystem(7);
        PatrolRoute route = system.Patrols[0].Route;
        double lap = route.Length / route.Speed;

        Assert.Equal(route.DistanceAt(12.0), route.DistanceAt(12.0 + lap), 1e-6);
        Assert.Equal(route.Speed * 10.0, (route.DistanceAt(20.0) - route.DistanceAt(10.0) + route.Length) % route.Length, 1e-6);
        // Along the curve, ten seconds covers about ten seconds of flight.
        double moved = SpacePos.Distance(route.Station(0, 10.0).Position, route.Station(0, 10.5).Position);
        Assert.InRange(moved, route.Speed * 0.5 * 0.95, route.Speed * 0.5 * 1.001);
    }

    [Fact]
    public void APatrol_WakesWithin20km_AtItsPlace_AndSleepsPast30km()
    {
        using StarSystem system = NearFieldA(21_000f, out Patrol patrol);
        // The player rests 21 km straight up from where the leader is now; the leader moves on, so
        // put the player there again each check.
        system.Step(Tick);
        Assert.False(patrol.Awake);

        SpacePos leader = patrol.Route.Station(0, system.Time).Position;
        system.MoveShip(leader + patrol.Route.Up * 19_000f, Quaternion.Identity, Vector3.Zero);
        system.Step(Tick);
        Assert.True(patrol.Awake);
        (SpacePos at, Vector3 velocity, _) = patrol.Route.Station(0, system.Time);
        Ship ship = patrol.Ships[0].Ship!;
        Assert.True(SpacePos.Distance(ship.Position, at) < 20.0, $"woke {SpacePos.Distance(ship.Position, at):F1} m from its place");
        Assert.True((ship.Velocity - velocity).Length() < 10f);
        Assert.Equal(GoalKind.Follow, patrol.Ships[0].Board.Goal);

        // Flying its loop, it keeps its place.
        Step(system, 20f);
        Assert.True(AiPilot.DistanceFromStation(patrol.Ships[0]) < 50f, $"{AiPilot.DistanceFromStation(patrol.Ships[0]):F0} m off its place");
        Assert.Equal("FollowRoute", patrol.Ships[0].Board.Branch);

        system.MoveShip(ship.Position + patrol.Route.Up * 31_000f, Quaternion.Identity, Vector3.Zero);
        system.Step(Tick);
        Assert.False(patrol.Awake);
        Assert.All(patrol.Ships, ai => Assert.Null(ai.Ship));
    }

    [Fact]
    public void NoPatrolWakes_WhileThePlayerCruises()
    {
        using StarSystem near = NearFieldA(10_000f, out _);
        SpaceSaveData data = near.Save();
        data.Cruise = new CruiseSaveData
        {
            State = CruiseState.Cruising,
            Heading = new[] { 0f, 1f, 0f }
        };

        using StarSystem cruising = StarSystem.FromSave(data);
        cruising.Step(Tick);
        Assert.False(cruising.Patrols[0].Awake);

        near.Step(Tick);
        Assert.True(near.Patrols[0].Awake);
    }

    [Fact]
    public void AwayTime_MovesAPatrolAlongItsLoop()
    {
        using Session session = StartTestHelpers.NewInSpace(5);
        session.Step(Session.TickSeconds);
        double before = session.System.Time;
        session.AdvanceClock(100.0);
        session.Step(Session.TickSeconds);

        Assert.Equal(session.Ticks * Session.TickSeconds, session.System.Time, 1e-6);
        Assert.Equal(100.0 + Session.TickSeconds, session.System.Time - before, 1e-6);
    }

    [Fact]
    public void Landing_PutsEveryPatrolBackOnRails()
    {
        using StarSystem system = NearFieldA(2_000f, out Patrol patrol);
        system.Step(Tick);
        Assert.True(patrol.Awake);

        system.RemoveShip();
        Assert.False(patrol.Awake);
    }

    // ---- Grudges -----------------------------------------------------------

    [Fact]
    public void ARam_MakesTheUnarmedPatrolFlee_ThenReturn_AndTheGrudgeEnds()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Unarmed, at, Quaternion.Identity, Vector3.Zero,
            at + new Vector3(0f, 0f, 30f), Quaternion.Identity, Vector3.Forward * 30f, ships: 3, routeSpeed: 0f);
        duel.Run(1.5f);
        Assert.All(duel.Patrol.Ships, ai => Assert.True(ai.Board.HasGrudge(duel.System.Time), $"ship {ai.Slot} has no grudge"));
        Assert.All(duel.Patrol.Ships, ai => Assert.Equal(Blackboard.PlayerTarget, ai.Board.Target));

        // The player stops; every ship runs until it is past sensor range.
        duel.PlayerSpeed = 0f;
        duel.Run(0.5f);
        Assert.All(duel.Patrol.Ships, ai => Assert.Equal("Grudge/Respond/Flee", ai.Board.Branch));
        duel.Run(30f);
        Assert.All(duel.Patrol.Ships, ai =>
            Assert.True(SpacePos.Distance(ai.Ship!.Position, duel.Player.Position) > AiSenses.SensorRange - 300f));

        // The player leaves; out of its range, they go back to their places, grudge or not.
        duel.System.MoveShip(at + new Vector3(0f, 10_000f, 0f), Quaternion.Identity, Vector3.Zero);
        duel.Run(60f);
        Assert.All(duel.Patrol.Ships, ai => Assert.True(AiPilot.DistanceFromStation(ai) < 100f, $"ship {ai.Slot} is {AiPilot.DistanceFromStation(ai):F0} m off"));

        duel.Run(20f);
        Assert.All(duel.Patrol.Ships, ai => Assert.False(ai.Board.HasGrudge(duel.System.Time)));
    }

    [Fact]
    public void ADockingSpeedBump_IsNoAttack()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Unarmed, at, Quaternion.Identity, Vector3.Zero,
            at + new Vector3(0f, 0f, 12f), Quaternion.Identity, Vector3.Forward * 5f, routeSpeed: 0f);
        duel.Run(3f);

        Assert.True(duel.Ai.Collisions > 0, "never touched");
        Assert.False(duel.Ai.Board.HasGrudge(duel.System.Time));
    }

    // ---- What the AI costs -------------------------------------------------

    /// <summary>A 60 s fight against a weaving player, then a separate 60 s patrol, with a patrol of three; returns every tree tick's stats.</summary>
    private static (TreeWindow Fight, TreeWindow Patrol, string Trail) Workload(ShipDef def, bool timing)
    {
        SpacePos at = Duel.Open;
        var trail = new System.Text.StringBuilder();
        TreeWindow fight;
        using (var duel = new Duel(def, at, Duel.Facing(Vector3.Forward), Vector3.Forward * 250f,
            at + new Vector3(0f, 300f, 1_500f), Duel.Facing(Vector3.Forward), Vector3.Forward * 280f, ships: 3))
        {
            duel.System.AiStats.Timing = timing;
            duel.Provoke();
            int tick = 0;
            duel.Run(60f, () =>
            {
                tick++;
                float t = tick * Tick;
                duel.PlayerTurn = new Vector3(0.5f * MathF.Sin(t * 0.7f), 0.6f * MathF.Cos(t * 0.45f), 0f);
                if (tick % 30 == 0)
                {
                    foreach (AiShip ai in duel.Patrol.Ships)
                    {
                        trail.Append(ai.Ship!.Position).Append(';');
                    }
                }
            });
            fight = duel.System.AiStats.Totals.Single();
        }
        TreeWindow patrol;
        using (var duel = new Duel(def, at, Duel.Facing(Vector3.Forward), Vector3.Forward * 200f,
            at + new Vector3(0f, 5_000f, 0f), Quaternion.Identity, Vector3.Zero, ships: 3))
        {
            duel.System.AiStats.Timing = timing;
            duel.Run(60f);
            patrol = duel.System.AiStats.Totals.Single();
        }
        return (fight, patrol, trail.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePatrolTree_StaysWithinItsNodeBudget(bool armed)
    {
        (TreeWindow fight, TreeWindow patrol, _) = Workload(armed ? Duel.Armed : Duel.Unarmed, timing: false);

        double average = (fight.NodeVisits + patrol.NodeVisits) / (double)(fight.Ticks + patrol.Ticks);
        Assert.True(average <= 12.0, $"{average:F2} nodes a tree tick on average");
        Assert.True(Math.Max(fight.MaxNodes, patrol.MaxNodes) <= 25, $"{Math.Max(fight.MaxNodes, patrol.MaxNodes)} nodes in one tree tick");
        // Three ships, ten tree ticks a second, 60 s each.
        Assert.InRange(fight.Ticks, 1_790, 1_810);
    }

    [Fact]
    public void NodeCounts_AreTheSameEveryRun_AndTimingChangesNothing()
    {
        (TreeWindow fight, TreeWindow patrol, string trail) = Workload(Duel.Armed, timing: false);
        (TreeWindow fight2, TreeWindow patrol2, string trail2) = Workload(Duel.Armed, timing: false);
        (_, _, string timedTrail) = Workload(Duel.Armed, timing: true);

        Assert.Equal(fight, fight2);
        Assert.Equal(patrol, patrol2);
        Assert.Equal(trail, trail2);
        Assert.Equal(trail, timedTrail);
    }

    [Fact]
    public void Timing_FillsTheLastSecond_WhenOn()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(Vector3.Forward), Vector3.Forward * 250f,
            at + new Vector3(0f, 0f, 800f), Duel.Facing(Vector3.Forward), Vector3.Forward * 280f, ships: 2);
        duel.System.AiStats.Timing = true;
        duel.Provoke();
        duel.Run(2f);

        AiWindow window = duel.System.AiStats.LastSecond!;
        Assert.Equal(2, window.Awake);
        Assert.Equal(AiStats.WindowTicks, window.SimTicks);
        Assert.Equal(20, window.Trees.Single().Ticks);
        Assert.True(window.AverageMicros[(int)AiLayer.Pilot] > 0);
        Assert.True(window.AverageMicros[(int)AiLayer.Tree] > 0);
        Assert.True(window.MaxTickMicros >= window.TotalMicros);
    }

    // ---- Saves -------------------------------------------------------------

    [Fact]
    public void ASave_KeepsAwakePatrolsAndTheirBlackboards_AndTheFightContinues()
    {
        using StarSystem system = NearFieldA(2_000f, out Patrol patrol);
        system.Step(Tick);
        Assert.True(patrol.Awake);
        system.Provoke(patrol.Ships[0], Blackboard.PlayerTarget);
        Step(system, 3f);

        string json = JsonSerializer.Serialize(system.Save());
        using StarSystem loaded = StarSystem.FromSave(JsonSerializer.Deserialize<SpaceSaveData>(json)!);

        Patrol again = loaded.Patrols[0];
        Assert.True(again.Awake);
        Assert.Equal(system.Time, loaded.Time);
        for (int i = 0; i < patrol.Ships.Count; i++)
        {
            Blackboard a = patrol.Ships[i].Board;
            Blackboard b = again.Ships[i].Board;
            Assert.Equal(a.Target, b.Target);
            Assert.Equal(a.GrudgeUntil, b.GrudgeUntil);
            Assert.Equal(a.Situation, b.Situation);
            Assert.Equal(a.Random.State, b.Random.State);
            Assert.Equal(a.Goal, b.Goal);
            Assert.Equal(patrol.Ships[i].Ship!.Position, again.Ships[i].Ship!.Position);
        }

        Step(system, 2f);
        Step(loaded, 2f);
        for (int i = 0; i < patrol.Ships.Count; i++)
        {
            double apart = SpacePos.Distance(patrol.Ships[i].Ship!.Position, again.Ships[i].Ship!.Position);
            Assert.True(apart < 1.0, $"ship {i} is {apart:F2} m from where the unsaved game has it");
            Assert.Equal(patrol.Ships[i].Board.Branch, again.Ships[i].Board.Branch);
        }
    }

    [Fact]
    public void AnOlderSave_LoadsWithEveryPatrolOnRails()
    {
        using StarSystem system = NearFieldA(2_000f, out _);
        system.Step(Tick);
        SpaceSaveData data = system.Save();
        data.Patrols = null;
        data.Clock = null;

        using StarSystem loaded = StarSystem.FromSave(data);

        Assert.Equal(0.0, loaded.Time);
        Assert.All(loaded.Patrols, p => Assert.False(p.Awake));
        Assert.All(loaded.AiShips, ai => Assert.False(ai.Board.HasGrudge(0.0)));
    }

    [Fact]
    public void TheTuningFields_AreSaved_AndASaveWithoutThemLoads()
    {
        using StarSystem system = NearFieldA(2_000f, out Patrol patrol);
        system.Step(Tick);
        system.Provoke(patrol.Ships[0], Blackboard.PlayerTarget);
        Step(system, 1f);
        Blackboard board = patrol.Ships[0].Board;
        board.HardBreakUntil = system.Time + 1.0;
        board.HardBreakReady = system.Time + 5.0;
        board.ExtendHeading = new Vector3(0f, 0.6f, -0.8f);

        string json = JsonSerializer.Serialize(system.Save());
        using StarSystem loaded = StarSystem.FromSave(JsonSerializer.Deserialize<SpaceSaveData>(json)!);
        Blackboard again = loaded.Patrols[0].Ships[0].Board;
        Assert.Equal(board.HardBreakUntil, again.HardBreakUntil);
        Assert.Equal(board.HardBreakReady, again.HardBreakReady);
        Assert.Equal(board.ExtendHeading, again.ExtendHeading);
        Assert.Equal(board.LastAim, again.LastAim);
        Assert.Equal(board.TrackedTarget, again.TrackedTarget);
        Assert.Equal(board.TargetAccel, again.TargetAccel);

        // A save from before Dogfight Tuning has none of them: no hard break, no extension, and
        // the gunner's track starts again.
        JsonNode root = JsonNode.Parse(json)!;
        foreach (JsonNode? saved in root["Patrols"]!.AsArray())
        {
            foreach (JsonNode? ship in saved!["Ships"]!.AsArray())
            {
                JsonObject o = ship!.AsObject();
                foreach (string name in new[] { "HardBreakUntil", "HardBreakReady", "ExtendHeading", "TrackedTarget", "TargetVelocity", "TargetAccel", "LastAim", "PreviousRotation" })
                {
                    Assert.True(o.Remove(name), $"no {name} in the save");
                }
            }
        }
        using StarSystem older = StarSystem.FromSave(JsonSerializer.Deserialize<SpaceSaveData>(root.ToJsonString())!);
        Blackboard old = older.Patrols[0].Ships[0].Board;
        Assert.Equal(double.NegativeInfinity, old.HardBreakUntil);
        Assert.Equal(Vector3.Zero, old.ExtendHeading);
        Assert.Equal(Blackboard.NoTarget, old.TrackedTarget);
        Step(older, 1f);
        Assert.True(older.Patrols[0].Awake);
    }
}
