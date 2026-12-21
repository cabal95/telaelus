using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The saves, newest first, as rows to pick from: each its thumbnail, its name, when it was saved and
/// how long it was played, and a summary. A save that cannot be loaded is dimmed with the reason.
/// Under the rows, Load and Delete act on the selected one (Delete asks first). Opened with any saves
/// from an older version (unsupported), the same confirmation row offers to delete them all. Used by
/// the in-game Load dialog and the main menu.
/// </summary>
public partial class SaveList : VBoxContainer
{
    private const float ThumbWidth = 128f;
    private const float ThumbHeight = 72f;

    private readonly VBoxContainer _rows = new();
    private readonly Label _empty = UiTheme.MakeLabel("No saves yet", UiTheme.BodySize, UiTheme.TextDim);
    private readonly Button _load = new();
    private readonly Button _delete = new();
    private readonly HBoxContainer _confirm = new();
    private readonly Label _confirmText = UiTheme.MakeLabel("", UiTheme.BodySize, UiTheme.Warning);
    private readonly List<(SaveEntry Entry, PanelContainer Row, StyleBoxFlat Style)> _entries = new();
    private Action<string, Control>? _register;
    private Action? _confirmed;

    /// <summary>The demo row's name.</summary>
    public const string DemoName = "Demo";

    /// <summary>Raised with a save's name when Load is pressed on it (or a row double-clicked).</summary>
    public event Action<string>? LoadRequested;

    /// <summary>Raised when Load is pressed on the demo row (or it is double-clicked).</summary>
    public event Action? DemoRequested;

    /// <summary>Whether the list starts with the demo save shipped with the game (the main menu's list, when the demo is there).</summary>
    public bool IncludeDemo { get; set; }

    /// <summary>The selected save's name; null with none, or with the demo row selected.</summary>
    public string? Selected { get; private set; }

    private bool _demoSelected;
    private StyleBoxFlat? _demoStyle;

    /// <summary>Whether the list has a row to load: a save, or the demo.</summary>
    public static bool AnyRow(bool includeDemo) => includeDemo || SaveStore.List().Count > 0;

    /// <summary>The rows as shown (name, whether loadable, whether outdated), the demo's first, for the snapshot.</summary>
    public IReadOnlyList<(string Name, bool Loadable, bool Outdated)> Rows =>
        (IncludeDemo ? new[] { (DemoName, true, false) } : Array.Empty<(string, bool, bool)>())
        .Concat(_entries.Select(e => (e.Entry.Name, e.Entry.Loadable, e.Entry.Outdated))).ToList();

    /// <summary>The confirmation row's question while it shows, else null, for the snapshot.</summary>
    public string? Prompt => _confirm.Visible ? _confirmText.Text : null;

