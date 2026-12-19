using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// The player's tasks. Each think the passes propose what the player could do; a player already on a
/// task keeps it until one of its end conditions holds (an emergency, its goal met, something
/// preventing it, no progress, or its time limit), and only a free player chooses. A task that was
/// prevented or made no progress marks its way of meeting the need as failed for a while, so the
/// next choice falls to another way. See "The player's tasks" in docs/blueprints/bots.md.
/// </summary>
public sealed partial class PlannerBot
{
    /// <summary>What the player body does; <see cref="Priority"/> orders the choice of a free player.</summary>
    private abstract record PlayerTask(int Priority);

    private sealed record HarvestTask(ResourceField Field, int Priority) : PlayerTask(Priority);

    private sealed record CollectTask(Building Building) : PlayerTask(CollectPriority);

    private sealed record ExploreTask(ResourceType Deposit, int Priority) : PlayerTask(Priority);

    /// <summary>Exploring the frontier for its own sake, with nothing else to do.</summary>
    private sealed record WanderTask() : PlayerTask(WanderPriority);

    /// <summary>
    /// A task a pass proposes this think: a ready task (Collect, Explore), or a Harvest of a resource
    /// whose field is chosen nearest the player when it starts.
    /// </summary>
    private sealed record Candidate(PlayerTask? Task, ResourceType? Harvest, int Priority, string Purpose, string By);

    private const int CollectPriority = 5;
    private const int BootstrapHarvestPriority = 4;
    private const int ExplorePriority = 3;
    // Harvesting a demanded deposit no online extractor works yet: after exploring for one not yet found.
    private const int FarHarvestPriority = 2;
    private const int IdleHarvestPriority = 1;
    private const int StopgapExplorePriority = 0;
    private const int WanderPriority = -1;

    private const double HarvestNoProgressSeconds = 120;
    private const double ExploreNoProgressSeconds = 600;
    private const double TaskLimitSeconds = 1800;
    private const double CoveredGraceSeconds = 30;
    private const double FailedSeconds = 600;
    private const int WanderCells = 1500;

    private readonly List<Candidate> _candidates = new();

    /// <summary>Ways of meeting a need that failed, by key ("harvest Stone #12", "explore Sand", "wander"), with when the mark ends and why.</summary>
    private readonly Dictionary<string, (double Until, string Why)> _failed = new(StringComparer.Ordinal);

    private PlayerTask? _task;
    private double _taskStarted;
    private double _progressAt;
    private float _progressMark;
    private float _distanceMark;
    private double? _coveredSince;
    private int _startExplored;
    private bool _noFrontier;

    /// <summary>What the player body is doing after the last think, for the run's snapshots.</summary>
    public string? Task => _task switch
    {
        HarvestTask harvest => $"Harvest {Names.Of(harvest.Field.Type)} #{harvest.Field.Id}",
        CollectTask collect => $"Collect {collect.Building.Def.Name} #{collect.Building.Id}",
        ExploreTask explore => $"Explore for {Names.Of(explore.Deposit)}",
        WanderTask => "Wander",
        _ => null
    };

    /// <summary>What the player's task is for ("explore for Crude Oil"), for the run's task log.</summary>
    public string? TaskFor { get; private set; }

    /// <summary>The pass that proposed the player's task (<c>Explore</c>, <c>IdlePlayer</c>, ...), for the run's task log.</summary>
    public string? TaskBy { get; private set; }

    /// <summary>The task that ended this think and why ("done", "no progress", ...), or null; for the run's task log.</summary>
    public (string Task, string? For, string? By, string Why)? Ended { get; private set; }

    /// <summary>Each way marked failed, with the game seconds left on its mark, for the run's snapshots.</summary>
    public IEnumerable<(string Key, double Left)> Failed => _failed
        .Where(pair => pair.Value.Until > _context.Time)
        .OrderBy(pair => pair.Key, StringComparer.Ordinal)
        .Select(pair => (pair.Key, pair.Value.Until - _context.Time));

    private void Propose(PlayerTask task, string purpose, [CallerMemberName] string by = "")
    {
        _candidates.Add(new Candidate(task, null, task.Priority, purpose, by));
    }

    private void ProposeHarvest(ResourceType type, int priority, string purpose, [CallerMemberName] string by = "")
    {
        _candidates.Add(new Candidate(null, type, priority, purpose, by));
    }

