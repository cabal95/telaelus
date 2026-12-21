using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Presentation.Space;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The Options screen (options.md), shown in place of the main menu's buttons and in the game menu's
/// Options modal: a segmented picker of the sections (Display, Graphics, Controls, Gameplay) over
/// that section's rows, each a label (with a dim note under it where the setting needs one) and its
/// control at the right, then Reset section and Back. A change applies at once and is saved
/// (<see cref="UserSettings.Set"/>). Every control is registered as <c>options/&lt;key&gt;</c>.
/// </summary>
public partial class OptionsScreen : VBoxContainer
{
    public const string IdPrefix = "options";

    /// <summary>The sections: the picker's labels and the ids Reset section takes.</summary>
    public static readonly (string Label, string Id)[] Sections =
    {
        ("Display", "display"),
        ("Graphics", "graphics"),
        ("Controls", "controls"),
        ("Gameplay", "gameplay")
    };

    private const float LabelWidth = 220f;
    private const float ControlWidth = 280f;

    /// <summary>The section shown last, shown again the next time the screen opens (in this run).</summary>
    private static int _lastSection;

    private readonly IUiControls _controls;
    private readonly SegmentedPicker _sections;
    private readonly VBoxContainer _rows;
    private readonly List<string> _shownKeys = new();
    private readonly List<string> _extraIds = new();
    private readonly List<SegmentedPicker> _pickers = new();
    private bool _rebuildQueued;

    /// <summary>Raised by Back.</summary>
    public event Action? BackRequested;

    /// <summary>The section shown, as its id.</summary>
    public string Section => Sections[_lastSection].Id;

    /// <summary>How far the rows are scrolled down, in pixels (for the snapshot).</summary>
    public int Scrolled => _scroll?.ScrollVertical ?? 0;

    private ScrollContainer? _scroll;

    /// <summary>The settings' keys whose rows show now (for tests: rows that only apply to one mouse mode hide).</summary>
    public IReadOnlyList<string> ShownKeys => _shownKeys;

    public OptionsScreen(IUiControls controls)
    {
        _controls = controls;
        AddThemeConstantOverride("separation", UiTheme.Padding);
        _sections = new SegmentedPicker(controls, IdPrefix + "/section");
        _sections.Chosen += index =>
        {
            _lastSection = index;
            Rebuild();
        };
        AddChild(_sections);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        _scroll = scroll;
        AddChild(scroll);
        _rows = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _rows.AddThemeConstantOverride("separation", UiTheme.Gap + 4);
        scroll.AddChild(_rows);
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", UiTheme.Gap);
        AddChild(buttons);
        buttons.AddChild(MakeButton("Back", "Back", () => BackRequested?.Invoke()));
        buttons.AddChild(MakeButton("Reset", "Reset section", () => UserSettings.Set(UserSettings.Current.Reset(Section, UserSettings.Defaults))));
    }

    public override void _EnterTree()
    {
        UserSettings.Changed += OnChanged;
    }

    public override void _ExitTree()
    {
        UserSettings.Changed -= OnChanged;
    }

    /// <summary>Shows the section shown last, with the settings as they stand.</summary>
    public void Open()
    {
        _sections.SetOptions(Sections.Select(s => s.Label).ToList(), LabelWidth + ControlWidth);
        _sections.Selected = _lastSection;
        Rebuild();
    }

    private void OnChanged(Settings before)
    {
        // Rows can come and go with a change (the mouse mode's own rows), and a control's own event
        // is still running: rebuild once, after it.
        if (_rebuildQueued || !IsVisibleInTree())
        {
            return;
        }
        _rebuildQueued = true;
        Callable.From(() =>
        {
            _rebuildQueued = false;
            Rebuild();
        }).CallDeferred();
    }

