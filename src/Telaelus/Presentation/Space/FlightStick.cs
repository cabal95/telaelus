using Godot;

namespace Telaelus.Presentation.Space;

/// <summary>How the mouse turns the ship in flight (space.md, "Controls").</summary>
public enum FlightMouse
{
    /// <summary>A virtual stick: motion moves a pointer in a disc, and its offset is a held turn.</summary>
    Stick,

    /// <summary>Motion since the last tick is the turn; no motion, no turn.</summary>
    Direct
}

/// <summary>The flight settings (<c>UserSettings</c>'s <c>flight</c> section), each clamped to its range.</summary>
public sealed record FlightSettings
{
    public FlightMouse MouseMode { get; init; } = FlightMouse.Stick;

    /// <summary>Pixels of mouse motion for full deflection.</summary>
    public float StickTravel { get; init; } = 300f;

    /// <summary>The centering zone's radius, a share of the stick's.</summary>
    public float StickCenterZone { get; init; } = 0.15f;

    /// <summary>Seconds the stick takes to drift from the zone's edge to the center.</summary>
    public float StickCenterSeconds { get; init; } = 1.5f;

    /// <summary>The curve's exponent: the turn is the offset's length to this power.</summary>
    public float StickCurve { get; init; } = 1.6f;

    /// <summary>Scales the Direct mode's turn per pixel.</summary>
    public float DirectSensitivity { get; init; } = 1f;

    public bool InvertPitch { get; init; }

    /// <summary>The same settings with every number clamped into its range.</summary>
    public FlightSettings Clamped() => this with
    {
        StickTravel = Mathf.Clamp(StickTravel, 100f, 1_000f),
        StickCenterZone = Mathf.Clamp(StickCenterZone, 0f, 0.4f),
        StickCenterSeconds = Mathf.Clamp(StickCenterSeconds, 0.25f, 5f),
        StickCurve = Mathf.Clamp(StickCurve, 1f, 3f),
        DirectSensitivity = Mathf.Clamp(DirectSensitivity, 0.25f, 4f)
    };
}

/// <summary>
/// The mouse's turn in flight. In Stick mode motion moves a point in the unit disc that stays where
/// it is left, except inside the centering zone, where it drifts back to the center; the turn is the
/// point's offset through the curve. In Direct mode the turn is the motion since the last tick.
/// X is yaw (screen right) and Y is pitch (screen down); the caller maps them to the ship's axes.
/// </summary>
public sealed class FlightStick
{
    /// <summary>Direct mode: turn (full deflection) per pixel of motion between ticks.</summary>
    public const float MouseTurn = 0.02f;

    private Vector2 _motion;

    public FlightStick(FlightSettings settings)
    {
        Settings = settings.Clamped();
    }

    public FlightSettings Settings { get; private set; }

    /// <summary>Takes changed settings (the Options screen), centering the stick when the mode changes.</summary>
    public void Apply(FlightSettings settings)
    {
        bool modeChanged = settings.MouseMode != Settings.MouseMode;
        Settings = settings.Clamped();
        if (modeChanged)
        {
            Center();
        }
    }

    public FlightMouse Mode
    {
        get => Settings.MouseMode;
        set
        {
            Settings = Settings with
            {
                MouseMode = value
            };
            Center();
        }
    }

    /// <summary>The stick's point in the unit disc (Stick mode; the center in Direct).</summary>
    public Vector2 Point { get; private set; }

    /// <summary>Whether the point is inside the centering zone (where it drifts home).</summary>
    public bool InZone => Point.Length() < Settings.StickCenterZone;

    /// <summary>The stick's shaped turn (zero in Direct mode).</summary>
    public Vector2 StickTurn => Mode == FlightMouse.Stick ? Shape(Point, Settings.StickCurve) : Vector2.Zero;

    /// <summary>Mouse motion: moves the stick, or adds to the motion Direct mode turns by.</summary>
    public void Move(Vector2 relative)
    {
        if (Mode == FlightMouse.Stick)
        {
            Point = (Point + relative / Settings.StickTravel).LimitLength(1f);
        }
        else
        {
            _motion += relative;
        }
    }

    /// <summary>Puts the stick at a point (clamped to the disc); for scenarios.</summary>
    public void Set(Vector2 point)
    {
        Point = Mode == FlightMouse.Stick ? point.LimitLength(1f) : Vector2.Zero;
    }

    /// <summary>The stick to the center and any motion dropped, at once.</summary>
    public void Center()
    {
        Point = Vector2.Zero;
        _motion = Vector2.Zero;
    }

    /// <summary>Inside the centering zone, moves the point toward the center at the zone's radius per <c>StickCenterSeconds</c>.</summary>
    public void Drift(float seconds)
    {
        float length = Point.Length();
        if (length == 0f || length >= Settings.StickCenterZone)
        {
            return;
        }
        float step = Settings.StickCenterZone / Settings.StickCenterSeconds * seconds;
        Point = length <= step ? Vector2.Zero : Point * ((length - step) / length);
    }

    /// <summary>The turn for this tick (pitch on Y, inverted when set), and the Direct motion cleared.</summary>
    public Vector2 TakeTurn()
    {
        Vector2 turn = Mode == FlightMouse.Stick
            ? StickTurn
            : _motion * MouseTurn * Settings.DirectSensitivity;
        _motion = Vector2.Zero;
        return Settings.InvertPitch ? new Vector2(turn.X, -turn.Y) : turn;
    }

    /// <summary>The curve: the same direction, with a length of the offset's length (at most 1) to the power <paramref name="curve"/>.</summary>
    public static Vector2 Shape(Vector2 offset, float curve)
    {
        float length = offset.Length();
        if (length == 0f)
        {
            return Vector2.Zero;
        }
        return offset / length * Mathf.Pow(Mathf.Min(length, 1f), curve);
    }
}
