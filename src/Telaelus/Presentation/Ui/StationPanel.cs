using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The panel of the station the ship is docked at (presentation.md): its name as the title, its
/// storage's fill ("Storage 60 / 100 Cargo"), its power ("Power 15 / 50"), what it holds by tier
/// (highest first, then largest first), and Undock. It opens as the ship docks; closing it leaves
/// the ship docked (L or Undock undocks).
/// </summary>
public partial class StationPanel : Dialog
{
    private const float IconSize = 24f;

    private Label _storage = null!;
    private Label _power = null!;
    private VBoxContainer _contents = null!;
    private Button _undock = null!;
    private ResourceIcons _icons = null!;
    private string _signature = "";
    private readonly List<string> _lines = new();

    public override DialogKind Kind => DialogKind.Panel;

    public override string Id => "station";

    /// <summary>The station shown, or null while the ship is not docked.</summary>
    public Station? Station { get; private set; }

    /// <summary>What Undock does (the game undocks the ship).</summary>
    public System.Action? Undock { get; set; }

    /// <summary>The panel as shown, for the snapshot: the storage and power lines, and a line per resource held.</summary>
    public (string Storage, string Power, IReadOnlyList<string> Contents) Shown => (_storage.Text, _power.Text, _lines);

    public void Initialize(ResourceIcons icons)
    {
        _icons = icons;
    }

    protected override void Build()
    {
        _storage = UiTheme.MakeLabel("", UiTheme.BodySize);
        Body.AddChild(_storage);
        _power = UiTheme.MakeLabel("", UiTheme.BodySize);
        Body.AddChild(_power);
        Body.AddChild(new SectionHeading("Storage"));
        _contents = new VBoxContainer
        {
            Name = "Contents",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _contents.AddThemeConstantOverride("separation", UiTheme.Gap / 2);
        Body.AddChild(_contents);
        Body.AddChild(new Control
        {
            CustomMinimumSize = new Vector2(0f, UiTheme.Gap),
            MouseFilter = MouseFilterEnum.Ignore
        });
        _undock = UiTheme.SizeToLabel(new Button
        {
            Name = "Undock",
            Text = "Undock",
            TooltipText = "Back out of the berth (L)",
            FocusMode = FocusModeEnum.None
        });
        _undock.Pressed += () => Undock?.Invoke();
        Body.AddChild(_undock);
        Host.Register(Id + "/undock", _undock);
    }

    /// <summary>Shows a station (opening the panel).</summary>
    public void ShowStation(Station station)
    {
        Station = station;
        _signature = "";
        Host.Open(this);
        Refresh();
    }

    public override void OnClosed()
    {
        Station = null;
        base.OnClosed();
    }

    public override void Refresh()
    {
        if (Station is not Station station)
        {
            Host.Close(this);
            return;
        }
        TitleLabel.Text = station.Name;
        _storage.Text = $"Storage {Mathf.CeilToInt(station.Used)} / {(int)Station.Capacity} Cargo";
        _power.Text = $"Power {(int)station.PowerDrawn} / {(int)Station.PowerSupply}";
        var held = station.Storage
            .Where(a => a.Amount >= 1f)
            .OrderByDescending(a => ResourceDefs.For(a.Type).Tier)
            .ThenByDescending(a => a.Amount)
            .ToList();
        string signature = string.Join(",", held.Select(a => $"{a.Type}:{(int)a.Amount}"));
        if (signature == _signature)
        {
            return;
        }
        _signature = signature;
        foreach (Node child in _contents.GetChildren())
        {
            _contents.RemoveChild(child);
            child.QueueFree();
        }
        _lines.Clear();
        if (held.Count == 0)
        {
            _contents.AddChild(UiTheme.MakeLabel("Empty", UiTheme.BodySize, UiTheme.TextDim));
            return;
        }
        foreach (ResourceAmount amount in held)
        {
            var row = new HBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore
            };
            row.AddThemeConstantOverride("separation", UiTheme.Gap);
            row.AddChild(new TextureRect
            {
                Texture = _icons.For(amount.Type),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(IconSize, IconSize)
            });
            Label name = UiTheme.MakeLabel(ResourceDefs.For(amount.Type).Name, UiTheme.BodySize);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            string count = ((int)amount.Amount).ToString();
            row.AddChild(UiTheme.MakeLabel(count, UiTheme.BodySize));
            _contents.AddChild(row);
            _lines.Add($"{ResourceDefs.For(amount.Type).Name} {count}");
        }
    }
}
