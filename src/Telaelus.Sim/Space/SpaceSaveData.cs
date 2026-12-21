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

    /// <summary>Every station, in the order deployed (absent in older saves: none).</summary>
    public List<StationSaveData>? Stations { get; set; }

    /// <summary>The planet whose station the ship is docked at, or null (absent: not docked).</summary>
    public int? DockedAt { get; set; }

    /// <summary>Every cargo pod, in the order left (absent: none).</summary>
    public List<PodSaveData>? Pods { get; set; }

    /// <summary>The ship's fuel (absent in older saves: a full tank).</summary>
    public float? Fuel { get; set; }

    /// <summary>The ship's hull (absent in older saves: whole).</summary>
    public float? Hull { get; set; }
}

/// <summary>A station: its planet's index and its storage, in order.</summary>
public sealed class StationSaveData
{
    public int Planet { get; set; }
    public List<CargoSaveData> Storage { get; set; } = new();
}

/// <summary>An amount of a resource in a station's storage.</summary>
public sealed class CargoSaveData
{
    public Telaelus.Sim.Resources.ResourceType Type { get; set; }
    public float Amount { get; set; }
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
