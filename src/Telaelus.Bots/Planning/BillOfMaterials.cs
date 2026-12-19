using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Planning;

/// <summary>One building and level in the build list, with how many and why.</summary>
public sealed record BomBuilding(
    BuildingType Type,
    int Level,
    string Name,
    int Tier,
    int Count,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<ResourceAmount> Cost,
    double BuildingSeconds);

/// <summary>One research project the goal needs.</summary>
public sealed record BomProject(ResearchProject Project, string Name, int Tier, IReadOnlyList<ResourceAmount> Fee, float Work);

/// <summary>One made item: how many the chain needs, the cycles that make them, and who makes it.</summary>
public sealed record BomItem(
    ResourceType Resource,
    string Name,
    double Needed,
    int Cycles,
    double Made,
    string Maker,
    string Inputs);

/// <summary>One raw resource's total, split by where it goes.</summary>
public sealed record BomRaw(ResourceType Resource, string Name, double Goal, double Buildings, double Research, double Fuel)
{
    public double Total => Goal + Buildings + Research + Fuel;
}

/// <summary>One capacity type: the draws the build list makes and the providers listed for it.</summary>
public sealed record BomCapacity(
    CapacityType Type,
    float LargestDraw,
    string LargestDrawBy,
    float AllAtOnce,
    string Provider,
    int ProviderCount,
    float Supplied);

/// <summary>A floor on the time a goal takes with one of each building and one lab.</summary>
public sealed record BomTimeFloor(double ResearchSeconds, double BusiestBuildingSeconds, string BusiestBuilding)
{
    public double Floor => Math.Max(ResearchSeconds, BusiestBuildingSeconds);
}