    private void Rebuild()
    {
        foreach (string key in _shownKeys)
        {
            _controls.Unregister(IdPrefix + "/" + key);
        }
        foreach (string id in _extraIds)
        {
            _controls.Unregister(id);
        }
        foreach (SegmentedPicker picker in _pickers)
        {
            // Unregisters its cells.
            picker.SetOptions(Array.Empty<string>(), ControlWidth);
        }
        _shownKeys.Clear();
        _extraIds.Clear();
        _pickers.Clear();
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        Settings s = UserSettings.Current;
        switch (Section)
        {
            case "display":
                Picker("mode", "Display mode", "Fullscreen is exclusive: the least lag, slower to switch away", new[] { "Windowed", "Borderless", "Fullscreen" },
                    (int)s.Display.Mode, i => Change(x => x with
                    {
                        Display = x.Display with
                        {
                            Mode = (DisplayMode)i
                        }
                    }));
                if (s.Display.Mode == DisplayMode.Windowed)
                {
                    WindowSizeRow(s.Display);
                }
                float[] scales = { 0f, 1f, 1.25f, 1.5f, 1.75f, 2f };
                Dropdown("uiScale", "UI scale", "Auto fits the UI to the window's height",
                    scales.Select(v => v == 0f ? "Auto" : $"{v * 100f:0}%").ToArray(),
                    Math.Max(0, Array.IndexOf(scales, s.Display.UiScale)), i => Change(x => x with
                    {
                        Display = x.Display with
                        {
                            UiScale = scales[i]
                        }
                    }));
                break;
            case "graphics":
                Slider("renderScale", "Render scale", "Draws the world smaller and scales it up; the UI stays sharp",
                    s.Graphics.RenderScale, 0.5f, 1f, 0.05f, v => $"{v * 100f:0}%", v => Change(x => x with
                    {
                        Graphics = x.Graphics with
                        {
                            RenderScale = v
                        }
                    }));
                if (s.Graphics.RenderScale < 1f)
                {
                    Picker("upscaler", "Upscaler", null, new[] { "Bilinear", "FSR" }, s.Graphics.Fsr ? 1 : 0, i => Change(x => x with
                    {
                        Graphics = x.Graphics with
                        {
                            Fsr = i == 1
                        }
                    }));
                }
                Check("vsync", "Vsync", null, s.Graphics.Vsync, v => Change(x => x with
                {
                    Graphics = x.Graphics with
                    {
                        Vsync = v
                    }
                }));
                int[] caps = { 0, 30, 60, 120, 144, 240 };
                Dropdown("frameCap", "Frame cap", null, caps.Select(c => c == 0 ? "Off" : $"{c} fps").ToArray(),
                    Math.Max(0, Array.IndexOf(caps, s.Graphics.FrameCap)), i => Change(x => x with
                    {
                        Graphics = x.Graphics with
                        {
                            FrameCap = caps[i]
                        }
                    }));
                Picker("shadows", "Shadows", "Reduced draws them coarser and lighter", new[] { "Full", "Reduced", "Off" },
                    (int)s.Graphics.Shadows, i => Change(x => x with
                    {
                        Graphics = x.Graphics with
                        {
                            Shadows = (ShadowSetting)i
                        }
                    }));
                break;
            case "controls":
                Heading("Flight");
                FlightRows(s.Flight);
                Heading("Camera");
                Slider("zoomSpeed", "Zoom speed", null, s.Camera.ZoomSpeed, 0.5f, 2f, 0.1f, v => $"x{v:0.0}", v => Change(x => x with
                {
                    Camera = x.Camera with
                    {
                        ZoomSpeed = v
                    }
                }));
                Check("invertZoom", "Invert zoom", "The wheel zooms the other way", s.Camera.InvertZoom, v => Change(x => x with
                {
                    Camera = x.Camera with
                    {
                        InvertZoom = v
                    }
                }));
                GamepadRows(s.Gamepad);
                break;
            default:
                int[] minutes = { 0, 2, 5, 10, 15 };
                Dropdown("autosaveMinutes", "Autosave", "Counts game minutes of play",
                    minutes.Select(m => m == 0 ? "Off" : $"Every {m} minutes").ToArray(),
                    Math.Max(0, Array.IndexOf(minutes, s.Gameplay.AutosaveMinutes)), i => Change(x => x with
                    {
                        Gameplay = x.Gameplay with
                        {
                            AutosaveMinutes = minutes[i]
                        }
                    }));
                Check("pauseInBackground", "Pause in the background", "While the window is not in front", s.Gameplay.PauseInBackground, v => Change(x => x with
                {
                    Gameplay = x.Gameplay with
                    {
                        PauseInBackground = v
                    }
                }));
                Check("controlsLine", "Controls line in space", "The keys along the bottom of the flight view", s.Gameplay.ControlsLine, v => Change(x => x with
                {
                    Gameplay = x.Gameplay with
                    {
                        ControlsLine = v
                    }
                }));
                Check("askTrainer", "Ask about the trainer", "New Game asks \"Learn to play?\"", s.Gameplay.AskTrainer, v => Change(x => x with
                {
                    Gameplay = x.Gameplay with
                    {
                        AskTrainer = v
                    }
                }));
                break;
        }
    }

