using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Space;

/// <summary>
/// The system's stations and docking (space.md, "Stations"). A station is added when its planet's
/// Cargo Launcher sends up a Station Core (through the session); each is a point of interest. The
/// ship docks at a berth within <see cref="DockRange"/> and slower than <see cref="DockSpeed"/>,
/// easing in over <see cref="DockSeconds"/> with no input, and undocks by easing
/// <see cref="UndockDistance"/> back out over <see cref="UndockSeconds"/>.
/// </summary>
public sealed partial class StarSystem
{
    /// <summary>How near the berth the ship must be to dock (m).</summary>
    public const float DockRange = 300f;

    /// <summary>How slow the ship must be to dock (m/s).</summary>
    public const float DockSpeed = 20f;

    /// <summary>How long docking eases the ship into the berth (s).</summary>
    public const float DockSeconds = 4f;

    /// <summary>How long undocking eases it back out (s).</summary>
    public const float UndockSeconds = 3f;

    /// <summary>How far out along the arm undocking leaves the ship (m).</summary>
    public const float UndockDistance = 100f;

    private readonly List<PointOfInterest> _points;
    private readonly List<Station> _stations = new();

    // The ease in or out: where it started, and how far along it is (0 to 1).
    private SpacePos _easeFrom;
    private Quaternion _easeFromRotation = Quaternion.Identity;
    private float _ease;

    /// <summary>Every station, in the order deployed.</summary>
    public IReadOnlyList<Station> Stations => _stations;

    /// <summary>A planet's station, or null.</summary>
    public Station? StationOf(int planet) => _stations.Find(s => s.Planet == planet);

    /// <summary>Where the ship is with a berth.</summary>
    public DockState Dock { get; private set; }

    /// <summary>The station the ship is docking at, docked at, or undocking from; null when flying free.</summary>
    public Station? DockedAt { get; private set; }

    /// <summary>
    /// Deploys a planet's station (its Station Core arrived): a body in the physics and a point of
    /// interest. A planet has at most one; asking again returns the one it has.
    /// </summary>
    public Station AddStation(PlanetBody planet)
    {
        if (StationOf(planet.Index) is Station existing)
        {
            return existing;
        }
        SpacePos center = Station.CenterOver(planet);
        var station = new Station(planet.Index, planet.Name, center, _physics.AddStaticSphere(center, Station.BodyRadius));
        _stations.Add(station);
        RebuildPoints();
        return station;
    }

    /// <summary>
    /// The station whose berth the ship can dock at now: within <see cref="DockRange"/> of it,
    /// slower than <see cref="DockSpeed"/>, flying free, and not cruising or charging; null otherwise.
    /// </summary>
    public Station? DockableStation
    {
        get
        {
            if (Ship is not Ship ship || Dock != DockState.None || Cruise.State != CruiseState.Off || ship.Velocity.Length() >= DockSpeed)
            {
                return null;
            }
            return _stations
                .Where(s => SpacePos.Distance(ship.Position, s.Berth) <= DockRange)
                .OrderBy(s => SpacePos.Distance(ship.Position, s.Berth))
                .FirstOrDefault();
        }
    }

    /// <summary>Starts easing the ship into the dockable station's berth. False when none is dockable.</summary>
    public bool TryDock()
    {
        if (DockableStation is not Station station || Ship is not Ship ship)
        {
            return false;
        }
        DockedAt = station;
        SleepAll();
        StartEase(ship, DockState.Docking);
        return true;
    }

    /// <summary>Starts easing the docked ship back out of the berth. False unless docked.</summary>
    public bool TryUndock()
    {
        if (Dock != DockState.Docked || Ship is not Ship ship)
        {
            return false;
        }
        StartEase(ship, DockState.Undocking);
        return true;
    }

    /// <summary>The ship's place after undocking: straight back out along the arm.</summary>
    public static SpacePos UndockPoint(Station station) => station.Berth + new Vector3(-UndockDistance, 0f, 0f);

    private void StartEase(Ship ship, DockState state)
    {
        Dock = state;
        _ease = 0f;
        _easeFrom = ship.Position;
        _easeFromRotation = ship.Rotation;
        ship.Throttle = 0f;
        ship.Velocity = Vector3.Zero;
        ship.Spin = Vector3.Zero;
        _physics.SetVelocity(ship.Body, Vector3.Zero);
        _physics.SetSpin(ship.Body, Vector3.Zero);
    }