/// <summary>
/// What a goal costs, worked out from the definitions alone: the buildings and research it needs
/// (the closure), how much of each item the chain makes, and the raw resources it all comes to. See
/// the Bots blueprint for the rules.
/// </summary>
public sealed record BillOfMaterials(
    string Goal,
    IReadOnlyList<ResourceType> Preferences,
    IReadOnlyList<BomBuilding> Buildings,
    IReadOnlyList<BomProject> Projects,
    IReadOnlyList<BomItem> Items,
    IReadOnlyList<BomRaw> Raw,
    IReadOnlyList<BomCapacity> Capacity,
    BomTimeFloor TimeFloor,
    IReadOnlyList<string> Notes)
{
    public static BillOfMaterials For(Goal goal)
    {
        return For(goal, InputPreferences.None);
    }

    public static BillOfMaterials For(Goal goal, InputPreferences preferences)
    {
        var closure = new Closure(goal, preferences);
        closure.Settle();
        return new Quantities(goal, preferences, closure).Build();
    }

    /// <summary>The goal's own amounts: the launch bill, or an item goal's count.</summary>
    internal static IReadOnlyList<ResourceAmount> GoalAmounts(Goal goal)
    {
        return goal switch
        {
            LaunchGoal => Simulation.LaunchCost,
            ItemGoal item => new[]
            {
                new ResourceAmount(item.Resource, item.Count)
            },
            _ => Array.Empty<ResourceAmount>()
        };
    }

    /// <summary>
    /// Rounds up to a whole number, after rounding away float noise (Coal's fuel speed is the float
    /// 1.3, so an exact 828 can come out as 828.00003).
    /// </summary>
    internal static double CeilWhole(double value)
    {
        return Math.Ceiling(Math.Round(value, 3));
    }

    /// <summary>The project that unlocks a building tier (2 and up).</summary>
    internal static ResearchProject UnlockProject(int tier)
    {
        return ResearchDefs.All.First(project => ResearchDefs.For(project).Unlocks == tier);
    }

    /// <summary>
    /// The goal's closure: every item, building (with a count), and project it needs, grown until
    /// nothing new is added.
    /// </summary>
    internal sealed class Closure
    {
        public readonly SortedSet<ResourceType> Items = new();
        public readonly SortedDictionary<BuildingKey, int> Buildings = new(KeyOrder.Instance);
        public readonly SortedSet<ResearchProject> Projects = new();

        private readonly Goal _goal;
        private readonly InputPreferences _preferences;
        private bool _changed;

        public Closure(Goal goal, InputPreferences preferences)
        {
            _goal = goal;
            _preferences = preferences;
        }

        public void Settle()
        {
            foreach (ResourceAmount amount in GoalAmounts(_goal))
            {
                AddItem(amount.Type);
            }
            switch (_goal)
            {
                case LaunchGoal:
                    AddBuilding(new BuildingKey(BuildingType.Shipyard, 1), 1);
                    break;
                case TierGoal tier:
                    for (int t = 2; t <= tier.Tier; t++)
                    {
                        AddProject(UnlockProject(t));
                    }
                    break;
                case BuildingGoal building:
                    AddBuilding(new BuildingKey(building.Type, building.Level), 1);
                    break;
            }

            do
            {
                _changed = false;
                foreach (ResourceType item in Items.ToList())
                {
                    AddForItem(item);
                }
                foreach (BuildingKey key in Buildings.Keys.ToList())
                {
                    AddForBuilding(key);
                }
                foreach (ResearchProject project in Projects.ToList())
                {
                    AddForProject(project);
                }
                SizeProviders();
                SizeStorage();
            }
            while (_changed);
        }

        /// <summary>The input a recipe takes for one of its inputs, by the preferences.</summary>
        public ResourceType ChosenInput(Recipe recipe, int index)
        {
            return _preferences.Choose(recipe.OptionsFor(index));
        }

        /// <summary>The fuel a burner takes, by the preferences.</summary>
        public ResourceType ChosenFuel(BuildingDef def)
        {
            return _preferences.Choose(def.Fuels);
        }

        private void AddForItem(ResourceType item)
        {
            if (CapacityResources.CapacityOf(item) is CapacityType capacity)
            {
                AddBuilding(Makers.ProviderOf(capacity), 1);
                return;
            }
            if (_preferences.Extracts(item))
            {
                AddBuilding(Makers.ExtractorFor(item), 1);
                return;
            }
            Maker maker = Makers.MakerOf(item);
            AddBuilding(maker.Building, 1);
            Recipe recipe = maker.Recipe;
            for (int i = 0; i < recipe.Inputs.Count; i++)
            {
                AddItem(ChosenInput(recipe, i));
            }
        }

        private void AddForBuilding(BuildingKey key)
        {
            BuildingDef def = key.Def;
            foreach (ResourceAmount cost in def.Cost)
            {
                AddItem(cost.Type);
            }
            if (ResearchDefs.UnlockingLevel(key.Type, key.Level) is ResearchProject levelProject)
            {
                AddProject(levelProject);
            }
            if (def.Tier > 1)
            {
                AddProject(UnlockProject(def.Tier));
            }
            foreach (CapacityType type in def.Draws.Keys)
            {
                AddBuilding(Makers.ProviderOf(type), 1);
            }
            if (def.BurnsFuel)
            {
                AddItem(ChosenFuel(def));
            }
        }

        private void AddForProject(ResearchProject project)
        {
            ResearchDef def = ResearchDefs.For(project);
            foreach (ResourceAmount fee in def.Fee)
            {
                AddItem(fee.Type);
            }
            foreach (ResearchProject prerequisite in def.Prerequisites)
            {
                AddProject(prerequisite);
            }
            if (def.Tier > 1)
            {
                AddProject(UnlockProject(def.Tier));
            }
            AddBuilding(new BuildingKey(BuildingType.ResearchLab, 1), 1);
        }

        /// <summary>
        /// Enough of each capacity type's provider to run the largest single consumer of it (plus one
        /// Research Lab for Power when research is needed): every building can run, one at a time.
        /// </summary>
        private void SizeProviders()
        {
            foreach (CapacityType type in Enum.GetValues<CapacityType>())
            {
                float largest = Buildings.Keys.Select(key => key.Def.Draw(type)).DefaultIfEmpty(0f).Max();
                if (largest <= 0f)
                {
                    continue;
                }
                if (type == CapacityType.Power && Projects.Count > 0)
                {
                    largest += new BuildingKey(BuildingType.ResearchLab, 1).Def.Draw(CapacityType.Power);
                }
                BuildingKey provider = Makers.ProviderOf(type);
                AddBuilding(provider, (int)CeilWhole(largest / provider.Def.Supply(type)));
            }
        }

        /// <summary>The fewest class stores and Warehouses that hold the most that must sit in storage at once.</summary>
        private void SizeStorage()
        {
            var perType = new Dictionary<ResourceType, double>();
            double cargo = 0;
            foreach (IReadOnlyList<ResourceAmount> batch in Batches())
            {
                double batchCargo = 0;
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

            var stores = new Dictionary<StorageClass, int>();
            foreach ((ResourceType type, double most) in perType)
            {
                ResourceStorage storage = ResourceDefs.For(type).Storage;
                int needed = (int)CeilWhole(Math.Max(0, most - storage.HqBase) / storage.ClassStep);
                stores[storage.Class] = Math.Max(stores.GetValueOrDefault(storage.Class), needed);
            }
            foreach ((StorageClass storageClass, int count) in stores)
            {
                if (count > 0)
                {
                    AddBuilding(Makers.StoreFor(storageClass), count);
                }
            }

            float hqPool = BuildingDefs.For(BuildingType.Hq).CargoPool;
            BuildingKey warehouse = Makers.CargoStore();
            int warehouses = (int)CeilWhole(Math.Max(0, cargo - hqPool) / warehouse.Def.CargoPool);
            if (warehouses > 0)
            {
                AddBuilding(warehouse, warehouses);
            }
        }

        /// <summary>Every set of amounts that must sit in storage together: the goal, each cost, each fee, each recipe's inputs.</summary>
        private IEnumerable<IReadOnlyList<ResourceAmount>> Batches()
        {
            yield return GoalAmounts(_goal);
            foreach (BuildingKey key in Buildings.Keys)
            {
                yield return key.Def.Cost;
            }
            foreach (ResearchProject project in Projects)
            {
                yield return ResearchDefs.For(project).Fee;
            }
            foreach (ResourceType item in Items)
            {
                if (_preferences.IsRaw(item))
                {
                    continue;
                }
                Recipe recipe = Makers.MakerOf(item).Recipe;
                var inputs = new List<ResourceAmount>();
                for (int i = 0; i < recipe.Inputs.Count; i++)
                {
                    inputs.Add(new ResourceAmount(ChosenInput(recipe, i), recipe.Inputs[i].Amount));
                }
                yield return inputs;
            }
        }

        private void AddItem(ResourceType item)
        {
            if (Items.Add(item))
            {
                _changed = true;
            }
        }

        private void AddProject(ResearchProject project)
        {
            if (Projects.Add(project))
            {
                _changed = true;
            }
        }

        private void AddBuilding(BuildingKey key, int count)
        {
            if (Buildings.GetValueOrDefault(key) < count)
            {
                Buildings[key] = count;
                _changed = true;
            }
        }
    }

    /// <summary>Orders buildings by tier, then type, then level.</summary>
    internal sealed class KeyOrder : IComparer<BuildingKey>
    {
        public static readonly KeyOrder Instance = new();

        public int Compare(BuildingKey a, BuildingKey b)
        {
            int byTier = a.Def.Tier.CompareTo(b.Def.Tier);
            if (byTier != 0)
            {
                return byTier;
            }
            int byType = a.Type.CompareTo(b.Type);
            return byType != 0 ? byType : a.Level.CompareTo(b.Level);
        }
    }

    /// <summary>Demand flowing down a settled closure into items, cycles, raw totals, and the report.</summary>
    private sealed class Quantities
    {
        private readonly Goal _goal;
        private readonly InputPreferences _preferences;
        private readonly Closure _closure;
        private readonly List<ResourceType> _order;

        public Quantities(Goal goal, InputPreferences preferences, Closure closure)
        {
            _goal = goal;
            _preferences = preferences;
            _closure = closure;
            _order = ConsumersFirst();
        }

        public BillOfMaterials Build()
        {
            var goalDemand = new Dictionary<ResourceType, double>();
            Add(goalDemand, GoalAmounts(_goal), 1);
            var buildingDemand = new Dictionary<ResourceType, double>(goalDemand);
            foreach ((BuildingKey key, int count) in _closure.Buildings)
            {
                Add(buildingDemand, key.Def.Cost, count);
            }
            var researchDemand = new Dictionary<ResourceType, double>(buildingDemand);
            foreach (ResearchProject project in _closure.Projects)
            {
                Add(researchDemand, ResearchDefs.For(project).Fee, 1);
            }

            // Cumulative runs, each rounded up once per item, so each column is a whole number and
            // the columns add up to the total.
            Run goalRun = Flow(goalDemand);
            Run buildingRun = Flow(buildingDemand);
            Run researchRun = Flow(researchDemand);
            Run fullRun = WithFuel(researchDemand);

            return new BillOfMaterials(
                _goal.ToString(),
                _preferences.Preferred,
                BuildList(fullRun),
                ProjectList(),
                ItemList(fullRun),
                RawList(goalRun, buildingRun, researchRun, fullRun, _preferences),
                CapacityList(),
                TimeFloor(fullRun),
                new[]
                {
                    "Burner Generator fuel is not included: it depends on how long things run.",
                    "Material Transfer, Depots, hubs, roads, and speed research are not included: the minimal path collects by hand next to the HQ.",
                    "Hand gathering is not counted: every raw resource is shown as worked by its extractor."
                });
        }

        private sealed record Run(Dictionary<ResourceType, double> Needed, Dictionary<ResourceType, int> Cycles);

        /// <summary>Demand plus the fuel its fire cycles burn, repeated until the fuel stops changing.</summary>
        private Run WithFuel(Dictionary<ResourceType, double> demand)
        {
            var fuel = new Dictionary<ResourceType, double>();
            for (int pass = 0; pass < 16; pass++)
            {
                var total = new Dictionary<ResourceType, double>(demand);
                foreach ((ResourceType type, double amount) in fuel)
                {
                    total[type] = total.GetValueOrDefault(type) + amount;
                }
                Run run = Flow(total);
                Dictionary<ResourceType, double> burned = FuelBurned(run);
                if (burned.Count == fuel.Count && burned.All(pair => fuel.GetValueOrDefault(pair.Key) == pair.Value))
                {
                    return run;
                }
                fuel = burned;
            }
            throw new InvalidOperationException("fuel demand did not settle");
        }

        /// <summary>Each fire-burning processor's cycle seconds over its fuel's speed and burn time, rounded up per building and fuel.</summary>
        private Dictionary<ResourceType, double> FuelBurned(Run run)
        {
            var seconds = new Dictionary<(BuildingKey Building, ResourceType Fuel), double>();
            foreach ((ResourceType item, int cycles) in run.Cycles)
            {
                Maker maker = Makers.MakerOf(item);
                BuildingDef def = maker.Building.Def;
                if (!def.BurnsFuel || def.IsProvider)
                {
                    continue;
                }
                ResourceType fuel = _closure.ChosenFuel(def);
                var key = (maker.Building, fuel);
                seconds[key] = seconds.GetValueOrDefault(key) + cycles * maker.Recipe.CycleTime;
            }
            var burned = new Dictionary<ResourceType, double>();
            foreach (((BuildingKey _, ResourceType fuel), double total) in seconds)
            {
                ResourceDef def = ResourceDefs.For(fuel);
                double units = CeilWhole(total / def.FuelSpeed / (def.BurnSeconds ?? 1f));
                burned[fuel] = burned.GetValueOrDefault(fuel) + units;
            }
            return burned;
        }

        /// <summary>Demand flowing down the item graph: each made item's total turned into whole cycles once.</summary>
        private Run Flow(Dictionary<ResourceType, double> demand)
        {
            var needed = new Dictionary<ResourceType, double>(demand);
            var cycles = new Dictionary<ResourceType, int>();
            foreach (ResourceType item in _order)
            {
                double amount = needed.GetValueOrDefault(item);
                if (amount <= 0)
                {
                    continue;
                }
                Recipe recipe = Makers.MakerOf(item).Recipe;
                int count = (int)CeilWhole(amount / recipe.Outputs[0].Amount);
                cycles[item] = count;
                for (int i = 0; i < recipe.Inputs.Count; i++)
                {
                    ResourceType input = _closure.ChosenInput(recipe, i);
                    needed[input] = needed.GetValueOrDefault(input) + count * recipe.Inputs[i].Amount;
                }
            }
            return new Run(needed, cycles);
        }

        /// <summary>The made items in the closure, each before every item it is made from.</summary>
        private List<ResourceType> ConsumersFirst()
        {
            var postOrder = new List<ResourceType>();
            var state = new Dictionary<ResourceType, bool>();
            var path = new List<ResourceType>();

            void Visit(ResourceType item)
            {
                if (state.TryGetValue(item, out bool done))
                {
                    if (!done)
                    {
                        int start = path.IndexOf(item);
                        throw new InvalidOperationException(
                            "the item graph has a loop: " + string.Join(" -> ", path.Skip(start).Append(item).Select(Names.Of)));
                    }
                    return;
                }
                state[item] = false;
                path.Add(item);
                Recipe recipe = Makers.MakerOf(item).Recipe;
                for (int i = 0; i < recipe.Inputs.Count; i++)
                {
                    ResourceType input = _closure.ChosenInput(recipe, i);
                    if (!_preferences.IsRaw(input))
                    {
                        Visit(input);
                    }
                }
                path.RemoveAt(path.Count - 1);
                state[item] = true;
                postOrder.Add(item);
            }

            foreach (ResourceType item in _closure.Items)
            {
                if (!_preferences.IsRaw(item))
                {
                    Visit(item);
                }
            }
            postOrder.Reverse();
            return postOrder;
        }

        private List<BomBuilding> BuildList(Run run)
        {
            var seconds = new Dictionary<BuildingKey, double>();
            var makes = new Dictionary<BuildingKey, List<string>>();
            var works = new Dictionary<BuildingKey, List<string>>();
            foreach (ResourceType item in _closure.Items)
            {
                BuildingKey key;
                double work;
                if (CapacityResources.CapacityOf(item) is not null)
                {
                    continue;
                }
                if (_preferences.Extracts(item))
                {
                    key = Makers.ExtractorFor(item);
                    work = run.Needed.GetValueOrDefault(item) * key.Def.UnitSeconds(item) / key.Def.Speed;
                    Add(works, key, Names.Of(item));
                }
                else
                {
                    Maker maker = Makers.MakerOf(item);
                    key = maker.Building;
                    work = run.Cycles.GetValueOrDefault(item) * maker.Recipe.CycleTime;
                    Add(makes, key, Names.Of(item));
                }
                seconds[key] = seconds.GetValueOrDefault(key) + work;
            }

            var list = new List<BomBuilding>();
            foreach ((BuildingKey key, int count) in _closure.Buildings)
            {
                var reasons = new List<string>();
                if (works.TryGetValue(key, out List<string>? worked))
                {
                    reasons.Add("works " + string.Join(", ", worked));
                }
                if (makes.TryGetValue(key, out List<string>? made))
                {
                    reasons.Add("makes " + string.Join(", ", made));
                }
                BuildingDef def = key.Def;
                foreach (CapacityType type in def.Supplies.Keys)
                {
                    reasons.Add($"supplies {type}");
                }
                if (def.Storage == StorageRole.ClassStore)
                {
                    reasons.Add($"stores {def.StoresClass}");
                }
                if (def.Storage == StorageRole.Warehouse)
                {
                    reasons.Add("adds Cargo space");
                }
                if (def.Researches)
                {
                    reasons.Add("runs research");
                }
                if ((_goal is LaunchGoal && key.Type == BuildingType.Shipyard)
                    || (_goal is BuildingGoal goal && goal.Type == key.Type && goal.Level == key.Level))
                {
                    reasons.Add("the goal");
                }
                list.Add(new BomBuilding(key.Type, key.Level, key.Name, def.Tier, count, reasons, def.Cost, seconds.GetValueOrDefault(key)));
            }
            return list;
        }

        private List<BomProject> ProjectList()
        {
            var ordered = new List<ResearchProject>();
            var placed = new HashSet<ResearchProject>();
            IEnumerable<ResearchProject> byTree = _closure.Projects
                .OrderBy(project => ResearchDefs.For(project).Tier)
                .ThenBy(project => ResearchDefs.For(project).Column)
                .ThenBy(project => ResearchDefs.For(project).Row)
                .ThenBy(project => project);

            void Place(ResearchProject project)
            {
                if (!placed.Add(project))
                {
                    return;
                }
                foreach (ResearchProject prerequisite in ResearchDefs.For(project).Prerequisites)
                {
                    Place(prerequisite);
                }
                ordered.Add(project);
            }

            foreach (ResearchProject project in byTree)
            {
                Place(project);
            }
            return ordered
                .Select(project =>
                {
                    ResearchDef def = ResearchDefs.For(project);
                    return new BomProject(project, def.Name, def.Tier, def.Fee, def.Work);
                })
                .ToList();
        }

        private List<BomItem> ItemList(Run run)
        {
            var list = new List<BomItem>();
            foreach (ResourceType item in _order.AsEnumerable().Reverse())
            {
                if (!run.Cycles.TryGetValue(item, out int cycles))
                {
                    continue;
                }
                Maker maker = Makers.MakerOf(item);
                Recipe recipe = maker.Recipe;
                var inputs = new List<string>();
                for (int i = 0; i < recipe.Inputs.Count; i++)
                {
                    ResourceType chosen = _closure.ChosenInput(recipe, i);
                    string text = $"{recipe.Inputs[i].Amount:0.##} {Names.Of(chosen)}";
                    IReadOnlyList<ResourceType> options = recipe.OptionsFor(i);
                    if (options.Count > 1)
                    {
                        text += " (or " + string.Join(" or ", options.Where(option => option != chosen).Select(Names.Of)) + ")";
                    }
                    inputs.Add(text);
                }
                BuildingDef def = maker.Building.Def;
                if (def.BurnsFuel && !def.IsProvider)
                {
                    ResourceType fuel = _closure.ChosenFuel(def);
                    string others = string.Join(" or ", def.Fuels.Where(option => option != fuel).Select(Names.Of));
                    inputs.Add($"fuel {Names.Of(fuel)}" + (others.Length > 0 ? $" (or {others})" : ""));
                }
                list.Add(new BomItem(
                    item,
                    Names.Of(item),
                    run.Needed.GetValueOrDefault(item),
                    cycles,
                    cycles * recipe.Outputs[0].Amount,
                    maker.Building.Name,
                    inputs.Count == 0 ? "nothing" : string.Join(", ", inputs)));
            }
            return list;
        }

        private static List<BomRaw> RawList(Run goal, Run buildings, Run research, Run full, InputPreferences preferences)
        {
            var list = new List<BomRaw>();
            foreach (ResourceType type in Enum.GetValues<ResourceType>())
            {
                if (!preferences.Extracts(type))
                {
                    continue;
                }
                double total = full.Needed.GetValueOrDefault(type);
                if (total <= 0)
                {
                    continue;
                }
                double g = goal.Needed.GetValueOrDefault(type);
                double b = buildings.Needed.GetValueOrDefault(type);
                double r = research.Needed.GetValueOrDefault(type);
                list.Add(new BomRaw(type, Names.Of(type), g, b - g, r - b, total - r));
            }
            return list;
        }

        private List<BomCapacity> CapacityList()
        {
            var list = new List<BomCapacity>();
            foreach (CapacityType type in Enum.GetValues<CapacityType>())
            {
                float largest = 0f;
                string by = "";
                float all = 0f;
                foreach ((BuildingKey key, int count) in _closure.Buildings)
                {
                    float draw = key.Def.Draw(type);
                    all += draw * count;
                    if (draw > largest)
                    {
                        largest = draw;
                        by = key.Name;
                    }
                }
                if (all <= 0f)
                {
                    continue;
                }
                BuildingKey provider = Makers.ProviderOf(type);
                int providers = _closure.Buildings.GetValueOrDefault(provider);
                list.Add(new BomCapacity(type, largest, by, all, provider.Name, providers, providers * provider.Def.Supply(type)));
            }
            return list;
        }

        private BomTimeFloor TimeFloor(Run run)
        {
            double research = _closure.Projects.Sum(project => (double)ResearchDefs.For(project).Work);
            BomBuilding? busiest = BuildList(run).OrderByDescending(building => building.BuildingSeconds).FirstOrDefault();
            return new BomTimeFloor(research, busiest?.BuildingSeconds ?? 0, busiest?.Name ?? "");
        }

        private static void Add(Dictionary<ResourceType, double> demand, IEnumerable<ResourceAmount> amounts, int times)
        {
            foreach (ResourceAmount amount in amounts)
            {
                demand[amount.Type] = demand.GetValueOrDefault(amount.Type) + amount.Amount * times;
            }
        }

        private static void Add(Dictionary<BuildingKey, List<string>> reasons, BuildingKey key, string reason)
        {
            if (!reasons.TryGetValue(key, out List<string>? list))
            {
                list = new List<string>();
                reasons[key] = list;
            }
            list.Add(reason);
        }
    }
}
