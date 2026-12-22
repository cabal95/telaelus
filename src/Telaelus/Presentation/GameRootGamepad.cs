using Godot;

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
