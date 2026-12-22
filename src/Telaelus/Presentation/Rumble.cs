using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// The controller's vibration (input.md): short, light pulses for a hit on the player's ship, the
/// ship destroyed, and the cruise drive engaging. Only while the controller is the device in use,
/// and never with the Vibration setting off.
/// </summary>
public static class Rumble
{
    /// <summary>The last pulse asked for (weak and strong motor, 0 to 1, and seconds), for the snapshot.</summary>
    public static (float Weak, float Strong, float Seconds)? Last { get; private set; }

    /// <summary>How many pulses have been asked for, for the snapshot.</summary>
    public static int Count { get; private set; }

    /// <summary>A pulse on every connected controller, replacing one still running.</summary>
    public static void Pulse(float weak, float strong, float seconds)
    {
        if (!UserSettings.Current.Gamepad.Vibration || InputDevice.Current != InputDevice.Kind.Gamepad)
        {
            return;
        }
        Last = (weak, strong, seconds);
        Count++;
        foreach (int device in Input.GetConnectedJoypads())
        {
            Input.StartJoyVibration(device, Mathf.Clamp(weak, 0f, 1f), Mathf.Clamp(strong, 0f, 1f), seconds);
        }
    }
}
