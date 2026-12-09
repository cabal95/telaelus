using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Upkeep a player does without thinking: saving Wood for a Lumber Camp when the fires eat it all,
/// switching off fuel-burning providers the load does not need (a burner burns fuel whenever it is
/// on), switching them back on before building another, and demolishing extractors whose fields
/// ran out.
/// </summary>
public sealed partial class PlannerBot
{
    /// <summary>Free capacity a type keeps, as a fraction of its supply, before a burner is rested; above the build headroom so the two do not flap.</summary>
    private const float RestFreeFraction = 0.3f;
    private const double RestEverySeconds = 60;
    private const double DeadExtractorSeconds = 60;
    private const double StarvedSeconds = 180;

    private readonly List<(int Id, CapacityType Type)> _rested = new();
    private readonly Dictionary<int, double> _deadSince = new();
    private readonly List<int> _saving = new();
    private readonly Dictionary<ResourceType, double> _starvedSince = new();
    private ResourceType? _savingFuel;
    private int _savingExtractors;
    private double _lastRest = double.NegativeInfinity;

    private void UpkeepNeed()
    {
        DemolishDeadExtractors();
        SaveFuel();
        RestSurplusBurner();
    }

    /// <summary>
    /// Saving a fuel whose own extractor costs it (Wood: a Lumber Camp costs Wood). When the stock
    /// has stayed under that cost, or under what is wanted of it (a Mine waiting on Wood while
    /// burners eat every unit), for <see cref="StarvedSeconds"/> (at once with no extractor of it
    /// working), everything that burns or consumes the fuel is switched off, one per think, so what
    /// comes in pays for another extractor and the wanted build; once one more extractor stands, or
    /// the stock is back above half its storage, they come back on.
    /// </summary>
    private void SaveFuel()
    {
        _saving.RemoveAll(id => Sim.BuildingById(id) is null);
        if (_savingFuel is ResourceType saving)
        {
            // Saving ends with a new extractor, or once the stock is back above half its storage.
            if (ExtractorsOf(saving).Count() <= _savingExtractors && Stock(saving) < Sim.StorageLimit(saving) * RecoveredFraction)
            {
                if (!SwitchOffConsumerOf(saving))
                {
                    AddExtractorFor(saving);
                }
                return;
            }
            _savingFuel = null;
        }
        if (FuelToSave() is ResourceType fuel)
        {
            _savingFuel = fuel;
            _savingExtractors = ExtractorsOf(fuel).Count();
            SwitchOffConsumerOf(fuel);
            return;
        }
        foreach (int id in _saving.ToList())
        {
            if (Sim.BuildingById(id) is not Building building || building.Enabled)
            {
                _saving.Remove(id);
                continue;
            }
            if (_context.Act("switch on", $"{building.Def.Name} #{id} (fuel saved)", () => Sim.SetBuildingEnabled(id, true)))
            {
                _saving.Remove(id);
            }
            return;
        }
    }

    private const float RecoveredFraction = 0.5f;

    private ResourceType? FuelToSave()
    {
        foreach (ResourceType fuel in ResourceDefs.Combustibles)
        {
            if (!Makers.IsDeposit(fuel))
            {
                continue;
            }
            float cost = BuildingDefs.For(Makers.ExtractorFor(fuel).Type).Cost.Where(c => c.Type == fuel).Sum(c => c.Amount);
            // Short of what is wanted of it too (a Mine's Wood), when burners eat it as it comes in.
            float need = Math.Max(cost, Math.Min(WantOf(fuel), Sim.StorageLimit(fuel)));
            if (cost <= 0f || Stock(fuel) >= need || !Consumers(fuel).Any())
            {
                _starvedSince.Remove(fuel);
                continue;
            }
            if (!_starvedSince.TryGetValue(fuel, out double since))
            {
                since = _context.Time;
                _starvedSince[fuel] = since;
            }
            bool working = ExtractorsOf(fuel).Any(b => Sim.BuildingStatusOf(b).State == BuildingState.Working);
            if (!working || _context.Time - since >= StarvedSeconds)
            {
                return fuel;
            }
        }
        return null;
    }

    /// <summary>Switched-on buildings that burn a fuel or take it into their current recipe.</summary>
    private IEnumerable<Building> Consumers(ResourceType fuel)
    {
        return Sim.Buildings.Where(b => b.Enabled && b.Built
            && ((b.Def.BurnsFuel && b.Def.Fuels.Contains(fuel)) || (b.Recipe is Recipe recipe && recipe.Inputs.Any(i => i.Type == fuel))));
    }

