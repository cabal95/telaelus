using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

public enum CruiseState
{
    Off,
    Charging,
    Cruising
}

/// <summary>
/// The cruise drive: crosses a system in minutes. It charges for <see cref="ChargeSeconds"/>, then
/// flies the ship straight along its heading, out of the physics, at a speed set by how far the
/// nearest arrival sphere is, until the pilot turns it off or the ship enters an arrival sphere. A
/// point of interest within <see cref="LockAngle"/> of the nose when the charge ends is locked:
/// the heading stays on it for the whole trip. See docs/blueprints/space.md, "The cruise drive".
/// </summary>
public sealed class CruiseDrive
{
    public const float ChargeSeconds = 3f;

    /// <summary>
    /// The top speed the drive's numbers are stated for (m/s). A ship cruises at its top speed over
    /// this times them (<see cref="SpeedScale"/>): a faster ship crosses the system sooner.
    /// </summary>
    public const double ReferenceSpeed = 500;

    /// <summary>The slowest and fastest the drive flies at the reference speed (m/s).</summary>
    public const double MinSpeed = 1_350;
    public const double MaxSpeed = 2e9;

    /// <summary>At the reference speed, the speed is the distance to the nearest arrival sphere over this many seconds.</summary>
    public const double SpeedSeconds = 6;

    /// <summary>How far above a planet's surface the drive stops when headed into it from inside its arrival sphere (m).</summary>
    public const double SurfaceClearance = 1_000;

    /// <summary>
    /// Nearing a locked planet, once it covers this angular radius the nose starts pitching up off
    /// the heading, reaching the planet's limb at arrival, so the planet fills the lower half of
    /// the view rather than the middle (radians; 12°).
    /// </summary>
    public static readonly float PitchFrom = Mathf.DegToRad(12f);

    /// <summary>How near the nose a point of interest must be to lock (radians; 3°).</summary>
    public static readonly float LockAngle = Mathf.DegToRad(3f);

    private readonly HashSet<int> _inside = new();

    public CruiseState State { get; private set; }

    /// <summary>Seconds of the charge left while charging.</summary>
    public float ChargeLeft { get; private set; }

    /// <summary>The direction of travel while cruising.</summary>
    public Vector3 Heading { get; private set; }

    /// <summary>The locked point of interest while cruising toward one.</summary>
    public PointOfInterest? Locked { get; private set; }

    /// <summary>The speed of the last cruising tick (m/s); 0 when not cruising.</summary>
    public double Speed { get; private set; }

    /// <summary>The arrival spheres the ship was inside when the charge ended and has not left since (they do not stop it).</summary>
    public IReadOnlyCollection<int> Inside => _inside;

    internal void StartCharge()
    {
        State = CruiseState.Charging;
        ChargeLeft = ChargeSeconds;
    }

    /// <summary>Counts the charge down; true when it has just run out.</summary>
    internal bool Charge(float dt)
    {
        ChargeLeft = Math.Max(0f, ChargeLeft - dt);
        // Within rounding of zero: 90 ticks of 1/30 s leave a few millionths.
        return ChargeLeft <= 1e-4f;
    }

    internal void Begin(Ship ship, IReadOnlyList<PointOfInterest> points)
    {
        State = CruiseState.Cruising;
        ChargeLeft = 0f;
        Heading = ship.Forward;
        Speed = 0;
        _inside.Clear();
        PointOfInterest? locked = null;
        float best = LockAngle;
        foreach (PointOfInterest point in points)
        {
            if (SpacePos.Distance(ship.Position, point.Center) < point.ArrivalRadius)
            {
                _inside.Add(point.Index);
                continue;
            }
            float angle = Heading.AngleTo(Direction(ship.Position, point.Center));
            if (angle <= best)
            {
                best = angle;
                locked = point;
            }
        }
        Locked = locked;
    }

    internal void Stop()
    {
        State = CruiseState.Off;
        ChargeLeft = 0f;
        Locked = null;
        Speed = 0;
        _inside.Clear();
    }

    /// <summary>
    /// One cruising tick: turns the heading onto a locked point, picks the speed, and moves the
    /// ship along the heading. Returns true when the ship entered an arrival sphere this tick (it
    /// stops at the sphere's surface).
    /// </summary>
    /// <summary>How much faster than the reference a ship type cruises: its top speed over <see cref="ReferenceSpeed"/>.</summary>
    public static double SpeedScale(ShipDef def) => def.TopSpeed / ReferenceSpeed;

