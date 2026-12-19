using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Planning;

/// <summary>
/// How a plan picks among options: an alternative recipe input (Coal or Charcoal), a fire's fuel,
/// and whether a deposit that also has a recipe (Sand, from the Rock Crusher) is extracted or made.
/// Each choice takes the first preferred resource among its options, else its first option; a
/// deposit is extracted unless it is in <see cref="Made"/>. This is a setting of the plan, not a fact
/// of the world: the bots start with none and add their own.
/// </summary>
public sealed class InputPreferences
{
    public static InputPreferences None { get; } = new(new List<ResourceType>());

    public IReadOnlyList<ResourceType> Preferred { get; }

    /// <summary>Deposits the plan makes from their recipe instead of extracting.</summary>
    public IReadOnlyList<ResourceType> Made { get; }

    public InputPreferences(IEnumerable<ResourceType> preferred, IEnumerable<ResourceType>? made = null)
    {
        Preferred = preferred.Distinct().ToList();
        Made = (made ?? Enumerable.Empty<ResourceType>()).Distinct().ToList();
    }

    /// <summary>Whether the plan gets a resource from fields: a deposit it does not make instead.</summary>
    public bool Extracts(ResourceType type)
    {
        return Makers.IsDeposit(type) && !Made.Contains(type);
    }

    /// <summary>Raw to the plan: a deposit it extracts, or a capacity resource.</summary>
    public bool IsRaw(ResourceType type)
    {
        return Extracts(type) || CapacityResources.CapacityOf(type) is not null;
    }

    /// <summary>Who supplies a resource: a made item's maker, an extracted deposit's extractor, or null for capacity.</summary>
    public BuildingKey? SourceOf(ResourceType type)
    {
        if (CapacityResources.CapacityOf(type) is not null)
        {
            return null;
        }
        return Extracts(type) ? Makers.ExtractorFor(type) : Makers.MakerOf(type).Building;
    }

    /// <summary>Every choice the plan has made, for reports: the preferred options, then "Sand (made)".</summary>
    public IEnumerable<string> Names()
    {
        return Preferred.Select(Bots.Names.Of).Concat(Made.Select(type => $"{Bots.Names.Of(type)} (made)"));
    }

    public ResourceType Choose(IReadOnlyList<ResourceType> options)
    {
        foreach (ResourceType preferred in Preferred)
        {
            if (options.Contains(preferred))
            {
                return preferred;
            }
        }
        return options[0];
    }

    /// <summary>These preferences with one more after them (no change if it is already preferred).</summary>
    public InputPreferences With(ResourceType resource)
    {
        return new InputPreferences(Preferred.Append(resource), Made);
    }

    /// <summary>These preferences without one resource preferred (no change if it is not).</summary>
    public InputPreferences Without(ResourceType resource)
    {
        return new InputPreferences(Preferred.Where(type => type != resource), Made);
    }

    /// <summary>These preferences with a deposit made from its recipe instead of extracted.</summary>
    public InputPreferences Making(ResourceType deposit)
    {
        return new InputPreferences(Preferred, Made.Append(deposit));
    }

    /// <summary>These preferences with a made deposit extracted again.</summary>
    public InputPreferences Extracting(ResourceType deposit)
    {
        return new InputPreferences(Preferred, Made.Where(type => type != deposit));
    }
}
