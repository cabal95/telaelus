using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Telaelus.Presentation;

/// <summary>Where an action is read, so two actions can share a binding only where they are never read together.</summary>
public enum InputContext
{
    /// <summary>Everywhere: the main menu, dialogs, the planet, and space.</summary>
    Global,

    /// <summary>The main menu and modal dialogs.</summary>
    Menus,

    /// <summary>On the planet, outside modals.</summary>
    Planet,

    /// <summary>In space, outside modals.</summary>
    Space,

    /// <summary>On the planet and in space.</summary>
    World,

    /// <summary>Wherever the controller's pointer shows: the main menu, modal dialogs, and the planet (not flight).</summary>
    Pointer
}

/// <summary>One named action: its id in Godot's input map, its label for Options, where it is read, and its default bindings.</summary>
public sealed record InputAction(string Id, string Label, InputContext Context, bool Rebindable, IReadOnlyList<InputEvent> Defaults);

/// <summary>
/// Every key and mouse button the game acts on, as a named action in Godot's input map
/// (docs/blueprints/input.md). Code reads actions by these ids, never keys by name, and text that
/// names a key builds it from <see cref="Label"/>, so remapping and controllers change one place.
/// </summary>
public static class InputActions
{
    public const string Menu = "menu";
    public const string Confirm = "confirm";
    public const string Chat = "chat";
    public const string ChatCommand = "chat_command";
    public const string DebugOverlay = "debug_overlay";
    public const string Land = "land";
    public const string Harvest = "harvest";
    public const string BuildMenu = "build_menu";
    public const string Inventory = "inventory";
    public const string Research = "research";
    public const string Minimap = "minimap";
    public const string Network = "network";
    public const string Recenter = "recenter";
    public const string Rotate = "rotate";
    public const string ZoomIn = "zoom_in";
    public const string ZoomOut = "zoom_out";
    public const string ThrottleUp = "throttle_up";
    public const string ThrottleDown = "throttle_down";
    public const string PitchUp = "pitch_up";
    public const string PitchDown = "pitch_down";
    public const string YawLeft = "yaw_left";
    public const string YawRight = "yaw_right";
    public const string RollLeft = "roll_left";
    public const string RollRight = "roll_right";
    public const string Fire = "fire";
    public const string Cruise = "cruise";
    public const string MatchSpeed = "match_speed";
    public const string View = "view";
    public const string RideNext = "ride_next";
    public const string PointerLeft = "pointer_left";
    public const string PointerRight = "pointer_right";
    public const string PointerUp = "pointer_up";
    public const string PointerDown = "pointer_down";
    public const string PointerClick = "pointer_click";
    public const string ScrollLeft = "scroll_left";
    public const string ScrollRight = "scroll_right";
    public const string ScrollUp = "scroll_up";
    public const string ScrollDown = "scroll_down";
    public const string WalkLeft = "walk_left";
    public const string WalkRight = "walk_right";
    public const string WalkUp = "walk_up";
    public const string WalkDown = "walk_down";
    public const string WalkHere = "walk_here";
    public const string ZoomView = "zoom_view";
    public const string PanView = "pan_view";

