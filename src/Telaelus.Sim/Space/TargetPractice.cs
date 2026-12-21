using Godot;
using Telaelus.Sim.Space.Ai;

namespace Telaelus.Sim.Space;

/// <summary>
/// Target practice (debug, possibly temporary): a Patrol that never fights or evades, flying a
/// box: straight for <see cref="LegSeconds"/>, a 90° turn, and on round. Its tree never ticks, so
/// a hit gives it a grudge that changes nothing. Its speed is a share of its top speed; its size
/// can be scaled (hull box and model together) to try how big a target feels.
/// </summary>
public sealed class TargetPractice
{
    /// <summary>Each side of the box is flown this long (s).</summary>
    public const double LegSeconds = 10.0;

    /// <summary>A practice ship's hull: enough to take a long string of hits.</summary>
    public const float PracticeHull = 300f;

    /// <summary>The direction of the current leg.</summary>
    public Vector3 Heading { get; private set; }

    /// <summary>The box's up: each turn is a yaw round it.</summary>
    public Vector3 Up { get; }

    /// <summary>The legs begun since it spawned (1 on its first).</summary>
    public int Leg { get; private set; } = 1;

    /// <summary>The share of the top speed it flies at, 0.1 to 1.</summary>
    public float SpeedShare { get; set; }

    private double _legStarted;

    public TargetPractice(Vector3 heading, Vector3 up, float speedShare, double now)
    {
        Heading = heading.Normalized();
        Up = FightGeometry.Square(heading, up).Normalized();
        SpeedShare = speedShare;
        _legStarted = now;
    }

    /// <summary>The intent for this tick: the leg's heading at its speed (bent round rocks), turning 90° at each leg's end.</summary>
    public ShipIntent Fly(AiShip ai, Ship ship, double now, float dt)
    {
        if (now - _legStarted >= LegSeconds)
        {
            Heading = new Quaternion(Up, Mathf.Pi / 2f) * Heading;
            _legStarted = now;
            Leg++;
        }
        Vector3 desired = Heading * (ai.Def.TopSpeed * Mathf.Clamp(SpeedShare, 0.05f, 1f));
        // Round any rock or planet in the way, as every AI ship does.
        desired = AiPilot.Avoid(ai, ship, desired);
        return AiPilot.Control(ship, ai.Def, desired, Up, Vector2.Zero, false, dt, ai.Settings);
    }

    /// <summary>The practice ship's type: a Patrol with its hull box and model scaled, and a deep hull.</summary>
    public static ShipDef Def(float scale) => ShipDef.Patrol with
    {
        HalfExtents = ShipDef.Patrol.HalfExtents * scale,
        ModelScale = scale,
        GunPoint = ShipDef.Patrol.GunPoint * scale,
        EyePoint = ShipDef.Patrol.EyePoint * scale,
        Hull = PracticeHull
    };
}
