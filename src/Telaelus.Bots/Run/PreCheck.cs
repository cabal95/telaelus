using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Run;

/// <summary>
/// One raw resource in a pre-check: what the goal needs, what is in reach, and from how many fields;
/// <see cref="Unlimited"/> when a deep level the goal reaches works it without end (a motherlode in
/// reach, or the worked-out cells its fields leave).
/// </summary>
public sealed record PreCheckLine(string Resource, double Needed, double InReach, int Fields, double? Nearest, bool Unlimited = false)
{
    public bool Short => !Unlimited && Needed > InReach + 1e-6;

    /// <summary>In reach divided by needed (1 or more is enough; the largest double when unlimited).</summary>
    public double Ratio => Unlimited ? double.MaxValue : Needed <= 0 ? double.PositiveInfinity : InReach / Needed;
}

/// <summary>A pre-check's verdict: whether the goal can be met, the reason if not, the inputs it judged, and every needed resource.</summary>
public sealed record PreCheckResult(bool Winnable, string? Blocker, IReadOnlyList<string> Preferences, int Reach, IReadOnlyList<PreCheckLine> Lines)
{
    /// <summary>The line with the least in reach for what is needed.</summary>
    public PreCheckLine? Tightest => Lines.Where(l => l.Needed > 0).OrderBy(l => l.Ratio).FirstOrDefault();
}

/// <summary>
/// Whether a goal can be met from the fields the bot could ever reach: for every raw resource the
/// bill of materials needs, the fields within the explore radius (plus the sight margin) of the HQ
/// must hold enough. A short resource the bot's fallback can switch away from is judged with the
/// switch. Once the goal reaches Tier 3 and a deep level's research can be paid from fields alone,
/// what that deep level works without end counts as unlimited. Reads its own copy of the world, so
/// the run it guards plays as if unchecked. See the Bots blueprint.
/// </summary>
public static class PreCheck
{
    /// <summary>How far past the last frontier cell the explorer walks to it still reveals, in map cells.</summary>
    public static readonly int SightMargin = (int)Math.Ceiling(Simulation.SightRadius / Simulation.FineCellsPerMapCell) + 1;

    public static PreCheckResult Of(Goal goal, Func<Simulation> world, int exploreRadius, InputPreferences preferences)
    {
        Simulation sim = world();
        Building hq = sim.Buildings.First(b => b.Def.Storage == StorageRole.Hq);
        (int fx, int fz) = Simulation.CellAt(hq.Position.X, hq.Position.Z);
        int hx = Simulation.MapCellOf(fx);
        int hz = Simulation.MapCellOf(fz);
        int reach = exploreRadius + SightMargin;
        sim.GenerateChunksWithin(hx, hz, reach);

        var available = new Dictionary<ResourceType, double>();
        var fields = new Dictionary<ResourceType, int>();
        var nearest = new Dictionary<ResourceType, double>();
        foreach (ResourceField field in sim.Fields)
        {
            if (!field.Workable)
            {
                continue;
            }
            double distance = Distance(field, hx, hz);
            if (distance > reach)
            {
                continue;
            }
            available[field.Type] = available.GetValueOrDefault(field.Type) + field.Amount;
            fields[field.Type] = fields.GetValueOrDefault(field.Type) + 1;
            nearest[field.Type] = Math.Min(nearest.GetValueOrDefault(field.Type, double.MaxValue), distance);
        }
        foreach ((ResourceType type, float amount) in sim.Stockpile)
        {
            available[type] = available.GetValueOrDefault(type) + amount;
        }

        BillOfMaterials bom = BillOfMaterials.For(goal, preferences);
        HashSet<ResourceType> unlimited = Unlimited(sim, bom, preferences, available, fields, hx, hz, reach);
        var order = bom.Raw.Select(r => r.Resource).ToList();
        Dictionary<ResourceType, double> need = Needs(bom);
        string? blocker = null;
        while (true)
        {
            ResourceType? shortOf = order.Cast<ResourceType?>()
                .FirstOrDefault(r => !unlimited.Contains(r!.Value) && need.GetValueOrDefault(r.Value) > available.GetValueOrDefault(r.Value) + 1e-6);
            if (shortOf is not ResourceType blocked)
            {
                break;
            }
            InputPreferences current = preferences;
            if (Fallback.Instead(blocked, current, sim, CanSource) is ResourceType instead)
            {
                preferences = preferences.With(instead);
            }
            // Making a deposit waits for its maker's tier, which may need some of the deposit first:
            // then only a deposit with some in reach can switch.
            else if (Makers.HasMaker(blocked) && (available.GetValueOrDefault(blocked) > 0 || !TierNeeds(Makers.MakerOf(blocked).Building.Def.Tier, blocked, current))
                && Fallback.MakeInstead(blocked, current, _ => true, CanSource))
            {
                preferences = preferences.Making(blocked);
            }
            else
            {
                blocker = Blocker(blocked);
                break;
            }
            // The bot switches once the blocked resource's fields run out, so the playthrough is
            // the old bill as far as those fields go and the new one for the rest.
            double done = Math.Clamp(available.GetValueOrDefault(blocked) / need[blocked], 0, 1);
            BillOfMaterials next = BillOfMaterials.For(goal, preferences);
            Dictionary<ResourceType, double> nextNeed = Needs(next);
            foreach (ResourceType type in need.Keys.Union(nextNeed.Keys).ToList())
            {
                need[type] = done * need.GetValueOrDefault(type) + (1 - done) * nextNeed.GetValueOrDefault(type);
            }
            order.AddRange(next.Raw.Select(r => r.Resource).Where(r => !order.Contains(r)));

            bool CanSource(ResourceType type) => Sourceable(type, current, available, unlimited);
        }

        var lines = order
            .Where(r => need.GetValueOrDefault(r) > 1e-6)
            .Select(r => new PreCheckLine(Names.Of(r), Math.Ceiling(Math.Round(need[r], 3)), Math.Floor(available.GetValueOrDefault(r)),
                fields.GetValueOrDefault(r), nearest.TryGetValue(r, out double d) ? Math.Round(d, 1) : null, unlimited.Contains(r)))
            .ToList();
        return new PreCheckResult(blocker is null, blocker, preferences.Names().ToList(), reach, lines);

        string Blocker(ResourceType type)
        {
            double needed = Math.Ceiling(Math.Round(need[type], 3));
            int count = fields.GetValueOrDefault(type);
            if (count == 0)
            {
                return $"{Names.Of(type)}: need {needed:0}, none within {reach} map cells";
            }
            string plural = count == 1 ? "field" : "fields";
            return $"{Names.Of(type)}: need {needed:0}, {Math.Floor(available.GetValueOrDefault(type)):0} in reach"
                + $" ({count} {plural}, nearest {nearest[type]:0} map cells)";
        }
    }

