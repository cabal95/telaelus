using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>Where a rock starts: its hull, pose, and (for a dynamic rock) its drift.</summary>
public sealed record RockSpec(Vector3[] Points, SpacePos Position, Quaternion Rotation, bool Dynamic, Vector3 Velocity, Vector3 Spin);

/// <summary>
/// Lays out a home system from a seed: the star at the origin, the home planet far from it, the
/// launch point above the planet, and an asteroid field ahead of the launch point. The same seed
/// always gives the same system.
/// </summary>
public static class SystemGenerator
{
    /// <summary>The home planet's distance from the star (m): far enough that floats could not place a ship.</summary>
    public const double PlanetDistance = 1e8;

    /// <summary>The home planet's radius (m): a small moon's size.</summary>
    public const float PlanetRadius = 200_000f;

    /// <summary>How high above the surface a launched ship appears (m), outside the landing zone.</summary>
    public const float LaunchAltitude = 20_000f;

    /// <summary>The rocks in the field.</summary>
    public const int RockCount = 300;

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

    /// <summary>A launched ship's rotation: level, nose to the horizon (-z), top away from the planet.</summary>
    public static Quaternion LaunchRotation => Quaternion.Identity;

    /// <summary>The field's center: ahead of the launch point along the launch heading.</summary>
    public static SpacePos FieldCenter => LaunchPoint + LaunchRotation * new Vector3(0f, 0f, -(FieldDistance + FieldSize.Z / 2f));

    /// <summary>The field's rocks for a seed, in index order.</summary>
    public static List<RockSpec> Rocks(int seed)
    {
        var random = new Random(seed);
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
            rocks.Add(new RockSpec(points, FieldCenter + LaunchRotation * at, rotation, dynamic, velocity, spin));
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