    private bool IsFailed(string key)
    {
        return _failed.TryGetValue(key, out (double Until, string Why) mark) && _context.Time < mark.Until;
    }

    private static string KeyOf(PlayerTask task)
    {
        return task switch
        {
            HarvestTask harvest => $"harvest {Names.Of(harvest.Field.Type)} #{harvest.Field.Id}",
            CollectTask collect => $"collect #{collect.Building.Id}",
            ExploreTask explore => $"explore {Names.Of(explore.Deposit)}",
            _ => "wander"
        };
    }

    /// <summary>The task a candidate would start now, or null when every way to it is marked failed or gone.</summary>
    private PlayerTask? Resolve(Candidate candidate)
    {
        if (candidate.Harvest is ResourceType type)
        {
            return PlayerField(type) is ResourceField field ? new HarvestTask(field, candidate.Priority) : null;
        }
        return candidate.Task is PlayerTask task && !IsFailed(KeyOf(task)) ? task : null;
    }

    /// <summary>
    /// The workable field of a resource nearest the player, not marked failed or found unreachable:
    /// what the player harvests reaches the stockpile wherever it stands.
    /// </summary>
    private ResourceField? PlayerField(ResourceType type)
    {
        Vector3 at = Sim.Player.Position;
        return Known.Fields(type)
            .Select(pair => pair.Field)
            .Where(field => field.Workable && field.Amount > 0f && !_unreachable.Contains(field.Id)
                && !IsFailed($"harvest {Names.Of(type)} #{field.Id}"))
            .OrderBy(field => Simulation.DistanceToField(at, field))
            .ThenBy(field => field.Id)
            .FirstOrDefault();
    }

    /// <summary>Keeps the running task unless it ends this think, then lets a free player choose.</summary>
    private void ChooseTask()
    {
        if (_task is not null)
        {
            string? why = EndOf(_task);
            if (why is null)
            {
                return;
            }
            EndTask(why);
        }
        StartBest();
    }

    private void EndTask(string why)
    {
        Ended = (Task!, TaskFor, TaskBy, why);
        if (why.StartsWith("prevented", StringComparison.Ordinal) || why == "no progress")
        {
            _failed[KeyOf(_task!)] = (_context.Time + FailedSeconds, why);
        }
        _task = null;
        TaskFor = null;
        TaskBy = null;
        _explorer.Stop();
    }

    private void StartBest()
    {
        int index = 0;
        foreach (Candidate candidate in _candidates.OrderByDescending(c => c.Priority).ThenBy(c => index++))
        {
            if (Resolve(candidate) is PlayerTask task)
            {
                Start(task, candidate.Purpose, candidate.By);
                return;
            }
        }
        if (!IsFailed("wander"))
        {
            Start(new WanderTask(), "nothing else to do", "ChooseTask");
        }
    }

    private void Start(PlayerTask task, string purpose, string by)
    {
        _task = task;
        TaskFor = purpose;
        TaskBy = by;
        _taskStarted = _context.Time;
        _progressAt = _context.Time;
        _coveredSince = null;
        _noFrontier = false;
        _startExplored = Sim.ExploredCount;
        (_progressMark, _distanceMark) = task switch
        {
            HarvestTask harvest => (harvest.Field.Amount, Simulation.DistanceToField(Sim.Player.Position, harvest.Field)),
            CollectTask collect => (collect.Building.OutputCount, Simulation.DistanceToReach(Sim.Player.Position, collect.Building)),
            _ => (Sim.ExploredCount, 0f)
        };
    }

    /// <summary>Why the running task ends this think, or null to keep it.</summary>
    private string? EndOf(PlayerTask task)
    {
        bool startable(Candidate c) => Resolve(c) is not null;
        if (task is not CollectTask && _candidates.Any(c => c.Priority == CollectPriority && startable(c)))
        {
            return "emergency";
        }
        // Filler (an idle harvest, an Explore for a stopgap, a Wander) gives way to work, and a Wander
        // also to an Explore for a stopgap.
        bool work(Candidate c) => c.Priority > IdleHarvestPriority || (task is WanderTask && c.Priority == StopgapExplorePriority);
        if (task.Priority <= IdleHarvestPriority && _candidates.Any(c => work(c) && startable(c)))
        {
            return "work";
        }
        string? why = task switch
        {
            HarvestTask harvest => HarvestEnd(harvest),
            CollectTask collect => CollectEnd(collect),
            ExploreTask explore => ExploreEnd(explore),
            _ => WanderEnd()
        };
        if (why is null && _context.Time - _taskStarted >= TaskLimitSeconds)
        {
            return "time limit";
        }
        return why;
    }

