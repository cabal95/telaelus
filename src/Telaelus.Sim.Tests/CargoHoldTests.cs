using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The ship's cargo hold, moving goods on planets and at stations, upgrades, and the speed they set.</summary>
public class CargoHoldTests
{
    private const double Tick = 1.0 / 30.0;

    private static readonly int Seed = Enumerable.Range(1, 200).First(seed =>
    {
        using var system = new StarSystem(seed);
        return system.PlanetBodies.Any(p => p != system.Start() && p.Landable);
    });

    /// <summary>A session on an empty map with the ship landed beside the HQ.</summary>
    private static Session ShipBesideHq(out Simulation sim)
    {
        sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.LandShip(null);
        return new Session(sim);
    }

    /// <summary>A new game in space with the start planet's station, the ship docked at it.</summary>
    private static Session DockedAtHome(out Station station)
    {
        Session session = StartTestHelpers.NewInSpace(1);
        // The "In space" start's Outpost Kit is not part of these tests.
        session.Hold.Take(ResourceType.OutpostKit, 1f);
        station = session.System.AddStation(session.System.Start());
        session.System.MoveShip(station.Berth + new Vector3(-100f, 0f, 0f), Quaternion.Identity, Vector3.Zero);
        Assert.True(session.System.TryDock());
        StepTicks(session, 130);
        Assert.Equal(DockState.Docked, session.System.Dock);
        return session;
    }

