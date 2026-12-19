using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Research, global to the base: one project runs at a time and gains work each tick at the research
/// speed, which comes from the working Research Labs, each one less than the one before (half, down
/// to a floor of a quarter). Every project keeps its progress and whether its fee is paid, so pausing
/// or switching loses nothing and a fee is charged once. A complete project's effect lasts: the
/// transfer projects let online collectors drain their resources into storage.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The least a lab past the first few adds to research speed.</summary>
    public const float LabFloor = 0.25f;

    // Kept in double: a project runs for tens of thousands of ticks, and float sums drift by seconds.
    private readonly Dictionary<ResearchProject, double> _researchProgress = new();
    private readonly HashSet<ResearchProject> _researchPaid = new();
    private readonly HashSet<ResearchProject> _researched = new();

    /// <summary>The project running now, or null.</summary>
    public ResearchProject? ActiveResearch { get; private set; }

    /// <summary>Game seconds of work done on a project (at one lab's speed).</summary>
    public float ResearchProgress(ResearchProject project)
    {
        return (float)_researchProgress.GetValueOrDefault(project);
    }

    public bool ResearchFeePaid(ResearchProject project)
    {
        return _researchPaid.Contains(project);
    }

    /// <summary>
    /// The highest unlocked tier, 1 to 4: tier 1 from the start, and one more for each completed
    /// research project that unlocks a tier. It comes from research and is never stored.
    /// </summary>
    public int UnlockedTier => 1 + _researched.Count(project => ResearchDefs.For(project).Unlocks is not null);

    public bool IsResearched(ResearchProject project)
    {
        return _researched.Contains(project);
    }

    /// <summary>A family's research part and the complete project it comes from (the largest), or null.</summary>
    public (ResearchProject From, float Bonus)? ResearchBonusOf(BuildingType family)
    {
        if (_researchBonus.TryGetValue(family, out (ResearchProject From, float Bonus)? known))
        {
            return known;
        }
        (ResearchProject From, float Bonus)? best = null;
        foreach (ResearchProject project in _researched)
        {
            if (ResearchDefs.For(project).Speeds is (BuildingType speeds, float bonus) && speeds == family
                && (best is null || bonus > best.Value.Bonus))
            {
                best = (project, bonus);
            }
        }
        _researchBonus[family] = best;
        return best;
    }

    // Each family's research part, worked out once and kept until a project completes or research resets.
    private readonly Dictionary<BuildingType, (ResearchProject From, float Bonus)?> _researchBonus = new();

    // The reach part, worked out once and kept until a project completes or research resets.
    private float? _reachPart;

    /// <summary>The reach research part every extractor's work radius gains: the largest complete reach project's, or 0.</summary>
    public float ReachPart => _reachPart ??= _researched.Select(project => ResearchDefs.For(project).Reaches).DefaultIfEmpty(0f).Max();

    /// <summary>The work radius an extractor of this definition has now: its own, widened by the reach research part.</summary>
    public float WorkRadius(BuildingDef def)
    {
        return def.WorkRadius * (1f + ReachPart);
    }

    private void ResearchedChanged()
    {
        _researchBonus.Clear();
        _reachPart = null;
        _fieldsVersion++;
    }

    public ResearchState StateOf(ResearchProject project)
    {
        if (_researched.Contains(project))
        {
            return ResearchState.Complete;
        }
        if (ActiveResearch == project)
        {
            return ResearchState.Running;
        }
        ResearchDef def = ResearchDefs.For(project);
        if (def.Tier > UnlockedTier || !def.Prerequisites.All(_researched.Contains))
        {
            return ResearchState.Locked;
        }
        return _researchPaid.Contains(project) || ResearchProgress(project) > 0f ? ResearchState.Paused : ResearchState.Available;
    }

    /// <summary>Whether a project can start now: incomplete, its prerequisites done, and its fee paid or held in storage.</summary>
    public bool CanStartResearch(ResearchProject project)
    {
        ResearchState state = StateOf(project);
        if (state is ResearchState.Locked or ResearchState.Complete or ResearchState.Running)
        {
            return false;
        }
        return _researchPaid.Contains(project) || HasAll(ResearchDefs.For(project).Fee);
    }

    /// <summary>
    /// Makes a project the active one, paying its fee the first time; any other running project pauses
    /// with its progress kept. False when it cannot start (see <see cref="CanStartResearch"/>).
    /// </summary>
    public bool StartResearch(ResearchProject project)
    {
        if (!CanStartResearch(project))
        {
            return false;
        }
        if (_researchPaid.Add(project))
        {
            foreach (ResourceAmount cost in ResearchDefs.For(project).Fee)
            {
                AddToStockpile(cost.Type, -cost.Amount);
            }
        }
        ActiveResearch = project;
        return true;
    }

    /// <summary>Stops the running project; its progress and paid fee stay.</summary>
    public void PauseResearch()
    {
        ActiveResearch = null;
    }

    /// <summary>The working labs (switched on, online, and running at some speed), fastest first.</summary>
    public IReadOnlyList<Building> WorkingLabs => _buildings
        .Where(b => b.Def.Researches && b.Enabled && b.Online && WorkSpeed(b) > 0f)
        .OrderByDescending(WorkSpeed)
        .ToList();

    /// <summary>The research speed: the fastest lab adds its speed, each after it half the one before, never under a quarter.</summary>
    public float ResearchSpeed => SpeedOf(WorkingLabs.Select(WorkSpeed));

    /// <summary>The research speed of labs running at these speeds, fastest first.</summary>
    public static float SpeedOf(IEnumerable<float> labSpeeds)
    {
        float total = 0f;
        float weight = 1f;
        foreach (float speed in labSpeeds)
        {
            total += speed * weight;
            weight = Math.Max(LabFloor, weight * 0.5f);
        }
        return total;
    }

    /// <summary>Whether the network carries a raw resource from online collectors (its transfer project is complete).</summary>
    public bool Transfers(ResourceType type)
    {
        foreach (ResearchProject project in _researched)
        {
            if (ResearchDefs.For(project).Transfers.Contains(type))
            {
                return true;
            }
        }
        return false;
    }

    private void StepResearch(double dt)
    {
        if (ActiveResearch is not ResearchProject project)
        {
            return;
        }
        double work = ResearchDefs.For(project).Work;
        double done = Math.Min(work, _researchProgress.GetValueOrDefault(project) + dt * ResearchSpeed);
        _researchProgress[project] = done;
        if (done >= work)
        {
            CompleteResearch(project);
            ActiveResearch = null;
            Raise(new SimEvent(SimEventKind.ResearchComplete)
            {
                Project = project
            });
        }
    }

    /// <summary>Marks a project complete; collectors give up what they buffered of the resources it transfers.</summary>
    private void CompleteResearch(ResearchProject project)
    {
        _researched.Add(project);
        ResearchedChanged();
        SettleBuffers();
        if (ResearchDefs.For(project).HubSlots > 0)
        {
            RecomputeNetwork();
        }
    }

    private void ResetResearch()
    {
        _researchProgress.Clear();
        _researchPaid.Clear();
        _researched.Clear();
        ResearchedChanged();
        ActiveResearch = null;
    }

    private void SetResearchProgressForDebug(ResearchProject project, float seconds)
    {
        float work = ResearchDefs.For(project).Work;
        _researchProgress[project] = Math.Clamp(seconds, 0f, work);
        if (seconds >= work)
        {
            CompleteResearch(project);
            _researchPaid.Add(project);
            if (ActiveResearch == project)
            {
                ActiveResearch = null;
            }
        }
    }
}
