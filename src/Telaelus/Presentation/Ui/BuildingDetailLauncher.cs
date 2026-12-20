using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The Cargo Launcher's section of the building panel (presentation.md). With no station over the
/// planet: Launch station core, what it needs (a Station Core and the fuel), and why it cannot.
/// With one: the manifest (up to four lines of a resource and an amount, one empty line to add
/// to), the payload's loading, Launch and Repeat, the station's free room, and what it waits for.
/// </summary>
public partial class BuildingDetail
{
    private VBoxContainer _cargoBox = null!;
    private Button _launchCargo = null!;
    private CheckBox _repeat = null!;
    private Label _cargoNote = null!;
    private Label _manifestLabel = null!;
    private Label _payloadLine = null!;
    private Label _stationRoom = null!;
    private readonly List<(HBoxContainer Row, OptionButton Pick, StepButton Less, Label Amount, StepButton More)> _manifestRows = new();
    private readonly List<(ResourceType Type, HBoxContainer Line, TextureRect Icon, Label Amount)> _cargoNeeds = new();
    private string _cargoPickSignature = "";

    /// <summary>The Cargo Launcher's section as shown, for the snapshot; null when hidden.</summary>
    public (string Mode, string Button, bool Enabled, string? Note, IReadOnlyList<string> Needs, IReadOnlyList<string> Manifest,
        string? Payload, string? Room, bool Repeat)? CargoShown => _cargoBox.Visible
        ? (_manifestLabel.Visible ? "cargo" : "core", _launchCargo.Text, !_launchCargo.Disabled, _cargoNote.Visible ? _cargoNote.Text : null,
            _cargoNeeds.Where(n => n.Line.Visible).Select(n => $"{ResourceDefs.For(n.Type).Name} {n.Amount.Text}").ToList(),
            _manifestRows.Where(r => r.Row.Visible && r.Amount.Visible).Select(r => $"{r.Pick.Text} x {r.Amount.Text}").ToList(),
            _payloadLine.Visible ? _payloadLine.Text : null, _stationRoom.Visible ? _stationRoom.Text : null, _repeat.ButtonPressed)
        : null;

    private void BuildCargo(VBoxContainer section)
    {
        _cargoBox = new VBoxContainer
        {
            Name = "CargoLaunch",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _cargoBox.AddThemeConstantOverride("separation", UiTheme.Gap / 2);

        _manifestLabel = UiTheme.MakeLabel("Manifest", UiTheme.SmallSize, UiTheme.TextDim);
        _cargoBox.AddChild(_manifestLabel);
        for (int i = 0; i < Simulation.ManifestLines; i++)
        {
            int line = i;
            var row = new HBoxContainer
            {
                Name = "Line" + i,
                MouseFilter = MouseFilterEnum.Ignore
            };
            row.AddThemeConstantOverride("separation", UiTheme.Gap / 2);
            OptionButton pick = Dropdown("Pick", index => OnManifestPick(line, index));
            pick.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(pick);
            Host.Register($"{Id}/manifest/{i}", pick);
            StepButton less = ManifestStepper("-", "One fewer. Hold to repeat.");
            less.Step += () => StepManifest(line, -1);
            row.AddChild(less);
            Host.Register($"{Id}/manifest/{i}/less", less);
            Label amount = UiTheme.MakeLabel("", UiTheme.BodySize);
            amount.CustomMinimumSize = new Vector2(36f, 0f);
            amount.HorizontalAlignment = HorizontalAlignment.Center;
            amount.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(amount);
            StepButton more = ManifestStepper("+", "One more. Hold to repeat.");
            more.Step += () => StepManifest(line, 1);
            row.AddChild(more);
            Host.Register($"{Id}/manifest/{i}/more", more);
            _cargoBox.AddChild(row);
            _manifestRows.Add((row, pick, less, amount, more));
        }
        _payloadLine = UiTheme.MakeLabel("", UiTheme.BodySize);
        _cargoBox.AddChild(_payloadLine);

        var buttons = new HBoxContainer
        {
            Name = "LaunchRow",
            MouseFilter = MouseFilterEnum.Ignore
        };
        buttons.AddThemeConstantOverride("separation", UiTheme.Gap);
        _launchCargo = UiTheme.SizeToLabel(new Button
        {
            Name = "LaunchCargo",
            Text = "Launch",
            FocusMode = FocusModeEnum.None
        }, SizeFlags.ShrinkBegin);
        _launchCargo.Pressed += () =>
        {
            if (Building is Building launcher)
            {
                _sim.TryLaunchCargo(launcher.Id);
            }
        };
        buttons.AddChild(_launchCargo);
        Host.Register(Id + "/launchCargo", _launchCargo);
        _repeat = new CheckBox
        {
            Name = "Repeat",
            Text = "Repeat",
            TooltipText = "Launch by itself each time the payload is loaded, the fuel is in storage, and the station has room",
            FocusMode = FocusModeEnum.None
        };
        _repeat.AddThemeFontSizeOverride("font_size", UiTheme.BodySize);
        _repeat.Toggled += on =>
        {
            if (Building is Building launcher && launcher.RepeatLaunch != on)
            {
                _sim.SetRepeatLaunch(launcher.Id, on);
            }
        };
        buttons.AddChild(_repeat);
        Host.Register(Id + "/repeat", _repeat);
        _cargoBox.AddChild(buttons);

        _cargoNote = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.TextDim);
        _cargoNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _cargoBox.AddChild(_cargoNote);
        _stationRoom = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.TextDim);
        _cargoBox.AddChild(_stationRoom);

