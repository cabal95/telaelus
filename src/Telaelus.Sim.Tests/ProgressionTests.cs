using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Whether the definitions let a player get everywhere: no building or project may need, directly or
/// through its inputs, something only it leads to. Amounts and where fields lie are not checked.
/// </summary>
public class ProgressionTests
{
    /// <summary>What can be had, built, and researched from nothing, on a planet lacking some deposits.</summary>
    private static (HashSet<ResourceType> Items, HashSet<(BuildingType, int)> Buildings, HashSet<ResearchProject> Projects) Reach(params ResourceType[] missing)
    {
        var items = new HashSet<ResourceType>(ResourceDefs.HandHarvestables.Except(missing));
        var buildings = new HashSet<(BuildingType, int)>();
        var projects = new HashSet<ResearchProject>();
        bool Paid(IEnumerable<ResourceAmount> amounts) => amounts.All(a => items.Contains(a.Type));
        bool Done(ResearchProject? project) => project is not ResearchProject needed || projects.Contains(needed);

        int before;
        do
        {
            before = items.Count + buildings.Count + projects.Count;
            int tier = 1 + projects.Count(p => ResearchDefs.For(p).Unlocks is not null);
            foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
            {
                BuildingDef def = BuildingDefs.For(type, level);
                if (!def.Buildable || def.Tier > tier || !Paid(def.Cost) || !Done(ResearchDefs.UnlockingBuilding(type)) || !Done(ResearchDefs.UnlockingLevel(type, level)))
                {
                    continue;
                }
                buildings.Add((type, level));
                items.UnionWith(def.Works.Except(missing));
                foreach (Recipe recipe in Recipes.For(type, level).Where(r => Done(ResearchDefs.UnlockingRecipe(r.Outputs[0].Type))))
                {
                    if (Enumerable.Range(0, recipe.Inputs.Count).All(i => recipe.OptionsFor(i).Any(items.Contains)))
                    {
                        items.UnionWith(recipe.Outputs.Select(o => o.Type));
                    }
                }
            }
            foreach (ResearchProject project in ResearchDefs.All)
            {
                ResearchDef def = ResearchDefs.For(project);
                if (def.Tier <= tier && Paid(def.Fee) && def.Prerequisites.All(projects.Contains))
                {
                    projects.Add(project);
                }
            }
        }
        while (items.Count + buildings.Count + projects.Count > before);
        return (items, buildings, projects);
    }

    [Fact]
    public void EveryProjectAndBuilding_CanBeReachedFromNothing()
    {
        (_, HashSet<(BuildingType, int)> buildings, HashSet<ResearchProject> projects) = Reach();

        Assert.Empty(ResearchDefs.All.Except(projects));
        Assert.Empty(BuildingDefs.AllLevels().Where(b => BuildingDefs.For(b.Type).Buildable).Except(buildings));
    }

    [Fact]
    public void ADeepWell_CanBeReachedWithNoCrudeOilOrSandFields()
    {
        // As on a planet whose only Crude Oil is a motherlode: Sand comes from a Rock Crusher.
        (HashSet<ResourceType> items, HashSet<(BuildingType, int)> buildings, HashSet<ResearchProject> projects) = Reach(ResourceType.CrudeOil, ResourceType.Sand);

        Assert.DoesNotContain(ResourceType.CrudeOil, items);
        Assert.DoesNotContain(ResearchProject.Electronics, projects);
        Assert.Contains((BuildingType.OilWell, 2), buildings);
    }
}
