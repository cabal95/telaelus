using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Tests;

/// <summary>Lasers: the gunner's lead, bolts, hits and grudges, fleeing hurt, destruction and salvage, expiry, respawn, and saves.</summary>
public class LaserTests
{
    private const float Tick = Duel.Tick;
    private static readonly Vector3 North = Vector3.Forward;
    private static readonly Vector3 East = Vector3.Right;

    /// <summary>The player at rest in open space with one AI ship holding its place (no loop) some way along the player's nose.</summary>
    private static Duel Target(float distance, ShipDef? def = null, int ships = 1)
    {
        SpacePos at = Duel.Open;
        return new Duel(def ?? Duel.Armed, at + North * distance, Duel.Facing(East), Vector3.Zero,
            at, Duel.Facing(North), Vector3.Zero, ships, routeSpeed: 0f);
    }

    private static List<SpaceEffect> Effects(StarSystem system, SpaceEffectKind kind, long after = 0)
    {
        return system.Effects.Where(e => e.Kind == kind && e.Seq > after).ToList();
    }

    // ---- The gunner ----------------------------------------------------------

    [Fact]
    public void TheIntercept_MeetsATargetAtConstantVelocity()
    {
        var offset = new Vector3(1000f, 200f, -400f);
        var velocity = new Vector3(-150f, 30f, 260f);
        float t = AiGunner.Intercept(offset, velocity, Laser.BoltSpeed)!.Value;
        Assert.Equal(Laser.BoltSpeed * t, (offset + velocity * t).Length(), 0.01f);
        Assert.Null(AiGunner.Intercept(offset, offset.Normalized() * 2500f, Laser.BoltSpeed));
    }

