using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Landing Pads. A Landing Pad holds one ship: the ship lands on a free, built pad and launches
/// from the pad it stands on, for nothing (fuel comes with the ship's tank, in a later milestone).
/// A planet with no base is scouted first, and its base comes from an Outpost Kit
/// (SimulationScouting.cs). See docs/blueprints/space.md.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>What a deployed Outpost Kit stocks the new HQ with: half its Wood and Stone, and 35 Iron (paid for in the kit's recipe).</summary>
    public static readonly IReadOnlyList<ResourceAmount> KitStock = new ResourceAmount[]
    {
        new(ResourceType.Wood, 50f),
        new(ResourceType.Stone, 50f),
        new(ResourceType.Iron, 35f)
    };

    // The pads with a ship standing on them, by building id.
    private readonly HashSet<int> _shipPads = new();

    /// <summary>Whether this planet's base came from an Outpost Kit (rather than the game's start).</summary>
    public bool IsOutpost { get; private set; }

    /// <summary>The pad the ship stands on here, or null.</summary>
    public Building? ShipPad => _buildings.Find(b => _shipPads.Contains(b.Id));

    /// <summary>Whether a ship stands on this pad.</summary>
    public bool HasShipOn(Building pad)
    {
        return _shipPads.Contains(pad.Id);
    }

    /// <summary>
    /// A built Landing Pad with no ship on it: the one named if it still is one, else the free pad
    /// nearest the HQ; null when there is none.
    /// </summary>
    public Building? FreePad(int? preferred = null)
    {
        bool free(Building b) => b.Type == BuildingType.LandingPad && b.Built && !_shipPads.Contains(b.Id);
        if (preferred is int id && _buildings.Find(b => b.Id == id) is Building named && free(named))
        {
            return named;
        }
        Vector3 hq = _buildings.Find(b => b.Def.Storage == StorageRole.Hq)?.Position ?? SpawnPoint;
        return _buildings.Where(free).OrderBy(b => b.Position.DistanceSquaredTo(hq)).ThenBy(b => b.Id).FirstOrDefault();
    }

    /// <summary>The ship lands on a pad: it stands there, and the character beside it. Held actions stop, as on a load.</summary>
    public void LandShipOnPad(Building pad)
    {
        _shipPads.Add(pad.Id);
        StopWalking();
        if (SpotBeside(pad) is Vector3 spot)
        {
            Player.Position = spot;
        }
    }

    /// <summary>Launches the ship from the pad it stands on, for nothing; false when no ship stands on a pad here.</summary>
    public bool TryLaunchFromPad()
    {
        if (ShipPad is not Building pad)
        {
            return false;
        }
        _shipPads.Remove(pad.Id);
        ShipsLaunched++;
        Raise(new SimEvent(SimEventKind.ShipLaunched));
        return true;
    }
}
