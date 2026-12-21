using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>Where a rock starts: its hull, pose, and (for a dynamic rock) its drift.</summary>
public sealed record RockSpec(Vector3[] Points, SpacePos Position, Quaternion Rotation, bool Dynamic, Vector3 Velocity, Vector3 Spin);

/// <summary>
/// Lays out the starter system from a seed: the star at the origin; Home, the starter planet, far
/// from it, with the launch point above it and Field A ahead of the launch point; and 0 to 5 more
/// planets of any kind and 1 to 3 more fields (<see cref="Layout"/>). Home, the launch point, and
/// Field A's rocks are drawn as they were before the rest existed, so older saves keep their
/// rocks. The same seed always gives the same system.
/// </summary>
public static class SystemGenerator
{
    /// <summary>The home planet's distance from the star (m): far enough that floats could not place a ship.</summary>
    public const double PlanetDistance = 1e8;

    /// <summary>The home planet's radius (m): a small moon's size.</summary>
    public const float PlanetRadius = 200_000f;

    /// <summary>How high above the surface a launched ship appears (m), outside the landing zone.</summary>
    public const float LaunchAltitude = 20_000f;

    /// <summary>The rocks in a field.</summary>
    public const int RockCount = 300;

    /// <summary>The fewest and most planets rolled besides Home.</summary>
    public const int MinRolledPlanets = 0;
    public const int MaxRolledPlanets = 5;

    /// <summary>The fewest and most fields besides Field A.</summary>
    public const int MinExtraFields = 1;
    public const int MaxExtraFields = 3;

    /// <summary>The range of rolled orbits (m from the star).</summary>
    public const double InnerOrbit = 1e9;
    public const double OuterOrbit = 3e10;

    /// <summary>How far out of the star's plane a rolled planet or field may sit (degrees).</summary>
    public const float MaxTilt = 5f;

    /// <summary>A planet's arrival sphere reaches this far above its surface (m): above the landing zone.</summary>
    public const float PlanetArrivalAltitude = 30_000f;

    /// <summary>A field's arrival sphere's radius about its center (m).</summary>
    public const float FieldArrivalRadius = 25_000f;

    /// <summary>
    /// The star's radius (m): 1,500 km, so it spans about 1.7° from Home (100,000 km out), 17° from
    /// its arrival sphere, and more as the ship closes in. Nothing collides with it yet.
    /// </summary>
    public const double StarRadius = 1.5e6;

    /// <summary>The star's arrival sphere's radius (m).</summary>
    public const double StarArrivalRadius = 1e7;

    /// <summary>How far ahead of the launch point the field's near edge is (m).</summary>
    public const float FieldDistance = 30_000f;

    /// <summary>The field's size (m): x across the ship's path, y up, z along it.</summary>
    public static readonly Vector3 FieldSize = new(6_000f, 2_000f, 2_000f);

    /// <summary>Rock sizes (m, the hull's radius before stretching).</summary>
    public const float SmallestRock = 4f;
    public const float LargestRock = 80f;

    /// <summary>Rocks smaller than this are dynamic and drift when hit; the rest are static.</summary>
    public const float DynamicBelow = 20f;

    public static SpacePos StarPosition => new(0, 0, 0);

    public static SpacePos PlanetCenter => new(PlanetDistance, 0, 0);

    /// <summary>The launch point: straight up from the planet's center, over its spawn.</summary>
    public static SpacePos LaunchPoint => PlanetCenter + new Vector3(0f, PlanetRadius + LaunchAltitude, 0f);

    /// <summary>A planet's launch point: straight up (+y) from its center, <see cref="LaunchAltitude"/> above its surface (Home's is <see cref="LaunchPoint"/>).</summary>
    public static SpacePos LaunchPointOver(PlanetBody planet) => planet.Center + new Vector3(0f, (float)(planet.Radius + LaunchAltitude), 0f);

    /// <summary>A launched ship's rotation: level, nose to the horizon (-z), top away from the planet.</summary>
    public static Quaternion LaunchRotation => Quaternion.Identity;

    /// <summary>The field's center: ahead of the launch point along the launch heading.</summary>
    public static SpacePos FieldCenter => LaunchPoint + LaunchRotation * new Vector3(0f, 0f, -(FieldDistance + FieldSize.Z / 2f));

