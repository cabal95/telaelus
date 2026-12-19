using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Planning;

/// <summary>Every resource that is an option somewhere: an alternative recipe input or a burner's fuel.</summary>
public static class InputOptions
{
    private static readonly SortedSet<ResourceType> Options = Build();

    public static bool IsOption(ResourceType type)
    {
        return Options.Contains(type);
    }

    public static IEnumerable<string> All()
    {
        return Options.Select(Names.Of);
    }

    private static SortedSet<ResourceType> Build()
    {
        var options = new SortedSet<ResourceType>();
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            BuildingDef def = BuildingDefs.For(type, level);
            if (def.BurnsFuel && def.Fuels.Count > 1)
            {
                options.UnionWith(def.Fuels);
            }
            foreach (Recipe recipe in Recipes.For(type, level))
            {
                foreach (IReadOnlyList<ResourceType> alternatives in recipe.Alternatives.Values)
                {
                    options.UnionWith(alternatives);
                }
            }
        }
        return options;
    }
}
