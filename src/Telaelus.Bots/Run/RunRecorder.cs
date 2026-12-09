using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Bot;
using Telaelus.Sim;

namespace Telaelus.Bots.Run;

/// <summary>
/// Gathers a run's metrics: what it samples from the sim every think (milestones, capacity states,
/// idle reasons, the player's activity) and what the bot reports (commands, shortfalls, sheds,
/// storage waits, fallbacks). <see cref="Build"/> turns them into a <see cref="RunReport"/>.
/// </summary>
public sealed class RunRecorder
{
    private const double TimelineEvery = 60;
    private const double ExploredEvery = 1800;

    private readonly bool _timeline;
    private readonly List<Milestone> _milestones = new();
    private readonly HashSet<string> _reached = new();
    private readonly Dictionary<CapacityType, double[]> _capacity = new();
    private readonly Dictionary<CapacityType, int[]> _capacityCounts = new();
    private readonly SortedDictionary<ResourceType, double[]> _storage = new();
    private readonly SortedDictionary<string, int> _storesBuilt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _idle = new();
    private readonly SortedDictionary<string, int> _commands = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _refused = new(StringComparer.Ordinal);
    private readonly List<string> _refusedDetails = new();
    private readonly List<TimelineSample> _samples = new();
    private double _walking;
    private double _harvesting;
    private double _collecting;
    private double _standing;
    private double _nextSample;
    private double _nextExplored;
    private readonly List<int[]> _cellsOverTime = new();
    private ulong _digest = 14695981039346656037UL;
    private int _commandCount;

