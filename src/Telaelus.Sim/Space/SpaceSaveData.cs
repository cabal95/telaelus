using System.Collections.Generic;

namespace Telaelus.Sim.Space;

/// <summary>
/// One star system's saved state. Its bodies are regenerated from the seed on load and then given
/// the saved poses and motion.
/// </summary>
public sealed class SpaceSaveData
{
    public int Seed { get; set; }

    /// <summary>The ship, when it is in space; null when it is not.</summary>
    public ShipSaveData? Ship { get; set; }

    /// <summary>The cruise drive while charging or cruising; null when off (and in older saves).</summary>
    public CruiseSaveData? Cruise { get; set; }

    /// <summary>Every dynamic rock's pose and motion, by its index (Field A's first, then each other field's).</summary>
    public List<BodySaveData> Rocks { get; set; } = new();
}

/// <summary>A body's pose and motion: position (3 doubles), rotation (x, y, z, w), velocity, spin.</summary>
public class BodySaveData
{
    public int Index { get; set; }
    public double[] Position { get; set; } = new double[3];
    public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
    public float[] Velocity { get; set; } = new float[3];
    public float[] Spin { get; set; } = new float[3];
}

/// <summary>The ship's pose and motion, its type, and its throttle.</summary>
public sealed class ShipSaveData : BodySaveData
{
    public string Type { get; set; } = "";
    public float Throttle { get; set; }
}
