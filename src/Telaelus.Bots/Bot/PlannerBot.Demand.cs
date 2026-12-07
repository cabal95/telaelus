using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Bots.Planning;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>How a build attempt went.</summary>
public enum BuildResult
{
    Placed,
    Waiting,
    Blocked
}

/// <summary>Where a building should go: a fixed spot, or a search around a center with a test.</summary>
public sealed record PlaceRequest(Vector3 Center, float Radius, Func<Spot, Vector3, bool>? Accept = null, Spot? Fixed = null,
    ResourceField? Field = null, (int X, int Z)? SandCell = null);

public sealed partial class PlannerBot
{
    private readonly Dictionary<(ResourceType, bool), ResourceField> _fieldChoice = new();
    private List<(Building Building, ResourceType Type)>? _worked;
    private static readonly float[] GeneralRadii =
    {
        30f,
        40f,
        60f,
        80f
    };

    // ---- Demand -----------------------------------------------------------------------------

    /// <summary>
    /// Works toward having an amount of a resource in storage: a made item's maker stands and
    /// holds it, with its inputs demanded in turn; a deposit has an online extractor on a field of
    /// it (exploring for one, or harvesting by hand to afford the first). A loop back to a resource
    /// already being worked (the first Lumber Camp's Wood) is harvested by hand.
    /// </summary>
    private void Demand(ResourceType type, float amount)
    {
        if (amount <= 0f)
        {
            return;
        }
        AddWant(type, amount);
        float have = Stock(type);
        if (have >= amount - 0.01f || CapacityResources.CapacityOf(type) is not null)
        {
            return;
        }
        if (!_visiting.Add(type))
        {
            HandHarvest(type);
            return;
        }
        try
        {
            if (Preferences.Extracts(type))
            {
                DemandDeposit(type);
            }
            else
            {
                DemandMade(type, amount - have);
            }
        }
        finally
        {
            _visiting.Remove(type);
        }
    }

    private void DemandDeposit(ResourceType type)
    {
        if (ExtractorsOf(type).Any())
        {
            return;
        }
        PlaceExtractor(Makers.ExtractorFor(type), type, $"works {Names.Of(type)}");
    }

    /// <summary>Places an extractor beside a field of the deposit (exploring when none is known).</summary>
    private void PlaceExtractor(BuildingKey key, ResourceType type, string why)
    {
        if (FieldFor(type, unworked: true) is not ResourceField field)
        {
            Explore(type);
            return;
        }
        BuildAt(key, ExtractorRequest(key, field), why);
    }

