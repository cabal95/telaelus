using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Falling back: when a raw resource needed only as one option of a choice cannot be found, the bot
/// prefers another option of that choice that it can source (Coal to Charcoal, then to Wood as
/// fuel); when a deposit with a recipe cannot be found, it makes it instead (Sand from Stone in a
/// Rock Crusher). It is never told which option to use; it finds out from the world.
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

    /// <summary>
    /// Whether to make a blocked deposit from its recipe instead: it has one, the plan does not make
    /// it already, the maker is open (<paramref name="open"/>), and every input can be sourced.
    /// </summary>
    public static bool MakeInstead(ResourceType blocked, InputPreferences preferences, System.Func<BuildingKey, bool> open,
        System.Func<ResourceType, bool> canSource)
    {
        if (!Makers.IsDeposit(blocked) || !Makers.HasMaker(blocked) || preferences.Made.Contains(blocked))
        {
            return false;
        }
        Maker maker = Makers.MakerOf(blocked);
        if (!open(maker.Building))
        {
            return false;
        }
        for (int i = 0; i < maker.Recipe.Inputs.Count; i++)
        {
            ResourceType input = preferences.Choose(maker.Recipe.OptionsFor(i));
            if (input == blocked || !canSource(input))
            {
                return false;
            }
        }
        return true;
    }
}
