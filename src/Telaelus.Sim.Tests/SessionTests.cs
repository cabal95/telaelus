using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>The session: launching, flying, landing, relaunching, starting in space, and saves.</summary>
public class SessionTests
{
    private const double Tick = 1.0 / 30.0;

    /// <summary>A session on the empty test map with a Shipyard and the whole ship bill in storage.</summary>
    private static Session ReadyToLaunch(out Building shipyard)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        foreach (ResourceAmount cost in Simulation.LaunchCost)
        {
            sim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        shipyard = sim.Debug.PlaceBuilding(BuildingType.Shipyard, 44, 12, Facing.North);
        return new Session(sim);
    }

    private static void IntoLandingZone(Session session)
    {
        StarSystem system = session.System;
        system.MoveShip(system.Start().Center + new Vector3(0f, system.Start().Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
    }

    private static bool StandsBeside(Simulation sim, Building building)
    {
        int x = (int)Mathf.Floor(sim.Player.Position.X);
        int z = (int)Mathf.Floor(sim.Player.Position.Z);
        bool inRing = x >= building.AnchorX - 1 && x <= building.AnchorX + building.Width
            && z >= building.AnchorZ - 1 && z <= building.AnchorZ + building.Depth;
        bool inside = x >= building.AnchorX && x < building.AnchorX + building.Width
            && z >= building.AnchorZ && z < building.AnchorZ + building.Depth;
        return inRing && !inside;
    }

    [Fact]
    public void Launch_TakesTheBill_AndPutsTheShipAtTheLaunchPoint()
    {
        using Session session = ReadyToLaunch(out _);
        var events = new List<SessionEvent>();
        session.Happened += events.Add;

        Assert.True(session.TryLaunch());

        Assert.Equal(Location.Space, session.Location);
        Assert.Equal(1, session.Planet.ShipsLaunched);
        Assert.Equal(0f, SimTestHelpers.Stock(session.Planet, ResourceType.HullSection));
        Assert.NotNull(session.System.Ship);
        Assert.Equal(session.System.LaunchPoint(), session.System.Ship!.Position);
        Assert.Equal(new[] { SessionEvent.Launched }, events);
    }

    [Fact]
    public void OnlyTheContextThePlayerIsIn_Steps()
    {
        using Session session = ReadyToLaunch(out _);
        float timeOfDay = session.Planet.TimeOfDay;

        session.Step(Tick);
        Assert.NotEqual(timeOfDay, session.Planet.TimeOfDay);
        Assert.Equal(0, session.System.Ticks);

        session.TryLaunch();
        timeOfDay = session.Planet.TimeOfDay;
        for (int i = 0; i < 30; i++)
        {
            session.Step(Tick);
        }
        Assert.Equal(timeOfDay, session.Planet.TimeOfDay);
        Assert.Equal(30, session.System.Ticks);
    }

    /// <summary>Like <see cref="ReadyToLaunch"/>, with a Smelter working Iron Ore with Coal, so the stock moves while the player is away.</summary>
    private static Session Smelting()
    {
        Session session = ReadyToLaunch(out _);
        Simulation sim = session.Planet;
        sim.Debug.SeedStockpile(ResourceType.IronOre, 100f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 50f);
        SimTestHelpers.Order(sim, sim.Debug.PlaceBuilding(BuildingType.Smelter, SimTestHelpers.ClearX, SimTestHelpers.ClearZ, Facing.North));
        return session;
    }

    private static void StepTicks(Session session, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            session.Step(Tick);
        }
    }

    [Fact]
    public void TheSessionsTicks_CountInBothContexts()
    {
        using Session session = ReadyToLaunch(out _);

        StepTicks(session, 10);
        session.TryLaunch();
        StepTicks(session, 20);

        Assert.Equal(30, session.Ticks);
        Assert.Equal(10, session.PlanetLeftAt);
        Assert.Equal(20, session.AwayTicks);
    }

    [Fact]
    public void ALandingAfterFiveMinutes_CatchesUpTheFiveMinutes_AsIfThePlanetHadRunOnItsOwn()
    {
        const int fiveMinutes = 5 * 60 * 30;
        using Session away = Smelting();
        using Session stayed = Smelting();
        var events = new List<SessionEvent>();
        away.Happened += events.Add;

        away.TryLaunch();
        StepTicks(away, fiveMinutes);
        IntoLandingZone(away);
        float timeOfDay = away.Planet.TimeOfDay;
        Assert.True(away.TryLand());

        // Landed, but the planet owes the five minutes: it waits for the catch-up, and the landing is not done.
        Assert.Equal(Location.Planet, away.Location);
        Assert.Equal(fiveMinutes, away.CatchUpTicks);
        Assert.Equal(new[] { SessionEvent.Launched }, events);
        away.Step(Tick);
        Assert.Equal(timeOfDay, away.Planet.TimeOfDay);
        Assert.False(away.CanLand);

        float progress = 0f;
        AwayReport report = away.CatchUp(p => progress = p)!;

        Assert.Equal(1f, progress);
        Assert.Equal(new[] { SessionEvent.Launched, SessionEvent.Landed }, events);
        Assert.Equal(0, away.CatchUpTicks);
        Assert.Null(away.PlanetLeftAt);
        Assert.Equal(1, away.Planet.ShipsLanded);
        Assert.Equal(fiveMinutes, report.AwayTicks);
        Assert.Equal(fiveMinutes, report.CaughtUpTicks);

        // The same base that never left, stepped five minutes on the ground, matches.
        stayed.TryLaunch();
        IntoLandingZone(stayed);
        stayed.TryLand();
        StepTicks(stayed, fiveMinutes);
        Assert.Equal(stayed.Planet.TimeOfDay, away.Planet.TimeOfDay);
        Assert.Equal(stayed.Planet.Stockpile, away.Planet.Stockpile);

        // The report: Iron rose (listed first), Iron Ore and Coal fell, and the first Iron was a discovery.
        float iron = SimTestHelpers.Stock(away.Planet, ResourceType.Iron);
        Assert.True(iron > 0f);
        Assert.Equal((ResourceType.Iron, iron), report.StockChanges[0]);
        Assert.Contains(report.StockChanges, c => c.Type == ResourceType.IronOre && c.Change < 0f);
        Assert.Contains(report.StockChanges, c => c.Type == ResourceType.Coal && c.Change < 0f);
        Assert.Contains(report.Events, e => e.Kind == SimEventKind.Discovered && e.Resource == ResourceType.Iron);
    }

    [Fact]
    public void ALandingAfterFourGameDays_CatchesUpOnlyTheCap()
    {
        int fourDays = (int)(4 * Simulation.DayLength) * Session.TicksPerSecond;
        using Session session = ReadyToLaunch(out _);
        session.TryLaunch();
        StepTicks(session, fourDays);
        IntoLandingZone(session);
        session.TryLand();

        Assert.Equal(Session.CatchUpCap, session.CatchUpTicks);
        AwayReport report = session.CatchUp()!;
        Assert.Equal(fourDays, report.AwayTicks);
        Assert.Equal(54_000, report.CaughtUpTicks);
    }

    [Fact]
    public void AwayTime_SurvivesASaveAndLoadInSpace()
    {
        using Session session = ReadyToLaunch(out _);
        session.TryLaunch();
        StepTicks(session, 300);

        var file = new SaveFile
        {
            Sim = session.Planet.Save(),
            Session = session.Save(),
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            }
        };
        SaveFile read = SaveFormat.Read(SaveFormat.Write(file));
        using Session loaded = Session.FromSave(read.Sim, read.Session);
        StepTicks(loaded, 300);
        IntoLandingZone(loaded);
        loaded.TryLand();

        Assert.Equal(600, loaded.CatchUpTicks);
    }

