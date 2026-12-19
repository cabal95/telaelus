using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Capacity on the HQ network (Power, Water, Sand). Each tick, before buildings work: switched-on
/// fuel-burning providers burn (a Burner Generator whenever it is on, online or not); then, for
/// each capacity type in order, supply is what every online, switched-on provider that runs
/// supplies (scaled by its own speed, so a Pumping Station in a power brownout supplies less), and
/// demand what every online, switched-on consumer draws, working or not. Overload is demand over
/// supply less 1; consumers run at 1 less twice the overload, and past 25% over every consumer of
/// that type stops. A consumer of several types runs at the slowest. Offline consumers get
/// nothing. Fuel burns one unit at a time for its burn time, taken from the fuel slot first and
/// then (online) from storage: the chosen fuel, or with Best the longest-burning one at hand.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The most overload a brownout allows before it is a blackout.</summary>
    public const float BrownoutLimit = 0.25f;

    /// <summary>The speed of a type in a brownout, however far over its supply.</summary>
    public const float BrownoutSpeed = 0.75f;

    public static readonly CapacityType[] CapacityTypes = Enum.GetValues<CapacityType>();

    /// <summary>Capacity types whose blackout has been raised and that have not been back to normal since.</summary>
    private readonly HashSet<CapacityType> _blackoutRaised = new();

    private readonly CapacityReading[] _capacity = Enumerable.Repeat(CapacityReading.Idle, CapacityTypes.Length).ToArray();

    /// <summary>A capacity type's supply, demand, speed, and state this tick.</summary>
    public CapacityReading Capacity(CapacityType type)
    {
        return _capacity[(int)type];
    }

    /// <summary>The state a type's demand and supply give (also for a placement preview).</summary>
    public static CapacityState StateFor(float demand, float supply)
    {
        float overload = Overload(demand, supply);
        return overload <= 0f ? CapacityState.Normal : overload <= BrownoutLimit ? CapacityState.Brownout : CapacityState.Blackout;
    }

    private static float Overload(float demand, float supply)
    {
        return supply > 0f ? demand / supply - 1f : demand > 0f ? float.PositiveInfinity : 0f;
    }

    /// <summary>Burns providers' fuel and sums each capacity type's supply and demand for this tick.</summary>
    private void StepCapacity(double dt)
    {
        var unfueled = new HashSet<Building>();
        foreach (Building building in _buildings)
        {
            if (building.Enabled && building.Built && building.Def.IsProvider && building.Def.BurnsFuel && !Burn(building, dt))
            {
                unfueled.Add(building);
            }
        }
        foreach (CapacityType type in CapacityTypes)
        {
            float supply = 0f;
            float demand = 0f;
            foreach (Building building in _buildings)
            {
                if (!building.Enabled || !building.Online)
                {
                    continue;
                }
                demand += building.Def.Draw(type);
                if (building.Def.Supply(type) > 0f && !unfueled.Contains(building))
                {
                    // Its draws usually come earlier in the order, so their speeds are this tick's
                    // (a Fission Reactor's Water comes after its Power, so it runs on last tick's).
                    float sun = building.Def.Solar ? Daylight : 1f;
                    supply += building.Def.Supply(type) * sun * WorkSpeed(building);
                }
            }
            (float stored, float storeCapacity, float flow) = type == CapacityType.Power ? StepStore(supply - demand, dt) : (0f, 0f, 0f);
            if (flow < 0f)
            {
                supply -= flow;
            }
            CapacityState state = StateFor(demand, supply);
            float speed = state switch
            {
                CapacityState.Normal => 1f,
                CapacityState.Brownout => BrownoutSpeed,
                _ => 0f
            };
            _capacity[(int)type] = new CapacityReading(supply, demand, speed, state, stored, storeCapacity, flow);
            if (state == CapacityState.Blackout && _blackoutRaised.Add(type))
            {
                Raise(new SimEvent(SimEventKind.Blackout)
                {
                    Capacity = type
                });
            }
            else if (state == CapacityState.Normal)
            {
                _blackoutRaised.Remove(type);
            }
        }
    }

    /// <summary>
    /// Battery Banks for one tick: a surplus charges the switched-on, online banks (emptiest first),
    /// a shortage draws on them (fullest first), each up to its rate. Returns what all banks hold,
    /// what they can hold, and the Power they moved (positive charging, negative discharging).
    /// </summary>
    private (float Stored, float Capacity, float Flow) StepStore(float surplus, double dt)
    {
        float seconds = (float)dt;
        var banks = _buildings.Where(b => b.Def.StoreCapacity > 0f).ToList();
        var live = banks.Where(b => b.Enabled && b.Online).ToList();
        float moved = 0f;
        if (surplus > 0f && seconds > 0f)
        {
            float left = surplus * seconds;
            foreach (Building bank in live.OrderBy(b => b.Charge))
            {
                float take = Math.Min(left, Math.Min(bank.Def.StoreRate * seconds, bank.Def.StoreCapacity - bank.Charge));
                bank.Charge += take;
                left -= take;
                moved += take;
            }
        }
        else if (surplus < 0f && seconds > 0f)
        {
            float need = -surplus * seconds;
            foreach (Building bank in live.OrderByDescending(b => b.Charge))
            {
                float give = Math.Min(need, Math.Min(bank.Def.StoreRate * seconds, bank.Charge));
                bank.Charge -= give;
                need -= give;
                moved -= give;
            }
        }
        return (banks.Sum(b => b.Charge), banks.Sum(b => b.Def.StoreCapacity), seconds > 0f ? moved / seconds : 0f);
    }

    /// <summary>How fast a building works this tick: its <see cref="SpeedPartsOf"/> total.</summary>
    public float WorkSpeed(Building building)
    {
        return SpeedPartsOf(building).Total;
    }

    /// <summary>
    /// What a building's speed is made of: its level's part (an extractor working a field), its
    /// family's research part, and its fuel's part, added to the 100% base, then the shortage (the
    /// slowest speed of the types it draws, 0 offline) multiplying the sum.
    /// </summary>
    public SpeedParts SpeedPartsOf(Building building)
    {
        float shortage = 1f;
        CapacityType? shortOf = null;
        foreach (CapacityType type in building.Def.Draws.Keys)
        {
            float speed = building.Online ? Capacity(type).Speed : 0f;
            if (speed < shortage)
            {
                shortage = speed;
                shortOf = type;
            }
        }
        float level = building.Def.IsExtractor && building.WorkedFields.Count > 0 ? building.Def.Speed - BuildingDef.BaseSpeed : 0f;
        (ResearchProject From, float Bonus)? research = ResearchBonusOf(building.Type);
        float fuel = FuelSpeed(building) - 1f;
        return new SpeedParts(
            level,
            research?.Bonus ?? 0f,
            research?.From,
            fuel,
            fuel != 0f ? building.Burning : null,
            shortage,
            shortOf);
    }

    /// <summary>
    /// The burning fuel's speed (<see cref="ResourceDef.FuelSpeed"/>) for a fuel-burning building that
    /// makes things; 1 for a provider (a better fuel only lasts longer there) or with nothing burning.
    /// </summary>
    public static float FuelSpeed(Building building)
    {
        return building.Def.BurnsFuel && !building.Def.IsProvider && building.Burning is ResourceType fuel && building.BurnLeft > 0f
            ? ResourceDefs.For(fuel).FuelSpeed
            : 1f;
    }

    /// <summary>Why a consumer cannot work ("No Water: offline", "Blackout: Sand"), or null when it can.</summary>
    private string? CapacityBlock(Building building)
    {
        foreach (CapacityType type in CapacityTypes)
        {
            if (building.Def.Draw(type) <= 0f)
            {
                continue;
            }
            if (!building.Online)
            {
                return $"No {type}: offline";
            }
            if (Capacity(type).State == CapacityState.Blackout)
            {
                return $"Blackout: {type}";
            }
        }
        return null;
    }

    // ---- Fuel -------------------------------------------------------------

    /// <summary>The fuel a burner would take next, or null when none is at hand.</summary>
    private ResourceType? NextFuel(Building building)
    {
        foreach (ResourceType fuel in building.Def.Fuels)
        {
            if (building.FuelChoice is ResourceType chosen && chosen != fuel)
            {
                continue;
            }
            _stockpile.TryGetValue(fuel, out float stock);
            if (building.Online && stock >= 1f - RoomTolerance)
            {
                return fuel;
            }
        }
        return null;
    }

    /// <summary>Whether a burner has a unit burning or one at hand to take.</summary>
    private bool HasFuel(Building building)
    {
        return building.BurnLeft > 0f || NextFuel(building) is not null;
    }

    /// <summary>Takes the next unit of fuel into the fire from storage (online only).</summary>
    private bool TakeFuel(Building building)
    {
        if (NextFuel(building) is not ResourceType fuel)
        {
            building.Burning = null;
            return false;
        }
        AddToStockpile(fuel, -1f);
        Count(_burned, fuel, 1f);
        building.Burning = fuel;
        building.BurnLeft = ResourceDefs.For(fuel).BurnSeconds!.Value;
        return true;
    }

    /// <summary>Burns for one tick, taking a new unit when the last has burned out; false when there is nothing to burn.</summary>
    private bool Burn(Building building, double dt)
    {
        if (building.BurnLeft <= 0f && !TakeFuel(building))
        {
            return false;
        }
        building.BurnLeft = Math.Max(0f, building.BurnLeft - (float)dt);
        return true;
    }

    /// <summary>Sets a fuel burner's fuel: one fuel by name, or null for Best. False for a building without a fuel slot or a resource that is not a fuel.</summary>
    public bool SetFuelChoice(int id, ResourceType? fuel)
    {
        Building? building = BuiltById(id);
        if (building is null || !building.Def.BurnsFuel || (fuel is ResourceType type && !building.Def.Fuels.Contains(type)))
        {
            return false;
        }
        building.FuelChoice = fuel;
        return true;
    }

    /// <summary>The fuel Best would burn next at this building, or null (for the picker's tooltip).</summary>
    public ResourceType? BestFuelAt(Building building)
    {
        ResourceType? choice = building.FuelChoice;
        building.FuelChoice = null;
        ResourceType? best = NextFuel(building);
        building.FuelChoice = choice;
        return best;
    }
}

/// <summary>
/// A building's speed in parts: <see cref="Level"/>, <see cref="Research"/>, and <see cref="Fuel"/>
/// added to the 100% base, then <see cref="Shortage"/> (1 with none) multiplying the sum.
/// </summary>
public readonly record struct SpeedParts(
    float Level,
    float Research,
    ResearchProject? ResearchFrom,
    float Fuel,
    ResourceType? FuelFrom,
    float Shortage,
    CapacityType? ShortOf)
{
    public float Total => (1f + Level + Research + Fuel) * Shortage;
}
