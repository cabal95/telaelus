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

/// <summary>How a build attempt went.</summary>
public enum BuildResult
{
    Placed,
    Waiting,
    Blocked
}

/// <summary>Where a building should go: a fixed spot, or a search around a center with a test.</summary>
/// <param name="Prefer">A stricter test tried first, online only, before Accept (an extractor's spot reaching no other type).</param>
public sealed record PlaceRequest(Vector3 Center, float Radius, Func<Spot, Vector3, bool>? Accept = null, Spot? Fixed = null,
    ResourceField? Field = null, (int X, int Z)? BesideCell = null, Building? Upgrade = null, bool OnlineOnly = false,
    Func<Spot, Vector3, bool>? Prefer = null);

public sealed partial class PlannerBot
{
    private readonly Dictionary<(ResourceType, bool), (ResourceField Field, double At)> _fieldChoice = new();
    private List<(Building Building, ResourceType Type)>? _worked;
    /// <summary>The radii searched around the HQ for a building with a placement rule of its own (facing water, across a river).</summary>
    private static readonly float[] SpecialRadii =
    {
        40f,
        80f,
        120f,
        160f
    };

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

    /// <summary>
    /// Places an extractor beside a field of the deposit (exploring when none is known). While no
    /// extractor of it stands online (the network cannot reach the field yet, or what it costs is
    /// still coming), the deposit is harvested by hand meanwhile. A deposit whose field the network
    /// has not reached for <see cref="BotSettings.FallbackSearchMinutes"/> falls back as an unfound
    /// one does (Coal to Charcoal), since what reaches it (an Outpost) may cost what it supplies.
    /// </summary>
    private void PlaceExtractor(BuildingKey key, ResourceType type, string why)
    {
        ResourceField? found = FieldFor(type, unworked: true);
        NoteFieldKnown(type, found is not null);
        // A live field the network reaches comes first; one beyond it is weighed against a deep site the network reaches.
        if ((found is null || !InNetworkReach(found)) && PaysDeep(type, found) is DeepSite site)
        {
            BuildDeep(site, "pays");
            ProposeHarvestUntilOnline(type);
            return;
        }
        if (found is not ResourceField field)
        {
            Explore(type);
            return;
        }
        _reachingOut = false;
        BuildAt(key, ExtractorRequest(key, field), why);
        // Beyond the network whether or not this think searched (a Mine short of the Wood it costs
        // waits without searching), so the wait toward a fallback is not cut short.
        bool beyond = (_reachingOut || !InNetworkReach(field)) && !ExtractorsOf(type).Any(b => b.Online);
        if (!beyond)
        {
            _beyondSince.Remove(type);
        }
        else
        {
            if (!_beyondSince.TryGetValue(type, out double since))
            {
                since = _context.Time;
                _beyondSince[type] = since;
            }
            if (type == ResourceType.Wood)
            {
                GrowWood();
            }
            if (_context.Time - since >= Settings.FallbackSearchMinutes * 60)
            {
                // Only to an option the network reaches now, so two fuels both beyond it never trade places.
                _sourceInReach = true;
                bool fellBack = TryFallback(type, $"{Names.Of(type)} beyond the network after {Settings.FallbackSearchMinutes:0} minutes");
                _sourceInReach = false;
                if (fellBack)
                {
                    return;
                }
            }
        }
        ProposeHarvestUntilOnline(type);
    }

    /// <summary>
    /// Harvests a deposit by hand while no extractor of it is online and something waits on it or it
    /// fills less than half its storage: past that, the player is free for what is short.
    /// </summary>
    private void ProposeHarvestUntilOnline(ResourceType type)
    {
        if (ResourceDefs.For(type).HandHarvestable && !ExtractorsOf(type).Any(b => b.Built && b.Online)
            && (WaitedOn(type) || Stock(type) < Sim.StorageLimit(type) * RecoveredFraction))
        {
            ProposeHarvest(type, FarHarvestPriority, $"harvest {Names.Of(type)} (no extractor online)");
        }
    }

    /// <summary>
    /// With every forest beyond the network (those at home cut out), a Forester in reach grows a
    /// plot a Lumber Camp can work, one at a time: another only once each standing Forester's plot
    /// has an extractor beside it.
    /// </summary>
    private void GrowWood()
    {
        var key = new BuildingKey(BuildingType.Forester, 1);
        if (Sim.UnlockedTier < key.Def.Tier || !Sim.IsUnlocked(key.Type, key.Level))
        {
            return;
        }
        if (Sim.Buildings.Any(b => b.Type == BuildingType.Forester && !b.Built))
        {
            return;
        }
        // Each Forester gets its Lumber Camp while the plot is still growing, before later buildings
        // take the room beside it (one left with no room is demolished in upkeep).
        Building? bare = Sim.Buildings
            .Where(b => b.Type == BuildingType.Forester && b.Plot is not null && !WorkedBeside(b) && !Uncuttable(b))
            .OrderBy(b => b.Id)
            .FirstOrDefault();
        if (bare is not null)
        {
            BuildingKey camp = Makers.ExtractorFor(ResourceType.Wood);
            ResourceField plot = bare.Plot!;
            PlaceRequest request = ExtractorRequest(camp, plot) with
            {
                // A growing plot is no field in range yet, so only the reach is checked.
                Accept = (_, center) => Simulation.DistanceToField(center, plot) <= Sim.WorkRadius(camp.Def)
            };
            BuildAt(camp, request, "cuts a Forester's plot");
            return;
        }
        Build(key, null, "grows Wood in reach");
    }

    /// <summary>Where Foresters stood that were demolished for want of room to cut their plots: never again.</summary>
    private readonly HashSet<(int X, int Z)> _uncutForesterSpots = new();

    /// <summary>Whether no Lumber Camp fits anywhere that reaches a Forester's plot (the search gave it up for good).</summary>
    private bool Uncuttable(Building forester)
    {
        return forester.Plot is ResourceField plot && _noSpotUntil.TryGetValue(plot.Id, out double until) && double.IsPositiveInfinity(until);
    }

