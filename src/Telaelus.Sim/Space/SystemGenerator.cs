using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>Where a rock starts: its hull, pose, and (for a dynamic rock) its drift.</summary>
public sealed record RockSpec(Vector3[] Points, SpacePos Position, Quaternion Rotation, bool Dynamic, Vector3 Velocity, Vector3 Spin);

/// <summary>
/// Makes a solar system from its key: the star at the origin, 1 to 6 planets of any kind in orbit
/// order, and 2 to 4 asteroid fields, each with a patrol. The same key always gives the same
/// system, and every system is made by the same rules: where a player starts is not one of them.
/// Tests pin what it makes; a change that moves anything also raises <c>SaveFormat.Version</c>,
/// since saves name planets, fields, and rocks by index.
/// </summary>
public static class SystemGenerator
{
    /// <summary>The radius (m) of a planet whose day lasts <c>Simulation.DayLength</c>; a larger one turns more slowly.</summary>
    public const float ReferenceRadius = 200_000f;

    /// <summary>How high above the surface a launched ship appears (m), outside the landing zone.</summary>
    public const float LaunchAltitude = 20_000f;

    /// <summary>The rocks in a field.</summary>
    public const int RockCount = 300;

    /// <summary>The fewest and most planets.</summary>
    public const int MinPlanets = 1;
    public const int MaxPlanets = 6;

    /// <summary>The fewest and most asteroid fields.</summary>
    public const int MinFields = 2;
    public const int MaxFields = 4;

    /// <summary>The range of orbits (m from the star): even the nearest is far enough that floats could not place a ship.</summary>
    public const double InnerOrbit = 1e8;
    public const double OuterOrbit = 3e10;

    /// <summary>How far out of the star's plane a planet or field may sit (degrees).</summary>
    public const float MaxTilt = 5f;

    /// <summary>A planet's arrival sphere reaches this far above its surface (m): above the landing zone.</summary>
    public const float PlanetArrivalAltitude = 30_000f;

    /// <summary>A field's arrival sphere's radius about its center (m).</summary>
    public const float FieldArrivalRadius = 25_000f;

    /// <summary>
    /// The star's radius (m): 1,500 km, so it spans about 1.7° from the innermost orbit, 17° from
    /// its arrival sphere, and more as the ship closes in. Nothing collides with it yet.
    /// </summary>
    public const double StarRadius = 1.5e6;

    /// <summary>The star's arrival sphere's radius (m).</summary>
    public const double StarArrivalRadius = 1e7;

    /// <summary>How far ahead of its planet's launch point a near field's near edge is (m).</summary>
    public const float FieldDistance = 30_000f;

    /// <summary>The field's size (m): x across the ship's path, y up, z along it.</summary>
    public static readonly Vector3 FieldSize = new(6_000f, 2_000f, 2_000f);

    /// <summary>Rock sizes (m, the hull's radius before stretching).</summary>
    public const float SmallestRock = 4f;
    public const float LargestRock = 80f;

    /// <summary>Rocks smaller than this are dynamic and drift when hit; the rest are static.</summary>
    public const float DynamicBelow = 20f;

    public static SpacePos StarPosition => new(0, 0, 0);

    /// <summary>A planet's launch point: straight up (+y) from its center, <see cref="LaunchAltitude"/> above its surface.</summary>
    public static SpacePos LaunchPointOver(PlanetBody planet) => planet.Center + new Vector3(0f, (float)(planet.Radius + LaunchAltitude), 0f);

    /// <summary>A launched ship's rotation: level, nose to the horizon (-z), top away from the planet.</summary>
    public static Quaternion LaunchRotation => Quaternion.Identity;

    /// <summary>A planet's near field's center: ahead of its launch point along the launch heading.</summary>
    public static SpacePos NearFieldCenter(PlanetBody planet) =>
        LaunchPointOver(planet) + LaunchRotation * new Vector3(0f, 0f, -(FieldDistance + FieldSize.Z / 2f));

    /// <summary>What a system holds: its planets, fields, and points of interest.</summary>
    public static SystemLayout Layout(SystemKey key)
    {
        var random = SystemRandom.For(key, SystemStream.Layout);
        List<PlanetBody> planets = RollPlanets(key, random);
        PlanetBody? start = DefaultStart(planets);
        List<AsteroidField> fields = RollFields(random, planets, start);
        return new SystemLayout
        {
            PlanetBodies = planets,
            DefaultStartPlanet = start,
            Fields = fields,
            Points = ListPoints(planets, fields)
        };
    }

