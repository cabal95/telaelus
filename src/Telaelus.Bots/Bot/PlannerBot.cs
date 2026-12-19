using System;
using System.Collections.Generic;
using System.Diagnostics;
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
/// The bot that plays to a goal from its bill of materials. Its plan is the goal's closure as
/// ordered steps; each think it walks a fixed list of needs (capacity, storage, hauling, research,
/// the current step, throughput), acting where it can make progress, with at most the action
/// budget of commands. What the player body does (harvest, collect, explore) is claimed by the
/// first need that wants it. See the Bots blueprint, "Bot runs".
/// </summary>
public sealed partial class PlannerBot : IBot
{
    private const float FuelBatch = 5f;
    private const int MaxBatchCycles = 10;
    /// <summary>How much of the time waited on a resource is kept per game second.</summary>
    private const double WaitDecay = 0.999;

    private readonly Goal _goal;
    private readonly Explorer _explorer;
    private readonly Dictionary<ResourceType, (float Amount, int Order)> _wants = new();
    private Dictionary<ResourceType, (float Amount, int Order)> _lastWants = new();
    private readonly HashSet<ResourceType> _visiting = new();
    private readonly HashSet<BuildingKey> _building = new();
    private readonly Dictionary<ResourceType, double> _waited = new();
    private readonly Dictionary<ResourceType, double> _overbuildSince = new();
    private Plan _plan;
    private bool[] _done = Array.Empty<bool>();
    private int? _current;
    private BotContext _context = null!;
    private Vector3? _walkedTo;
    private readonly HashSet<int> _unreachable = new();
    private readonly Dictionary<int, double> _skipUntil = new();
    private readonly Dictionary<ResourceType, double> _searchingSince = new();
    private readonly Dictionary<int, double> _noSpotUntil = new();
    private readonly Dictionary<ResourceType, double> _busySince = new();
    private const double BusySeconds = 120;
    private const double NoSpotSeconds = 600;
    private readonly Dictionary<BuildingKey, double> _noSpotKeyUntil = new();
    private const double NoSpotKeySeconds = 120;
    private const double SkipSeconds = 300;
    private string? _blocker;

    public PlannerBot(Goal goal, BotContext context)
    {
        _goal = goal;
        _context = context;
        _explorer = new Explorer(context.Random);
        Preferences = InputPreferences.None;
        _plan = Plan.For(goal, Preferences);
        _shortSince = new double?[Simulation.CapacityTypes.Length];
        _lastSupply = new float[Simulation.CapacityTypes.Length];
    }

    public InputPreferences Preferences { get; private set; }

    public string? Blocker { get; private set; }

    public int Progress { get; private set; }

    public IEnumerable<(ResourceType Type, float Amount)> Gathered => _lastWants.Select(want => (want.Key, Math.Min(Stock(want.Key), want.Value.Amount)));

    public int PlanSteps => _plan.Steps.Count;

    /// <summary>The fields of a deposit the bot knows (in fog, those it has seen), for the run's snapshots.</summary>
    public IReadOnlyList<(float Distance, ResourceField Field)> KnownFields(ResourceType type)
    {
        return Known.Fields(type);
    }


    public Plan CurrentPlan => _plan;

    /// <summary>Deposits made only until a field of them is in reach, for the run's snapshots.</summary>
    public IReadOnlyCollection<ResourceType> Stopgaps => _stopgaps;

    /// <summary>The resources the last think wanted, in plan order, with how much of each.</summary>
    public IEnumerable<(ResourceType Type, float Amount)> Wants => _lastWants
        .OrderBy(want => want.Value.Order)
        .Select(want => (want.Key, want.Value.Amount));

    /// <summary>The plan step being worked on and the batch it needs, or null with none.</summary>
    public (string Name, IReadOnlyList<ResourceAmount> Batch)? WorkingStep => _current is int index && index < _plan.Steps.Count && !_done[index]
        ? (_plan.Steps[index].Name, BatchOf(_plan.Steps[index]).ToList())
        : null;

