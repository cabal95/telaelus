using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>
/// A patrol's loop: a closed curve through its waypoints (a Catmull-Rom spline, sampled), flown at
/// a steady speed. Where a patrol is on it is a formula of time, so a patrol on rails costs nothing
/// and is in the right place after any time away.
/// </summary>
public sealed class PatrolRoute
{
    /// <summary>Samples of the curve between two waypoints.</summary>
    public const int SamplesPerLeg = 8;

    /// <summary>Wingmates' places off the leader, in the route's frame (x right, y up, z behind), by slot.</summary>
    private static readonly Vector3[] SlotOffsets =
    {
        Vector3.Zero,
        new(-80f, 0f, 100f),
        new(80f, 0f, 100f)
    };

    private readonly SpacePos[] _points;
    private readonly double[] _along;

    public PatrolRoute(IReadOnlyList<SpacePos> waypoints, Vector3 up, float speed, double phaseFraction)
    {
        if (waypoints.Count < 3)
        {
            throw new ArgumentException("A route needs at least 3 waypoints.", nameof(waypoints));
        }
        Waypoints = waypoints;
        Up = up.Normalized();
        Speed = speed;
        int n = waypoints.Count;
        _points = new SpacePos[n * SamplesPerLeg];
        SpacePos origin = waypoints[0];
        for (int leg = 0; leg < n; leg++)
        {
            Vector3 p0 = waypoints[(leg - 1 + n) % n] - origin;
            Vector3 p1 = waypoints[leg] - origin;
            Vector3 p2 = waypoints[(leg + 1) % n] - origin;
            Vector3 p3 = waypoints[(leg + 2) % n] - origin;
            for (int s = 0; s < SamplesPerLeg; s++)
            {
                float t = s / (float)SamplesPerLeg;
                _points[leg * SamplesPerLeg + s] = origin + CatmullRom(p0, p1, p2, p3, t);
            }
        }
        _along = new double[_points.Length + 1];
        for (int i = 0; i < _points.Length; i++)
        {
            _along[i + 1] = _along[i] + SpacePos.Distance(_points[i], _points[(i + 1) % _points.Length]);
        }
        Length = _along[^1];
        Phase = (((phaseFraction % 1.0) + 1.0) % 1.0) * Length;
    }

    /// <summary>The waypoints the curve passes through, in order around the loop.</summary>
    public IReadOnlyList<SpacePos> Waypoints { get; }

    /// <summary>The route's up: wingmates fly level with the leader in it, and a patrolling ship keeps its top toward it.</summary>
    public Vector3 Up { get; }

    /// <summary>The speed along the loop (m/s).</summary>
    public float Speed { get; }

    /// <summary>The distance along the loop the leader is at when the clock reads 0 (m).</summary>
    public double Phase { get; }

    /// <summary>The loop's length (m).</summary>
    public double Length { get; }

    /// <summary>The distance along the loop the leader is at, at a time on the system clock (s).</summary>
    public double DistanceAt(double time)
    {
        double d = (time * Speed + Phase) % Length;
        return d < 0 ? d + Length : d;
    }

    /// <summary>The point a distance along the loop, and the loop's direction there.</summary>
    public (SpacePos Position, Vector3 Forward) At(double distance)
    {
        distance = ((distance % Length) + Length) % Length;
        int lo = 0;
        int hi = _points.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_along[mid] <= distance)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }
        SpacePos a = _points[lo];
        SpacePos b = _points[(lo + 1) % _points.Length];
        double leg = _along[lo + 1] - _along[lo];
        double t = leg > 1e-9 ? (distance - _along[lo]) / leg : 0.0;
        Vector3 forward = b - a;
        return (SpacePos.Lerp(a, b, t), forward.LengthSquared() > 1e-12f ? forward.Normalized() : Vector3.Forward);
    }

    /// <summary>
    /// A ship's place in the patrol at a time: the leader's point on the loop, or a wingmate's offset
    /// from it; with the route's velocity there and the rotation that faces along it, top up.
    /// </summary>
    public (SpacePos Position, Vector3 Velocity, Quaternion Rotation) Station(int slot, double time)
    {
        (SpacePos at, Vector3 forward) = At(DistanceAt(time));
        Vector3 right = forward.Cross(Up);
        right = right.LengthSquared() > 1e-8f ? right.Normalized() : Vector3.Right;
        Vector3 up = right.Cross(forward).Normalized();
        Vector3 local = SlotOffsets[Math.Clamp(slot, 0, SlotOffsets.Length - 1)];
        SpacePos position = at + (right * local.X + up * local.Y - forward * local.Z);
        return (position, forward * Speed, CruiseDrive.LookRotation(forward, up));
    }

    /// <summary>The most ships a patrol has (one per slot).</summary>
    public static int MaxShips => SlotOffsets.Length;

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }
}

