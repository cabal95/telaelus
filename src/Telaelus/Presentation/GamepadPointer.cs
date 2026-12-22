using Godot;
using Telaelus.Sim.Sessions;

namespace Telaelus.Presentation;

/// <summary>
/// The controller's pointer (input.md): the left stick moves the real mouse pointer and A clicks
/// with it, so every panel, card, slider, and building works with a controller as it does with the
/// mouse. In the main menu and modal dialogs the right stick scrolls what is under it. It works on
/// the main menu, in dialogs, and on the planet; in flight the sticks fly the ship instead. Its mouse
/// events carry <see cref="InputDevice.PointerDevice"/>, so they are never taken for the mouse.
/// Also the first to see every input event, so it tells <see cref="InputDevice"/> which device is in use.
/// </summary>
public partial class GamepadPointer : Node
{
    /// <summary>The pointer's speed at a full push: UI units a second on a 720-unit-high window, scaled with the height.</summary>
    public const float Speed = 900f;

    /// <summary>Wheel ticks a second the right stick scrolls at a full push.</summary>
    public const float ScrollTicksPerSecond = 12f;

    private readonly AppRoot _app;

    // Whether A has the left button down.
    private bool _down;

    // Wheel ticks owed, on each axis.
    private Vector2 _scroll;

    // Where the mouse is: from every motion event, the mouse's and the pointer's own.
    private Vector2? _position;

    public GamepadPointer(AppRoot app)
    {
        _app = app;
        Name = "GamepadPointer";
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Whether the pointer works now: the main menu, a dialog, or the planet (not in flight).</summary>
    public bool Active => _app.Current == AppRoot.Stage.Menu
        || (_app.Current == AppRoot.Stage.Game && _app.Game is GameRoot game
            && (game.Session.Location != Location.Space || game.Dialogs.Current is not null));

    /// <summary>Whether the right stick scrolls: on the main menu and in modal dialogs.</summary>
    public bool Scrolls => _app.Current == AppRoot.Stage.Menu
        || (_app.Game is GameRoot game && game.Dialogs.CapturesWorldInput);

    /// <summary>Whether the pointer is the player's now: it works and the controller is the device in use.</summary>
    public bool Shown => Active && InputDevice.Current == InputDevice.Kind.Gamepad;

    /// <summary>Where the pointer is, in the window's units: where the mouse last moved to, by the mouse or the stick.</summary>
    public Vector2 Position => _position ?? GetViewport().GetMousePosition();

    public override void _Input(InputEvent @event)
    {
        InputDevice.Observe(@event);
        InputActions.Track(@event);
        if (@event is InputEventMouseMotion motion)
        {
            _position = motion.Position;
        }
        if (!Active || @event.Device == InputDevice.PointerDevice)
        {
            return;
        }
        if (InputActions.Pressed(@event, InputActions.PointerClick))
        {
            _down = true;
            Button(MouseButton.Left, true);
            GetViewport().SetInputAsHandled();
        }
        else if (_down && @event.IsActionReleased(InputActions.PointerClick))
        {
            _down = false;
            Button(MouseButton.Left, false);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!Active)
        {
            if (_down)
            {
                _down = false;
                Button(MouseButton.Left, false);
            }
            _scroll = Vector2.Zero;
            InputDevice.Warped = null;
            return;
        }
        Move((float)delta);
        if (Scrolls)
        {
            Scroll((float)delta);
        }
        else
        {
            _scroll = Vector2.Zero;
        }
    }

    private void Move(float delta)
    {
        Vector2 push = Input.GetVector(InputActions.PointerLeft, InputActions.PointerRight, InputActions.PointerUp, InputActions.PointerDown);
        if (push == Vector2.Zero)
        {
            return;
        }
        Rect2 window = GetViewport().GetVisibleRect();
        // Squared travel: a small push moves the pointer finely, a full one crosses the window quickly.
        float speed = Speed * window.Size.Y / 720f * UserSettings.Current.Gamepad.PointerSpeed;
        Vector2 from = Position;
        Vector2 to = (from + push * push.Length() * speed * delta).Clamp(window.Position, window.End - Vector2.One);
        if (to == from)
        {
            return;
        }
        InputDevice.Warped = to;
        _position = to;
        GetViewport().WarpMouse(to);
        using var motion = new InputEventMouseMotion
        {
            Device = InputDevice.PointerDevice,
            Position = to,
            GlobalPosition = to,
            Relative = to - from,
            ButtonMask = _down ? MouseButtonMask.Left : 0
        };
        Input.ParseInputEvent(motion);
    }

    private void Scroll(float delta)
    {
        Vector2 push = Input.GetVector(InputActions.ScrollLeft, InputActions.ScrollRight, InputActions.ScrollUp, InputActions.ScrollDown);
        _scroll += push * ScrollTicksPerSecond * delta;
        while (Mathf.Abs(_scroll.Y) >= 1f)
        {
            Wheel(_scroll.Y < 0f ? MouseButton.WheelUp : MouseButton.WheelDown);
            _scroll.Y -= Mathf.Sign(_scroll.Y);
        }
        while (Mathf.Abs(_scroll.X) >= 1f)
        {
            Wheel(_scroll.X < 0f ? MouseButton.WheelLeft : MouseButton.WheelRight);
            _scroll.X -= Mathf.Sign(_scroll.X);
        }
        if (push.Y == 0f)
        {
            _scroll.Y = 0f;
        }
        if (push.X == 0f)
        {
            _scroll.X = 0f;
        }
    }

    private void Wheel(MouseButton wheel)
    {
        Button(wheel, true);
        Button(wheel, false);
    }

    private void Button(MouseButton button, bool pressed)
    {
        Vector2 at = Position;
        using var click = new InputEventMouseButton
        {
            Device = InputDevice.PointerDevice,
            ButtonIndex = button,
            Pressed = pressed,
            Factor = 1f,
            Position = at,
            GlobalPosition = at,
            ButtonMask = _down ? MouseButtonMask.Left : 0
        };
        Input.ParseInputEvent(click);
    }
}