    /// <summary>Whether a field lies where the network reaches, or a hub could from an anchor with a free slot.</summary>
    public bool FieldInReach(ResourceField field)
    {
        return InNetworkReach(field);
    }

    private Simulation Sim => _context.Sim;

    private BotSettings Settings => _context.Settings;

    private Building Hq => Sim.Buildings.First(b => b.Def.Storage == StorageRole.Hq);

    private KnownWorld? _known;

    private KnownWorld Known => _known ??= new KnownWorld(Sim, Hq.Position);

    private (int X, int Z) HomeCell
    {
        get
        {
            (int x, int z) = Simulation.CellAt(Hq.Position.X, Hq.Position.Z);
            return (Simulation.MapCellOf(x), Simulation.MapCellOf(z));
        }
    }

    /// <summary>Wall seconds spent in each pass of the think so far (they vary run to run).</summary>
    public SortedDictionary<string, double> PassSeconds { get; } = new();

    /// <summary>Adds the time since <paramref name="lap"/> to a pass, and starts the next lap.</summary>
    private void Lap(string pass, ref long lap)
    {
        long now = Stopwatch.GetTimestamp();
        PassSeconds[pass] = PassSeconds.GetValueOrDefault(pass) + (now - lap) / (double)Stopwatch.Frequency;
        lap = now;
    }

    public void Think(BotContext context)
    {
        _context = context;
        _wants.Clear();
        _visiting.Clear();
        _building.Clear();
        _candidates.Clear();
        _searchedThisThink.Clear();
        _network = MeasureNetwork();
        Ended = null;
        _blocker = null;
        _worked = null;
        long lap = Stopwatch.GetTimestamp();
        UpdateDone();
        Lap("UpdateDone", ref lap);

        if (_goal is LaunchGoal && Sim.CanLaunchShip())
        {
            _context.Act("launch", "ship", Sim.TryLaunchShip);
        }
        else if (_goal is LaunchGoal && Sim.LaunchBillMet && Sim.LaunchShipyard is null
            && Sim.Buildings.FirstOrDefault(b => b.Type == BuildingType.Shipyard && b.Built && !b.Enabled && b.Online) is Building shipyard)
        {
            // A Shipyard switched off (shed for power or to save fuel) still has to launch the ship.
            _context.Act("switch on", $"{shipyard.Def.Name} #{shipyard.Id} (to launch)", () => Sim.SetBuildingEnabled(shipyard.Id, true), shipyard.Def.Name);
        }
        UpkeepNeed();
        Lap("UpkeepNeed", ref lap);
        if (!SavingFuel)
        {
            CapacityNeed();
            Lap("CapacityNeed", ref lap);
        }
        StorageNeed();
        Lap("StorageNeed", ref lap);
        CrossingNeed();
        Lap("CrossingNeed", ref lap);
        HaulingNeed();
        Lap("HaulingNeed", ref lap);
        ResearchNeed();
        Lap("ResearchNeed", ref lap);
        StepNeed();
        Lap("StepNeed", ref lap);
        ThroughputNeed();
        Lap("ThroughputNeed", ref lap);
        IdlePlayer();
        Lap("IdlePlayer", ref lap);
        ExploreForStopgaps();
        Lap("ExploreForStopgaps", ref lap);
        ChooseTask();
        Lap("ChooseTask", ref lap);
        ApplyTask();
        Lap("ApplyTask", ref lap);
        RecordStorage();
        Lap("RecordStorage", ref lap);
        TrackWaits();
        Lap("TrackWaits", ref lap);
        _lastWants = new Dictionary<ResourceType, (float, int)>(_wants);
        Blocker = _blocker ?? WaitingDescription();
    }

    // ---- The plan ---------------------------------------------------------------------------

    private void UpdateDone()
    {
        _done = _plan.Steps.Select(step => _plan.IsDone(step, Sim)).ToArray();
        int done = _done.Count(d => d);
        int goalPermille = 0;
        if (done == _done.Length)
        {
            IReadOnlyList<ResourceAmount> bill = BillOfMaterials.GoalAmounts(_goal);
            float need = bill.Sum(a => a.Amount);
            float have = bill.Sum(a => Math.Min(Stock(a.Type), a.Amount));
            goalPermille = need > 0 ? (int)Math.Min(999, have / need * 1000) : 0;
        }
        Progress = done * 1000 + goalPermille;
    }

