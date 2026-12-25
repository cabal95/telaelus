using System.Collections.Generic;

namespace Telaelus.Sim.Space;

/// <summary>
/// One star system's saved state. Its bodies are regenerated from its key (the server seed and its id) on load and then given
/// the saved poses and motion.
/// </summary>
public sealed class SpaceSaveData
{
    public int ServerSeed { get; set; }

    public ushort SystemId { get; set; }

    /// <summary>The ship, when it is in space; null when it is not.</summary>
    public ShipSaveData? Ship { get; set; }

    /// <summary>The cruise drive while charging or cruising; null when off (and in older saves).</summary>
    public CruiseSaveData? Cruise { get; set; }

    /// <summary>Every dynamic rock's pose and motion, by its index (field by field).</summary>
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

    /// <summary>The system clock (s) (absent in older saves: 0). A session sets it from its own ticks.</summary>
    public double? Clock { get; set; }

    /// <summary>Every generated patrol, by index (absent in older saves: all on rails, with no grudges).</summary>
    public List<PatrolSaveData>? Patrols { get; set; }
}

/// <summary>A patrol: whether it is awake, and each ship's body (when awake) and memory, by slot.</summary>
public sealed class PatrolSaveData
{
    public int Index { get; set; }
    public bool Awake { get; set; }
    public List<AiShipSaveData> Ships { get; set; } = new();
}

/// <summary>
/// An AI ship, by its slot (<see cref="BodySaveData.Index"/>): its body's pose and motion and its
/// throttle when awake, and its blackboard. Its tree is not saved: it is rebuilt and ticks from the
/// root, so the blackboard is all it needs.
/// </summary>
public sealed class AiShipSaveData : BodySaveData
{
    public float Throttle { get; set; }
    public int Target { get; set; } = -1;
    public double GrudgeUntil { get; set; }
    public Telaelus.Sim.Space.Ai.Situation Situation { get; set; }
    public double SituationSince { get; set; }
    public ulong Random { get; set; }
    public Telaelus.Sim.Space.Ai.GoalKind Goal { get; set; }
    public float[] Jink { get; set; } = new float[2];
    public double JinkUntil { get; set; }
    public float[] BreakDirection { get; set; } = new float[3];
    public string Branch { get; set; } = "";
    public float[] AimError { get; set; } = new float[2];
    public double AimUntil { get; set; }
    public double NoseWindowStart { get; set; }
    public int NoseLooks { get; set; }
    public int NoseOn { get; set; }
    public double PullUntil { get; set; }
    public bool Stuck { get; set; }
    public float PullSign { get; set; } = 1f;
    public double BreakStarted { get; set; }
    public int BreakTurn { get; set; }
    public float BreakNose { get; set; } = 180f;
    public float[] EvadeDirection { get; set; } = new float[3];

    /// <summary>A hard break's end (absent when none has been) and when the next may start, and the heading held while extending (Dogfight Tuning; absent in older saves).</summary>
    public double? HardBreakUntil { get; set; }

    public double HardBreakReady { get; set; }

    public float[]? ExtendHeading { get; set; }

    /// <summary>The gunner's track of its target (whose, its last velocity, its smoothed acceleration) and the pilot's last aim, so a loaded fight flies on exactly (absent in older saves: tracking starts again).</summary>
    public int TrackedTarget { get; set; } = Ai.Blackboard.NoTarget;

    public float[]? TargetVelocity { get; set; }

    public float[]? TargetAccel { get; set; }

    public float[]? LastAim { get; set; }

    /// <summary>An awake ship's rotation a tick before, which the flight assist turns the velocity by (absent in older saves: the first tick turns none).</summary>
    public float[]? PreviousRotation { get; set; }
    public Telaelus.Sim.Space.Ai.GoalKind LastGoal { get; set; }
    public float[] LastForward { get; set; } = new float[3];

    /// <summary>Its hull, absent when whole.</summary>
    public float? Hull { get; set; }

    /// <summary>When a destroyed ship rejoins its patrol (system clock, s); absent while it is whole.</summary>
    public double? RespawnAt { get; set; }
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
