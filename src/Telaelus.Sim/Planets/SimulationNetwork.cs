using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// The HQ network and hand interaction with buildings. The network is a tree of anchors (the HQ
/// and Outposts), hubs, and Relays. Relays link to anchors and to each other when the distance
/// between their centers is at most a Relay's link radius; anchors never link to each other
/// directly. The anchors and Relays linked to the HQ, directly or through others, are online.
/// Each hub (a Small, Medium, or Large Hub) then takes a slot at the nearest online anchor within
/// that anchor's hub reach that has one free, in the order the hubs were placed; a hub with no
/// slot is offline. Every building whose footprint comes within an online anchor's or hub's
/// coverage radius of its center is online. Network buildings cannot be switched off. The network
/// is recomputed when a building is placed, destroyed, built, or upgraded and when research adds
/// hub slots, never per tick. Holding the harvest intent beside a building for
/// <see cref="HandCollectSeconds"/> collects everything in its output buffer that storage has room for.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Seconds of holding the harvest intent to collect a building's whole output buffer.</summary>
    public const float HandCollectSeconds = 0.5f;

    /// <summary>The building the player would collect from, or null.</summary>
    public Building? InteractTarget { get; private set; }

    /// <summary>Progress toward collecting the target's buffer, 0 to 1.</summary>
    public float InteractProgress { get; private set; }

    /// <summary>Whether collecting is stalled because storage has room for none of what the buffer holds.</summary>
    public bool InteractBlocked => InteractTarget is Building building && !Collectable(building).Any();

    /// <summary>The first resource (in table order) in the target's output buffer, or null.</summary>
    public ResourceType? InteractResource => InteractTarget is Building building ? Held(building).FirstOrDefault().Type : null;

    /// <summary>For the hint: the units of the first resource in the target's output buffer, and how many other types it holds.</summary>
    public (float Held, int MoreTypes) InteractHeld()
    {
        if (InteractTarget is not Building building)
        {
            return (0f, 0);
        }
        List<(ResourceType Type, float Amount)> held = Held(building).ToList();
        return held.Count == 0 ? (0f, 0) : (held[0].Amount, held.Count - 1);
    }

    /// <summary>Distance from a point to the nearest point of a building's footprint (0 inside).</summary>
    public static float DistanceToFootprint(Vector3 point, Building building)
    {
        float dx = Mathf.Max(Mathf.Max(building.AnchorX - point.X, 0f), point.X - (building.AnchorX + building.Width));
        float dz = Mathf.Max(Mathf.Max(building.AnchorZ - point.Z, 0f), point.Z - (building.AnchorZ + building.Depth));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Whether a Relay links to an anchor or another Relay: their centers within the larger of their link radii (anchors have none, so two anchors never link).</summary>
    private static bool RelayLinks(Building a, Building b)
    {
        return (a.Def.IsRelay || b.Def.IsRelay) && !a.Def.TakesSlot && !b.Def.TakesSlot
            && a.Position.DistanceTo(b.Position) <= Math.Max(a.Def.LinkRadius, b.Def.LinkRadius);
    }

    /// <summary>Whether a hub stands within an anchor's hub reach.</summary>
    private static bool InReach(Building anchor, Building hub)
    {
        return anchor.Position.DistanceTo(hub.Position) <= anchor.Def.HubReach;
    }

    /// <summary>
    /// The coverage a network building gives: its level's radius, or while a hub's upgrade builds,
    /// the level it is upgrading from (so upgrading a hub never takes its area offline).
    /// </summary>
    public static float CoverageOf(Building building)
    {
        return building.UpgradingFrom > 0 ? BuildingDefs.For(building.Type, building.UpgradingFrom).CoverageRadius : building.Def.CoverageRadius;
    }

    private static bool Covers(Building hub, Building building)
    {
        return DistanceToFootprint(hub.Position, building) <= CoverageOf(hub);
    }

    // Whether a network building links and covers: built, or a hub whose upgrade builds over a built level.
    private static bool Standing(Building building)
    {
        return building.Built || building.UpgradingFrom > 0;
    }

    /// <summary>An anchor's hub slots: its own and every complete network project's.</summary>
    public int SlotsOf(Building anchor)
    {
        if (!anchor.Def.IsAnchor)
        {
            return 0;
        }
        int slots = anchor.Def.HubSlots;
        foreach (ResearchProject project in _research.Done)
        {
            slots += ResearchDefs.For(project).HubSlots;
        }
        return slots;
    }

    /// <summary>The hubs holding an anchor's slots (built or not), in the order they were placed.</summary>
    public List<Building> HubsOf(Building anchor)
    {
        return _buildings.FindAll(b => b.Def.TakesSlot && ReferenceEquals(b.Anchor, anchor));
    }

    /// <summary>The online anchors (the HQ and online Outposts).</summary>
    public IEnumerable<Building> OnlineAnchors => _buildings.Where(b => b.Def.IsAnchor && b.Online);

    /// <summary>
    /// Recomputes which buildings are online and which anchor each belongs to: a flood fill over
    /// the built anchors and Relays from the HQ, then each hub's slot, then coverage (a building
    /// under construction stays offline; a hub whose upgrade builds keeps its old level's coverage).
    /// </summary>
    private void RecomputeNetwork()
    {
        StorageChanged();
        var queue = new Queue<Building>();
        foreach (Building building in _buildings)
        {
            building.Online = building.Def.Storage == StorageRole.Hq;
            building.Anchor = null;
            building.LinkedFrom = null;
            building.RelayHops = 0;
            if (building.Online)
            {
                building.Anchor = building;
                queue.Enqueue(building);
            }
        }
        while (queue.Count > 0)
        {
            Building node = queue.Dequeue();
            foreach (Building other in _buildings)
            {
                if (!other.Online && (other.Def.IsRelay || other.Def.IsAnchor) && Standing(other) && RelayLinks(node, other))
                {
                    other.Online = true;
                    other.LinkedFrom = node;
                    other.RelayHops = node.RelayHops + (other.Def.IsRelay ? 1 : 0);
                    if (other.Def.IsAnchor)
                    {
                        other.Anchor = other;
                    }
                    queue.Enqueue(other);
                }
            }
        }

        List<Building> anchors = OnlineAnchors.ToList();
        var used = anchors.ToDictionary(a => a, _ => 0);
        foreach (Building hub in _buildings.Where(b => b.Def.TakesSlot).OrderBy(b => b.Id))
        {
            Building? best = null;
            foreach (Building anchor in anchors)
            {
                if (InReach(anchor, hub) && used[anchor] < SlotsOf(anchor)
                    && (best is null || anchor.Position.DistanceTo(hub.Position) < best.Position.DistanceTo(hub.Position)))
                {
                    best = anchor;
                }
            }
            if (best is not null)
            {
                used[best]++;
                hub.Anchor = best;
                hub.Online = Standing(hub);
            }
        }

        List<Building> covering = _buildings.FindAll(b => b.Online && b.Def.IsHub && Standing(b));
        foreach (Building building in _buildings)
        {
            if (building.Def.IsRelay && building.Online)
            {
                building.Anchor = NearestAnchor(building.Position, anchors);
            }
            // Network buildings come online only by linking (or a hub by its slot), never by coverage.
            if (building.Online || !building.Built || building.Def.IsHub)
            {
                continue;
            }
            Building? anchor = null;
            foreach (Building hub in covering)
            {
                if (Covers(hub, building) && (hub.Anchor ?? NearestAnchor(hub.Position, anchors)) is Building candidate
                    && (anchor is null || candidate.Position.DistanceTo(building.Position) < anchor.Position.DistanceTo(building.Position)))
                {
                    anchor = candidate;
                }
            }
            building.Online = anchor is not null;
            building.Anchor = anchor;
        }
    }

    private static Building? NearestAnchor(Vector3 point, List<Building> anchors)
    {
        return anchors.Count == 0 ? null : anchors.MinBy(a => a.Position.DistanceTo(point));
    }

    /// <summary>
    /// Every link drawn between online network buildings: each hub to its anchor, and each Relay or
    /// Outpost to the Relay or anchor it was reached from.
    /// </summary>
    public IEnumerable<(Building From, Building To)> NetworkLinks()
    {
        foreach (Building building in _buildings)
        {
            if (!building.Online)
            {
                continue;
            }
            if (building.Def.TakesSlot && building.Anchor is Building anchor)
            {
                yield return (building, anchor);
            }
            else if (building.LinkedFrom is Building from)
            {
                yield return (building, from);
            }
        }
    }

    /// <summary>The links that touch a network building (for a selected hub, anchor, or Relay).</summary>
    public List<Building> LinkedHubs(Building building)
    {
        var linked = new List<Building>();
        foreach ((Building from, Building to) in NetworkLinks())
        {
            if (ReferenceEquals(from, building))
            {
                linked.Add(to);
            }
            else if (ReferenceEquals(to, building))
            {
                linked.Add(from);
            }
        }
        return linked;
    }

    /// <summary>Why a network building is offline, in a few words; null when it is online or not a network building.</summary>
    public string? NetworkProblem(Building building)
    {
        if (building.Online || !building.Def.IsHub)
        {
            return null;
        }
        if (!building.Built && building.UpgradingFrom == 0)
        {
            return "under construction";
        }
        if (building.Def.TakesSlot)
        {
            List<Building> inReach = _buildings.FindAll(a => a.Def.IsAnchor && InReach(a, building));
            if (inReach.Any(a => a.Online))
            {
                return "no free hub slot in reach";
            }
            return inReach.Count > 0 ? "its Outpost is not linked to the HQ" : "no anchor in reach";
        }
        return building.Def.IsRelay ? "no Relay or anchor in reach" : "not linked to the HQ by Relays";
    }

    /// <summary>
    /// The anchor a hub placed here would join: the nearest online anchor within its hub reach with
    /// a free slot, or null. Null too for a type that is not a hub.
    /// </summary>
    public Building? WouldJoin(BuildingType type, int anchorX, int anchorZ, Facing facing)
    {
        if (!BuildingDefs.For(type).TakesSlot)
        {
            return null;
        }
        var probe = new Building(-1, type, anchorX, anchorZ, facing);
        return OnlineAnchors
            .Where(a => InReach(a, probe) && HubsOf(a).Count < SlotsOf(a))
            .OrderBy(a => a.Position.DistanceTo(probe.Position))
            .FirstOrDefault();
    }

    /// <summary>
    /// Whether a building placed here would be online: a hub that would get a slot, a Relay or
    /// Outpost that would link to an online Relay or anchor, or any other building whose footprint
    /// an online anchor or hub covers.
    /// </summary>
    public bool WouldBeOnline(BuildingType type, int anchorX, int anchorZ, Facing facing)
    {
        var probe = new Building(-1, type, anchorX, anchorZ, facing);
        if (probe.Def.TakesSlot)
        {
            return WouldJoin(type, anchorX, anchorZ, facing) is not null;
        }
        if (probe.Def.IsRelay || probe.Def.IsAnchor)
        {
            return _buildings.Exists(b => b.Online && (b.Def.IsRelay || b.Def.IsAnchor) && RelayLinks(b, probe));
        }
        return _buildings.Exists(hub => hub.Online && hub.Def.IsHub && Standing(hub) && Covers(hub, probe));
    }

    /// <summary>Whether placing a type here is refused for want of a hub slot: a hub no online anchor in reach has room for.</summary>
    public bool NoHubSlotFor(BuildingType type, int anchorX, int anchorZ, Facing facing)
    {
        return BuildingDefs.For(type).TakesSlot && WouldJoin(type, anchorX, anchorZ, facing) is null;
    }

    // ---- Buffers ----------------------------------------------------------

    private static float Held(Dictionary<ResourceType, float> buffer, ResourceType type)
    {
        buffer.TryGetValue(type, out float amount);
        return amount;
    }

    private static void Put(Dictionary<ResourceType, float> buffer, ResourceType type, float amount)
    {
        float left = Held(buffer, type) + amount;
        if (left <= RoomTolerance)
        {
            buffer.Remove(type);
        }
        else
        {
            buffer[type] = left;
        }
    }

    /// <summary>
    /// Whether a building's output buffer is in use: it holds something, or it may yield a resource
    /// the network does not transfer. False for a building without a buffer, and for a collector
    /// whose every yield (its fields in range, or its output choices) is transferred.
    /// </summary>
    public bool UsesBuffer(Building building)
    {
        if (building.Def.OutputBuffer <= 0f)
        {
            return false;
        }
        if (building.OutputCount > 0f)
        {
            return true;
        }
        var yields = new HashSet<ResourceType>(OutputChoices(building));
        if (building.Def.IsExtractor)
        {
            foreach (ResourceField field in FieldsInRange(building.Position, WorkRadius(building.Def), building.Def.Works))
            {
                yields.Add(field.Type);
            }
        }
        return yields.Count == 0 || yields.Any(type => !Transfers(type));
    }

    /// <summary>
    /// Moves every buffered unit that a building should no longer hold into storage, past limits:
    /// all of a processor's (processors have no buffer), and a collector's units of the resources
    /// the network transfers. Run when a project completes and when a save loads.
    /// </summary>
    private void SettleBuffers()
    {
        foreach (Building building in _buildings)
        {
            foreach (ResourceType type in new List<ResourceType>(building.Output.Keys))
            {
                if (!building.Def.IsCollector || Transfers(type))
                {
                    AddToStockpile(type, Held(building.Output, type));
                    building.Output.Remove(type);
                }
            }
        }
    }

    /// <summary>Moves every buffered unit of a building into storage, past limits (a return).</summary>
    private void ReturnBuffers(Building building)
    {
        foreach ((ResourceType type, float amount) in building.Output)
        {
            AddToStockpile(type, amount);
        }
        building.Output.Clear();
    }

    // ---- Hand interaction -------------------------------------------------

    /// <summary>What a building's output buffer holds, by type in table order.</summary>
    private static IEnumerable<(ResourceType Type, float Amount)> Held(Building building)
    {
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            float have = Held(building.Output, type);
            if (have > RoomTolerance)
            {
                yield return (type, have);
            }
        }
    }

    /// <summary>The types in a building's output buffer storage has room for (at least a unit, or all of a smaller amount).</summary>
    private IEnumerable<ResourceType> Collectable(Building building)
    {
        return Held(building).Where(h => HasRoom(h.Type, Math.Min(h.Amount, 1f))).Select(h => h.Type);
    }

    /// <summary>
    /// Picks what the harvest intent works on: the nearest hand-harvestable field or building with
    /// something to collect, within reach; a building wins a tie. A new target drops any partial
    /// progress.
    /// </summary>
    private void UpdateInteraction()
    {
        if (Scouting)
        {
            // The ship harvests and collects nothing.
            HarvestTarget = null;
            InteractTarget = null;
            return;
        }
        UpdateHarvestTarget();
        float fieldDistance = HarvestTarget is ResourceField field ? DistanceToField(Player.Position, field) : float.MaxValue;

        Building? best = null;
        float bestDistance = Math.Min(HarvestRange, fieldDistance);
        foreach (Building building in _buildings)
        {
            if (building.OutputCount <= RoomTolerance)
            {
                continue;
            }
            float distance = DistanceToReach(Player.Position, building);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = building;
            }
        }

        if (!ReferenceEquals(best, InteractTarget))
        {
            InteractProgress = 0f;
        }
        InteractTarget = best;
        if (best is not null)
        {
            HarvestTarget = null;
            HarvestProgress = 0f;
        }
    }

    /// <summary>
    /// Works toward collecting the target's output buffer; once the hold is done, every type moves
    /// to storage as far as it has room. What does not fit stays for another hold.
    /// </summary>
    private void Interact(double dt)
    {
        if (InteractTarget is not Building building || InteractBlocked)
        {
            return;
        }

        InteractProgress += (float)dt / HandCollectSeconds;
        if (InteractProgress < 1f)
        {
            return;
        }
        InteractProgress = 0f;
        foreach ((ResourceType type, float have) in Held(building).ToList())
        {
            float take = Math.Min(have, RoomFor(type));
            if (take < Math.Min(have, 1f) - RoomTolerance)
            {
                continue;
            }
            Put(building.Output, type, -take);
            AddToStockpile(type, take);
        }
    }
}