    private static void StepTicks(Session session, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            session.Step(Tick);
        }
    }

    private static void SeedBill(Station station, ShipUpgrade upgrade, int level)
    {
        station.Add(ShipUpgrades.LevelsOf(upgrade)[level - 1].Bill);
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

    [Fact]
    public void TheHold_HasRoomInWholeUnitsByHoldWeight_InTheOrderLoaded()
    {
        var hold = new CargoHold(25f);
        Assert.Equal(25f, hold.RoomFor(ResourceType.Iron));
        Assert.Equal(50f, hold.RoomFor(ResourceType.Wood));
        Assert.Equal(100f, hold.RoomFor(ResourceType.Circuit));
        Assert.Equal(8f, hold.RoomFor(ResourceType.SteelBeam));
        Assert.Equal(0f, hold.RoomFor(ResourceType.Water));

        hold.Add(ResourceType.Wood, 10f);
        hold.Add(ResourceType.Iron, 3f);
        hold.Add(ResourceType.Wood, 2f);
        Assert.Equal(new[] { new ResourceAmount(ResourceType.Wood, 12f), new ResourceAmount(ResourceType.Iron, 3f) }, hold.Items);
        Assert.Equal(9f, hold.Used);
        Assert.Equal(16f, hold.Free);

        Assert.Equal(12f, hold.Take(ResourceType.Wood, 50f));
        Assert.Equal(new[] { new ResourceAmount(ResourceType.Iron, 3f) }, hold.Items);
    }

    [Fact]
    public void TheScout_Holds25_AndReachesItsTopSpeedAtTodaysAcceleration()
    {
        Assert.Equal(25f, ShipDef.Scout.HoldCapacity);
        Assert.Equal(250f, ShipDef.Scout.TopSpeed);
        Assert.Equal(30f, ShipDef.Scout.ForwardAccel, 3);

        using Session session = StartTestHelpers.NewInSpace(1);
        Assert.Equal(25f, session.Hold.Capacity);
        Assert.Equal(ShipDef.Scout, session.System.Ship!.Def);
    }

    [Fact]
    public void OnAPlanet_LoadingTakesOnlyWholeUnitsStorageHas_AndWhatFits()
    {
        using Session session = ShipBesideHq(out Simulation sim);
        Assert.NotNull(sim.ShipStandsAt);
        Assert.True(session.HoldOnPlanet);
        sim.Debug.SeedStockpile(ResourceType.Wood, 7.6f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 40f);

        Assert.Equal(7f, session.LoadHold(ResourceType.Wood, 100f));
        Assert.Equal(0.6f, sim.Stockpile[ResourceType.Wood], 3);
        Assert.Equal(21f, session.LoadHold(ResourceType.Iron, 100f));
        Assert.Equal(19f, sim.Stockpile[ResourceType.Iron]);
        Assert.Equal(0f, session.LoadHold(ResourceType.Iron, 1f));
        Assert.Equal(0.5f, session.Hold.Free, 3);

        Assert.Equal(5f, session.UnloadHold(ResourceType.Iron, 5f));
        Assert.Equal(24f, sim.Stockpile[ResourceType.Iron]);
        Assert.Equal(16f, session.Hold.Amount(ResourceType.Iron));
    }

    [Fact]
    public void OnAPlanet_UnloadingLeavesAboardWhatStorageHasNoRoomFor()
    {
        using Session session = ShipBesideHq(out Simulation sim);
        sim.Debug.SeedStockpile(ResourceType.Iron, 20f);
        session.LoadHold(ResourceType.Iron, 20f);
        sim.Debug.SeedStockpile(ResourceType.Glass, sim.CargoPool - sim.CargoUsed - 8f);

        Assert.Equal(8f, session.UnloadEverything());
        Assert.Equal(12f, session.Hold.Amount(ResourceType.Iron));
        Assert.Equal(0f, sim.RoomFor(ResourceType.Iron), 3);
    }

    [Fact]
    public void NothingMoves_WithNoShipStanding_OrInFlight()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Iron, 10f);
        using var onPlanet = new Session(sim);
        Assert.Null(sim.ShipStandsAt);
        Assert.Equal(0f, onPlanet.LoadHold(ResourceType.Iron, 5f));

        using Session flying = StartTestHelpers.NewInSpace(1);
        Station station = flying.System.AddStation(flying.System.Start());
        station.Add(new[] { new ResourceAmount(ResourceType.Iron, 10f) });
        flying.Hold.Add(ResourceType.Glass, 2f);
        Assert.Null(flying.DockedStation);
        Assert.Equal(0f, flying.LoadFromStation(ResourceType.Iron, 5f));
        Assert.Equal(0f, flying.UnloadToStation(ResourceType.Glass, 2f));
        Assert.Equal(0f, flying.LoadHold(ResourceType.Iron, 5f));
        Assert.Equal(0f, flying.UnloadEverything());
    }

    [Fact]
    public void AtAStation_GoodsMoveWhileDocked_WithinTheHoldAndTheStationsRoom()
    {
        using Session session = DockedAtHome(out Station station);
        station.Add(new[] { new ResourceAmount(ResourceType.SteelBeam, 10f) });

        Assert.Equal(8f, session.LoadFromStation(ResourceType.SteelBeam, 10f));
        Assert.Equal(2f, station.Amount(ResourceType.SteelBeam));
        Assert.Equal(24f, session.Hold.Used);

        station.Add(new[] { new ResourceAmount(ResourceType.Iron, 88f) });
        Assert.Equal(6f, station.Free);
        Assert.Equal(2f, session.UnloadToStation(ResourceType.SteelBeam, 8f));
        Assert.Equal(6f, session.Hold.Amount(ResourceType.SteelBeam));
        Assert.Equal(0f, station.Free);
    }

    [Fact]
    public void TheHold_GoesWithTheShip_ThroughLandingLaunchingAndSaving()
    {
        using Session session = StartTestHelpers.NewInSpace(Seed);
        PlanetBody planet = session.System.PlanetBodies.First(p => p != session.System.Start() && p.Landable);
        session.System.MoveShip(planet.Center + new Vector3(0f, (float)planet.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
        session.Hold.Add(ResourceType.Glass, 4f);
        Assert.True(session.TryLand());
        Simulation outpost = session.Planet;
        (int x, int z) = outpost.KitSpotNear(outpost.Player.Position, Facing.South)!.Value;
        Assert.NotNull(session.DeployOutpostKit(x, z, Facing.South));
        Assert.Same(outpost.ShipPad, outpost.ShipStandsAt);

        Assert.Equal(4f, session.UnloadHold(ResourceType.Glass, 4f));
        Assert.Equal(4f, outpost.Stockpile[ResourceType.Glass]);
        Assert.Equal(20f, session.LoadHold(ResourceType.Iron, 20f));
        Assert.True(session.TryLaunch());
        Assert.Equal(20f, session.Hold.Amount(ResourceType.Iron));

        using Session loaded = SaveAndLoad(session);
        Assert.Equal(new[] { new ResourceAmount(ResourceType.Iron, 20f) }, loaded.Hold.Items);
    }

    [Fact]
    public void Fitting_TakesTheBillFromTheDockedStation_ALevelAtATime_AndChangesTheShipAtOnce()
    {
        using Session session = DockedAtHome(out Station station);
        Assert.False(session.CanFit(ShipUpgrade.CargoRacks));
        Assert.False(session.TryFit(ShipUpgrade.CargoRacks));

        SeedBill(station, ShipUpgrade.CargoRacks, 1);
        Assert.True(session.TryFit(ShipUpgrade.CargoRacks));
        Assert.Empty(station.Storage);
        Assert.Equal(1, session.Upgrades.Level(ShipUpgrade.CargoRacks));
        Assert.Equal(50f, session.Hold.Capacity);

        SeedBill(station, ShipUpgrade.CargoRacks, 2);
        Assert.True(session.TryFit(ShipUpgrade.CargoRacks));
        Assert.Equal(75f, session.Hold.Capacity);
        Assert.Null(session.Upgrades.Next(ShipUpgrade.CargoRacks));
        SeedBill(station, ShipUpgrade.CargoRacks, 2);
        Assert.False(session.TryFit(ShipUpgrade.CargoRacks));

        SeedBill(station, ShipUpgrade.Thrusters, 1);
        Assert.True(session.TryFit(ShipUpgrade.Thrusters));
        Assert.Equal(312.5f, session.System.Ship!.Def.TopSpeed);
        Assert.Equal(37.5f, session.System.Ship.Def.ForwardAccel, 3);
        SeedBill(station, ShipUpgrade.Thrusters, 2);
        Assert.True(session.TryFit(ShipUpgrade.Thrusters));
        Assert.Equal(375f, session.System.Ship.Def.TopSpeed);
        Assert.Equal(45f, session.System.Ship.Def.ForwardAccel, 3);
    }

    [Fact]
    public void FittingNeedsTheShipDocked()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        Station station = session.System.AddStation(session.System.Start());
        SeedBill(station, ShipUpgrade.Thrusters, 1);
        Assert.False(session.TryFit(ShipUpgrade.Thrusters));
        Assert.Equal(0, session.Upgrades.Level(ShipUpgrade.Thrusters));
    }

    [Fact]
    public void Upgrades_SaveAndLoad_AndTheLoadedShipIsFitted()
    {
        using Session session = DockedAtHome(out Station station);
        SeedBill(station, ShipUpgrade.CargoRacks, 1);
        SeedBill(station, ShipUpgrade.Thrusters, 1);
        session.TryFit(ShipUpgrade.CargoRacks);
        session.TryFit(ShipUpgrade.Thrusters);

        using Session loaded = SaveAndLoad(session);
        Assert.Equal(1, loaded.Upgrades.Level(ShipUpgrade.CargoRacks));
        Assert.Equal(1, loaded.Upgrades.Level(ShipUpgrade.Thrusters));
        Assert.Equal(50f, loaded.Hold.Capacity);
        Assert.Equal(312.5f, loaded.System.Ship!.Def.TopSpeed);

        // A launch after loading flies the fitted ship too.
        Assert.Equal(312.5f, loaded.ShipDef.TopSpeed);
    }

    [Fact]
    public void AnOlderSave_LoadsWithAnEmptyHold_AndNoUpgrades()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        session.Hold.Take(ResourceType.OutpostKit, 1f);
        SessionSaveData data = session.Save();
        Assert.Null(data.Hold);
        Assert.Null(data.Upgrades);
        using Session loaded = Session.FromSave(session.StartSim.Save(), data);
        Assert.Empty(loaded.Hold.Items);
        Assert.Equal(25f, loaded.Hold.Capacity);
        Assert.Equal(0, loaded.Upgrades.Level(ShipUpgrade.Thrusters));
    }

    [Fact]
    public void TheCruiseDrive_ScalesWithTheTopSpeed_AndThrustersTwo_IsTodaysSpeed()
    {
        ShipDef scout = ShipDef.Scout;
        var upgrades = new ShipUpgrades();
        upgrades.Load(ShipUpgrade.Thrusters, 2);
        ShipDef fast = scout.With(upgrades);

        Assert.Equal(1e6 / 6, CruiseDrive.SpeedFor(1e6, scout), 3);
        Assert.Equal(1_350, CruiseDrive.SpeedFor(10, scout), 3);
        Assert.Equal(2e9, CruiseDrive.SpeedFor(1e14, scout), 1);

        // Today's numbers: the distance over 4 s, between 2,025 and 3e9 m/s.
        Assert.Equal(1e6 / 4, CruiseDrive.SpeedFor(1e6, fast), 3);
        Assert.Equal(2_025, CruiseDrive.SpeedFor(10, fast), 3);
        Assert.Equal(3e9, CruiseDrive.SpeedFor(1e14, fast), 1);
    }
}