    private static List<PlanetBody> RollPlanets(SystemKey key, Random random)
    {
        int count = random.Next(MinPlanets, MaxPlanets + 1);
        double span = Math.Log(OuterOrbit / InnerOrbit);
        var planets = new List<PlanetBody>(count);
        for (int i = 0; i < count; i++)
        {
            // Even in the logarithm, jittered within the middle 60% of each slot, so orbits stay in order and apart.
            double t = (i + 0.5 + (random.NextDouble() - 0.5) * 0.6) / count;
            double orbit = InnerOrbit * Math.Exp(span * t);
            var kind = (PlanetKind)random.Next(5);
            (float min, float max) = PlanetKinds.Radius(kind);
            float radius = min + random.NextSingle() * (max - min);
            planets.Add(new PlanetBody
            {
                Index = i,
                Name = Roman(i + 1),
                Kind = kind,
                Center = InOrbit(random, orbit),
                Radius = radius,
                Look = PlanetLook.Roll(SystemRandom.For(key, SystemStream.Look, i), kind)
            });
        }
        return planets;
    }

    /// <summary>The innermost Temperate planet, else the innermost other one a game can start on, else null.</summary>
    private static PlanetBody? DefaultStart(List<PlanetBody> planets)
    {
        return planets.Find(p => p.Kind == PlanetKind.Temperate) ?? planets.Find(p => PlanetKinds.CanStart(p.Kind));
    }

    private static List<AsteroidField> RollFields(Random random, List<PlanetBody> planets, PlanetBody? start)
    {
        var fields = new List<AsteroidField>();
        if (start is not null)
        {
            // Within sight of its launch point, so a first flight has somewhere to go.
            fields.Add(new AsteroidField
            {
                Index = 0,
                Name = FieldName(0),
                Center = NearFieldCenter(start),
                Rotation = LaunchRotation,
                Near = true
            });
        }
        double span = Math.Log(OuterOrbit / InnerOrbit);
        int count = random.Next(MinFields, MaxFields + 1);
        for (int attempt = 0; fields.Count < count && attempt < 100; attempt++)
        {
            SpacePos center = InOrbit(random, InnerOrbit * Math.Exp(span * random.NextDouble()));
            Quaternion rotation = new Quaternion(RandomInBall(random).Normalized(), random.NextSingle() * MathF.Tau).Normalized();
            if (Clear(center, planets, fields))
            {
                fields.Add(new AsteroidField
                {
                    Index = fields.Count,
                    Name = FieldName(fields.Count),
                    Center = center,
                    Rotation = rotation,
                    Near = false
                });
            }
        }
        return fields;
    }

    private static List<PointOfInterest> ListPoints(List<PlanetBody> planets, List<AsteroidField> fields)
    {
        var points = new List<PointOfInterest>
        {
            new()
            {
                Index = 0,
                Name = "Star",
                Kind = PointKind.Star,
                Center = StarPosition,
                ArrivalRadius = StarArrivalRadius
            }
        };
        foreach (PlanetBody planet in planets)
        {
            points.Add(new PointOfInterest
            {
                Index = points.Count,
                Name = planet.Name,
                Kind = PointKind.Planet,
                Center = planet.Center,
                ArrivalRadius = planet.Radius + PlanetArrivalAltitude,
                Planet = planet
            });
        }
        foreach (AsteroidField field in fields)
        {
            points.Add(new PointOfInterest
            {
                Index = points.Count,
                Name = field.Name,
                Kind = PointKind.Field,
                Center = field.Center,
                ArrivalRadius = FieldArrivalRadius
            });
        }
        return points;
    }

    /// <summary>The speed patrols fly their loops at (m/s).</summary>
    public const float PatrolSpeed = 100f;

    /// <summary>The waypoints of a patrol's loop.</summary>
    public const int PatrolWaypoints = 6;

    /// <summary>How far outside the field's box a patrol's loop runs (m).</summary>
    public const float PatrolMargin = 1_500f;

    /// <summary>
    /// A field's patrol, from a stream of its own: a loop of <see cref="PatrolWaypoints"/> waypoints
    /// round the field (an ellipse in the field's plane, <see cref="PatrolMargin"/> outside its box,
    /// each waypoint jittered), 1 to 3 ships, and where along the loop the leader is when the clock
    /// reads 0 (a fraction of the loop).
    /// </summary>
    public static PatrolSpec Patrol(SystemKey key, AsteroidField field)
    {
        var random = SystemRandom.For(key, SystemStream.Patrol, field.Index);
        // A near field's patrol, the first a player who starts here meets, is a single ship.
        int drawn = 1 + random.Next(3);
        int ships = field.Near ? 1 : drawn;
        float across = FieldSize.X / 2f + PatrolMargin;
        float along = FieldSize.Z / 2f + PatrolMargin;
        var waypoints = new List<SpacePos>(PatrolWaypoints);
        for (int k = 0; k < PatrolWaypoints; k++)
        {
            float angle = k * Mathf.Tau / PatrolWaypoints + (random.NextSingle() - 0.5f) * 0.35f;
            float scale = 0.95f + 0.15f * random.NextSingle();
            float height = (random.NextSingle() - 0.5f) * 800f;
            var local = new Vector3(Mathf.Cos(angle) * across * scale, height, Mathf.Sin(angle) * along * scale);
            waypoints.Add(field.Center + field.Rotation * local);
        }
        return new PatrolSpec(waypoints, field.Rotation * Vector3.Up, ships, random.NextDouble());
    }