    /// <summary>Whether an extractor of a Forester's Wood stands close enough to cut its plot.</summary>
    private bool WorkedBeside(Building forester)
    {
        return Sim.Buildings.Any(b => b.Def.IsExtractor && b.Def.Works.Contains(ResourceType.Wood)
            && b.Position.DistanceTo(forester.Position) <= Sim.WorkRadius(b.Def) + ForesterReach);
    }

    /// <summary>From a Forester's center to the far side of its plot (the map cell its footprint wraps).</summary>
    private const float ForesterReach = 4f;

    /// <summary>Whether a fallback's options must have a field the network reaches now (see <see cref="CanSource"/>).</summary>
    private bool _sourceInReach;

    /// <summary>Whether the last extractor search found only spots the network does not reach.</summary>
    private bool _reachingOut;

    /// <summary>When each deposit's nearest field was first found beyond the network's reach, while it still is.</summary>
    private readonly Dictionary<ResourceType, double> _beyondSince = new();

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
                    _context.Act("hold", $"{building.Def.Name} {Names.Of(type)} {target}", () => Sim.SetHold(building.Id, index, target), building.Def.Name);
                }
            }
            else if (building.Recipes.Count > 1 && building.RecipeIndex != index && building.PendingRecipe != index)
            {
                _context.Act("recipe", $"{building.Def.Name} {Names.Of(type)}", () => Sim.SetRecipe(building.Id, index), building.Def.Name);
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
        if (FieldFor(type, unworked: false) is not null)
        {
            ProposeHarvest(type, BootstrapHarvestPriority, $"harvest {Names.Of(type)} (bootstrap)");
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
        bool noFrontier = _failed.TryGetValue($"explore {Names.Of(type)}", out (double Until, string Why) mark) && _context.Time < mark.Until
            && mark.Why == "prevented: no frontier";
        // With no live field left to it, a deep site of the same deposit keeps the plan as it is: before any switch.
        if (MustDeep(type, noFrontier))
        {
            return;
        }
        // A player who has searched a while for something another option can replace switches to it.
        if (_context.Time - since >= Settings.FallbackSearchMinutes * 60
            && TryFallback(type, $"{Names.Of(type)} not found after {Settings.FallbackSearchMinutes:0} minutes of exploring"))
        {
            return;
        }
        // An Explore for it that found no frontier left in reach: the deposit is not to be found.
        if (noFrontier)
        {
            SetBlocker($"{Names.Of(type)} not found within {Settings.MaxExploreRadius} map cells");
            TryFallback(type, $"{Names.Of(type)} not found within {Settings.MaxExploreRadius} map cells");
            return;
        }
        Propose(new ExploreTask(type, ExplorePriority), $"explore for {Names.Of(type)}");
    }

    private bool StopgapFieldInReach(ResourceType deposit)
    {
        return Known.Fields(deposit).Any(f => f.Field.Workable && !_unreachable.Contains(f.Field.Id) && InNetworkReach(f.Field));
    }

    /// <summary>
    /// Proposes exploring for a field of each made deposit while none is known (reaching a known one
    /// is the network's work), below everything else the player could do.
    /// </summary>
    private void ExploreForStopgaps()
    {
        foreach (ResourceType deposit in _stopgaps.OrderBy(type => type))
        {
            if (!Known.Fields(deposit).Any(f => f.Field.Workable))
            {
                Propose(new ExploreTask(deposit, StopgapExplorePriority), $"explore for {Names.Of(deposit)} (stopgap)");
            }
        }
    }

    /// <summary>Deposits the bot switched to making (Sand from the Rock Crusher) until a field of them is in reach.</summary>
    private readonly HashSet<ResourceType> _stopgaps = new();

    /// <summary>
    /// Making a deposit is a stopgap: once a field of it lies where the network reaches, or a hub
    /// could from an anchor with a free slot, the bot extracts it again (its makers stand idle).
    /// </summary>
    private void EndStopgaps()
    {
        foreach (ResourceType deposit in _stopgaps.OrderBy(type => type).ToList())
        {
            if (!StopgapFieldInReach(deposit))
            {
                continue;
            }
            _stopgaps.Remove(deposit);
            Preferences = Preferences.Extracting(deposit);
            _beyondSince.Remove(deposit);
            _context.Recorder.Milestone($"{Names.Of(deposit)} back to fields", "a field is in reach");
            Replan();
            return;
        }
    }

    /// <summary>The fallbacks from a deposit the bot took (Coal to Charcoal), in order, undone once a field of it is in reach.</summary>
    private readonly List<(ResourceType Blocked, ResourceType Instead)> _fallbacks = new();

    /// <summary>Options a fallback was undone from (Charcoal), by the deposit preferred again (Coal); their makers the plan no longer uses are switched off.</summary>
    private readonly Dictionary<ResourceType, ResourceType> _dropped = new();

    /// <summary>Makers the bot switched off because the plan dropped what they make.</summary>
    private readonly HashSet<int> _droppedMakers = new();

    /// <summary>
    /// A fallback from a deposit lasts while no field of it is in reach: once an unworked one lies
    /// where the network reaches, or a hub could from an anchor with a free slot (as for a
    /// stopgap), the bot prefers the deposit again ("Charcoal back to Coal") and re-plans.
    /// </summary>
    private void EndFallbacks()
    {
        foreach ((ResourceType blocked, ResourceType instead) in _fallbacks.ToList())
        {
            if (!StopgapFieldInReach(blocked))
            {
                continue;
            }
            _fallbacks.Remove((blocked, instead));
            Preferences = Preferences.Without(instead);
            _dropped[instead] = blocked;
            _beyondSince.Remove(blocked);
            _context.Recorder.Milestone($"{Names.Of(instead)} back to {Names.Of(blocked)}", "a field is in reach");
            Replan();
            return;
        }
    }

    /// <summary>
    /// Makers of a dropped option that make nothing the plan uses are switched off, one per think,
    /// once the deposit preferred again keeps up (an extractor of it working, and not waited on for a
    /// minute), so a hold they keep cannot eat inputs; until then what they make still serves. One
    /// whose output the plan uses again comes back on first.
    /// </summary>
    private void RestDroppedMakers()
    {
        _droppedMakers.RemoveWhere(id => Sim.BuildingById(id) is not Building b || b.Enabled);
        if (_droppedMakers.Count == 0 && _dropped.Count == 0)
        {
            return;
        }
        var used = _plan.Bom.Items.Select(item => item.Resource).ToHashSet();
        bool Used(Building building) => building.Recipes.Any(recipe => recipe.Outputs.Any(output => used.Contains(output.Type)));
        foreach (int id in _droppedMakers.OrderBy(id => id).ToList())
        {
            Building building = Sim.BuildingById(id)!;
            if (Used(building))
            {
                if (_context.Act("switch on", $"{building.Def.Name} #{id} (made again)", () => Sim.SetBuildingEnabled(id, true), building.Def.Name))
                {
                    _droppedMakers.Remove(id);
                }
                return;
            }
        }
        foreach ((ResourceType option, ResourceType deposit) in _dropped.OrderBy(pair => pair.Key))
        {
            if (_waited.GetValueOrDefault(deposit) > 60 || !ExtractorsOf(deposit).Any(b => Sim.BuildingStatusOf(b).State == BuildingState.Working))
            {
                continue;
            }
            Building? idle = MakersOf(option)
                .Where(b => b.Built && b.Enabled && !Used(b) && !_saving.Contains(b.Id) && !_shed.Any(entry => entry.Id == b.Id))
                .OrderBy(b => b.Id)
                .FirstOrDefault();
            if (idle is not null)
            {
                int id = idle.Id;
                if (_context.Act("switch off", $"{idle.Def.Name} #{id} ({Names.Of(option)} no longer made)", () => Sim.SetBuildingEnabled(id, false), idle.Def.Name))
                {
                    _droppedMakers.Add(id);
                }
                return;
            }
        }
    }

    private bool TryFallback(ResourceType type, string reason)
    {
        if (Fallback.Instead(type, Preferences, Sim, CanSource) is ResourceType instead)
        {
            Preferences = Preferences.With(instead);
            _dropped.Remove(instead);
            if (Makers.IsDeposit(type))
            {
                _fallbacks.Add((type, instead));
            }
            _context.Recorder.Milestone($"{Names.Of(type)} to {Names.Of(instead)}", reason);
            Replan();
            return true;
        }
        // A maker that waits for a tier the player has not opened is no way out yet.
        if (Fallback.MakeInstead(type, Preferences, key => Sim.UnlockedTier >= key.Def.Tier && Sim.IsUnlocked(key.Type, key.Level), CanSource))
        {
            Preferences = Preferences.Making(type);
            _stopgaps.Add(type);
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
            return Sim.IsDiscovered(type) && FieldFor(type, unworked: false) is not null
                && (!_sourceInReach || Known.Fields(type).Any(f => f.Field.Workable && InNetworkReach(f.Field)));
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

    /// <summary>The building a higher level is reached by upgrading (the request's, else the oldest one level below), or null when it is placed new.</summary>
    private Building? UpgradeFrom(BuildingKey key, PlaceRequest? request)
    {
        if (key.Level <= 1)
        {
            return null;
        }
        // An extractor is upgraded only when asked (one toward its deep level): otherwise each stands on its own field.
        return request?.Upgrade ?? (key.Def.IsExtractor
            ? null
            : Sim.Buildings.Where(b => b.Type == key.Type && b.Level == key.Level - 1).OrderBy(b => b.Id).FirstOrDefault());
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

        Building? lower = UpgradeFrom(key, request);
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
            return _context.Act("upgrade", $"{lower.Def.Name} to {def.Name} ({why})", () => Sim.TryUpgrade(lower.Id), def.Name)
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
            // No action is left this think: keep the spot rather than search for it again next think.
            if (request?.Fixed is null)
            {
                _heldSpots[HoldFor(key, request)] = new HeldSpot(found, _context.Time);
            }
            return BuildResult.Waiting;
        }
        _heldSpots.Remove(HoldFor(key, request));
        bool placed = _context.Act("place", $"{def.Name} at {found.X},{found.Z} ({why})",
            () => Sim.TryPlaceBuilding(key.Type, found.X, found.Z, found.Facing, key.Level), def.Name);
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
        // A spot found when no action was left: still placeable, it is the one a search would find again.
        (BuildingKey, int, int, int) hold = HoldFor(key, request);
        if (_heldSpots.TryGetValue(hold, out HeldSpot held))
        {
            Func<Spot, Vector3, bool>? accept = request is not null ? request.Accept : AcceptFor(key);
            if (_context.Time < held.At + HeldSpotSeconds && Placement.Fits(Sim, key.Type, held.Spot, requireOnline: true, accept))
            {
                return held.Spot;
            }
            _heldSpots.Remove(hold);
        }
        // A search that found nothing waits a while before the next (searches are wide and costly).
        if (request?.Field is null && _noSpotKeyUntil.TryGetValue(key, out double retry) && _context.Time < retry)
        {
            SetBlocker($"no spot for {key.Name} ({why})");
            ExploreForSpot(key);
            return null;
        }
        // A field searched this think found nothing then, and nothing has changed since.
        if (request?.Field is ResourceField searched && _searchedThisThink.TryGetValue((key, searched.Id), out bool wasOffline))
        {
            _reachingOut |= wasOffline;
            SetBlocker($"no spot for {key.Name} ({why})");
            return null;
        }
        // An earlier think found only this offline spot (beside the field, or for a search with none)
        // and the network is reaching out to it: while the network stands as it did, a search would
        // find the same, so step on.
        int? reachFor = request is null ? -1 : request.Field?.Id;
        if (reachFor is int reaching && _reachOuts.TryGetValue((key, reaching), out ReachOut remembered))
        {
            Spot spot = remembered.Spot;
            if (remembered.Network == _network && _context.Time < remembered.At + ReachOutRetrySeconds
                && Sim.CanPlace(key.Type, spot.X, spot.Z, spot.Facing))
            {
                _reachingOut = true;
                if (request?.Field is not null)
                {
                    _searchedThisThink[(key, reaching)] = true;
                }
                if (ExtendNetwork(key.Def.Center(spot.X, spot.Z, spot.Facing), Footprint(key.Def, spot)))
                {
                    return null;
                }
            }
            _reachOuts.Remove((key, reaching));
        }
        SpotSearches++;
        List<PlaceRequest> searches = request is null
            ? SearchesFor(key).ToList()
            : request.Prefer is Func<Spot, Vector3, bool> prefer
                ? new List<PlaceRequest>
                {
                    request with
                    {
                        Accept = prefer,
                        OnlineOnly = true
                    },
                    request
                }
                : new List<PlaceRequest>
                {
                    request
                };
        // Beside water, an online spot by any of the cells comes before reaching out to the nearest,
        // as the circles around the HQ find an online spot anywhere in them first.
        bool onlineFirst = key.Def.Placement is Telaelus.Sim.Planets.Buildings.Placement.FacingWater or Telaelus.Sim.Planets.Buildings.Placement.FacingRiver && searches.Count > 1
            && searches.All(search => search.BesideCell is not null);
        if (onlineFirst)
        {
            foreach (PlaceRequest search in searches)
            {
                if (Placement.Find(Sim, _context.Random, key.Type, search.Center, search.Radius, requireOnline: true, search.Accept,
                    log: Searches, purpose: why) is Spot online)
                {
                    return online;
                }
            }
        }
        Spot? offline = null;
        PlaceRequest? offlineSearch = null;
        PlaceRequest? previous = null;
        foreach (PlaceRequest search in searches)
        {
            // Widening around the same center: the circle searched before has no spot, online or off.
            float inner = previous is not null && previous.Center == search.Center && previous.Accept == search.Accept
                ? previous.Radius
                : 0f;
            previous = search;
            if (!onlineFirst && Placement.Find(Sim, _context.Random, key.Type, search.Center, search.Radius, requireOnline: true, search.Accept,
                inner, Searches, why) is Spot online)
            {
                return online;
            }
            if (!search.OnlineOnly)
            {
                offline ??= Placement.Find(Sim, _context.Random, key.Type, search.Center, search.Radius, requireOnline: false, search.Accept,
                    inner, Searches, why);
            }
            if (offline is not null)
            {
                offlineSearch = search;
                break;
            }
            if (search.BesideCell is (int x, int z))
            {
                // Nothing fits beside this Sand or water at all: the next search looks beside another
                // cell. Beside water searched online only, a spot may come online later.
                _besideUntil[(x, z)] = search.OnlineOnly ? _context.Time + NoSpotSeconds : double.PositiveInfinity;
            }
        }
        _reachingOut |= offline is not null;
        if (request?.Field is ResourceField emptyField)
        {
            _searchedThisThink[(key, emptyField.Id)] = offline is not null;
        }
        if (offline is Spot target && ExtendNetwork(key.Def.Center(target.X, target.Z, target.Facing), Footprint(key.Def, target)))
        {
            if (reachFor is int reachedFor)
            {
                _reachOuts[(key, reachedFor)] = new ReachOut(target, _network, _context.Time);
            }
            return null;
        }
        if (offlineSearch?.BesideCell is (int sx, int sz))
        {
            // The network could not reach it: other cells first, this again after a while.
            _besideUntil[(sx, sz)] = _context.Time + NoSpotSeconds;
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

    /// <summary>Extractor searches beside a field that found no online spot this think, and whether they found one off the network.</summary>
    private readonly Dictionary<(BuildingKey Key, int Field), bool> _searchedThisThink = new();

    /// <summary>
    /// The offline spot a search found while the network reached out to it, by building and field
    /// (-1 for a search with no field, such as a Water Wheel's beside a river), kept across thinks while the network stands as it did then (at most
    /// <see cref="ReachOutRetrySeconds"/>): reaching out often waits on a hub's cost or a research
    /// project, and searching again every think found the same spot.
    /// </summary>
    private readonly Dictionary<(BuildingKey Key, int Field), ReachOut> _reachOuts = new();

    /// <summary>The caller's test for a building searched around the HQ (a Forester needs room for its plot's Lumber Camp).</summary>
    private Func<Spot, Vector3, bool>? AcceptFor(BuildingKey key)
    {
        return key.Type == BuildingType.Forester ? RoomToCutPlot : null;
    }

    /// <summary>
    /// Spots found when the think had no action left to place them, by building and what was asked
    /// (the field, or the request's center; none for a search around the HQ), kept at most
    /// <see cref="HeldSpotSeconds"/> while they still fit.
    /// </summary>
    private readonly Dictionary<(BuildingKey Key, int Field, int X, int Z), HeldSpot> _heldSpots = new();

    private const double HeldSpotSeconds = 60;

    private readonly record struct HeldSpot(Spot Spot, double At);

    /// <summary>
    /// Spots the network found for its own hubs, Outposts, and Relays, by type, purpose, and the
    /// search's center: the build often waits on its cost for many thinks, and each think searched
    /// again for the same spot.
    /// </summary>
    private readonly Dictionary<(BuildingType Type, string Purpose, int X, int Z), HeldSpot> _networkSpots = new();

    /// <summary>
    /// A spot for one of the network's own buildings: the one found before for the same purpose
    /// and center while it still fits (at most <see cref="HeldSpotSeconds"/>), else a new search.
    /// </summary>
    private Spot? FindNetworkSpot(BuildingType type, Vector3 center, float radius, bool requireOnline,
        Func<Spot, Vector3, bool> accept, string purpose)
    {
        var hold = (type, purpose, (int)MathF.Floor(center.X), (int)MathF.Floor(center.Z));
        if (_networkSpots.TryGetValue(hold, out HeldSpot held) && _context.Time < held.At + HeldSpotSeconds
            && Placement.Fits(Sim, type, held.Spot, requireOnline, accept))
        {
            return held.Spot;
        }
        Spot? spot = Placement.Find(Sim, _context.Random, type, center, radius, requireOnline, accept, log: Searches, purpose: purpose);
        if (spot is Spot found)
        {
            _networkSpots[hold] = new HeldSpot(found, _context.Time);
        }
        else
        {
            _networkSpots.Remove(hold);
        }
        return spot;
    }

    private static (BuildingKey Key, int Field, int X, int Z) HoldFor(BuildingKey key, PlaceRequest? request)
    {
        if (request is null)
        {
            return (key, -1, int.MinValue, int.MinValue);
        }
        return (key, request.Field?.Id ?? -1, (int)MathF.Floor(request.Center.X), (int)MathF.Floor(request.Center.Z));
    }

    /// <summary>Spot searches run so far (not counting fixed spots, waits, and remembered results).</summary>
    public int SpotSearches { get; private set; }

    /// <summary>Every placement search the bot ran, by building, purpose, and outcome, with its wall time.</summary>
    public SearchLog Searches { get; } = new();

    private const double ReachOutRetrySeconds = 120;

    private readonly record struct ReachOut(Spot Spot, NetworkState Network, double At);

    /// <summary>What decides where an online spot can be: the online anchors, hubs, and Relays, and the hubs and Relays under construction.</summary>
    private readonly record struct NetworkState(int Online, int Building);

    /// <summary>The network as this think found it.</summary>
    private NetworkState _network;

    private NetworkState MeasureNetwork()
    {
        int online = 0;
        int building = 0;
        foreach (Building b in Sim.Buildings)
        {
            bool linker = b.Def.TakesSlot || b.Def.IsRelay || b.Def.IsAnchor;
            if (linker && b.Online)
            {
                online++;
            }
            if ((b.Def.TakesSlot || b.Def.IsRelay) && !b.Built)
            {
                building++;
            }
        }
        return new NetworkState(online, building);
    }

    /// <summary>A building that needs Sand under it, or water beside it, and found no spot sends the player looking for more.</summary>
    private void ExploreForSpot(BuildingKey key)
    {
        switch (key.Def.Placement)
        {
            case Telaelus.Sim.Planets.Buildings.Placement.OnSand:
                Explore(ResourceType.Sand);
                break;
            case Telaelus.Sim.Planets.Buildings.Placement.FacingWater:
                Explore(ResourceType.Water);
                break;
        }
    }

    private IEnumerable<PlaceRequest> SearchesFor(BuildingKey key)
    {
        Vector3 home = Hq.Position;
        if (key.Def.Placement == Telaelus.Sim.Planets.Buildings.Placement.OnSand && Sim.World.Fog)
        {
            return BesideSearches(Known.Sand);
        }
        // A pump looks beside the water the player has seen within the widest radius, not across
        // whole circles of land, then beside shores farther out that the network covers already.
        if (key.Def.Placement == Telaelus.Sim.Planets.Buildings.Placement.FacingWater && Sim.World.Fog)
        {
            float near = SpecialRadii[^1];
            List<PlaceRequest> searches = BesideSearches(Known.Water.TakeWhile(cell => cell.Distance <= near)).ToList();
            bool nearWater = searches.Count > 0;
            searches.AddRange(BesideSearches(CoveredShores(near), onlineOnly: true));
            if (!nearWater)
            {
                // No water left to try near the HQ (a spawn far from any lake): the nearest seen
                // shores beyond, offline too, so the network reaches out to one (an Outpost).
                searches.AddRange(BesideSearches(Shores(near)));
            }
            if (searches.Count > 0)
            {
                return searches;
            }
        }
        if (key.Def.Placement == Telaelus.Sim.Planets.Buildings.Placement.FacingRiver)
        {
            return RiverSearches();
        }
        bool special = key.Def.Placement != Telaelus.Sim.Planets.Buildings.Placement.Standard;
        IEnumerable<float> radii = special ? SpecialRadii : GeneralRadii;
        Func<Spot, Vector3, bool>? accept = AcceptFor(key);
        return radii.Select(radius => new PlaceRequest(home, radius, accept));
    }

    /// <summary>
    /// Where a Water Wheel may go: beside the river cells the player has seen within
    /// <see cref="RiverSearchRadius"/> of the HQ (none when none are known), or the circle of that
    /// radius in a world without fog.
    /// </summary>
    private IEnumerable<PlaceRequest> RiverSearches()
    {
        if (!Sim.World.Fog)
        {
            return new[]
            {
                new PlaceRequest(Hq.Position, RiverSearchRadius)
            };
        }
        return BesideSearches(Known.Rivers.TakeWhile(cell => cell.Distance <= RiverSearchRadius).ToList());
    }

    /// <summary>
    /// Whether a Lumber Camp could stand beside a Forester at this spot and reach its plot (the map
    /// cell the footprint wraps): one packed in among other buildings grows Wood nothing can cut.
    /// </summary>
    private bool RoomToCutPlot(Spot spot, Vector3 center)
    {
        if (_uncutForesterSpots.Contains((spot.X, spot.Z)))
        {
            return false;
        }
        BuildingDef forester = BuildingDefs.For(BuildingType.Forester);
        BuildingDef camp = BuildingDefs.For(BuildingType.LumberCamp);
        float half = Simulation.FineCellsPerMapCell / 2f;
        float campRadius = Sim.WorkRadius(camp);
        int reach = (int)campRadius + camp.Width;
        for (int x = spot.X - reach; x <= spot.X + forester.Width + reach; x++)
        {
            for (int z = spot.Z - reach; z <= spot.Z + forester.Depth + reach; z++)
            {
                // The camp keeps the one-cell ring every placement keeps, the Forester's included.
                bool touches = x <= spot.X + forester.Width && x + camp.Width >= spot.X
                    && z <= spot.Z + forester.Depth && z + camp.Depth >= spot.Z;
                if (touches || !Placement.Fits(Sim, BuildingType.LumberCamp, new Spot(x, z, Facing.North), requireOnline: false))
                {
                    continue;
                }
                Vector3 at = camp.Center(x, z, Facing.North);
                float dx = Math.Max(Math.Abs(at.X - center.X) - half, 0f);
                float dz = Math.Max(Math.Abs(at.Z - center.Z) - half, 0f);
                if (dx * dx + dz * dz <= campRadius * campRadius)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// A building on Sand, or facing water or a river, looks beside the Sand, water, or river the player has seen,
    /// nearest the HQ first: small searches around up to <see cref="BesideSearchCount"/> of those
    /// map cells at least 3 map cells apart.
    /// </summary>
    /// <summary>
    /// Explored water cells beyond a distance from the HQ that touch land and lie where an online
    /// anchor or hub covers: a pump there comes online without the network reaching out.
    /// </summary>
    private IEnumerable<(float Distance, int X, int Z)> CoveredShores(float beyond)
    {
        List<(Vector3 Position, float Radius)> coverers = Sim.Buildings
            .Where(b => b.Online && b.Def.CoverageRadius > 0f)
            .Select(b => (b.Position, b.Def.CoverageRadius))
            .ToList();
        foreach ((float distance, int x, int z) in Known.Water)
        {
            if (distance <= beyond)
            {
                continue;
            }
            Vector3 center = Simulation.MapCellCenter(x, z);
            if (!coverers.Any(c => c.Position.DistanceTo(center) <= c.Radius))
            {
                continue;
            }
            if (IsLand(x + 1, z) || IsLand(x - 1, z) || IsLand(x, z + 1) || IsLand(x, z - 1))
            {
                yield return (distance, x, z);
            }
        }
    }

    /// <summary>Seen water cells farther than a distance from the HQ that touch land, nearest first.</summary>
    private IEnumerable<(float Distance, int X, int Z)> Shores(float beyond)
    {
        return Known.Water.Where(cell => cell.Distance > beyond
            && (IsLand(cell.X + 1, cell.Z) || IsLand(cell.X - 1, cell.Z) || IsLand(cell.X, cell.Z + 1) || IsLand(cell.X, cell.Z - 1)));
    }

    private bool IsLand(int x, int z)
    {
        return !TerrainDefs.IsWater(Sim.MapTerrainAt(x, z)) && Sim.RiverFlowAt(x, z) is null;
    }

    private IEnumerable<PlaceRequest> BesideSearches(IEnumerable<(float Distance, int X, int Z)> cells, bool onlineOnly = false)
    {
        var centers = new List<(int X, int Z)>();
        foreach ((float _, int x, int z) in cells)
        {
            if (_besideUntil.TryGetValue((x, z), out double until) && _context.Time < until)
            {
                continue;
            }
            if (centers.Any(c => Math.Abs(c.X - x) < 3 && Math.Abs(c.Z - z) < 3))
            {
                continue;
            }
            centers.Add((x, z));
            yield return new PlaceRequest(Simulation.MapCellCenter(x, z), 2f * Simulation.FineCellsPerMapCell, BesideCell: (x, z), OnlineOnly: onlineOnly);
            if (centers.Count >= BesideSearchCount)
            {
                yield break;
            }
        }
    }

    private const int BesideSearchCount = 12;

    /// <summary>Sand or water cells whose search found no spot (for good) or that the network could not reach (for a while).</summary>
    private readonly Dictionary<(int X, int Z), double> _besideUntil = new();
    /// <summary>How far from a route's step cell a Relay may stand, in world units.</summary>
    private const float RelayRouteSearch = 10f;
    private const double RouteRetrySeconds = 30;
    private const int RouteBlock = 8;
    private readonly Dictionary<(int X, int Z), (int Links, int Explored, double At, List<(int X, int Z)>? Path)> _routes = new();

    private static readonly ResearchProject[] Expansions =
    {
        ResearchProject.NetworkExpansion1,
        ResearchProject.NetworkExpansion2
    };

    /// <summary>
    /// Reaches the network out to a target beyond it, one step a think (true while a step is taken
    /// or under way): a Small Hub that joins an anchor with a free slot and covers the target; when
    /// every anchor in reach is full, the next Network Expansion; past them all, an Outpost beside
    /// the target and Relays from the network out to it.
    /// </summary>
    private bool ExtendNetwork(Vector3 target, (int X, int Z, int Width, int Depth)? keepClear = null)
    {
        if (Sim.Buildings.Any(b => (b.Def.TakesSlot || b.Def.IsRelay) && !b.Built))
        {
            // A hub or Relay under construction is reach on the way: wait for it rather than place another.
            return true;
        }
        var key = new BuildingKey(BuildingType.SmallHub, 1);
        float covers = key.Def.CoverageRadius - 1f;
        List<Building> near = Sim.OnlineAnchors.Where(a => a.Position.DistanceTo(target) <= a.Def.HubReach + covers).ToList();
        if (near.Any(a => Sim.HubsOf(a).Count < Sim.SlotsOf(a)))
        {
            bool Covers(Spot spot, Vector3 center)
            {
                return center.DistanceTo(target) <= covers && Clear(key.Def, spot, keepClear);
            }
            if (FindNetworkSpot(key.Type, target, covers, requireOnline: true, Covers, "reaches the network out") is Spot spot)
            {
                BuildAt(key, new PlaceRequest(target, 0f, Fixed: spot), "reaches the network out");
                return true;
            }
            SetBlocker("no spot for a hub toward a building beyond the network");
            return false;
        }
        if (UpgradeHubToward(target))
        {
            return true;
        }
        // An expansion whose tier is still locked waits on that tier's unlock, which may wait on this
        // very building (the Oil Well for Plastic for Electronics): an Outpost reaches out now instead.
        List<ResearchProject> expansions = Expansions.Where(p => !Sim.IsResearched(p)).ToList();
        if (near.Count > 0 && expansions.Count > 0 && ResearchDefs.For(expansions[0]).Tier <= Sim.UnlockedTier && FeeInReach(expansions[0]))
        {
            DemandProject(expansions[0]);
            return true;
        }
        return ReachByOutpost(target, keepClear);
    }

    /// <summary>
    /// Upgrades the nearest hub whose next level would cover the target (a Medium Hub reaches
    /// further than a Small one), when every slot is taken.
    /// </summary>
    private bool UpgradeHubToward(Vector3 target)
    {
        foreach (Building hub in Sim.Buildings.Where(b => b.Built && b.Online && b.Def.TakesSlot).OrderBy(b => b.Position.DistanceTo(target)).ThenBy(b => b.Id))
        {
            var next = new BuildingKey(hub.Type, hub.Level + 1);
            if (next.Level > BuildingDefs.Levels(next.Type) || next.Def.Tier > Sim.UnlockedTier
                || hub.Position.DistanceTo(target) > next.Def.CoverageRadius - 1f)
            {
                continue;
            }
            BuildAt(next, new PlaceRequest(target, 0f, Upgrade: hub), "reaches the network out");
            return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a project's fee can come from fields the network reaches now: an expansion paid in
    /// Electric Motors waits on Rare Earths that may lie beyond it, so an Outpost goes first.
    /// </summary>
    private bool FeeInReach(ResearchProject project)
    {
        if (Sim.ResearchFeePaid(project))
        {
            return true;
        }
        _sourceInReach = true;
        try
        {
            return ResearchDefs.For(project).Fee.All(fee => Stock(fee.Type) >= fee.Amount - 0.01f || CanSource(fee.Type));
        }
        finally
        {
            _sourceInReach = false;
        }
    }

    /// <summary>
    /// An Outpost beside a target past every anchor's reach (once Outposts is researched), then
    /// Relays from the network out to it, one a think.
    /// </summary>
    private bool ReachByOutpost(Vector3 target, (int X, int Z, int Width, int Depth)? keepClear)
    {
        if (!Sim.IsResearched(ResearchProject.Outposts))
        {
            DemandProject(ResearchProject.Outposts);
            return true;
        }
        var key = new BuildingKey(BuildingType.Outpost, 1);
        float serves = key.Def.HubReach + new BuildingKey(BuildingType.SmallHub, 1).Def.CoverageRadius - 1f;
        Building? outpost = Sim.Buildings
            .Where(b => b.Type == BuildingType.Outpost && !b.Online && b.Position.DistanceTo(target) <= serves)
            .MinBy(b => b.Position.DistanceTo(target));
        if (outpost is null)
        {
            // Near enough that its own coverage takes the target.
            float covers = key.Def.CoverageRadius - 4f;
            bool Beside(Spot spot, Vector3 center)
            {
                return center.DistanceTo(target) <= covers && Clear(key.Def, spot, keepClear);
            }
            if (FindNetworkSpot(key.Type, target, covers, requireOnline: false, Beside, "anchors the network far out") is Spot spot)
            {
                BuildAt(key, new PlaceRequest(target, 0f, Fixed: spot), "anchors the network far out");
                return true;
            }
            SetBlocker("no spot for an Outpost toward a building beyond the network");
            return false;
        }
        float link = new BuildingKey(BuildingType.Relay, 1).Def.LinkRadius - 0.5f;
        if (Sim.Buildings.Any(b => b.Online && b.Def.IsRelay && b.Position.DistanceTo(outpost.Position) <= link))
        {
            // Linked once it is built.
            return true;
        }
        if (StepRelay(outpost.Position, keepClear))
        {
            return true;
        }
        // Straight on is blocked (wide water, lava, a dead end): step along a route of explored land instead.
        if (RouteStep(outpost.Position) is Vector3 step && PlaceOnRoute(step, keepClear))
        {
            return true;
        }
        SetBlocker("no spot for a Relay toward an Outpost");
        return false;
    }

    /// <summary>
    /// One Relay from the online Relay or anchor nearest <paramref name="toward"/>, nearer it than
    /// every one standing, and clear of the footprint (and its ring) of the building it reaches out for.
    /// </summary>
    private bool StepRelay(Vector3 toward, (int X, int Z, int Width, int Depth)? keepClear)
    {
        var key = new BuildingKey(BuildingType.Relay, 1);
        List<Building> linkers = Sim.Buildings.Where(b => b.Online && (b.Def.IsRelay || b.Def.IsAnchor)).ToList();
        if (linkers.Count == 0)
        {
            return false;
        }
        float reached = linkers.Min(b => b.Position.DistanceTo(toward));
        Building from = linkers.MinBy(b => b.Position.DistanceTo(toward))!;
        // A little short of the full link, so the search around it still finds spots in reach.
        float reach = key.Def.LinkRadius - 10f;
        Vector3 center = reached <= reach ? toward : from.Position + (toward - from.Position) / reached * reach;
        bool Nearer(Spot spot, Vector3 at)
        {
            return at.DistanceTo(toward) < reached - 1f && Clear(key.Def, spot, keepClear);
        }
        if (FindNetworkSpot(key.Type, center, RelaySearch, requireOnline: true, Nearer, "links an Outpost") is Spot spot)
        {
            BuildAt(key, new PlaceRequest(toward, 0f, Fixed: spot), "links an Outpost");
            return true;
        }
        return false;
    }

    private const float RelaySearch = 30f;

    private static bool Clear(BuildingDef def, Spot spot, (int X, int Z, int Width, int Depth)? keepClear)
    {
        return !(keepClear is (int kx, int kz, int kw, int kd) && Overlaps(Footprint(def, spot), (kx - 1, kz - 1, kw + 2, kd + 2)));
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
    /// Where the next Relay goes on the land route from the network to the target: the farthest
    /// route cell within a Relay's search reach of an online Relay or anchor (the route starts on
    /// those cells, so this is its first cell or one further along). The route is worked out again
    /// whenever the Relays and anchors change.
    /// </summary>
    private Vector3? RouteStep(Vector3 target)
    {
        // The direct step's margin: a Relay found near the cell still links.
        float link = new BuildingKey(BuildingType.Relay, 1).Def.LinkRadius - 10f;
        (int X, int Z) cell = (Simulation.MapCellOf((int)MathF.Floor(target.X)), Simulation.MapCellOf((int)MathF.Floor(target.Z)));
        List<Building> linkers = Sim.Buildings.Where(b => b.Online && (b.Def.IsRelay || b.Def.IsAnchor)).ToList();
        // Kept per block of map cells, since the target's spot shifts a little between thinks; a missing
        // route is looked for again as exploring reveals ground, at most every RouteRetrySeconds.
        (int X, int Z) block = ((int)MathF.Floor(cell.X / (float)RouteBlock), (int)MathF.Floor(cell.Z / (float)RouteBlock));
        bool known = _routes.TryGetValue(block, out var route);
        bool retry = known && route.Path is null && Sim.ExploredCount != route.Explored && _context.Time - route.At >= RouteRetrySeconds;
        if (!known || route.Links != linkers.Count || retry)
        {
            var covered = new HashSet<(int X, int Z)>();
            int span = (int)MathF.Ceiling(link / Simulation.FineCellsPerMapCell);
            foreach (Building b in linkers)
            {
                int hx = Simulation.MapCellOf((int)MathF.Floor(b.Position.X));
                int hz = Simulation.MapCellOf((int)MathF.Floor(b.Position.Z));
                for (int x = hx - span; x <= hx + span; x++)
                {
                    for (int z = hz - span; z <= hz + span; z++)
                    {
                        if (Simulation.MapCellCenter(x, z).DistanceTo(b.Position) <= link)
                        {
                            covered.Add((x, z));
                        }
                    }
                }
            }
            route = (linkers.Count, Sim.ExploredCount, _context.Time, MapRoute.Find(Sim, cell, (x, z) => covered.Contains((x, z)), MapRoute.Buildable));
            _routes[block] = route;
        }
        if (route.Path is not { Count: > 1 } path)
        {
            return null;
        }
        Vector3? step = null;
        foreach ((int x, int z) in path)
        {
            Vector3 center = Simulation.MapCellCenter(x, z);
            if (linkers.Any(b => b.Position.DistanceTo(center) <= link))
            {
                step = center;
            }
        }
        return step;
    }

    /// <summary>
    /// A Relay that would be online within <see cref="RelayRouteSearch"/> of a route's step, clear of
    /// the building it reaches out for. No nearer-the-target test: a route bending round a lake can
    /// lead away from the target in a straight line, and each Relay still widens the covered cells,
    /// so the next route starts further along.
    /// </summary>
    private bool PlaceOnRoute(Vector3 step, (int X, int Z, int Width, int Depth)? keepClear)
    {
        var key = new BuildingKey(BuildingType.Relay, 1);
        bool Fits(Spot spot, Vector3 at)
        {
            return Clear(key.Def, spot, keepClear);
        }
        if (FindNetworkSpot(key.Type, step, RelayRouteSearch, requireOnline: true, Fits, "links an Outpost on the route") is Spot spot)
        {
            BuildAt(key, new PlaceRequest(step, 0f, Fixed: spot), "links an Outpost");
            return true;
        }
        return false;
    }

    private PlaceRequest ExtractorRequest(BuildingKey key, ResourceField field)
    {
        BuildingDef def = key.Def;
        // The extractor works one field of every type in its radius, sharing its speed among them.
        bool Accept(Spot spot, Vector3 center)
        {
            return Simulation.DistanceToField(center, field) <= Sim.WorkRadius(def);
        }
        // Best is a spot where this type is all it works, at full speed.
        bool Alone(Spot spot, Vector3 center)
        {
            return Accept(spot, center) && Sim.FieldsInRange(center, Sim.WorkRadius(def), def.Works).All(other => other.Type == field.Type);
        }
        return new PlaceRequest(field.Center, Sim.WorkRadius(def) + Math.Max(def.Width, def.Depth), Accept, Field: field, Prefer: Alone);
    }

    // ---- What stands ------------------------------------------------------------------------

    /// <summary>Extractors working a deposit (one of its worked fields, or what it would take up), worked out once a think.</summary>
    private IEnumerable<Building> ExtractorsOf(ResourceType type)
    {
        _worked ??= WorkedDeposits();
        return _worked.Where(pair => pair.Type == type).Select(pair => pair.Building);
    }

    /// <summary>What an extractor works: its fields' deposits, or a deep level's yield, which its def's list may lack (Sulfur from a Deep Well).</summary>
    private IEnumerable<ResourceType> WorkedBy(Building building)
    {
        _worked ??= WorkedDeposits();
        return _worked.Where(pair => pair.Building.Id == building.Id).Select(pair => pair.Type);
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
            IReadOnlyList<(ResourceField Field, float Share)> shares = Sim.WorkShares(building);
            foreach ((ResourceField field, _) in shares)
            {
                worked.Add((building, field.Type));
            }
            if (shares.Count == 0 && Sim.DeepSiteAround(building) is not null && Sim.OutputOf(building) is ResourceType mined)
            {
                // A deep level with no live field works its site.
                worked.Add((building, mined));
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
        // A kept field beyond the network is chosen again now and then, for one that came in reach (a Forester's plot).
        if (_fieldChoice.TryGetValue((type, unworked), out (ResourceField Field, double At) choice) && choice.Field is var kept
            && kept.Workable && !_unreachable.Contains(kept.Id)
            && (!unworked || !_noSpotUntil.TryGetValue(kept.Id, out double until) || _context.Time >= until)
            && (!unworked || Sim.ExtractorsWorking(kept).Count == 0)
            && (!unworked || _context.Time - choice.At < RechooseSeconds || InNetworkReach(kept)))
        {
            return kept;
        }
        ResourceField? chosen = ChooseField(type, unworked);
        if (chosen is not null)
        {
            _fieldChoice[(type, unworked)] = (chosen, _context.Time);
        }
        return chosen;
    }

    private const int RechooseSeconds = 30;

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
            // A field the network covers, or a hub could reach from an anchor with a free slot, before
            // a nearer one that waits for an Outpost (whose Steel may come from this very deposit).
            List<(float, ResourceField)> reachable = fields.Where(f => InNetworkReach(f.Field)).ToList();
            if (reachable.Count > 0)
            {
                fields = reachable;
            }
        }
        float nearest = fields[0].Distance;
        int ties = fields.Count(f => f.Distance <= nearest * 1.1f + 0.5f);
        return fields[_context.Random.Pick(BotStream.Ties, Math.Min(ties, 4))].Field;
    }

    private bool InNetworkReach(ResourceField field)
    {
        return InNetworkReach(field.Center);
    }

    /// <summary>Whether a point lies where an online anchor or hub covers, or a hub could from an anchor with a free slot.</summary>
    private bool InNetworkReach(Vector3 center)
    {
        if (Sim.Buildings.Any(b => b.Online && b.Def.CoverageRadius > 0f && b.Position.DistanceTo(center) <= b.Def.CoverageRadius))
        {
            return true;
        }
        float covers = new BuildingKey(BuildingType.SmallHub, 1).Def.CoverageRadius - 1f;
        return Sim.OnlineAnchors.Any(a => Sim.HubsOf(a).Count < Sim.SlotsOf(a) && a.Position.DistanceTo(center) <= a.Def.HubReach + covers);
    }
}