    /// <summary>A docking tick: the ship moves along its ease (or holds in the berth), out of the flight model.</summary>
    private void StepDock(Ship ship, float dt)
    {
        ship.PreviousPosition = ship.Position;
        ship.PreviousRotation = ship.Rotation;
        Station station = DockedAt!;
        switch (Dock)
        {
            case DockState.Docking:
                _ease = MathF.Min(1f, _ease + dt / DockSeconds);
                (ship.Position, ship.Rotation) = DockingPose(station, _easeFrom, _easeFromRotation, _ease);
                if (_ease >= 1f)
                {
                    Dock = DockState.Docked;
                }
                break;
            case DockState.Undocking:
                _ease = MathF.Min(1f, _ease + dt / UndockSeconds);
                float t = Smooth(_ease);
                ship.Position = SpacePos.Lerp(_easeFrom, UndockPoint(station), t);
                ship.Rotation = Station.BerthRotation;
                if (_ease >= 1f)
                {
                    EndDock();
                }
                break;
            default:
                ship.Position = station.Berth;
                ship.Rotation = Station.BerthRotation;
                break;
        }
        ship.Velocity = Vector3.Zero;
        ship.Spin = Vector3.Zero;
        _physics.SetPose(ship.Body, ship.Position, ship.Rotation);
        _physics.SetVelocity(ship.Body, Vector3.Zero);
        _physics.SetSpin(ship.Body, Vector3.Zero);
    }

    /// <summary>
    /// Where a docking ship is along its ease (0 to 1, eased): to the approach point straight out
    /// along the arm, then in to the berth, unless it starts nearer the berth than the approach point
    /// is; turning to the berth's rotation over the whole ease.
    /// </summary>
    public static (SpacePos Position, Quaternion Rotation) DockingPose(Station station, SpacePos from, Quaternion fromRotation, float ease)
    {
        float t = Smooth(ease);
        Quaternion rotation = fromRotation.Slerp(Station.BerthRotation, t).Normalized();
        double direct = SpacePos.Distance(from, station.Berth);
        double approachLeg = SpacePos.Distance(station.Approach, station.Berth);
        if (direct <= approachLeg)
        {
            return (SpacePos.Lerp(from, station.Berth, t), rotation);
        }
        double first = SpacePos.Distance(from, station.Approach);
        double split = first / (first + approachLeg);
        SpacePos position = t < split
            ? SpacePos.Lerp(from, station.Approach, t / split)
            : SpacePos.Lerp(station.Approach, station.Berth, (t - split) / (1.0 - split));
        return (position, rotation);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    /// <summary>Back to flying free, at rest with the throttle at zero.</summary>
    private void EndDock()
    {
        Dock = DockState.None;
        DockedAt = null;
        _ease = 0f;
    }

    /// <summary>A load: the ship already in the berth.</summary>
    /// <summary>Puts the ship at a station's berth, docked and at rest (a wreck's tow).</summary>
    public void TowTo(Station station, ShipDef def)
    {
        PlaceShip(def, station.Berth, Station.BerthRotation, Vector3.Zero, Vector3.Zero, 0f);
        SetDocked(station);
    }

    private void SetDocked(Station station)
    {
        if (Ship is not Ship ship)
        {
            return;
        }
        DockedAt = station;
        Dock = DockState.Docked;
        SleepAll();
        ship.Throttle = 0f;
        StepDock(ship, 0f);
        ship.PreviousPosition = ship.Position;
        ship.PreviousRotation = ship.Rotation;
    }

    private List<StationSaveData>? SaveStations()
    {
        if (_stations.Count == 0)
        {
            return null;
        }
        return _stations.Select(s => new StationSaveData
        {
            Planet = s.Planet,
            Storage = s.Storage.Select(a => new CargoSaveData
            {
                Type = a.Type,
                Amount = a.Amount
            }).ToList()
        }).ToList();
    }

    private void LoadStations(List<StationSaveData>? stations)
    {
        foreach (StationSaveData saved in stations ?? new List<StationSaveData>())
        {
            if (saved.Planet < 0 || saved.Planet >= PlanetBodies.Count)
            {
                continue;
            }
            AddStation(PlanetBodies[saved.Planet]).Add(saved.Storage.Select(a => new ResourceAmount(a.Type, a.Amount)));
        }
    }
}
