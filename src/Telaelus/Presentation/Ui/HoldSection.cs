using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The Hold section (presentation.md): the ship's Fuel and Hull rows with Refuel and Repair
/// (<see cref="ShipService"/>), the hold's fill ("Hold 12 / 25 Cargo"), then a row per
/// carriable resource aboard or in the other side's storage (the planet's, or the docked
/// station's): its icon and name, the amount there and aboard, a quantity picker ("-", the amount,
/// "+", repeating while held, up to what could move), Load, and Unload. "Unload everything" under
/// the rows empties what fits. Rows are in the hold's order, then the rest by tier. It moves goods
/// through the session, which checks every limit.
/// </summary>
public partial class HoldSection : VBoxContainer
{
    private const float IconSize = 24f;

    /// <summary>The quantity a row starts at.</summary>
    private const int StartQuantity = 10;

    private readonly bool _atStation;
    private readonly ResourceIcons _icons;
    private readonly Action<string, Control> _register;
    private readonly string _prefix;
    private readonly Dictionary<ResourceType, int> _quantities = new();
    private readonly Dictionary<ResourceType, Row> _rows = new();
    private readonly Label _fill;
    private readonly VBoxContainer _list;
    private readonly Button _unloadAll;
    private readonly ShipService _service;
    private string _signature = "";

    /// <param name="atStation">True for the station's panel, false for a building's on a planet.</param>
    /// <param name="register">Registers a control under an id, for scenarios.</param>
    /// <param name="prefix">The ids' start ("buildingDetail/hold", "station/hold").</param>
    public HoldSection(bool atStation, ResourceIcons icons, Action<string, Control> register, string prefix)
    {
        _atStation = atStation;
        _icons = icons;
        _register = register;
        _prefix = prefix;
        Name = "Hold";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.Gap / 2);
        _service = new ShipService(register, prefix);
        AddChild(_service);
        _fill = UiTheme.MakeLabel("", UiTheme.BodySize);
        AddChild(_fill);
        _list = new VBoxContainer
        {
            Name = "Rows",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _list.AddThemeConstantOverride("separation", UiTheme.Gap / 2);
        AddChild(_list);
        _unloadAll = UiTheme.SizeToLabel(new Button
        {
            Name = "UnloadEverything",
            Text = "Unload everything",
            TooltipText = "Empty the hold into storage, as much as fits",
            FocusMode = FocusModeEnum.None
        }, SizeFlags.ShrinkBegin);
        _unloadAll.Pressed += () =>
        {
            Session?.UnloadEverything();
            Refresh();
        };
        AddChild(_unloadAll);
        _register(_prefix + "/unloadEverything", _unloadAll);
    }

    /// <summary>The game whose hold this shows.</summary>
    public Session? Session
    {
        get => _session;
        set
        {
            _session = value;
            _service.Session = value;
        }
    }

    private Session? _session;

    /// <summary>The ship's fuel and hull rows as shown, for the snapshot.</summary>
    public (string Fuel, string RefuelNote, bool Refuel, string Hull, string RepairNote, bool Repair) ServiceShown => _service.Shown;

    /// <summary>
    /// The section as shown, for the snapshot: the fill line, and per row the resource, the amounts
    /// there and aboard, the quantity, and whether Load and Unload are on.
    /// </summary>
    public (string Fill, IReadOnlyList<(string Resource, int There, int Aboard, int Quantity, bool Load, bool Unload)> Rows) Shown =>
        (_fill.Text, _rows.Values.OrderBy(r => r.Index).Select(r => (r.Type.ToString(), r.There, r.Aboard, r.Quantity, !r.Load.Disabled, !r.Unload.Disabled)).ToList());

    /// <summary>Whether the hold can trade here now: the ship stands on this planet, or is docked.</summary>
    public bool Active => Session is Session session && (_atStation ? session.DockedStation is not null : session.HoldOnPlanet);

    public void Refresh()
    {
        if (Session is not Session session || !Active)
        {
            return;
        }
        _service.Refresh();
        CargoHold hold = session.Hold;
        _fill.Text = $"Hold {Mathf.CeilToInt(hold.Used)} / {(int)hold.Capacity} Cargo";
        var types = hold.Items.Select(a => a.Type).ToList();
        types.AddRange(Enum.GetValues<ResourceType>()
            .Where(t => !types.Contains(t) && ResourceDefs.Carriable(t) && There(session, t) >= 1f)
            .OrderBy(t => ResourceDefs.For(t).Tier)
            .ThenBy(t => (int)t));
        string signature = string.Join(",", types);
        if (signature != _signature)
        {
            _signature = signature;
            Rebuild(types);
        }
        foreach (Row row in _rows.Values)
        {
            row.There = (int)There(session, row.Type);
            row.Aboard = (int)MathF.Floor(hold.Amount(row.Type) + 1e-4f);
            int loadable = (int)MathF.Min(row.There, hold.RoomFor(row.Type));
            int most = Math.Max(1, Math.Max(loadable, row.Aboard));
            row.Quantity = Math.Clamp(_quantities.GetValueOrDefault(row.Type, StartQuantity), 1, most);
            row.Amounts.Text = $"{row.There} here, {row.Aboard} aboard";
            row.QuantityLabel.Text = row.Quantity.ToString();
            row.Less.Disabled = row.Quantity <= 1;
            row.More.Disabled = row.Quantity >= most;
            row.Load.Disabled = loadable < 1;
            row.Unload.Disabled = row.Aboard < 1;
        }
        _unloadAll.Disabled = hold.Items.Count == 0;
    }