    public SaveList()
    {
        AddThemeConstantOverride("separation", UiTheme.Gap);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0f, 240f)
        };
        AddChild(scroll);
        _rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rows.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_rows);
        AddChild(_empty);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", UiTheme.Gap);
        AddChild(buttons);
        _load.Name = "Load";
        _load.Text = "Load";
        _load.FocusMode = FocusModeEnum.None;
        _load.Pressed += () =>
        {
            if (_demoSelected)
            {
                DemoRequested?.Invoke();
            }
            else if (Selected is string name)
            {
                LoadRequested?.Invoke(name);
            }
        };
        buttons.AddChild(UiTheme.SizeToLabel(_load));
        _delete.Name = "Delete";
        _delete.Text = "Delete";
        _delete.FocusMode = FocusModeEnum.None;
        _delete.Pressed += () =>
        {
            if (Selected is string name)
            {
                Ask($"Delete {name}? It cannot be undone.", () => SaveStore.Delete(name));
            }
        };
        buttons.AddChild(UiTheme.SizeToLabel(_delete));

        _confirm.AddThemeConstantOverride("separation", UiTheme.Gap);
        _confirm.Visible = false;
        AddChild(_confirm);
        _confirmText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _confirmText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _confirm.AddChild(_confirmText);
        var yes = new Button
        {
            Name = "ConfirmDelete",
            Text = "Delete",
            FocusMode = FocusModeEnum.None
        };
        yes.Pressed += () =>
        {
            Action? delete = _confirmed;
            _confirmed = null;
            delete?.Invoke();
            Refresh();
        };
        _confirm.AddChild(UiTheme.SizeToLabel(yes));
        var no = new Button
        {
            Name = "CancelDelete",
            Text = "Keep",
            FocusMode = FocusModeEnum.None
        };
        no.Pressed += () =>
        {
            _confirmed = null;
            _confirm.Visible = false;
        };
        _confirm.AddChild(UiTheme.SizeToLabel(no));
        _deleteYes = yes;
        _deleteNo = no;
    }

    private readonly Button _deleteYes;
    private readonly Button _deleteNo;

    // Shows the confirmation row with a question; Delete runs the action, Keep dismisses it.
    private void Ask(string question, Action delete)
    {
        _confirmText.Text = question;
        _confirmed = delete;
        _confirm.Visible = true;
    }

    /// <summary>
    /// Lists the saves as the load screen opens, and when any are from an older version, asks whether
    /// to delete them ("2 saves are from an older version and cannot be loaded. Delete them?").
    /// </summary>
    public void Open()
    {
        Refresh();
        List<string> outdated = _entries.Where(e => e.Entry.Outdated).Select(e => e.Entry.Name).ToList();
        if (outdated.Count > 0)
        {
            string count = outdated.Count == 1 ? "1 save is" : $"{outdated.Count} saves are";
            string them = outdated.Count == 1 ? "it" : "them";
            Ask($"{count} from an older version and cannot be loaded. Delete {them}?", () =>
            {
                foreach (string name in outdated)
                {
                    SaveStore.Delete(name);
                }
            });
        }
    }

    private static string Count(int n, string noun)
    {
        return $"{n} {noun}{(n == 1 ? "" : "s")}";
    }

    /// <summary>Registers the buttons under an id prefix (for scenarios' clickUi), as "loadGame/Load".</summary>
    public void RegisterWith(string prefix, Action<string, Control> register)
    {
        _register = (id, control) => register(prefix + "/" + id, control);
        _register("Load", _load);
        _register("Delete", _delete);
        _register("ConfirmDelete", _deleteYes);
        _register("CancelDelete", _deleteNo);
    }

    /// <summary>Lists the saves again; keeps the selection when it is still there, else selects the newest.</summary>
    public void Refresh()
    {
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _entries.Clear();
        _demoStyle = null;
        if (IncludeDemo)
        {
            (PanelContainer demo, StyleBoxFlat demoStyle) = MakeDemoRow();
            _rows.AddChild(demo);
            _demoStyle = demoStyle;
            _register?.Invoke("row/" + DemoName, demo);
        }
        List<SaveEntry> saves = SaveStore.List();
        foreach (SaveEntry entry in saves)
        {
            (PanelContainer row, StyleBoxFlat style) = MakeRow(entry);
            _rows.AddChild(row);
            _entries.Add((entry, row, style));
            _register?.Invoke("row/" + entry.Name, row);
        }
        if (!_demoSelected && (Selected is null || saves.All(s => s.Name != Selected)))
        {
            Selected = saves.FirstOrDefault()?.Name;
            _demoSelected = Selected is null && IncludeDemo;
        }
        _empty.Visible = saves.Count == 0 && !IncludeDemo;
        _confirmed = null;
        _confirm.Visible = false;
        UpdateSelection();
    }

    private (PanelContainer, StyleBoxFlat) MakeRow(SaveEntry entry)
    {
        StyleBoxFlat style = UiTheme.Box(UiTheme.Cell, UiTheme.CellRadius, padding: 6);
        var row = new PanelContainer
        {
            Name = entry.Name,
            MouseFilter = MouseFilterEnum.Stop
        };
        row.AddThemeStyleboxOverride("panel", style);
        var line = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        line.AddThemeConstantOverride("separation", UiTheme.Gap);
        row.AddChild(line);
        line.AddChild(new TextureRect
        {
            Texture = SaveStore.Thumbnail(entry.Name),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(ThumbWidth, ThumbHeight),
            MouseFilter = MouseFilterEnum.Ignore
        });
        var text = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        text.AddThemeConstantOverride("separation", 2);
        line.AddChild(text);
        text.AddChild(UiTheme.MakeLabel(entry.Name, UiTheme.BodySize));
        if (entry.Header is { } header && entry.Problem is null)
        {
            text.AddChild(UiTheme.MakeLabel($"Saved {When(header.SavedAt)}   Played {SaveStore.PlayTime(header.PlayTimeSeconds)}",
                UiTheme.SmallSize, UiTheme.TextDim));
            text.AddChild(UiTheme.MakeLabel($"{Count(header.Buildings, "building")}   {Count(header.ShipsLaunched, "ship")} launched",
                UiTheme.SmallSize, UiTheme.TextDim));
        }
        else
        {
            text.AddChild(UiTheme.MakeLabel(entry.Problem ?? "Cannot be loaded", UiTheme.SmallSize, UiTheme.Warning));
            row.Modulate = new Color(1f, 1f, 1f, 0.6f);
        }
        row.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
            {
                row.AcceptEvent();
                Selected = entry.Name;
                _demoSelected = false;
                UpdateSelection();
                if (click.DoubleClick && entry.Loadable)
                {
                    LoadRequested?.Invoke(entry.Name);
                }
            }
        };
        return (row, style);
    }

    /// <summary>The demo's row: its picture, "Demo", and what it is; never deleted from here.</summary>
    private (PanelContainer, StyleBoxFlat) MakeDemoRow()
    {
        StyleBoxFlat style = UiTheme.Box(UiTheme.Cell, UiTheme.CellRadius, padding: 6);
        var row = new PanelContainer
        {
            Name = DemoName,
            MouseFilter = MouseFilterEnum.Stop
        };
        row.AddThemeStyleboxOverride("panel", style);
        var line = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        line.AddThemeConstantOverride("separation", UiTheme.Gap);
        row.AddChild(line);
        line.AddChild(new TextureRect
        {
            Texture = AppRoot.DemoThumbnail(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(ThumbWidth, ThumbHeight),
            MouseFilter = MouseFilterEnum.Ignore
        });
        var text = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        text.AddThemeConstantOverride("separation", 2);
        line.AddChild(text);
        text.AddChild(UiTheme.MakeLabel(DemoName, UiTheme.BodySize));
        text.AddChild(UiTheme.MakeLabel("A built town to look around", UiTheme.SmallSize, UiTheme.TextDim));
        row.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
            {
                row.AcceptEvent();
                Selected = null;
                _demoSelected = true;
                UpdateSelection();
                if (click.DoubleClick)
                {
                    DemoRequested?.Invoke();
                }
            }
        };
        return (row, style);
    }

    private void UpdateSelection()
    {
        if (_demoStyle is StyleBoxFlat demo)
        {
            demo.BorderColor = UiTheme.Accent;
            demo.SetBorderWidthAll(_demoSelected ? UiTheme.OutlineWidth : 0);
            demo.BgColor = _demoSelected ? UiTheme.CellHover : UiTheme.Cell;
        }
        SaveEntry? chosen = null;
        foreach ((SaveEntry entry, PanelContainer _, StyleBoxFlat style) in _entries)
        {
            bool selected = entry.Name == Selected;
            style.BorderColor = UiTheme.Accent;
            style.SetBorderWidthAll(selected ? UiTheme.OutlineWidth : 0);
            style.BgColor = selected ? UiTheme.CellHover : UiTheme.Cell;
            if (selected)
            {
                chosen = entry;
            }
        }
        _load.Disabled = !_demoSelected && chosen is not { Loadable: true };
        _delete.Disabled = _demoSelected || chosen is null;
    }

    private static string When(string savedAt)
    {
        return DateTime.TryParse(savedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime time)
            ? time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : savedAt;
    }
}
