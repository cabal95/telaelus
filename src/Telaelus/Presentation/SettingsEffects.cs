using System;
using Godot;
using Telaelus.Presentation.Ui;

namespace Telaelus.Presentation;

/// <summary>
/// Puts the display and graphics settings into effect (options.md): at launch, and again whenever
/// they change. The window keeps its size and place across launches while windowed. A test run
/// leaves the window, vsync, and the frame cap as the command line set them until a setting is
/// changed in it.
/// </summary>
public static class SettingsEffects
{
    /// <summary>The window sizes offered while windowed (those larger than the screen are left out).</summary>
    public static readonly Vector2I[] WindowSizes =
    {
        new(1280, 720),
        new(1600, 900),
        new(1920, 1080),
        new(2560, 1440)
    };

    private static Viewport _root = null!;

    public static void Start(Viewport root)
    {
        _root = root;
        Settings settings = UserSettings.Current;
        UiTheme.ScaleSetting = settings.Display.UiScale;
        ShadowQuality.Apply(settings.Graphics.Shadows);
        ApplyRenderScale(settings.Graphics);
        if (!UserSettings.TestRun)
        {
            ApplyDisplay(settings.Display, launch: true);
            ApplyFrames(settings.Graphics);
        }
        UserSettings.Changed += OnChanged;
    }

    /// <summary>Keeps the window's size and place while windowed (on quitting).</summary>
    public static void RememberWindow()
    {
        if (UserSettings.TestRun || DisplayServer.GetName() == "headless" || DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Windowed)
        {
            return;
        }
        UserSettings.Update(s => s with
        {
            Display = s.Display with
            {
                WindowSize = DisplayServer.WindowGetSize(),
                WindowPosition = DisplayServer.WindowGetPosition()
            }
        });
    }

    private static void OnChanged(Settings before)
    {
        Settings now = UserSettings.Current;
        if (now.Display.UiScale != before.Display.UiScale)
        {
            UiTheme.ScaleSetting = now.Display.UiScale;
        }
        if (now.Display.Mode != before.Display.Mode || now.Display.WindowSize != before.Display.WindowSize)
        {
            ApplyDisplay(now.Display, launch: false);
        }
        if (now.Graphics.Shadows != before.Graphics.Shadows)
        {
            ShadowQuality.Apply(now.Graphics.Shadows);
        }
        if (now.Gamepad.Deadzone != before.Gamepad.Deadzone)
        {
            InputActions.SetDeadzone(now.Gamepad.Deadzone);
        }
        if (now.Graphics.RenderScale != before.Graphics.RenderScale || now.Graphics.Fsr != before.Graphics.Fsr)
        {
            ApplyRenderScale(now.Graphics);
        }
        if (now.Graphics.Vsync != before.Graphics.Vsync || now.Graphics.FrameCap != before.Graphics.FrameCap)
        {
            ApplyFrames(now.Graphics);
        }
    }

    private static void ApplyDisplay(DisplaySettings display, bool launch)
    {
        DisplayServer.WindowMode mode = display.Mode switch
        {
            DisplayMode.Borderless => DisplayServer.WindowMode.Fullscreen,
            DisplayMode.Fullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
            _ => DisplayServer.WindowMode.Windowed
        };
        if (DisplayServer.WindowGetMode() != mode)
        {
            DisplayServer.WindowSetMode(mode);
        }
        if (mode != DisplayServer.WindowMode.Windowed || display.WindowSize is not Vector2I size)
        {
            return;
        }
        int screen = DisplayServer.WindowGetCurrentScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        size = new Vector2I(Math.Min(size.X, usable.Size.X), Math.Min(size.Y, usable.Size.Y));
        DisplayServer.WindowSetSize(size);
        Vector2I centered = usable.Position + (usable.Size - size) / 2;
        Vector2I at = launch && display.WindowPosition is Vector2I kept && OnSomeScreen(kept, size) ? kept : centered;
        DisplayServer.WindowSetPosition(at);
    }

    /// <summary>Whether a window there would show its title bar on a screen (a monitor may have gone).</summary>
    private static bool OnSomeScreen(Vector2I position, Vector2I size)
    {
        var titleBar = new Rect2I(position, new Vector2I(size.X, 32));
        for (int i = 0; i < DisplayServer.GetScreenCount(); i++)
        {
            if (DisplayServer.ScreenGetUsableRect(i).Intersects(titleBar))
            {
                return true;
            }
        }
        return false;
    }

    private static void ApplyRenderScale(GraphicsSettings graphics)
    {
        bool scaled = graphics.RenderScale < 1f;
        _root.Scaling3DScale = graphics.RenderScale;
        _root.Scaling3DMode = scaled && graphics.Fsr ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
    }

    private static void ApplyFrames(GraphicsSettings graphics)
    {
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--uncapped") >= 0)
        {
            return;
        }
        DisplayServer.WindowSetVsyncMode(graphics.Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = graphics.FrameCap;
    }

    /// <summary>What the debug overlay and a scenario report add to the renderer's name: the render scale and the shadows.</summary>
    public static string RendererSuffix()
    {
        GraphicsSettings graphics = UserSettings.Current.Graphics;
        string scale = graphics.RenderScale < 1f
            ? $", {Mathf.RoundToInt(graphics.RenderScale * 100f)}% {(graphics.Fsr ? "FSR" : "bilinear")}"
            : "";
        string shadows = ShadowQuality.Current switch
        {
            ShadowSetting.Reduced => ", reduced shadows",
            ShadowSetting.Off => ", shadows off",
            _ => ""
        };
        return scale + shadows;
    }
}