    public static IReadOnlyList<InputAction> All { get; } = new[]
    {
        Action(Menu, "Menu and back", InputContext.Global, KeyAt(Key.Escape), Pad(JoyButton.Start), Pad(JoyButton.B)),
        Action(Confirm, "Confirm", InputContext.Menus, KeyAt(Key.Enter), KeyAt(Key.KpEnter)),
        Action(Chat, "Chat", InputContext.World, KeyAt(Key.Enter), KeyAt(Key.KpEnter)),
        Action(ChatCommand, "Chat command", InputContext.World, KeyAt(Key.Slash), KeyAt(Key.KpDivide)),
        new InputAction(DebugOverlay, "Debug overlay", InputContext.World, false, new[] { KeyAt(Key.F3) }),
        Action(Land, "Land, dock, and undock", InputContext.World, KeyAt(Key.L), Pad(JoyButton.Y)),
        Action(Harvest, "Harvest and collect", InputContext.Planet, KeyAt(Key.E), Pad(JoyButton.X)),
        Action(BuildMenu, "Build menu", InputContext.Planet, KeyAt(Key.B), Pad(JoyButton.RightShoulder)),
        Action(Inventory, "Inventory", InputContext.Planet, KeyAt(Key.I), Pad(JoyButton.DpadDown)),
        Action(Research, "Research", InputContext.Planet, KeyAt(Key.T), Pad(JoyButton.DpadUp)),
        Action(Minimap, "Minimap", InputContext.Planet, KeyAt(Key.M), Pad(JoyButton.DpadRight)),
        Action(Network, "Network overlay", InputContext.Planet, KeyAt(Key.N), Pad(JoyButton.DpadLeft)),
        Action(Recenter, "Back to the player", InputContext.Planet, KeyAt(Key.Space), Pad(JoyButton.RightStick)),
        Action(Rotate, "Turn the building", InputContext.Planet, KeyAt(Key.R), Pad(JoyButton.LeftShoulder)),
        Action(WalkLeft, "Walk left", InputContext.Planet, Stick(JoyAxis.RightX, -1f)),
        Action(WalkRight, "Walk right", InputContext.Planet, Stick(JoyAxis.RightX, 1f)),
        Action(WalkUp, "Walk up", InputContext.Planet, Stick(JoyAxis.RightY, -1f)),
        Action(WalkDown, "Walk down", InputContext.Planet, Stick(JoyAxis.RightY, 1f)),
        Action(WalkHere, "Walk to the pointer", InputContext.Planet, Pad(JoyButton.LeftStick)),
        Action(ZoomView, "Zoom (held, with the right stick)", InputContext.Planet, Stick(JoyAxis.TriggerLeft, 1f)),
        Action(PanView, "Pan (held, with the right stick)", InputContext.Planet, Stick(JoyAxis.TriggerRight, 1f)),
        Action(ZoomIn, "Zoom in", InputContext.Planet, Mouse(MouseButton.WheelUp)),
        Action(ZoomOut, "Zoom out", InputContext.Planet, Mouse(MouseButton.WheelDown)),
        Action(ThrottleUp, "Throttle up", InputContext.Space, KeyAt(Key.W), Stick(JoyAxis.LeftY, -1f)),
        Action(ThrottleDown, "Throttle down", InputContext.Space, KeyAt(Key.S), Stick(JoyAxis.LeftY, 1f)),
        Action(PitchUp, "Pitch up", InputContext.Space, KeyAt(Key.Up), Stick(JoyAxis.RightY, -1f)),
        Action(PitchDown, "Pitch down", InputContext.Space, KeyAt(Key.Down), Stick(JoyAxis.RightY, 1f)),
        Action(YawLeft, "Yaw left", InputContext.Space, KeyAt(Key.Left), Stick(JoyAxis.RightX, -1f)),
        Action(YawRight, "Yaw right", InputContext.Space, KeyAt(Key.Right), Stick(JoyAxis.RightX, 1f)),
        Action(RollLeft, "Roll left", InputContext.Space, KeyAt(Key.Q), Stick(JoyAxis.LeftX, -1f)),
        Action(RollRight, "Roll right", InputContext.Space, KeyAt(Key.E), Stick(JoyAxis.LeftX, 1f)),
        Action(Fire, "Fire", InputContext.Space, Mouse(MouseButton.Left), Stick(JoyAxis.TriggerRight, 1f)),
        Action(Cruise, "Cruise drive", InputContext.Space, KeyAt(Key.C), Pad(JoyButton.A)),
        Action(MatchSpeed, "Match speed", InputContext.Space, KeyAt(Key.F), Stick(JoyAxis.TriggerLeft, 1f)),
        Action(View, "Cockpit or outside view", InputContext.Space, KeyAt(Key.V), Pad(JoyButton.X)),
        Action(RideNext, "Ride along", InputContext.Space, KeyAt(Key.Tab), Pad(JoyButton.LeftShoulder)),
        Action(PointerLeft, "Pointer left", InputContext.Pointer, Stick(JoyAxis.LeftX, -1f)),
        Action(PointerRight, "Pointer right", InputContext.Pointer, Stick(JoyAxis.LeftX, 1f)),
        Action(PointerUp, "Pointer up", InputContext.Pointer, Stick(JoyAxis.LeftY, -1f)),
        Action(PointerDown, "Pointer down", InputContext.Pointer, Stick(JoyAxis.LeftY, 1f)),
        Action(PointerClick, "Click", InputContext.Pointer, Pad(JoyButton.A)),
        Action(ScrollLeft, "Scroll left", InputContext.Menus, Stick(JoyAxis.RightX, -1f)),
        Action(ScrollRight, "Scroll right", InputContext.Menus, Stick(JoyAxis.RightX, 1f)),
        Action(ScrollUp, "Scroll up", InputContext.Menus, Stick(JoyAxis.RightY, -1f)),
        Action(ScrollDown, "Scroll down", InputContext.Menus, Stick(JoyAxis.RightY, 1f))
    };