    private bool Ready(PlanStep step)
    {
        return !_done[step.Index] && step.DependsOn.All(d => _done[d]);
    }

    /// <summary>
    /// The step being worked: kept until it is done or no longer ready; otherwise one of the first
    /// ready steps (not running research), picked by the Order stream.
    /// </summary>
    private PlanStep? CurrentStep()
    {
        if (_current is int index && index < _plan.Steps.Count && Ready(_plan.Steps[index]) && !Running(_plan.Steps[index]))
        {
            return _plan.Steps[index];
        }
        List<PlanStep> ready = _plan.Steps.Where(s => Ready(s) && !Running(s)).Take(3).ToList();
        if (ready.Count == 0)
        {
            _current = null;
            return null;
        }
        PlanStep chosen = ready[_context.Random.Pick(BotStream.Order, ready.Count)];
        _current = chosen.Index;
        return chosen;
    }

    private bool Running(PlanStep step)
    {
        return step.Project is ResearchProject project && Sim.ActiveResearch == project;
    }

    /// <summary>Re-plans with the current preferences; the steps already done stay done (they are read from the world).</summary>
    private void Replan()
    {
        _plan = Plan.For(_goal, Preferences);
        _current = null;
        UpdateDone();
    }

    /// <summary>The batches of the next few steps (and the goal's bill once the steps run out).</summary>
    private IEnumerable<IReadOnlyList<ResourceAmount>> UpcomingBatches()
    {
        int taken = 0;
        foreach (PlanStep step in _plan.Steps)
        {
            if (_done[step.Index])
            {
                continue;
            }
            if (taken++ >= Settings.StorageLookahead)
            {
                yield break;
            }
            yield return BatchOf(step);
        }
        yield return BillOfMaterials.GoalAmounts(_goal);
    }

    private IReadOnlyList<ResourceAmount> BatchOf(PlanStep step)
    {
        if (step.Project is ResearchProject project)
        {
            return Sim.ResearchFeePaid(project) ? Array.Empty<ResourceAmount>() : ResearchDefs.For(project).Fee;
        }
        BuildingKey key = step.Building!.Value;
        // A level reached by upgrading costs its upgrade price, not the whole building's.
        return UpgradeFrom(key, null) is Building lower ? Sim.UpgradePrice(lower) : key.Def.Cost;
    }

    // ---- Needs ------------------------------------------------------------------------------

    private void StorageNeed()
    {
        (Dictionary<ResourceType, float> perType, float cargo) = StorageManager.UpcomingBatches(UpcomingBatches());
        // What a standing maker's recipe takes counts too, as much as is wanted of it now: a Chemical
        // Plant's Crude Oil is in no batch. The launch's Rocket Fuel, wanted long before, is not.
        HashSet<ResourceType> taken = Sim.Buildings
            .Where(b => b.Built && b.Recipe is not null)
            .SelectMany(b => b.Recipe!.Inputs.Select(input => input.Type))
            .ToHashSet();
        foreach ((ResourceType type, (float amount, int _)) in _lastWants)
        {
            if (ResourceDefs.For(type).Storage.IsPerType && taken.Contains(type))
            {
                perType[type] = Math.Max(perType.GetValueOrDefault(type), amount);
            }
        }
        (BuildingKey Store, ResourceType? For)? needed = StorageManager.StoreNeeded(Sim, perType, cargo);
        // The pool can be big enough for every batch yet full of finished parts, leaving no room for an input still short.
        if (needed is null && _lastWants.Any(w => Stock(w.Key) < w.Value.Amount && StorageManager.CargoFull(Sim, w.Key)))
        {
            needed = (Makers.CargoStore(), null);
        }
        if (needed is (BuildingKey store, var forType))
        {
            string why = forType is ResourceType r ? $"stores {Names.Of(r)}" : "adds Cargo space";
            if (Build(store, null, why) == BuildResult.Placed)
            {
                _context.Recorder.StoreBuilt(store.Name);
            }
        }
    }

