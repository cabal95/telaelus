using System;
using System.Collections.Generic;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Space;

/// <summary>What can be fitted to the ship at a station (space.md, "Upgrades").</summary>
public enum ShipUpgrade
{
    /// <summary>A bigger hold.</summary>
    CargoRacks,

    /// <summary>A higher top speed, in flight and cruising.</summary>
    Thrusters
}

/// <summary>One level of an upgrade: what it gives and what it takes from the station's storage.</summary>
/// <param name="Value">Cargo Racks: the hold's capacity (Cargo). Thrusters: the top speed's factor.</param>
public sealed record UpgradeLevel(float Value, IReadOnlyList<ResourceAmount> Bill);

/// <summary>
/// The upgrades fitted to the ship: a level per upgrade, 0 for none. Fitted at a station from its
/// storage, at once, and never removed; there is one ship, so the session keeps them.
/// </summary>
public sealed class ShipUpgrades
{
    private readonly int[] _levels = new int[Enum.GetValues<ShipUpgrade>().Length];

    /// <summary>Each upgrade's levels, in order (level 1 first).</summary>
    public static IReadOnlyList<UpgradeLevel> LevelsOf(ShipUpgrade upgrade) => upgrade switch
    {
        ShipUpgrade.CargoRacks => CargoRacks,
        _ => Thrusters
    };

    private static readonly UpgradeLevel[] CargoRacks =
    {
        new(50f, new ResourceAmount[]
        {
            new(ResourceType.AluminumFrame, 6f),
            new(ResourceType.SteelBeam, 4f)
        }),
        new(75f, new ResourceAmount[]
        {
            new(ResourceType.AluminumFrame, 6f),
            new(ResourceType.CompositePanel, 4f),
            new(ResourceType.MachineParts, 2f)
        })
    };

    private static readonly UpgradeLevel[] Thrusters =
    {
        new(1.25f, new ResourceAmount[]
        {
            new(ResourceType.ThrusterAssembly, 2f),
            new(ResourceType.MachineParts, 4f)
        }),
        new(1.5f, new ResourceAmount[]
        {
            new(ResourceType.ThrusterAssembly, 2f),
            new(ResourceType.FuelTank, 1f),
            new(ResourceType.ElectricMotor, 2f)
        })
    };

    /// <summary>An upgrade's level fitted (0 for none).</summary>
    public int Level(ShipUpgrade upgrade) => _levels[(int)upgrade];

    /// <summary>The level an upgrade would go to next, or null when it is at its last.</summary>
    public UpgradeLevel? Next(ShipUpgrade upgrade)
    {
        IReadOnlyList<UpgradeLevel> levels = LevelsOf(upgrade);
        int level = Level(upgrade);
        return level < levels.Count ? levels[level] : null;
    }

    /// <summary>The hold's capacity with the racks fitted, or the type's own without.</summary>
    public float HoldCapacity(float own) => Level(ShipUpgrade.CargoRacks) is int level and > 0 ? CargoRacks[level - 1].Value : own;

    /// <summary>What the thrusters multiply the top speed by (1 without).</summary>
    public float SpeedFactor => Level(ShipUpgrade.Thrusters) is int level and > 0 ? Thrusters[level - 1].Value : 1f;

    /// <summary>Raises an upgrade one level; false at its last. The caller took the bill.</summary>
    internal bool Raise(ShipUpgrade upgrade)
    {
        if (Next(upgrade) is null)
        {
            return false;
        }
        _levels[(int)upgrade]++;
        return true;
    }

    /// <summary>Sets an upgrade's level from a save, within its levels.</summary>
    public void Load(ShipUpgrade upgrade, int level)
    {
        _levels[(int)upgrade] = Math.Clamp(level, 0, LevelsOf(upgrade).Count);
    }
}
