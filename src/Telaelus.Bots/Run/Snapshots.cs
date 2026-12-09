using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Telaelus.Bots.Bot;
using Telaelus.Sim;

namespace Telaelus.Bots.Run;

/// <summary>A building type's counts on one network: switched on, switched off, still building, and its idle reasons.</summary>
public sealed class BuildingCounts
{
    public int On { get; set; }

    public int Off { get; set; }

    public int Unbuilt { get; set; }

    public SortedDictionary<string, int> Idle { get; } = new(StringComparer.Ordinal);
}

/// <summary>A burner type's fires at a snapshot: how many burn each fuel, how many are out, and the seconds left in all their fires.</summary>
public sealed class FuelCounts
{
    public SortedDictionary<string, int> Burning { get; } = new(StringComparer.Ordinal);

    public int Out { get; set; }

    public double Seconds { get; set; }
}

/// <summary>One capacity type at a snapshot: the sim's reading, and every built provider's and consumer's full rate, on or off.</summary>
public sealed record CapacitySnapshot(double Supply, double Draw, double MaxSupply, double MaxDraw, string State);

/// <summary>The run's state at one moment; see "Bot runs" in docs/blueprints/bots.md for each field.</summary>
public sealed record Snapshot(
    double T,
    int Tier,
    int Progress,
    int Steps,
    string? Blocker,
    string? Task,
    string? Research,
    IReadOnlyList<string> Researched,
    double[] Player,
    int Explored,
    int Chunks,
    SortedDictionary<string, SortedDictionary<string, double[]>> Fields,
    SortedDictionary<string, double[]> Known,
    SortedDictionary<string, SortedDictionary<string, int>> Depleted,
    SortedDictionary<string, SortedDictionary<string, BuildingCounts>> Networks,
    SortedDictionary<string, CapacitySnapshot> Capacity,
    SortedDictionary<string, FuelCounts> Fuel,
    SortedDictionary<string, double> Stock,
    double[] Cargo,
    int Trucks,
    SortedDictionary<string, double> Gathered,
    SortedDictionary<string, double> Made,
    SortedDictionary<string, double> Burned,
    SortedDictionary<string, int> Commands,
    SortedDictionary<string, int> Refused,
    SortedDictionary<string, int[]> CapacityEvents);

