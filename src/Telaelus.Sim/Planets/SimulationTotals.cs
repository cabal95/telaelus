using System.Collections.Generic;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Lifetime totals since the simulation was created or loaded: what was taken from fields and
/// terrain, what recipes made, and the fuel units burned. Not saved; they serve tools and tests.
/// </summary>
public sealed partial class Simulation
{
    private readonly Dictionary<ResourceType, float> _gathered = new();
    private readonly Dictionary<ResourceType, float> _made = new();
    private readonly Dictionary<ResourceType, float> _burned = new();

    /// <summary>Units taken from fields (by hand or by an extractor) and from terrain, by resource.</summary>
    public IReadOnlyDictionary<ResourceType, float> Gathered => _gathered;

    /// <summary>Units recipes have made, by resource.</summary>
    public IReadOnlyDictionary<ResourceType, float> Made => _made;

    /// <summary>Fuel units burners have taken into the fire, by resource.</summary>
    public IReadOnlyDictionary<ResourceType, float> Burned => _burned;

    private static void Count(Dictionary<ResourceType, float> totals, ResourceType type, float amount)
    {
        totals[type] = totals.GetValueOrDefault(type) + amount;
    }
}
