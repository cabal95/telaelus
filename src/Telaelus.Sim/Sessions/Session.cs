using System;
using System.Collections.Generic;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Space;
using Telaelus.Sim.Sessions.Chat;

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
    Landed,

    /// <summary>The ship was wrecked and is being towed (<see cref="Session.WreckNotice"/>); a landing or docking may follow.</summary>
    Wrecked
}

/// <summary>
/// One game: a planet sim per planet the player has landed on (the start planet always, the
/// others from their first landing), the system's sim, and where the player is. Only the context the player is
/// in is stepped; every other planet is paused (game-plan.md, "Unvisited planets pause"), and
/// catches up on the time the player was away from it when they land there, up to
/// <see cref="CatchUpCap"/>. Each planet researches on its own. The only code that names both
/// planets and space. See docs/blueprints/space.md.
/// </summary>
public sealed partial class Session : IDisposable
{
    /// <summary>Ticks a second: the game's fixed step (<see cref="SimClock"/>), which away time counts in.</summary>
    public const int TicksPerSecond = 30;

    /// <summary>Seconds a tick.</summary>
    public const double TickSeconds = 1.0 / TicksPerSecond;

    /// <summary>The most a planet catches up on landing: 1800 s of game time (3 days of <see cref="Simulation.DayLength"/>).</summary>
    public const int CatchUpCap = (int)(3 * Simulation.DayLength) * TicksPerSecond;

    private readonly SortedDictionary<int, Simulation> _planets = new();

    // The tick each planet was left at, for every planet the player is not standing on.
    private readonly Dictionary<int, long> _leftAt = new();

    // Where the ship last launched from: the planet, and its Shipyard or its Landing Pad (by id).
    private int _launchPlanet;
    private int? _launchShipyard;
    private int? _launchPad;

    private Session(Simulation startSim, int startPlanet, StarSystem system, Location location)
    {
        System = system;
        Location = location;
        StartPlanet = startPlanet;
        Current = startPlanet;
        AddPlanet(startPlanet, startSim);
        Chat = new ChatCommands(this);
    }

    /// <summary>The chat: its log and the runner for <c>/</c> commands (docs/blueprints/chat.md).</summary>
    public ChatCommands Chat { get; }

    /// <summary>Whether a chat sender may run admin commands: the local player may, and no one else yet (multiplayer will bring a real check).</summary>
    public bool IsAdmin(string sender) => sender == ChatCommands.Player;

    /// <summary>How many admin commands have run in this game (saved), so a save shaped by them says so.</summary>
    public int AdminCommandsUsed { get; internal set; }

    /// <summary>Holds a planet's sim, linked to its station in orbit (<see cref="StationLink"/>).</summary>
    private void AddPlanet(int index, Simulation sim)
    {
        _planets[index] = sim;
        sim.Station = new StationLink(this, index);
    }

    /// <summary>
    /// A session over a planet sim made elsewhere (a test map, a scenario, the demo town), on the
    /// planet: the sim, whatever its world, stands in for the planet the default rule starts on
    /// (<see cref="StartRules.Default"/>) with its world's seed as the server's.
    /// </summary>
    public Session(Simulation planet) : this(planet, StartRules.Default(planet.World.Seed))
    {
    }

    private Session(Simulation planet, StartPoint at) : this(planet, at.Planet, new StarSystem(at.System), Location.Planet)
    {
    }

    /// <summary>
    /// A new game at a start point, used as given: on the planet with only its HQ, or in space over
    /// it. In space the planet has no base (it is scouted like any planet not yet settled), the ship
    /// is at its launch point with one Outpost Kit in the hold, and no launch is counted. Throws when
    /// the system has no such planet or it cannot be landed on.
    /// </summary>
    public static Session New(StartPoint at)
    {
        var system = new StarSystem(at.System);
        IReadOnlyList<PlanetBody> planets = system.PlanetBodies;
        if (at.Planet < 0 || at.Planet >= planets.Count || !PlanetKinds.Landable(planets[at.Planet].Kind))
        {
            system.Dispose();
            throw new ArgumentException($"{at.System} has no planet {at.Planet} to start on", nameof(at));
        }
        PlanetBody planet = planets[at.Planet];
        bool inSpace = at.Start == GameStart.Space;
        var session = new Session(NewPlanet(at.System, planet, scouting: inSpace), at.Planet, system, inSpace ? Location.Space : Location.Planet);
        if (inSpace)
        {
            session.Hold.Add(ResourceType.OutpostKit, 1f);
            system.PlaceShipAtLaunch(session.ShipDef, planet);
            // The planet was left at the start, so the first landing catches up on the whole flight.
            session._leftAt[at.Planet] = 0;
        }
        return session;
    }

