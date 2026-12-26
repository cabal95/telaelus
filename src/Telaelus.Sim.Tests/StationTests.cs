using System.Collections.Generic;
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

/// <summary>Stations: the Station Core, Cargo Launchers, a station's storage and power, docking, and saving them.</summary>
public class StationTests
{
    private const double Tick = 1.0 / 30.0;

    /// <summary>A session on an empty map, with a powered, online Cargo Launcher beside the HQ.</summary>
    private static Session WithLauncher(out Simulation sim, out Building launcher)
    {
        sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 2000f);
        SimTestHelpers.Burners(sim, 1);
        launcher = SimTestHelpers.PlaceOnline(sim, BuildingType.CargoLauncher, 60, 14);
        return new Session(sim);
    }

    private static void SeedFuel(Simulation sim, int launches = 1)
    {
        foreach (ResourceAmount cost in Simulation.CargoLaunchCost)
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount * launches);
        }
    }

    /// <summary>Deploys the start planet's station through the launcher's core launch.</summary>
    private static Station Deploy(Session session, Simulation sim, Building launcher)
    {
        sim.Debug.SeedStockpile(ResourceType.StationCore, 1f);
        SeedFuel(sim);
        Assert.True(sim.TryLaunchCargo(launcher.Id));
        return session.System.StationOf(session.StartPlanet)!;
    }

    private static void StepTicks(Session session, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            session.Step(Tick);
        }
    }

    [Fact]
    public void TheStationCore_IsAShipyardRecipe_WeighingThirtyCargo()
    {
        Recipe core = Recipes.For(BuildingType.Shipyard).Single(r => r.Outputs[0].Type == ResourceType.StationCore);
        Assert.Equal(120f, core.CycleTime);
        Assert.Equal(new[]
        {
            new ResourceAmount(ResourceType.HullSection, 2f),
            new ResourceAmount(ResourceType.ControlModule, 1f),
            new ResourceAmount(ResourceType.LifeSupportUnit, 2f),
            new ResourceAmount(ResourceType.SensorArray, 1f),
            new ResourceAmount(ResourceType.SolarCell, 15f)
        }, core.Inputs);
        Assert.Equal(4, ResourceDefs.For(ResourceType.StationCore).Tier);
        Assert.Equal(30f, ResourceDefs.HoldWeight(ResourceType.StationCore));
    }

    [Fact]
    public void HoldWeight_IsTheCargoWeight_OrAHalfForRawAndFluid_AndWaterCannotGoUp()
    {
        foreach (ResourceType type in System.Enum.GetValues<ResourceType>())
        {
            ResourceStorage storage = ResourceDefs.For(type).Storage;
            float expected = storage.Class switch
            {
                StorageClass.Cargo => storage.Cargo,
                StorageClass.Unlimited => float.PositiveInfinity,
                _ => 0.5f
            };
            Assert.Equal(expected, ResourceDefs.HoldWeight(type));
            Assert.Equal(type != ResourceType.Water, ResourceDefs.Carriable(type));
        }
        Assert.Equal(1f, ResourceDefs.HoldWeight(ResourceType.Iron));
        Assert.Equal(0.5f, ResourceDefs.HoldWeight(ResourceType.RocketFuel));
        Assert.Equal(25f, ResourceDefs.HoldWeight(ResourceType.Engine));
    }

    [Fact]
    public void TheCargoLauncher_IsTierFour_AndDrawsPower()
    {
        BuildingDef def = BuildingDefs.For(BuildingType.CargoLauncher);
        Assert.Equal(4, def.Tier);
        Assert.Equal((6, 6), def.Footprint(Facing.North));
        Assert.Equal(25f, def.Draws[CapacityType.Power]);
        Assert.Equal(new[]
        {
            new ResourceAmount(ResourceType.SteelBeam, 20f),
            new ResourceAmount(ResourceType.HullPlate, 10f),
            new ResourceAmount(ResourceType.Circuit, 5f)
        }, def.Cost);
    }

    [Fact]
    public void WithNoStation_TheLauncherOnlyLaunchesTheCore_ThenThePlanetHasAStation()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        sim.Debug.SeedStockpile(ResourceType.Iron, 50f);
        sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 10f) });
        SeedFuel(sim);
        StepTicks(session, 30);

        // No core: nothing to launch, and no manifest loads while there is no station.
        Assert.Equal(LauncherWait.NoCore, sim.LauncherWaitOf(launcher));
        Assert.False(sim.TryLaunchCargo(launcher.Id));
        Assert.Empty(launcher.Payload);
        Assert.Equal(50f, SimTestHelpers.Stock(sim, ResourceType.Iron));

        // A core but short of fuel.
        sim.Debug.SeedStockpile(ResourceType.StationCore, 1f);
        sim.Debug.SeedStockpile(ResourceType.LiquidOxygen, -1f);
        Assert.Equal(LauncherWait.Fuel, sim.LauncherWaitOf(launcher));
        sim.Debug.SeedStockpile(ResourceType.LiquidOxygen, 1f);

        var events = new List<SimEvent>();
        sim.Happened += events.Add;
        Assert.Equal(LauncherWait.None, sim.LauncherWaitOf(launcher));
        Assert.True(sim.TryLaunchCargo(launcher.Id));

        Station station = Assert.Single(session.System.Stations);
        Assert.Equal(session.StartPlanet, station.Planet);
        Assert.Equal(session.System.Start().Name + " Station", station.Name);
        Assert.Equal(Station.CenterOver(session.System.Start()), station.Center);
        Assert.True(sim.HasStation);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.StationCore));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.RocketFuel));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.LiquidOxygen));
        SimEvent launched = Assert.Single(events, e => e.Kind == SimEventKind.StationCoreLaunched);
        Assert.Equal(launcher.Id, launched.BuildingId);

        // It is a point of interest, after every layout point.
        PointOfInterest point = session.System.Points[^1];
        Assert.Equal(PointKind.Station, point.Kind);
        Assert.Equal(session.System.Start().Name + " Station", point.Name);
        Assert.Equal(session.System.Layout.Points.Count, point.Index);
        Assert.Equal(25_000, point.ArrivalRadius);
        Assert.Equal(session.StartPlanet, point.StationOf);
        Assert.Same(point, session.System.Point(session.System.Start().Name + " Station"));
    }

    [Fact]
    public void OneStationPerPlanet_ASecondCoreGoesUpAsCargo()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Deploy(session, sim, launcher);
        sim.Debug.SeedStockpile(ResourceType.StationCore, 1f);
        SeedFuel(sim);
        Assert.True(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.StationCore, 1f) }));
        StepTicks(session, 1);
        Assert.True(sim.TryLaunchCargo(launcher.Id));

        Station station = Assert.Single(session.System.Stations);
        Assert.Equal(1f, station.Amount(ResourceType.StationCore));
        Assert.Equal(70f, station.Free);
        Assert.Equal(session.System.Layout.Points.Count + 1, session.System.Points.Count);
    }

    [Fact]
    public void AStation_HoldsAHundredCargo_AndHasFiftyPower_FifteenDrawnByTheCore()
    {
        Assert.Equal(100f, Station.Capacity);
        Assert.Equal(50f, Station.PowerSupply);
        Assert.Equal(15f, Station.CoreDraw);
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Station station = Deploy(session, sim, launcher);
        Assert.Equal(0f, station.Used);
        Assert.Equal(100f, station.Free);
        Assert.Equal(15f, station.PowerDrawn);
        Assert.Equal(sim.HasStation ? 100f : 0f, sim.Station!.StationRoom);
    }

    [Fact]
    public void AManifest_IsUpToFourCarriableWholeLines_OfAtMostFiftyCargo()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        ResourceAmount[] five = new[] { ResourceType.Iron, ResourceType.Copper, ResourceType.Steel, ResourceType.Glass, ResourceType.Wood }
            .Select(t => new ResourceAmount(t, 1f)).ToArray();
        Assert.False(sim.SetManifest(launcher.Id, five));
        Assert.False(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 51f) }));
        Assert.False(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Water, 1f) }));
        Assert.False(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 1.5f) }));
        Assert.False(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 0f) }));
        Assert.False(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Engine, 3f) }));
        Assert.Empty(launcher.Manifest);

        // A resource named twice is one line; 100 Rocket Fuel weighs 50.
        Assert.True(sim.SetManifest(launcher.Id, new[]
        {
            new ResourceAmount(ResourceType.RocketFuel, 60f),
            new ResourceAmount(ResourceType.RocketFuel, 40f)
        }));
        Assert.Equal(new[] { new ResourceAmount(ResourceType.RocketFuel, 100f) }, launcher.Manifest);
        Assert.Equal(50f, Simulation.ManifestWeight(launcher));
    }

    [Fact]
    public void TheLauncher_LoadsItsManifestALineAtATime_AndAChangeReturnsWhatItDrops()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Deploy(session, sim, launcher);
        Assert.Equal(LauncherWait.NoManifest, sim.LauncherWaitOf(launcher));
        sim.SetManifest(launcher.Id, new[]
        {
            new ResourceAmount(ResourceType.Iron, 20f),
            new ResourceAmount(ResourceType.Wood, 20f)
        });
        sim.Debug.SeedStockpile(ResourceType.Iron, 12f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 30f);
        StepTicks(session, 2);

        // The Iron line is short, so the Wood line waits.
        Assert.Equal(12f, launcher.Payload[ResourceType.Iron]);
        Assert.False(launcher.Payload.ContainsKey(ResourceType.Wood));
        Assert.Equal(LauncherWait.Loading, sim.LauncherWaitOf(launcher));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Iron));

        sim.Debug.SeedStockpile(ResourceType.Iron, 10f);
        StepTicks(session, 2);
        Assert.Equal(20f, launcher.Payload[ResourceType.Iron]);
        Assert.Equal(20f, launcher.Payload[ResourceType.Wood]);
        Assert.Equal(2f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.Equal(30f, Simulation.PayloadWeight(launcher));
        Assert.Equal(LauncherWait.Fuel, sim.LauncherWaitOf(launcher));

        // Dropping the Wood and halving the Iron returns them in full.
        Assert.True(sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 10f) }));
        Assert.Equal(10f, launcher.Payload[ResourceType.Iron]);
        Assert.False(launcher.Payload.ContainsKey(ResourceType.Wood));
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.Equal(30f, SimTestHelpers.Stock(sim, ResourceType.Wood));
    }

    [Fact]
    public void ALaunch_TakesTheFuel_AndThePayloadReachesTheStationAtOnce()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Station station = Deploy(session, sim, launcher);
        sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Steel, 30f) });
        sim.Debug.SeedStockpile(ResourceType.Steel, 30f);
        SeedFuel(sim);
        StepTicks(session, 1);

        var events = new List<SimEvent>();
        sim.Happened += events.Add;
        Assert.True(sim.TryLaunchCargo(launcher.Id));

        Assert.Equal(30f, station.Amount(ResourceType.Steel));
        Assert.Empty(launcher.Payload);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.RocketFuel));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.LiquidOxygen));
        Assert.Equal(launcher.Id, Assert.Single(events, e => e.Kind == SimEventKind.CargoLaunched).BuildingId);
        Assert.False(sim.TryLaunchCargo(launcher.Id));
    }

    [Fact]
    public void OnRepeat_TheLauncherLaunchesWheneverItCan_UntilTheStationIsFull()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Station station = Deploy(session, sim, launcher);
        sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 30f) });
        sim.SetRepeatLaunch(launcher.Id, true);
        sim.Debug.SeedStockpile(ResourceType.Iron, 200f);
        SeedFuel(sim, launches: 10);
        StepTicks(session, 30);

        // Three payloads of 30 fit in 100; the fourth waits for room, loaded.
        Assert.Equal(90f, station.Amount(ResourceType.Iron));
        Assert.Equal(30f, launcher.Payload[ResourceType.Iron]);
        Assert.Equal(LauncherWait.StationFull, sim.LauncherWaitOf(launcher));
        Assert.Equal(700f, SimTestHelpers.Stock(sim, ResourceType.RocketFuel));
        Assert.Equal(80f, SimTestHelpers.Stock(sim, ResourceType.Iron));
    }

    [Fact]
    public void Switched_Off_Or_Offline_TheLauncherWaits()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        sim.Debug.SeedStockpile(ResourceType.StationCore, 1f);
        SeedFuel(sim);
        sim.SetBuildingEnabled(launcher.Id, false);
        Assert.Equal(LauncherWait.SwitchedOff, sim.LauncherWaitOf(launcher));
        Assert.False(sim.TryLaunchCargo(launcher.Id));
        sim.SetBuildingEnabled(launcher.Id, true);
        Assert.Equal(LauncherWait.None, sim.LauncherWaitOf(launcher));

        // One out of the HQ's reach is offline.
        Building far = sim.Debug.PlaceBuilding(BuildingType.CargoLauncher, 2, 80, Facing.North);
        Assert.False(far.Online);
        Assert.Equal(LauncherWait.Offline, sim.LauncherWaitOf(far));
    }

    [Fact]
    public void APlanetOnItsOwn_HasNoStation_AndCannotLaunchACore()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 200f);
        SimTestHelpers.Burners(sim, 1);
        Building launcher = SimTestHelpers.PlaceOnline(sim, BuildingType.CargoLauncher, 60, 14);
        sim.Debug.SeedStockpile(ResourceType.StationCore, 1f);
        SeedFuel(sim);
        Assert.False(sim.HasStation);
        Assert.Equal(LauncherWait.NoCore, sim.LauncherWaitOf(launcher));
    }

    [Fact]
    public void DestroyingALauncher_ReturnsWhatItsPadHolds()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Deploy(session, sim, launcher);
        sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 10f) });
        sim.Debug.SeedStockpile(ResourceType.Iron, 10f);
        StepTicks(session, 1);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.True(sim.TryDestroyBuilding(launcher.Id));
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.Iron));
    }

    /// <summary>A session in space with the start planet's station deployed (a debug deploy, as a launch would).</summary>
    private static Session InSpaceWithStation(out Station station)
    {
        Session session = StartTestHelpers.NewInSpace(1);
        station = session.System.AddStation(session.System.Start());
        return session;
    }

    [Fact]
    public void Docking_NeedsTheBerthNear_AndTheShipSlow()
    {
        using Session session = InSpaceWithStation(out Station station);
        StarSystem system = session.System;

        // From the launch point the station is 8 km off: too far.
        Assert.Null(system.DockableStation);
        Assert.False(system.TryDock());

        system.MoveShip(station.Berth + new Vector3(-250f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.Same(station, system.DockableStation);

        system.MoveShip(station.Berth + new Vector3(-250f, 0f, 0f), Quaternion.Identity, new Vector3(25f, 0f, 0f));
        Assert.Null(system.DockableStation);

        system.MoveShip(station.Berth + new Vector3(-350f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.Null(system.DockableStation);
    }

    [Fact]
    public void Docking_EasesIntoTheBerth_AndUndocking_EasesBackOut()
    {
        using Session session = InSpaceWithStation(out Station station);
        StarSystem system = session.System;
        system.MoveShip(station.Berth + new Vector3(-250f, 40f, 30f), Quaternion.Identity, new Vector3(5f, 0f, 0f));
        Assert.True(system.TryDock());
        Assert.Equal(DockState.Docking, system.Dock);
        Assert.Same(station, system.DockedAt);

        // No input while easing in: the throttle does nothing.
        system.Intent = new ShipIntent
        {
            ThrottleChange = 1f
        };
        StepTicks(session, 60);
        Assert.Equal(DockState.Docking, system.Dock);
        StepTicks(session, 61);
        Assert.Equal(DockState.Docked, system.Dock);
        Ship ship = system.Ship!;
        Assert.True(SpacePos.Distance(ship.Position, station.Berth) < 0.01);
        Assert.True(ship.Rotation.IsEqualApprox(Station.BerthRotation));
        Assert.Equal(0f, ship.Throttle);

        // Docked, it holds in the berth.
        StepTicks(session, 30);
        Assert.True(SpacePos.Distance(system.Ship!.Position, station.Berth) < 0.01);
        Assert.False(system.TryDock());

        system.Intent = default;
        Assert.True(system.TryUndock());
        Assert.Equal(DockState.Undocking, system.Dock);
        StepTicks(session, 91);
        Assert.Equal(DockState.None, system.Dock);
        Assert.Null(system.DockedAt);
        Assert.True(SpacePos.Distance(system.Ship!.Position, StarSystem.UndockPoint(station)) < 0.5);
        Assert.Equal(0f, system.Ship.Throttle);
        Assert.True(system.Ship.Velocity.Length() < 0.5f);
    }

    [Fact]
    public void ADockedShip_IgnoresTheCruiseDrive()
    {
        using Session session = InSpaceWithStation(out Station station);
        StarSystem system = session.System;
        system.MoveShip(station.Berth + new Vector3(-100f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        system.TryDock();
        system.Intent = new ShipIntent
        {
            Cruise = true
        };
        StepTicks(session, 3);
        Assert.Equal(CruiseState.Off, system.Cruise.State);
    }

    [Fact]
    public void StationsTheirStorage_ADockedShip_AndALaunchersState_SaveAndLoad()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Station station = Deploy(session, sim, launcher);
        station.Add(new[] { new ResourceAmount(ResourceType.Glass, 12f), new ResourceAmount(ResourceType.Wood, 8f) });
        sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 20f), new ResourceAmount(ResourceType.Glass, 4f) });
        sim.SetRepeatLaunch(launcher.Id, true);
        sim.Debug.SeedStockpile(ResourceType.Iron, 5f);
        StepTicks(session, 1);
        session.System.PlaceShipAtLaunch(ShipDef.Scout);
        session.System.MoveShip(station.Berth + new Vector3(-100f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        session.System.TryDock();
        for (int i = 0; i < 130; i++)
        {
            session.System.Step((float)Tick);
        }
        Assert.Equal(DockState.Docked, session.System.Dock);

        SaveFile read = SaveFormat.Read(SaveFormat.Write(new SaveFile
        {
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            },
            Sim = session.StartSim.Save(),
            Session = session.Save()
        }));
        using Session loaded = Session.FromSave(read.Sim, read.Session);

        Station again = Assert.Single(loaded.System.Stations);
        Assert.Equal(new[] { new ResourceAmount(ResourceType.Glass, 12f), new ResourceAmount(ResourceType.Wood, 8f) }, again.Storage);
        Assert.Equal(session.System.Start().Name + " Station", loaded.System.Points[^1].Name);
        Assert.Equal(DockState.Docked, loaded.System.Dock);
        Assert.Same(again, loaded.System.DockedAt);
        Assert.True(SpacePos.Distance(loaded.System.Ship!.Position, again.Berth) < 0.01);
        Assert.True(loaded.StartSim.HasStation);

        Building launcherAgain = loaded.StartSim.Buildings.Single(b => b.Type == BuildingType.CargoLauncher);
        Assert.Equal(launcher.Manifest, launcherAgain.Manifest);
        Assert.Equal(5f, launcherAgain.Payload[ResourceType.Iron]);
        Assert.True(launcherAgain.RepeatLaunch);
    }

    [Fact]
    public void AnOlderSave_LoadsWithNoStations()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        SessionSaveData data = session.Save();
        Assert.Null(data.Space!.Stations);
        Assert.Null(data.Space.DockedAt);
        using Session loaded = Session.FromSave(session.StartSim.Save(), data);
        Assert.Empty(loaded.System.Stations);
        Assert.Equal(loaded.System.Layout.Points.Count, loaded.System.Points.Count);
        Assert.Equal(DockState.None, loaded.System.Dock);
    }

    [Fact]
    public void LaunchesDuringACatchUp_ReachTheStation()
    {
        using Session session = WithLauncher(out Simulation sim, out Building launcher);
        Station station = Deploy(session, sim, launcher);
        sim.SetManifest(launcher.Id, new[] { new ResourceAmount(ResourceType.Iron, 10f) });
        sim.SetRepeatLaunch(launcher.Id, true);

        // Away in space: the planet pauses, so stock added meanwhile goes up only on the catch-up.
        foreach (ResourceAmount cost in Simulation.LaunchCost)
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        sim.Debug.PlaceBuilding(BuildingType.Shipyard, 44, 30, Facing.North);
        SimTestHelpers.Burners(sim, 2, x: 72, z: 6);
        Assert.True(session.TryLaunch());
        sim.Debug.SeedStockpile(ResourceType.Iron, 20f);
        SeedFuel(sim, launches: 2);
        StepTicks(session, 60);
        Assert.Equal(0f, station.Amount(ResourceType.Iron));

        session.System.MoveShip(session.System.Start().Center + new Vector3(0f, session.System.Start().Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(session.TryLand());
        session.CatchUp();
        Assert.Equal(20f, station.Amount(ResourceType.Iron));
    }
}
