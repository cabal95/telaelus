using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Presentation.Space;

namespace Telaelus.Presentation;

public enum DisplayMode
{
    Windowed,
    Borderless,
    Fullscreen
}

public enum ShadowSetting
{
    Full,
    Reduced,
    Off
}

/// <summary>The window: its mode, its size while windowed, and the UI scale (0 is Auto).</summary>
public sealed record DisplaySettings
{
    public DisplayMode Mode { get; init; } = DisplayMode.Windowed;

    /// <summary>The window's size while windowed, or null to leave it as it opens.</summary>
    public Vector2I? WindowSize { get; init; }

    /// <summary>The window's top-left corner while windowed, kept across launches; null to let the system place it.</summary>
    public Vector2I? WindowPosition { get; init; }

    /// <summary>The UI scale, 1 to 2, or 0 for Auto (the window's height over 720).</summary>
    public float UiScale { get; init; }

    public DisplaySettings Clamped() => this with
    {
        UiScale = UiScale <= 0f ? 0f : Mathf.Clamp(UiScale, 1f, 2f)
    };
}

/// <summary>How the 3D world is drawn: render scale and upscaler, vsync, a frame cap, and the sun's shadows.</summary>
public sealed record GraphicsSettings
{
    public float RenderScale { get; init; } = 1f;

    /// <summary>FSR upscaling below 100% (else bilinear).</summary>
    public bool Fsr { get; init; } = true;

    public bool Vsync { get; init; } = true;

    /// <summary>Frames a second at most, 0 for no cap.</summary>
    public int FrameCap { get; init; }

    public ShadowSetting Shadows { get; init; } = ShadowSetting.Full;

    public GraphicsSettings Clamped() => this with
    {
        RenderScale = Mathf.Clamp(Mathf.Snapped(RenderScale, 0.05f), 0.5f, 1f),
        FrameCap = Math.Clamp(FrameCap, 0, 1_000)
    };
}

/// <summary>The planet's camera: how fast the wheel zooms, and which way.</summary>
public sealed record CameraSettings
{
    public float ZoomSpeed { get; init; } = 1f;

    public bool InvertZoom { get; init; }

    public CameraSettings Clamped() => this with
    {
        ZoomSpeed = Mathf.Clamp(ZoomSpeed, 0.5f, 2f)
    };
}

/// <summary>A controller: its sticks' deadzone, the pointer's speed, how the right stick flies, and vibration.</summary>
public sealed record GamepadSettings
{
    /// <summary>How far a stick must move before the game sees it, 0.05 to 0.4.</summary>
    public float Deadzone { get; init; } = 0.15f;

    /// <summary>Times the pointer's speed, 0.5 to 2.</summary>
    public float PointerSpeed { get; init; } = 1f;

    /// <summary>Times the right stick's turn in flight, 0.5 to 2.</summary>
    public float FlightSensitivity { get; init; } = 1f;

    /// <summary>Whether pushing the right stick up pitches the nose down in flight (the controller's own, apart from the mouse's).</summary>
    public bool InvertFlight { get; init; }

    public bool Vibration { get; init; } = true;

    public GamepadSettings Clamped() => this with
    {
        Deadzone = Mathf.Clamp(Mathf.Snapped(Deadzone, 0.01f), 0.05f, 0.4f),
        PointerSpeed = Mathf.Clamp(PointerSpeed, 0.5f, 2f),
        FlightSensitivity = Mathf.Clamp(FlightSensitivity, 0.5f, 2f)
    };
}

/// <summary>Autosaves, pausing in the background, the flight HUD's controls line, and the trainer question.</summary>
public sealed record GameplaySettings
{
    /// <summary>Game minutes of play between autosaves, 0 for none.</summary>
    public int AutosaveMinutes { get; init; } = 5;

    public bool PauseInBackground { get; init; } = true;

    public bool ControlsLine { get; init; } = true;

    /// <summary>Whether New Game asks "Learn to play?" (true until it has asked once).</summary>
    public bool AskTrainer { get; init; } = true;

    public GameplaySettings Clamped() => this with
    {
        AutosaveMinutes = Math.Clamp(AutosaveMinutes, 0, 60)
    };
}

