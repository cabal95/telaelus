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

/// <summary>
/// Starting a game: the default rule's start, and one that rule would never give (an Ice planet that is
/// not planet 0, in a system with a Temperate one), which must work just as well.
/// </summary>
public class StartPointTests
{
    private const double Tick = 1.0 / 30.0;

    private static readonly StartPoint Odd = FindOdd();

    private static StartPoint FindOdd()
    {
        for (int id = 0; ; id++)
        {
            var key = new SystemKey(1, (ushort)id);
            SystemLayout layout = SystemGenerator.Layout(key);
            PlanetBody? ice = layout.PlanetBodies.FirstOrDefault(p => p.Kind == PlanetKind.Ice && p.Index > 0);
            if (ice is not null && layout.DefaultStartPlanet?.Kind == PlanetKind.Temperate)
            {
                return new StartPoint(key, ice.Index);
            }
        }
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

    private static void IntoLandingZone(Session session, PlanetBody planet)
    {
        session.System.MoveShip(planet.Center + new Vector3(0f, planet.Radius + 5_000f, 0f), Quaternion.Identity, Vector3.Zero);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ANewGame_IsOnItsSystemsDefaultStartPlanet_WithItsHqAndStarterFields(int serverSeed)
    {
        StartPoint start = StartRules.Default(serverSeed);
        using Session session = Session.New(start);

        PlanetBody planet = session.System.Layout.DefaultStartPlanet!;
        Assert.Equal(serverSeed, session.System.Key.ServerSeed);
        Assert.Equal(planet.Index, session.StartPlanet);
        Assert.Equal(planet.Index, session.Current);
        Assert.Equal(Location.Planet, session.Location);
        Assert.Single(session.Planet.Buildings, b => b.Type == BuildingType.Hq);
        Assert.Equal(Session.PlanetSeed(start.System, planet.Index), session.Planet.World.Seed);
        Assert.Equal(Session.DaySeconds(planet.Radius), session.Planet.DaySeconds, 0.01f);
        Assert.True(session.Planet.Fields.Count(f => f.Type == ResourceType.Wood) >= 2);
        Assert.Contains(session.Planet.Fields, f => f.Type == ResourceType.Stone);
    }

    [Fact]
    public void AStartPointIsUsedAsGiven_OnThePlanet()
    {
        using Session session = Session.New(Odd);

        Assert.Equal(Odd.System, session.System.Key);
        Assert.Equal(Odd.Planet, session.StartPlanet);
        Assert.Equal(Odd.Planet, session.Current);
        Assert.Equal("Ice", session.Planet.Planet.Name);
        Assert.Single(session.Planet.Buildings, b => b.Type == BuildingType.Hq);

        using Session loaded = SaveAndLoad(session);
        Assert.Equal(Odd.System, loaded.System.Key);
        Assert.Equal(Odd.Planet, loaded.StartPlanet);
        Assert.Equal(Odd.Planet, loaded.Current);
        Assert.Equal(Location.Planet, loaded.Location);
        Assert.Equal("Ice", loaded.StartSim.Planet.Name);
        Assert.Null(loaded.PlanetLeftAt);
    }

    [Fact]
    public void AStartPointIsUsedAsGiven_InSpace_AndTheLandingCatchesUp()
    {
        using Session session = Session.New(Odd with
        {
            Start = GameStart.Space
        });
        PlanetBody ice = session.System.PlanetBodies[Odd.Planet];
        Assert.Equal(Location.Space, session.Location);
        Assert.Equal(SystemGenerator.LaunchPointOver(ice), session.System.Ship!.Position);
        Assert.Equal(1f, session.Hold.Amount(ResourceType.OutpostKit));
        for (int i = 0; i < 90; i++)
        {
            session.Step(Tick);
        }

        using Session loaded = SaveAndLoad(session);
        Assert.Equal(Odd.Planet, loaded.StartPlanet);
        Assert.Equal(90, loaded.AwayTicks);
        IntoLandingZone(loaded, ice);
        Assert.True(loaded.TryLand());
        Assert.Equal(90, loaded.CatchUpTicks);
        loaded.CatchUp();
        Assert.True(loaded.Scouting);
        Assert.Equal(Odd.Planet, loaded.Current);
    }

    [Fact]
    public void OnlyTheStartPlanet_AlwaysHasRoomToLand_WhicheverItIs()
    {
        using Session session = Session.New(Odd);
        Building hq = session.StartSim.Buildings.Single(b => b.Type == BuildingType.Hq);
        (int x, int z) = Enumerable.Range(-60, 121).SelectMany(dx => Enumerable.Range(-60, 121).Select(dz => (hq.AnchorX + dx, hq.AnchorZ + dz)))
            .First(at => session.StartSim.CanPlace(BuildingType.Shipyard, at.Item1, at.Item2, Facing.North));
        session.StartSim.Debug.PlaceBuilding(BuildingType.Shipyard, x, z, Facing.North);
        foreach (ResourceAmount cost in Simulation.LaunchCost)
        {
            session.StartSim.Debug.SeedStockpile(cost.Type, cost.Amount);
        }
        Assert.True(session.TryLaunch());
        PlanetBody ice = session.System.PlanetBodies[Odd.Planet];

        IntoLandingZone(session, ice);

        Assert.DoesNotContain(session.StartSim.Buildings, b => b.Type == BuildingType.LandingPad);
        Assert.Null(session.CannotLand);
        Assert.True(session.TryLand());
    }

    [Fact]
    public void AWreckWithNowhereToGo_WaitsOverTheStartPlanet_WhicheverItIs()
    {
        using Session session = Session.New(Odd with
        {
            Start = GameStart.Space
        });
        PlanetBody ice = session.System.PlanetBodies[Odd.Planet];
        session.System.WreckNow();

        session.Step(Tick);

        Assert.Equal(Location.Space, session.Location);
        Assert.Equal(SystemGenerator.LaunchPointOver(ice), session.System.Ship!.Position);
        Assert.Contains($"towed to {ice.Name} orbit.", session.WreckNotice);
    }

    [Fact]
    public void AStartPoint_OnNoPlanetOfTheSystem_OrOneThatCannotBeLandedOn_IsRefused()
    {
        SystemKey gassy = Enumerable.Range(0, 200).Select(id => new SystemKey(1, (ushort)id))
            .First(key => SystemGenerator.Layout(key).PlanetBodies[0].Kind == PlanetKind.GasGiant);

        Assert.Throws<ArgumentException>(() => Session.New(new StartPoint(gassy, 0)));
        Assert.Throws<ArgumentException>(() => Session.New(new StartPoint(Odd.System, -1)));
        Assert.Throws<ArgumentException>(() => Session.New(new StartPoint(Odd.System, 6)));
    }
}