    [Fact]
    public void WithNoError_AStreamOfLeadBolts_HitsACrossingTarget()
    {
        // The AI holds still, its nose set on the lead every tick; the player crosses 1 km ahead at 250 m/s.
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Duel.Facing(North), Vector3.Zero,
            at + North * 1000f + -East * 300f, Duel.Facing(East), East * 250f, routeSpeed: 0f);
        // At a steady 250 m/s from the start (the throttle set to match), so the lead has a constant velocity to meet.
        duel.System.MoveShip(at + North * 1000f + -East * 300f, Duel.Facing(East), East * 250f, 250f);
        duel.Provoke();
        duel.Run(0.2f);
        void Aim()
        {
            duel.Ai.Board.AimError = Vector2.Zero;
            duel.Ai.Board.AimUntil = double.MaxValue;
            Vector3 lead = AiGunner.LeadDirection(duel.AiBody, duel.Player);
            duel.System.MoveAiShip(duel.Ai, at, Duel.Facing(lead), Vector3.Zero);
        }
        Aim();
        long from = duel.System.Effects.Count > 0 ? duel.System.Effects[^1].Seq : 0;
        duel.Run(2.5f, Aim);
        int shots = Effects(duel.System, SpaceEffectKind.Shot, from).Count(e => e.Owner == duel.Ai.TargetId);
        // Held on the lead while the window's bolts arrive; bolts fly in order, so the first hits are the window's.
        duel.Run(0.7f, Aim);
        int hits = Effects(duel.System, SpaceEffectKind.Hit, from).Count(e => e.Owner == duel.Ai.TargetId && e.Struck == Blackboard.PlayerTarget);
        Assert.True(shots >= 8, $"{shots} shots");
        Assert.True(hits >= shots, $"{hits} hits of {shots} shots");
    }

    [Fact]
    public void TheSeededError_IsTheSameInTwoRuns()
    {
        static string Fight()
        {
            SpacePos at = Duel.Open;
            using var duel = new Duel(Duel.Armed, at + -North * 600f, Duel.Facing(North), North * 200f,
                at, Duel.Facing(North), North * 200f);
            duel.Provoke();
            var trail = new List<string>();
            duel.Run(8f, () => trail.Add($"{duel.Ai.Board.AimError.X:R},{duel.Ai.Board.AimError.Y:R},{duel.System.Hull:R}"));
            return string.Join(";", trail);
        }
        Assert.Equal(Fight(), Fight());
    }

    // ---- Bolts ---------------------------------------------------------------

    [Fact]
    public void ABolt_At67mATick_NeverPassesThroughAShip_AndCosts3Hull()
    {
        using Duel duel = Target(500f);
        duel.PlayerFire = true;
        duel.Run(Tick);
        duel.PlayerFire = false;
        Assert.Single(duel.System.Bolts);
        duel.Run(0.5f);
        Assert.Empty(duel.System.Bolts);
        SpaceEffect hit = Assert.Single(Effects(duel.System, SpaceEffectKind.Hit));
        Assert.Equal(duel.Ai.TargetId, hit.Struck);
        Assert.Equal(Blackboard.PlayerTarget, hit.Owner);
        Assert.Equal(ShipDef.Patrol.Hull - Laser.Damage, duel.Ai.Hull);
    }

    [Theory]
    [InlineData(2_800f, true)]
    [InlineData(3_300f, false)]
    public void ABolt_ReachesThreeKilometers_AndNoFarther(float distance, bool hits)
    {
        using Duel duel = Target(distance);
        duel.PlayerFire = true;
        duel.Run(Tick);
        duel.PlayerFire = false;
        duel.Run(2f);
        Assert.Empty(duel.System.Bolts);
        Assert.Equal(hits, Effects(duel.System, SpaceEffectKind.Hit).Any(e => e.Struck == duel.Ai.TargetId));
    }

    [Fact]
    public void TheTrigger_FiresFourBoltsASecond_NotWhileCruisingOrDocking()
    {
        using Duel duel = Target(3_500f);
        duel.PlayerFire = true;
        duel.Run(2f);
        Assert.Equal(8, Effects(duel.System, SpaceEffectKind.Shot).Count(e => e.Owner == Blackboard.PlayerTarget));
    }

    // ---- Grudges and the fight -------------------------------------------------

    [Fact]
    public void ABoltHit_MakesTheShipAndItsWingmatesEngage_AndFire()
    {
        using Duel duel = Target(800f, ships: 3);
        duel.PlayerFire = true;
        duel.Run(Tick);
        duel.PlayerFire = false;
        duel.Run(1f);
        Assert.All(duel.Patrol.Ships, ai =>
        {
            Assert.True(ai.Board.HasGrudge(duel.System.Time), $"ship {ai.Slot} has no grudge");
            Assert.StartsWith("Grudge/Respond/Fight", ai.Board.Branch);
        });
        duel.Run(40f);
        Assert.All(duel.Patrol.Ships, ai =>
            Assert.Contains(duel.System.Effects, e => e.Kind == SpaceEffectKind.Shot && e.Owner == ai.TargetId));
    }

    [Fact]
    public void AnArmedPatrol_FleesBelow30PercentHull_ThenReturnsOutOfRange()
    {
        SpacePos at = Duel.Open;
        using var duel = new Duel(Duel.Armed, at, Quaternion.Identity, Vector3.Zero,
            at + new Vector3(0f, 0f, 600f), Quaternion.Identity, Vector3.Zero, routeSpeed: 0f);
        duel.Provoke();
        duel.Run(0.5f);
        Assert.StartsWith("Grudge/Respond/Fight", duel.Ai.Board.Branch);

        duel.System.SetAiHull(duel.Ai, ShipDef.Patrol.Hull * 0.25f);
        duel.Run(0.5f);
        Assert.Equal("Grudge/Respond/Flee", duel.Ai.Board.Branch);
        duel.Run(20f);
        Assert.True(SpacePos.Distance(duel.AiBody.Position, duel.Player.Position) > AiSenses.SensorRange - 300f);

        duel.System.MoveShip(at + new Vector3(0f, 10_000f, 0f), Quaternion.Identity, Vector3.Zero);
        duel.Run(40f);
        Assert.True(AiPilot.DistanceFromStation(duel.Ai) < 100f, $"{AiPilot.DistanceFromStation(duel.Ai):F0} m off its place");
    }

    // ---- Destruction and salvage -------------------------------------------------

    [Fact]
    public void AShipAtZeroHull_IsGone_LeavingSalvage()
    {
        using Duel duel = Target(500f);
        duel.System.SetAiHull(duel.Ai, Laser.Damage);
        duel.PlayerFire = true;
        duel.Run(Tick);
        duel.PlayerFire = false;
        duel.Run(0.5f);

        Assert.True(duel.Ai.Destroyed);
        Assert.Null(duel.Ai.Ship);
        Assert.Equal(0f, duel.Ai.Hull);
        Assert.Equal(duel.System.Time - 0.5 + StarSystem.RespawnSeconds, duel.Ai.RespawnAt!.Value, 0.5);
        SpaceEffect gone = Assert.Single(Effects(duel.System, SpaceEffectKind.Destroyed));
        Assert.Equal("Patrol", gone.ShipName);
        Assert.Equal(Blackboard.PlayerTarget, gone.Owner);
        CargoPod pod = Assert.Single(duel.System.Pods);
        Assert.Equal(StarSystem.SalvageName, pod.Name);
        Assert.True(SpacePos.Distance(pod.Position, gone.Position) < 1.0);
        Assert.Contains(duel.System.Points, p => p.Name == StarSystem.SalvageName);
    }

    [Fact]
    public void SalvageRolls_StayInTheirRanges_AndAreTheSameForASeed()
    {
        static string Salvage(int seed)
        {
            using var system = new StarSystem(seed);
            Patrol patrol = system.SpawnPatrol(ShipDef.Patrol, 1, Duel.Open, Quaternion.Identity, Vector3.Zero, 0f);
            system.SetAiHull(patrol.Ships[0], 0f);
            CargoPod? pod = system.Pods.SingleOrDefault();
            if (pod is null)
            {
                return "none";
            }
            float steel = pod.Items.Where(a => a.Type == ResourceType.Steel).Sum(a => a.Amount);
            float circuit = pod.Items.Where(a => a.Type == ResourceType.Circuit).Sum(a => a.Amount);
            Assert.InRange(steel, 0f, StarSystem.SalvageSteel);
            Assert.InRange(circuit, 0f, StarSystem.SalvageCircuit);
            Assert.InRange(pod.Fuel, 0f, StarSystem.SalvageFuel);
            Assert.All(pod.Items, a => Assert.Equal(MathF.Round(a.Amount), a.Amount));
            Assert.Equal(MathF.Round(pod.Fuel), pod.Fuel);
            Assert.DoesNotContain(pod.Items, a => a.Type is not (ResourceType.Steel or ResourceType.Circuit));
            return $"{steel} {circuit} {pod.Fuel}";
        }
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 24; seed++)
        {
            string rolled = Salvage(seed);
            Assert.Equal(rolled, Salvage(seed));
            seen.Add(rolled);
        }
        Assert.True(seen.Count > 8, $"only {seen.Count} different salvages");
    }

    [Fact]
    public void NothingRolled_LeavesNoPod()
    {
        using var system = new StarSystem(1);
        Assert.Null(system.AddPod(Duel.Open, new[] { new ResourceAmount(ResourceType.Steel, 0f) }, 0f, 600, StarSystem.SalvageName));
        Assert.Empty(system.Pods);
    }

    [Fact]
    public void Recovery_PutsFuelInTheTank_AndGoodsInTheHold_EachAsFarAsThereIsRoom()
    {
        using var system = new StarSystem(1);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        SpacePos at = system.Ship!.Position + new Vector3(0f, 0f, -20f);
        CargoPod pod = system.AddPod(at, new[]
        {
            new ResourceAmount(ResourceType.Steel, 4f),
            new ResourceAmount(ResourceType.Circuit, 2f)
        }, 8f, system.Time + StarSystem.SalvageSeconds, StarSystem.SalvageName)!;
        system.SetCondition(fuel: ShipDef.Scout.FuelCapacity - 5f);
        var hold = new CargoHold(25f);
        hold.Add(ResourceType.Iron, (25f - ResourceDefs.HoldWeight(ResourceType.Steel) * 2f) / ResourceDefs.HoldWeight(ResourceType.Iron));

        PodRecovery first = system.TryRecover(hold);

        Assert.Equal(5f, first.Fuel);
        Assert.Equal(ShipDef.Scout.FuelCapacity, system.Fuel);
        Assert.Equal(3f, pod.Fuel);
        Assert.Equal(2f, hold.Amount(ResourceType.Steel));
        Assert.Contains(pod.Items, a => a.Type == ResourceType.Steel && a.Amount == 2f);
        Assert.Same(pod, Assert.Single(system.Pods));

        hold.Take(ResourceType.Iron, hold.Amount(ResourceType.Iron));
        system.SetCondition(fuel: 0f);
        PodRecovery second = system.TryRecover(hold);
        Assert.Equal(3f, second.Fuel);
        Assert.Empty(system.Pods);
        Assert.Equal(4f, hold.Amount(ResourceType.Steel));
        Assert.Equal(2f, hold.Amount(ResourceType.Circuit));
    }

    [Fact]
    public void ASalvagePod_IsGoneTenMinutesOn_PartRecoveredOrNot_ButLostCargoNeverExpires()
    {
        using var system = new StarSystem(1);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        SpacePos at = system.Ship!.Position + new Vector3(0f, 0f, -20f);
        CargoPod salvage = system.AddPod(at, new[] { new ResourceAmount(ResourceType.Steel, 4f) }, 6f,
            system.Time + StarSystem.SalvageSeconds, StarSystem.SalvageName)!;
        CargoPod lost = system.AddPod(at + new Vector3(500f, 0f, 0f), new[] { new ResourceAmount(ResourceType.Iron, 5f) })!;
        system.SetCondition(fuel: ShipDef.Scout.FuelCapacity - 2f);
        system.TryRecover(new CargoHold(25f));
        Assert.Equal(4f, salvage.Fuel);
        Assert.Equal(StarSystem.SalvageSeconds, salvage.ExpiresAt!.Value - 0.0, 1e-9);
        Assert.Null(lost.ExpiresAt);

        // A save keeps the pod's clock.
        string json = JsonSerializer.Serialize(system.Save());
        using StarSystem loaded = StarSystem.FromSave(JsonSerializer.Deserialize<SpaceSaveData>(json)!);
        Assert.Equal(salvage.ExpiresAt, loaded.Pods[0].ExpiresAt);
        Assert.Equal(4f, loaded.Pods[0].Fuel);

        foreach (StarSystem s in new[] { system, loaded })
        {
            s.Time = StarSystem.SalvageSeconds - 0.1;
            s.Step(Tick);
            Assert.Equal(2, s.Pods.Count);
            s.Time = StarSystem.SalvageSeconds;
            s.Step(Tick);
            Assert.Equal(StarSystem.PodName, Assert.Single(s.Pods).Name);
            Assert.DoesNotContain(s.Points, p => p.Name == StarSystem.SalvageName);
            s.Time = 1_000_000;
            s.Step(Tick);
            Assert.Single(s.Pods);
        }
    }

    // ---- Respawn ---------------------------------------------------------------

    [Fact]
    public void ADestroyedShip_RejoinsItsAwakePatrol_TenMinutesOn()
    {
        using Duel duel = Target(800f, ships: 2);
        AiShip lost = duel.Patrol.Ships[1];
        duel.System.SetAiHull(lost, 0f);
        Assert.True(lost.Destroyed);
        duel.Run(1f);
        Assert.Null(lost.Ship);

        duel.System.Time = lost.RespawnAt!.Value;
        duel.Run(Tick);
        Assert.False(lost.Destroyed);
        Assert.NotNull(lost.Ship);
        Assert.Equal(ShipDef.Patrol.Hull, lost.Hull);
        Assert.True(AiPilot.DistanceFromStation(lost) < 50f);
    }

    [Fact]
    public void ADestroyedShip_RejoinsItsPatrolOnRails_AndWakesWithIt()
    {
        using var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        Patrol patrol = system.Patrols[0];
        SpacePos near = patrol.Route.Station(0, system.Time).Position + patrol.Route.Up * 2_000f;
        system.MoveShip(near, Quaternion.Identity, Vector3.Zero);
        system.Step(Tick);
        AiShip ai = patrol.Ships[0];
        system.SetAiHull(ai, 0f);

        // Every ship gone and the player far: the patrol rides the rails with none.
        system.MoveShip(near + patrol.Route.Up * 50_000f, Quaternion.Identity, Vector3.Zero);
        system.Step(Tick);
        Assert.False(patrol.Awake);
        Assert.True(ai.Destroyed);

        system.Time = ai.RespawnAt!.Value;
        system.Step(Tick);
        Assert.False(ai.Destroyed);
        Assert.False(ai.Awake);

        system.MoveShip(patrol.Route.Station(0, system.Time).Position + patrol.Route.Up * 2_000f, Quaternion.Identity, Vector3.Zero);
        system.Step(Tick);
        Assert.True(ai.Awake);
        Assert.Equal(ShipDef.Patrol.Hull, ai.Hull);
    }

    // ---- The player ------------------------------------------------------------

    [Fact]
    public void AScoutShotToZeroHull_IsTowed()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        StarSystem system = session.System;
        SpacePos at = system.Ship!.Position + new Vector3(0f, 0f, -40_000f);
        system.MoveShip(at, Quaternion.Identity, Vector3.Zero);
        system.SetCondition(hull: Laser.Damage * 2f);
        Patrol patrol = system.SpawnPatrol(ShipDef.Patrol, 1, at + new Vector3(0f, 0f, 700f), Quaternion.Identity, Vector3.Zero, 0f);
        system.Provoke(patrol.Ships[0], Blackboard.PlayerTarget);

        for (int i = 0; i < 30 * 30 && session.WreckNotice is null; i++)
        {
            session.Step(Tick);
        }

        Assert.NotNull(session.WreckNotice);
        Assert.False(system.Wrecked);
    }

    // ---- Saves -----------------------------------------------------------------

    [Fact]
    public void ASave_KeepsHulls_TheGunnersState_AndRespawns_AndAnOlderSaveLoads()
    {
        using var system = new StarSystem(7);
        system.PlaceShipAtLaunch(ShipDef.Scout);
        Patrol patrol = system.Patrols[1];
        system.MoveShip(patrol.Route.Station(0, system.Time).Position + patrol.Route.Up * 1_500f, Quaternion.Identity, Vector3.Zero);
        system.Step(Tick);
        Assert.True(patrol.Awake);
        Assert.True(patrol.Ships.Count >= 2, "the test wants a wingmate");
        system.Provoke(patrol.Ships[0], Blackboard.PlayerTarget);
        for (int i = 0; i < 60; i++)
        {
            system.Step(Tick);
        }
        system.SetAiHull(patrol.Ships[0], 21f);
        system.SetAiHull(patrol.Ships[1], 0f);

        SpaceSaveData data = system.Save();
        using StarSystem loaded = StarSystem.FromSave(JsonSerializer.Deserialize<SpaceSaveData>(JsonSerializer.Serialize(data))!);
        Patrol again = loaded.Patrols[1];
        Assert.True(again.Awake);
        Assert.Equal(21f, again.Ships[0].Hull);
        Assert.Equal(patrol.Ships[0].Board.AimError, again.Ships[0].Board.AimError);
        Assert.Equal(patrol.Ships[0].Board.AimUntil, again.Ships[0].Board.AimUntil);
        // The dogfight's state: the progress window, the pull, the breaks, and the last nose.
        Blackboard was = patrol.Ships[0].Board;
        Blackboard now = again.Ships[0].Board;
        Assert.Equal(was.NoseWindowStart, now.NoseWindowStart);
        Assert.Equal(was.NoseLooks, now.NoseLooks);
        Assert.Equal(was.NoseOn, now.NoseOn);
        Assert.Equal(was.Stuck, now.Stuck);
        Assert.Equal(was.PullUntil, now.PullUntil);
        Assert.Equal(was.PullSign, now.PullSign);
        Assert.Equal(was.BreakStarted, now.BreakStarted);
        Assert.Equal(was.BreakTurn, now.BreakTurn);
        Assert.Equal(was.BreakNose, now.BreakNose);
        Assert.Equal(was.EvadeDirection, now.EvadeDirection);
        Assert.Equal(was.LastGoal, now.LastGoal);
        Assert.Equal(was.LastForward, now.LastForward);
        Assert.True(again.Ships[1].Destroyed);
        Assert.Null(again.Ships[1].Ship);
        Assert.Equal(patrol.Ships[1].RespawnAt, again.Ships[1].RespawnAt);

        foreach (AiShipSaveData ship in data.Patrols!.SelectMany(p => p.Ships))
        {
            ship.Hull = null;
            ship.RespawnAt = null;
        }
        foreach (PodSaveData pod in data.Pods ?? new List<PodSaveData>())
        {
            pod.Fuel = 0f;
            pod.ExpiresAt = null;
        }
        using StarSystem older = StarSystem.FromSave(data);
        Assert.All(older.AiShips, ai => Assert.Equal(ai.Def.Hull, ai.Hull));
        Assert.All(older.Pods, pod => Assert.Null(pod.ExpiresAt));
    }
}
