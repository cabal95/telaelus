using System;
using Godot;

namespace Telaelus.Presentation;

/// <summary>
/// The player's settings (<see cref="Settings"/>, options.md), kept across games in
/// <c>user://settings.cfg</c>, one section per part. Loaded once; <see cref="Set"/> saves a change at
/// once and raises <see cref="Changed"/>, which each part of the game applies. Test runs (a scenario
/// or the live control channel) neither read nor write the file: they start from the defaults every
/// time, and a change made in one is held for that run only. A headless run reads it but never writes.
/// </summary>
public static class UserSettings
{
    private const string Path = "user://settings.cfg";

    private static Settings? _current;

    /// <summary>Whether this is a test run (<c>--scenario=</c> or <c>--control-port=</c>).</summary>
    public static bool TestRun { get; } = Array.Exists(OS.GetCmdlineUserArgs(),
        a => a.StartsWith("--scenario=") || a.StartsWith("--control-port="));

    /// <summary>
    /// Whether the file is written: not in a test run, and not headless (a headless check has no GPU
    /// to choose the first launch's shadows from, and no window to keep).
    /// </summary>
    private static bool Writes => !TestRun && DisplayServer.GetName() != "headless";

    /// <summary>Raised after a change, with the settings before it.</summary>
    public static event Action<Settings>? Changed;

    /// <summary>The settings as they stand.</summary>
    public static Settings Current => _current ??= Load();

    /// <summary>The defaults on this machine (Reset section): shadows from the GPU check.</summary>
    public static Settings Defaults => new Settings
    {
        Graphics = new GraphicsSettings
        {
            Shadows = ShadowQuality.Detect()
        }
    };

    /// <summary>Makes a change: clamps it, saves it (not in a test run), and tells the game.</summary>
    public static void Set(Settings settings)
    {
        Settings before = Current;
        _current = settings.Clamped();
        if (_current == before)
        {
            return;
        }
        Save(_current);
        Changed?.Invoke(before);
    }

    /// <summary>Makes a change to the settings as they stand.</summary>
    public static void Update(Func<Settings, Settings> change)
    {
        Set(change(Current));
    }

    /// <summary>Starts again from the defaults (a test run's start; the file is not touched).</summary>
    public static void ResetForTests()
    {
        _current = Defaults;
    }

    private static Settings Load()
    {
        Settings defaults = Defaults;
        if (TestRun)
        {
            return defaults;
        }
        var config = new ConfigFile();
        if (config.Load(Path) != Error.Ok)
        {
            Save(defaults);
            return defaults;
        }
        Settings settings = defaults;
        foreach (SettingKey key in SettingKey.All)
        {
            if (!config.HasSectionKey(key.Section, key.Key))
            {
                continue;
            }
            try
            {
                settings = key.Set(settings, config.GetValue(key.Section, key.Key));
            }
            catch (Exception e) when (e is FormatException or InvalidCastException)
            {
                // A value the file cannot hold keeps its default.
            }
        }
        // Before the gameplay section, "asked" was the trainer's own flag.
        if (!config.HasSectionKey("gameplay", "askTrainer") && config.GetValue("trainer", "asked", false).AsBool())
        {
            settings = settings with
            {
                Gameplay = settings.Gameplay with
                {
                    AskTrainer = false
                }
            };
        }
        if (config.HasSectionKey("display", "windowX") && config.HasSectionKey("display", "windowY"))
        {
            settings = settings with
            {
                Display = settings.Display with
                {
                    WindowPosition = new Vector2I(config.GetValue("display", "windowX").AsInt32(), config.GetValue("display", "windowY").AsInt32())
                }
            };
        }
        settings = settings.Clamped();
        // The first launch's shadow choice (from the GPU check) is saved, so after that it is the player's.
        if (Writes && !config.HasSectionKey("graphics", "shadows"))
        {
            Save(settings);
        }
        return settings;
    }

    private static void Save(Settings settings)
    {
        if (!Writes)
        {
            return;
        }
        var config = new ConfigFile();
        foreach (SettingKey key in SettingKey.All)
        {
            config.SetValue(key.Section, key.Key, key.Get(settings));
        }
        if (settings.Display.WindowPosition is Vector2I at)
        {
            config.SetValue("display", "windowX", at.X);
            config.SetValue("display", "windowY", at.Y);
        }
        config.Save(Path);
    }
}