    /// <summary>The stick actions, whose deadzone is the Gamepad settings' (keys and buttons are 0 or 1).</summary>
    private static IEnumerable<InputAction> StickActions =>
        All.Where(a => a.Defaults.Any(e => e is InputEventJoypadMotion));

    private static readonly Dictionary<string, InputAction> ById = All.ToDictionary(a => a.Id);

    /// <summary>
    /// Puts every action in Godot's input map with its bindings, replacing what was there. Run once at
    /// launch, before anything reads input. Throws when two actions read together share a binding.
    /// </summary>
    public static void Register()
    {
        if (Conflicts().FirstOrDefault() is (InputAction a, InputAction b, string binding))
        {
            throw new InvalidOperationException($"Input actions {a.Id} and {b.Id} share {binding} where both are read.");
        }
        foreach (InputAction action in All)
        {
            if (InputMap.HasAction(action.Id))
            {
                InputMap.EraseAction(action.Id);
            }
            InputMap.AddAction(action.Id);
            foreach (InputEvent bound in action.Defaults)
            {
                InputMap.ActionAddEvent(action.Id, bound);
            }
        }
        SetDeadzone(UserSettings.Current.Gamepad.Deadzone);
        // Godot's own ui_ actions move focus between controls with the d-pad and sticks and press the
        // focused one with A; the controller points and clicks instead, so they keep only their keys.
        foreach (StringName builtIn in InputMap.GetActions())
        {
            if (!builtIn.ToString().StartsWith("ui_"))
            {
                continue;
            }
            foreach (InputEvent bound in InputMap.ActionGetEvents(builtIn))
            {
                if (bound is InputEventJoypadButton or InputEventJoypadMotion)
                {
                    InputMap.ActionEraseEvent(builtIn, bound);
                }
            }
        }
    }

    /// <summary>The stick deadzone (the Gamepad settings'): how far a stick must move before its actions see it.</summary>
    public static void SetDeadzone(float deadzone)
    {
        foreach (InputAction action in StickActions)
        {
            InputMap.ActionSetDeadzone(action.Id, deadzone);
        }
    }

    /// <summary>Pairs of actions read in the same place that share a default binding.</summary>
    public static IEnumerable<(InputAction A, InputAction B, string Binding)> Conflicts()
    {
        for (int i = 0; i < All.Count; i++)
        {
            for (int j = i + 1; j < All.Count; j++)
            {
                if (!Overlap(All[i].Context, All[j].Context))
                {
                    continue;
                }
                foreach (InputEvent binding in All[i].Defaults.Where(a => All[j].Defaults.Any(b => Same(a, b))))
                {
                    yield return (All[i], All[j], Name(binding));
                }
            }
        }
    }

    public static InputAction Find(string id) => ById[id];