    private void FlightRows(FlightSettings f)
    {
        Picker("mouseMode", "Mouse mode", "Stick holds a turn where you leave it; Direct turns with the motion",
            new[] { "Stick", "Direct" }, (int)f.MouseMode, i => Change(x => x with
            {
                Flight = x.Flight with
                {
                    MouseMode = (FlightMouse)i
                }
            }));
        if (f.MouseMode == FlightMouse.Stick)
        {
            Slider("stickTravel", "Stick travel", "Mouse motion for a full turn", f.StickTravel, 100f, 1_000f, 25f, v => $"{v:0} px", v => Change(x => x with
            {
                Flight = x.Flight with
                {
                    StickTravel = v
                }
            }));
            Slider("stickCenterZone", "Centering zone", "Inside it the stick drifts back to the center", f.StickCenterZone, 0f, 0.4f, 0.01f, v => $"{v:0.00}", v => Change(x => x with
            {
                Flight = x.Flight with
                {
                    StickCenterZone = v
                }
            }));
            Slider("stickCenterSeconds", "Centering time", null, f.StickCenterSeconds, 0.25f, 5f, 0.25f, v => $"{v:0.##} s", v => Change(x => x with
            {
                Flight = x.Flight with
                {
                    StickCenterSeconds = v
                }
            }));
            Slider("stickCurve", "Stick curve", "Higher is gentler near the center", f.StickCurve, 1f, 3f, 0.1f, v => $"x{v:0.0}", v => Change(x => x with
            {
                Flight = x.Flight with
                {
                    StickCurve = v
                }
            }));
        }
        else
        {
            Slider("directSensitivity", "Sensitivity", null, f.DirectSensitivity, 0.25f, 4f, 0.05f, v => $"x{v:0.00}", v => Change(x => x with
            {
                Flight = x.Flight with
                {
                    DirectSensitivity = v
                }
            }));
        }
        Check("invertPitch", "Invert Y-axis", "Moving the mouse up pitches the nose down", f.InvertPitch, v => Change(x => x with
        {
            Flight = x.Flight with
            {
                InvertPitch = v
            }
        }));
    }

    private void GamepadRows(GamepadSettings g)
    {
        Heading("Gamepad");
        Slider("deadzone", "Stick deadzone", "How far a stick moves before the game sees it", g.Deadzone, 0.05f, 0.4f, 0.01f, v => $"{v:0.00}",
            v => Change(x => x with
            {
                Gamepad = x.Gamepad with
                {
                    Deadzone = v
                }
            }));
        Slider("pointerSpeed", "Pointer speed", null, g.PointerSpeed, 0.5f, 2f, 0.1f, v => $"x{v:0.0}", v => Change(x => x with
        {
            Gamepad = x.Gamepad with
            {
                PointerSpeed = v
            }
        }));
        Slider("flightSensitivity", "Flight sensitivity", "How fast the right stick turns the ship", g.FlightSensitivity, 0.5f, 2f, 0.1f,
            v => $"x{v:0.0}", v => Change(x => x with
            {
                Gamepad = x.Gamepad with
                {
                    FlightSensitivity = v
                }
            }));
        Check("invertFlight", "Invert Y-axis (flight)", "Pushing the right stick up pitches the nose down", g.InvertFlight, v => Change(x => x with
        {
            Gamepad = x.Gamepad with
            {
                InvertFlight = v
            }
        }));
        Check("vibration", "Vibration", null, g.Vibration, v => Change(x => x with
        {
            Gamepad = x.Gamepad with
            {
                Vibration = v
            }
        }));
    }