    /// <summary>Switches off the next consumer of a fuel; false when none is left on.</summary>
    private bool SwitchOffConsumerOf(ResourceType fuel)
    {
        Building? consumer = Consumers(fuel)
            .OrderByDescending(b => b.Def.IsProvider)
            .ThenBy(b => b.Id)
            .FirstOrDefault();
        if (consumer is null)
        {
            return false;
        }
        if (_context.Act("switch off", $"{consumer.Def.Name} #{consumer.Id} (saving {Names.Of(fuel)})", () => Sim.SetBuildingEnabled(consumer.Id, false)))
        {
            _saving.Add(consumer.Id);
        }
        return true;
    }

    /// <summary>One more extractor on an unworked field of a deposit (its cost demanded, so harvested by hand when short), or exploring for a field.</summary>
    private void AddExtractorFor(ResourceType deposit)
    {
        PlaceExtractor(Makers.ExtractorFor(deposit), deposit, $"more {Names.Of(deposit)}");
    }

    private bool SavingFuel => _savingFuel is not null;

    /// <summary>Switches a rested burner of a type back on. True when one was.</summary>
    private bool WakeRested(CapacityType type)
    {
        _rested.RemoveAll(entry => Sim.BuildingById(entry.Id) is not Building b || b.Enabled);
        foreach ((int id, CapacityType restedType) in _rested.ToList())
        {
            if (restedType != type)
            {
                continue;
            }
            if (_context.Act("switch on", $"rested {Sim.BuildingById(id)!.Def.Name} #{id}", () => Sim.SetBuildingEnabled(id, true)))
            {
                _rested.RemoveAll(entry => entry.Id == id);
                return true;
            }
        }
        return false;
    }

    private void RestSurplusBurner()
    {
        if (_context.Time - _lastRest < RestEverySeconds)
        {
            return;
        }
        foreach (CapacityType type in Simulation.CapacityTypes)
        {
            // Load the bot switched off comes back before a burner rests.
            if (Sim.Capacity(type).State != CapacityState.Normal || _shed.Any(entry => entry.Type == type))
            {
                continue;
            }
            float supply = 0f;
            float demand = 0f;
            foreach (Building building in Sim.Buildings.Where(b => b.Enabled && b.Online))
            {
                supply += building.Def.Supply(type);
                demand += building.Def.Draw(type);
            }
            Building? burner = Sim.Buildings
                .Where(b => b.Enabled && b.Online && b.Def.BurnsFuel && b.Def.Supply(type) > 0f && b.Def.Draws.Count == 0)
                .OrderByDescending(b => b.Id)
                .FirstOrDefault(b => supply - b.Def.Supply(type) - demand >= RestFreeFraction * (supply - b.Def.Supply(type)));
            if (burner is null)
            {
                continue;
            }
            if (_context.Act("switch off", $"surplus {burner.Def.Name} #{burner.Id} ({type})", () => Sim.SetBuildingEnabled(burner.Id, false)))
            {
                _rested.Add((burner.Id, type));
                _lastRest = _context.Time;
            }
            return;
        }
    }

    /// <summary>Demolishes an extractor left with no field in range for a while; its refund and buffer come back to the stockpile.</summary>
    private void DemolishDeadExtractors()
    {
        foreach (Building building in Sim.Buildings.Where(b => b.Def.IsExtractor).OrderBy(b => b.Id).ToList())
        {
            // A Forester's plot regrows after each cutting: the extractor beside it waits for it.
            bool dead = Sim.BuildingStatusOf(building).IdleReason == "No fields in range"
                && !Sim.Buildings.Any(f => f.Type == BuildingType.Forester
                    && f.Position.DistanceTo(building.Position) <= building.Def.WorkRadius + ForesterReach);
            if (!dead)
            {
                _deadSince.Remove(building.Id);
                continue;
            }
            if (!_deadSince.TryGetValue(building.Id, out double since))
            {
                _deadSince[building.Id] = _context.Time;
                continue;
            }
            if (_context.Time - since < DeadExtractorSeconds)
            {
                continue;
            }
            int id = building.Id;
            if (_context.Act("demolish", $"{building.Def.Name} #{id} (fields ran out)", () => Sim.TryDestroyBuilding(id)))
            {
                _deadSince.Remove(id);
                _worked = null;
            }
            return;
        }
    }
}