        // What a launch takes: the Station Core (core mode only), then the fuel.
        foreach (ResourceAmount need in Simulation.CargoLaunchCost.Prepend(new ResourceAmount(ResourceType.StationCore, 1f)))
        {
            var line = new HBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore
            };
            line.AddThemeConstantOverride("separation", 6);
            TextureRect icon = HudOverlay.MakeIcon(20f);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            line.AddChild(icon);
            Label name = UiTheme.MakeLabel(ResourceDefs.For(need.Type).Name, UiTheme.BodySize);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(name);
            Label amount = UiTheme.MakeLabel("", UiTheme.BodySize);
            line.AddChild(amount);
            _cargoBox.AddChild(line);
            _cargoNeeds.Add((need.Type, line, icon, amount));
        }
        section.AddChild(_cargoBox);
    }

    private static StepButton ManifestStepper(string text, string tip)
    {
        return new StepButton
        {
            Name = text == "-" ? "Less" : "More",
            Text = text,
            TooltipText = tip,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(28f, 0f)
        };
    }

    private void RefreshCargo(Building building)
    {
        _cargoBox.Visible = building.Type == BuildingType.CargoLauncher;
        if (!_cargoBox.Visible)
        {
            return;
        }
        bool cargo = _sim.HasStation;
        LauncherWait wait = _sim.LauncherWaitOf(building);
        _launchCargo.Text = cargo ? "Launch" : "Launch station core";
        _launchCargo.Disabled = wait != LauncherWait.None;
        _repeat.Visible = cargo;
        _repeat.SetPressedNoSignal(building.RepeatLaunch);
        _manifestLabel.Visible = cargo;
        _payloadLine.Visible = cargo && building.Manifest.Count > 0;
        _payloadLine.Text = $"Loaded {Mathf.FloorToInt(Simulation.PayloadWeight(building))} / {Mathf.CeilToInt(Simulation.ManifestWeight(building))} Cargo"
            + $" (at most {(int)Simulation.PayloadCapacity})";
        _stationRoom.Visible = cargo;
        _stationRoom.Text = $"Station: {Mathf.FloorToInt(_sim.Station?.StationRoom ?? 0f)} Cargo free";

        string? why = WaitText(building, wait);
        _cargoNote.Visible = why is not null;
        _cargoNote.Text = why ?? "";
        _cargoNote.AddThemeColorOverride("font_color", wait is LauncherWait.SwitchedOff or LauncherWait.Loading or LauncherWait.NoManifest
            ? UiTheme.TextDim : UiTheme.Short);

        foreach ((ResourceType type, HBoxContainer line, TextureRect icon, Label amount) in _cargoNeeds)
        {
            line.Visible = !cargo || type != ResourceType.StationCore;
            icon.Texture ??= _icons.For(type);
            float need = type == ResourceType.StationCore ? 1f : Simulation.CargoLaunchCost.First(c => c.Type == type).Amount;
            int have = HudOverlay.Whole(_sim, type);
            amount.Text = $"{have} / {(int)need}";
            amount.AddThemeColorOverride("font_color", have < need ? UiTheme.Short : UiTheme.Text);
        }
        RefreshManifest(building, cargo);
    }

    /// <summary>The note under Launch: what the launcher waits for, or null when it can launch.</summary>
    private string? WaitText(Building building, LauncherWait wait)
    {
        switch (wait)
        {
            case LauncherWait.None:
                return null;
            case LauncherWait.SwitchedOff:
                return "This Cargo Launcher is switched off";
            case LauncherWait.Offline:
                return "This Cargo Launcher is offline";
            case LauncherWait.NoCore:
                return _sim.Station is null ? "No station can be made from here" : "Build a Station Core at a Shipyard first";
            case LauncherWait.NoManifest:
                return "Choose what to launch";
            case LauncherWait.Loading:
                return $"Loading: {Mathf.FloorToInt(Simulation.PayloadWeight(building))} / {Mathf.CeilToInt(Simulation.ManifestWeight(building))} Cargo";
            case LauncherWait.StationFull:
                return "Station storage full";
            default:
                IEnumerable<string> short_ = Simulation.CargoLaunchCost
                    .Where(c => HudOverlay.Whole(_sim, c.Type) < c.Amount)
                    .Select(c => $"{(int)c.Amount} {ResourceDefs.For(c.Type).Name}");
                return "Needs " + string.Join(" and ", short_);
        }
    }

    /// <summary>
    /// The manifest's rows: one per line, then one empty row to add a line to while there is room
    /// for one; the pickers list the carriable resources the planet has discovered.
    /// </summary>
    private void RefreshManifest(Building building, bool cargo)
    {
        List<ResourceType> choices = System.Enum.GetValues<ResourceType>()
            .Where(type => ResourceDefs.Carriable(type) && (_sim.IsDiscovered(type) || building.Manifest.Any(l => l.Type == type)))
            .ToList();
        string signature = building.Id + ":" + string.Join(",", choices);
        bool rebuild = signature != _cargoPickSignature;
        _cargoPickSignature = signature;
        float weight = Simulation.ManifestWeight(building);
        for (int i = 0; i < _manifestRows.Count; i++)
        {
            (HBoxContainer row, OptionButton pick, StepButton less, Label amount, StepButton more) = _manifestRows[i];
            bool filled = i < building.Manifest.Count;
            row.Visible = cargo && (filled || i == building.Manifest.Count);
            if (rebuild)
            {
                pick.Clear();
                pick.AddItem("Empty", 0);
                foreach (ResourceType type in choices)
                {
                    pick.AddItem(ResourceDefs.For(type).Name, (int)type + 1);
                }
            }
            pick.Select(filled ? pick.GetItemIndex((int)building.Manifest[i].Type + 1) : 0);
            less.Visible = filled;
            amount.Visible = filled;
            more.Visible = filled;
            if (filled)
            {
                ResourceAmount line = building.Manifest[i];
                amount.Text = ((int)line.Amount).ToString();
                less.Disabled = line.Amount <= 1f;
                more.Disabled = weight + ResourceDefs.HoldWeight(line.Type) > Simulation.PayloadCapacity + 1e-4f;
            }
        }
    }

    /// <summary>A manifest picker's choice: Empty drops the line; a resource replaces it (or adds one), as much as fits, at most 10 when new.</summary>
    private void OnManifestPick(int line, long index)
    {
        if (Building is not Building launcher)
        {
            return;
        }
        int id = _manifestRows[line].Pick.GetItemId((int)index);
        var lines = launcher.Manifest.ToList();
        if (id == 0)
        {
            if (line < lines.Count)
            {
                lines.RemoveAt(line);
            }
        }
        else
        {
            var type = (ResourceType)(id - 1);
            float others = ResourceDefs.HoldWeight(lines.Where((_, i) => i != line));
            float fits = Mathf.Floor((Simulation.PayloadCapacity - others) / ResourceDefs.HoldWeight(type) + 1e-4f);
            float wanted = line < lines.Count ? lines[line].Amount : 10f;
            float amount = Mathf.Min(wanted, fits);
            if (amount < 1f)
            {
                return;
            }
            var chosen = new ResourceAmount(type, amount);
            if (line < lines.Count)
            {
                lines[line] = chosen;
            }
            else
            {
                lines.Add(chosen);
            }
        }
        _sim.SetManifest(launcher.Id, lines);
    }

    private void StepManifest(int line, int by)
    {
        if (Building is not Building launcher || line >= launcher.Manifest.Count)
        {
            return;
        }
        var lines = launcher.Manifest.ToList();
        ResourceAmount current = lines[line];
        float amount = current.Amount + by;
        if (amount < 1f)
        {
            return;
        }
        lines[line] = new ResourceAmount(current.Type, amount);
        _sim.SetManifest(launcher.Id, lines);
    }
}