    /// <summary>The window sizes that fit the screen, and the window's own size when it is none of them.</summary>
    private void WindowSizeRow(DisplaySettings display)
    {
        Vector2I screen = DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());
        Vector2I current = display.WindowSize ?? DisplayServer.WindowGetSize();
        var sizes = SettingsEffects.WindowSizes.Where(z => z.X <= screen.X && z.Y <= screen.Y).ToList();
        if (!sizes.Contains(screen))
        {
            sizes.Add(screen);
        }
        if (!sizes.Contains(current))
        {
            sizes.Insert(0, current);
        }
        Dropdown("windowSize", "Window size", null, sizes.Select(z => $"{z.X} x {z.Y}").ToArray(), sizes.IndexOf(current), i => Change(x => x with
        {
            Display = x.Display with
            {
                WindowSize = sizes[i]
            }
        }));
    }

    private static void Change(Func<Settings, Settings> change)
    {
        UserSettings.Update(change);
    }

    private void Heading(string text)
    {
        _rows.AddChild(UiTheme.MakeLabel(text, UiTheme.BodySize + 2, UiTheme.Accent));
    }

    /// <summary>A row: the label (and its note) at the left, the control at the right.</summary>
    private void Row(string key, string label, string? note, Control control)
    {
        var row = new HBoxContainer
        {
            Name = key
        };
        row.AddThemeConstantOverride("separation", UiTheme.Padding);
        var text = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(LabelWidth, 0f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        text.AddThemeConstantOverride("separation", 0);
        Label name = UiTheme.MakeLabel(label, UiTheme.BodySize);
        text.AddChild(name);
        if (note is not null)
        {
            Label dim = UiTheme.MakeLabel(note, UiTheme.SmallSize, UiTheme.TextDim);
            dim.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            dim.CustomMinimumSize = new Vector2(LabelWidth, 0f);
            text.AddChild(dim);
        }
        row.AddChild(text);
        control.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(control);
        _rows.AddChild(row);
        _shownKeys.Add(key);
        _controls.Register(IdPrefix + "/" + key, control);
    }

    private void Picker(string key, string label, string? note, string[] options, int selected, Action<int> chosen)
    {
        // Registered by the picker itself, with its cells as options/<key>/<label>.
        var picker = new SegmentedPicker(_controls, IdPrefix + "/" + key);
        picker.SetOptions(options, ControlWidth);
        _pickers.Add(picker);
        picker.Selected = selected;
        picker.Chosen += chosen;
        Row(key, label, note, picker);
    }

    private void Dropdown(string key, string label, string? note, string[] options, int selected, Action<int> chosen)
    {
        var dropdown = new OptionButton
        {
            CustomMinimumSize = new Vector2(ControlWidth, 32f),
            FocusMode = FocusModeEnum.None
        };
        foreach (string option in options)
        {
            dropdown.AddItem(option);
        }
        dropdown.Selected = selected;
        dropdown.ItemSelected += index => chosen((int)index);
        Row(key, label, note, dropdown);
    }

    /// <summary>A slider row (ui-style.md): the slider and its value at the right; the wheel does not move it.</summary>
    private void Slider(string key, string label, string? note, float value, float min, float max, float step, Func<float, string> format, Action<float> changed)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", UiTheme.Gap);
        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = value,
            CustomMinimumSize = new Vector2(200f, 24f),
            FocusMode = FocusModeEnum.None,
            Scrollable = false
        };
        Label shown = UiTheme.MakeLabel(format(value), UiTheme.BodySize);
        shown.CustomMinimumSize = new Vector2(ControlWidth - 200f - UiTheme.Gap, 0f);
        slider.ValueChanged += v => shown.Text = format((float)v);
        // Saved when the drag ends (or a click lands), not on every step of a drag.
        slider.DragEnded += valueChanged =>
        {
            if (valueChanged)
            {
                changed((float)slider.Value);
            }
        };
        slider.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left })
            {
                Callable.From(() => changed((float)slider.Value)).CallDeferred();
            }
        };
        line.AddChild(slider);
        line.AddChild(shown);
        Row(key, label, note, line);
        _controls.Register(IdPrefix + "/" + key + "/slider", slider);
        _extraIds.Add(IdPrefix + "/" + key + "/slider");
    }

    /// <summary>A checkbox row (ui-style.md): a plain yes or no.</summary>
    private void Check(string key, string label, string? note, bool value, Action<bool> changed)
    {
        var box = new CheckBox
        {
            ButtonPressed = value,
            FocusMode = FocusModeEnum.None
        };
        box.Toggled += on => changed(on);
        Row(key, label, note, box);
    }

    private Button MakeButton(string name, string text, Action pressed)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            FocusMode = FocusModeEnum.None
        };
        button.Pressed += pressed;
        _controls.Register(IdPrefix + "/" + name, button);
        return UiTheme.SizeToLabel(button);
    }
}
