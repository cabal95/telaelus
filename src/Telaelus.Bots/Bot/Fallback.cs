using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Falling back: when a raw resource needed only as one option of a choice cannot be found, the bot
/// prefers another option of that choice that it can source (Coal to Charcoal, then to Wood as
/// fuel). It is never told which option to use; it finds out from the world.
/// </summary>
public static class Fallback
{
    /// <summary>Every choice a resource is an option of: each recipe alternative's options and each burner's fuels.</summary>
    private static IEnumerable<IReadOnlyList<ResourceType>> ChoicesWith(ResourceType type)
    {
        foreach ((BuildingType building, int level) in BuildingDefs.AllLevels())
        {
            BuildingDef def = BuildingDefs.For(building, level);
            if (def.BurnsFuel && def.Fuels.Count > 1 && def.Fuels.Contains(type))
            {
                yield return def.Fuels;
            }
            foreach (Recipe recipe in Recipes.For(building, level))
            {
                foreach (IReadOnlyList<ResourceType> options in recipe.Alternatives.Values)
                {
                    if (options.Contains(type))
                    {
                        yield return options;
                    }
                }
            }
        }
    }

    /// <summary>
    /// The option to prefer instead of a blocked resource, or null: across the choices it is an
    /// option of, in each choice's order, the first other option not yet preferred whose source is
    /// in reach (a deposit discovered with a field explored; a made item whose raw inputs are).
    /// </summary>
    public static ResourceType? Instead(ResourceType blocked, InputPreferences preferences, Simulation sim,
        System.Func<ResourceType, bool> canSource)
    {
        if (!InputOptions.IsOption(blocked))
        {
            return null;
        }
        foreach (IReadOnlyList<ResourceType> options in ChoicesWith(blocked).OrderBy(o => o.Count))
        {
            foreach (ResourceType option in options)
            {
                if (option != blocked && !preferences.Preferred.Contains(option) && canSource(option))
                {
                    return option;
                }
            }
        }
        return null;
    }
}