    private void ResearchNeed()
    {
        if (Sim.ActiveResearch is not null || !Sim.Buildings.Any(b => b.Def.Researches))
        {
            return;
        }
        // Material Transfer comes first, as players research it: the network then carries what trucks would.
        if (Sim.CanStartResearch(ResearchProject.MaterialTransfer))
        {
            _context.Act("research", ResearchDefs.For(ResearchProject.MaterialTransfer).Name, () => Sim.StartResearch(ResearchProject.MaterialTransfer));
            return;
        }
        List<ResearchProject> ready = _plan.Steps
            .Where(s => s.Project is not null && !_done[s.Index] && s.DependsOn.All(d => _done[d]) && Sim.CanStartResearch(s.Project.Value))
            .Select(s => s.Project!.Value)
            .ToList();
        if (ready.Count > 0)
        {
            ResearchProject project = ready[0];
            _context.Act("research", ResearchDefs.For(project).Name, () => Sim.StartResearch(project));
            return;
        }
        List<ResearchProject> support = new[]
            {
                ResearchProject.MaterialTransfer,
                ResearchProject.AdvancedMaterialTransfer
            }
            .Where(Sim.CanStartResearch)
            .ToList();
        if (support.Count > 0)
        {
            ResearchProject project = support[_context.Random.Pick(BotStream.Research, support.Count)];
            _context.Act("research", ResearchDefs.For(project).Name, () => Sim.StartResearch(project));
        }
    }

    private void StepNeed()
    {
        PlanStep? step = CurrentStep();
        if (step is null)
        {
            GoalNeed();
            return;
        }
        if (step.Project is ResearchProject project)
        {
            DemandProject(project);
            return;
        }
        BuildingKey key = step.Building!.Value;
        if (key.Def.IsExtractor)
        {
            ResourceType? deposit = key.Def.Works.FirstOrDefault(r => _plan.RawNeeded.Contains(r) && !ExtractorsOf(r).Any(b => b.Type == key.Type && b.Level >= key.Level));
            ResourceType target = deposit ?? key.Def.Works.First(r => _plan.RawNeeded.Contains(r));
            PlaceExtractor(key, target, $"step {step.Name}");
            return;
        }
        if (key.Def.IsProvider)
        {
            BuildProvider(key.Def.Supplies.Keys.First(), forShortfall: false, key);
            return;
        }
        Build(key, null, $"step {step.Name}");
    }

    private void GoalNeed()
    {
        foreach (ResourceAmount amount in BillOfMaterials.GoalAmounts(_goal))
        {
            Demand(amount.Type, amount.Amount);
        }
    }

    /// <summary>
    /// With nothing above to do, one more maker for the resource the plan has waited on longest,
    /// followed down to the input its makers wait for. A Plenty resource is never the bottleneck.
    /// </summary>
    private void ThroughputNeed()
    {
        if (!_context.CanAct)
        {
            return;
        }
        ResourceType? bottleneck = null;
        double longest = 60;
        foreach ((ResourceType type, double waited) in _waited.OrderBy(pair => pair.Key))
        {
            if (waited > longest && !IsPlenty(type))
            {
                longest = waited;
                bottleneck = type;
            }
        }
        if (bottleneck is not ResourceType start)
        {
            return;
        }
        ResourceType type2 = Trace(start, 0);
        BuildingKey? key = Preferences.SourceOf(type2);
        if (key is not BuildingKey source || !Sim.IsUnlocked(source.Type, source.Level))
        {
            return;
        }
        int count = Preferences.Extracts(type2) ? ExtractorsOf(type2).Count() : MakersOf(type2).Count;
        if (count == 0 || count >= Settings.MaxMakersPerResource || !AffordsWithoutStarving(source.Def.Cost, type2))
        {
            return;
        }
        bool deposit = Preferences.Extracts(type2);
        IEnumerable<Building> standing = deposit ? ExtractorsOf(type2) : MakersOf(type2);
        // More help only when the ones standing have all worked (not full, not waiting for inputs)
        // for a while, and, for a resource trucks carry, the trucks keep up.
        if (!standing.All(b => Sim.BuildingStatusOf(b).State == BuildingState.Working)
            || (deposit && !Sim.Transfers(type2) && Sim.Trucks.Count < Math.Ceiling(WantedCollectors().Count / Settings.CollectorsPerTruck)))
        {
            _busySince.Remove(type2);
            return;
        }
        if (!_busySince.TryGetValue(type2, out double since))
        {
            _busySince[type2] = _context.Time;
            return;
        }
        if (_context.Time - since < BusySeconds)
        {
            return;
        }
        BuildResult result;
        if (!deposit)
        {
            result = Build(source, null, $"more {Names.Of(type2)}");
        }
        else
        {
            ResourceField? field = FieldFor(type2, unworked: true);
            // A live field the network reaches first; one beyond it is weighed against a deep site the network reaches.
            result = (field is null || !InNetworkReach(field)) && PaysDeep(type2, field) is DeepSite site
                ? BuildDeep(site, "pays")
                : field is not null
                    ? BuildAt(source, ExtractorRequest(source, field), $"more {Names.Of(type2)}")
                    : BuildResult.Blocked;
        }
        if (result == BuildResult.Placed)
        {
            _busySince.Remove(type2);
        }
    }