    /// <summary>A field's rocks, in index order.</summary>
    public static List<RockSpec> Rocks(SystemKey key, AsteroidField field)
    {
        var random = SystemRandom.For(key, SystemStream.Rocks, field.Index);
        SpacePos center = field.Center;
        Quaternion orientation = field.Rotation;
        var rocks = new List<RockSpec>(RockCount);
        for (int i = 0; i < RockCount; i++)
        {
            Vector3 at = new(
                (random.NextSingle() - 0.5f) * FieldSize.X,
                (random.NextSingle() - 0.5f) * FieldSize.Y,
                (random.NextSingle() - 0.5f) * FieldSize.Z);
            float size = SmallestRock + MathF.Pow(random.NextSingle(), 3f) * (LargestRock - SmallestRock);
            Vector3 stretch = new(0.7f + random.NextSingle() * 0.6f, 0.6f + random.NextSingle() * 0.5f, 0.7f + random.NextSingle() * 0.6f);
            Vector3[] points = Icosahedron();
            for (int p = 0; p < points.Length; p++)
            {
                points[p] = points[p] * size * (0.86f + random.NextSingle() * 0.14f) * stretch;
            }
            Quaternion rotation = new(RandomInBall(random).Normalized(), random.NextSingle() * MathF.Tau);
            bool dynamic = size < DynamicBelow;
            Vector3 velocity = dynamic ? RandomInBall(random) * 2f : Vector3.Zero;
            Vector3 spin = dynamic ? RandomInBall(random) * 0.4f : Vector3.Zero;
            rocks.Add(new RockSpec(points, center + orientation * at, orientation == Quaternion.Identity ? rotation : (orientation * rotation).Normalized(), dynamic, velocity, spin));
        }
        return rocks;
    }

    /// <summary>The 12 vertices of a unit icosahedron.</summary>
    public static Vector3[] Icosahedron()
    {
        float t = (1f + MathF.Sqrt(5f)) / 2f;
        var v = new Vector3[]
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (int i = 0; i < v.Length; i++)
        {
            v[i] = v[i].Normalized();
        }
        return v;
    }

    /// <summary>The 20 faces of <see cref="Icosahedron"/> (counter-clockwise from outside), for drawing a rock.</summary>
    public static readonly int[] IcosahedronFaces =
    {
        0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
        1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
        3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
        4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
    };

    /// <summary>A point at a distance from the star, at a random angle in its plane, tilted out of it by up to <see cref="MaxTilt"/>.</summary>
    private static SpacePos InOrbit(Random random, double orbit)
    {
        double angle = random.NextDouble() * Math.Tau;
        double tilt = (random.NextDouble() * 2 - 1) * MaxTilt * Math.PI / 180;
        return new SpacePos(
            orbit * Math.Cos(angle) * Math.Cos(tilt),
            orbit * Math.Sin(tilt),
            orbit * Math.Sin(angle) * Math.Cos(tilt));
    }

    /// <summary>Whether a new field's arrival sphere stays clear of the star's, every planet's, and every field's, with room between.</summary>
    private static bool Clear(SpacePos center, List<PlanetBody> planets, List<AsteroidField> fields)
    {
        const double room = 1e6;
        if (SpacePos.Distance(center, StarPosition) < StarArrivalRadius + FieldArrivalRadius + room)
        {
            return false;
        }
        foreach (PlanetBody planet in planets)
        {
            if (SpacePos.Distance(center, planet.Center) < planet.Radius + PlanetArrivalAltitude + FieldArrivalRadius + room)
            {
                return false;
            }
        }
        foreach (AsteroidField field in fields)
        {
            if (SpacePos.Distance(center, field.Center) < 2 * FieldArrivalRadius + room)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A field's name by its index: "Field A", "Field B".</summary>
    private static string FieldName(int index) => "Field " + (char)('A' + index);

    /// <summary>A planet's numeral by orbit order, from I.</summary>
    private static string Roman(int n)
    {
        string[] numerals = { "I", "II", "III", "IV", "V", "VI" };
        return numerals[n - 1];
    }

    private static Vector3 RandomInBall(Random random)
    {
        while (true)
        {
            var v = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
            if (v.LengthSquared() <= 1f && v.LengthSquared() > 1e-6f)
            {
                return v;
            }
        }
    }
}

/// <summary>A generated patrol: its loop's waypoints and up, its ship count, and its phase (a fraction of the loop).</summary>
public sealed record PatrolSpec(IReadOnlyList<SpacePos> Waypoints, Vector3 Up, int Ships, double Phase);