    [Fact]
    public void AGameStartedInSpace_CatchesUpFromItsStart()
    {
        using Session session = StartTestHelpers.NewInSpace(5);
        StepTicks(session, 60);
        IntoLandingZone(session);
        session.TryLand();

        Assert.Equal(60, session.CatchUpTicks);
        Assert.NotNull(session.CatchUp());
        Assert.True(session.Scouting);
    }

    [Fact]
    public void Landing_NeedsTheLandingZone_ThenParksTheShip_BesideTheShipyard()
    {
        using Session session = ReadyToLaunch(out Building shipyard);
        session.Planet.Debug.TeleportPlayer(10f, 10f);
        session.TryLaunch();

        Assert.False(session.CanLand);
        Assert.False(session.TryLand());

        IntoLandingZone(session);
        Assert.True(session.TryLand());

        Assert.Equal(Location.Planet, session.Location);
        Assert.Null(session.System.Ship);
        Assert.Equal(1, session.Planet.ShipsLanded);
        Assert.True(StandsBeside(session.Planet, shipyard), $"player at {session.Planet.Player.Position}");
    }

    [Fact]
    public void ALandedShip_RelaunchesForItsFuelOnly()
    {
        using Session session = ReadyToLaunch(out _);
        session.TryLaunch();
        IntoLandingZone(session);
        session.TryLand();

        Assert.True(session.Planet.NextLaunchIsRelaunch);
        Assert.False(session.CanLaunch);
        foreach (ResourceAmount cost in Simulation.RelaunchCost)
        {
            session.Planet.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        Assert.True(session.TryLaunch());

        Assert.Equal(2, session.Planet.ShipsLaunched);
        Assert.Equal(0, session.Planet.ShipsLanded);
        Assert.Equal(0f, SimTestHelpers.Stock(session.Planet, ResourceType.RocketFuel));
        Assert.Equal(Location.Space, session.Location);
    }

    [Fact]
    public void AGameStartedInSpace_LeavesHomeUnclaimed_ScoutsItOnLanding_AndTheKitSettlesIt()
    {
        using Session session = StartTestHelpers.NewInSpace(5);
        using Session onPlanet = StartTestHelpers.NewOnPlanet(5);

        Assert.Equal(Location.Space, session.Location);
        Assert.Equal(0, session.Planet.ShipsLaunched);
        Assert.Empty(session.Planet.Buildings);
        Assert.True(session.Planet.Scouting);
        Assert.Equal(onPlanet.Planet.SpawnPoint, session.Planet.SpawnPoint);
        // The same world, seen from the hovering ship's wider sight.
        Assert.Equal(onPlanet.Planet.World.Seed, session.Planet.World.Seed);
        Assert.True(session.Planet.ExploredCount > onPlanet.Planet.ExploredCount);
        Assert.Equal(1f, session.Hold.Amount(ResourceType.OutpostKit));
        Assert.Equal(session.System.LaunchPoint(), session.System.Ship!.Position);

        IntoLandingZone(session);
        Assert.True(session.TryLand());
        session.CatchUp();
        Assert.Equal(0, session.Current);
        Assert.True(session.Scouting);
        Assert.Equal(session.Planet.SpawnPoint.X, session.Planet.Player.Position.X, 3);
        Assert.Equal(session.Planet.SpawnPoint.Z, session.Planet.Player.Position.Z, 3);

        (int x, int z) = session.Planet.KitSpotNear(session.Planet.Player.Position, Facing.South)!.Value;
        Building hq = session.DeployOutpostKit(x, z, Facing.South)!;

        Assert.Equal(BuildingType.Hq, hq.Type);
        Assert.False(session.Scouting);
        Assert.Equal(2, session.Planet.Buildings.Count);
        Assert.NotNull(session.Planet.ShipPad);
        Assert.Equal(0f, session.Hold.Amount(ResourceType.OutpostKit));
    }

    [Fact]
    public void ASaveInSpace_LoadsInSpace_WithTheSameShip()
    {
        using Session session = ReadyToLaunch(out _);
        session.TryLaunch();
        session.System.Intent = new ShipIntent { ThrottleChange = 1f, Turn = new Vector3(0.3f, 0.5f, 0f) };
        for (int i = 0; i < 45; i++)
        {
            session.Step(Tick);
        }
        Ship flown = session.System.Ship!;

        SaveFile file = SaveFormat.Read(SaveFormat.Write(new SaveFile
        {
            Sim = session.Planet.Save(),
            Session = session.Save(),
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            }
        }));
        using Session loaded = Session.FromSave(file.Sim, file.Session);

        Assert.Equal(Location.Space, loaded.Location);
        Ship ship = loaded.System.Ship!;
        Assert.Equal(flown.Position, ship.Position);
        Assert.True(flown.Rotation.IsEqualApprox(ship.Rotation));
        Assert.Equal(flown.Velocity, ship.Velocity);
        Assert.Equal(flown.Throttle, ship.Throttle);
        Assert.Equal(1, loaded.Planet.ShipsLaunched);

        // Landing after the load catches up the 45 ticks flown before the save, and still stands the
        // character by the Shipyard it left from.
        IntoLandingZone(loaded);
        Assert.True(loaded.TryLand());
        Assert.Equal(45, loaded.CatchUpTicks);
        loaded.CatchUp();
        Assert.Equal(1, loaded.Planet.ShipsLanded);
    }