    /// <summary>
    /// How the action's first binding for the device in use reads in text: "T", "Esc", "Click" on the
    /// keyboard and mouse, "A", "RB", "Start" on a controller; the first binding of any device when it
    /// has none for this one.
    /// </summary>
    public static string Label(string id)
    {
        IList<InputEvent> bindings = InputMap.HasAction(id) && InputMap.ActionGetEvents(id) is { Count: > 0 } events
            ? events
            : Find(id).Defaults.ToList();
        bool pad = InputDevice.Current == InputDevice.Kind.Gamepad;
        InputEvent first = bindings.FirstOrDefault(b => IsPad(b) == pad) ?? bindings[0];
        return Name(first);
    }

    /// <summary>The labels of every binding the action has now.</summary>
    public static IEnumerable<string> Labels(string id) =>
        InputMap.HasAction(id) ? InputMap.ActionGetEvents(id).Select(Name) : Find(id).Defaults.Select(Name);

    /// <summary>The label in brackets, as prompts show a key: "[T]".</summary>
    public static string Bracketed(string id) => $"[{Label(id)}]";

    /// <summary>
    /// A press of the action (not an echo) in this event. A stick or trigger is pressed when the event
    /// takes it past halfway (<see cref="Track"/>), once, not on every motion after.
    /// </summary>
    public static bool Pressed(InputEvent @event, string id) => @event is InputEventJoypadMotion
        ? @event.GetInstanceId() == _axisEvent && AxisPressed.Contains(id)
        : @event.IsActionPressed(id);

    /// <summary>How far a stick or trigger must go for its action to count as pressed.</summary>
    public const float AxisPress = 0.5f;

    // The actions a stick or trigger holds past halfway, and those the latest motion event pressed.
    private static readonly HashSet<string> AxisHeld = new();
    private static readonly HashSet<string> AxisPressed = new();
    private static ulong _axisEvent;

    /// <summary>
    /// Notes which actions a stick or trigger motion presses, before anything reads the event (the
    /// controller's pointer calls it first). A motion event comes with every change of the axis, so a
    /// press is the event that crosses <see cref="AxisPress"/>, and a release one that falls below it.
    /// </summary>
    public static void Track(InputEvent @event)
    {
        if (@event is not InputEventJoypadMotion motion)
        {
            return;
        }
        _axisEvent = motion.GetInstanceId();
        AxisPressed.Clear();
        foreach (InputAction action in StickActions)
        {
            float strength = 0f;
            bool bound = false;
            foreach (InputEvent binding in InputMap.ActionGetEvents(action.Id))
            {
                if (binding is InputEventJoypadMotion axis && axis.Axis == motion.Axis)
                {
                    bound = true;
                    strength = Mathf.Max(strength, motion.AxisValue * Mathf.Sign(axis.AxisValue));
                }
            }
            if (!bound)
            {
                continue;
            }
            if (strength >= AxisPress)
            {
                if (AxisHeld.Add(action.Id))
                {
                    AxisPressed.Add(action.Id);
                }
            }
            else
            {
                AxisHeld.Remove(action.Id);
            }
        }
    }

    /// <summary>The held pair as an axis: -1 for the negative action, 1 for the positive, their difference when both are held.</summary>
    public static float Axis(string negative, string positive) => Input.GetAxis(negative, positive);

    /// <summary>Whether two bindings are the same input: one key place, mouse button, controller button, or way of one stick.</summary>
    private static bool Same(InputEvent a, InputEvent b) => (a, b) switch
    {
        (InputEventKey x, InputEventKey y) => KeyName(x) == KeyName(y),
        (InputEventMouseButton x, InputEventMouseButton y) => x.ButtonIndex == y.ButtonIndex,
        (InputEventJoypadButton x, InputEventJoypadButton y) => x.ButtonIndex == y.ButtonIndex,
        (InputEventJoypadMotion x, InputEventJoypadMotion y) => x.Axis == y.Axis && Mathf.Sign(x.AxisValue) == Mathf.Sign(y.AxisValue),
        _ => false
    };

    /// <summary>Whether a binding is a controller's button or stick.</summary>
    public static bool IsPad(InputEvent binding) => binding is InputEventJoypadButton or InputEventJoypadMotion;

    private static bool Overlap(InputContext a, InputContext b) => Reach(a).Overlaps(Reach(b));

