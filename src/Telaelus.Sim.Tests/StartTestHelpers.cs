using Godot;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Tests;

/// <summary>New games by the default rule for a server seed, and a system's default start planet.</summary>
internal static class StartTestHelpers
{
    public static Session NewOnPlanet(int serverSeed) => Session.New(StartRules.Default(serverSeed));

    public static Session NewInSpace(int serverSeed) => Session.New(StartRules.Default(serverSeed, start: GameStart.Space));

    /// <summary>The default start planet of a system that has one.</summary>
    public static PlanetBody Start(this StarSystem system) => system.Layout.DefaultStartPlanet!;

    /// <summary>The launch point over <see cref="Start"/>.</summary>
    public static SpacePos LaunchPoint(this StarSystem system) => SystemGenerator.LaunchPointOver(system.Start());

    public static Ship PlaceShipAtLaunch(this StarSystem system, ShipDef def) => system.PlaceShipAtLaunch(def, system.Start());

    /// <summary>Whether a point of interest is a planet other than <see cref="Start"/>.</summary>
    public static bool IsOtherPlanet(this StarSystem system, PointOfInterest point) => point.Planet is PlanetBody planet && planet != system.Start();
}