    /// <summary>The cruising speed with the nearest arrival sphere this far off (m), for a ship type.</summary>
    public static double SpeedFor(double nearest, ShipDef def)
    {
        double scale = SpeedScale(def);
        return Math.Clamp(nearest / SpeedSeconds * scale, MinSpeed * scale, MaxSpeed * scale);
    }

    internal bool Step(Ship ship, IReadOnlyList<PointOfInterest> points, float dt)
    {
        SpacePos at = ship.Position;
        if (Locked is PointOfInterest target)
        {
            Heading = Direction(at, target.Center);
        }
        double nearest = double.MaxValue;
        foreach (PointOfInterest point in points)
        {
            double gap = SpacePos.Distance(at, point.Center) - point.ArrivalRadius;
            if (_inside.Contains(point.Index))
            {
                if (gap < 0)
                {
                    continue;
                }
                _inside.Remove(point.Index);
            }
            nearest = Math.Min(nearest, gap);
        }
        Speed = SpeedFor(nearest, ship.Def);
        double step = Speed * dt;

        // The first sphere the path enters within this tick's step, if any. A planet's surface
        // stops the drive even inside its arrival sphere, so a cruise never passes through a planet.
        double enter = step;
        foreach (PointOfInterest point in points)
        {
            double t = _inside.Contains(point.Index)
                ? point.Planet is PlanetBody planet ? Entry(at, Heading, point.Center, planet.Radius + SurfaceClearance) : -1
                : Entry(at, Heading, point.Center, point.ArrivalRadius);
            if (t >= 0 && t <= enter)
            {
                enter = t;
            }
        }
        bool arrived = enter < step;
        ship.PreviousPosition = at;
        ship.PreviousRotation = ship.Rotation;
        ship.Position = new SpacePos(at.X + Heading.X * enter, at.Y + Heading.Y * enter, at.Z + Heading.Z * enter);
        float pitch = Locked?.Planet is PlanetBody lockedPlanet ? ApproachPitch(lockedPlanet, ship.Position) : 0f;
        if (pitch > 0f)
        {
            Pitch(ship, pitch);
            ship.Velocity = Heading * (float)Speed;
            ship.Spin = Vector3.Zero;
            return arrived;
        }
        // The nose follows the heading (a locked trip turns the ship with it).
        Vector3 forward = ship.Forward;
        if (forward.AngleTo(Heading) > 1e-5f)
        {
            Vector3 axis = forward.Cross(Heading);
            if (axis.LengthSquared() > 1e-12f)
            {
                ship.Rotation = (new Quaternion(axis.Normalized(), forward.AngleTo(Heading)) * ship.Rotation).Normalized();
            }
        }
        ship.Velocity = Heading * (float)Speed;
        ship.Spin = Vector3.Zero;
        return arrived;
    }

    /// <summary>
    /// How far above the heading the nose points while nearing a planet: 0 until the planet's
    /// angular radius reaches <see cref="PitchFrom"/>, then easing up to that angular radius at
    /// the arrival sphere, where the nose is on the limb (the horizon across the view's middle).
    /// </summary>
    public static float ApproachPitch(PlanetBody planet, SpacePos at)
    {
        double distance = SpacePos.Distance(at, planet.Center);
        double radius = planet.Radius;
        float angular = (float)Math.Asin(Math.Min(1.0, radius / distance));
        float atArrival = (float)Math.Asin(radius / (radius + SystemGenerator.PlanetArrivalAltitude));
        if (angular <= PitchFrom || atArrival <= PitchFrom)
        {
            return 0f;
        }
        float t = Mathf.Clamp((angular - PitchFrom) / (atArrival - PitchFrom), 0f, 1f);
        return angular * t * t * (3f - 2f * t);
    }

    /// <summary>Turns the ship so its nose is the given angle above the heading, toward its own up, with no roll.</summary>
    private void Pitch(Ship ship, float angle)
    {
        Vector3 up = ship.Rotation * Vector3.Up;
        Vector3 off = up - Heading * up.Dot(Heading);
        if (off.LengthSquared() < 1e-8f)
        {
            // The ship's up lies along the heading: any side will do, kept steady from its back.
            Vector3 back = ship.Rotation * Vector3.Back;
            off = back - Heading * back.Dot(Heading);
        }
        off = off.Normalized();
        Vector3 nose = Heading * Mathf.Cos(angle) + off * Mathf.Sin(angle);
        Vector3 noseUp = off * Mathf.Cos(angle) - Heading * Mathf.Sin(angle);
        ship.Rotation = LookRotation(nose, noseUp);
    }

