using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Bot;

/// <summary>
/// One plan step: the n-th building of a type and level, or a research project, with the steps
/// that must be done first.
/// </summary>
public sealed record PlanStep(int Index, BuildingKey? Building, int Ordinal, ResearchProject? Project)
{
    public List<int> DependsOn { get; } = new();

    public string Name => Building is BuildingKey key
        ? (Ordinal > 1 ? $"{key.Name} #{Ordinal}" : key.Name)
        : ResearchDefs.For(Project!.Value).Name;
}

/// <summary>
/// A goal's closure as ordered steps: each needed building (as many as the bill of materials
/// counts) and each needed project. A building depends on the makers of its cost's items, its
/// tier's unlock project, its level project, the first provider of each capacity type it draws,
/// and the step before it of the same building; a project on its prerequisites, its tier's unlock
/// project, the Research Lab, and the makers of its fee's items. Steps are ordered by tier (the
/// buildings of a tier, then its projects), then pulled after their dependencies.
/// </summary>
public sealed class Plan
{
    private readonly Dictionary<BuildingKey, int> _counts = new();

    private Plan(BillOfMaterials bom, List<PlanStep> steps)
    {
        Bom = bom;
        Steps = steps;
        foreach (BomBuilding building in bom.Buildings)
        {
            _counts[new BuildingKey(building.Type, building.Level)] = building.Count;
        }
        RawNeeded = bom.Raw.Select(raw => raw.Resource).ToHashSet();
    }

    public BillOfMaterials Bom { get; }

    public IReadOnlyList<PlanStep> Steps { get; }

    /// <summary>The deposits the plan needs at all.</summary>
    public IReadOnlySet<ResourceType> RawNeeded { get; }

    public static Plan For(Goal goal, InputPreferences preferences)
    {
        BillOfMaterials bom = BillOfMaterials.For(goal, preferences);
        var unordered = new List<PlanStep>();
        for (int tier = 1; tier <= 4; tier++)
        {
            foreach (BomBuilding building in bom.Buildings.Where(b => b.Tier == tier))
            {
                for (int n = 1; n <= building.Count; n++)
                {
                    unordered.Add(new PlanStep(0, new BuildingKey(building.Type, building.Level), n, null));
                }
            }
            foreach (BomProject project in bom.Projects.Where(p => p.Tier == tier))
            {
                unordered.Add(new PlanStep(0, null, 0, project.Project));
            }
        }

        List<HashSet<PlanStep>> deps = unordered.Select(step => DependenciesOf(step, unordered, preferences)).ToList();
        var ordered = new List<PlanStep>();
        var placed = new HashSet<PlanStep>();
        while (ordered.Count < unordered.Count)
        {
            int next = unordered.FindIndex(step => !placed.Contains(step) && deps[unordered.IndexOf(step)].All(placed.Contains));
            if (next < 0)
            {
                throw new InvalidOperationException("the plan's steps depend on each other in a loop");
            }
            placed.Add(unordered[next]);
            ordered.Add(unordered[next]);
        }

        var steps = new List<PlanStep>();
        var indexOf = new Dictionary<PlanStep, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < ordered.Count; i++)
        {
            PlanStep step = ordered[i] with
            {
                Index = i
            };
            indexOf[ordered[i]] = i;
            steps.Add(step);
        }
        for (int i = 0; i < ordered.Count; i++)
        {
            foreach (PlanStep dep in deps[unordered.IndexOf(ordered[i])].OrderBy(d => indexOf[d]))
            {
                steps[i].DependsOn.Add(indexOf[dep]);
            }
        }
        return new Plan(bom, steps);
    }

    private static HashSet<PlanStep> DependenciesOf(PlanStep step, List<PlanStep> all, InputPreferences preferences)
    {
        var deps = new HashSet<PlanStep>(ReferenceEqualityComparer.Instance);
        void AddBuilding(BuildingKey key)
        {
            if (all.Find(s => s.Building == key && s.Ordinal == 1) is PlanStep found && !ReferenceEquals(found, step))
            {
                deps.Add(found);
            }
        }
        void AddProject(ResearchProject project)
        {
            if (all.Find(s => s.Project == project) is PlanStep found && !ReferenceEquals(found, step))
            {
                deps.Add(found);
            }
        }
        void AddSourcesOf(IEnumerable<ResourceAmount> amounts, BuildingKey? self)
        {
            foreach (ResourceAmount amount in amounts)
            {
                if (preferences.SourceOf(amount.Type) is BuildingKey source && source.Type != self?.Type)
                {
                    AddBuilding(source);
                }
            }
        }

        if (step.Building is BuildingKey key)
        {
            BuildingDef def = key.Def;
            AddSourcesOf(def.Cost, key);
            if (def.Tier > 1)
            {
                AddProject(BillOfMaterials.UnlockProject(def.Tier));
            }
            if (ResearchDefs.UnlockingLevel(key.Type, key.Level) is ResearchProject level)
            {
                AddProject(level);
            }
            foreach (CapacityType type in def.Draws.Keys)
            {
                AddBuilding(Makers.ProviderOf(type));
            }
            if (step.Ordinal > 1 && all.Find(s => s.Building == key && s.Ordinal == step.Ordinal - 1) is PlanStep before)
            {
                deps.Add(before);
            }
        }
        else
        {
            ResearchDef def = ResearchDefs.For(step.Project!.Value);
            foreach (ResearchProject prerequisite in def.Prerequisites)
            {
                AddProject(prerequisite);
            }
            if (def.Tier > 1)
            {
                AddProject(BillOfMaterials.UnlockProject(def.Tier));
            }
            AddBuilding(new BuildingKey(BuildingType.ResearchLab, 1));
            AddSourcesOf(def.Fee, null);
        }
        return deps;
    }

    /// <summary>How many of a building and level the plan wants.</summary>
    public int Required(BuildingKey key)
    {
        return _counts.GetValueOrDefault(key);
    }

    /// <summary>
    /// Whether a step is done in the world. A building step counts buildings at its level or above,
    /// less those the plan wants at higher levels (each planned level is its own building).
    /// </summary>
    public bool IsDone(PlanStep step, Simulation sim)
    {
        if (step.Project is ResearchProject project)
        {
            return sim.IsResearched(project);
        }
        BuildingKey key = step.Building!.Value;
        int atOrAbove = 0;
        foreach (Building building in sim.Buildings)
        {
            if (building.Type == key.Type && building.Level >= key.Level)
            {
                atOrAbove++;
            }
        }
        // A provider step also counts providers of the same capacity the plan does not plan itself
        // (Rock Crushers in place of a Sand Collector where no Sand is in reach), by their supply.
        if (key.Def.IsProvider && key.Def.Supplies.Count == 1)
        {
            (CapacityType type, float each) = key.Def.Supplies.First();
            float others = sim.Buildings
                .Where(b => b.Type != key.Type && b.Def.Supplies.Count == 1 && !_counts.Keys.Any(k => k.Type == b.Type))
                .Sum(b => b.Def.Supply(type));
            atOrAbove += (int)MathF.Floor(others / each + 0.001f);
        }
        int plannedAbove = _counts.Where(pair => pair.Key.Type == key.Type && pair.Key.Level > key.Level).Sum(pair => pair.Value);
        return atOrAbove >= step.Ordinal + plannedAbove;
    }
}
