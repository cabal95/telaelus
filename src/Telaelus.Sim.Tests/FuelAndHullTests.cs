using System;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The ship's fuel and hull: burning, the empty tank, collisions, refuelling and repairs, wrecks and their tow, and cargo pods.</summary>
public class FuelAndHullTests
{
    private const float Tick = 1f / 30f;

    private static readonly int Seed = Enumerable.Range(1, 200).First(seed =>
    {
        using var system = new StarSystem(seed);
        return system.PlanetBodies.Any(p => p != system.Start() && p.Landable);
    });

    private static StarSystem Launched(out Ship ship)
    {
        var system = new StarSystem(7);
        ship = system.PlaceShipAtLaunch(ShipDef.Scout);
        return system;
    }

    private static void Fly(StarSystem system, ShipIntent intent, int ticks)
    {
        system.Intent = intent;
        for (int i = 0; i < ticks; i++)
        {
            system.Step(Tick);
        }
    }

    private static void StepTicks(Session session, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            session.Step(Tick);
        }
    }

    /// <summary>The throttle raised for some ticks: each tick of a held control adds a 60th of the top speed over 2 s.</summary>
    private static float RaiseThrottle(StarSystem system, int ticks)
    {
        Fly(system, new ShipIntent { ThrottleChange = 1f }, ticks);
        return system.Ship!.Throttle;
    }

    /// <summary>
    /// Flies the ship straight at a rock from just off it at a speed the throttle holds, until it has
    /// hit or 2 s pass; returns the hull lost.
    /// </summary>
    private static float RunInto(StarSystem system, Rock rock, int throttleTicks)
    {
        float speed = RaiseThrottle(system, throttleTicks);
        float reach = rock.Points.Max(p => p.Length());
        Vector3 toward = new Vector3(0.2f, 0.1f, 1f).Normalized();
        Quaternion aim = new(Basis.LookingAt(-toward, Vector3.Up));
        system.MoveShip(rock.Position + toward * (reach + ShipDef.Scout.HalfExtents.Z + 4f), aim, -toward * speed);
        float before = system.Hull;
        Fly(system, new ShipIntent(), 60);
        return before - system.Hull;
    }

    private static Session DockedAtHome(out Station station)
    {
        Session session = StartTestHelpers.NewInSpace(1);
        session.Hold.Take(ResourceType.OutpostKit, 1f);
        station = session.System.AddStation(session.System.Start());
        session.System.MoveShip(station.Berth + new Vector3(-100f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(session.System.TryDock());
        StepTicks(session, 130);
        Assert.Equal(DockState.Docked, session.System.Dock);
        return session;
    }

    private static Session ShipBesideHq(out Simulation sim)
    {
        sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.LandShip(null);
        return new Session(sim);
    }

    private static Session SaveAndLoad(Session session)
    {
        SaveFile read = SaveFormat.Read(SaveFormat.Write(new SaveFile
        {
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            },
            Sim = session.StartSim.Save(),
            Session = session.Save()
        }));
        return Session.FromSave(read.Sim, read.Session);
    }

    // ---- Burning ------------------------------------------------------------

    [Fact]
    public void ANewShip_HasAFullTank_AndAWholeHull()
    {
        using Session session = StartTestHelpers.NewInSpace(1);

        Assert.Equal(300f, session.System.Fuel);
        Assert.Equal(100f, session.System.Hull);
        Assert.Equal(300f, ShipDef.Scout.FuelCapacity);
        Assert.Equal(100f, ShipDef.Scout.Hull);
    }

    [Fact]
    public void Thrust_FromRestToTopSpeed_BurnsTwoFuel_AndTurningBurnsNone()
    {
        using StarSystem system = Launched(out Ship ship);

        Fly(system, new ShipIntent { Turn = new Vector3(1f, 1f, 1f) }, 60);
        Fly(system, new ShipIntent(), 60);
        Assert.Equal(300f, system.Fuel, 0.05f);

        Fly(system, new ShipIntent { ThrottleChange = 1f }, 60);
        Fly(system, new ShipIntent(), 300);
        Assert.Equal(ShipDef.Scout.TopSpeed, ship.ForwardSpeed, 1f);
        Assert.Equal(298f, system.Fuel, 0.1f);
    }

    [Fact]
    public void Cruising_Burns015FuelASecond_AndTheChargeBurnsNone()
    {
        using StarSystem system = Launched(out _);
        Assert.Null(system.CruiseBlocker);

        Fly(system, new ShipIntent { Cruise = true }, 1);
        while (system.Cruise.State == CruiseState.Charging)
        {
            Fly(system, new ShipIntent(), 1);
        }
        Assert.Equal(CruiseState.Cruising, system.Cruise.State);
        // The tick the charge ends already cruises: a 30th of 0.15.
        Assert.Equal(300f - 0.005f, system.Fuel, 0.001f);

        // Every tick spent cruising burns a 30th of 0.15, until the drive drops out at a point of interest.
        float start = system.Fuel;
        int cruised = 0;
        while (system.Cruise.State == CruiseState.Cruising && cruised < 300)
        {
            Fly(system, new ShipIntent(), 1);
            cruised++;
        }
        Assert.True(cruised >= 30, $"cruised only {cruised} ticks");
        Assert.Equal(start - cruised * 0.15f / 30f, system.Fuel, 0.002f);
    }

    [Fact]
    public void RunningDry_WhileCruising_DropsTheShipOut()
    {
        using StarSystem system = Launched(out _);
        Fly(system, new ShipIntent { Cruise = true }, 1);
        Fly(system, new ShipIntent(), (int)(CruiseDrive.ChargeSeconds * 30) + 1);
        system.SetCondition(fuel: 0.1f);

        Fly(system, new ShipIntent(), 30);

        Assert.True(system.TankEmpty);
        Assert.Equal(CruiseState.Off, system.Cruise.State);
    }

    [Fact]
    public void AnEmptyTank_Flies_AtATenthOfTopSpeed_CannotCruise_AndStillTurns()
    {
        using StarSystem system = Launched(out Ship ship);
        system.SetCondition(fuel: 0f);

        Fly(system, new ShipIntent { ThrottleChange = 1f }, 90);
        Fly(system, new ShipIntent(), 600);
        Assert.Equal(25f, ship.Throttle, 0.01f);
        Assert.Equal(25f, ship.ForwardSpeed, 1f);
        Assert.Equal(0f, system.Fuel);

        Fly(system, new ShipIntent { Cruise = true }, 1);
        Fly(system, new ShipIntent(), 120);
        Assert.Equal(CruiseState.Off, system.Cruise.State);

        Quaternion before = ship.Rotation;
        Fly(system, new ShipIntent { Turn = new Vector3(0f, 1f, 0f) }, 30);
        Assert.True(before.AngleTo(ship.Rotation) > 0.5f);
    }

    // ---- Hull ---------------------------------------------------------------

    [Fact]
    public void Damage_IsFreeUnder10_ThenAHundredthOfTheSpeedOverIt_TimesTheShare()
    {
        Assert.Equal(0f, StarSystem.Damage(9f, 1f));
        Assert.Equal(2f, StarSystem.Damage(60f, 1f), 0.001f);
        Assert.Equal(19.6f, StarSystem.Damage(500f, 1f), 0.001f);
        Assert.Equal(1f, StarSystem.Damage(60f, 0.5f), 0.001f);
    }

    [Fact]
    public void RunningIntoALargeRock_CostsHullByTheSpeed_AndABumpCostsNone()
    {
        using StarSystem system = Launched(out _);
        Rock rock = system.Rocks.First(r => !r.Dynamic);

        // One tick of the throttle is 4.2 m/s: a bump.
        Assert.Equal(0f, RunInto(system, rock, 1));
        Assert.Equal(-1, system.LastDamageTick);

        // Fourteen ticks is 58.3 m/s: at most 1.93 hull head-on, less at a slant.
        float lost = RunInto(system, rock, 13);
        Assert.InRange(lost, 0.5f, StarSystem.Damage(58.4f, 1f));
        // The wide hull can touch again as it swings off: the last hit is part of the whole.
        // (The hull keeps fewer digits of the loss than the hit does, so they agree to a ten-thousandth.)
        Assert.InRange(system.LastDamage, 0.001f, lost + 1e-4f);
    }

    [Fact]
    public void ASmallRock_CostsOnlyItsShareOfTheHit()
    {
        using StarSystem system = Launched(out _);
        Rock rock = system.Rocks.First(r => r.Dynamic);

        float lost = RunInto(system, rock, 12);

        Assert.InRange(lost, 0.01f, StarSystem.Damage(100f, 1f) * 0.999f);
    }

    // ---- Refuelling and repairs ----------------------------------------------

    [Fact]
    public void Refuelling_Docked_FillsAsFarAsTheStationHolds_AtFiveToTwo()
    {
        using Session session = DockedAtHome(out Station station);
        session.System.SetCondition(fuel: 50f);
        station.Add(new[] { new ResourceAmount(ResourceType.RocketFuel, 100f), new ResourceAmount(ResourceType.LiquidOxygen, 30f) });

        Assert.Equal(75f, session.RefuelAmount);
        Assert.Equal(75f, session.Refuel());

        Assert.Equal(125f, session.System.Fuel);
        Assert.Equal(25f, station.Amount(ResourceType.RocketFuel));
        Assert.Equal(0f, station.Amount(ResourceType.LiquidOxygen));
        Assert.False(session.CanRefuel);
    }

    [Fact]
    public void Refuelling_OnThePlanet_TakesFromStorage_UpToAFullTank()
    {
        using Session session = ShipBesideHq(out Simulation sim);
        session.System.SetCondition(fuel: 290f);
        sim.Debug.SeedStockpile(ResourceType.RocketFuel, 100f);
        sim.Debug.SeedStockpile(ResourceType.LiquidOxygen, 100f);

        Assert.Equal(10f, session.Refuel());

        Assert.Equal(300f, session.System.Fuel);
        Assert.Equal(90f, sim.WholeStored(ResourceType.RocketFuel));
        Assert.Equal(96f, sim.WholeStored(ResourceType.LiquidOxygen));
        Assert.Equal(0f, session.RefuelAmount);
    }

    [Fact]
    public void Refuelling_AndRepairing_AreRefused_InFlight()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        session.System.SetCondition(fuel: 10f, hull: 10f);

        Assert.False(session.AtShipService);
        Assert.Equal(0f, session.Refuel());
        Assert.Equal(0f, session.Repair());
    }

    [Fact]
    public void ARepair_TakesOneHullPlate_ForUpTo25Hull_AndIsRefusedWhole()
    {
        using Session session = DockedAtHome(out Station station);
        station.Add(new[] { new ResourceAmount(ResourceType.HullPlate, 2f) });
        session.System.SetCondition(hull: 70f);

        Assert.Equal(25f, session.RepairAmount);
        Assert.Equal(25f, session.Repair());
        Assert.Equal(95f, session.System.Hull);

        // A scratch still costs a whole plate, if the player chooses.
        Assert.Equal(5f, session.RepairAmount);
        Assert.Equal(5f, session.Repair());
        Assert.Equal(100f, session.System.Hull);
        Assert.Equal(0f, station.Amount(ResourceType.HullPlate));

        Assert.False(session.CanRepair);
        session.System.SetCondition(hull: 50f);
        Assert.False(session.CanRepair);
    }

    [Fact]
    public void LandingAndDocking_AloneChangeNeitherFuelNorHull()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        session.Hold.Take(ResourceType.OutpostKit, 1f);
        Station station = session.System.AddStation(session.System.Start());
        station.Add(new[] { new ResourceAmount(ResourceType.RocketFuel, 50f), new ResourceAmount(ResourceType.LiquidOxygen, 50f), new ResourceAmount(ResourceType.HullPlate, 2f) });
        session.System.SetCondition(fuel: 100f, hull: 40f);
        session.System.MoveShip(station.Berth + new Vector3(-100f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        session.System.TryDock();
        StepTicks(session, 130);

        Assert.Equal(100f, session.System.Fuel);
        Assert.Equal(40f, session.System.Hull);
    }

    // ---- Launches -----------------------------------------------------------

    [Fact]
    public void AShipyardLaunch_FillsTheTank()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        foreach (ResourceAmount cost in Simulation.LaunchCost)
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        sim.Debug.PlaceBuilding(BuildingType.Shipyard, 44, 12, Facing.North);
        using var session = new Session(sim);
        session.System.SetCondition(fuel: 12f);

        Assert.True(session.TryLaunch());

        Assert.Equal(300f, session.System.Fuel);
    }

    [Fact]
    public void APadLaunch_Burns10Fuel_AndIsRefusedWithLess()
    {
        using Session session = StartTestHelpers.NewInSpace(Seed);
        PlanetBody planet = session.System.PlanetBodies.First(p => p != session.System.Start() && p.Landable);
        session.System.MoveShip(planet.Center + new Vector3(0f, (float)planet.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(session.TryLand());
        (int x, int z) = session.Planet.KitSpotNear(session.Planet.Player.Position, Facing.South)!.Value;
        session.DeployOutpostKit(x, z, Facing.South);

        session.System.SetCondition(fuel: 9f);
        Assert.False(session.CanLaunch);
        Assert.Equal("Needs 10 Fuel", session.CannotLaunchFromPad);

        session.System.SetCondition(fuel: 40f);
        Assert.Null(session.CannotLaunchFromPad);
        Assert.True(session.TryLaunch());
        Assert.Equal(30f, session.System.Fuel);
    }

    // ---- Wrecks -------------------------------------------------------------

    [Fact]
    public void AHitThatEmptiesTheHull_WrecksTheShip_LeavesItsCargoInAPod_AndTowsItToTheNearestStation()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        session.Hold.Add(ResourceType.Iron, 4f);
        Station station = session.System.AddStation(session.System.Start());
        StarSystem system = session.System;
        system.SetCondition(fuel: 12f, hull: 0.5f);
        Rock rock = system.Rocks.First(r => !r.Dynamic);
        float reach = rock.Points.Max(p => p.Length());
        Vector3 toward = new Vector3(0.2f, 0.1f, 1f).Normalized();
        Quaternion aim = new(Basis.LookingAt(-toward, Vector3.Up));
        system.Intent = new ShipIntent { ThrottleChange = 1f };
        system.Step(Tick);
        system.Step(Tick);
        system.Step(Tick);
        system.Step(Tick);
        system.Step(Tick);
        system.Step(Tick);
        system.Intent = new ShipIntent();
        system.MoveShip(rock.Position + toward * (reach + ShipDef.Scout.HalfExtents.Z + 4f), aim, -toward * system.Ship!.Throttle);
        SpacePos near = system.Ship.Position;

        for (int i = 0; i < 60 && system.Dock != DockState.Docked; i++)
        {
            session.Step(Tick);
        }

        Assert.Equal(DockState.Docked, system.Dock);
        Assert.Same(station, system.DockedAt);
        Assert.Equal(Session.WreckHull, system.Hull);
        Assert.Equal(Session.WreckFuel, system.Fuel);
        Assert.Empty(session.Hold.Items);
        CargoPod pod = Assert.Single(system.Pods);
        Assert.Equal("Lost cargo", pod.Name);
        Assert.True(SpacePos.Distance(pod.Position, near) < 30.0);
        Assert.Equal(new[] { "Outpost Kit 1", "Iron 4" }, pod.Items.Select(a => $"{ResourceDefs.For(a.Type).Name} {a.Amount}"));
        Assert.Contains(system.Points, p => p.Kind == PointKind.Pod && p.Name == "Lost cargo" && p.ArrivalRadius == StarSystem.PodArrivalRadius);
        Assert.Equal($"Scout wrecked: towed to {station.Name}. Its cargo floats where it was wrecked (Lost cargo).", session.TakeWreckNotice());
        Assert.Null(session.WreckNotice);
    }

    [Fact]
    public void AWreck_WithNowhereToGo_RestsAtTheStartPlanetsLaunchPoint_KeepingAFullerTank()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        session.Hold.Take(ResourceType.OutpostKit, 1f);
        session.System.MoveShip(session.System.LaunchPoint() + new Vector3(50_000f, 0f, 0f), Quaternion.Identity, new Vector3(0f, 0f, -80f));
        session.System.SetCondition(fuel: 200f);
        session.System.WreckNow();

        session.Step(Tick);

        Assert.Equal(Location.Space, session.Location);
        Assert.Equal(session.System.LaunchPoint(), session.System.Ship!.Position);
        Assert.Equal(Vector3.Zero, session.System.Ship.Velocity);
        // Less the one tick of braking before the tow.
        Assert.Equal(200f, session.System.Fuel, 0.05f);
        Assert.Equal(10f, session.System.Hull);
        Assert.Empty(session.System.Pods);
        Assert.Equal($"Scout wrecked: towed to {session.System.Start().Name} orbit.", session.WreckNotice);
    }

    [Fact]
    public void AWreck_NearestABase_LandsThere()
    {
        using Session session = StartTestHelpers.NewInSpace(Seed);
        PlanetBody planet = session.System.PlanetBodies.First(p => p != session.System.Start() && p.Landable);
        session.System.MoveShip(planet.Center + new Vector3(0f, (float)planet.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(session.TryLand());
        (int x, int z) = session.Planet.KitSpotNear(session.Planet.Player.Position, Facing.South)!.Value;
        Building hq = session.DeployOutpostKit(x, z, Facing.South)!;
        session.TryLaunch();
        StepTicks(session, 30);
        session.System.WreckNow();

        session.Step(Tick);
        session.CatchUp();

        Assert.Equal(Location.Planet, session.Location);
        Assert.Equal(planet.Index, session.Current);
        Assert.NotNull(session.Planet.ShipPad);
        Assert.Equal(10f, session.System.Hull);
        Assert.NotNull(hq);
    }

    // ---- Pods ---------------------------------------------------------------

    [Fact]
    public void APod_IsRecoveredInReach_SlowAndNotCruising_AsFarAsTheHoldHasRoom()
    {
        using StarSystem system = Launched(out Ship ship);
        var hold = new CargoHold(25f);
        hold.Add(ResourceType.Steel, 20f);
        SpacePos at = ship.Position + new Vector3(0f, 0f, -200f);
        CargoPod pod = system.AddPod(at, new[] { new ResourceAmount(ResourceType.Iron, 8f), new ResourceAmount(ResourceType.Glass, 3f) })!;

        Assert.Null(system.RecoverablePod);
        system.MoveShip(at + new Vector3(30f, 0f, 0f), Quaternion.Identity, new Vector3(0f, 0f, 25f));
        Assert.Null(system.RecoverablePod);
        system.MoveShip(at + new Vector3(30f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.Same(pod, system.RecoverablePod);

        var moved = system.TryRecover(hold).Goods;
        Assert.Equal(new[] { "Iron 5" }, moved.Select(a => $"{a.Type} {a.Amount}"));
        Assert.Equal(new[] { "Iron 3", "Glass 3" }, pod.Items.Select(a => $"{a.Type} {a.Amount}"));

        hold.Take(ResourceType.Steel, 20f);
        system.TryRecover(hold);
        Assert.Empty(system.Pods);
        Assert.DoesNotContain(system.Points, p => p.Kind == PointKind.Pod);
        Assert.Equal(8f, hold.Amount(ResourceType.Iron));
        Assert.Equal(3f, hold.Amount(ResourceType.Glass));
    }

    [Fact]
    public void Pods_AreNamedInTurn_AndAnEmptyHoldLeavesNone()
    {
        using StarSystem system = Launched(out Ship ship);

        Assert.Null(system.AddPod(ship.Position, Array.Empty<ResourceAmount>()));
        Assert.Equal("Lost cargo", system.AddPod(ship.Position, new[] { new ResourceAmount(ResourceType.Iron, 1f) })!.Name);
        Assert.Equal("Lost cargo 2", system.AddPod(ship.Position, new[] { new ResourceAmount(ResourceType.Iron, 1f) })!.Name);
    }

    // ---- Saves --------------------------------------------------------------

    [Fact]
    public void ASave_KeepsFuelHullAndPods_AndAnOlderSaveLoadsFull()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        session.System.SetCondition(fuel: 123f, hull: 45f);
        session.System.AddPod(session.System.Ship!.Position, new[] { new ResourceAmount(ResourceType.Glass, 6f) });

        using Session loaded = SaveAndLoad(session);
        Assert.Equal(123f, loaded.System.Fuel);
        Assert.Equal(45f, loaded.System.Hull);
        CargoPod pod = Assert.Single(loaded.System.Pods);
        Assert.Equal("Lost cargo", pod.Name);
        Assert.Equal(6f, pod.Items.Single().Amount);
        Assert.Contains(loaded.System.Points, p => p.Kind == PointKind.Pod);

        SessionSaveData older = session.Save();
        older.Space!.Fuel = null;
        older.Space.Hull = null;
        using Session old = Session.FromSave(session.StartSim.Save(), older);
        Assert.Equal(300f, old.System.Fuel);
        Assert.Equal(100f, old.System.Hull);
    }
}
