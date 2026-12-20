using System;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions;

/// <summary>Where the player is.</summary>
public enum Location
{
    Planet,
    Space
}

/// <summary>A moment the presentation follows: the player left the planet, or came back to it.</summary>
public enum SessionEvent
{
    Launched,
    Landed
}

/// <summary>
/// One game: the home planet's simulation, the home system's, and where the player is. Only the
/// context the player is in is stepped; the other is paused (game-plan.md, "Unvisited planets
/// pause"). The only code that names both planets and space. See docs/blueprints/space.md.
/// </summary>
public sealed class Session : IDisposable
{
    private int? _launchShipyard;

    private Session(Simulation planet, StarSystem system, Location location, int? launchShipyard)
    {
        Planet = planet;
        System = system;
        Location = location;
        _launchShipyard = launchShipyard;
    }

    /// <summary>A session over a planet sim made elsewhere (a test map, a scenario), on the planet.</summary>
    public Session(Simulation planet) : this(planet, new StarSystem(planet.World.Seed), Location.Planet, null)
    {
    }

    /// <summary>A new game on a new world, on the planet with only its HQ.</summary>
    public static Session NewOnPlanet(int seed)
    {
        return new Session(new Simulation(WorldSettings.Generated(seed)));
    }

    /// <summary>
    /// A new game that starts in space (for testing the space work): the same new world, with the
    /// ship at the launch point. No launch is counted and nothing is taken from storage.
    /// </summary>
    public static Session NewInSpace(int seed)
    {
        Session session = NewOnPlanet(seed);
        session.System.PlaceShipAtLaunch(ShipDef.Scout);
        session.Location = Location.Space;
        return session;
    }

    /// <summary>A game from a save; without a session section (an older save), on the planet with no ship in space.</summary>
    public static Session FromSave(SaveData planet, SessionSaveData? session)
    {
        Simulation sim = Simulation.FromSave(planet);
        if (session is null)
        {
            return new Session(sim);
        }
        StarSystem system = session.Space is SpaceSaveData space ? StarSystem.FromSave(space) : new StarSystem(sim.World.Seed);
        // A save in space without a ship cannot fly: it loads on the planet.
        Location location = session.Location == Location.Space && system.Ship is null ? Location.Planet : session.Location;
        return new Session(sim, system, location, session.LaunchShipyard);
    }

    /// <summary>The home planet's simulation.</summary>
    public Simulation Planet { get; }

    /// <summary>The home system's simulation.</summary>
    public StarSystem System { get; }

    public Location Location { get; private set; }

    /// <summary>Raised on a launch or a landing, after the change.</summary>
    public event Action<SessionEvent>? Happened;

    /// <summary>Advances the context the player is in by one tick; the other stands still.</summary>
    public void Step(double dt)
    {
        if (Location == Location.Planet)
        {
            Planet.Step(dt);
        }
        else
        {
            System.Step((float)dt);
        }
    }

    /// <summary>Whether the player can launch: on the planet, with the next launch's cost and a Shipyard.</summary>
    public bool CanLaunch => Location == Location.Planet && Planet.CanLaunchShip();

    /// <summary>Launches from the planet's Shipyard into the home system, at the launch point.</summary>
    public bool TryLaunch()
    {
        if (!CanLaunch)
        {
            return false;
        }
        int? shipyard = Planet.LaunchShipyard?.Id;
        if (!Planet.TryLaunchShip())
        {
            return false;
        }
        _launchShipyard = shipyard;
        System.PlaceShipAtLaunch(ShipDef.Scout);
        Location = Location.Space;
        Happened?.Invoke(SessionEvent.Launched);
        return true;
    }

    /// <summary>Whether the player can land: in space, within the landing zone.</summary>
    public bool CanLand => Location == Location.Space && System.InLandingZone;

    /// <summary>Lands the ship on the planet: the character stands beside the Shipyard it left from (or the HQ).</summary>
    public bool TryLand()
    {
        if (!CanLand)
        {
            return false;
        }
        System.RemoveShip();
        Planet.LandShip(_launchShipyard);
        Location = Location.Planet;
        Happened?.Invoke(SessionEvent.Landed);
        return true;
    }

    /// <summary>The session's part of a save (the planet's is <see cref="Simulation.Save"/>).</summary>
    public SessionSaveData Save()
    {
        return new SessionSaveData
        {
            Location = Location,
            Space = System.Save(),
            LaunchShipyard = _launchShipyard
        };
    }

    public void Dispose()
    {
        System.Dispose();
    }
}

/// <summary>A save's session section: where the player is, the home system, and the Shipyard the ship left from.</summary>
public sealed class SessionSaveData
{
    public Location Location { get; set; }
    public SpaceSaveData? Space { get; set; }
    public int? LaunchShipyard { get; set; }
}