    /// <summary>A game from a save; without a session section (one made from a planet sim alone), on the planet with no ship in space.</summary>
    public static Session FromSave(SaveData planet, SessionSaveData? session)
    {
        Simulation startSim = Simulation.FromSave(planet);
        if (session is null)
        {
            return new Session(startSim);
        }
        StarSystem system = StarSystem.FromSave(session.Space);
        // A save in space without a ship cannot fly: it loads on the planet.
        Location location = session.Location == Location.Space && system.Ship is null ? Location.Planet : session.Location;
        var loaded = new Session(startSim, session.StartPlanet, system, location)
        {
            Ticks = session.Ticks,
            AdminCommandsUsed = session.AdminCommandsUsed,
            _launchPlanet = session.LaunchPlanet,
            _launchShipyard = session.LaunchShipyard,
            _launchPad = session.LaunchPad
        };
        loaded._leftAt[session.StartPlanet] = session.PlanetLeftAt ?? session.Ticks;
        foreach (PlanetSaveData other in session.Planets ?? new List<PlanetSaveData>())
        {
            loaded.AddPlanet(other.Index, Simulation.FromSave(other.Sim));
            loaded._leftAt[other.Index] = other.LeftAt ?? session.Ticks;
        }
        loaded.Current = loaded._planets.ContainsKey(session.Current) ? session.Current : session.StartPlanet;
        loaded.LoadHoldAndUpgrades(session);
        if (location == Location.Planet)
        {
            loaded._leftAt.Remove(loaded.Current);
        }
        return loaded;
    }

    /// <summary>The planet the player is on, or was last on while in space.</summary>
    public Simulation Planet => _planets[Current];

    /// <summary>
    /// The index in the system of the planet the player started on, from their <see cref="StartPoint"/>:
    /// it always has room to land, and a wreck with nowhere else to go waits over it. The player's own,
    /// not the system's.
    /// </summary>
    public int StartPlanet { get; }

    /// <summary>The start planet's simulation.</summary>
    public Simulation StartSim => _planets[StartPlanet];

    /// <summary>Each planet landed on so far, and the start planet, by its index in the system.</summary>
    public IReadOnlyDictionary<int, Simulation> Planets => _planets;

    /// <summary>The index in the system of <see cref="Planet"/>.</summary>
    public int Current { get; private set; }

    /// <summary>The simulation of the system the player is in.</summary>
    public StarSystem System { get; }

    public Location Location { get; private set; }

    /// <summary>Every tick the session has stepped, wherever the player was: the game's own time. A catch-up never moves it.</summary>
    public long Ticks { get; private set; }

    /// <summary>The tick the player left <see cref="Planet"/>, or null while they are on it.</summary>
    public long? PlanetLeftAt => _leftAt.TryGetValue(Current, out long left) ? left : null;

    /// <summary>Ticks since the player left <see cref="Planet"/> (0 on it).</summary>
    public long AwayTicks => PlanetLeftAt is long left ? Ticks - left : 0;

    /// <summary>Ticks the planet owes after a landing, before the player arrives; 0 when none is owed (see <see cref="CatchUp"/>).</summary>
    public int CatchUpTicks { get; private set; }

    /// <summary>Raised on a launch or a landing, after the change. A landing with a catch-up raises it from <see cref="CatchUp"/>, on that thread.</summary>
    public event Action<SessionEvent>? Happened;

