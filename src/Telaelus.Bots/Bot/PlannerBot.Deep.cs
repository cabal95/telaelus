using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// A place a deep level (the Deep Mine or Deep Well) can work a deposit with no live field: a seen
/// motherlode that yields it, or a seen worked-out cell of it. <see cref="MinX"/> to <see cref="MaxZ"/>
/// are its fine cells; <see cref="UnitSeconds"/> is one unit of the deposit there.
/// </summary>
public sealed record DeepSite(BuildingKey Key, ResourceType Deposit, ResourceField? Motherlode, int MapX, int MapZ,
    int MinX, int MinZ, int MaxX, int MaxZ, float UnitSeconds, float Distance)
{
    public Vector3 Center => new((MinX + MaxX + 1) / 2f, 0f, (MinZ + MaxZ + 1) / 2f);

    public string Name => Motherlode is ResourceField lode
        ? $"{MotherlodeDefs.For(lode.Motherlode!.Value).Name} motherlode"
        : $"worked-out {Names.Of(Deposit)}";
}

/// <summary>
/// The game hours each way of bringing in a deposit takes, which the bot weighs when a deep site the
/// network reaches stands against a live field beyond it.
/// </summary>
public static class DeepEstimate
{
    /// <summary>A deep building beside a site: the research still to do, then one unit at a time.</summary>
    public static double DeepHours(float need, float unitSeconds, double researchHours)
    {
        return researchHours + need * unitSeconds / 3600.0;
    }

    /// <summary>
    /// A live field beyond the network: an Outpost's setup, then the fields within its coverage worked
    /// one extractor each, at most 4.
    /// </summary>
    public static double FieldHours(float need, float unitSeconds, int fields, double setupHours)
    {
        return setupHours + need * unitSeconds / Math.Clamp(fields, 1, 4) / 3600.0;
    }
}

/// <summary>Deep levels: when the bot builds one beside a site, and which yield a motherlode's gives (the Bots blueprint, "Deep sites").</summary>
public sealed partial class PlannerBot
{
    /// <summary>When the player began looking for a deposit with no live field known, cleared once one is.</summary>
    private readonly Dictionary<ResourceType, double> _noFieldSince = new();

    /// <summary>Sites a deep level found no spot beside, by map cell, and until when they are left alone.</summary>
    private readonly Dictionary<(int X, int Z), double> _deepNoSpotUntil = new();

    /// <summary>A deep building on a motherlode: the yield it was placed for (null once set) and when its yield last changed.</summary>
    private readonly Dictionary<int, (ResourceType? PlacedFor, double Since)> _deepOutputs = new();

    /// <summary>The deposits a deep building was first placed for, so a milestone records each once.</summary>
    private readonly HashSet<ResourceType> _deepMilestones = new();

    /// <summary>The deep level that works a deposit's worked-out cells, or null.</summary>
    private static BuildingKey? DeepLevelFor(ResourceType deposit)
    {
        if (!Makers.IsDeposit(deposit))
        {
            return null;
        }
        BuildingType family = Makers.ExtractorFor(deposit).Type;
        return DeepLevelOf(family) is BuildingKey key && key.Def.DeepSites.Contains(deposit) ? key : null;
    }

