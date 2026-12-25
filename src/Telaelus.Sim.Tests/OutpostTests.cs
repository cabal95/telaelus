using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>Outposts: scouting new planets, deploying the Outpost Kit, Landing Pads, several planets in a session, and planet kinds on the ground.</summary>
public class OutpostTests
{
    private const double Tick = 1.0 / 30.0;

    /// <summary>The first seed whose system has a landable planet besides the start planet.</summary>
    private static readonly int Seed = Enumerable.Range(1, 200).First(seed =>
    {
        using var system = new StarSystem(seed);
        return system.PlanetBodies.Any(p => p != system.Start() && p.Landable);
    });

    /// <summary>A new game in space, with the ship in the landing zone of the first landable planet besides the start planet.</summary>
    private static Session OverOutpost(out PlanetBody planet)
    {
        Session session = StartTestHelpers.NewInSpace(Seed);
        planet = session.System.PlanetBodies.First(p => p != session.System.Start() && p.Landable);
        Over(session, planet);
        return session;
    }

    private static void Over(Session session, PlanetBody planet)
    {
        session.System.MoveShip(planet.Center + new Vector3(0f, (float)planet.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
    }

    private static void StepTicks(Session session, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            session.Step(Tick);
        }
    }

    /// <summary>Lands on a new planet and deploys the kit the "In space" start carries, at the nearest spot to the spawn that takes it.</summary>
    private static Building LandAndFound(Session session)
    {
        Assert.True(session.TryLand());
        Assert.True(session.Scouting);
        (int x, int z) = session.Planet.KitSpotNear(session.Planet.Player.Position, Facing.South)!.Value;
        return session.DeployOutpostKit(x, z, Facing.South)!;
    }

    private static void LandAndCatchUp(Session session)
    {
        Assert.True(session.TryLand());
        session.CatchUp();
    }

    [Fact]
    public void EveryLandablePlanet_HasALandingZone_AndNoOtherDoes()
    {
        int landable = 0;
        int other = 0;
        foreach (int seed in Enumerable.Range(1, 12))
        {
            using Session session = StartTestHelpers.NewInSpace(seed);
            foreach (PlanetBody planet in session.System.PlanetBodies)
            {
                Over(session, planet);
                if (planet.Landable)
                {
                    Assert.Equal(planet, session.LandingPlanet);
                    Assert.True(session.CanLand);
                    landable++;
                }
                else
                {
                    Assert.Null(session.LandingPlanet);
                    Assert.False(session.CanLand);
                    other++;
                }
            }
        }
        Assert.True(landable > 12 && other > 0, $"{landable} landable, {other} not");
    }

    [Fact]
    public void AFirstLanding_Scouts_OverTheSpawn_WithNoBase_AndUsesNoKit()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        Simulation start = session.StartSim;

        Assert.Null(session.CannotLand);
        Assert.True(session.TryLand());

        Assert.Equal(0, session.CatchUpTicks);
        Assert.Equal(Location.Planet, session.Location);
        Assert.Equal(planet.Index, session.Current);
        Simulation outpost = session.Planet;
        Assert.NotSame(start, outpost);
        Assert.True(session.Scouting);
        Assert.True(outpost.Scouting);
        Assert.False(outpost.IsOutpost);
        Assert.Empty(outpost.Buildings);
        Assert.DoesNotContain(outpost.Stockpile, p => p.Value > 0f);
        Assert.Equal(outpost.SpawnPoint.X, outpost.Player.Position.X, 3);
        Assert.Equal(outpost.SpawnPoint.Z, outpost.Player.Position.Z, 3);
        Assert.Equal(1f, session.Hold.Amount(ResourceType.OutpostKit));
        Assert.Equal(Session.PlanetSeed(session.System.Key, planet.Index), outpost.World.Seed);
        Assert.Equal(Session.PlanetDefOf(planet).Name, outpost.Planet.Name);
        Assert.Null(outpost.ShipStandsAt);
        Assert.False(session.HoldOnPlanet);
        Assert.True(start.Scouting, "an \"In space\" start leaves the start planet unclaimed too");
    }

