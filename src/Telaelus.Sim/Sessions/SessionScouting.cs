using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Sessions;

/// <summary>
/// Founding an outpost: while scouting a planet with no base, an Outpost Kit in the hold deploys
/// as the planet's HQ and its Landing Pad (<see cref="Simulation.DeployOutpostKit"/>). See
/// docs/blueprints/space.md.
/// </summary>
public sealed partial class Session
{
    /// <summary>Whether the player is on a planet, scouting it.</summary>
    public bool Scouting => Location == Location.Planet && CatchUpTicks == 0 && Planet.Scouting;

    /// <summary>Whether the hold has an Outpost Kit to deploy.</summary>
    public bool HasOutpostKit => Hold.Amount(ResourceType.OutpostKit) >= 1f;

    /// <summary>Whether a kit can be deployed with the HQ at an anchor: scouting, with a kit aboard and room there.</summary>
    public bool CanDeployOutpostKit(int hqX, int hqZ, Facing facing)
    {
        return Scouting && HasOutpostKit && Planet.CanDeployOutpostKit(hqX, hqZ, facing);
    }

    /// <summary>
    /// Deploys an Outpost Kit from the hold with the HQ at an anchor: the kit is used up and the
    /// planet's base stands, the ship on its pad. Returns the HQ, or null when it cannot.
    /// </summary>
    public Building? DeployOutpostKit(int hqX, int hqZ, Facing facing)
    {
        if (!CanDeployOutpostKit(hqX, hqZ, facing))
        {
            return null;
        }
        Hold.Take(ResourceType.OutpostKit, 1f);
        Building? hq = Planet.DeployOutpostKit(hqX, hqZ, facing);
        _launchPlanet = Current;
        _launchPad = Planet.ShipPad?.Id;
        _launchShipyard = null;
        return hq;
    }
}
