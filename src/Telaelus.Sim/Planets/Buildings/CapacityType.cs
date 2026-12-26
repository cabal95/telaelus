using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets.Buildings;

/// <summary>
/// A Capacity resource on the HQ network: providers supply it, consumers reserve it while switched
/// on, and nothing stores it. Ordered so a provider's draws come before what it supplies (a
/// Pumping Station draws Power and supplies Water), which is the order each tick computes them in.
/// </summary>
public enum CapacityType
{
    Power,
    Water
}

/// <summary>The resources that are capacity rather than stock.</summary>
public static class CapacityResources
{
    /// <summary>The capacity type a resource is (Water), or null for a stored resource.</summary>
    public static CapacityType? CapacityOf(ResourceType type)
    {
        return type switch
        {
            ResourceType.Water => CapacityType.Water,
            _ => null
        };
    }
}

/// <summary>Where a capacity type stands on the network.</summary>
public enum CapacityState
{
    /// <summary>Demand at or under supply: consumers run at full speed.</summary>
    Normal,

    /// <summary>Demand up to 25% over supply: consumers slow by twice the overload.</summary>
    Brownout,

    /// <summary>Demand more than 25% over supply, or demand with no supply: every consumer stops.</summary>
    Blackout
}

/// <summary>One capacity type's figures for this tick.</summary>
/// <remarks>
/// For Power, also what Battery Banks hold (`Stored` of `StoreCapacity`, in Power-seconds) and how
/// fast they moved this tick (`StoreFlow`: positive charging, negative discharging, in Power).
/// </remarks>
public readonly record struct CapacityReading(float Supply, float Demand, float Speed, CapacityState State,
    float Stored = 0f, float StoreCapacity = 0f, float StoreFlow = 0f)
{
    public static readonly CapacityReading Idle = new(0f, 0f, 1f, CapacityState.Normal);
}

/// <summary>How a building's footprint is checked against the ground.</summary>
public enum Placement
{
    /// <summary>Every cell buildable, free, explored, and clear of fields.</summary>
    Standard,

    /// <summary>
    /// The standard rule, with at least one of the cells just past the front edge ShallowWater,
    /// DeepWater, or river channel (the pumps: their intake is on the front).
    /// </summary>
    FacingWater,

    /// <summary>
    /// The standard rule, with at least one of the cells just past the front edge river channel
    /// (the Water Wheel: its wheel turns in the flow in front of it; still water does not count).
    /// </summary>
    FacingRiver,

    /// <summary>The standard rule, with every cell on Sand terrain.</summary>
    OnSand,

    /// <summary>The standard rule, with every cell on SaltFlat terrain (the Brine Well).</summary>
    OnSaltFlat,

    /// <summary>The standard rule, with at least one cell edge-adjacent to a mountain (the Quarry).</summary>
    BesideMountain,

    /// <summary>The footprint wraps exactly one map cell with a one-cell ring, on any ground, by the standard rule (the Forester).</summary>
    OpenCell
}
