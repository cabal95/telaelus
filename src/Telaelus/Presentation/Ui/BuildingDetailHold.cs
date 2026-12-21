using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Sessions;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The Hold section of the building the ship stands at (its Landing Pad, a Shipyard, or the HQ;
/// <see cref="Telaelus.Sim.Planets.Simulation.ShipStandsAt"/>): moving goods between the ship's
/// hold and the planet's storage (<see cref="HoldSection"/>).
/// </summary>
public partial class BuildingDetail
{
    private Session? _session;
    private HoldSection _shipHold = null!;

    /// <summary>The Hold section as shown, for the snapshot; null when hidden.</summary>
    public (string Fill, System.Collections.Generic.IReadOnlyList<(string Resource, int There, int Aboard, int Quantity, bool Load, bool Unload)> Rows)? ShipHoldShown =>
        _shipHold.Visible ? _shipHold.Shown : null;

    /// <summary>The ship's Fuel and Hull rows as shown, for the snapshot; null when the Hold section is hidden.</summary>
    public (string Fuel, string RefuelNote, bool Refuel, string Hull, string RepairNote, bool Repair)? ShipServiceShown =>
        _shipHold.Visible ? _shipHold.ServiceShown : null;

    private void BuildShipHold(Godot.VBoxContainer section)
    {
        _shipHold = new HoldSection(false, _icons, (id, control) => Host.Register(id, control), Id + "/hold")
        {
            Session = _session
        };
        section.AddChild(_shipHold);
    }

    private void RefreshShipHold(Building building)
    {
        _shipHold.Visible = _session is Session session && session.HoldOnPlanet && session.Planet == _sim && _sim.ShipStandsAt == building;
        if (_shipHold.Visible)
        {
            _shipHold.Refresh();
        }
    }
}
