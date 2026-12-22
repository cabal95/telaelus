using System;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// An orthographic camera that holds the fixed 2.5D angle, follows the player, and
/// zooms with the mouse wheel. Orientation is set once and never changed, so the angle
/// stays locked while the camera pans.
/// <para>
/// It looks at a ground point (<see cref="GroundCenter"/>). <b>Attached</b>, that point
/// glides after the player. A drag (<see cref="BeginDrag"/>) <b>detaches</b> it: the ground
/// point under the pointer stays under the pointer while it moves, the camera ignores the
/// player, and its center is kept inside <see cref="Bounds"/>. <see cref="ReturnToPlayer"/>
/// brings it back, sliding over <see cref="SlideSeconds"/> or jumping straight there.
/// </para>
/// The zoom is the world units visible across <see cref="ReferenceHeight"/> pixels of
/// window height. Godot's orthographic size is the visible world height, which it
/// keeps when the window changes; so each frame the size is the zoom scaled by the
/// viewport height, keeping pixels per world unit fixed: a bigger window shows more
/// of the map at the same scale.
/// </summary>
public partial class CameraRig : Camera3D
{
    /// <summary>
    /// The direction from the target to the camera, and its base distance. Its ground
    /// projection sets the view yaw.
    /// </summary>
    public static readonly Vector3 Offset = new(14, 16, 14);

    /// <summary>How long the camera slides back to the player when they are on screen.</summary>
    public const float SlideSeconds = 0.25f;

    /// <summary>Pointer travel (pixels) before a press becomes a drag; less is a click.</summary>
    public const float DragThreshold = 4f;

    /// <summary>
    /// How far the camera sits from its target: the offset's length plus the visible
    /// world height. An orthographic view looks the same from any distance, but the
    /// lower edge of a tall view would otherwise dip below the ground and clip it.
    /// </summary>
    public float ViewDistance => Offset.Length() + Size;

    [Export] public float FollowSpeed = 10f;
    [Export] public float ZoomStep = 1.5f;
    [Export] public float MinSize = 16f;
    [Export] public float MaxSize = 40f;

    /// <summary>The window height (pixels) at which the orthographic size equals the zoom.</summary>
    public const float ReferenceHeight = 720f;

    private Vector3 _player;
    private Vector3 _center;

    // A drag in progress: where the press was, and the ground point grabbed there.
    private Vector2? _pressAt;
    private Vector3 _grabbed;
    private bool _dragging;

    // A slide back to the player in progress: where it started and how far along it is.
    private Vector3 _slideFrom;
    private float _slideTime = -1f;

    /// <summary>World units visible across <see cref="ReferenceHeight"/> pixels of window height.</summary>
    public float ZoomLevel { get; private set; } = 28f;

    /// <summary>The ground point at the center of the view.</summary>
    public Vector3 GroundCenter => _center;

    /// <summary>Whether the camera has been dragged away and does not follow the player.</summary>
    public bool Detached { get; private set; }

    /// <summary>Whether a press is held that may become a drag (or already is one).</summary>
    public bool Pressing => _pressAt is not null;

    /// <summary>The ground rectangle (x and z) the view's center must stay in while detached, or null for none.</summary>
    public Func<Rect2?> Bounds { get; set; } = () => null;

    public override void _Ready()
    {
        Projection = ProjectionType.Orthogonal;
        ApplyZoom();
        _center = _player;
        Place();
        LookAt(_center, Vector3.Up);
        FitDepthToGround(this);
        Current = true;
    }

    /// <summary>The player's position, followed while the camera is attached.</summary>
    public void SetTarget(Vector3 target) => _player = target;

    public override void _Process(double delta)
    {
        ApplyZoom();
        if (_slideTime >= 0f)
        {
            _slideTime += (float)delta;
            float t = Mathf.Min(1f, _slideTime / SlideSeconds);
            float eased = 1f - Mathf.Pow(1f - t, 3f); // ease out
            _center = _slideFrom.Lerp(_player, eased);
            if (t >= 1f)
            {
                _slideTime = -1f;
            }
        }
        else if (!Detached)
        {
            _center = _center.Lerp(_player, (float)Mathf.Min(1.0, FollowSpeed * delta));
        }
        Place();
    }

    /// <summary>
    /// Brings a detached camera back to the player: sliding when they are on screen,
    /// jumping straight there when not. It then follows them again.
    /// </summary>
    public void ReturnToPlayer(bool playerOnScreen)
    {
        CancelDrag();
        if (!Detached && _slideTime < 0f)
        {
            return;
        }
        Detached = false;
        if (playerOnScreen)
        {
            _slideFrom = _center;
            _slideTime = 0f;
        }
        else
        {
            _slideTime = -1f;
            _center = _player;
            Place();
        }
    }

    /// <summary>
    /// Puts the camera on the player at once, attached, with no slide or follow easing (scenarios
    /// use it after resetting the map or moving the player, so their first frames see a settled view).
    /// </summary>
    public void JumpTo(Vector3 player)
    {
        CancelDrag();
        Detached = false;
        _slideTime = -1f;
        _player = player;
        _center = player;
        Place();
    }

    /// <summary>A press over the world that may become a drag of the map.</summary>
    public void BeginDrag(Vector2 screen)
    {
        _pressAt = screen;
        _dragging = false;
        _grabbed = GroundPoint(screen);
    }

    /// <summary>
    /// The pointer moved while pressed: past <see cref="DragThreshold"/> the camera
    /// detaches, and from then on the grabbed ground point stays under the pointer.
    /// </summary>
    public void DragTo(Vector2 screen)
    {
        if (_pressAt is not Vector2 start)
        {
            return;
        }
        if (!_dragging)
        {
            if (screen.DistanceTo(start) <= DragThreshold)
            {
                return;
            }
            _dragging = true;
            Detached = true;
            _slideTime = -1f;
        }
        Vector3 under = GroundPoint(screen);
        _center += _grabbed - under;
        _center = Clamp(_center);
        Place();
    }