    private void DemandMade(ResourceType type, float shortBy)
    {
        List<Building> makers = MakersOf(type);
        Maker maker = Makers.MakerOf(type);
        if (makers.Count == 0)
        {
            Build(maker.Building, null, $"makes {Names.Of(type)}");
            return;
        }
        bool making = EnsureMaking(makers, type);
        // A second maker only helps while the others are busy making something else.
        bool busy = makers.All(b => Sim.BuildingStatusOf(b).State == BuildingState.Working);
        TrackOverbuild(type, making || !busy, maker.Building, makers.Count);

        Recipe recipe = maker.Recipe;
        int cycles = Math.Clamp((int)Math.Ceiling(shortBy / Simulation.PerCycle(recipe)), 1, MaxBatchCycles);
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            IReadOnlyList<ResourceType> options = recipe.OptionsFor(i);
            float need = recipe.Inputs[i].Amount * cycles;
            if (options.Count > 1 && options.Any(o => Stock(o) >= recipe.Inputs[i].Amount))
            {
                // On Auto the building takes whichever option is at hand.
                AddWant(Preferences.Choose(options), need);
                continue;
            }
            Demand(Preferences.Choose(options), need);
        }
        BuildingDef def = makers[0].Def;
        if (def.BurnsFuel && !def.IsProvider)
        {
            DemandFuel(def, makers.Any(b => Sim.BuildingStatusOf(b).IdleReason == "Waiting for fuel"));
        }
    }

    /// <summary>
    /// A burner's fuel: its chosen fuel, wanted in a small batch. When it is waiting for fuel and
    /// the chosen one has no source yet, Wood (any fire burns the best at hand).
    /// </summary>
    private void DemandFuel(BuildingDef def, bool waiting)
    {
        ResourceType chosen = Preferences.Choose(def.Fuels);
        if (waiting && Stock(chosen) < 1f && !HasSource(chosen) && def.Fuels.Contains(ResourceType.Wood))
        {
            Demand(ResourceType.Wood, FuelBatch);
            return;
        }
        Demand(chosen, FuelBatch);
    }

    private bool HasSource(ResourceType type)
    {
        return Preferences.Extracts(type) ? ExtractorsOf(type).Any() : MakersOf(type).Count > 0;
    }

    /// <summary>
    /// Sets the makers to make the item where it is their turn: a maker keeps the recipe it holds
    /// while that item is still short, otherwise takes the short item the earliest need wants.
    /// Returns whether any maker is set to it.
    /// </summary>
    private bool EnsureMaking(List<Building> makers, ResourceType type)
    {
        bool any = false;
        foreach (Building building in makers)
        {
            int index = RecipeIndexOf(building, type);
            int chosen = ChosenRecipe(building, type);
            if (chosen != index)
            {
                continue;
            }
            any = true;
            if (!building.Built)
            {
                // It takes its orders once built; until then it counts as coming.
                continue;
            }
            Recipe recipe = building.Recipes[index];
            float limit = Stock(type) + Sim.RoomFor(type);
            int target = (int)Math.Max(Simulation.PerCycle(recipe), Math.Min(Math.Ceiling(WantOf(type)), Math.Floor(limit)));
            if (building.Queues)
            {
                if (building.Hold is not HoldOrder hold || hold.RecipeIndex != index || hold.Target < target)
                {
                    _context.Act("hold", $"{building.Def.Name} {Names.Of(type)} {target}", () => Sim.SetHold(building.Id, index, target));
                }
            }
            else if (building.Recipes.Count > 1 && building.RecipeIndex != index && building.PendingRecipe != index)
            {
                _context.Act("recipe", $"{building.Def.Name} {Names.Of(type)}", () => Sim.SetRecipe(building.Id, index));
            }
        }
        return any;
    }

    private static int RecipeIndexOf(Building building, ResourceType type)
    {
        for (int i = 0; i < building.Recipes.Count; i++)
        {
            if (building.Recipes[i].Outputs[0].Type == type)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Which recipe a maker should be on, given what is short: its current one while short, else the earliest wanted.</summary>
    private int ChosenRecipe(Building building, ResourceType demanded)
    {
        int current = building.Hold?.RecipeIndex ?? (building.Queues ? -1 : building.PendingRecipe ?? building.RecipeIndex);
        int own = RecipeIndexOf(building, demanded);
        if (current >= 0 && own >= 0 && own != current && Consumes(building.Recipes[current], demanded)
            && Sim.RoomFor(demanded) >= Simulation.PerCycle(building.Recipes[own]))
        {
            // Its recipe waits on an input it can make itself (Copper Wire for Circuits): make the input first.
            return own;
        }
        int best = -1;
        int bestOrder = int.MaxValue;
        for (int i = 0; i < building.Recipes.Count; i++)
        {
            ResourceType output = building.Recipes[i].Outputs[0].Type;
            bool shortNow = output == demanded || WaitedOn(output);
            if (!shortNow || Sim.RoomFor(output) < Simulation.PerCycle(building.Recipes[i]))
            {
                continue;
            }
            if (i == current)
            {
                return i;
            }
            int order = output == demanded ? Math.Min(OrderOf(output), _wants.Count) : OrderOf(output);
            if (current < 0 && MadeElsewhere(building, output))
            {
                // A maker taking up work puts what no other maker is making first.
                order += 1_000_000;
            }
            if (order < bestOrder)
            {
                bestOrder = order;
                best = i;
            }
        }
        return best;
    }

    private static bool Consumes(Recipe recipe, ResourceType input)
    {
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            if (recipe.OptionsFor(i).Contains(input))
            {
                return true;
            }
        }
        return false;
    }

    private bool MadeElsewhere(Building building, ResourceType output)
    {
        return Sim.Buildings.Any(b => b.Id != building.Id && b.Hold is HoldOrder hold && b.Recipes[hold.RecipeIndex].Outputs[0].Type == output);
    }

    /// <summary>An item that has waited behind other recipes on all its makers for a while gets another maker.</summary>
    private void TrackOverbuild(ResourceType type, bool making, BuildingKey maker, int count)
    {
        if (making)
        {
            _overbuildSince.Remove(type);
            return;
        }
        if (!_overbuildSince.TryGetValue(type, out double since))
        {
            _overbuildSince[type] = _context.Time;
            return;
        }
        if (_context.Time - since >= Settings.OverbuildMinutes * 60 && count < Settings.MaxMakersPerResource
            && Build(maker, null, $"second maker of {Names.Of(type)}") == BuildResult.Placed)
        {
            _overbuildSince.Remove(type);
        }
    }

    private void HandHarvest(ResourceType type)
    {
        if (!ResourceDefs.For(type).HandHarvestable)
        {
            return;
        }
        if (FieldFor(type, unworked: false) is ResourceField field)
        {
            Claim(new HarvestTask(field, BootstrapHarvestPriority));
        }
        else
        {
            Explore(type);
        }
    }

    // ---- Research ---------------------------------------------------------------------------

    private void DemandProject(ResearchProject project)
    {
        if (Sim.IsResearched(project) || Sim.ActiveResearch == project)
        {
            return;
        }
        ResearchDef def = ResearchDefs.For(project);
        foreach (ResearchProject prerequisite in def.Prerequisites)
        {
            if (!Sim.IsResearched(prerequisite))
            {
                DemandProject(prerequisite);
                return;
            }
        }
        if (def.Tier > Sim.UnlockedTier)
        {
            DemandProject(BillOfMaterials.UnlockProject(def.Tier));
            return;
        }
        if (!Sim.Buildings.Any(b => b.Def.Researches))
        {
            Build(new BuildingKey(BuildingType.ResearchLab, 1), null, "runs research");
            return;
        }
        if (!Sim.ResearchFeePaid(project))
        {
            foreach (ResourceAmount fee in def.Fee)
            {
                Demand(fee.Type, fee.Amount);
            }
        }
        if (Sim.ActiveResearch is null && Sim.CanStartResearch(project))
        {
            _context.Act("research", def.Name, () => Sim.StartResearch(project));
        }
    }

    // ---- Exploring and falling back ---------------------------------------------------------

    private void Explore(ResourceType type)
    {
        if (!_searchingSince.TryGetValue(type, out double since))
        {
            since = _context.Time;
            _searchingSince[type] = since;
        }
        // A player who has searched a while for something another option can replace switches to it.
        if (_context.Time - since >= Settings.FallbackSearchMinutes * 60
            && TryFallback(type, $"{Names.Of(type)} not found after {Settings.FallbackSearchMinutes:0} minutes of exploring"))
        {
            return;
        }
        if (_task is not null && _task.Priority >= ExplorePriority)
        {
            return;
        }
        if (_explorer.Next(Sim, Known, HomeCell, Settings.MaxExploreRadius) is Vector3 to)
        {
            Claim(new ExploreTask(to));
            return;
        }
        SetBlocker($"{Names.Of(type)} not found within {Settings.MaxExploreRadius} map cells");
        TryFallback(type, $"{Names.Of(type)} not found within {Settings.MaxExploreRadius} map cells");
    }

    private bool TryFallback(ResourceType type, string reason)
    {
        if (Fallback.Instead(type, Preferences, Sim, CanSource) is ResourceType instead)
        {
            Preferences = Preferences.With(instead);
            _context.Recorder.Milestone($"{Names.Of(type)} to {Names.Of(instead)}", reason);
            Replan();
            return true;
        }
        // A maker that waits for a tier the player has not opened is no way out yet.
        if (Fallback.MakeInstead(type, Preferences, key => Sim.UnlockedTier >= key.Def.Tier && Sim.IsUnlocked(key.Type, key.Level), CanSource))
        {
            Preferences = Preferences.Making(type);
            _context.Recorder.Milestone($"{Names.Of(type)} to {Makers.MakerOf(type).Building.Name}", reason);
            Replan();
            return true;
        }
        return false;
    }

    /// <summary>Whether an option can be sourced: a deposit discovered with a field explored, or a made item whose raw inputs can.</summary>
    private bool CanSource(ResourceType type)
    {
        if (Preferences.Extracts(type))
        {
            return Sim.IsDiscovered(type) && FieldFor(type, unworked: false) is not null;
        }
        Maker maker = Makers.MakerOf(type);
        for (int i = 0; i < maker.Recipe.Inputs.Count; i++)
        {
            ResourceType input = Preferences.Choose(maker.Recipe.OptionsFor(i));
            if (input == type || !CanSource(input))
            {
                return false;
            }
        }
        return true;
    }

    // ---- Building ---------------------------------------------------------------------------

    /// <summary>
    /// Builds one of a building and level: unlocking it first, upgrading a building a level below
    /// when one stands (not for extractors), demanding a missing cost, providing capacity for its
    /// draw first, and finding a spot (with hubs out to it when it is beyond the network).
    /// </summary>
    private BuildResult Build(BuildingKey key, PlaceRequest? request, string why)
    {
        if (request is null && key.Def.IsExtractor)
        {
            ResourceType deposit = key.Def.Works.FirstOrDefault(r => _plan.RawNeeded.Contains(r) && FieldFor(r, unworked: true) is not null);
            if (FieldFor(deposit, unworked: true) is ResourceField field)
            {
                request = ExtractorRequest(key, field);
            }
            else
            {
                Explore(deposit);
                return BuildResult.Waiting;
            }
        }
        return BuildAt(key, request, why);
    }

    private BuildResult BuildAt(BuildingKey key, PlaceRequest? request, string why)
    {
        if (!_building.Add(key))
        {
            return BuildResult.Waiting;
        }
        try
        {
            return BuildNow(key, request, why);
        }
        finally
        {
            _building.Remove(key);
        }
    }

    private BuildResult BuildNow(BuildingKey key, PlaceRequest? request, string why)
    {
        BuildingDef def = key.Def;
        if (!Sim.IsUnlocked(key.Type, key.Level))
        {
            if (def.Tier > Sim.UnlockedTier)
            {
                DemandProject(BillOfMaterials.UnlockProject(def.Tier));
            }
            else if (ResearchDefs.UnlockingLevel(key.Type, key.Level) is ResearchProject levelProject)
            {
                DemandProject(levelProject);
            }
            return BuildResult.Waiting;
        }

        Building? lower = key.Level > 1 && !def.IsExtractor
            ? Sim.Buildings.Where(b => b.Type == key.Type && b.Level == key.Level - 1).OrderBy(b => b.Id).FirstOrDefault()
            : null;
        IReadOnlyList<ResourceAmount> price = lower is not null ? Sim.UpgradePrice(lower) : def.Cost;
        bool short_ = false;
        foreach (ResourceAmount cost in price)
        {
            if (Stock(cost.Type) < cost.Amount - 0.01f)
            {
                short_ = true;
                Demand(cost.Type, cost.Amount);
            }
        }
        if (short_)
        {
            return BuildResult.Waiting;
        }
        foreach ((CapacityType type, float draw) in def.Draws.OrderBy(pair => pair.Key))
        {
            float already = lower?.Def.Draw(type) ?? 0f;
            if (!CapacityFits(type, draw - already))
            {
                BuildProvider(type, forShortfall: false, null);
                return BuildResult.Waiting;
            }
        }
        if (lower is not null)
        {
            if (!_context.CanAct)
            {
                return BuildResult.Waiting;
            }
            return _context.Act("upgrade", $"{lower.Def.Name} to {def.Name} ({why})", () => Sim.TryUpgrade(lower.Id))
                ? BuildResult.Placed
                : BuildResult.Waiting;
        }

        Spot? spot = FindSpot(key, request, why);
        if (spot is not Spot found)
        {
            return BuildResult.Blocked;
        }
        if (!_context.CanAct)
        {
            return BuildResult.Waiting;
        }
        bool placed = _context.Act("place", $"{def.Name} at {found.X},{found.Z} ({why})",
            () => Sim.TryPlaceBuilding(key.Type, found.X, found.Z, found.Facing, key.Level));
        return placed ? BuildResult.Placed : BuildResult.Waiting;
    }

    /// <summary>
    /// A spot for a building: online near its center if one fits, widening the search; else an
    /// offline spot, toward which a hub is placed (null this think: the hub comes first).
    /// </summary>
    private Spot? FindSpot(BuildingKey key, PlaceRequest? request, string why)
    {
        if (request?.Fixed is Spot fixedSpot)
        {
            return fixedSpot;
        }
        // A search that found nothing waits a while before the next (searches are wide and costly).
        if (request?.Field is null && _noSpotKeyUntil.TryGetValue(key, out double retry) && _context.Time < retry)
        {
            SetBlocker($"no spot for {key.Name} ({why})");
            ExploreForSpot(key);
            return null;
        }
        IEnumerable<PlaceRequest> searches = request is not null
            ? new[]
            {
                request
            }
            : SearchesFor(key);
        Spot? offline = null;
        PlaceRequest? offlineSearch = null;
        foreach (PlaceRequest search in searches)
        {
            if (Placement.Find(Sim, _context.Random, key.Type, search.Center, search.Radius, requireOnline: true, search.Accept) is Spot online)
            {
                return online;
            }
            offline ??= Placement.Find(Sim, _context.Random, key.Type, search.Center, search.Radius, requireOnline: false, search.Accept);
            if (offline is not null)
            {
                offlineSearch = search;
                break;
            }
            if (search.SandCell is (int x, int z))
            {
                // Nothing fits beside this Sand at all: the next search looks beside other Sand.
                _sandUntil[(x, z)] = double.PositiveInfinity;
            }
        }
        if (offline is Spot target && ExtendNetwork(key.Def.Center(target.X, target.Z, target.Facing), Footprint(key.Def, target)))
        {
            return null;
        }
        if (offlineSearch?.SandCell is (int sx, int sz))
        {
            // The network could not reach it: other Sand first, this again after a while.
            _sandUntil[(sx, sz)] = _context.Time + NoSpotSeconds;
        }
        SetBlocker($"no spot for {key.Name} ({why})");
        if (request?.Field is ResourceField field)
        {
            // No extractor fits beside this field: try the next one. Ground nothing can stand on
            // (Mud all round) never changes, so that field is given up for good; one the network
            // could not reach is tried again after a while.
            _noSpotUntil[field.Id] = offline is null ? double.PositiveInfinity : _context.Time + NoSpotSeconds;
        }
        else
        {
            _noSpotKeyUntil[key] = _context.Time + NoSpotKeySeconds;
            ExploreForSpot(key);
        }
        return null;
    }

    /// <summary>A building that needs Sand under it, or water beside it, and found no spot sends the player looking for more.</summary>
    private void ExploreForSpot(BuildingKey key)
    {
        switch (key.Def.Placement)
        {
            case Telaelus.Sim.Placement.OnSand:
                Explore(ResourceType.Sand);
                break;
            case Telaelus.Sim.Placement.FacingWater:
                Explore(ResourceType.Water);
                break;
        }
    }

    private IEnumerable<PlaceRequest> SearchesFor(BuildingKey key)
    {
        Vector3 home = Hq.Position;
        if (key.Def.Placement == Telaelus.Sim.Placement.OnSand && Sim.World.Fog)
        {
            return SandSearches();
        }
        bool special = key.Def.Placement != Telaelus.Sim.Placement.Standard;
        IEnumerable<float> radii = special
            ? new[]
            {
                40f,
                80f,
                120f,
                160f
            }
            : GeneralRadii;
        return radii.Select(radius => new PlaceRequest(home, radius));
    }

    /// <summary>
    /// A building on Sand looks beside the Sand the player has seen, nearest the HQ first: small
    /// searches around up to <see cref="SandSearchCount"/> Sand cells at least 3 map cells apart.
    /// </summary>
    private IEnumerable<PlaceRequest> SandSearches()
    {
        var centers = new List<(int X, int Z)>();
        foreach ((float _, int x, int z) in Known.Sand)
        {
            if (_sandUntil.TryGetValue((x, z), out double until) && _context.Time < until)
            {
                continue;
            }
            if (centers.Any(c => Math.Abs(c.X - x) < 3 && Math.Abs(c.Z - z) < 3))
            {
                continue;
            }
            centers.Add((x, z));
            yield return new PlaceRequest(Simulation.MapCellCenter(x, z), 2f * Simulation.FineCellsPerMapCell, SandCell: (x, z));
            if (centers.Count >= SandSearchCount)
            {
                yield break;
            }
        }
    }

    private const int SandSearchCount = 12;

    /// <summary>Sand cells whose search found no spot (for good) or that the network could not reach (for a while).</summary>
    private readonly Dictionary<(int X, int Z), double> _sandUntil = new();
    private const int RouteLead = 6;
    private const int RelayRouteLead = 20;
    private const double RouteRetrySeconds = 30;
    private const int RouteBlock = 8;
    private readonly Dictionary<(int X, int Z), (int Hubs, int Explored, double At, List<(int X, int Z)>? Path)> _routes = new();

    /// <summary>
    /// Places a hub toward a target beyond the network: a Small Hub, or a Relay when no Small Hub
    /// gets nearer (Mud or water wider than a Small Hub's link in the way); false when neither does.
    /// </summary>
    private bool ExtendNetwork(Vector3 target, (int X, int Z, int Width, int Depth)? keepClear = null)
    {
        if (Sim.Buildings.Any(b => b.Def.IsHub && !b.Built))
        {
            // A hub under construction is reach on the way: wait for it rather than place another.
            return true;
        }
        List<Building> online = Sim.Buildings.Where(b => b.Online && b.Enabled && b.Def.IsHub).ToList();
        if (online.Count == 0)
        {
            SetBlocker("no online hub to reach the network out from");
            return false;
        }
        // Far out, Relays cover the distance (a link takes the larger radius, so a Relay links to a Small Hub as far
        // as to another Relay); near the target, Small Hubs fill in.
        // A Relay it cannot pay for waits, so then Small Hubs go first (they cost no Iron).
        BuildingDef relay = new BuildingKey(BuildingType.Relay, 1).Def;
        bool far = online.Min(b => b.Position.DistanceTo(target)) > relay.LinkRadius
            && relay.Cost.All(cost => Stock(cost.Type) >= cost.Amount);
        if (StepNetwork(target, target, online, far, keepClear))
        {
            return true;
        }
        // Straight on is blocked (water, lava, a dead end): step along a route of explored land instead.
        if (RouteWaypoint(target, online, far ? RelayRouteLead : RouteLead) is Vector3 waypoint && StepNetwork(waypoint, target, online, far, keepClear))
        {
            return true;
        }
        SetBlocker("no spot for a hub toward a building beyond the network");
        return false;
    }

    /// <summary>
    /// One hub from the online hub nearest <paramref name="toward"/>, nearer it than every hub
    /// standing, and clear of the footprint (and its ring) of the building it reaches out for.
    /// </summary>
    private bool StepNetwork(Vector3 toward, Vector3 target, List<Building> online, bool relayFirst, (int X, int Z, int Width, int Depth)? keepClear)
    {
        float reached = Sim.Buildings.Where(b => b.Def.IsHub).Min(b => b.Position.DistanceTo(toward));
        Building from = online.MinBy(b => b.Position.DistanceTo(toward))!;
        BuildingType[] order = relayFirst
            ? new[] { BuildingType.Relay, BuildingType.SmallHub }
            : new[] { BuildingType.SmallHub, BuildingType.Relay };
        foreach (BuildingType type in order)
        {
            var key = new BuildingKey(type, 1);
            BuildingDef hub = key.Def;
            bool Nearer(Spot spot, Vector3 center)
            {
                return center.DistanceTo(toward) < reached - 1f
                    && !(keepClear is (int kx, int kz, int kw, int kd) && Overlaps(Footprint(hub, spot), (kx - 1, kz - 1, kw + 2, kd + 2)))
                    && online.Any(b => b.Position.DistanceTo(center) <= Math.Max(b.Def.LinkRadius, hub.LinkRadius) - 0.5f);
            }
            // The search stays within link reach of that hub, toward the goal.
            float reach = Math.Max(from.Def.LinkRadius, hub.LinkRadius) - 0.5f;
            float apart = from.Position.DistanceTo(toward);
            Vector3 center = apart <= reach ? toward : from.Position + (toward - from.Position) / apart * reach;
            if (Placement.Find(Sim, _context.Random, type, center, reach, requireOnline: false, Nearer) is Spot spot)
            {
                BuildAt(key, new PlaceRequest(target, 0f, Fixed: spot), "reaches the network out");
                return true;
            }
        }
        return false;
    }

    private static (int X, int Z, int Width, int Depth) Footprint(BuildingDef def, Spot spot)
    {
        (int width, int depth) = def.Footprint(spot.Facing);
        return (spot.X, spot.Z, width, depth);
    }

    private static bool Overlaps((int X, int Z, int Width, int Depth) a, (int X, int Z, int Width, int Depth) b)
    {
        return a.X < b.X + b.Width && b.X < a.X + a.Width && a.Z < b.Z + b.Depth && b.Z < a.Z + a.Depth;
    }

    /// <summary>
    /// A point <paramref name="lead"/> map cells along the land route from the network to the
    /// target, worked out again whenever the hubs change.
    /// </summary>
    private Vector3? RouteWaypoint(Vector3 target, List<Building> online, int lead)
    {
        (int X, int Z) cell = (Simulation.MapCellOf((int)MathF.Floor(target.X)), Simulation.MapCellOf((int)MathF.Floor(target.Z)));
        int hubs = Sim.Buildings.Count(b => b.Def.IsHub);
        // Kept per block of map cells, since the target's spot shifts a little between thinks; a missing
        // route is looked for again as exploring reveals ground, at most every RouteRetrySeconds.
        (int X, int Z) block = ((int)MathF.Floor(cell.X / (float)RouteBlock), (int)MathF.Floor(cell.Z / (float)RouteBlock));
        bool known = _routes.TryGetValue(block, out var route);
        bool retry = known && route.Path is null && Sim.ExploredCount != route.Explored && _context.Time - route.At >= RouteRetrySeconds;
        if (!known || route.Hubs != hubs || retry)
        {
            var covered = new HashSet<(int X, int Z)>();
            float smallHub = new BuildingKey(BuildingType.SmallHub, 1).Def.LinkRadius;
            foreach (Building b in online)
            {
                float radius = Math.Max(b.Def.LinkRadius, smallHub) - 0.5f;
                int span = (int)MathF.Ceiling(radius / Simulation.FineCellsPerMapCell);
                int hx = Simulation.MapCellOf((int)MathF.Floor(b.Position.X));
                int hz = Simulation.MapCellOf((int)MathF.Floor(b.Position.Z));
                for (int x = hx - span; x <= hx + span; x++)
                {
                    for (int z = hz - span; z <= hz + span; z++)
                    {
                        if (Simulation.MapCellCenter(x, z).DistanceTo(b.Position) <= radius)
                        {
                            covered.Add((x, z));
                        }
                    }
                }
            }
            route = (hubs, Sim.ExploredCount, _context.Time, MapRoute.Find(Sim, cell, (x, z) => covered.Contains((x, z)), MapRoute.Buildable));
            _routes[block] = route;
        }
        if (route.Path is not { Count: > 1 } path)
        {
            return null;
        }
        (int wx, int wz) = path[Math.Min(lead, path.Count - 1)];
        return Simulation.MapCellCenter(wx, wz);
    }

    private PlaceRequest ExtractorRequest(BuildingKey key, ResourceField field)
    {
        BuildingDef def = key.Def;
        bool Accept(Spot spot, Vector3 center)
        {
            if (Simulation.DistanceToField(center, field) > def.WorkRadius)
            {
                return false;
            }
            // The extractor works the nearest field in its radius: it must be this one's type.
            ResourceField? nearest = null;
            float best = float.MaxValue;
            foreach (ResourceField other in Sim.FieldsInRange(center, def.WorkRadius, def.Works))
            {
                float d = Simulation.DistanceToField(center, other);
                if (d < best)
                {
                    best = d;
                    nearest = other;
                }
            }
            return nearest is not null && nearest.Type == field.Type;
        }
        return new PlaceRequest(field.Center, def.WorkRadius + Math.Max(def.Width, def.Depth), Accept, Field: field);
    }

    // ---- What stands ------------------------------------------------------------------------

    /// <summary>Extractors working a deposit (its field, or the nearest in its radius when it has none), worked out once a think.</summary>
    private IEnumerable<Building> ExtractorsOf(ResourceType type)
    {
        _worked ??= WorkedDeposits();
        return _worked.Where(pair => pair.Type == type).Select(pair => pair.Building);
    }

    private List<(Building Building, ResourceType Type)> WorkedDeposits()
    {
        var worked = new List<(Building, ResourceType)>();
        foreach (Building building in Sim.Buildings)
        {
            if (!building.Def.IsExtractor)
            {
                continue;
            }
            if (building.CurrentField is { Depleted: false } current)
            {
                worked.Add((building, current.Type));
                continue;
            }
            ResourceField? nearest = null;
            float best = float.MaxValue;
            foreach (ResourceField field in Sim.FieldsInRange(building.Position, building.Def.WorkRadius, building.Def.Works))
            {
                float d = Simulation.DistanceToField(building.Position, field);
                if (d < best)
                {
                    best = d;
                    nearest = field;
                }
            }
            if (nearest is not null)
            {
                worked.Add((building, nearest.Type));
            }
        }
        return worked;
    }

    /// <summary>Buildings with a recipe making an item.</summary>
    private List<Building> MakersOf(ResourceType type)
    {
        return Sim.Buildings.Where(b => RecipeIndexOf(b, type) >= 0).ToList();
    }

    /// <summary>
    /// The nearest explored, workable field of a deposit to the HQ (with an unworked one preferred
    /// when asked), the Ties stream picking among those within 10% of the nearest.
    /// </summary>
    private ResourceField? FieldFor(ResourceType type, bool unworked)
    {
        if (_fieldChoice.TryGetValue((type, unworked), out ResourceField? kept) && kept.Workable && !_unreachable.Contains(kept.Id)
            && (!unworked || !_noSpotUntil.TryGetValue(kept.Id, out double until) || _context.Time >= until)
            && (!unworked || Sim.ExtractorsWorking(kept).Count == 0))
        {
            return kept;
        }
        ResourceField? chosen = ChooseField(type, unworked);
        if (chosen is not null)
        {
            _fieldChoice[(type, unworked)] = chosen;
        }
        return chosen;
    }

    private ResourceField? ChooseField(ResourceType type, bool unworked)
    {
        var fields = new List<(float Distance, ResourceField Field)>();
        foreach ((float distance, ResourceField field) in Known.Fields(type))
        {
            if (!field.Workable || _unreachable.Contains(field.Id)
                || (unworked && _noSpotUntil.TryGetValue(field.Id, out double until) && _context.Time < until))
            {
                continue;
            }
            fields.Add((distance, field));
        }
        if (fields.Count == 0)
        {
            return null;
        }
        if (unworked)
        {
            List<(float, ResourceField)> free = fields.Where(f => Sim.ExtractorsWorking(f.Field).Count == 0).ToList();
            if (free.Count > 0)
            {
                fields = free;
            }
        }
        float nearest = fields[0].Distance;
        int ties = fields.Count(f => f.Distance <= nearest * 1.1f + 0.5f);
        return fields[_context.Random.Pick(BotStream.Ties, Math.Min(ties, 4))].Field;
    }
}
