using System;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// Which device the player is using: the device of the last meaningful input (input.md). It
/// switches freely, mid-game; prompts name that device's bindings, and the controller's pointer
/// shows only while it is the controller.
/// </summary>
public static class InputDevice
{
    public enum Kind
    {
        KeyboardMouse,
        Gamepad
    }

    /// <summary>The device id the controller's pointer gives its mouse events, so they are not taken for the mouse.</summary>
    public const int PointerDevice = 4242;

    // How far the mouse must move, in pixels, to count as the player using it.
    private const float MouseMoveCounts = 4f;

    public static Kind Current { get; private set; } = Kind.KeyboardMouse;

    /// <summary>Raised when the device in use changes, so prompts that name a binding can be rebuilt.</summary>
    public static event Action? Changed;

    /// <summary>Where the controller's pointer last put the mouse; the motion that warp causes is not the mouse moving.</summary>
    public static Vector2? Warped { get; set; }

    /// <summary>Notes the device behind one input event.</summary>
    public static void Observe(InputEvent @event)
    {
        if (@event.Device == PointerDevice)
        {
            return;
        }
        Kind? used = @event switch
        {
            InputEventJoypadButton { Pressed: true } => Kind.Gamepad,
            InputEventJoypadMotion motion when Mathf.Abs(motion.AxisValue) > UserSettings.Current.Gamepad.Deadzone => Kind.Gamepad,
            InputEventKey { Pressed: true, Echo: false } => Kind.KeyboardMouse,
            InputEventMouseButton { Pressed: true } => Kind.KeyboardMouse,
            InputEventMouseMotion move when MouseMoved(move) => Kind.KeyboardMouse,
            _ => null
        };
        if (used is Kind kind && kind != Current)
        {
            Current = kind;
            Changed?.Invoke();
        }
    }

    private static bool MouseMoved(InputEventMouseMotion move) =>
        move.Relative.Length() > MouseMoveCounts
        && (Warped is not Vector2 warped || move.Position.DistanceTo(warped) > MouseMoveCounts);
}
