using System.Collections.Generic;
using Telaelus.Sim.Planets.Research;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Research's state: each project's progress, whose fees are paid, which are complete, and the one
/// running. Each planet's <see cref="Simulation"/> holds its own.
/// </summary>
internal sealed class ResearchBook
{
    // Kept in double: a project runs for tens of thousands of ticks, and float sums drift by seconds.
    public Dictionary<ResearchProject, double> Progress { get; } = new();
    public HashSet<ResearchProject> Paid { get; } = new();
    public HashSet<ResearchProject> Done { get; } = new();
    public ResearchProject? Active { get; set; }
}
