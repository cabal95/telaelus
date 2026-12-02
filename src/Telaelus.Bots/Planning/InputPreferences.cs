using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim;

namespace Telaelus.Bots.Planning;

/// <summary>
/// How a plan picks among options: an alternative recipe input (Coal or Charcoal) or a fire's fuel.
/// Each choice takes the first preferred resource among its options, else its first option. This is
/// a setting of the plan, not a fact of the world: the bots start with none and add their own.
/// </summary>
public sealed class InputPreferences
{
    public static InputPreferences None { get; } = new(new List<ResourceType>());

    public IReadOnlyList<ResourceType> Preferred { get; }

    public InputPreferences(IEnumerable<ResourceType> preferred)
    {
        Preferred = preferred.Distinct().ToList();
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
        return new InputPreferences(Preferred.Append(resource));
    }
}
