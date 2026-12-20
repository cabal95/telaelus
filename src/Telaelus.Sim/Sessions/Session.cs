using System;
using System.Collections.Generic;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;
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
/// pause"), and the planet catches up on the time the player was away when they land, up to
/// <see cref="CatchUpCap"/>. The only code that names both planets and space. See
/// docs/blueprints/space.md.
/// </summary>
public sealed class Session : IDisposable
{
    /// <summary>Ticks a second: the game's fixed step (<see cref="SimClock"/>), which away time counts in.</summary>
    public const int TicksPerSecond = 30;

    /// <summary>Seconds a tick.</summary>
    public const double TickSeconds = 1.0 / TicksPerSecond;

    /// <summary>The most a planet catches up on landing: 3 game days (1800 s of game time).</summary>
    public const int CatchUpCap = (int)(3 * Simulation.DayLength) * TicksPerSecond;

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
        // The planet was left at the start, so the first landing catches up on the whole flight.
        session.PlanetLeftAt = 0;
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
        return new Session(sim, system, location, session.LaunchShipyard)
        {
            Ticks = session.Ticks,
            PlanetLeftAt = location == Location.Space ? session.PlanetLeftAt : null
        };
    }

    /// <summary>The home planet's simulation.</summary>
    public Simulation Planet { get; }

    /// <summary>The home system's simulation.</summary>
    public StarSystem System { get; }

    public Location Location { get; private set; }

    /// <summary>Every tick the session has stepped, wherever the player was: the game's own time. A catch-up never moves it.</summary>
    public long Ticks { get; private set; }

    /// <summary>The tick the player left the planet, or null while they are on it.</summary>
    public long? PlanetLeftAt { get; private set; }

    /// <summary>Ticks since the player left the planet (0 on it).</summary>
    public long AwayTicks => PlanetLeftAt is long left ? Ticks - left : 0;

    /// <summary>Ticks the planet owes after a landing, before the player arrives; 0 when none is owed (see <see cref="CatchUp"/>).</summary>
    public int CatchUpTicks { get; private set; }

    /// <summary>Raised on a launch or a landing, after the change. A landing with a catch-up raises it from <see cref="CatchUp"/>, on that thread.</summary>
    public event Action<SessionEvent>? Happened;

    /// <summary>
    /// Advances the context the player is in by one tick; the other stands still. While a catch-up
    /// is owed nothing steps: the planet waits for <see cref="CatchUp"/>.
    /// </summary>
    public void Step(double dt)
    {
        if (CatchUpTicks > 0)
        {
            return;
        }
        if (Location == Location.Planet)
        {
            Planet.Step(dt);
        }
        else
        {
            System.Step((float)dt);
        }
        Ticks++;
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
        PlanetLeftAt = Ticks;
        Happened?.Invoke(SessionEvent.Launched);
        return true;
    }

    /// <summary>Whether the player can land: in space, within the landing zone.</summary>
    public bool CanLand => Location == Location.Space && System.InLandingZone && CatchUpTicks == 0;

    /// <summary>
    /// Lands the ship: it leaves the system and the player is on the planet. The planet then owes
    /// the time they were away, up to <see cref="CatchUpCap"/> (<see cref="CatchUpTicks"/>), which
    /// <see cref="CatchUp"/> steps before finishing the landing. With nothing owed the landing
    /// finishes at once: the character stands beside the Shipyard it left from (or the HQ).
    /// </summary>
    public bool TryLand()
    {
        if (!CanLand)
        {
            return false;
        }
        System.RemoveShip();
        Location = Location.Planet;
        CatchUpTicks = (int)Math.Min(AwayTicks, CatchUpCap);
        if (CatchUpTicks == 0)
        {
            FinishLanding();
        }
        return true;
    }

    /// <summary>
    /// Steps the planet for the catch-up a landing owes, with no player input, then finishes the
    /// landing and raises <see cref="SessionEvent.Landed"/>. Runs on any one thread; nothing else may
    /// touch the planet while it does. <paramref name="progress"/> hears 0 to 1 now and then. Returns
    /// what changed, or null when nothing was owed.
    /// </summary>
    public AwayReport? CatchUp(Action<float>? progress = null)
    {
        int owed = CatchUpTicks;
        if (owed == 0)
        {
            return null;
        }
        var before = new Dictionary<ResourceType, float>(Planet.Stockpile);
        var events = new List<SimEvent>();
        Action<SimEvent> heard = events.Add;
        Planet.Happened += heard;
        try
        {
            Planet.Intent = default;
            for (int i = 0; i < owed; i++)
            {
                Planet.Step(TickSeconds);
                if (progress is not null && i % 600 == 0)
                {
                    progress((float)i / owed);
                }
            }
        }
        finally
        {
            Planet.Happened -= heard;
        }
        progress?.Invoke(1f);
        var report = new AwayReport(AwayTicks, owed, before, new Dictionary<ResourceType, float>(Planet.Stockpile), events);
        CatchUpTicks = 0;
        FinishLanding();
        return report;
    }

    private void FinishLanding()
    {
        Planet.LandShip(_launchShipyard);
        PlanetLeftAt = null;
        Happened?.Invoke(SessionEvent.Landed);
    }

    /// <summary>The session's part of a save (the planet's is <see cref="Simulation.Save"/>).</summary>
    public SessionSaveData Save()
    {
        return new SessionSaveData
        {
            Location = Location,
            Space = System.Save(),
            LaunchShipyard = _launchShipyard,
            Ticks = Ticks,
            PlanetLeftAt = PlanetLeftAt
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

    /// <summary>The session's ticks (absent in older saves: 0).</summary>
    public long Ticks { get; set; }

    /// <summary>The tick the player left the planet, while in space (absent in older saves: no catch-up).</summary>
    public long? PlanetLeftAt { get; set; }
}
