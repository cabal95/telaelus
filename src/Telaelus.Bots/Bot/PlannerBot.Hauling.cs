using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Bots.Planning;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Hauling: collectors whose resource the network does not carry (none before Material Transfer)
/// need trucks. The bot keeps a Depot with one truck per few wanted collectors, and a Depot by each
/// Outpost that has some, buying each truck where it is shortest; until the first Depot stands, and
/// for collectors no truck can reach, it collects the fullest buffer by hand.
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
        // An Outpost with collectors to haul gets a Depot of its own, so its trucks unload there.
        if (wanted.Select(b => b.Anchor).FirstOrDefault(a => a is { Online: true } && a.Type == BuildingType.Outpost
                && !depots.Any(d => Simulation.DropOffOf(d) == a)) is Building outpost)
        {
            Build(new BuildingKey(BuildingType.Depot, 1), DepotBy(outpost), "hauls for an Outpost");
        }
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
        // The truck goes to the Depot whose anchor has the most wanted collectors for each truck it has.
        if (depots.Where(d => d.Online && Sim.TrucksOf(d).Count < d.Def.TruckSlots)
                .OrderByDescending(d => Hauled(d, wanted) / (1f + Sim.TrucksOf(d).Count))
                .FirstOrDefault() is Building depot)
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
    /// A spot by an Outpost: in its coverage and nearer it than any other online anchor, so the
    /// Depot belongs to it.
    /// </summary>
    private PlaceRequest DepotBy(Building outpost)
    {
        bool Belongs(Spot spot, Vector3 center)
        {
            float apart = center.DistanceTo(outpost.Position);
            return apart <= outpost.Def.CoverageRadius - 4f && Sim.OnlineAnchors.All(a => a == outpost || a.Position.DistanceTo(center) > apart);
        }
        return new PlaceRequest(outpost.Position, outpost.Def.CoverageRadius - 4f, Belongs);
    }

    /// <summary>How many wanted collectors a Depot's trucks would take: its anchor's, or for the HQ's, those of anchors with no Depot of their own.</summary>
    private float Hauled(Building depot, List<Building> wanted)
    {
        Building? anchor = Simulation.DropOffOf(depot);
        return wanted.Count(c => c.Anchor == anchor
            || (anchor?.Type == BuildingType.Hq && !Sim.Buildings.Any(d => d.Def.TruckSlots > 0 && Simulation.DropOffOf(d) == c.Anchor)));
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
            Propose(new CollectTask(fullest), "collect a full buffer (hauling)");
        }
    }
}