    /// <summary>
    /// The rotation whose nose (-z) is <paramref name="forward"/> and whose top (+y) is
    /// <paramref name="up"/> (perpendicular to it), built from quaternions alone (the sim uses no
    /// <c>Basis</c>): the shortest turn onto the nose, then the roll that brings the top round.
    /// </summary>
    public static Quaternion LookRotation(Vector3 forward, Vector3 up)
    {
        Vector3 axis = Vector3.Forward.Cross(forward);
        float angle = Vector3.Forward.AngleTo(forward);
        Quaternion turn = axis.LengthSquared() > 1e-12f
            ? new Quaternion(axis.Normalized(), angle)
            : angle < 1f ? Quaternion.Identity : new Quaternion(Vector3.Up, Mathf.Pi);
        Vector3 top = turn * Vector3.Up;
        float roll = Mathf.Atan2(forward.Dot(top.Cross(up)), top.Dot(up));
        return (new Quaternion(forward, roll) * turn).Normalized();
    }

    /// <summary>The unit direction from a to b, worked out in double precision.</summary>
    public static Vector3 Direction(SpacePos a, SpacePos b)
    {
        double x = b.X - a.X;
        double y = b.Y - a.Y;
        double z = b.Z - a.Z;
        double length = Math.Sqrt(x * x + y * y + z * z);
        if (length < 1e-9)
        {
            return Vector3.Forward;
        }
        return new Vector3((float)(x / length), (float)(y / length), (float)(z / length));
    }

    /// <summary>How far along a ray from <paramref name="from"/> it enters a sphere; -1 if it never does (or starts inside).</summary>
    private static double Entry(SpacePos from, Vector3 direction, SpacePos center, double radius)
    {
        double ox = from.X - center.X;
        double oy = from.Y - center.Y;
        double oz = from.Z - center.Z;
        double dx = direction.X;
        double dy = direction.Y;
        double dz = direction.Z;
        double a = dx * dx + dy * dy + dz * dz;
        double b = ox * dx + oy * dy + oz * dz;
        double c = ox * ox + oy * oy + oz * oz - radius * radius;
        if (c <= 0)
        {
            return -1;
        }
        double disc = b * b - a * c;
        if (disc < 0 || b > 0)
        {
            return -1;
        }
        return (-b - Math.Sqrt(disc)) / a;
    }

    // ---- Saving ------------------------------------------------------------

    internal CruiseSaveData? Save()
    {
        if (State == CruiseState.Off)
        {
            return null;
        }
        return new CruiseSaveData
        {
            State = State,
            ChargeLeft = ChargeLeft,
            Heading = new[] { Heading.X, Heading.Y, Heading.Z },
            Locked = Locked?.Index ?? -1,
            Inside = new List<int>(_inside)
        };
    }

    internal void Load(CruiseSaveData data, IReadOnlyList<PointOfInterest> points)
    {
        Stop();
        State = data.State;
        ChargeLeft = data.ChargeLeft;
        Heading = data.Heading.Length == 3 ? new Vector3(data.Heading[0], data.Heading[1], data.Heading[2]).Normalized() : Vector3.Forward;
        Locked = data.Locked >= 0 && data.Locked < points.Count ? points[data.Locked] : null;
        foreach (int index in data.Inside)
        {
            _inside.Add(index);
        }
    }
}

/// <summary>The cruise drive's state in a save; absent when it is off.</summary>
public sealed class CruiseSaveData
{
    public CruiseState State { get; set; }

    /// <summary>Seconds of the charge left (charging).</summary>
    public float ChargeLeft { get; set; }

    /// <summary>The heading (cruising).</summary>
    public float[] Heading { get; set; } = new float[3];

    /// <summary>The locked point of interest's index, or -1.</summary>
    public int Locked { get; set; } = -1;

    /// <summary>The arrival spheres the ship has not yet left.</summary>
    public List<int> Inside { get; set; } = new();
}
