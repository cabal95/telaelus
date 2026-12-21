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
    World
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

    /// <summary>The stick deadzone every action is registered with (keys are 0 or 1, so it only matters for sticks).</summary>
    private const float Deadzone = 0.2f;

    public static IReadOnlyList<InputAction> All { get; } = new[]
    {
        Action(Menu, "Menu and back", InputContext.Global, KeyAt(Key.Escape)),
        Action(Confirm, "Confirm", InputContext.Menus, KeyAt(Key.Enter), KeyAt(Key.KpEnter)),
        Action(Chat, "Chat", InputContext.World, KeyAt(Key.Enter), KeyAt(Key.KpEnter)),
        Action(ChatCommand, "Chat command", InputContext.World, KeyAt(Key.Slash), KeyAt(Key.KpDivide)),
        new InputAction(DebugOverlay, "Debug overlay", InputContext.World, false, new[] { KeyAt(Key.F3) }),
        Action(Land, "Land, dock, and undock", InputContext.World, KeyAt(Key.L)),
        Action(Harvest, "Harvest and collect", InputContext.Planet, KeyAt(Key.E)),
        Action(BuildMenu, "Build menu", InputContext.Planet, KeyAt(Key.B)),
        Action(Inventory, "Inventory", InputContext.Planet, KeyAt(Key.I)),
        Action(Research, "Research", InputContext.Planet, KeyAt(Key.T)),
        Action(Minimap, "Minimap", InputContext.Planet, KeyAt(Key.M)),
        Action(Network, "Network overlay", InputContext.Planet, KeyAt(Key.N)),
        Action(Recenter, "Back to the player", InputContext.Planet, KeyAt(Key.Space)),
        Action(Rotate, "Turn the building", InputContext.Planet, KeyAt(Key.R)),
        Action(ZoomIn, "Zoom in", InputContext.Planet, Mouse(MouseButton.WheelUp)),
        Action(ZoomOut, "Zoom out", InputContext.Planet, Mouse(MouseButton.WheelDown)),
        Action(ThrottleUp, "Throttle up", InputContext.Space, KeyAt(Key.W)),
        Action(ThrottleDown, "Throttle down", InputContext.Space, KeyAt(Key.S)),
        Action(PitchUp, "Pitch up", InputContext.Space, KeyAt(Key.Up)),
        Action(PitchDown, "Pitch down", InputContext.Space, KeyAt(Key.Down)),
        Action(YawLeft, "Yaw left", InputContext.Space, KeyAt(Key.Left)),
        Action(YawRight, "Yaw right", InputContext.Space, KeyAt(Key.Right)),
        Action(RollLeft, "Roll left", InputContext.Space, KeyAt(Key.Q)),
        Action(RollRight, "Roll right", InputContext.Space, KeyAt(Key.E)),
        Action(Fire, "Fire", InputContext.Space, Mouse(MouseButton.Left)),
        Action(Cruise, "Cruise drive", InputContext.Space, KeyAt(Key.C)),
        Action(MatchSpeed, "Match speed", InputContext.Space, KeyAt(Key.F)),
        Action(View, "Cockpit or outside view", InputContext.Space, KeyAt(Key.V)),
        Action(RideNext, "Ride along", InputContext.Space, KeyAt(Key.Tab))
    };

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
            InputMap.AddAction(action.Id, Deadzone);
            foreach (InputEvent bound in action.Defaults)
            {
                InputMap.ActionAddEvent(action.Id, bound);
            }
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
                foreach (string binding in All[i].Defaults.Select(Name).Intersect(All[j].Defaults.Select(Name)))
                {
                    yield return (All[i], All[j], binding);
                }
            }
        }
    }

    public static InputAction Find(string id) => ById[id];

    /// <summary>How the action's first binding reads in text: "T", "Esc", "Space", "Click".</summary>
    public static string Label(string id) =>
        InputMap.HasAction(id) && InputMap.ActionGetEvents(id) is { Count: > 0 } events ? Name(events[0]) : Name(Find(id).Defaults[0]);

    /// <summary>The labels of every binding the action has now.</summary>
    public static IEnumerable<string> Labels(string id) =>
        InputMap.HasAction(id) ? InputMap.ActionGetEvents(id).Select(Name) : Find(id).Defaults.Select(Name);

    /// <summary>The label in brackets, as prompts show a key: "[T]".</summary>
    public static string Bracketed(string id) => $"[{Label(id)}]";

    /// <summary>A press of the action (not an echo) in this event.</summary>
    public static bool Pressed(InputEvent @event, string id) => @event.IsActionPressed(id);

    /// <summary>The held pair as an axis: -1 for the negative action, 1 for the positive, their difference when both are held.</summary>
    public static float Axis(string negative, string positive) => Input.GetAxis(negative, positive);

    private static bool Overlap(InputContext a, InputContext b) =>
        a == InputContext.Global || b == InputContext.Global || a == b
        || (a == InputContext.World && b is InputContext.Planet or InputContext.Space)
        || (b == InputContext.World && a is InputContext.Planet or InputContext.Space);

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

    private static string Name(InputEvent binding) => binding switch
    {
        InputEventKey key => KeyName(key),
        InputEventMouseButton { ButtonIndex: MouseButton.Left } => "Click",
        InputEventMouseButton { ButtonIndex: MouseButton.Right } => "Right click",
        InputEventMouseButton { ButtonIndex: MouseButton.Middle } => "Middle click",
        InputEventMouseButton { ButtonIndex: MouseButton.WheelUp } => "Wheel up",
        InputEventMouseButton { ButtonIndex: MouseButton.WheelDown } => "Wheel down",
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
