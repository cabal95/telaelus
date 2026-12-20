using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// What the ship's hold needs of a planet (space.md, "The hold"): where the ship stands, and moving
/// goods out of and into storage within its limits. The session moves them; the planet never names
/// the hold.
/// </summary>
public sealed partial class Simulation
{
    private const float WholeTolerance = 1e-4f;

    /// <summary>
    /// The building the ship stands at, or null when no ship stands here: the Landing Pad it is on,
    /// else (a ship landed at a Shipyard or beside the HQ) the first built Shipyard, else the HQ.
    /// Its panel shows the hold.
    /// </summary>
    public Building? ShipStandsAt
    {
        get
        {
            if (ShipPad is Building pad)
            {
                return pad;
            }
            if (ShipsLanded <= 0)
            {
                return null;
            }
            return _buildings.Find(b => b.Type == BuildingType.Shipyard && b.Built)
                ?? _buildings.Find(b => b.Def.Storage == StorageRole.Hq);
        }
    }

    /// <summary>How many whole units of a resource storage holds.</summary>
    public float WholeStored(ResourceType type)
    {
        _stockpile.TryGetValue(type, out float have);
        return System.MathF.Floor(have + WholeTolerance);
    }

    /// <summary>Takes up to an amount of a resource from storage, in whole units; returns what was taken.</summary>
    public float TakeFromStorage(ResourceType type, float amount)
    {
        float taken = System.MathF.Min(System.MathF.Floor(amount + WholeTolerance), WholeStored(type));
        if (taken <= 0f)
        {
            return 0f;
        }
        AddToStockpile(type, -taken);
        return taken;
    }

    /// <summary>Puts up to an amount of a resource in storage, in whole units, only what there is room for; returns what went in.</summary>
    public float PutInStorage(ResourceType type, float amount)
    {
        float put = System.MathF.Min(System.MathF.Floor(amount + WholeTolerance), System.MathF.Floor(RoomFor(type) + WholeTolerance));
        if (put <= 0f)
        {
            return 0f;
        }
        AddToStockpile(type, put);
        return put;
    }
}