    private static BuildingKey? DeepLevelOf(BuildingType family)
    {
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            if (type == family && BuildingDefs.For(type, level).IsDeep)
            {
                return new BuildingKey(type, level);
            }
        }
        return null;
    }

    /// <summary>Whether the player has reached the tier a deep level needs (its research may still be to do).</summary>
    private bool DeepReachable(BuildingKey key)
    {
        return Sim.UnlockedTier >= key.Def.Tier;
    }

    /// <summary>Every seen site of a deposit whose deep level the player has reached, nearest the HQ first.</summary>
    private List<DeepSite> DeepSites(ResourceType deposit)
    {
        var sites = new List<DeepSite>();
        foreach ((float distance, ResourceField field) in Known.Motherlodes)
        {
            MotherlodeDef def = MotherlodeDefs.For(field.Motherlode!.Value);
            if (!def.HasYield(deposit) || DeepLevelOf(def.WorkedBy) is not BuildingKey key || !DeepReachable(key))
            {
                continue;
            }
            int size = field.Size * Simulation.FineCellsPerMapCell;
            int minX = field.MapX * Simulation.FineCellsPerMapCell;
            int minZ = field.MapZ * Simulation.FineCellsPerMapCell;
            sites.Add(new DeepSite(key, deposit, field, field.MapX, field.MapZ, minX, minZ,
                minX + size - 1, minZ + size - 1, def.UnitSeconds(deposit), distance));
        }
        if (DeepLevelFor(deposit) is BuildingKey worked && DeepReachable(worked))
        {
            foreach ((float distance, int x, int z) in Known.WorkedOut(deposit))
            {
                int minX = x * Simulation.FineCellsPerMapCell;
                int minZ = z * Simulation.FineCellsPerMapCell;
                sites.Add(new DeepSite(worked, deposit, null, x, z, minX, minZ, minX + Simulation.FineCellsPerMapCell - 1,
                    minZ + Simulation.FineCellsPerMapCell - 1, worked.Def.ProduceSeconds, distance));
            }
        }
        return sites
            .Where(site => !_deepNoSpotUntil.TryGetValue((site.MapX, site.MapZ), out double until) || _context.Time >= until)
            .OrderBy(site => site.Distance)
            .ThenBy(site => site.MapX)
            .ThenBy(site => site.MapZ)
            .ToList();
    }

    /// <summary>
    /// What the plan still has to gather of a deposit, estimated: its share of the bill for the steps
    /// not yet done, plus the goal bill not yet in storage, less what is in storage now; never less
    /// than what is wanted now and not yet in storage.
    /// </summary>
    private float RemainingNeed(ResourceType type)
    {
        float shortNow = Math.Max(0f, WantOf(type) - Stock(type));
        BomRaw? raw = _plan.Bom.Raw.FirstOrDefault(r => r.Resource == type);
        if (raw is null || _done.Length == 0)
        {
            return shortNow;
        }
        double stepsLeft = _done.Count(d => !d) / (double)_done.Length;
        double left = raw.Goal + (raw.Buildings + raw.Research + raw.Fuel) * stepsLeft - Stock(type);
        return Math.Max(shortNow, (float)Math.Max(0, left));
    }

    /// <summary>Game hours a deep building beside a site takes to bring in a need: the research still to do, then a unit at a time.</summary>
    private double DeepHours(DeepSite site, float need)
    {
        double research = !Sim.IsUnlocked(site.Key.Type, site.Key.Level) && ResearchDefs.UnlockingLevel(site.Key.Type, site.Key.Level) is ResearchProject project
            ? ResearchDefs.For(project).Work / 3600.0
            : 0.0;
        return DeepEstimate.DeepHours(need, site.UnitSeconds, research);
    }

    /// <summary>
    /// Game hours reaching a live field beyond the network takes to bring in a need: an Outpost's
    /// setup, then the fields within its coverage of the field worked one extractor each (at most 4)
    /// at the best extractor level unlocked.
    /// </summary>
    private double FieldHours(ResourceType type, ResourceField field, float need)
    {
        float covers = BuildingDefs.For(BuildingType.Outpost, 1).CoverageRadius;
        int fields = Known.Fields(type).Count(f => f.Field.Workable && f.Field.Center.DistanceTo(field.Center) <= covers);
        BuildingKey extractor = Makers.ExtractorFor(type);
        float unitSeconds = BuildingDefs.AllLevels()
            .Where(pair => pair.Type == extractor.Type && Sim.IsUnlocked(pair.Type, pair.Level))
            .Select(pair => BuildingDefs.For(pair.Type, pair.Level))
            .DefaultIfEmpty(extractor.Def)
            .Min(def => def.UnitSeconds(type) / def.Speed);
        return DeepEstimate.FieldHours(need, unitSeconds, fields, Settings.OutpostSetupHours);
    }

    /// <summary>
    /// A deep site the network reaches that brings in what the plan still needs of a deposit no
    /// later than reaching the live field beyond the network would (the field, when one is known),
    /// or null. With no live field known, exploring comes first (<see cref="MustDeep"/>).
    /// </summary>
    private DeepSite? PaysDeep(ResourceType type, ResourceField? beyond)
    {
        if (beyond is null)
        {
            return null;
        }
        float need = RemainingNeed(type);
        if (need <= 0f)
        {
            return null;
        }
        DeepSite? best = null;
        double bestHours = FieldHours(type, beyond, need);
        foreach (DeepSite site in DeepSites(type))
        {
            if (!InNetworkReach(site.Center))
            {
                continue;
            }
            double hours = DeepHours(site, need);
            if (hours <= bestHours)
            {
                best = site;
                bestHours = hours;
            }
        }
        return best;
    }

    /// <summary>
    /// With no live field of a deposit known for as long as the player explores before falling back
    /// (or no frontier left to explore), a known deep site of it: one the network reaches first, then
    /// the nearest. Builds beside it and returns true; false when there is none.
    /// </summary>
    private bool MustDeep(ResourceType type, bool noFrontier)
    {
        if (!_noFieldSince.TryGetValue(type, out double since))
        {
            return false;
        }
        if (!noFrontier && _context.Time - since < Settings.FallbackSearchMinutes * 60)
        {
            return false;
        }
        List<DeepSite> sites = DeepSites(type);
        if (sites.Count == 0)
        {
            return false;
        }
        DeepSite site = sites.FirstOrDefault(s => InNetworkReach(s.Center)) ?? sites[0];
        BuildDeep(site, "must");
        return true;
    }

    /// <summary>Notes whether a live field of a deposit is known, for <see cref="MustDeep"/>.</summary>
    private void NoteFieldKnown(ResourceType type, bool known)
    {
        if (known)
        {
            _noFieldSince.Remove(type);
        }
        else
        {
            _noFieldSince.TryAdd(type, _context.Time);
        }
    }

    /// <summary>
    /// Places the site's deep level beside it: footprint touching or bordering the site, with no
    /// live field of its family in its work radius (it would work that field instead).
    /// </summary>
    private BuildResult BuildDeep(DeepSite site, string reason)
    {
        BuildingKey key = site.Key;
        BuildingDef def = key.Def;
        bool Accept(Spot spot, Vector3 center)
        {
            (int x, int z, int width, int depth) = Footprint(def, spot);
            bool borders = x - 1 <= site.MaxX && x + width >= site.MinX && z - 1 <= site.MaxZ && z + depth >= site.MinZ;
            return borders && Sim.FieldsInRange(center, Sim.WorkRadius(def), def.Works).Count == 0;
        }
        float radius = (site.MaxX - site.MinX + 1) / 2f + Math.Max(def.Width, def.Depth) + 2f;
        var request = new PlaceRequest(site.Center, radius, Accept, Field: site.Motherlode, BesideCell: site.Motherlode is null ? (site.MapX, site.MapZ) : null);
        int before = Sim.Buildings.Count == 0 ? 0 : Sim.Buildings.Max(b => b.Id);
        // Whether this build reaches out, not one earlier in the think (a Mine for Coal beyond the network).
        bool wasReachingOut = _reachingOut;
        _reachingOut = false;
        BuildResult result = BuildAt(key, request, $"works {Names.Of(site.Deposit)} from the {site.Name} ({reason})");
        bool reachingOut = _reachingOut;
        _reachingOut |= wasReachingOut;
        if (result == BuildResult.Blocked && !reachingOut)
        {
            if (SwitchStanding(site))
            {
                return BuildResult.Waiting;
            }
            _deepNoSpotUntil[(site.MapX, site.MapZ)] = _context.Time + NoSpotSeconds;
        }
        if (result != BuildResult.Placed)
        {
            return result;
        }
        if (Sim.Buildings.Where(b => b.Id > before && b.Type == key.Type && b.Level == key.Level).OrderBy(b => b.Id).LastOrDefault() is Building placed)
        {
            _deepOutputs[placed.Id] = (site.Motherlode is not null ? site.Deposit : null, _context.Time);
        }
        _worked = null;
        if (_deepMilestones.Add(site.Deposit))
        {
            _context.Recorder.Milestone($"{Names.Of(site.Deposit)} from the {site.Name}", reason);
        }
        return result;
    }

    /// <summary>
    /// With no room for another deep building at a motherlode, one that stands there yields the
    /// site's deposit instead, unless what it yields now is wanted and short too. True when one was
    /// switched, or yields the deposit already.
    /// </summary>
    private bool SwitchStanding(DeepSite site)
    {
        if (site.Motherlode is not ResourceField motherlode)
        {
            return false;
        }
        List<Building> standing = Sim.Buildings
            .Where(b => b.Def.IsDeep && b.Built && Sim.DeepSiteAround(b) is (ResourceField lode, _) && lode.Id == motherlode.Id)
            .OrderBy(b => b.Id)
            .ToList();
        if (standing.Any(b => Sim.OutputOf(b) == site.Deposit))
        {
            return true;
        }
        foreach (Building building in standing)
        {
            if (Sim.OutputOf(building) is ResourceType current && WantOf(current) > Stock(current) + 0.01f)
            {
                continue;
            }
            int id = building.Id;
            if (_context.Act("set output", $"{building.Def.Name} #{id} to {Names.Of(site.Deposit)}", () => Sim.SetOutputChoice(id, site.Deposit), building.Def.Name))
            {
                _deepOutputs[id] = (null, _context.Time);
                _worked = null;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Each deep building on a motherlode yields the deposit it was placed for, then the yield the
    /// plan still needs most (not Plenty), switching at most once per
    /// <see cref="BotSettings.DeepSwitchMinutes"/>.
    /// </summary>
    private void ManageDeepOutputs()
    {
        foreach (Building building in Sim.Buildings.Where(b => b.Def.IsDeep && b.Built).OrderBy(b => b.Id).ToList())
        {
            if (Sim.DeepSiteAround(building) is not (ResourceField motherlode, _))
            {
                continue;
            }
            if (!_deepOutputs.TryGetValue(building.Id, out (ResourceType? PlacedFor, double Since) state))
            {
                state = (null, _context.Time);
                _deepOutputs[building.Id] = state;
            }
            ResourceType? current = Sim.OutputOf(building);
            ResourceType target;
            if (state.PlacedFor is ResourceType placedFor)
            {
                // The yield it was placed for is no switch: the hour runs from placing.
                target = placedFor;
            }
            else if (_context.Time - state.Since < Settings.DeepSwitchMinutes * 60 || MostNeededYield(motherlode) is not ResourceType needed)
            {
                continue;
            }
            else
            {
                target = needed;
            }
            if (target != current)
            {
                int id = building.Id;
                if (!_context.Act("set output", $"{building.Def.Name} #{id} to {Names.Of(target)}", () => Sim.SetOutputChoice(id, target), building.Def.Name))
                {
                    return;
                }
                _worked = null;
            }
            if (state.PlacedFor is not null)
            {
                _deepOutputs[building.Id] = (null, state.Since);
            }
            else if (target != current)
            {
                _deepOutputs[building.Id] = (null, _context.Time);
            }
        }
        foreach (int gone in _deepOutputs.Keys.Where(id => Sim.BuildingById(id) is null).ToList())
        {
            _deepOutputs.Remove(gone);
        }
    }

    /// <summary>The yield of a motherlode the plan still needs most, not Plenty, or null when it needs none.</summary>
    private ResourceType? MostNeededYield(ResourceField motherlode)
    {
        return MotherlodeDefs.For(motherlode.Motherlode!.Value).Yields
            .Select(y => y.Type)
            .Where(type => !IsPlenty(type))
            .Select(type => (Type: type, Need: RemainingNeed(type)))
            .Where(pair => pair.Need > 0f)
            .OrderByDescending(pair => pair.Need)
            .Select(pair => (ResourceType?)pair.Type)
            .FirstOrDefault();
    }

    /// <summary>
    /// An extractor whose fields ran out, bordering a worked-out cell of a deposit the plan still
    /// needs, with no unworked live field of it the network reaches: upgraded a level toward its
    /// deep level instead of demolished. True while it is (being) upgraded.
    /// </summary>
    private bool UpgradeTowardDeep(Building building)
    {
        if (DeepLevelOf(building.Type) is not BuildingKey deep || building.Level >= deep.Level || !DeepReachable(deep))
        {
            return false;
        }
        int x0 = building.AnchorX - 1;
        int z0 = building.AnchorZ - 1;
        int x1 = building.AnchorX + building.Width;
        int z1 = building.AnchorZ + building.Depth;
        ResourceType? deposit = null;
        for (int mz = Simulation.MapCellOf(z0); mz <= Simulation.MapCellOf(z1) && deposit is null; mz++)
        {
            for (int mx = Simulation.MapCellOf(x0); mx <= Simulation.MapCellOf(x1); mx++)
            {
                if (Sim.WorkedOut.TryGetValue((mx, mz), out ResourceType held) && deep.Def.DeepSites.Contains(held)
                    && RemainingNeed(held) > 0f && !Known.Fields(held).Any(f => f.Field.Workable && Sim.ExtractorsWorking(f.Field).Count == 0 && InNetworkReach(f.Field)))
                {
                    deposit = held;
                    break;
                }
            }
        }
        if (deposit is not ResourceType kept)
        {
            return false;
        }
        var next = new BuildingKey(building.Type, building.Level + 1);
        BuildResult result = BuildAt(next, new PlaceRequest(building.Position, 0f, Upgrade: building), $"keeps working worked-out {Names.Of(kept)}");
        if (result == BuildResult.Placed && next.Level == deep.Level && _deepMilestones.Add(kept))
        {
            _context.Recorder.Milestone($"{Names.Of(kept)} from the worked-out {Names.Of(kept)}", "upgraded");
        }
        return result != BuildResult.Blocked;
    }
}
