using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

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

    /// <summary>Outposts that have had a building on their network: only these can go idle.</summary>
    private readonly HashSet<int> _usedOutposts = new();

    /// <summary>When each Outpost was first found serving nothing, while it still is.</summary>
    private readonly Dictionary<int, double> _idleSince = new();

    /// <summary>How long an Outpost serves nothing before it comes down (once its last building is gone).</summary>
    private const double IdleOutpostSeconds = 300;
    private readonly List<int> _saving = new();
    private readonly Dictionary<ResourceType, double> _starvedSince = new();
    private ResourceType? _savingFuel;
    private int _savingExtractors;
    private double _lastRest = double.NegativeInfinity;

    private void UpkeepNeed()
    {
        EndStopgaps();
        EndFallbacks();
        RestDroppedMakers();
        ManageDeepOutputs();
        DemolishDeadExtractors();
        DemolishUncutForesters();
        DemolishIdleOutposts();
        SaveFuel();
        SpareWantedFuel();
        RestSurplusBurner();
    }

    /// <summary>
    /// Saving a fuel whose own extractor costs it (Wood: a Lumber Camp costs Wood). When the stock
    /// has stayed under that cost, or under what is wanted of it (a Mine waiting on Wood while
    /// burners eat every unit), for <see cref="StarvedSeconds"/> (at once with no extractor of it
    /// working), everything that burns or consumes the fuel is switched off, one per think, so what
    /// comes in pays for another extractor and the wanted build, and every think one more extractor
    /// is sought (reaching the network out to a field beyond it); once one more extractor stands, or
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
                // More of it is sought every think while saving, not only once every consumer is off.
                SwitchOffConsumerOf(saving);
                AddExtractorFor(saving);
                return;
            }
            _savingFuel = null;
        }
        if (FuelToSave() is ResourceType fuel)
        {
            _savingFuel = fuel;
            _savingExtractors = ExtractorsOf(fuel).Count();
            SwitchOffConsumerOf(fuel);
            AddExtractorFor(fuel);
            return;
        }
        foreach (int id in _saving.ToList())
        {
            if (Sim.BuildingById(id) is not Building building || building.Enabled)
            {
                _saving.Remove(id);
                continue;
            }
            if (_context.Act("switch on", $"{building.Def.Name} #{id} (fuel saved)", () => Sim.SetBuildingEnabled(id, true), building.Def.Name))
            {
                _saving.Remove(id);
            }
            return;
        }
    }

    private const float RecoveredFraction = 0.5f;

    /// <summary>A fuel burners are moved onto keeps at least this much in storage over what is held for it.</summary>
    private const float SpareFuelMargin = 50f;

    /// <summary>Burners moved off a wanted fuel, with the fuel they spare.</summary>
    private readonly Dictionary<int, ResourceType> _sparing = new();

    /// <summary>
    /// Sparing a fuel deposit wanted for something else (Coal for Steel) that no extractor of it
    /// works: burners on Best would eat it as it is harvested by hand. One burner a think that
    /// would burn it is set to another fuel it can burn with <see cref="SpareFuelMargin"/> to spare
    /// over what is held for that fuel; a moved burner goes back to Best, one a think, once the
    /// fuel it burns has run out or is down to what is held for it, or an extractor of the fuel it
    /// spares works.
    /// </summary>
    private void SpareWantedFuel()
    {
        foreach ((int id, ResourceType spared) in _sparing.ToList())
        {
            // One upgraded to a level that burns nothing (an Electric Smelter) keeps no fuel choice to undo.
            if (Sim.BuildingById(id) is not Building building || !building.Def.BurnsFuel || building.FuelChoice is not ResourceType burning)
            {
                _sparing.Remove(id);
                continue;
            }
            if (!building.Built)
            {
                continue;
            }
            if ((Stock(burning) < Math.Max(1f, HeldFuel(burning)) || Worked(spared))
                && _context.Act("burn", $"Best at {building.Def.Name} #{id} (done sparing {Names.Of(spared)})", () => Sim.SetFuelChoice(id, null), building.Def.Name))
            {
                _sparing.Remove(id);
                return;
            }
        }
        foreach (ResourceType fuel in ResourceDefs.Combustibles.Where(f => Makers.IsDeposit(f) && Unsupplied(f)))
        {
            foreach (Building burner in Sim.Buildings
                .Where(b => b.Enabled && b.Built && b.Def.BurnsFuel && b.Def.Fuels.Contains(fuel) && b.FuelChoice is null)
                .OrderByDescending(b => b.Def.IsProvider)
                .ThenBy(b => b.Id))
            {
                ResourceType? other = burner.Def.Fuels
                    .Where(f => f != fuel && Stock(f) >= HeldFuel(f) + SpareFuelMargin)
                    .OrderByDescending(Stock)
                    .ThenBy(f => f)
                    .Select(f => (ResourceType?)f)
                    .FirstOrDefault();
                if (other is not ResourceType chosen)
                {
                    continue;
                }
                if (_context.Act("burn", $"{Names.Of(chosen)} at {burner.Def.Name} #{burner.Id} (sparing {Names.Of(fuel)})", () => Sim.SetFuelChoice(burner.Id, chosen), burner.Def.Name))
                {
                    _sparing[burner.Id] = fuel;
                }
                return;
            }
        }
    }

    /// <summary>A fuel deposit wanted beyond its stock with no extractor of it working.</summary>
    private bool Unsupplied(ResourceType fuel)
    {
        return WantOf(fuel) > Stock(fuel) + 0.01f && !Worked(fuel);
    }

    private bool Worked(ResourceType deposit)
    {
        return ExtractorsOf(deposit).Any(b => Sim.BuildingStatusOf(b).State == BuildingState.Working);
    }

    /// <summary>What a fuel keeps in storage before burners are moved onto it: its extractor's cost of it, or what is wanted of it.</summary>
    private float HeldFuel(ResourceType fuel)
    {
        float cost = Makers.IsDeposit(fuel)
            ? BuildingDefs.For(Makers.ExtractorFor(fuel).Type).Cost.Where(c => c.Type == fuel).Sum(c => c.Amount)
            : 0f;
        return Math.Max(cost, Math.Min(WantOf(fuel), Sim.StorageLimit(fuel)));
    }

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
        if (_context.Act("switch off", $"{consumer.Def.Name} #{consumer.Id} (saving {Names.Of(fuel)})", () => Sim.SetBuildingEnabled(consumer.Id, false), consumer.Def.Name))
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
            if (_context.Act("switch on", $"rested {Sim.BuildingById(id)!.Def.Name} #{id}", () => Sim.SetBuildingEnabled(id, true), Sim.BuildingById(id)!.Def.Name))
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
            if (_context.Act("switch off", $"surplus {burner.Def.Name} #{burner.Id} ({type})", () => Sim.SetBuildingEnabled(burner.Id, false), burner.Def.Name))
            {
                _rested.Add((burner.Id, type));
                _lastRest = _context.Time;
            }
            return;
        }
    }

    /// <summary>
    /// Demolishes an online Outpost that once had a building on its network and has served nothing
    /// for <see cref="IdleOutpostSeconds"/> since: no building of its network (Relays aside), none being built in its reach, and no field of a
    /// wanted deposit in its reach. Its refund comes back, the Relays out to it follow one a think,
    /// and the next deposit beyond the network gets an Outpost beside it instead.
    /// </summary>
    private void DemolishIdleOutposts()
    {
        foreach (Building outpost in Sim.Buildings.Where(b => b.Type == BuildingType.Outpost && b.Built && b.Online).OrderBy(b => b.Id).ToList())
        {
            if (Sim.Buildings.Any(b => ReferenceEquals(b.Anchor, outpost) && b.Id != outpost.Id && !b.Def.IsRelay))
            {
                _usedOutposts.Add(outpost.Id);
            }
            // A new Outpost waits for what it was placed for, however long that takes to afford.
            if (!_usedOutposts.Contains(outpost.Id) || OutpostServes(outpost))
            {
                _idleSince.Remove(outpost.Id);
                continue;
            }
            if (!_idleSince.TryGetValue(outpost.Id, out double since))
            {
                _idleSince[outpost.Id] = _context.Time;
                continue;
            }
            if (_context.Time - since < IdleOutpostSeconds)
            {
                continue;
            }
            int id = outpost.Id;
            if (_context.Act("demolish", $"{outpost.Def.Name} #{id} (serves nothing)", () => Sim.TryDestroyBuilding(id), outpost.Def.Name, "serves nothing"))
            {
                _idleSince.Remove(id);
                _usedOutposts.Remove(id);
                _worked = null;
            }
            return;
        }
        DemolishDeadRelays();
    }

    private bool OutpostServes(Building outpost)
    {
        float reach = outpost.Def.HubReach + new BuildingKey(BuildingType.SmallHub, 1).Def.CoverageRadius;
        foreach (Building building in Sim.Buildings)
        {
            if (building.Id == outpost.Id || building.Def.IsRelay)
            {
                continue;
            }
            if (ReferenceEquals(building.Anchor, outpost) || (!building.Built && building.Position.DistanceTo(outpost.Position) <= reach))
            {
                return true;
            }
        }
        foreach (ResourceType deposit in Enum.GetValues<ResourceType>().Where(Makers.IsDeposit))
        {
            bool wanted = WantOf(deposit) > 0f || _beyondSince.ContainsKey(deposit) || _savingFuel == deposit;
            if (!wanted)
            {
                continue;
            }
            float work = Sim.WorkRadius(BuildingDefs.For(Makers.ExtractorFor(deposit).Type));
            if (Known.Fields(deposit).Any(f => f.Field.Workable && Simulation.DistanceToField(outpost.Position, f.Field) <= reach + work))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Demolishes a Relay no online Outpost is reached through (its Outpost came down), one a
    /// think; none while an Outpost still waits offline for its Relays.
    /// </summary>
    private void DemolishDeadRelays()
    {
        if (Sim.Buildings.Any(b => b.Type == BuildingType.Outpost && !b.Online))
        {
            return;
        }
        var used = new HashSet<int>();
        foreach (Building outpost in Sim.Buildings.Where(b => b.Type == BuildingType.Outpost && b.Online))
        {
            for (Building? link = outpost.LinkedFrom; link is not null && link.Def.IsRelay; link = link.LinkedFrom)
            {
                used.Add(link.Id);
            }
        }
        Building? dead = Sim.Buildings.Where(b => b.Def.IsRelay && b.Built && !used.Contains(b.Id)).OrderBy(b => b.Id).FirstOrDefault();
        if (dead is not null)
        {
            int id = dead.Id;
            _context.Act("demolish", $"{dead.Def.Name} #{id} (links no Outpost)", () => Sim.TryDestroyBuilding(id), dead.Def.Name, "links no Outpost");
        }
    }

    /// <summary>
    /// Demolishes a Forester no Lumber Camp can reach (packed in by later buildings, it grows Wood
    /// nothing cuts); Wood still wanted builds a new one where a camp fits.
    /// </summary>
    private void DemolishUncutForesters()
    {
        foreach (Building forester in Sim.Buildings.Where(b => b.Type == BuildingType.Forester && b.Built).OrderBy(b => b.Id).ToList())
        {
            if (WorkedBeside(forester) || !Uncuttable(forester))
            {
                continue;
            }
            int id = forester.Id;
            int plot = forester.Plot!.Id;
            (int X, int Z) spot = (forester.AnchorX, forester.AnchorZ);
            if (_context.Act("demolish", $"{forester.Def.Name} #{id} (no room to cut its plot)", () => Sim.TryDestroyBuilding(id), forester.Def.Name, "no room to cut its plot"))
            {
                _noSpotUntil.Remove(plot);
                _uncutForesterSpots.Add(spot);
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
                    && f.Position.DistanceTo(building.Position) <= Sim.WorkRadius(building.Def) + ForesterReach);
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
            // Beside its own worked-out field, at a tier that reaches its deep level, it is upgraded instead.
            if (UpgradeTowardDeep(building))
            {
                return;
            }
            int id = building.Id;
            if (_context.Act("demolish", $"{building.Def.Name} #{id} (fields ran out)", () => Sim.TryDestroyBuilding(id), building.Def.Name, "fields ran out"))
            {
                _deadSince.Remove(id);
                _worked = null;
            }
            return;
        }
    }
}
