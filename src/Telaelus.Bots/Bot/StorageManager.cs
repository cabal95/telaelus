using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Storage and plenty. A batch is an amount spent at once (a building's cost, a research fee, a
/// cycle's inputs, the goal's bill); storage only has to hold the largest batch of the next few
/// plan steps. A resource at its limit with nothing waiting on it is Plenty.
/// </summary>
public static class StorageManager
{
    /// <summary>The batches of the next steps: per resource the largest amount, and the largest Cargo of one batch.</summary>
    public static (Dictionary<ResourceType, float> PerType, float Cargo) UpcomingBatches(
        IEnumerable<IReadOnlyList<ResourceAmount>> batches)
    {
        var perType = new Dictionary<ResourceType, float>();
        float cargo = 0f;
        foreach (IReadOnlyList<ResourceAmount> batch in batches)
        {
            float batchCargo = 0f;
            foreach (ResourceAmount amount in batch)
            {
                ResourceStorage storage = ResourceDefs.For(amount.Type).Storage;
                if (storage.IsPerType)
                {
                    perType[amount.Type] = Math.Max(perType.GetValueOrDefault(amount.Type), amount.Amount);
                }
                else if (storage.Class == StorageClass.Cargo)
                {
                    batchCargo += amount.Amount * storage.Cargo;
                }
            }
            cargo = Math.Max(cargo, batchCargo);
        }
        return (perType, cargo);
    }

    /// <summary>
    /// The store to build for a batch that does not fit, or null when every batch fits: the class
    /// store of the first per-type resource whose limit is under its batch, else a Warehouse when
    /// the Cargo pool is under the largest Cargo batch.
    /// </summary>
    public static (BuildingKey Store, ResourceType? For)? StoreNeeded(Simulation sim,
        Dictionary<ResourceType, float> perType, float cargo)
    {
        foreach ((ResourceType type, float amount) in perType.OrderBy(pair => pair.Key))
        {
            if (sim.StorageLimit(type) < amount - 0.01f)
            {
                return (Makers.StoreFor(ResourceDefs.For(type).Storage.Class), type);
            }
        }
        if (sim.CargoPool < cargo - 0.01f)
        {
            return (Makers.CargoStore(), null);
        }
        return null;
    }

    /// <summary>
    /// Whether a Cargo resource has no room for what its maker delivers at once (the pool is full of
    /// other things): a maker of two Copper Wire a cycle cannot unload into room for one, and holds
    /// them, so it cannot start its next recipe either.
    /// </summary>
    public static bool CargoFull(Simulation sim, ResourceType type)
    {
        ResourceStorage storage = ResourceDefs.For(type).Storage;
        if (storage.IsPerType || storage.Class != StorageClass.Cargo)
        {
            return false;
        }
        int delivered = Makers.HasMaker(type) ? Simulation.PerCycle(Makers.MakerOf(type).Recipe) : 1;
        return sim.RoomFor(type) < Math.Max(1, delivered);
    }

    /// <summary>Whether a batch cannot fit in storage as it stands (its step is Blocked on that resource).</summary>
    public static bool Fits(Simulation sim, ResourceAmount amount)
    {
        ResourceStorage storage = ResourceDefs.For(amount.Type).Storage;
        if (storage.IsPerType)
        {
            return sim.StorageLimit(amount.Type) >= amount.Amount - 0.01f;
        }
        return storage.Class != StorageClass.Cargo || sim.CargoPool >= amount.Amount * storage.Cargo - 0.01f;
    }

    /// <summary>Plenty: no room for one more unit, and nothing waiting on it.</summary>
    public static bool IsPlenty(Simulation sim, ResourceType type, Func<ResourceType, bool> waitedOn)
    {
        return sim.RoomFor(type) < 1f && !waitedOn(type);
    }
}