    /// <summary>Each raw resource's total in a bill.</summary>
    private static Dictionary<ResourceType, double> Needs(BillOfMaterials bom)
    {
        return bom.Raw.ToDictionary(r => r.Resource, r => r.Total);
    }

    /// <summary>
    /// The deposits a deep level works without end, once the goal reaches its tier and its research
    /// (with that tier) can be paid from what is in reach: each yield of a motherlode in reach, and
    /// each deposit with a field in reach whose worked-out cells it works.
    /// </summary>
    private static HashSet<ResourceType> Unlimited(Simulation sim, BillOfMaterials bom, InputPreferences preferences,
        IReadOnlyDictionary<ResourceType, double> available, IReadOnlyDictionary<ResourceType, int> fields, int hx, int hz, int reach)
    {
        var unlimited = new HashSet<ResourceType>();
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            BuildingDef def = BuildingDefs.For(type, level);
            if (!def.IsDeep || !bom.Buildings.Any(b => b.Tier >= def.Tier) && !bom.Projects.Any(p => p.Tier >= def.Tier))
            {
                continue;
            }
            BillOfMaterials reaching = BillOfMaterials.For(Goal.Parse($"building:{type}:{level}"), preferences);
            List<ResourceType> made = reaching.Raw.Select(r => r.Resource).Where(r => Short(reaching, r) && Makers.HasMaker(r)).ToList();
            if (made.Count > 0)
            {
                // A deposit with too little in reach can be made instead (Sand, from Stone).
                reaching = BillOfMaterials.For(Goal.Parse($"building:{type}:{level}"), made.Aggregate(preferences, (p, r) => p.Making(r)));
            }
            if (reaching.Raw.Any(r => Short(reaching, r.Resource)))
            {
                continue;
            }
            foreach (ResourceField field in sim.Fields)
            {
                if (field.Motherlode is MotherlodeType kind && MotherlodeDefs.For(kind).WorkedBy == type && Distance(field, hx, hz) <= reach)
                {
                    unlimited.UnionWith(MotherlodeDefs.For(kind).Yields.Select(y => y.Type));
                }
            }
            unlimited.UnionWith(def.DeepSites.Where(deposit => fields.GetValueOrDefault(deposit) > 0));
        }
        return unlimited;

        bool Short(BillOfMaterials bill, ResourceType type)
        {
            return bill.Raw.Any(r => r.Resource == type && r.Total > available.GetValueOrDefault(type) + 1e-6);
        }
    }

    /// <summary>Whether an option can be sourced from what is in reach: a deposit with any (or unlimited), or a made item whose chosen raw inputs can.</summary>
    private static bool Sourceable(ResourceType type, InputPreferences preferences, IReadOnlyDictionary<ResourceType, double> available,
        IReadOnlySet<ResourceType> unlimited)
    {
        if (preferences.Extracts(type))
        {
            return unlimited.Contains(type) || available.GetValueOrDefault(type) > 0;
        }
        Maker maker = Makers.MakerOf(type);
        for (int i = 0; i < maker.Recipe.Inputs.Count; i++)
        {
            ResourceType input = preferences.Choose(maker.Recipe.OptionsFor(i));
            if (input == type || !Sourceable(input, preferences, available, unlimited))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Straight-line map cells from the HQ's map cell to the nearest cell of a field.</summary>
    private static double Distance(ResourceField field, int hx, int hz)
    {
        int dx = Math.Max(0, Math.Max(field.MapX - hx, hx - (field.MapX + field.Size - 1)));
        int dz = Math.Max(0, Math.Max(field.MapZ - hz, hz - (field.MapZ + field.Size - 1)));
        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Whether reaching a tier takes some of a deposit (Steel Works takes Glass, from Sand); tier 1 takes nothing.</summary>
    private static bool TierNeeds(int tier, ResourceType deposit, InputPreferences preferences)
    {
        return tier > 1 && BillOfMaterials.For(Goal.Parse($"tier:{tier}"), preferences).Raw.Any(r => r.Resource == deposit);
    }
}