    /// <summary>
    /// Debug (scenarios): counts some game time as passed in space without stepping anything, so
    /// the planets' away time grows while the ship, rocks, and stations stay as they were. Throws
    /// on a planet.
    /// </summary>
    public void AdvanceClock(double seconds)
    {
        if (Location != Location.Space)
        {
            throw new InvalidOperationException("AdvanceClock needs the player in space");
        }
        Ticks += (long)Math.Round(seconds * TicksPerSecond);
    }

    /// <summary>
    /// Advances the context the player is in by one tick; the rest stand still. While a catch-up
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
            // The system's clock is the game's: patrols ride their loops by it, away time included.
            System.Time = Ticks * TickSeconds;
            System.Step((float)dt);
            if (System.Wrecked)
            {
                TowWreck();
            }
        }
        Ticks++;
    }

    /// <summary>
    /// Whether the player can launch: on a planet, scouting it (the ship leaves for nothing), with the
    /// ship standing on a Landing Pad there and <see cref="PadLaunchFuel"/> in the tank, or with the
    /// next launch's cost and a Shipyard.
    /// </summary>
    public bool CanLaunch => Location == Location.Planet && CatchUpTicks == 0
        && (Planet.Scouting || (Planet.ShipPad is not null ? System.Fuel >= PadLaunchFuel : Planet.CanLaunchShip()));

    /// <summary>Why the ship cannot launch from the pad it stands on ("Needs 10 Fuel"), or null.</summary>
    public string? CannotLaunchFromPad => Location == Location.Planet && Planet.ShipPad is not null && System.Fuel < PadLaunchFuel
        ? $"Needs {PadLaunchFuel:0} Fuel"
        : null;

    /// <summary>
    /// Launches into the system, at the launch point over the planet the player is on: from
    /// scouting or the Landing Pad the ship stands on (for nothing), else from the planet's Shipyard.
    /// </summary>
    public bool TryLaunch()
    {
        if (!CanLaunch)
        {
            return false;
        }
        if (Planet.Scouting)
        {
            Planet.StopWalking();
            _launchPad = null;
            _launchShipyard = null;
        }
        else if (Planet.ShipPad is Building pad)
        {
            Planet.TryLaunchFromPad();
            System.SetCondition(fuel: System.Fuel - PadLaunchFuel);
            _launchPad = pad.Id;
            _launchShipyard = null;
        }
        else
        {
            int? shipyard = Planet.LaunchShipyard?.Id;
            if (!Planet.TryLaunchShip())
            {
                return false;
            }
            // The launch's fuel reaches orbit and fills the tank.
            System.SetCondition(fuel: ShipDef.FuelCapacity);
            _launchShipyard = shipyard;
            _launchPad = null;
        }
        _launchPlanet = Current;
        System.PlaceShipAtLaunch(ShipDef, Body(Current));
        Location = Location.Space;
        _leftAt[Current] = Ticks;
        Happened?.Invoke(SessionEvent.Launched);
        return true;
    }

    /// <summary>The planet whose landing zone the ship is in, or null (also on a planet).</summary>
    public PlanetBody? LandingPlanet => Location == Location.Space ? System.LandingPlanet : null;

    /// <summary>
    /// Why the player cannot land here, or null when they can or are not in a landing zone: a planet
    /// with a base needs a free Landing Pad (the start planet always has room); one with no base (never landed
    /// on, or scouted) has room.
    /// </summary>
    public string? CannotLand => LandingPlanet is PlanetBody planet && planet.Index != StartPlanet
        && _planets.TryGetValue(planet.Index, out Simulation? sim) && !sim.Scouting && sim.FreePad(PreferredPad(planet.Index)) is null
        ? $"No free landing pad on {planet.Name}"
        : null;

    /// <summary>Whether the player can land: in space, in a landable planet's landing zone, with room there (<see cref="CannotLand"/>).</summary>
    public bool CanLand => LandingPlanet is not null && CannotLand is null && CatchUpTicks == 0;

    /// <summary>
    /// Lands the ship on the planet whose landing zone it is in: it leaves the system and the player
    /// is on that planet. A planet never landed on is generated with no base, and the player scouts
    /// it from over its spawn; nothing is owed. A planet visited before owes the time the player was
    /// away from it, up to <see cref="CatchUpCap"/> (<see cref="CatchUpTicks"/>),
    /// which <see cref="CatchUp"/> steps before finishing the landing. With nothing owed the landing
    /// finishes at once.
    /// </summary>
    public bool TryLand()
    {
        if (!CanLand || LandingPlanet is not PlanetBody planet)
        {
            return false;
        }
        System.RemoveShip();
        Location = Location.Planet;
        Current = planet.Index;
        if (!_planets.ContainsKey(planet.Index))
        {
            AddPlanet(planet.Index, NewPlanet(System.Key, planet, scouting: true));
            _leftAt.Remove(Current);
            Happened?.Invoke(SessionEvent.Landed);
            return true;
        }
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
        Simulation planet = Planet;
        var before = new Dictionary<ResourceType, float>(planet.Stockpile);
        var events = new List<SimEvent>();
        Action<SimEvent> heard = events.Add;
        planet.Happened += heard;
        try
        {
            planet.Intent = default;
            for (int i = 0; i < owed; i++)
            {
                planet.Step(TickSeconds);
                if (progress is not null && i % 600 == 0)
                {
                    progress((float)i / owed);
                }
            }
        }
        finally
        {
            planet.Happened -= heard;
        }
        progress?.Invoke(1f);
        var report = new AwayReport(AwayTicks, owed, before, new Dictionary<ResourceType, float>(planet.Stockpile), events);
        CatchUpTicks = 0;
        FinishLanding();
        return report;
    }

    /// <summary>
    /// The ship comes down: over the spawn to scout a planet with no base, on the Landing Pad it
    /// launched from when that is on this planet and free, else at the Shipyard it launched
    /// from, else on a free pad (the nearest the HQ), else (the start planet only) beside the HQ, ready to
    /// relaunch from a Shipyard for its fuel.
    /// </summary>
    private void FinishLanding()
    {
        Simulation planet = Planet;
        bool cameFromHere = _launchPlanet == Current;
        if (planet.Scouting)
        {
            planet.ArriveScouting();
        }
        else if (cameFromHere && _launchShipyard is int shipyard)
        {
            planet.LandShip(shipyard);
        }
        else if (planet.FreePad(PreferredPad(Current)) is Building pad)
        {
            planet.LandShipOnPad(pad);
        }
        else
        {
            planet.LandShip(null);
        }
        _leftAt.Remove(Current);
        Happened?.Invoke(SessionEvent.Landed);
    }

    // The pad the ship launched from, when it launched from this planet.
    private int? PreferredPad(int planet) => _launchPlanet == planet ? _launchPad : null;

    private PlanetBody Body(int index) => System.Layout.PlanetBodies[index];

    /// <summary>
    /// A planet's world, with an HQ or made for scouting (no HQ): its own seed from the system's key
    /// and its index, and its kind's biome mix with a day as long as its size gives
    /// (<see cref="DaySeconds"/>).
    /// </summary>
    private static Simulation NewPlanet(SystemKey system, PlanetBody planet, bool scouting)
    {
        return new Simulation(WorldSettings.Generated(PlanetSeed(system, planet.Index), PlanetDefOf(planet)) with
        {
            Scouting = scouting
        });
    }

    /// <summary>A planet's world seed, hashed from its system's content seed and its index.</summary>
    public static int PlanetSeed(SystemKey system, int index)
    {
        unchecked
        {
            uint h = (uint)system.ContentSeed * 0x9E3779B1u ^ (uint)index * 0x85EBCA77u ^ 0x0D7A6E7u;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return (int)(h & 0x7FFFFFFF);
        }
    }

    /// <summary>A landable planet's rules: its kind's biome mix and its day.</summary>
    public static PlanetDef PlanetDefOf(PlanetBody planet)
    {
        PlanetDef mix = planet.Kind switch
        {
            PlanetKind.Barren => PlanetDefs.Barren,
            PlanetKind.Ice => PlanetDefs.Ice,
            _ => PlanetDefs.Starter
        };
        return PlanetDefs.WithDay(mix, DaySeconds(planet.Radius));
    }

    /// <summary>A planet's day: 600 s scaled by its radius over 200 km, so larger planets turn more slowly.</summary>
    public static float DaySeconds(double radius)
    {
        return (float)(Simulation.DayLength * radius / SystemGenerator.ReferenceRadius);
    }

    /// <summary>The session's part of a save: the start planet's sim is the save's own (<see cref="Simulation.Save"/>); every other planet's is here.</summary>
    public SessionSaveData Save()
    {
        var others = new List<PlanetSaveData>();
        foreach ((int index, Simulation sim) in _planets)
        {
            if (index != StartPlanet)
            {
                others.Add(new PlanetSaveData
                {
                    Index = index,
                    Sim = sim.Save(),
                    LeftAt = _leftAt.TryGetValue(index, out long left) ? left : null
                });
            }
        }
        return new SessionSaveData
        {
            Location = Location,
            Space = System.Save(),
            StartPlanet = StartPlanet,
            LaunchPlanet = _launchPlanet,
            LaunchShipyard = _launchShipyard,
            LaunchPad = _launchPad,
            Ticks = Ticks,
            PlanetLeftAt = _leftAt.TryGetValue(StartPlanet, out long startLeft) ? startLeft : null,
            Current = Current,
            Planets = others.Count > 0 ? others : null,
            Hold = SaveHold(),
            Upgrades = SaveUpgrades(),
            AdminCommandsUsed = AdminCommandsUsed
        };
    }

    public void Dispose()
    {
        System.Dispose();
    }

    /// <summary>
    /// A planet's view of its station: whether the system has one over this planet, its room, and
    /// how a launch makes or fills it. Launches during a catch-up reach the station the same way.
    /// </summary>
    private sealed class StationLink : IStationLink
    {
        private readonly Session _session;
        private readonly int _planet;

        public StationLink(Session session, int planet)
        {
            _session = session;
            _planet = planet;
        }

        private Station? Station => _session.System.StationOf(_planet);

        public bool HasStation => Station is not null;

        public float StationRoom => Station?.Free ?? 0f;

        public void DeployStation()
        {
            _session.System.AddStation(_session.Body(_planet));
        }

        public void Deliver(IReadOnlyList<ResourceAmount> payload)
        {
            Station?.Add(payload);
        }
    }
}

