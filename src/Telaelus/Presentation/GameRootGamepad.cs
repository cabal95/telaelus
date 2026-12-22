using Godot;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation;

/// <summary>
/// The controller on the planet (input.md): the left stick walks the player, relative to the view;
/// held, LT turns it to zooming and RT to panning the view.
/// </summary>
public partial class GameRoot
{
    /// <summary>How far ahead of the player, in cells, a stick walk aims each time it is sent.</summary>
    public const float StickWalkAhead = 1.5f;

    /// <summary>How far the stick turns, in degrees, before the walk is aimed again.</summary>
    public const float StickWalkTurn = 10f;

    /// <summary>Seconds a full push of the left stick takes to zoom across the whole range, LT held.</summary>
    public const float StickZoomSeconds = 1.5f;

    /// <summary>Ground units a second a full push pans the view, RT held.</summary>
    public const float StickPanSpeed = 30f;

    private enum ViewStick
    {
        None,
        Zoom,
        Pan
    }

    // The trigger held first, which keeps the left stick until it is let go.
    private ViewStick _viewStick;

    // The player's hull and cruise drive at the last flight frame, to rumble at a hit and the drive engaging.
    private float? _rumbleHull;
    private CruiseState _rumbleCruise;

    // The point the stick walk last aimed at, and the way it went; null while the stick walks nowhere.
    private (Vector3 Target, Vector3 Way)? _stickWalk;

    /// <summary>
    /// The left stick and the triggers on the planet, each frame. Reads nothing (and stops a stick
    /// walk) while a modal or the chat line takes the input.
    /// </summary>
    private void GamepadWorld(float delta, bool worldInput)
    {
        ViewStick held = !worldInput ? ViewStick.None : _viewStick switch
        {
            ViewStick.Zoom when Input.IsActionPressed(InputActions.ZoomView) => ViewStick.Zoom,
            ViewStick.Pan when Input.IsActionPressed(InputActions.PanView) => ViewStick.Pan,
            _ when Input.IsActionPressed(InputActions.ZoomView) => ViewStick.Zoom,
            _ when Input.IsActionPressed(InputActions.PanView) => ViewStick.Pan,
            _ => ViewStick.None
        };
        _viewStick = held;
        Vector2 stick = worldInput
            ? Input.GetVector(InputActions.WalkLeft, InputActions.WalkRight, InputActions.WalkUp, InputActions.WalkDown)
            : Vector2.Zero;
        switch (held)
        {
            case ViewStick.Zoom:
                StopStickWalk();
                CameraSettings camera = UserSettings.Current.Camera;
                // Up (negative y) zooms in: a smaller view.
                float rate = (_camera.MaxSize - _camera.MinSize) / StickZoomSeconds * camera.ZoomSpeed * (camera.InvertZoom ? -1f : 1f);
                if (stick.Y != 0f)
                {
                    _camera.ZoomTo(_camera.ZoomLevel + stick.Y * rate * delta);
                }
                break;
            case ViewStick.Pan:
                StopStickWalk();
                if (stick != Vector2.Zero)
                {
                    _camera.PanBy(GroundWay(stick) * stick.Length() * StickPanSpeed * delta);
                }
                break;
            default:
                StickWalk(stick);
                break;
        }
    }

    /// <summary>
    /// The pitch and yaw actions as (yaw left, pitch up), each -1 to 1. With the controller in use they
    /// are the right stick, read as one push through the flight stick's curve (as the mouse's virtual
    /// stick is), times Flight sensitivity, with Invert Y-axis (flight); on the keyboard, the arrow
    /// keys as they are.
    /// </summary>
    private static Vector2 PitchYaw()
    {
        if (InputDevice.Current != InputDevice.Kind.Gamepad)
        {
            return new Vector2(
                InputActions.Axis(InputActions.YawRight, InputActions.YawLeft),
                InputActions.Axis(InputActions.PitchDown, InputActions.PitchUp));
        }
        Settings settings = UserSettings.Current;
        Vector2 push = Input.GetVector(InputActions.YawRight, InputActions.YawLeft, InputActions.PitchDown, InputActions.PitchUp);
        Vector2 turn = Space.FlightStick.Shape(push, settings.Flight.StickCurve) * settings.Gamepad.FlightSensitivity;
        return new Vector2(turn.X, settings.Gamepad.InvertFlight ? -turn.Y : turn.Y);
    }

    /// <summary>
    /// Rumbles at a hit on the player's ship (stronger as more of the hull goes at once; a quarter of it
    /// is the strongest) and as the cruise drive engages. Each flight frame.
    /// </summary>
    private void FlightRumble()
    {
        StarSystem system = _session.System;
        if (system.Ship is null)
        {
            _rumbleHull = null;
            return;
        }
        if (_rumbleHull is float before && system.Hull < before)
        {
            float share = Mathf.Clamp((before - system.Hull) / (_session.ShipDef.Hull * 0.25f), 0f, 1f);
            Rumble.Pulse(0.3f + 0.5f * share, 0.8f * share, 0.15f + 0.15f * share);
        }
        _rumbleHull = system.Hull;
        if (system.Cruise.State == CruiseState.Cruising && _rumbleCruise != CruiseState.Cruising)
        {
            Rumble.Pulse(0.4f, 0.2f, 0.3f);
        }
        _rumbleCruise = system.Cruise.State;
    }

    /// <summary>The stick's direction on the ground as the view shows it: up is away from the camera.</summary>
    private Vector3 GroundWay(Vector2 stick)
    {
        Basis basis = _camera.GlobalTransform.Basis;
        Vector3 right = new Vector3(basis.X.X, 0f, basis.X.Z).Normalized();
        Vector3 away = new Vector3(-basis.Z.X, 0f, -basis.Z.Z).Normalized();
        return (right * stick.X - away * stick.Y).Normalized();
    }

    /// <summary>
    /// Walks where the stick points, through the walk command a click sends: a point a cell and a
    /// half ahead, aimed again when the stick turns or the player nears it, so the walk's pathing keeps
    /// the player on explored, walkable ground and round buildings. Letting go stops the walk.
    /// </summary>
    private void StickWalk(Vector2 stick)
    {
        if (stick == Vector2.Zero)
        {
            StopStickWalk();
            return;
        }
        Vector3 way = GroundWay(stick);
        Vector3 at = _sim.Player.Position;
        bool aim = _stickWalk is not (Vector3 target, Vector3 last)
            || Mathf.RadToDeg(last.AngleTo(way)) > StickWalkTurn
            || new Vector2(at.X - target.X, at.Z - target.Z).Length() < StickWalkAhead / 2f
            || _sim.Player.Path.Count == 0;
        if (!aim)
        {
            return;
        }
        Vector3 ahead = at + way * StickWalkAhead;
        _sim.WalkTo(ahead.X, ahead.Z);
        _stickWalk = (ahead, way);
    }

    private void StopStickWalk()
    {
        if (_stickWalk is null)
        {
            return;
        }
        _stickWalk = null;
        _sim.StopWalking();
    }
}