    /// <summary>Follows a bottleneck down: a made item whose makers wait for an input is really short of that input.</summary>
    private ResourceType Trace(ResourceType type, int depth)
    {
        if (depth > 6 || Preferences.IsRaw(type))
        {
            return type;
        }
        List<Building> makers = MakersOf(type);
        // A maker under construction is not starved: it is coming.
        if (makers.Count == 0 || makers.Any(b => !b.Built || Sim.BuildingStatusOf(b).State == BuildingState.Working))
        {
            return type;
        }
        Maker maker = Makers.MakerOf(type);
        for (int i = 0; i < maker.Recipe.Inputs.Count; i++)
        {
            ResourceType input = Preferences.Choose(maker.Recipe.OptionsFor(i));
            if (Stock(input) < maker.Recipe.Inputs[i].Amount && !IsPlenty(input))
            {
                return Trace(input, depth + 1);
            }
        }
        return type;
    }

    /// <summary>Whether a cost leaves what is wanted in storage (the resource the building makes may be spent on it).</summary>
    private bool AffordsWithoutStarving(IReadOnlyList<ResourceAmount> cost, ResourceType makes)
    {
        foreach (ResourceAmount amount in cost)
        {
            if (amount.Type == makes)
            {
                if (Stock(amount.Type) < amount.Amount)
                {
                    return false;
                }
                continue;
            }
            float wanted = _wants.TryGetValue(amount.Type, out (float Amount, int Order) want) ? want.Amount : 0f;
            if (Stock(amount.Type) - amount.Amount < wanted)
            {
                return false;
            }
        }
        return true;
    }

    // ---- Wants, waits, and metrics ----------------------------------------------------------

    private void AddWant(ResourceType type, float amount)
    {
        if (_wants.TryGetValue(type, out (float Amount, int Order) want))
        {
            _wants[type] = (Math.Max(want.Amount, amount), want.Order);
        }
        else
        {
            _wants[type] = (amount, _wants.Count);
        }
    }

    private float WantOf(ResourceType type)
    {
        float now = _wants.TryGetValue(type, out (float Amount, int Order) want) ? want.Amount : 0f;
        float last = _lastWants.TryGetValue(type, out (float Amount, int Order) before) ? before.Amount : 0f;
        return Math.Max(now, last);
    }

    private int OrderOf(ResourceType type)
    {
        if (_wants.TryGetValue(type, out (float Amount, int Order) want))
        {
            return want.Order;
        }
        return _lastWants.TryGetValue(type, out (float Amount, int Order) before) ? before.Order : int.MaxValue;
    }

    private bool Skipped(Building building)
    {
        return _skipUntil.TryGetValue(building.Id, out double until) && _context.Time < until;
    }

    private bool WaitedOn(ResourceType type)
    {
        return Stock(type) < WantOf(type) - 0.01f;
    }