/// <summary>
/// Takes a run's snapshots. It remembers every field it has seen, so a field gone at a later
/// snapshot (worked out) counts as depleted where it lay, and the recorder's running counts, so
/// commands and capacity events are reported since the last snapshot.
/// </summary>
public sealed class SnapshotTaker
{
    public const double EverySeconds = 900;

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new JsonStringEnumConverter()
        }
    };

    /// <summary>Per deposit, the largest work radius of any extractor level that works it.</summary>
    private static readonly Dictionary<ResourceType, float> WorkReach = BuildingDefs.AllLevels()
        .Select(key => BuildingDefs.For(key.Type, key.Level))
        .SelectMany(def => def.Works.Select(type => (Type: type, def.WorkRadius)))
        .GroupBy(pair => pair.Type)
        .ToDictionary(group => group.Key, group => group.Max(pair => pair.WorkRadius));

    private static readonly float LargestHubCoverage = Enumerable.Range(1, BuildingDefs.Levels(BuildingType.SmallHub))
        .Max(level => BuildingDefs.For(BuildingType.SmallHub, level).CoverageRadius);

    private readonly List<Snapshot> _snapshots = new();
    private readonly Dictionary<int, ResourceField> _seen = new();
    private readonly List<ResourceField> _depleted = new();
    private Dictionary<string, int> _lastCommands = new();
    private Dictionary<string, int> _lastRefused = new();
    private readonly Dictionary<CapacityType, int[]> _lastCapacity = new();

    public IReadOnlyList<Snapshot> Snapshots => _snapshots;

    /// <summary>Game seconds of the last snapshot, or null before the first.</summary>
    public double? LastTaken => _snapshots.Count == 0 ? null : _snapshots[^1].T;

    public void Take(Simulation sim, PlannerBot? bot, RunRecorder recorder, double now)
    {
        Building? hq = sim.Buildings.FirstOrDefault(b => b.Type == BuildingType.Hq);
        List<Building> outposts = sim.Buildings.Where(b => b.Def.IsAnchor && b.Type != BuildingType.Hq && b.Built).ToList();
        List<Building> covering = sim.Buildings.Where(b => b.Built && b.Online && b.Def.CoverageRadius > 0f).ToList();
        List<Building> extractors = sim.Buildings.Where(b => b.Built && b.Def.IsExtractor).ToList();

        var live = new HashSet<int>();
        foreach (ResourceField field in sim.Fields)
        {
            live.Add(field.Id);
            _seen.TryAdd(field.Id, field);
        }
        foreach ((int id, ResourceField field) in _seen.Where(pair => !live.Contains(pair.Key)).ToList())
        {
            _seen.Remove(id);
            // A Forester's plot is its own: it regrows rather than running out.
            if (field.Owner is null)
            {
                _depleted.Add(field);
            }
        }

        var fields = new SortedDictionary<string, SortedDictionary<string, double[]>>(StringComparer.Ordinal);
        foreach (ResourceField field in sim.Fields)
        {
            foreach (string region in RegionsOf(field, hq, outposts))
            {
                AddField(fields, region, field);
            }
            float reach = WorkReach.GetValueOrDefault(field.Type);
            if (covering.Any(b => Simulation.DistanceToField(b.Position, field) <= b.Def.CoverageRadius + reach))
            {
                AddField(fields, "inRange", field);
            }
            if (extractors.Any(b => b.Def.Works.Contains(field.Type) && Simulation.DistanceToField(b.Position, field) <= b.Def.WorkRadius))
            {
                AddField(fields, "worked", field);
            }
        }

        var depleted = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
        foreach (ResourceField field in _depleted)
        {
            foreach (string region in RegionsOf(field, hq, outposts).Append("all"))
            {
                SortedDictionary<string, int> counts = Ensure(depleted, region);
                string name = Names.Of(field.Type);
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }

        Record(sim, bot, recorder, now, hq, fields, depleted);
    }

    private void Record(Simulation sim, PlannerBot? bot, RunRecorder recorder, double now, Building? hq,
        SortedDictionary<string, SortedDictionary<string, double[]>> fields,
        SortedDictionary<string, SortedDictionary<string, int>> depleted)
    {
        var networks = new SortedDictionary<string, SortedDictionary<string, BuildingCounts>>(StringComparer.Ordinal);
        foreach (Building building in sim.Buildings)
        {
            Building? anchor = building.Def.IsAnchor ? building : building.Anchor;
            SortedDictionary<string, BuildingCounts> network = Ensure(networks, anchor is null ? "offline" : $"{anchor.Def.Name} #{anchor.Id}");
            if (!network.TryGetValue(building.Def.Name, out BuildingCounts? counts))
            {
                counts = new BuildingCounts();
                network[building.Def.Name] = counts;
            }
            if (!building.Built)
            {
                counts.Unbuilt++;
                continue;
            }
            if (building.Enabled)
            {
                counts.On++;
            }
            else
            {
                counts.Off++;
            }
            BuildingStatus status = sim.BuildingStatusOf(building);
            if (status.State == BuildingState.Idle && status.IdleReason is string reason)
            {
                counts.Idle[reason] = counts.Idle.GetValueOrDefault(reason) + 1;
            }
        }

        var capacity = new SortedDictionary<string, CapacitySnapshot>(StringComparer.Ordinal);
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            CapacityReading reading = sim.Capacity(type);
            List<Building> built = sim.Buildings.Where(b => b.Built).ToList();
            capacity[type.ToString()] = new CapacitySnapshot(
                Round(reading.Supply),
                Round(reading.Demand),
                Round(built.Sum(b => b.Def.Supply(type))),
                Round(built.Sum(b => b.Def.Draw(type))),
                reading.State.ToString());
        }

        var fuel = new SortedDictionary<string, FuelCounts>(StringComparer.Ordinal);
        foreach (Building burner in sim.Buildings.Where(b => b.Built && b.Def.BurnsFuel))
        {
            if (!fuel.TryGetValue(burner.Def.Name, out FuelCounts? fires))
            {
                fires = new FuelCounts();
                fuel[burner.Def.Name] = fires;
            }
            if (burner.Burning is ResourceType burning && burner.BurnLeft > 0f)
            {
                string name = Names.Of(burning);
                fires.Burning[name] = fires.Burning.GetValueOrDefault(name) + 1;
                fires.Seconds = Round(fires.Seconds + burner.BurnLeft);
            }
            else
            {
                fires.Out++;
            }
        }

        var known = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
        if (bot is not null)
        {
            foreach (ResourceType type in Enum.GetValues<ResourceType>().Where(type => ResourceDefs.For(type).HasFields))
            {
                List<ResourceField> seen = bot.KnownFields(type).Select(pair => pair.Field).Where(field => field.Amount > 0f).ToList();
                if (seen.Count > 0)
                {
                    known[Names.Of(type)] = new[]
                    {
                        seen.Count,
                        Round(seen.Sum(field => field.Amount))
                    };
                }
            }
        }

        var capacityEvents = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        foreach ((CapacityType type, int[] counts) in recorder.CapacityCounts)
        {
            int[] last = _lastCapacity.GetValueOrDefault(type) ?? new int[counts.Length];
            int[] since = counts.Select((count, i) => count - last[i]).ToArray();
            if (since.Any(count => count != 0))
            {
                capacityEvents[type.ToString()] = since;
            }
            _lastCapacity[type] = counts.ToArray();
        }

        string? research = sim.ActiveResearch is ResearchProject project
            ? $"{ResearchDefs.For(project).Name} {Round(sim.ResearchProgress(project))}s"
            : null;
        Vector3 player = sim.Player.Position;
        _snapshots.Add(new Snapshot(
            Math.Round(now),
            sim.UnlockedTier,
            bot?.Progress ?? 0,
            bot?.PlanSteps ?? 0,
            bot?.Blocker,
            bot?.Task,
            research,
            ResearchDefs.All.Where(sim.IsResearched).Select(p => ResearchDefs.For(p).Name).ToList(),
            new[]
            {
                Round(player.X),
                Round(player.Z),
                hq is null ? 0 : Round(player.DistanceTo(hq.Position))
            },
            sim.ExploredCount,
            sim.ChunkCount,
            fields,
            known,
            depleted,
            networks,
            capacity,
            fuel,
            Amounts(sim.Stockpile),
            new[]
            {
                Round(sim.CargoUsed),
                Round(sim.CargoPool)
            },
            sim.Trucks.Count,
            Amounts(sim.Gathered),
            Amounts(sim.Made),
            Amounts(sim.Burned),
            Since(recorder.Commands, ref _lastCommands),
            Since(recorder.Refused, ref _lastRefused),
            capacityEvents));
    }

    /// <summary>The potential regions a field lies in: within the HQ's coverage, what hubs at the HQ could reach, and what hubs at an Outpost could reach.</summary>
    private static IEnumerable<string> RegionsOf(ResourceField field, Building? hq, List<Building> outposts)
    {
        float reach = WorkReach.GetValueOrDefault(field.Type);
        if (hq is not null)
        {
            float distance = Simulation.DistanceToField(hq.Position, field);
            if (distance <= hq.Def.CoverageRadius + reach)
            {
                yield return "hq";
            }
            if (distance <= hq.Def.HubReach + LargestHubCoverage + reach)
            {
                yield return "hqHubs";
            }
        }
        if (outposts.Any(o => Simulation.DistanceToField(o.Position, field) <= o.Def.HubReach + LargestHubCoverage + reach))
        {
            yield return "outposts";
        }
    }

    private static void AddField(SortedDictionary<string, SortedDictionary<string, double[]>> fields, string region, ResourceField field)
    {
        SortedDictionary<string, double[]> types = Ensure(fields, region);
        string name = Names.Of(field.Type);
        if (!types.TryGetValue(name, out double[]? row))
        {
            row = new double[2];
            types[name] = row;
        }
        row[0]++;
        row[1] = Round(row[1] + field.Amount);
    }

    private static SortedDictionary<string, T> Ensure<T>(SortedDictionary<string, SortedDictionary<string, T>> map, string key)
    {
        if (!map.TryGetValue(key, out SortedDictionary<string, T>? inner))
        {
            inner = new SortedDictionary<string, T>(StringComparer.Ordinal);
            map[key] = inner;
        }
        return inner;
    }

    private static SortedDictionary<string, double> Amounts(IReadOnlyDictionary<ResourceType, float> amounts)
    {
        var named = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach ((ResourceType type, float amount) in amounts)
        {
            if (Math.Abs(amount) > 0.01f)
            {
                named[Names.Of(type)] = Round(amount);
            }
        }
        return named;
    }

    private static SortedDictionary<string, int> Since(IReadOnlyDictionary<string, int> totals, ref Dictionary<string, int> last)
    {
        var since = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach ((string kind, int count) in totals)
        {
            int delta = count - last.GetValueOrDefault(kind);
            if (delta != 0)
            {
                since[kind] = delta;
            }
        }
        last = totals.ToDictionary(pair => pair.Key, pair => pair.Value);
        return since;
    }

    private static double Round(double value)
    {
        return Math.Round(value, 1);
    }
}