/// <summary>
/// A save's session section: where the player is, the system, where the ship launched from,
/// and every planet but the start planet (whose sim is the save's own).
/// </summary>
public sealed class SessionSaveData
{
    public Location Location { get; set; }
    public SpaceSaveData Space { get; set; } = new();

    /// <summary>The planet the player started on (<see cref="Session.StartPlanet"/>).</summary>
    public int StartPlanet { get; set; }

    /// <summary>The planet the ship launched from.</summary>
    public int LaunchPlanet { get; set; }
    public int? LaunchShipyard { get; set; }

    /// <summary>The Landing Pad the ship launched from, if it did (absent: none).</summary>
    public int? LaunchPad { get; set; }

    /// <summary>The session's ticks (absent in older saves: 0).</summary>
    public long Ticks { get; set; }

    /// <summary>The tick the player left the start planet (absent: they are on it).</summary>
    public long? PlanetLeftAt { get; set; }

    /// <summary>The planet the player is on or was last on.</summary>
    public int Current { get; set; }

    /// <summary>Every planet but the start planet (absent: that one alone).</summary>
    public List<PlanetSaveData>? Planets { get; set; }

    /// <summary>What the ship's hold holds, in order (absent: empty).</summary>
    public List<CargoSaveData>? Hold { get; set; }

    /// <summary>The upgrades fitted (absent: none).</summary>
    public List<UpgradeSaveData>? Upgrades { get; set; }

    /// <summary>Admin commands run in the game so far (0 in older saves).</summary>
    public int AdminCommandsUsed { get; set; }
}

/// <summary>A planet other than the start planet in a save: its index in the system, its sim, and the tick the player left it (null while on it).</summary>
public sealed class PlanetSaveData
{
    public int Index { get; set; }
    public SaveData Sim { get; set; } = new();
    public long? LeftAt { get; set; }
}