    [Fact]
    public void DeployingTheKit_PlacesTheHqAndItsPad_StocksIt_LandsTheShip_AndUsesTheKit()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        session.TryLand();
        Simulation outpost = session.Planet;
        var heard = new List<SimEvent>();
        outpost.Happened += heard.Add;
        (int x, int z) = outpost.KitSpotNear(outpost.Player.Position, Facing.South)!.Value;

        Assert.True(session.CanDeployOutpostKit(x, z, Facing.South));
        Building hq = session.DeployOutpostKit(x, z, Facing.South)!;

        Assert.Equal(BuildingType.Hq, hq.Type);
        Assert.Equal((x, z), (hq.AnchorX, hq.AnchorZ));
        Building pad = Assert.Single(outpost.Buildings, b => b.Type == BuildingType.LandingPad);
        Assert.Equal(Simulation.KitPadAnchor(x, z, Facing.South), (pad.AnchorX, pad.AnchorZ));
        Assert.Equal(2, outpost.Buildings.Count);
        Assert.True(hq.Built && pad.Built);
        Assert.Same(pad, outpost.ShipPad);
        Assert.True(outpost.Player.Position.DistanceTo(pad.Position) < 8f);
        Assert.True(outpost.IsOutpost);
        Assert.False(outpost.Scouting);
        Assert.False(session.Scouting);
        Assert.Equal(0f, session.Hold.Amount(ResourceType.OutpostKit));
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            float want = Simulation.KitStock.Where(a => a.Type == type).Sum(a => a.Amount);
            Assert.Equal(want, outpost.Stockpile.GetValueOrDefault(type));
        }
        Assert.Equal(new[] { 50f, 50f, 35f }, Simulation.KitStock.Select(a => a.Amount));
        SimEvent founded = Assert.Single(heard, e => e.Kind == SimEventKind.OutpostFounded);
        Assert.Equal(hq.Id, founded.BuildingId);
        Assert.True(session.HoldOnPlanet);
    }

    [Fact]
    public void WithNoKitAboard_NothingCanBeDeployed_ButThePlanetCanStillBeScouted()
    {
        using Session session = OverOutpost(out _);
        session.Hold.Take(ResourceType.OutpostKit, 1f);
        Assert.True(session.TryLand());
        Simulation outpost = session.Planet;
        (int x, int z) = outpost.KitSpotNear(outpost.Player.Position, Facing.South)!.Value;

        Assert.False(session.HasOutpostKit);
        Assert.True(outpost.CanDeployOutpostKit(x, z, Facing.South));
        Assert.False(session.CanDeployOutpostKit(x, z, Facing.South));
        Assert.Null(session.DeployOutpostKit(x, z, Facing.South));
        Assert.Empty(outpost.Buildings);
        Assert.True(session.Scouting);
    }

    [Fact]
    public void TheKit_NeedsBothFootprintsExploredAndClear()
    {
        using Session session = OverOutpost(out _);
        session.TryLand();
        Simulation outpost = session.Planet;
        (int x, int z) = outpost.KitSpotNear(outpost.Player.Position, Facing.South)!.Value;

        // Far under the fog.
        Assert.False(session.CanDeployOutpostKit(x + 400, z, Facing.South));
        // Where the pad's footprint would run into a building already there (debug-placed).
        (int padX, int padZ) = Simulation.KitPadAnchor(x, z, Facing.South);
        outpost.Debug.PlaceBuilding(BuildingType.Smelter, padX, padZ, Facing.South);
        Assert.False(session.CanDeployOutpostKit(x, z, Facing.South));
    }

    [Theory]
    [InlineData(Facing.North)]
    [InlineData(Facing.East)]
    [InlineData(Facing.South)]
    [InlineData(Facing.West)]
    public void ThePadSits_ThreeCellsOffTheHq_CenteredOnItsSide_AndTurnsWithIt(Facing facing)
    {
        (int w, int d) = BuildingDefs.For(BuildingType.Hq).Footprint(facing);
        (int pw, int pd) = BuildingDefs.For(BuildingType.LandingPad).Footprint(facing);
        (int px, int pz) = Simulation.KitPadAnchor(100, 100, facing);

        int gapX = Math.Max(px - (100 + w), 100 - (px + pw));
        int gapZ = Math.Max(pz - (100 + d), 100 - (pz + pd));
        // Off one side by the gap, and overlapping the other axis (centered on the side).
        Assert.Equal(Simulation.KitPadGap, Math.Max(gapX, gapZ));
        Assert.True(Math.Min(gapX, gapZ) < 0);
        if (facing == Facing.South)
        {
            Assert.Equal(100 + w + Simulation.KitPadGap, px);
        }
    }

    [Fact]
    public void TheShip_FliesStraightOverAnyGround_IntoTheFog_AtTwiceWalkingSpeed_SeeingFarther()
    {
        using Session session = OverOutpost(out _);
        session.TryLand();
        Simulation outpost = session.Planet;
        Vector3 start = outpost.Player.Position;
        int explored = outpost.ExploredCount;

        Assert.Equal(Simulation.SightRadius * 1.5f, outpost.Sight);
        Assert.Equal(Simulation.ScoutSpeed, 2f * outpost.Player.Speed);
        Assert.True(outpost.WalkTo(start.X + 600f, start.Z));
        StepTicks(session, 30);

        Vector3 after = outpost.Player.Position;
        Assert.Equal(Simulation.ScoutSpeed, after.X - start.X, 0.01f);
        Assert.Equal(start.Z, after.Z, 0.01f);
        StepTicks(session, 30 * 49);
        Assert.Equal(start.X + 600f, outpost.Player.Position.X, 0.01f);
        Assert.False(outpost.Player.Walking);
        Assert.True(outpost.ExploredCount > explored);
        // A cell 1.4 sights (on foot) out from where it stopped has been seen.
        Vector3 end = outpost.Player.Position;
        (int cx, int cz) = Simulation.CellAt(end.X, end.Z + Simulation.SightRadius * 1.4f);
        Assert.True(outpost.IsExplored(Simulation.MapCellOf(cx), Simulation.MapCellOf(cz)));
    }

    [Fact]
    public void WhileScouting_NothingIsBuiltOrHarvested()
    {
        using Session session = OverOutpost(out _);
        session.TryLand();
        Simulation outpost = session.Planet;
        outpost.Debug.SeedStockpile(ResourceType.Wood, 100f);
        (int x, int z) = outpost.KitSpotNear(outpost.Player.Position, Facing.South)!.Value;

        Assert.False(outpost.TryPlaceBuilding(BuildingType.Smelter, x, z, Facing.South));
        Assert.Empty(outpost.Buildings);
    }

    [Fact]
    public void LeavingWhileScouting_IsFree_KeepsWhatWasExplored_AndTheNextLandingComesDownOverTheSpawn()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        session.TryLand();
        Simulation outpost = session.Planet;
        Vector3 start = outpost.Player.Position;
        outpost.WalkTo(start.X + 300f, start.Z);
        StepTicks(session, 30 * 30);
        int explored = outpost.ExploredCount;

        Assert.True(session.CanLaunch);
        Assert.True(session.TryLaunch());
        Assert.Equal(Location.Space, session.Location);
        Assert.Equal(0, outpost.ShipsLaunched);
        Assert.Equal(0, SpacePos.Distance(session.System.Ship!.Position, SystemGenerator.LaunchPointOver(planet)), 1.0);

        StepTicks(session, 90);
        Over(session, planet);
        Assert.Null(session.CannotLand);
        Assert.True(session.TryLand());
        Assert.Equal(90, session.CatchUpTicks);
        session.CatchUp();

        Assert.Same(outpost, session.Planet);
        Assert.True(session.Scouting);
        Assert.Equal(explored, outpost.ExploredCount);
        Assert.Equal(outpost.SpawnPoint.X, outpost.Player.Position.X, 3);
        Assert.Equal(outpost.SpawnPoint.Z, outpost.Player.Position.Z, 3);
        Assert.Equal(1f, session.Hold.Amount(ResourceType.OutpostKit));
    }

    [Fact]
    public void AScoutedPlanet_SavesAndLoads_StillScouting_WithItsFog()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        session.TryLand();
        Simulation outpost = session.Planet;
        outpost.WalkTo(outpost.Player.Position.X - 200f, outpost.Player.Position.Z);
        StepTicks(session, 30 * 20);
        int explored = outpost.ExploredCount;
        session.TryLaunch();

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

        Simulation again = loaded.Planets[planet.Index];
        Assert.True(again.Scouting);
        Assert.Empty(again.Buildings);
        Assert.Equal(explored, again.ExploredCount);
        Assert.Equal(1f, loaded.Hold.Amount(ResourceType.OutpostKit));
        Over(loaded, planet);
        LandAndCatchUp(loaded);
        Assert.True(loaded.Scouting);
    }

    [Fact]
    public void LaunchingFromThePad_IsFree_FreesThePad_AndFliesFromThatPlanetsLaunchPoint()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        LandAndFound(session);
        Simulation outpost = session.Planet;
        var before = new Dictionary<ResourceType, float>(outpost.Stockpile);

        Assert.True(session.CanLaunch);
        Assert.True(session.TryLaunch());

        Assert.Equal(Location.Space, session.Location);
        Assert.Null(outpost.ShipPad);
        Assert.NotNull(outpost.FreePad());
        Assert.Equal(1, outpost.ShipsLaunched);
        Assert.Equal(before, new Dictionary<ResourceType, float>(outpost.Stockpile));
        Assert.Equal(0, SpacePos.Distance(session.System.Ship!.Position, SystemGenerator.LaunchPointOver(planet)), 1.0);
        Assert.Equal(planet, session.System.NearestPlanet);
        Assert.Equal(SystemGenerator.LaunchAltitude, session.System.Altitude, 1.0);
    }

    [Fact]
    public void ComingBack_CatchesUpOnThatPlanetsOwnTimeAway_AndLandsOnTheSamePad()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        LandAndFound(session);
        Simulation outpost = session.Planet;
        Building pad = outpost.ShipPad!;
        session.TryLaunch();
        StepTicks(session, 900);
        Over(session, planet);

        Assert.True(session.TryLand());
        Assert.Equal(900, session.CatchUpTicks);
        float time = outpost.TimeOfDay;
        AwayReport? report = session.CatchUp();

        Assert.NotNull(report);
        Assert.Equal(900, report!.CaughtUpTicks);
        Assert.NotEqual(time, outpost.TimeOfDay);
        Assert.Same(pad, outpost.ShipPad);
        Assert.Same(outpost, session.Planet);
    }

    [Fact]
    public void TheStartPlanet_CatchesUpOnItsOwnTimeAway_AfterAVisitElsewhere()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        // The start planet was left at tick 0.
        StepTicks(session, 60);
        LandAndFound(session);
        StepTicks(session, 120);
        session.TryLaunch();
        StepTicks(session, 30);
        Over(session, session.System.Start());

        Assert.True(session.TryLand());

        Assert.Equal(session.StartPlanet, session.Current);
        Assert.Equal(60 + 120 + 30, session.CatchUpTicks);
        session.CatchUp();
        Assert.Same(session.StartSim, session.Planet);
    }

    [Fact]
    public void WithNoFreePad_ThePlanetCannotBeLandedOn_AndSaysWhy()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        LandAndFound(session);
        Simulation outpost = session.Planet;
        Building pad = outpost.ShipPad!;
        session.TryLaunch();
        outpost.Debug.RemoveBuilding(pad.AnchorX, pad.AnchorZ);
        Over(session, planet);

        Assert.False(session.CanLand);
        Assert.False(session.TryLand());
        Assert.Equal($"No free landing pad on {planet.Name}", session.CannotLand);
    }

    [Fact]
    public void Research_IsEachPlanetsOwn()
    {
        using Session session = OverOutpost(out _);
        ResearchDef steel = ResearchDefs.For(ResearchProject.SteelWorks);
        session.StartSim.Debug.SetResearchProgress(ResearchProject.SteelWorks, steel.Work);
        LandAndFound(session);
        Simulation outpost = session.Planet;

        // A new outpost starts with nothing researched, whatever the start planet has.
        Assert.False(outpost.IsResearched(ResearchProject.SteelWorks));
        Assert.Equal(1, outpost.UnlockedTier);

        outpost.Debug.SetResearchProgress(ResearchProject.MaterialTransfer, ResearchDefs.For(ResearchProject.MaterialTransfer).Work);

        Assert.True(outpost.IsResearched(ResearchProject.MaterialTransfer));
        Assert.False(session.StartSim.IsResearched(ResearchProject.MaterialTransfer));
        Assert.Equal(2, session.StartSim.UnlockedTier);
    }

    [Fact]
    public void ThePadHoldsOneShip_AndAShipOnAPad_LaunchesFromThePadNotTheShipyard()
    {
        using Session session = OverOutpost(out _);
        LandAndFound(session);
        Simulation outpost = session.Planet;
        Building pad = outpost.ShipPad!;

        Assert.Null(outpost.FreePad());
        Assert.False(outpost.CanLaunchShip());
        Assert.True(outpost.HasShipOn(pad));
    }

    [Theory]
    [InlineData(120_000, 360f)]
    [InlineData(200_000, 600f)]
    [InlineData(300_000, 900f)]
    public void APlanetsDay_GrowsWithItsSize(double radius, float seconds)
    {
        Assert.Equal(seconds, Session.DaySeconds(radius), 0.01f);
    }

    [Fact]
    public void APlanetsDay_SetsHowFastItsTimeOfDayRuns()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        LandAndFound(session);
        Simulation outpost = session.Planet;
        float day = Session.DaySeconds(planet.Radius);
        Assert.Equal(day, outpost.DaySeconds, 0.01f);
        float start = outpost.TimeOfDay;

        StepTicks(session, 300);

        Assert.Equal(10.0 / day, (outpost.TimeOfDay - start + 1f) % 1f, 4);
        Assert.Equal(Session.DaySeconds(session.System.Start().Radius), session.StartSim.DaySeconds, 0.01f);
    }

    [Fact]
    public void ASaveWithTwoPlanets_LoadsBothWhereTheyWere()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        LandAndFound(session);
        StepTicks(session, 60);
        session.Planet.Debug.SeedStockpile(ResourceType.Coal, 7f);
        session.TryLaunch();
        StepTicks(session, 45);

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

        Assert.Equal(Location.Space, loaded.Location);
        Assert.Equal(planet.Index, loaded.Current);
        Assert.Equal(new[] { session.StartPlanet, planet.Index }.Order(), loaded.Planets.Keys);
        Simulation outpost = loaded.Planets[planet.Index];
        Assert.True(outpost.IsOutpost);
        Assert.Equal(7f, outpost.Stockpile[ResourceType.Coal]);
        Assert.Equal(Session.DaySeconds(planet.Radius), outpost.DaySeconds, 0.01f);
        Assert.Equal(Session.PlanetDefOf(planet).Name, outpost.Planet.Name);
        Assert.Equal(45, loaded.AwayTicks);
        Assert.Equal(session.Ticks, loaded.AwayTicks + loaded.PlanetLeftAt);

        // Research stays each planet's own after a load.
        outpost.Debug.SetResearchProgress(ResearchProject.SteelWorks, ResearchDefs.For(ResearchProject.SteelWorks).Work);
        Assert.False(loaded.StartSim.IsResearched(ResearchProject.SteelWorks));

        // And the ship comes back down on the outpost's pad.
        Over(loaded, planet);
        LandAndCatchUp(loaded);
        Assert.NotNull(outpost.ShipPad);
    }

    [Fact]
    public void ASaveOfOnePlanet_LoadsWithTheStartPlanetAlone()
    {
        using Session session = StartTestHelpers.NewOnPlanet(Seed);
        SessionSaveData data = session.Save();
        Assert.Null(data.Planets);

        using Session loaded = Session.FromSave(session.StartSim.Save(), data);

        Assert.Equal(new[] { session.StartPlanet }, loaded.Planets.Keys);
        Assert.Equal(session.StartPlanet, loaded.Current);
        Assert.Null(loaded.PlanetLeftAt);
    }
}
