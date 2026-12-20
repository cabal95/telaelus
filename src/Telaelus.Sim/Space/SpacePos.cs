using System;
using Godot;

namespace Telaelus.Sim.Space;

/// <summary>
/// A position in a star system, in meters, in double precision: systems are far larger than a
/// float can place to the centimeter. Differences between nearby positions are small, so they come
/// back as float vectors.
/// </summary>
public readonly record struct SpacePos(double X, double Y, double Z)
{
    /// <summary>The offset from b to a, as a float vector (for nearby positions).</summary>
    public static Vector3 operator -(SpacePos a, SpacePos b)
    {
        return new Vector3((float)(a.X - b.X), (float)(a.Y - b.Y), (float)(a.Z - b.Z));
    }

    public static SpacePos operator +(SpacePos a, Vector3 offset)
    {
        return new SpacePos(a.X + offset.X, a.Y + offset.Y, a.Z + offset.Z);
    }

    /// <summary>The distance between two positions, in double precision.</summary>
    public static double Distance(SpacePos a, SpacePos b)
    {
        double x = a.X - b.X;
        double y = a.Y - b.Y;
        double z = a.Z - b.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>The position a fraction t of the way from a to b.</summary>
    public static SpacePos Lerp(SpacePos a, SpacePos b, double t)
    {
        return new SpacePos(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    }
}