    /// <summary>The system for a seed: its planets, fields, and points of interest.</summary>
    public static SystemLayout Layout(int seed)
    {
        // Everything past Home and Field A comes from its own generator, so their draws are unchanged.
        var random = new Random(Mix(seed, 0x5EED));
        var planets = new List<PlanetBody>
        {
            new()
            {
                Index = 0,
                Name = "Home",
                Kind = PlanetKind.Temperate,
                Center = PlanetCenter,
                Radius = PlanetRadius,
                Home = true,
                Look = LookOf(seed, 0, PlanetKind.Temperate)
            }
        };
        int rolled = random.Next(MinRolledPlanets, MaxRolledPlanets + 1);
        double span = Math.Log(OuterOrbit / InnerOrbit);
        for (int i = 0; i < rolled; i++)
        {
            // Even in the logarithm, jittered within the middle 60% of each slot, so orbits stay in order and apart.
            double t = (i + 0.5 + (random.NextDouble() - 0.5) * 0.6) / rolled;
            double orbit = InnerOrbit * Math.Exp(span * t);
            var kind = (PlanetKind)random.Next(5);
            (float min, float max) = PlanetKinds.Radius(kind);
            float radius = min + random.NextSingle() * (max - min);
            planets.Add(new PlanetBody
            {
                Index = planets.Count,
                Name = Roman(planets.Count + 1),
                Kind = kind,
                Center = InOrbit(random, orbit),
                Radius = radius,
                Home = false,
                Look = LookOf(seed, planets.Count, kind)
            });
        }

        var fields = new List<AsteroidField>
        {
            new()
            {
                Index = 0,
                Name = "Field A",
                Center = FieldCenter,
                Rotation = LaunchRotation
            }
        };
        int extra = random.Next(MinExtraFields, MaxExtraFields + 1);
        for (int attempt = 0; fields.Count < extra + 1 && attempt < 100; attempt++)
        {
            SpacePos center = InOrbit(random, InnerOrbit * Math.Exp(span * random.NextDouble()));
            Quaternion rotation = new Quaternion(RandomInBall(random).Normalized(), random.NextSingle() * MathF.Tau).Normalized();
            if (Clear(center, planets, fields))
            {
                fields.Add(new AsteroidField
                {
                    Index = fields.Count,
                    Name = "Field " + (char)('A' + fields.Count),
                    Center = center,
                    Rotation = rotation
                });
            }
        }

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
        return new SystemLayout
        {
            PlanetBodies = planets,
            Fields = fields,
            Points = points
        };
    }

    /// <summary>The speed patrols fly their loops at (m/s).</summary>
    public const float PatrolSpeed = 100f;

    /// <summary>The waypoints of a patrol's loop.</summary>
    public const int PatrolWaypoints = 6;

    /// <summary>How far outside the field's box a patrol's loop runs (m).</summary>
    public const float PatrolMargin = 1_500f;

    /// <summary>
    /// A field's patrol for a seed, from a stream of its own: a loop of <see cref="PatrolWaypoints"/>
    /// waypoints round the field (an ellipse in the field's plane, <see cref="PatrolMargin"/> outside
    /// its box, each waypoint jittered), 1 to 3 ships, and where along the loop the leader is when
    /// the clock reads 0 (a fraction of the loop).
    /// </summary>
    public static PatrolSpec Patrol(int seed, AsteroidField field)
    {
        var random = new Random(Mix(seed, 0xA7001 + field.Index * 7919));
        // Field A's patrol, the first the player meets, is a single ship; the draw is made anyway
        // so its route is the same either way.
        int drawn = 1 + random.Next(3);
        int ships = field.Index == 0 ? 1 : drawn;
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

    /// <summary>A field's rocks for a seed, in index order. Field A's are drawn exactly as they always were.</summary>
    public static List<RockSpec> Rocks(int seed, AsteroidField field)
    {
        var random = new Random(field.Index == 0 ? seed : Mix(seed, 0xF1E1D + field.Index));
        return Rocks(random, field.Center, field.Rotation);
    }

    /// <summary>Field A's rocks for a seed, in index order.</summary>
    public static List<RockSpec> Rocks(int seed)
    {
        return Rocks(new Random(seed), FieldCenter, LaunchRotation);
    }

    private static List<RockSpec> Rocks(Random random, SpacePos center, Quaternion orientation)
    {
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

    /// <summary>A seed for a sub-generator, the same on every run and platform (unlike string or tuple hashes).</summary>
    /// <summary>A planet's look, from a stream of its own, so rolling it draws nothing from the layout's.</summary>
    private static PlanetLook LookOf(int seed, int index, PlanetKind kind)
    {
        return PlanetLook.Roll(new Random(Mix(seed, 0x100C + index * 7919)), kind);
    }

    private static int Mix(int seed, int salt)
    {
        unchecked
        {
            uint h = (uint)seed * 2654435761u ^ (uint)salt * 2246822519u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (int)h;
        }
    }

    /// <summary>A planet's numeral by orbit order (Home is I).</summary>
    private static string Roman(int n)
    {
        string[] numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };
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
