using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Hauling: collectors whose resource the network does not carry (none before Material Transfer)
/// need trucks. The bot keeps a Depot with one truck per few wanted collectors; until the first
/// Depot stands, and for collectors no truck can reach, it collects the fullest buffer by hand.
/// </summary>
public sealed partial class PlannerBot
{
    private const int BaysPerDepot = 4;
    private const double BackedUpTruckSeconds = 120;

    private double _lastBackedUpTruck = double.NegativeInfinity;

    private void HaulingNeed()
    {
        List<Building> wanted = WantedCollectors();
        if (wanted.Count == 0)
        {
            return;
        }
        List<Building> depots = Sim.Buildings.Where(b => b.Def.TruckSlots > 0).OrderBy(b => b.Id).ToList();
        if (depots.Count == 0)
        {
            CollectByHand(wanted);
            Build(new BuildingKey(BuildingType.Depot, 1), null, "hauls from collectors");
            return;
        }
        // A collector no truck can find a way to (too far, or across water) is collected by hand.
        CollectByHand(wanted.Where(Sim.NoTruckCanReach).ToList());
        int trucks = Sim.Trucks.Count;
        int target = (int)Math.Ceiling(wanted.Count / Settings.CollectorsPerTruck);
        // Buffers sitting full mean the trucks are not keeping up, whatever the count says.
        // Never more than one truck per wanted collector, and one extra at a time so it can start picking up.
        bool backedUp = trucks < wanted.Count
            && _context.Time - _lastBackedUpTruck >= BackedUpTruckSeconds
            && wanted.Any(b => Sim.BuildingStatusOf(b).IdleReason == "Full: waiting for pickup" && Sim.TruckFor(b) is null);
        if (trucks >= target && !backedUp)
        {
            return;
        }
        if (depots.FirstOrDefault(d => d.Online && Sim.TrucksOf(d).Count < d.Def.TruckSlots) is Building depot)
        {
            bool short_ = false;
            foreach (ResourceAmount cost in TruckDefs.Cost)
            {
                if (Stock(cost.Type) < cost.Amount)
                {
                    short_ = true;
                    Demand(cost.Type, cost.Amount);
                }
            }
            if (!short_)
            {
                if (_context.Act("buy truck", $"Depot #{depot.Id}", () => Sim.TryBuyTruck(depot.Id)) && trucks >= target)
                {
                    _lastBackedUpTruck = _context.Time;
                }
            }
        }
        // Before Material Transfer one Depot is enough; after it, more only for what the network never carries.
        else if (Sim.IsResearched(ResearchProject.MaterialTransfer)
            && (backedUp || wanted.Count > depots.Count * BaysPerDepot * Settings.CollectorsPerTruck))
        {
            Build(new BuildingKey(BuildingType.Depot, 1), null, "more trucks");
        }
    }

    /// <summary>
    /// Online, switched-on collectors holding or working a resource the network does not carry,
    /// that the plan needs and storage has room for (so a Plenty resource buys no trucks).
    /// </summary>
    private List<Building> WantedCollectors()
    {
        var wanted = new List<Building>();
        foreach (Building building in Sim.Buildings)
        {
            if (!building.Def.IsCollector || !building.Online || !building.Enabled)
            {
                continue;
            }
            IEnumerable<ResourceType> types = building.Output.Keys
                .Concat(building.CurrentField is ResourceField field
                    ? new[]
                    {
                        field.Type
                    }
                    : Array.Empty<ResourceType>())
                .Distinct();
            if (types.Any(r => !Sim.Transfers(r) && _plan.RawNeeded.Contains(r) && Sim.RoomFor(r) >= 1f))
            {
                wanted.Add(building);
            }
        }
        return wanted;
    }

    private void CollectByHand(List<Building> wanted)
    {
        Building? fullest = wanted
            .Where(b => !Skipped(b) && b.OutputCount >= b.Def.OutputBuffer * Settings.HandCollectFraction)
            .OrderByDescending(b => b.OutputCount)
            .ThenBy(b => b.Id)
            .FirstOrDefault();
        if (fullest is not null)
        {
            Claim(new CollectTask(fullest));
        }
    }
}