/// <summary>The player's settings, one record per section of <c>user://settings.cfg</c> (options.md).</summary>
public sealed record Settings
{
    public DisplaySettings Display { get; init; } = new();
    public GraphicsSettings Graphics { get; init; } = new();
    public FlightSettings Flight { get; init; } = new();
    public CameraSettings Camera { get; init; } = new();
    public GamepadSettings Gamepad { get; init; } = new();
    public GameplaySettings Gameplay { get; init; } = new();

    public Settings Clamped() => this with
    {
        Display = Display.Clamped(),
        Graphics = Graphics.Clamped(),
        Flight = Flight.Clamped(),
        Camera = Camera.Clamped(),
        Gamepad = Gamepad.Clamped(),
        Gameplay = Gameplay.Clamped()
    };

    /// <summary>The settings as a section with its defaults: what Reset section restores.</summary>
    public Settings Reset(string section, Settings defaults) => section switch
    {
        "display" => this with
        {
            Display = defaults.Display with
            {
                WindowPosition = Display.WindowPosition
            }
        },
        "graphics" => this with
        {
            Graphics = defaults.Graphics
        },
        "controls" => this with
        {
            Flight = defaults.Flight,
            Camera = defaults.Camera,
            Gamepad = defaults.Gamepad
        },
        "gameplay" => this with
        {
            Gameplay = defaults.Gameplay
        },
        _ => throw new ArgumentException($"no section '{section}'")
    };
}

