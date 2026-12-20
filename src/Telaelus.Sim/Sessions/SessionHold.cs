using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Resources;
using Telaelus.Sim.Space;

namespace Telaelus.Sim.Sessions;

/// <summary>
/// The ship's hold and upgrades (space.md, "The hold", "Upgrades"). The session keeps both: the
/// hold goes wherever the ship goes, and there is one ship. Goods move between the hold and a
/// planet's storage while the player is on the planet the ship stands on, and between the hold and
/// a station's storage while docked there; nothing moves anywhere else. Every transfer is in whole
/// units and only what the other side has and has room for.
/// </summary>
public sealed partial class Session
{
    /// <summary>The ship's hold.</summary>
    public CargoHold Hold { get; } = new(ShipDef.Scout.HoldCapacity);

    /// <summary>The upgrades fitted to the ship.</summary>
    public ShipUpgrades Upgrades { get; } = new();

    /// <summary>The ship's numbers: the Scout's with its upgrades fitted.</summary>
    public ShipDef ShipDef => ShipDef.Scout.With(Upgrades);

    /// <summary>Whether the hold can trade with the planet: the player is on it and the ship stands there.</summary>
    public bool HoldOnPlanet => Location == Location.Planet && CatchUpTicks == 0 && Planet.ShipStandsAt is not null;

    /// <summary>The station the ship is docked at, whose storage the hold can trade with, or null.</summary>
    public Station? DockedStation => Location == Location.Space && System.Dock == DockState.Docked ? System.DockedAt : null;

    /// <summary>Moves up to an amount of a resource from the planet's storage into the hold; returns what moved.</summary>
    public float LoadHold(ResourceType type, float amount)
    {
        if (!HoldOnPlanet)
        {
            return 0f;
        }
        float moved = Planet.TakeFromStorage(type, MathF.Min(amount, Hold.RoomFor(type)));
        Hold.Add(type, moved);
        return moved;
    }

    /// <summary>Moves up to an amount of a resource from the hold into the planet's storage, what it has room for; returns what moved.</summary>
    public float UnloadHold(ResourceType type, float amount)
    {
        if (!HoldOnPlanet)
        {
            return 0f;
        }
        float moved = Planet.PutInStorage(type, MathF.Min(amount, Whole(Hold.Amount(type))));
        Hold.Take(type, moved);
        return moved;
    }

    /// <summary>Moves up to an amount of a resource from the docked station's storage into the hold; returns what moved.</summary>
    public float LoadFromStation(ResourceType type, float amount)
    {
        if (DockedStation is not Station station)
        {
            return 0f;
        }
        float moved = station.Take(type, Whole(MathF.Min(MathF.Min(amount, station.Amount(type)), Hold.RoomFor(type))));
        Hold.Add(type, moved);
        return moved;
    }

    /// <summary>Moves up to an amount of a resource from the hold into the docked station's storage, what it has room for; returns what moved.</summary>
    public float UnloadToStation(ResourceType type, float amount)
    {
        if (DockedStation is not Station station)
        {
            return 0f;
        }
        float room = CargoHold.WholeUnits(station.Free, type);
        float moved = Hold.Take(type, Whole(MathF.Min(MathF.Min(amount, Hold.Amount(type)), room)));
        station.Add(new[] { new ResourceAmount(type, moved) });
        return moved;
    }

    /// <summary>Empties the hold into the planet's or the docked station's storage, what fits, in the hold's order; returns the units moved.</summary>
    public float UnloadEverything()
    {
        float moved = 0f;
        foreach (ResourceAmount item in Hold.Items.ToList())
        {
            moved += DockedStation is not null ? UnloadToStation(item.Type, item.Amount) : UnloadHold(item.Type, item.Amount);
        }
        return moved;
    }

    /// <summary>Whether an upgrade's next level can be fitted: docked, not at its last level, and the bill in the station's storage.</summary>
    public bool CanFit(ShipUpgrade upgrade)
    {
        return DockedStation is Station station && Upgrades.Next(upgrade) is UpgradeLevel next && station.HasAll(next.Bill);
    }

    /// <summary>Fits an upgrade's next level: takes its bill from the station and changes the ship at once.</summary>
    public bool TryFit(ShipUpgrade upgrade)
    {
        if (!CanFit(upgrade) || DockedStation is not Station station || Upgrades.Next(upgrade) is not UpgradeLevel next)
        {
            return false;
        }
        foreach (ResourceAmount cost in next.Bill)
        {
            station.Take(cost.Type, cost.Amount);
        }
        Upgrades.Raise(upgrade);
        Refit();
        return true;
    }

    /// <summary>Applies the upgrades: the hold's capacity, and the ship's numbers in space.</summary>
    private void Refit()
    {
        ShipDef def = ShipDef;
        Hold.Capacity = def.HoldCapacity;
        System.Refit(def);
    }

    private static float Whole(float amount) => MathF.Floor(amount + 1e-4f);

    private List<CargoSaveData>? SaveHold()
    {
        return Hold.Items.Count > 0
            ? Hold.Items.Select(a => new CargoSaveData
            {
                Type = a.Type,
                Amount = a.Amount
            }).ToList()
            : null;
    }

    private List<UpgradeSaveData>? SaveUpgrades()
    {
        List<UpgradeSaveData> fitted = Enum.GetValues<ShipUpgrade>()
            .Where(u => Upgrades.Level(u) > 0)
            .Select(u => new UpgradeSaveData
            {
                Upgrade = u,
                Level = Upgrades.Level(u)
            })
            .ToList();
        return fitted.Count > 0 ? fitted : null;
    }

    private void LoadHoldAndUpgrades(SessionSaveData data)
    {
        foreach (UpgradeSaveData fitted in data.Upgrades ?? new List<UpgradeSaveData>())
        {
            Upgrades.Load(fitted.Upgrade, fitted.Level);
        }
        foreach (CargoSaveData item in data.Hold ?? new List<CargoSaveData>())
        {
            if (ResourceDefs.Carriable(item.Type))
            {
                Hold.Add(item.Type, item.Amount);
            }
        }
        Refit();
    }
}

/// <summary>An upgrade fitted and its level.</summary>
public sealed class UpgradeSaveData
{
    public ShipUpgrade Upgrade { get; set; }
    public int Level { get; set; }
}
