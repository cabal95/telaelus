using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions;

/// <summary>
/// Refuelling, repairing, and a wreck's tow (space.md, "Fuel", "Hull", "Losing the Scout"). The
/// ship refuels and repairs by hand where its hold trades: on the planet where it stands, from that
/// planet's storage, or docked, from the station's. Never while scouting or in flight.
/// </summary>
public sealed partial class Session
{
    /// <summary>Liquid Oxygen in each Fuel: 1 Fuel is 1 Rocket Fuel and this much Liquid Oxygen.</summary>
    public const float OxygenPerFuel = 0.4f;

    /// <summary>Fuel a launch from a Landing Pad burns from the tank.</summary>
    public const float PadLaunchFuel = 10f;

    /// <summary>Hull one Hull Plate mends.</summary>
    public const float HullPerPlate = 25f;

    /// <summary>A towed wreck's hull.</summary>
    public const float WreckHull = 10f;

    /// <summary>A towed wreck's least fuel (10% of the Scout's tank).</summary>
    public const float WreckFuel = 30f;

    /// <summary>What the last wreck's toast says, until the presentation shows it (<see cref="TakeWreckNotice"/>).</summary>
    public string? WreckNotice { get; private set; }

    /// <summary>The wreck's notice, once: the presentation shows it and it is cleared.</summary>
    public string? TakeWreckNotice()
    {
        string? notice = WreckNotice;
        WreckNotice = null;
        return notice;
    }

    /// <summary>Whether the ship can refuel or repair here: where its hold trades (a planet it stands on, or docked).</summary>
    public bool AtShipService => HoldOnPlanet || DockedStation is not null;

    private float Stored(ResourceType type)
    {
        if (DockedStation is Station station)
        {
            return MathF.Floor(station.Amount(type) + 1e-4f);
        }
        return HoldOnPlanet ? Planet.WholeStored(type) : 0f;
    }

    private float TakeStored(ResourceType type, float amount)
    {
        if (DockedStation is Station station)
        {
            return station.Take(type, amount);
        }
        return HoldOnPlanet ? Planet.TakeFromStorage(type, amount) : 0f;
    }

    /// <summary>The Liquid Oxygen a refuel of so much Fuel takes, in whole units (rounded up).</summary>
    public static float OxygenFor(float fuel) => MathF.Ceiling(fuel * OxygenPerFuel - 1e-4f);

    /// <summary>
    /// The Fuel a refuel here would put in: whole units, as far as the tank has room and storage
    /// holds Rocket Fuel and Liquid Oxygen at 5 to 2; 0 where the ship cannot refuel.
    /// </summary>
    public float RefuelAmount
    {
        get
        {
            if (!AtShipService)
            {
                return 0f;
            }
            float room = MathF.Floor(ShipDef.FuelCapacity - System.Fuel + 1e-4f);
            float fuel = Stored(ResourceType.RocketFuel);
            float oxygen = MathF.Floor(Stored(ResourceType.LiquidOxygen) / OxygenPerFuel + 1e-4f);
            return MathF.Max(0f, MathF.Min(room, MathF.Min(fuel, oxygen)));
        }
    }

    public bool CanRefuel => RefuelAmount > 0f;

    /// <summary>Fills the tank as far as storage allows (<see cref="RefuelAmount"/>); returns the Fuel put in.</summary>
    public float Refuel()
    {
        float amount = RefuelAmount;
        if (amount <= 0f)
        {
            return 0f;
        }
        TakeStored(ResourceType.RocketFuel, amount);
        TakeStored(ResourceType.LiquidOxygen, OxygenFor(amount));
        return System.AddFuel(amount);
    }

    /// <summary>The hull one Hull Plate would mend now: up to <see cref="HullPerPlate"/>, what is missing.</summary>
    public float RepairAmount => MathF.Min(HullPerPlate, MathF.Max(0f, ShipDef.Hull - System.Hull));

    /// <summary>Whether a repair can be made here: the hull is not whole and storage holds a Hull Plate.</summary>
    public bool CanRepair => AtShipService && RepairAmount > 0f && Stored(ResourceType.HullPlate) >= 1f;

    /// <summary>Takes one Hull Plate and mends up to <see cref="HullPerPlate"/>; returns the hull mended.</summary>
    public float Repair()
    {
        if (!CanRepair)
        {
            return 0f;
        }
        TakeStored(ResourceType.HullPlate, 1f);
        return System.Mend(HullPerPlate);
    }

    /// <summary>
    /// The ship is wrecked: its hold is left at the wreck in a cargo pod, and it is towed to the
    /// nearest place that can take it with <see cref="WreckHull"/> and at least
    /// <see cref="WreckFuel"/>: a station (docked), or a planet with a base and room (landed as
    /// usual, catching up), or with none at rest at the start planet's launch point.
    /// </summary>
    private void TowWreck()
    {
        if (System.Ship is not Ship ship)
        {
            System.ClearWreck();
            return;
        }
        SpacePos at = ship.Position;
        CargoPod? pod = System.AddPod(at, Hold.Items.ToList());
        foreach (ResourceAmount item in Hold.Items.ToList())
        {
            Hold.Take(item.Type, item.Amount);
        }
        System.SetCondition(MathF.Max(System.Fuel, WreckFuel), WreckHull);
        System.ClearWreck();

        (Station? station, int? planet) = TowDestination(at);
        string where = station?.Name ?? (planet is int p ? Body(p).Name : $"{Body(StartPlanet).Name} orbit");
        WreckNotice = pod is null
            ? $"Scout wrecked: towed to {where}."
            : $"Scout wrecked: towed to {where}. Its cargo floats where it was wrecked ({pod.Name}).";
        Happened?.Invoke(SessionEvent.Wrecked);

        if (station is not null)
        {
            System.TowTo(station, ShipDef);
        }
        else if (planet is int index)
        {
            System.RemoveShip();
            Location = Location.Planet;
            Current = index;
            CatchUpTicks = (int)Math.Min(AwayTicks, CatchUpCap);
            if (CatchUpTicks == 0)
            {
                FinishLanding();
            }
        }
        else
        {
            System.PlaceShipAtLaunch(ShipDef, Body(StartPlanet));
        }
    }

    /// <summary>The nearest station, or planet with a base and room for the ship, to a point; (null, null) when none.</summary>
    private (Station?, int?) TowDestination(SpacePos from)
    {
        Station? bestStation = null;
        int? bestPlanet = null;
        double best = double.MaxValue;
        foreach (Station station in System.Stations)
        {
            double distance = SpacePos.Distance(from, station.Center);
            if (distance < best)
            {
                best = distance;
                bestStation = station;
                bestPlanet = null;
            }
        }
        foreach ((int index, Simulation sim) in _planets)
        {
            if (!TakesTow(index, sim))
            {
                continue;
            }
            double distance = StarSystem.AltitudeOver(Body(index), from);
            if (distance < best)
            {
                best = distance;
                bestPlanet = index;
                bestStation = null;
            }
        }
        return (bestStation, bestPlanet);
    }

    // A planet with a base and room for the ship: a free Landing Pad, a Shipyard, or the start planet (which always has room).
    private bool TakesTow(int index, Simulation sim)
    {
        if (sim.Scouting)
        {
            return false;
        }
        return index == StartPlanet || sim.FreePad(null) is not null || sim.Buildings.Any(b => b.Type == BuildingType.Shipyard);
    }
}
