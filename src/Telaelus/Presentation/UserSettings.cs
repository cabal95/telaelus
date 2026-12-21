using System;
using Godot;
using Telaelus.Presentation.Space;

namespace Telaelus.Presentation;

/// <summary>
/// The player's own settings, kept across games in <c>user://settings.cfg</c>. Test runs (a scenario
/// or the live control channel) neither read nor write it, so they start the same every time.
/// </summary>
public static class UserSettings
{
    private const string Path = "user://settings.cfg";

    /// <summary>Whether this is a test run (<c>--scenario=</c> or <c>--control-port=</c>).</summary>
    public static bool TestRun { get; } = Array.Exists(OS.GetCmdlineUserArgs(),
        a => a.StartsWith("--scenario=") || a.StartsWith("--control-port="));

    /// <summary>Whether a New Game has already asked to start the trainer.</summary>
    public static bool TrainerAsked
    {
        get => !TestRun && Read().GetValue("trainer", "asked", false).AsBool();
        set
        {
            if (TestRun)
            {
                return;
            }
            ConfigFile config = Read();
            config.SetValue("trainer", "asked", value);
            config.Save(Path);
        }
    }

    /// <summary>
    /// The flight section: how the mouse turns the ship, and the stick's numbers (space.md,
    /// "Controls"). A missing value takes its default and every number is clamped into its range.
    /// There is no Options screen for them yet: they are set by editing the file. A test run gets the
    /// defaults.
    /// </summary>
    public static FlightSettings Flight
    {
        get
        {
            var defaults = new FlightSettings();
            if (TestRun)
            {
                return defaults;
            }
            ConfigFile config = Read();
            float Number(string key, float fallback) => (float)config.GetValue("flight", key, fallback).AsDouble();
            string mode = config.GetValue("flight", "mouseMode", "stick").AsString();
            return new FlightSettings
            {
                MouseMode = mode == "direct" ? FlightMouse.Direct : FlightMouse.Stick,
                StickTravel = Number("stickTravel", defaults.StickTravel),
                StickCenterZone = Number("stickCenterZone", defaults.StickCenterZone),
                StickCenterSeconds = Number("stickCenterSeconds", defaults.StickCenterSeconds),
                StickCurve = Number("stickCurve", defaults.StickCurve),
                DirectSensitivity = Number("directSensitivity", defaults.DirectSensitivity),
                InvertPitch = config.GetValue("flight", "invertPitch", false).AsBool()
            }.Clamped();
        }
    }

    /// <summary>Saves the mouse mode to the flight section (the M key); a test run saves nothing.</summary>
    public static void SaveMouseMode(FlightMouse mode)
    {
        if (TestRun)
        {
            return;
        }
        ConfigFile config = Read();
        config.SetValue("flight", "mouseMode", mode == FlightMouse.Direct ? "direct" : "stick");
        config.Save(Path);
    }

    private static ConfigFile Read()
    {
        var config = new ConfigFile();
        config.Load(Path);
        return config;
    }
}
