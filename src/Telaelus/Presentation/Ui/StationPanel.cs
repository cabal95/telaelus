using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The panel of the station the ship is docked at (presentation.md): its name as the title, its
/// storage's fill ("Storage 60 / 100 Cargo"), its power ("Power 15 / 50"), what it holds by tier
/// (highest first, then largest first), the ship's Hold section (<see cref="HoldSection"/>), the
/// Upgrades section (each upgrade's level, what its next level gives, its bill against the
/// storage, and Fit), and Undock. It opens as the ship docks; closing it leaves the ship docked (L
/// or Undock undocks).
/// </summary>
public partial class StationPanel : Dialog
{
    private const float IconSize = 24f;

    private Label _storage = null!;
    private Label _power = null!;
    private VBoxContainer _contents = null!;
    private Button _undock = null!;
    private ResourceIcons _icons = null!;
    private Session _session = null!;
    private HoldSection _hold = null!;
    private VBoxContainer _upgrades = null!;
    private readonly List<(ShipUpgrade Upgrade, Label Level, Label Next, VBoxContainer Bill, Button Fit)> _upgradeRows = new();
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

    /// <summary>The Hold section as shown, for the snapshot.</summary>
    public (string Fill, IReadOnlyList<(string Resource, int There, int Aboard, int Quantity, bool Load, bool Unload)> Rows) HoldShown => _hold.Shown;

    /// <summary>The ship's Fuel and Hull rows as shown, for the snapshot.</summary>
    public (string Fuel, string RefuelNote, bool Refuel, string Hull, string RepairNote, bool Repair) ServiceShown => _hold.ServiceShown;

    /// <summary>The Upgrades section as shown, for the snapshot: per upgrade its level line, next line, bill lines, and whether Fit is on.</summary>
    public IReadOnlyList<(string Upgrade, string Level, string Next, IReadOnlyList<string> Bill, bool Fit)> UpgradesShown =>
        _upgradeRows.Select(r => (r.Upgrade.ToString(), r.Level.Text, r.Next.Text,
            (IReadOnlyList<string>)r.Bill.GetChildren().OfType<Label>().Select(l => l.Text).ToList(), r.Fit.Visible && !r.Fit.Disabled)).ToList();

    public void Initialize(ResourceIcons icons, Session session)
    {
        _icons = icons;
        _session = session;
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
        Body.AddChild(new SectionHeading("Hold"));
        _hold = new HoldSection(true, _icons, (id, control) => Host.Register(id, control), Id + "/hold")
        {
            Session = _session
        };
        Body.AddChild(_hold);
        Body.AddChild(new SectionHeading("Upgrades"));
        _upgrades = new VBoxContainer
        {
            Name = "Upgrades",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _upgrades.AddThemeConstantOverride("separation", UiTheme.Gap);
        Body.AddChild(_upgrades);
        foreach (ShipUpgrade upgrade in System.Enum.GetValues<ShipUpgrade>())
        {
            BuildUpgrade(upgrade);
        }
        Body.AddChild(new Control
        {
            CustomMinimumSize = new Vector2(0f, UiTheme.Gap),
            MouseFilter = MouseFilterEnum.Ignore
        });
        _undock = UiTheme.SizeToLabel(new Button
        {
            Name = "Undock",
            Text = "Undock",
            TooltipText = $"Back out of the berth ({InputActions.Label(InputActions.Land)})",
            FocusMode = FocusModeEnum.None
        });
        _undock.Pressed += () => Undock?.Invoke();
        Body.AddChild(_undock);
        Host.Register(Id + "/undock", _undock);
    }

    private void BuildUpgrade(ShipUpgrade upgrade)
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
        Label level = UiTheme.MakeLabel("", UiTheme.BodySize);
        level.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(level);
        Button fit = UiTheme.SizeToLabel(new Button
        {
            Text = "Fit",
            TooltipText = "Fit the next level now, from the station's storage",
            FocusMode = FocusModeEnum.None
        }, SizeFlags.ShrinkBegin);
        fit.Pressed += () =>
        {
            _session.TryFit(upgrade);
            Refresh();
        };
        top.AddChild(fit);
        Host.Register($"{Id}/fit/{upgrade}", fit);
        box.AddChild(top);
        Label next = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.TextDim);
        box.AddChild(next);
        var bill = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        bill.AddThemeConstantOverride("separation", 0);
        box.AddChild(bill);
        _upgrades.AddChild(box);
        _upgradeRows.Add((upgrade, level, next, bill, fit));
    }

    private static string UpgradeName(ShipUpgrade upgrade) => upgrade == ShipUpgrade.CargoRacks ? "Cargo Racks" : "Thrusters";

    /// <summary>What a level gives, in words: "Hold 50 Cargo", "Top speed 625 m/s".</summary>
    private static string Gives(ShipUpgrade upgrade, UpgradeLevel level)
    {
        return upgrade == ShipUpgrade.CargoRacks
            ? $"Hold {(int)level.Value} Cargo"
            : $"Top speed {Mathf.RoundToInt(ShipDef.Scout.TopSpeed * level.Value)} m/s";
    }

    private void RefreshUpgrades(Station station)
    {
        foreach ((ShipUpgrade upgrade, Label level, Label next, VBoxContainer bill, Button fit) in _upgradeRows)
        {
            int count = ShipUpgrades.LevelsOf(upgrade).Count;
            level.Text = $"{UpgradeName(upgrade)}: level {_session.Upgrades.Level(upgrade)} of {count}";
            UpgradeLevel? coming = _session.Upgrades.Next(upgrade);
            fit.Visible = coming is not null;
            fit.Disabled = !_session.CanFit(upgrade);
            next.Text = coming is UpgradeLevel n ? $"Next: {Gives(upgrade, n)}" : "Fully fitted";
            string signature = coming is UpgradeLevel b
                ? string.Join(",", b.Bill.Select(a => $"{a.Type}:{(int)station.Amount(a.Type)}"))
                : "";
            if (bill.GetMeta("signature", "").AsString() == signature)
            {
                continue;
            }
            bill.SetMeta("signature", signature);
            foreach (Node child in bill.GetChildren())
            {
                bill.RemoveChild(child);
                child.QueueFree();
            }
            if (coming is not UpgradeLevel needs)
            {
                continue;
            }
            foreach (ResourceAmount cost in needs.Bill)
            {
                int have = (int)System.MathF.Floor(station.Amount(cost.Type) + 1e-4f);
                Label line = UiTheme.MakeLabel($"{ResourceDefs.For(cost.Type).Name} {have} / {(int)cost.Amount}", UiTheme.SmallSize,
                    have >= cost.Amount ? UiTheme.TextDim : UiTheme.ColorOf(Tone.Warning));
                bill.AddChild(line);
            }
        }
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
        _hold.Refresh();
        RefreshUpgrades(station);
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