    /// <summary>
    /// A Harvest serves its resource's need: it is done when the need is used (no step wants the
    /// resource any more) or the stock has covered the need for <see cref="CoveredGraceSeconds"/>
    /// unused. Its progress is the field giving to the player in range (a consumer may eat the
    /// stock as it lands, which still serves the need), or the walk to the field closing.
    /// </summary>
    private string? HarvestEnd(HarvestTask harvest)
    {
        ResourceField field = harvest.Field;
        ResourceType type = field.Type;
        if (!field.Workable || field.Amount <= 0f)
        {
            return "prevented: field gone";
        }
        if (_unreachable.Contains(field.Id))
        {
            return "prevented: unreachable";
        }
        if (Sim.RoomFor(type) < 1f)
        {
            return "prevented: storage full";
        }
        float stock = Stock(type);
        bool proposed = _candidates.Any(c => c.Harvest == type);
        if (_wants.TryGetValue(type, out (float Amount, int Order) want))
        {
            if (stock >= want.Amount - 0.01f)
            {
                _coveredSince ??= _context.Time;
                if (_context.Time - _coveredSince.Value >= CoveredGraceSeconds)
                {
                    return "done";
                }
            }
            else
            {
                _coveredSince = null;
            }
        }
        else if (!proposed)
        {
            return "done";
        }
        float distance = Simulation.DistanceToField(Sim.Player.Position, field);
        if (Sim.HarvestTarget?.Id == field.Id && field.Amount <= _progressMark - 1f)
        {
            _progressMark = field.Amount;
            _progressAt = _context.Time;
        }
        if (distance < _distanceMark - 1f)
        {
            _distanceMark = distance;
            _progressAt = _context.Time;
        }
        return _context.Time - _progressAt >= HarvestNoProgressSeconds ? "no progress" : null;
    }

    private string? CollectEnd(CollectTask collect)
    {
        Building building = collect.Building;
        if (Sim.BuildingById(building.Id) is null)
        {
            return "prevented: building gone";
        }
        if (Skipped(building))
        {
            return "prevented: cannot collect";
        }
        if (building.OutputCount < 1f)
        {
            return "done";
        }
        float distance = Simulation.DistanceToReach(Sim.Player.Position, building);
        if (building.OutputCount <= _progressMark - 0.5f)
        {
            _progressMark = building.OutputCount;
            _progressAt = _context.Time;
        }
        if (distance < _distanceMark - 1f)
        {
            _distanceMark = distance;
            _progressAt = _context.Time;
        }
        return _context.Time - _progressAt >= HarvestNoProgressSeconds ? "no progress" : null;
    }

    /// <summary>
    /// An Explore is done when no pass proposes it any more: the deposit found, or its need gone. A
    /// stopgap Explore for the same deposit is another task, so an Explore for a step does not live
    /// on as one once the step falls back.
    /// </summary>
    private string? ExploreEnd(ExploreTask explore)
    {
        if (!_candidates.Any(c => c.Task is ExploreTask other && other == explore))
        {
            return "done";
        }
        return FrontierEnd();
    }

    private string? WanderEnd()
    {
        if (Sim.ExploredCount - _startExplored >= WanderCells)
        {
            return "done";
        }
        return FrontierEnd();
    }

    private string? FrontierEnd()
    {
        if (_noFrontier)
        {
            return "prevented: no frontier";
        }
        if (Sim.ExploredCount > _progressMark)
        {
            _progressMark = Sim.ExploredCount;
            _progressAt = _context.Time;
        }
        return _context.Time - _progressAt >= ExploreNoProgressSeconds ? "no progress" : null;
    }

    /// <summary>Walks the explorer on for an Explore or a Wander; no frontier left in reach ends the task next think.</summary>
    private void ApplyFrontier()
    {
        Sim.Intent.Harvest = false;
        if (_explorer.Next(Sim, Known, HomeCell, Settings.MaxExploreRadius) is null)
        {
            _noFrontier = true;
            return;
        }
        if (Sim.Player.Walking)
        {
            _context.Recorder.Exploring(_context.Elapsed);
        }
    }
}
