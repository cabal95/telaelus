using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Saves;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>Outposts: landing on new planets, the outpost kit, Landing Pads, several planets in a session, and planet kinds on the ground.</summary>
public class OutpostTests
{
    private const double Tick = 1.0 / 30.0;

    /// <summary>The first seed whose system has a landable planet besides Home.</summary>
    private static readonly int Seed = Enumerable.Range(1, 200).First(seed =>
    {
        using var system = new StarSystem(seed);
        return system.PlanetBodies.Any(p => !p.Home && p.Landable);
    });

    /// <summary>A new game in space, with the ship in the landing zone of the first landable planet besides Home.</summary>
    private static Session OverOutpost(out PlanetBody planet)
    {
        Session session = Session.NewInSpace(Seed);
        planet = session.System.PlanetBodies.First(p => !p.Home && p.Landable);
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
            using Session session = Session.NewInSpace(seed);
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
    public void AFirstLanding_UnpacksTheKit_AnHqAndAPadWithTheShip_AndTheStartingStock()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        Simulation home = session.Home;
        float homeTime = home.TimeOfDay;

        Assert.True(session.TryLand());

        Assert.Equal(0, session.CatchUpTicks);
        Assert.Equal(Location.Planet, session.Location);
        Assert.Equal(planet.Index, session.Current);
        Simulation outpost = session.Planet;
        Assert.NotSame(home, outpost);
        Assert.True(outpost.IsOutpost);
        Assert.False(home.IsOutpost);
        Assert.Equal(Session.PlanetSeed(Seed, planet.Index), outpost.World.Seed);
        Assert.Equal(Session.PlanetDefOf(planet).Name, outpost.Planet.Name);
        Assert.Single(outpost.Buildings, b => b.Type == BuildingType.Hq);
        Building pad = Assert.Single(outpost.Buildings, b => b.Type == BuildingType.LandingPad);
        Assert.True(pad.Built);
        Assert.Same(pad, outpost.ShipPad);
        Assert.True(outpost.Player.Position.DistanceTo(pad.Position) < 8f);
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            float want = Simulation.KitStock.Where(a => a.Type == type).Sum(a => a.Amount);
            Assert.Equal(want, outpost.Stockpile.GetValueOrDefault(type));
        }
        Assert.Equal(new[] { 50f, 50f, 35f }, Simulation.KitStock.Select(a => a.Amount));

        // Home stands still while the player is on the outpost.
        StepTicks(session, 300);
        Assert.Equal(homeTime, home.TimeOfDay);
    }

    [Fact]
    public void LaunchingFromThePad_IsFree_FreesThePad_AndFliesFromThatPlanetsLaunchPoint()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        session.TryLand();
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
        session.TryLand();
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
    public void Home_CatchesUpOnItsOwnTimeAway_AfterAVisitElsewhere()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        // NewInSpace left Home at tick 0.
        StepTicks(session, 60);
        session.TryLand();
        StepTicks(session, 120);
        session.TryLaunch();
        StepTicks(session, 30);
        Over(session, session.System.Home);

        Assert.True(session.TryLand());

        Assert.Equal(0, session.Current);
        Assert.Equal(60 + 120 + 30, session.CatchUpTicks);
        session.CatchUp();
        Assert.Same(session.Home, session.Planet);
    }

    [Fact]
    public void WithNoFreePad_ThePlanetCannotBeLandedOn_AndSaysWhy()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        session.TryLand();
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
        session.Home.Debug.SetResearchProgress(ResearchProject.SteelWorks, steel.Work);
        session.TryLand();
        Simulation outpost = session.Planet;

        // A new outpost starts with nothing researched, whatever Home has.
        Assert.False(outpost.IsResearched(ResearchProject.SteelWorks));
        Assert.Equal(1, outpost.UnlockedTier);

        outpost.Debug.SetResearchProgress(ResearchProject.MaterialTransfer, ResearchDefs.For(ResearchProject.MaterialTransfer).Work);

        Assert.True(outpost.IsResearched(ResearchProject.MaterialTransfer));
        Assert.False(session.Home.IsResearched(ResearchProject.MaterialTransfer));
        Assert.Equal(2, session.Home.UnlockedTier);
    }

    [Fact]
    public void ThePadHoldsOneShip_AndAShipOnAPad_LaunchesFromThePadNotTheShipyard()
    {
        using Session session = OverOutpost(out _);
        session.TryLand();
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
        session.TryLand();
        Simulation outpost = session.Planet;
        float day = Session.DaySeconds(planet.Radius);
        Assert.Equal(day, outpost.DaySeconds, 0.01f);
        float start = outpost.TimeOfDay;

        StepTicks(session, 300);

        Assert.Equal(10.0 / day, (outpost.TimeOfDay - start + 1f) % 1f, 4);
        Assert.Equal(Simulation.DayLength, session.Home.DaySeconds);
        Assert.Same(PlanetDefs.Starter, Session.PlanetDefOf(session.System.Home));
    }

    [Fact]
    public void ASaveWithTwoPlanets_LoadsBothWhereTheyWere()
    {
        using Session session = OverOutpost(out PlanetBody planet);
        session.TryLand();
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
            Sim = session.Home.Save(),
            Session = session.Save()
        }));
        using Session loaded = Session.FromSave(read.Sim, read.Session);

        Assert.Equal(Location.Space, loaded.Location);
        Assert.Equal(planet.Index, loaded.Current);
        Assert.Equal(new[] { 0, planet.Index }, loaded.Planets.Keys);
        Simulation outpost = loaded.Planets[planet.Index];
        Assert.True(outpost.IsOutpost);
        Assert.Equal(7f, outpost.Stockpile[ResourceType.Coal]);
        Assert.Equal(Session.DaySeconds(planet.Radius), outpost.DaySeconds, 0.01f);
        Assert.Equal(Session.PlanetDefOf(planet).Name, outpost.Planet.Name);
        Assert.Equal(45, loaded.AwayTicks);
        Assert.Equal(session.Ticks, loaded.AwayTicks + loaded.PlanetLeftAt);

        // Research stays each planet's own after a load.
        outpost.Debug.SetResearchProgress(ResearchProject.SteelWorks, ResearchDefs.For(ResearchProject.SteelWorks).Work);
        Assert.False(loaded.Home.IsResearched(ResearchProject.SteelWorks));

        // And the ship comes back down on the outpost's pad.
        Over(loaded, planet);
        LandAndCatchUp(loaded);
        Assert.NotNull(outpost.ShipPad);
    }

    [Fact]
    public void AnOlderSessionSave_LoadsWithHomeAlone()
    {
        using Session session = Session.NewOnPlanet(Seed);
        SessionSaveData data = session.Save();
        Assert.Null(data.Planets);

        using Session loaded = Session.FromSave(session.Home.Save(), data);

        Assert.Equal(new[] { 0 }, loaded.Planets.Keys);
        Assert.Equal(0, loaded.Current);
        Assert.Null(loaded.PlanetLeftAt);
    }
}