    public RunRecorder(bool timeline)
    {
        _timeline = timeline;
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            // Brownout seconds, blackout seconds, switched-off building-seconds.
            _capacity[type] = new double[3];
            // Supply fell, demand rose, sheds, providers for a shortfall, providers for headroom.
            _capacityCounts[type] = new int[5];
        }
    }

    /// <summary>Game seconds now, set by the run before each think.</summary>
    public double Now { get; set; }

    /// <summary>Game seconds of the last milestone, for the stall check.</summary>
    public double LastMilestone { get; private set; }

    public IReadOnlyList<Milestone> Milestones => _milestones;

    /// <summary>Explored map cells every 30 game minutes, as [minutes, cells].</summary>
    public IReadOnlyList<int[]> CellsOverTime => _cellsOverTime;

    /// <summary>Game seconds the player spent walking to explore.</summary>
    public double ExploringSeconds { get; private set; }

    /// <summary>The bot's player spent this think walking to explore.</summary>
    public void Exploring(double seconds)
    {
        ExploringSeconds += seconds;
    }

    /// <summary>When set, every command is also written here as a line (for debugging one run).</summary>
    public List<string>? Log { get; set; }

    /// <summary>Buildings placed or upgraded so far.</summary>
    public int Builds { get; private set; }

    public void Command(string kind, string detail, bool ok)
    {
        _commandCount++;
        if (ok && kind is "place" or "upgrade")
        {
            Builds++;
        }
        Log?.Add($"{Planning.BomReport.Time(Now)} {kind} {detail}{(ok ? "" : " (refused)")}");
        _commands[kind] = _commands.GetValueOrDefault(kind) + 1;
        if (!ok)
        {
            _refused[kind] = _refused.GetValueOrDefault(kind) + 1;
            if (_refusedDetails.Count < 20)
            {
                _refusedDetails.Add($"{Planning.BomReport.Time(Now)} {kind} {detail}");
            }
        }
        foreach (char c in $"{Now:F0}|{kind}|{detail}|{ok};")
        {
            _digest = (_digest ^ c) * 1099511628211UL;
        }
    }

    /// <summary>Records a milestone the first time its name is reached.</summary>
    public void Milestone(string name, string? detail = null)
    {
        if (_reached.Add(name))
        {
            _milestones.Add(new Milestone(name, Math.Round(Now, 1), detail));
            LastMilestone = Now;
        }
    }

    public void Shortfall(CapacityType type, bool supplyFell)
    {
        _capacityCounts[type][supplyFell ? 0 : 1]++;
    }

    public void Shed(CapacityType type)
    {
        _capacityCounts[type][2]++;
    }

    public void ProviderBuilt(CapacityType type, bool forShortfall)
    {
        _capacityCounts[type][forShortfall ? 3 : 4]++;
    }

    public void SwitchedOff(CapacityType type, double buildingSeconds)
    {
        _capacity[type][2] += buildingSeconds;
    }

    public void Blocked(ResourceType type, double seconds)
    {
        StorageOf(type)[0] += seconds;
    }

    public void Plenty(ResourceType type, double seconds)
    {
        StorageOf(type)[1] += seconds;
    }

    public void StoreBuilt(string storeName)
    {
        _storesBuilt[storeName] = _storesBuilt.GetValueOrDefault(storeName) + 1;
    }

    private double[] StorageOf(ResourceType type)
    {
        if (!_storage.TryGetValue(type, out double[]? row))
        {
            row = new double[2];
            _storage[type] = row;
        }
        return row;
    }

    /// <summary>Samples the sim after a think: milestones it shows, capacity states, idle reasons, and the player's activity.</summary>
    public void Sample(Simulation sim, double seconds, int progress)
    {
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            if (sim.IsDiscovered(type))
            {
                Milestone($"Discovered {Names.Of(type)}");
            }
        }
        foreach (Building building in sim.Buildings)
        {
            if (!building.Def.Permanent)
            {
                Milestone($"Built {building.Def.Name}");
            }
            BuildingStatus status = sim.BuildingStatusOf(building);
            if (status.State == BuildingState.Idle && status.IdleReason is string reason)
            {
                _idle[reason] = _idle.GetValueOrDefault(reason) + seconds;
            }
        }
        foreach (ResearchProject project in ResearchDefs.All)
        {
            if (sim.IsResearched(project))
            {
                Milestone($"Researched {ResearchDefs.For(project).Name}");
            }
        }
        for (int tier = 2; tier <= sim.UnlockedTier; tier++)
        {
            Milestone($"Tier {tier}");
        }
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            CapacityState state = sim.Capacity(type).State;
            if (state == CapacityState.Brownout)
            {
                _capacity[type][0] += seconds;
            }
            else if (state == CapacityState.Blackout)
            {
                _capacity[type][1] += seconds;
            }
        }
        if (sim.Player.Walking)
        {
            _walking += seconds;
        }
        else if (sim.Intent.Harvest && sim.InteractTarget is not null)
        {
            _collecting += seconds;
        }
        else if (sim.Intent.Harvest && sim.HarvestTarget is not null)
        {
            _harvesting += seconds;
        }
        else
        {
            _standing += seconds;
        }
        if (Now >= _nextExplored)
        {
            _cellsOverTime.Add(new[]
            {
                (int)Math.Round(Now / 60),
                sim.ExploredCount
            });
            _nextExplored += ExploredEvery;
        }
        if (_timeline && Now >= _nextSample)
        {
            _nextSample += TimelineEvery;
            _samples.Add(TimelineOf(sim, progress));
        }
    }

    private TimelineSample TimelineOf(Simulation sim, int progress)
    {
        var stock = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach ((ResourceType type, float amount) in sim.Stockpile)
        {
            if (amount > 0.01f)
            {
                stock[Names.Of(type)] = Math.Round(amount, 1);
            }
        }
        var buildings = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Building building in sim.Buildings)
        {
            buildings[building.Def.Name] = buildings.GetValueOrDefault(building.Def.Name) + 1;
        }
        var capacity = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            CapacityReading reading = sim.Capacity(type);
            capacity[type.ToString()] = new[]
            {
                Math.Round(reading.Supply, 1),
                Math.Round(reading.Demand, 1)
            };
        }
        return new TimelineSample(Math.Round(Now), sim.UnlockedTier, progress, stock, buildings, capacity);
    }

    public RunReport Build(RunHeader header, RunOutcome outcome, double wallSeconds, string? blocker, string? crash,
        int progress, int planSteps, IEnumerable<string> preferences, ExplorationMetrics? exploration, PreCheckResult? preCheck,
        IReadOnlyList<Bridge> bridges)
    {
        var capacity = Simulation.CapacityTypes.Select(type => new CapacityMetrics(
            type.ToString(),
            Math.Round(_capacity[type][0], 1),
            Math.Round(_capacity[type][1], 1),
            _capacityCounts[type][0],
            _capacityCounts[type][1],
            _capacityCounts[type][2],
            Math.Round(_capacity[type][2], 1),
            _capacityCounts[type][3],
            _capacityCounts[type][4])).ToList();
        var storage = _storage
            .Select(pair => new StorageMetrics(Names.Of(pair.Key), Math.Round(pair.Value[0], 1), Math.Round(pair.Value[1], 1)))
            .ToList();
        var idle = _idle
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(pair => pair.Key, pair => Math.Round(pair.Value, 1));
        return new RunReport(
            header.Label,
            header.Goal,
            header.WorldSeed,
            header.BotSeed,
            header.Commit,
            outcome,
            Math.Round(Now, 1),
            Math.Round(wallSeconds, 3),
            blocker,
            crash,
            header.Settings,
            progress,
            planSteps,
            _milestones.ToList(),
            preferences.ToList(),
            capacity,
            storage,
            new SortedDictionary<string, int>(_storesBuilt, StringComparer.Ordinal),
            idle,
            new PlayerTime(Math.Round(_walking, 1), Math.Round(_harvesting, 1), Math.Round(_collecting, 1), Math.Round(_standing, 1)),
            exploration,
            new SortedDictionary<string, int>(_commands, StringComparer.Ordinal),
            new SortedDictionary<string, int>(_refused, StringComparer.Ordinal),
            _refusedDetails.ToList(),
            _digest.ToString("x16"),
            _commandCount,
            _timeline ? _samples.ToList() : null,
            preCheck,
            bridges.Count,
            bridges.Sum(b => b.Tiles.Count));
    }
}

/// <summary>What a run is: its label, goal, seeds, commit, and settings.</summary>
public sealed record RunHeader(string Label, string Goal, int WorldSeed, int BotSeed, string Commit, BotSettings Settings);