    private bool IsPlenty(ResourceType type)
    {
        return StorageManager.IsPlenty(Sim, type, WaitedOn);
    }

    private float Stock(ResourceType type)
    {
        return Sim.Stockpile.TryGetValue(type, out float amount) ? amount : 0f;
    }

    private void TrackWaits()
    {
        foreach (ResourceType type in _waited.Keys.ToList())
        {
            _waited[type] *= Math.Pow(WaitDecay, _context.Elapsed);
        }
        foreach ((ResourceType type, (float amount, int _)) in _wants)
        {
            if (Stock(type) < amount - 0.01f)
            {
                _waited[type] = _waited.GetValueOrDefault(type) + _context.Elapsed;
            }
        }
    }

    private void RecordStorage()
    {
        if (_current is int index && !_done[index] && _plan.Steps[index].Building is not null)
        {
            foreach (ResourceAmount amount in BatchOf(_plan.Steps[index]))
            {
                if (!StorageManager.Fits(Sim, amount))
                {
                    _context.Recorder.Blocked(amount.Type, _context.Elapsed);
                }
            }
        }
        foreach ((ResourceType type, float amount) in Sim.Stockpile.OrderBy(pair => pair.Key))
        {
            if (amount > 0f && ResourceDefs.For(type).Storage.IsPerType && IsPlenty(type))
            {
                _context.Recorder.Plenty(type, _context.Elapsed);
            }
        }
    }

    private void SetBlocker(string text)
    {
        _blocker ??= text;
    }

    private string? WaitingDescription()
    {
        if (_current is not int index || _done[index])
        {
            return null;
        }
        PlanStep step = _plan.Steps[index];
        foreach (ResourceAmount amount in BatchOf(step))
        {
            if (Stock(amount.Type) < amount.Amount - 0.01f)
            {
                return $"waiting for {amount.Amount:0} {Names.Of(amount.Type)} for {step.Name}";
            }
        }
        return $"working on {step.Name}";
    }

    // ---- The player -------------------------------------------------------------------------


    /// <summary>
    /// Proposes hand-harvesting the shortest wanted resource: filler for a player with nothing that
    /// matters to do, which never ends a Wander.
    /// </summary>
    private void IdlePlayer()
    {
        ResourceType? best = null;
        float bestShort = 0f;
        foreach ((ResourceType type, (float amount, int _)) in _wants.OrderBy(pair => pair.Value.Order))
        {
            float shortBy = amount - Stock(type);
            if (shortBy > bestShort && ResourceDefs.For(type).HandHarvestable && Makers.IsDeposit(type) && Sim.RoomFor(type) >= 1f)
            {
                bestShort = shortBy;
                best = type;
            }
        }
        if (best is ResourceType harvest)
        {
            ProposeHarvest(harvest, IdleHarvestPriority, $"harvest {Names.Of(harvest)} (short, nothing else to do)");
        }
    }

    private void ApplyTask()
    {
        Player player = Sim.Player;
        switch (_task)
        {
            case HarvestTask harvest:
                _explorer.Stop();
                if (Simulation.DistanceToField(player.Position, harvest.Field) <= 1.2f)
                {
                    _walkedTo = null;
                    Sim.StopWalking();
                    Sim.Intent.Harvest = true;
                }
                else
                {
                    Sim.Intent.Harvest = false;
                    if (!WalkToward(harvest.Field.Center))
                    {
                        _unreachable.Add(harvest.Field.Id);
                        RequestCrossing((harvest.Field.MapX, harvest.Field.MapZ));
                    }
                }
                break;
            case CollectTask collect:
                _explorer.Stop();
                if (Simulation.DistanceToReach(player.Position, collect.Building) <= 1.2f
                    && Sim.InteractTarget is null && Sim.HarvestTarget is ResourceField nearer)
                {
                    // A field is nearer than the building, so harvesting would work it instead:
                    // stand on the building's side farthest from it.
                    Sim.Intent.Harvest = false;
                    if (!WalkToward(FarSide(collect.Building, nearer.Center)))
                    {
                        _skipUntil[collect.Building.Id] = _context.Time + SkipSeconds;
                    }
                }
                else if (Simulation.DistanceToReach(player.Position, collect.Building) <= 1.2f)
                {
                    _walkedTo = null;
                    if (Sim.InteractTarget is Building other && other.Id != collect.Building.Id)
                    {
                        // Another building is nearer, so collecting would take from it instead: try this one later.
                        _skipUntil[collect.Building.Id] = _context.Time + SkipSeconds;
                    }
                    Sim.StopWalking();
                    Sim.Intent.Harvest = true;
                }
                else
                {
                    Sim.Intent.Harvest = false;
                    if (!WalkToward(collect.Building.Position))
                    {
                        _skipUntil[collect.Building.Id] = _context.Time + SkipSeconds;
                        (int cx, int cz) = Simulation.CellAt(collect.Building.Position.X, collect.Building.Position.Z);
                        RequestCrossing((Simulation.MapCellOf(cx), Simulation.MapCellOf(cz)));
                    }
                }
                break;
            case ExploreTask or WanderTask:
                ApplyFrontier();
                break;
            default:
                _explorer.Stop();
                Sim.Intent.Harvest = false;
                break;
        }
    }