/// <summary>
/// One setting as it is stored and named: its config section and key, how to read it from the
/// settings, and how to set it from a value (a bool, a number, or a word). The one table behind the
/// settings file, the snapshot's <c>options</c>, and the scenario command <c>option</c>.
/// </summary>
public sealed record SettingKey(string Section, string Key, Func<Settings, Variant> Get, Func<Settings, Variant, Settings> Set)
{
    public static readonly IReadOnlyList<SettingKey> All = new List<SettingKey>
    {
        new("display", "mode", s => Word(s.Display.Mode), (s, v) => s with
        {
            Display = s.Display with
            {
                Mode = Parse<DisplayMode>(v)
            }
        }),
        new("display", "windowSize", s => s.Display.WindowSize is Vector2I size ? $"{size.X}x{size.Y}" : "", (s, v) => s with
        {
            Display = s.Display with
            {
                WindowSize = ParseSize(v.AsString())
            }
        }),
        new("display", "uiScale", s => s.Display.UiScale, (s, v) => s with
        {
            Display = s.Display with
            {
                UiScale = (float)v.AsDouble()
            }
        }),
        new("graphics", "renderScale", s => s.Graphics.RenderScale, (s, v) => s with
        {
            Graphics = s.Graphics with
            {
                RenderScale = (float)v.AsDouble()
            }
        }),
        new("graphics", "upscaler", s => s.Graphics.Fsr ? "fsr" : "bilinear", (s, v) => s with
        {
            Graphics = s.Graphics with
            {
                Fsr = v.AsString() != "bilinear"
            }
        }),
        new("graphics", "vsync", s => s.Graphics.Vsync, (s, v) => s with
        {
            Graphics = s.Graphics with
            {
                Vsync = v.AsBool()
            }
        }),
        new("graphics", "frameCap", s => s.Graphics.FrameCap, (s, v) => s with
        {
            Graphics = s.Graphics with
            {
                FrameCap = (int)v.AsDouble()
            }
        }),
        new("graphics", "shadows", s => Word(s.Graphics.Shadows), (s, v) => s with
        {
            Graphics = s.Graphics with
            {
                Shadows = Parse<ShadowSetting>(v)
            }
        }),
        new("flight", "mouseMode", s => Word(s.Flight.MouseMode), (s, v) => s with
        {
            Flight = s.Flight with
            {
                MouseMode = Parse<FlightMouse>(v)
            }
        }),
        new("flight", "stickTravel", s => s.Flight.StickTravel, (s, v) => s with
        {
            Flight = s.Flight with
            {
                StickTravel = (float)v.AsDouble()
            }
        }),
        new("flight", "stickCenterZone", s => s.Flight.StickCenterZone, (s, v) => s with
        {
            Flight = s.Flight with
            {
                StickCenterZone = (float)v.AsDouble()
            }
        }),
        new("flight", "stickCenterSeconds", s => s.Flight.StickCenterSeconds, (s, v) => s with
        {
            Flight = s.Flight with
            {
                StickCenterSeconds = (float)v.AsDouble()
            }
        }),
        new("flight", "stickCurve", s => s.Flight.StickCurve, (s, v) => s with
        {
            Flight = s.Flight with
            {
                StickCurve = (float)v.AsDouble()
            }
        }),
        new("flight", "directSensitivity", s => s.Flight.DirectSensitivity, (s, v) => s with
        {
            Flight = s.Flight with
            {
                DirectSensitivity = (float)v.AsDouble()
            }
        }),
        new("flight", "invertPitch", s => s.Flight.InvertPitch, (s, v) => s with
        {
            Flight = s.Flight with
            {
                InvertPitch = v.AsBool()
            }
        }),
        new("camera", "zoomSpeed", s => s.Camera.ZoomSpeed, (s, v) => s with
        {
            Camera = s.Camera with
            {
                ZoomSpeed = (float)v.AsDouble()
            }
        }),
        new("camera", "invertZoom", s => s.Camera.InvertZoom, (s, v) => s with
        {
            Camera = s.Camera with
            {
                InvertZoom = v.AsBool()
            }
        }),
        new("gamepad", "deadzone", s => s.Gamepad.Deadzone, (s, v) => s with
        {
            Gamepad = s.Gamepad with
            {
                Deadzone = (float)v.AsDouble()
            }
        }),
        new("gamepad", "pointerSpeed", s => s.Gamepad.PointerSpeed, (s, v) => s with
        {
            Gamepad = s.Gamepad with
            {
                PointerSpeed = (float)v.AsDouble()
            }
        }),
        new("gamepad", "flightSensitivity", s => s.Gamepad.FlightSensitivity, (s, v) => s with
        {
            Gamepad = s.Gamepad with
            {
                FlightSensitivity = (float)v.AsDouble()
            }
        }),
        new("gamepad", "invertFlight", s => s.Gamepad.InvertFlight, (s, v) => s with
        {
            Gamepad = s.Gamepad with
            {
                InvertFlight = v.AsBool()
            }
        }),
        new("gamepad", "vibration", s => s.Gamepad.Vibration, (s, v) => s with
        {
            Gamepad = s.Gamepad with
            {
                Vibration = v.AsBool()
            }
        }),
        new("gameplay", "autosaveMinutes", s => s.Gameplay.AutosaveMinutes, (s, v) => s with
        {
            Gameplay = s.Gameplay with
            {
                AutosaveMinutes = (int)v.AsDouble()
            }
        }),
        new("gameplay", "pauseInBackground", s => s.Gameplay.PauseInBackground, (s, v) => s with
        {
            Gameplay = s.Gameplay with
            {
                PauseInBackground = v.AsBool()
            }
        }),
        new("gameplay", "controlsLine", s => s.Gameplay.ControlsLine, (s, v) => s with
        {
            Gameplay = s.Gameplay with
            {
                ControlsLine = v.AsBool()
            }
        }),
        new("gameplay", "askTrainer", s => s.Gameplay.AskTrainer, (s, v) => s with
        {
            Gameplay = s.Gameplay with
            {
                AskTrainer = v.AsBool()
            }
        })
    };

    public static SettingKey? Find(string section, string key) => All.FirstOrDefault(k => k.Section == section && k.Key == key);

    /// <summary>An enum value as the file and the snapshot write it: its name with a lowercase first letter.</summary>
    public static string Word<T>(T value) where T : struct, Enum
    {
        string name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static T Parse<T>(Variant value) where T : struct, Enum
    {
        string word = value.AsString();
        return Enum.TryParse(word, ignoreCase: true, out T parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new FormatException($"'{word}' is not one of {string.Join(", ", Enum.GetNames<T>().Select(n => char.ToLowerInvariant(n[0]) + n[1..]))}");
    }

    /// <summary>"1600x900" as a size; "" (or anything else) as none.</summary>
    public static Vector2I? ParseSize(string text)
    {
        string[] parts = text.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h) && w >= 640 && h >= 360
            ? new Vector2I(w, h)
            : null;
    }
}
