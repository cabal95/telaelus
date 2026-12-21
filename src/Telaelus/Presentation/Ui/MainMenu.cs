using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The main menu: the town scene, gently alive, seen through its own camera, blurred and darkened a
/// little over the whole window, with the menu at the left, centered in the window's height: the
/// title and at most five buttons, Continue (when there is a loadable save; it loads the newest), New
/// Game, Load Game (the saves, and the demo shipped with the game as the first row, in place of the
/// buttons; disabled with neither), Options (the Options screen in place of the buttons), and Quit.
/// New Game (or Enter) first asks where to start, in place of the buttons: On the planet (Enter
/// picks it), In space (so work on the ship need not start from nothing), Learn to Play (on the
/// planet with the trainer from its first step), or Back. Every button is registered for scenarios as
/// <c>mainMenu/&lt;name&gt;</c>.
/// </summary>
public partial class MainMenu : Node
{
    public const string TownPath = "res://scenes/Town.tscn";
    public const string Title = "Telaelus";

    /// <summary>The band at the bottom kept for the version line (UI units): the menu stays above it.</summary>
    private const float VersionBand = 48f;

    /// <summary>The Options screen's width in the menu (UI units).</summary>
    private const float OptionsWidth = 560f;

    private readonly List<Button> _buttons = new();
    private Label? _version;

    /// <summary>The version label's text (for the snapshot).</summary>
    public string? VersionText => _version?.Text;

    public event Action<GameStart>? NewGameRequested;
    public event Action? DemoRequested;
    public event Action? LearnToPlayRequested;
    public event Action? QuitRequested;

    /// <summary>Raised with a save's name to load (Continue loads the newest).</summary>
    public event Action<string>? LoadRequested;

    private VBoxContainer _column = null!;
    private VBoxContainer _loadPanel = null!;
    private VBoxContainer _startPanel = null!;
    private VBoxContainer _optionsPanel = null!;
    private OptionsScreen _options = null!;
    private readonly List<Button> _startButtons = new();
    private SaveList _saves = null!;
    private Label _problem = null!;

    /// <summary>The menu's controls by id, for scenarios' <c>clickUi</c>.</summary>
    public MenuControls Controls { get; private set; } = null!;

    /// <summary>The buttons as shown, top to bottom, for the snapshot (the enabled ones, while the buttons show).</summary>
    public IReadOnlyList<string> ButtonTexts => _column.Visible
        ? _buttons.Where(b => b.Visible && !b.Disabled).Select(b => b.Text).ToList()
        : _startPanel.Visible ? _startButtons.Select(b => b.Text).ToList()
        : new List<string>();

    /// <summary>What the menu shows: <c>buttons</c>, <c>start</c> (New Game's choice), <c>load</c>, or <c>options</c>.</summary>
    public string Showing => _startPanel.Visible ? "start" : _loadPanel.Visible ? "load" : _optionsPanel.Visible ? "options" : "buttons";

    /// <summary>The Options screen while it shows, else null, for the snapshot.</summary>
    public OptionsScreen? Options => _optionsPanel.Visible ? _options : null;

    /// <summary>The menu block's rectangle (title and buttons) and the version line's, in UI units, for tests that it fits.</summary>
    public (Rect2 Menu, Rect2 Version) Layout => (_column.Visible ? _column.GetChild<Control>(0).GetGlobalRect().Merge(_buttons.Last().GetGlobalRect()) : default,
        _version?.GetGlobalRect() ?? default);

    /// <summary>The saves listed while Load Game shows them, else null, for the snapshot.</summary>
    public IReadOnlyList<(string Name, bool Loadable, bool Outdated)>? SaveRows => _loadPanel.Visible ? _saves.Rows : null;

    /// <summary>The save list's question while Load Game shows it, else null, for the snapshot.</summary>
    public string? SavesPrompt => _loadPanel.Visible ? _saves.Prompt : null;