    /// <summary>
    /// Walks toward a point; false when it cannot be reached. A long walk stops short where one path
    /// search ends, so a stop that got nearer walks on from there. A stop that got no nearer (a ridge
    /// or a lake in the way) walks on along a route over explored ground, in legs, and gives up only
    /// when a leg leaves no less of the route.
    /// </summary>
    /// <summary>The point just outside the middle of a building's side that is farthest from a point.</summary>
    private static Vector3 FarSide(Building building, Vector3 from)
    {
        const float Out = 0.6f;
        float x0 = building.AnchorX - Out;
        float x1 = building.AnchorX + building.Width + Out;
        float z0 = building.AnchorZ - Out;
        float z1 = building.AnchorZ + building.Depth + Out;
        Vector3 center = building.Position;
        Vector3[] sides =
        {
            new(x0, 0f, center.Z),
            new(x1, 0f, center.Z),
            new(center.X, 0f, z0),
            new(center.X, 0f, z1)
        };
        return sides.MaxBy(side => side.DistanceTo(from));
    }

    private bool WalkToward(Vector3 to)
    {
        bool same = _walkedTo is Vector3 last && last.DistanceTo(to) < 0.01f;
        if (same && Sim.Player.Walking && Sim.Player.Target is Vector3 target && target.DistanceTo(_legTo) < 0.01f)
        {
            return true;
        }
        if (!same)
        {
            _walkedTo = to;
            _walkedFrom = float.PositiveInfinity;
            _routed = false;
        }
        Vector3 leg = to;
        if (!_routed)
        {
            float distance = Sim.Player.Position.DistanceTo(to);
            if (distance < _walkedFrom - WalkLegProgress)
            {
                _walkedFrom = distance;
                return WalkLeg(to);
            }
            _routed = true;
            _walkedFrom = float.PositiveInfinity;
        }
        (int X, int Z) cell = (Simulation.MapCellOf((int)MathF.Floor(to.X)), Simulation.MapCellOf((int)MathF.Floor(to.Z)));
        List<(int X, int Z)>? route = MapRoute.FromPlayer(Sim, cell);
        if (route is null || route.Count > _walkedFrom - 1)
        {
            _walkedTo = null;
            return false;
        }
        _walkedFrom = route.Count;
        if (route.Count > 2)
        {
            (int X, int Z) next = MapRoute.Waypoint(route, cell);
            leg = Simulation.MapCellCenter(next.X, next.Z);
        }
        return WalkLeg(leg);
    }

    private bool WalkLeg(Vector3 leg)
    {
        _legTo = leg;
        return Sim.WalkTo(leg.X, leg.Z);
    }

    /// <summary>How much nearer a leg of a long walk must get for the walk to go on.</summary>
    private const float WalkLegProgress = 4f;

    // How far was left when the current leg began: straight-line distance, or route cells once routed.
    private float _walkedFrom;
    private bool _routed;
    private Vector3 _legTo;
}