/// <summary>
/// A group of AI ships flying one loop. On rails (asleep) its ships are a formula of time along the
/// route; awake, each has a physics body, a brain, and a pilot. See docs/blueprints/space.md.
/// </summary>
public sealed class Patrol
{
    internal Patrol(int index, int field, PatrolRoute route, ShipDef def, int count, int firstId, StarSystem system)
    {
        Index = index;
        Field = field;
        Route = route;
        Def = def;
        var ships = new AiShip[Math.Clamp(count, 1, PatrolRoute.MaxShips)];
        for (int slot = 0; slot < ships.Length; slot++)
        {
            ships[slot] = new AiShip(firstId + slot, this, slot, system);
        }
        Ships = ships;
    }

    /// <summary>Its place in the system's patrol list: the generated ones by field, then any spawned (tests, scenarios).</summary>
    public int Index { get; }

    /// <summary>The field it patrols (its index in the layout's fields), or -1 for a spawned patrol.</summary>
    public int Field { get; }

    public PatrolRoute Route { get; }

    /// <summary>Its ships' type.</summary>
    public ShipDef Def { get; }

    /// <summary>Its ships by slot; slot 0 leads.</summary>
    public IReadOnlyList<AiShip> Ships { get; }

    /// <summary>Whether its ships have bodies and brains (near the player), rather than riding the formula.</summary>
    public bool Awake { get; internal set; }

    /// <summary>Its side: <see cref="Team.Patrols"/>, or an arena's team.</summary>
    public Team Team { get; internal set; } = Team.Patrols;

    /// <summary>Spawned for a test or scenario rather than generated from the seed; not saved.</summary>
    public bool Spawned => Field < 0;

    /// <summary>The name its markers show.</summary>
    public string Name => Def.Name;

    /// <summary>Whether any of its ships holds a grudge at a time on the system clock.</summary>
    public bool HasGrudge(double now)
    {
        foreach (AiShip ship in Ships)
        {
            if (ship.Board.HasGrudge(now))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// One AI ship: its place in a patrol, its memory (<see cref="Blackboard"/>), and, while awake,
/// its <see cref="Ship"/> (the same body and numbers the player's ship has).
/// </summary>
public sealed class AiShip
{
    internal AiShip(int id, Patrol patrol, int slot, StarSystem system)
    {
        Id = id;
        Patrol = patrol;
        Slot = slot;
        System = system;
        Hull = patrol.Def.Hull;
        ulong seed = unchecked((ulong)system.Key.ContentSeed * 0x9E3779B97F4A7C15UL + (ulong)id * 0xD1B54A32D192ED03UL);
        Board = new Blackboard
        {
            Random = new AiRandom(seed)
        };
        Settings = AiSettings.Default.WithPersonality(AiSettings.PersonalityStream(seed));
    }

    /// <summary>Stable for a seed: patrols' ships numbered in order. As a target its id is this plus one (<see cref="Blackboard.PlayerTarget"/> is 0).</summary>
    public int Id { get; }

    public Patrol Patrol { get; }

    /// <summary>Its place in the patrol (0 leads).</summary>
    public int Slot { get; }

    public ShipDef Def => Patrol.Def;

    /// <summary>Its side (its patrol's).</summary>
    public Team Team => Patrol.Team;

    /// <summary>The numbers it fights by: the defaults with its own personality, drawn from its seed (so not saved); the arena changes them for a team.</summary>
    public AiSettings Settings { get; set; }

    /// <summary>The body while awake; null on rails.</summary>
    public Ship? Ship { get; internal set; }

    public bool Awake => Ship is not null;

    /// <summary>Its memory: target, grudge, fight situation, goal, random stream.</summary>
    public Blackboard Board { get; }

    /// <summary>The pilot's input for this tick.</summary>
    public ShipIntent Intent;

    /// <summary>Set on a target practice ship (debug): it flies its box instead of its tree. Not saved.</summary>
    public TargetPractice? Practice { get; set; }

    /// <summary>Hits its body has taken (rocks, planets, ships) since the system was made or loaded.</summary>
    public int Collisions { get; internal set; }

    /// <summary>Of its hits, those with rocks.</summary>
    public int RockCollisions { get; internal set; }

    /// <summary>Of its hits, those with ships (the player's or another AI ship).</summary>
    public int ShipCollisions { get; internal set; }

    /// <summary>Its hull's points, 0 up to its type's <see cref="ShipDef.Hull"/>.</summary>
    public float Hull { get; internal set; }

    /// <summary>The system clock (s) a destroyed ship rejoins its patrol at; null while it is whole.</summary>
    public double? RespawnAt { get; internal set; }

    public bool Destroyed => RespawnAt is not null;

    /// <summary>The system clock (s) its laser is ready at.</summary>
    internal double NextShot;

    internal StarSystem System { get; }

    /// <summary>Its id as a target.</summary>
    public int TargetId => Id + 1;
}
