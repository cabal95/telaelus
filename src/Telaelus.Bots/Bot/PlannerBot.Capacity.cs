using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Capacity shortfalls. For each capacity type in a Blackout, or a Brownout past its tolerance:
/// fix a supply that fell (fuel, network) rather than build; shed idle load (switching off idle
/// consumers nothing current needs); build supply when shedding cannot help or keeps recurring.
/// Switched-off buildings are switched back on when they are needed and the type has room.
/// </summary>
public sealed partial class PlannerBot
{
    private readonly List<(int Id, CapacityType Type)> _shed = new();
    private readonly Dictionary<CapacityType, List<double>> _shedTimes = new();
    private readonly double?[] _shortSince;
    private readonly float[] _lastSupply;

    private void CapacityNeed()
    {
        SwitchBackOn();
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            int off = _shed.Count(s => s.Type == type);
            if (off > 0)
            {
                _context.Recorder.SwitchedOff(type, off * _context.Elapsed);
            }
            CapacityReading reading = Sim.Capacity(type);
            int t = (int)type;
            if (reading.State == CapacityState.Normal)
            {
                _shortSince[t] = null;
                _lastSupply[t] = reading.Supply;
                continue;
            }
            if (_shortSince[t] is null)
            {
                _shortSince[t] = _context.Time;
                _context.Recorder.Shortfall(type, supplyFell: reading.Supply < _lastSupply[t] - 0.01f);
            }
            if (FixSupply(type))
            {
                continue;
            }
            if (ShedsInWindow(type) < Settings.ShedLimit && ShedCandidate(type) is Building idle)
            {
                if (_context.Act("switch off", $"{idle.Def.Name} #{idle.Id} ({type})", () => Sim.SetBuildingEnabled(idle.Id, false), idle.Def.Name))
                {
                    _shed.Add((idle.Id, type));
                    ShedTimesOf(type).Add(_context.Time);
                    _context.Recorder.Shed(type);
                }
                continue;
            }
            if (reading.State == CapacityState.Brownout && _context.Time - _shortSince[t]!.Value < Settings.BrownoutToleranceMinutes * 60)
            {
                continue;
            }
            BuildProvider(type, forShortfall: true, null);
        }
    }

    /// <summary>A supply problem: a rested burner is switched back on, a provider waiting for fuel gets fuel, one offline gets the network back. True when one was found.</summary>
    private bool FixSupply(CapacityType type)
    {
        if (WakeRested(type))
        {
            return true;
        }
        foreach (Building provider in Sim.Buildings.Where(b => b.Enabled && b.Def.Supply(type) > 0f).OrderBy(b => b.Id))
        {
            if (!provider.Built)
            {
                // Its supply is coming: wait for it to be built.
                return true;
            }
            BuildingStatus status = Sim.BuildingStatusOf(provider);
            if (status.IdleReason == "Waiting for fuel")
            {
                DemandFuel(provider.Def, waiting: true);
                CollectFuelByHand(provider.Def);
                return true;
            }
            if (!provider.Online)
            {
                ExtendNetwork(provider.Position);
                return true;
            }
        }
        return false;
    }

    /// <summary>Walks to a collector's buffer holding a fuel the burner takes, to collect it by hand.</summary>
    private void CollectFuelByHand(BuildingDef burner)
    {
        Building? holder = Sim.Buildings
            .Where(b => b.Def.IsCollector && !Skipped(b) && burner.Fuels.Any(f => b.Output.GetValueOrDefault(f) >= 1f))
            .OrderBy(b => b.Position.DistanceTo(Sim.Player.Position))
            .ThenBy(b => b.Id)
            .FirstOrDefault();
        if (holder is not null)
        {
            Propose(new CollectTask(holder), $"collect fuel for {burner.Name}");
        }
    }

    private List<double> ShedTimesOf(CapacityType type)
    {
        if (!_shedTimes.TryGetValue(type, out List<double>? times))
        {
            times = new List<double>();
            _shedTimes[type] = times;
        }
        return times;
    }

    private int ShedsInWindow(CapacityType type)
    {
        double since = _context.Time - Settings.ShedWindowMinutes * 60;
        return ShedTimesOf(type).Count(time => time >= since);
    }

    /// <summary>
    /// The next consumer of a type to switch off: switched on, online, idle (or a collector of only
    /// Plenty resources), never a provider, hub, store, or Depot, and not needed now. A Research Lab
    /// with no project comes first, then the latest plan step a building serves, then by id.
    /// </summary>
    private Building? ShedCandidate(CapacityType type)
    {
        return Sim.Buildings
            .Where(b => b.Enabled && b.Online && b.Def.Draw(type) > 0f && !b.Def.IsProvider && !b.Def.IsHub
                && b.Def.Storage == StorageRole.None && b.Def.TruckSlots == 0
                && (Sim.BuildingStatusOf(b).State == BuildingState.Idle || CollectsOnlyPlenty(b))
                && !IsNeeded(b))
            .OrderBy(b => b.Def.Researches && Sim.ActiveResearch is null ? 0 : 1)
            .ThenByDescending(StepServed)
            .ThenBy(b => b.Id)
            .FirstOrDefault();
    }

    private bool CollectsOnlyPlenty(Building building)
    {
        if (!building.Def.IsCollector)
        {
            return false;
        }
        if (building.WorkedFields.Count > 0)
        {
            return building.WorkedFields.Keys.All(IsPlenty);
        }
        List<ResourceType> worked = WorkedBy(building).ToList();
        return (worked.Count > 0 ? worked : building.Def.Works).All(IsPlenty);
    }

    private int StepServed(Building building)
    {
        PlanStep? step = _plan.Steps.FirstOrDefault(s => s.Building is BuildingKey key && key.Type == building.Type && key.Level == building.Level);
        return step?.Index ?? _plan.Steps.Count;
    }

    /// <summary>Whether a building is needed now: a lab with research to do, a maker or extractor of something short.</summary>
    private bool IsNeeded(Building building)
    {
        if (building.Def.Researches)
        {
            return Sim.ActiveResearch is not null
                || _plan.Steps.Any(s => s.Project is ResearchProject p && !_done[s.Index] && Sim.CanStartResearch(p));
        }
        if (building.Def.IsExtractor)
        {
            return WorkedBy(building).Any(WaitedOn);
        }
        return building.Recipes.Any(recipe => WaitedOn(recipe.Outputs[0].Type) && !CollectsOnlyPlenty(building));
    }

    /// <summary>
    /// Switches the first needed building the bot switched off whose draws fit back on; one that does
    /// not fit holds up none behind it. With none that fits, the first one's lacking capacity gets
    /// room: an idle consumer of it that nothing needs is switched off, or else supply is built.
    /// </summary>
    private void SwitchBackOn()
    {
        _shed.RemoveAll(entry => Sim.BuildingById(entry.Id) is not Building b || b.Enabled);
        CapacityType? lacking = null;
        foreach ((int id, CapacityType _) in _shed.ToList())
        {
            Building building = Sim.BuildingById(id)!;
            if (!IsNeeded(building))
            {
                continue;
            }
            // It comes back into the supply that is free: the headroom is for new consumers, and a
            // generator for it may need what it makes (Iron Ore for the generator's Iron).
            if (building.Def.Draws.OrderBy(pair => pair.Key).FirstOrDefault(pair => !CapacityFits(pair.Key, pair.Value, headroom: false)) is { Value: > 0f } unfit)
            {
                lacking ??= unfit.Key;
                continue;
            }
            if (_context.Act("switch on", $"{building.Def.Name} #{id}", () => Sim.SetBuildingEnabled(id, true), building.Def.Name))
            {
                _shed.RemoveAll(entry => entry.Id == id);
            }
            return;
        }
        if (lacking is not CapacityType type)
        {
            return;
        }
        // Not counted in ShedTimesOf: that limit is for shortfalls that keep coming back.
        if (ShedCandidate(type) is Building idle)
        {
            if (_context.Act("switch off", $"{idle.Def.Name} #{idle.Id} (making room, {type})", () => Sim.SetBuildingEnabled(idle.Id, false), idle.Def.Name))
            {
                _shed.Add((idle.Id, type));
                _context.Recorder.Shed(type);
            }
            return;
        }
        // Switched off, a building's draw counts as no demand, so no shortfall would ever build the supply it needs.
        BuildProvider(type, forShortfall: false, null);
    }

    /// <summary>
    /// Whether a new draw fits a type with headroom: the nominal supply of the switched-on, online
    /// providers, less what the switched-on, online consumers draw and the new draw, keeps the
    /// headroom fraction of the supply free. A building under construction that will be online
    /// counts as it will be once built, and a provider the bot rested or switched off to save its
    /// fuel counts as on (a shortfall wakes it; saving ends when the fuel is back). Without the
    /// headroom, the draw only has to fit what is free.
    /// </summary>
    private bool CapacityFits(CapacityType type, float draw, bool headroom = true)
    {
        if (draw <= 0f)
        {
            return true;
        }
        float supply = 0f;
        float demand = 0f;
        foreach (Building building in Sim.Buildings)
        {
            bool on = building.Enabled || _rested.Any(r => r.Id == building.Id) || _saving.Contains(building.Id);
            if (on && (building.Online || (!building.Built && Sim.WouldBeOnline(building.Type, building.AnchorX, building.AnchorZ, building.Facing))))
            {
                supply += building.Def.Supply(type);
                demand += building.Def.Draw(type);
            }
        }
        double keep = headroom ? Settings.HeadroomFraction * supply : 0.0;
        return supply > 0f && supply - demand - draw >= keep - 0.001f;
    }

    /// <summary>A built burner supplying a type that is out of fuel or switched off to save it, or null.</summary>
    private Building? StarvedBurner(CapacityType type)
    {
        return Sim.Buildings
            .Where(b => b.Built && b.Def.BurnsFuel && b.Def.Supply(type) > 0f)
            .Where(b => _saving.Contains(b.Id) || (b.Enabled && Sim.BuildingStatusOf(b).IdleReason == "Waiting for fuel"))
            .OrderBy(b => b.Id)
            .FirstOrDefault();
    }

    private const double RiverCheckSeconds = 60;
    private const float RiverSearchRadius = 80f;

    private double _riverCheckedAt = double.NegativeInfinity;
    private bool _riverSpot;

    /// <summary>Whether an explored river bank near the HQ would take a Water Wheel, checked at most once a minute.</summary>
    private bool RiverSpotKnown()
    {
        if (_context.Time - _riverCheckedAt >= RiverCheckSeconds)
        {
            _riverCheckedAt = _context.Time;
            _riverSpot = RiverSearches().Any(search => Placement.Find(Sim, _context.Random, BuildingType.WaterWheel, search.Center,
                search.Radius, requireOnline: false, search.Accept, log: Searches, purpose: "river check") is not null);
        }
        return _riverSpot;
    }

    private double _pumpCheckedAt = double.NegativeInfinity;
    private bool _pumpSpot;

    /// <summary>Whether a new Water Pump would come online somewhere it may look, checked at most once a minute.</summary>
    private bool OnlinePumpSpot()
    {
        if (_context.Time - _pumpCheckedAt >= RiverCheckSeconds)
        {
            _pumpCheckedAt = _context.Time;
            BuildingKey pump = Makers.ProviderOf(CapacityType.Water);
            _pumpSpot = SearchesFor(pump).Any(search => Placement.Find(Sim, _context.Random, pump.Type, search.Center,
                search.Radius, requireOnline: true, search.Accept, log: Searches, purpose: "pump check") is not null);
        }
        return _pumpSpot;
    }

    /// <summary>Whether a level is open, or its research runs or can start now (prerequisites done, fee paid or in stock).</summary>
    private bool LevelWithin(BuildingKey key)
    {
        if (Sim.IsUnlocked(key.Type, key.Level))
        {
            return true;
        }
        return ResearchDefs.UnlockingLevel(key.Type, key.Level) is ResearchProject project
            && (Sim.ActiveResearch == project || Sim.CanStartResearch(project));
    }

    /// <summary>One level more of the lowest-level Water Pump standing, or null with none or every one at its top level.</summary>
    private BuildingKey? PumpUpgrade()
    {
        BuildingType pump = Makers.ProviderOf(CapacityType.Water).Type;
        int lowest = Sim.Buildings.Where(b => b.Type == pump && b.Built).Select(b => b.Level).DefaultIfEmpty(0).Min();
        return lowest >= 1 && lowest < BuildingDefs.Levels(pump) ? new BuildingKey(pump, lowest + 1) : null;
    }

    /// <summary>
    /// Builds a provider of a type (fueling or reconnecting an existing one comes first): for Power a
    /// Water Wheel when an explored river takes one, else the Burner Generator; the Water Pump facing water.
    /// </summary>
    private void BuildProvider(CapacityType type, bool forShortfall, BuildingKey? key)
    {
        if (FixSupply(type))
        {
            return;
        }
        BuildingKey provider = key ?? Makers.ProviderOf(type);
        // Power that burns nothing comes first, as players build it: a Water Wheel wherever an explored river allows one.
        if (key is null && type == CapacityType.Power && RiverSpotKnown())
        {
            bool wasReaching = _reachingOut;
            _reachingOut = false;
            BuildResult wheel = Build(new BuildingKey(BuildingType.WaterWheel, 1), null, $"supplies {type}");
            bool reaching = _reachingOut;
            _reachingOut |= wasReaching;
            if (wheel == BuildResult.Placed)
            {
                _context.Recorder.ProviderBuilt(type, forShortfall);
            }
            if (wheel != BuildResult.Blocked || reaching)
            {
                return;
            }
            // No bank takes a wheel now, and the network is not reaching out to one: a generator
            // instead, rather than wait on a wheel that cannot be placed.
            _riverSpot = false;
        }
        // Water with no online spot for another pump: a level more on a pump already standing comes
        // before the network reaches out (researching that level first when its research can start
        // now: a fee that takes what the Water is for would wait on it forever).
        if (key is null && type == CapacityType.Water && PumpUpgrade() is BuildingKey upgrade && LevelWithin(upgrade) && !OnlinePumpSpot())
        {
            BuildResult raised = Build(upgrade, null, $"supplies {type}");
            if (raised == BuildResult.Placed)
            {
                _context.Recorder.ProviderBuilt(type, forShortfall);
            }
            if (raised != BuildResult.Blocked)
            {
                return;
            }
        }
        if (provider.Def.BurnsFuel && StarvedBurner(type) is not null)
        {
            // Another burner would starve beside it: fuel, not fires, is what is short.
            return;
        }
        bool wasReachingOut = _reachingOut;
        _reachingOut = false;
        BuildResult built = Build(provider, null, $"supplies {type}");
        bool reachingOut = _reachingOut;
        _reachingOut |= wasReachingOut;
        if (built == BuildResult.Placed)
        {
            _context.Recorder.ProviderBuilt(type, forShortfall);
        }
        // No pump fits anywhere and the network is not reaching out to one: the next pump level,
        // working toward its research (fee and prerequisites) when it cannot start yet, rather than
        // exploring for water that is not there.
        if (built == BuildResult.Blocked && !reachingOut && key is null && type == CapacityType.Water
            && PumpUpgrade() is BuildingKey next && !LevelWithin(next))
        {
            Build(next, null, $"supplies {type}");
        }
    }
}