    public override void _Ready()
    {
        if (GD.Load<PackedScene>(TownPath)?.Instantiate() is Node town)
        {
            AddChild(town);
        }

        var layer = new UiLayer
        {
            Name = "MenuLayer"
        };
        AddChild(layer);
        Controls = new MenuControls(layer);

        var strip = new ColorRect
        {
            Material = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://assets/ui/blur.gdshader")
            },
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        // The whole window: the town behind the menu, blurred and darkened a little.
        strip.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.Root.AddChild(strip);

        _column = Centered(layer.Root, 1f / 3f);

        // The version in the bottom-left corner.
        _version = UiTheme.MakeLabel(AppRoot.VersionLabel, UiTheme.BodySize);
        _version.AddThemeColorOverride("font_color", UiTheme.TextDim);
        _version.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _version.GrowVertical = Control.GrowDirection.Begin;
        _version.OffsetLeft = UiTheme.Padding;
        _version.OffsetBottom = -UiTheme.Padding;
        _version.MouseFilter = Control.MouseFilterEnum.Ignore;
        layer.Root.AddChild(_version);

        AddTitle(_column, Title);
        List<SaveEntry> saves = SaveStore.List();
        SaveEntry? newest = saves.FirstOrDefault(s => s.Loadable);
        bool demo = Godot.FileAccess.FileExists(AppRoot.DemoSavePath);
        Button continueButton = AddButton(_column, "Continue", () =>
        {
            if (newest is not null)
            {
                LoadRequested?.Invoke(newest.Name);
            }
        });
        continueButton.Visible = newest is not null;
        AddButton(_column, "New Game", ShowStart);
        Button load = AddButton(_column, "Load Game", ShowLoad);
        load.Disabled = !SaveList.AnyRow(demo);
        AddButton(_column, "Options", ShowOptions);
        AddButton(_column, "Quit", () => QuitRequested?.Invoke());

        _loadPanel = new VBoxContainer
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _loadPanel.AnchorLeft = 0f;
        _loadPanel.AnchorRight = 0.5f;
        _loadPanel.AnchorTop = 0f;
        _loadPanel.AnchorBottom = 1f;
        _loadPanel.OffsetLeft = 48f;
        _loadPanel.OffsetTop = 48f;
        _loadPanel.OffsetBottom = -VersionBand;
        _loadPanel.AddThemeConstantOverride("separation", UiTheme.Gap);
        layer.Root.AddChild(_loadPanel);
        _loadPanel.AddChild(UiTheme.MakeLabel("Load Game", UiTheme.TitleSize));
        _saves = new SaveList
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            IncludeDemo = demo
        };
        _saves.LoadRequested += name => LoadRequested?.Invoke(name);
        _saves.DemoRequested += () => DemoRequested?.Invoke();
        _saves.RegisterWith("mainMenu/load", Controls.Register);
        _loadPanel.AddChild(_saves);
        _problem = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Warning);
        _loadPanel.AddChild(_problem);
        var back = new Button
        {
            Name = "Back",
            Text = "Back",
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
        };
        back.Pressed += ShowButtons;
        Controls.Register("mainMenu/load/Back", back);
        _loadPanel.AddChild(back);

        _optionsPanel = new VBoxContainer
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _optionsPanel.AnchorLeft = 0f;
        _optionsPanel.AnchorRight = 0f;
        _optionsPanel.AnchorTop = 0f;
        _optionsPanel.AnchorBottom = 1f;
        _optionsPanel.OffsetLeft = 48f;
        _optionsPanel.OffsetRight = 48f + OptionsWidth;
        _optionsPanel.OffsetTop = 48f;
        _optionsPanel.OffsetBottom = -VersionBand;
        _optionsPanel.AddThemeConstantOverride("separation", UiTheme.Gap);
        layer.Root.AddChild(_optionsPanel);
        _optionsPanel.AddChild(UiTheme.MakeLabel("Options", UiTheme.TitleSize));
        _options = new OptionsScreen(Controls)
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _options.BackRequested += ShowButtons;
        _optionsPanel.AddChild(_options);

        BuildStartPanel(layer.Root);
    }

    /// <summary>
    /// A column at the left, centered in the window's height between the top and the version line
    /// (never closer than <see cref="UiTheme.Padding"/> to either), so it fits a short window.
    /// </summary>
    private static VBoxContainer Centered(Control root, float widthShare)
    {
        var column = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        column.AnchorLeft = 0f;
        column.AnchorRight = widthShare;
        column.AnchorTop = 0f;
        column.AnchorBottom = 1f;
        column.OffsetLeft = 48f;
        column.OffsetRight = -48f;
        column.OffsetTop = UiTheme.Padding;
        column.OffsetBottom = -VersionBand;
        column.AddThemeConstantOverride("separation", UiTheme.Padding);
        root.AddChild(column);
        return column;
    }

    private static void AddTitle(VBoxContainer column, string text)
    {
        column.AddChild(UiTheme.MakeLabel(text, UiTheme.TitleSize * 2));
        column.AddChild(new Control
        {
            CustomMinimumSize = new Vector2(0f, UiTheme.Padding),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    /// <summary>The start choice, in place of the buttons, as Load Game shows its list.</summary>
    private void BuildStartPanel(Control root)
    {
        _startPanel = Centered(root, 1f / 3f);
        _startPanel.Visible = false;
        AddTitle(_startPanel, "New Game");
        _startButtons.Add(AddButton(_startPanel, "On the planet", () => NewGameRequested?.Invoke(GameStart.Planet), track: false));
        _startButtons.Add(AddButton(_startPanel, "In space", () => NewGameRequested?.Invoke(GameStart.Space), track: false));
        _startButtons.Add(AddButton(_startPanel, "Learn to Play", () => LearnToPlayRequested?.Invoke(), track: false));
        _startButtons.Add(AddButton(_startPanel, "Back", ShowButtons, track: false, id: "mainMenu/start/Back"));
    }

    private void ShowOnly(Control shown)
    {
        foreach (Control panel in new Control[] { _column, _startPanel, _loadPanel, _optionsPanel })
        {
            panel.Visible = panel == shown;
        }
    }

    private void ShowButtons()
    {
        ShowOnly(_column);
    }

    private void ShowStart()
    {
        ShowOnly(_startPanel);
    }

    private void ShowOptions()
    {
        ShowOnly(_optionsPanel);
        _options.Open();
    }

    /// <summary>Shows why a save could not be loaded, under the list.</summary>
    public void ShowProblem(string problem)
    {
        _problem.Text = problem;
    }

    private void ShowLoad()
    {
        _problem.Text = "";
        _saves.Open();
        ShowOnly(_loadPanel);
    }

    private Button AddButton(VBoxContainer column, string text, Action pressed, bool track = true, string? id = null)
    {
        var button = new Button
        {
            Name = text.Replace(" ", ""),
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0f, 44f),
            Alignment = HorizontalAlignment.Left
        };
        button.AddThemeFontSizeOverride("font_size", UiTheme.BodySize + 4);
        button.Pressed += pressed;
        column.AddChild(button);
        if (track)
        {
            _buttons.Add(button);
        }
        Controls.Register(id ?? "mainMenu/" + button.Name, button);
        return button;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Escape goes back from New Game's choice, the list, or the Options screen.
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape } && !_column.Visible)
        {
            GetViewport().SetInputAsHandled();
            ShowButtons();
            return;
        }
        if (@event is InputEventKey { Pressed: true, Echo: false } key && key.PhysicalKeycode is Key.Enter or Key.KpEnter)
        {
            GetViewport().SetInputAsHandled();
            if (_startPanel.Visible)
            {
                NewGameRequested?.Invoke(GameStart.Planet);
            }
            else if (_optionsPanel.Visible || _loadPanel.Visible)
            {
                return;
            }
            else if (_column.Visible)
            {
                ShowStart();
            }
        }
    }
}
