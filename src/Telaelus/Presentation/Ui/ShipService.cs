using System;
using Godot;
using Telaelus.Sim.Sessions;
using Telaelus.Sim.Space;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The ship's fuel and hull at the top of the Hold section (presentation.md, space.md "Fuel",
/// "Hull"): "Fuel 120 / 300" with Refuel, and "Hull 60 / 100" with Repair, each with a dim note of
/// what it takes or why it is off. Both act through the session, which checks every limit.
/// </summary>
public partial class ShipService : VBoxContainer
{
    private readonly Label _fuel;
    private readonly Button _refuel;
    private readonly Label _refuelNote;
    private readonly Label _hull;
    private readonly Button _repair;
    private readonly Label _repairNote;

    /// <param name="register">Registers a control under an id, for scenarios.</param>
    /// <param name="prefix">The ids' start ("buildingDetail/hold", "station/hold").</param>
    public ShipService(Action<string, Control> register, string prefix)
    {
        Name = "ShipService";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.Gap / 2);
        (_fuel, _refuel, _refuelNote) = AddRow("Refuel", "Fill the tank from storage");
        (_hull, _repair, _repairNote) = AddRow("Repair", "Mend the hull with one Hull Plate");
        _refuel.Pressed += () =>
        {
            Session?.Refuel();
            Refresh();
        };
        _repair.Pressed += () =>
        {
            Session?.Repair();
            Refresh();
        };
        register(prefix + "/refuel", _refuel);
        register(prefix + "/repair", _repair);
    }

    /// <summary>The game whose ship this shows.</summary>
    public Session? Session { get; set; }

    /// <summary>The rows as shown, for the snapshot.</summary>
    public (string Fuel, string RefuelNote, bool Refuel, string Hull, string RepairNote, bool Repair) Shown =>
        (_fuel.Text, _refuelNote.Text, !_refuel.Disabled, _hull.Text, _repairNote.Text, !_repair.Disabled);

    private (Label, Button, Label) AddRow(string action, string tooltip)
    {
        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        row.AddThemeConstantOverride("separation", UiTheme.Gap);
        var value = UiTheme.MakeLabel("", UiTheme.BodySize);
        value.CustomMinimumSize = new Vector2(120f, 0f);
        row.AddChild(value);
        var button = UiTheme.SizeToLabel(new Button
        {
            Name = action,
            Text = action,
            TooltipText = tooltip,
            FocusMode = FocusModeEnum.None
        }, SizeFlags.ShrinkBegin);
        row.AddChild(button);
        AddChild(row);
        var note = UiTheme.MakeLabel("", UiTheme.SmallSize, UiTheme.TextDim);
        AddChild(note);
        return (value, button, note);
    }

    public void Refresh()
    {
        if (Session is not Session session)
        {
            return;
        }
        StarSystem system = session.System;
        ShipDef def = session.ShipDef;
        _fuel.Text = $"Fuel {MathF.Floor(system.Fuel + 1e-4f):0} / {def.FuelCapacity:0}";
        _fuel.AddThemeColorOverride("font_color", system.Fuel < def.FuelCapacity * 0.2f ? UiTheme.Short : UiTheme.Text);
        float fill = session.RefuelAmount;
        _refuel.Disabled = fill <= 0f;
        _refuelNote.Text = fill > 0f
            ? $"{fill:0} Fuel for {fill:0} Rocket Fuel, {Session.OxygenFor(fill):0} Liquid Oxygen"
            : system.Fuel >= def.FuelCapacity - 0.5f ? "Tank full" : "Needs Rocket Fuel and Liquid Oxygen";

        _hull.Text = $"Hull {MathF.Ceiling(system.Hull - 1e-4f):0} / {def.Hull:0}";
        _hull.AddThemeColorOverride("font_color", system.Hull < def.Hull * 0.25f ? UiTheme.Short : UiTheme.Text);
        float mend = session.RepairAmount;
        _repair.Disabled = !session.CanRepair;
        _repairNote.Text = mend <= 0f
            ? "Hull whole"
            : session.CanRepair ? $"1 Hull Plate for {MathF.Ceiling(mend - 1e-4f):0} hull" : "Needs a Hull Plate";
    }
}