    /// <summary>The places a context is read in: the main menu and modals, the planet, and flight.</summary>
    private static HashSet<string> Reach(InputContext context) => context switch
    {
        InputContext.Global => new()
        {
            "menus",
            "planet",
            "space"
        },
        InputContext.Menus => new()
        {
            "menus"
        },
        InputContext.Planet => new()
        {
            "planet"
        },
        InputContext.Space => new()
        {
            "space"
        },
        InputContext.World => new()
        {
            "planet",
            "space"
        },
        _ => new()
        {
            "menus",
            "planet"
        }
    };

    private static InputAction Action(string id, string label, InputContext context, params InputEvent[] defaults) =>
        new(id, label, context, true, defaults);

    /// <summary>A key by its place on the keyboard, so the bindings keep their shape on any layout.</summary>
    private static InputEventKey KeyAt(Key physical) => new()
    {
        PhysicalKeycode = physical
    };

    private static InputEventMouseButton Mouse(MouseButton button) => new()
    {
        ButtonIndex = button
    };

    /// <summary>A controller button, on any controller.</summary>
    private static InputEventJoypadButton Pad(JoyButton button) => new()
    {
        ButtonIndex = button,
        Device = AnyDevice
    };

    /// <summary>One way of a stick or a trigger (-1 or 1), on any controller.</summary>
    private static InputEventJoypadMotion Stick(JoyAxis axis, float direction) => new()
    {
        Axis = axis,
        AxisValue = direction,
        Device = AnyDevice
    };

    // InputMap's ALL_DEVICES: a binding with it matches every controller.
    private const int AnyDevice = -1;

    private static string Name(InputEvent binding) => binding switch
    {
        InputEventKey key => KeyName(key),
        InputEventMouseButton { ButtonIndex: MouseButton.Left } => "Click",
        InputEventMouseButton { ButtonIndex: MouseButton.Right } => "Right click",
        InputEventMouseButton { ButtonIndex: MouseButton.Middle } => "Middle click",
        InputEventMouseButton { ButtonIndex: MouseButton.WheelUp } => "Wheel up",
        InputEventMouseButton { ButtonIndex: MouseButton.WheelDown } => "Wheel down",
        InputEventJoypadButton button => button.ButtonIndex switch
        {
            JoyButton.A => "A",
            JoyButton.B => "B",
            JoyButton.X => "X",
            JoyButton.Y => "Y",
            JoyButton.LeftShoulder => "LB",
            JoyButton.RightShoulder => "RB",
            JoyButton.LeftStick => "L3",
            JoyButton.RightStick => "R3",
            JoyButton.Start => "Start",
            JoyButton.Back => "View",
            JoyButton.DpadUp => "D-pad up",
            JoyButton.DpadDown => "D-pad down",
            JoyButton.DpadLeft => "D-pad left",
            JoyButton.DpadRight => "D-pad right",
            _ => binding.AsText()
        },
        InputEventJoypadMotion motion => motion.Axis switch
        {
            JoyAxis.LeftX or JoyAxis.LeftY => "Left stick",
            JoyAxis.RightX or JoyAxis.RightY => "Right stick",
            JoyAxis.TriggerLeft => "LT",
            JoyAxis.TriggerRight => "RT",
            _ => binding.AsText()
        },
        _ => binding.AsText()
    };

    /// <summary>
    /// The key printed at that place on the player's keyboard (Z where a French keyboard has it),
    /// or the US key in a test run and headless, so text there never depends on the machine.
    /// </summary>
    private static string KeyName(InputEventKey key)
    {
        Key physical = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        Key shown = physical;
        if (!UserSettings.TestRun && DisplayServer.GetName() != "headless"
            && DisplayServer.KeyboardGetKeycodeFromPhysical(physical) is Key local && local != Key.None)
        {
            shown = local;
        }
        return shown switch
        {
            Key.Escape => "Esc",
            Key.Enter or Key.KpEnter => "Enter",
            Key.Slash or Key.KpDivide => "/",
            _ => OS.GetKeycodeString(shown)
        };
    }
}