    /// <summary>Whether the press has moved past <see cref="DragThreshold"/> and is panning (else it is still a click).</summary>
    public bool Dragging => _dragging;

    /// <summary>The press ended (or was cancelled).</summary>
    public void CancelDrag()
    {
        _pressAt = null;
        _dragging = false;
    }

    /// <summary>
    /// Moves the view's center to a ground point (the minimap's click and drag): the camera
    /// detaches, as a drag does, and the center is kept inside <see cref="Bounds"/>.
    /// </summary>
    public void CenterOn(Vector3 ground)
    {
        CancelDrag();
        Detached = true;
        _slideTime = -1f;
        _center = Clamp(new Vector3(ground.X, 0f, ground.Z));
        Place();
    }

    /// <summary>Moves the view's center by a ground offset (the controller's pan): detached, inside <see cref="Bounds"/>.</summary>
    public void PanBy(Vector3 by)
    {
        CenterOn(_center + by);
    }

    /// <summary>The ground points under the view's four corners: top left, top right, bottom right, bottom left.</summary>
    public Vector3[] GroundCorners()
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        return new[]
        {
            GroundPoint(Vector2.Zero),
            GroundPoint(new Vector2(size.X, 0f)),
            GroundPoint(size),
            GroundPoint(new Vector2(0f, size.Y))
        };
    }

    /// <summary>
    /// The 2D rotation (radians) that turns the ground's axes (x right, z down) to match the screen:
    /// the direction the camera looks along the ground points straight up.
    /// </summary>
    public static float ScreenTurn
    {
        get
        {
            float fx = -Offset.X;
            float fz = -Offset.Z;
            return -Mathf.Pi / 2f - Mathf.Atan2(fz, fx);
        }
    }

    /// <summary>Whether a world point is inside the visible view.</summary>
    public bool IsOnScreen(Vector3 world, Rect2 visible)
    {
        return visible.HasPoint(UnprojectPosition(world));
    }

    private Vector3 Clamp(Vector3 center)
    {
        if (Bounds() is not Rect2 bounds)
        {
            return center;
        }
        return new Vector3(
            Mathf.Clamp(center.X, bounds.Position.X, bounds.End.X),
            center.Y,
            Mathf.Clamp(center.Z, bounds.Position.Y, bounds.End.Y));
    }

    /// <summary>Puts the camera at its distance from the center along the fixed angle.</summary>
    private void Place()
    {
        Position = _center + Offset.Normalized() * ViewDistance;
        FitDepthToGround(this);
    }

    /// <summary>How far below the ground anything drawn reaches (river and lake beds).</summary>
    private const float DeepestReach = 4f;

    /// <summary>
    /// Fits an orthographic camera's far plane to the ground in view (the game's camera and the
    /// menu town's). Under an orthographic camera Godot spreads the sun's shadow splits from the
    /// near plane to the far one, ignoring the light's shadow max distance, so a far plane just deep
    /// enough for the view keeps shadow texels small; at thousands the whole view fell in one coarse
    /// split, and thin shadows flickered as the sun turned. The near plane stays at the camera
    /// (pulled in to the ground, it lost shadows near the bottom of the view).
    /// </summary>
    public static void FitDepthToGround(Camera3D camera)
    {
        if (!camera.IsInsideTree())
        {
            return;
        }
        Vector2 size = camera.GetViewport().GetVisibleRect().Size;
        Vector3 forward = -camera.GlobalBasis.Z;
        float rise = -forward.Y;
        // Not yet looking down at the ground (before its first LookAt): its rays never meet it.
        if (rise < 0.05f)
        {
            return;
        }
        float farthest = 0f;
        foreach (Vector2 screen in new[] { Vector2.Zero, new Vector2(size.X, 0f), size, new Vector2(0f, size.Y) })
        {
            Vector3 origin = camera.ProjectRayOrigin(screen);
            Vector3 normal = camera.ProjectRayNormal(screen);
            Vector3 corner = origin + normal * (-origin.Y / normal.Y);
            float depth = (corner - camera.GlobalPosition).Dot(forward);
            farthest = Mathf.Max(farthest, depth);
        }
        camera.Far = farthest + DeepestReach * rise + 1f;
    }

    /// <summary>Where the ray through a screen point meets the ground (y = 0).</summary>
    private Vector3 GroundPoint(Vector2 screen)
    {
        Vector3 origin = ProjectRayOrigin(screen);
        Vector3 normal = ProjectRayNormal(screen);
        float t = Mathf.Abs(normal.Y) > 1e-4f ? -origin.Y / normal.Y : 0f;
        Vector3 hit = origin + normal * t;
        return new Vector3(hit.X, 0f, hit.Z);
    }

    private void ApplyZoom()
    {
        float height = GetViewport().GetVisibleRect().Size.Y;
        Size = ZoomLevel * (height > 0f ? height / ReferenceHeight : 1f);
    }

    /// <summary>Sets the zoom (world units across the reference height), within the zoom limits.</summary>
    public void ZoomTo(float size)
    {
        ZoomLevel = Mathf.Clamp(size, MinSize, MaxSize);
        ApplyZoom();
        Place();
    }

    /// <summary>Positive steps zoom out, negative zoom in.</summary>
    public void Zoom(float steps)
    {
        ZoomLevel = Mathf.Clamp(ZoomLevel + steps * ZoomStep, MinSize, MaxSize);
        ApplyZoom();
        Place();
    }
}