    [Fact]
    public void ASaveWithoutASessionSection_LoadsOnThePlanet()
    {
        using Session session = ReadyToLaunch(out _);
        SaveFile file = SaveFormat.Read(SaveFormat.Write(new SaveFile
        {
            Sim = session.Planet.Save(),
            Header = new SaveHeader
            {
                SaveVersion = SaveFormat.Version
            }
        }));

        using Session loaded = Session.FromSave(file.Sim, file.Session);

        Assert.Null(file.Session);
        Assert.Equal(Location.Planet, loaded.Location);
        Assert.Null(loaded.System.Ship);
        Assert.Equal(0, loaded.Planet.ShipsLanded);
    }

    [Fact]
    public void AdvancingTheClock_InSpace_GrowsTheAwayTime_AndMovesNothing()
    {
        using Session session = StartTestHelpers.NewInSpace(1);
        SpacePos ship = session.System.Ship!.Position;
        long systemTicks = session.System.Ticks;

        session.AdvanceClock(2100);

        Assert.Equal(2100 * Session.TicksPerSecond, session.AwayTicks);
        Assert.Equal(ship, session.System.Ship!.Position);
        Assert.Equal(systemTicks, session.System.Ticks);

        using Session onPlanet = StartTestHelpers.NewOnPlanet(1);
        Assert.Throws<System.InvalidOperationException>(() => onPlanet.AdvanceClock(10));
    }
}