    /// <summary>The whole units of a resource in the other side's storage.</summary>
    private float There(Session session, ResourceType type)
    {
        if (_atStation)
        {
            return session.DockedStation is Station station ? MathF.Floor(station.Amount(type) + 1e-4f) : 0f;
        }
        return session.Planet.WholeStored(type);
    }

    private void Rebuild(List<ResourceType> types)
    {
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }
        _rows.Clear();
        if (types.Count == 0)
        {
            _list.AddChild(UiTheme.MakeLabel("Nothing to load", UiTheme.BodySize, UiTheme.TextDim));
            return;
        }
        for (int i = 0; i < types.Count; i++)
        {
            _rows[types[i]] = MakeRow(types[i], i);
        }
    }

    private Row MakeRow(ResourceType type, int index)
    {
        var box = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        box.AddThemeConstantOverride("separation", 2);
        var top = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        top.AddThemeConstantOverride("separation", UiTheme.Gap);
        top.AddChild(new TextureRect
        {
            Texture = _icons.For(type),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(IconSize, IconSize)
        });
        Label name = UiTheme.MakeLabel(ResourceDefs.For(type).Name, UiTheme.BodySize);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(name);
        Label amounts = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.TextDim);
        top.AddChild(amounts);
        box.AddChild(top);

        var controls = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        controls.AddThemeConstantOverride("separation", UiTheme.Gap / 2);
        controls.AddChild(new Control
        {
            CustomMinimumSize = new Vector2(IconSize, 0f),
            MouseFilter = MouseFilterEnum.Ignore
        });
        string id = $"{_prefix}/{type}";
        StepButton less = Stepper("-", "One fewer. Hold to repeat.");
        less.Step += () => StepQuantity(type, -1);
        controls.AddChild(less);
        Label quantity = UiTheme.MakeLabel("", UiTheme.BodySize);
        quantity.CustomMinimumSize = new Vector2(36f, 0f);
        quantity.HorizontalAlignment = HorizontalAlignment.Center;
        quantity.VerticalAlignment = VerticalAlignment.Center;
        controls.AddChild(quantity);
        StepButton more = Stepper("+", "One more. Hold to repeat.");
        more.Step += () => StepQuantity(type, 1);
        controls.AddChild(more);
        Button load = UiTheme.SizeToLabel(new Button
        {
            Text = "Load",
            TooltipText = "Into the hold",
            FocusMode = FocusModeEnum.None
        }, SizeFlags.ShrinkBegin);
        controls.AddChild(load);
        Button unload = UiTheme.SizeToLabel(new Button
        {
            Text = "Unload",
            TooltipText = "Out of the hold, as much as storage has room for",
            FocusMode = FocusModeEnum.None
        }, SizeFlags.ShrinkBegin);
        controls.AddChild(unload);
        box.AddChild(controls);
        _list.AddChild(box);

        var row = new Row(type, index, amounts, less, quantity, more, load, unload);
        load.Pressed += () => Move(row, true);
        unload.Pressed += () => Move(row, false);
        _register(id + "/less", less);
        _register(id + "/more", more);
        _register(id + "/load", load);
        _register(id + "/unload", unload);
        return row;
    }

    private static StepButton Stepper(string text, string tip)
    {
        return new StepButton
        {
            Text = text,
            TooltipText = tip,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(28f, 0f)
        };
    }

    private void StepQuantity(ResourceType type, int direction)
    {
        if (_rows.TryGetValue(type, out Row? row))
        {
            _quantities[type] = Math.Max(1, row.Quantity + direction);
            Refresh();
        }
    }

    private void Move(Row row, bool load)
    {
        if (Session is not Session session)
        {
            return;
        }
        if (_atStation)
        {
            _ = load ? session.LoadFromStation(row.Type, row.Quantity) : session.UnloadToStation(row.Type, row.Quantity);
        }
        else
        {
            _ = load ? session.LoadHold(row.Type, row.Quantity) : session.UnloadHold(row.Type, row.Quantity);
        }
        Refresh();
    }

    private sealed class Row
    {
        public Row(ResourceType type, int index, Label amounts, StepButton less, Label quantityLabel, StepButton more, Button load, Button unload)
        {
            Type = type;
            Index = index;
            Amounts = amounts;
            Less = less;
            QuantityLabel = quantityLabel;
            More = more;
            Load = load;
            Unload = unload;
        }

        public ResourceType Type { get; }
        public int Index { get; }
        public Label Amounts { get; }
        public StepButton Less { get; }
        public Label QuantityLabel { get; }
        public StepButton More { get; }
        public Button Load { get; }
        public Button Unload { get; }
        public int There { get; set; }
        public int Aboard { get; set; }
        public int Quantity { get; set; }
    }
}
