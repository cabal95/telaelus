using System;
using System.Collections.Generic;
using Godot;

namespace Telaelus.Sim.Planets.Paths;

/// <summary>
/// A search's result: the path (the cell centers to go through, the start cell left out), or null
/// when no goal was reached. With <c>closest</c>, an unreached goal gives the path to the cell the
/// search found nearest it instead (empty when that is the start), and <see cref="Reached"/> is false.
/// </summary>
public readonly record struct PathResult(List<Vector3>? Path, bool Reached);

/// <summary>
/// Where a search is going: which cells end it, the estimate of the cost left, the cell a long trip
/// routes toward, and the pieces the goal cells stand on (worked out only when legs need them).
/// Made by <see cref="WalkGraph.ToCell"/> and <see cref="WalkGraph.ToRect"/>.
/// </summary>
public sealed class PathGoal
{
    internal PathGoal(Func<int, int, bool> isGoal, Func<int, int, float> estimate, int routeX, int routeZ,
        Func<HashSet<long>> pieces)
    {
        IsGoal = isGoal;
        Estimate = estimate;
        RouteX = routeX;
        RouteZ = routeZ;
        Pieces = pieces;
    }

    /// <summary>Whether a fine cell ends the search.</summary>
    public Func<int, int, bool> IsGoal { get; }

    /// <summary>The least the rest of a path from a cell could cost (never more than it does).</summary>
    public Func<int, int, float> Estimate { get; }

    /// <summary>The cell a route over pieces heads for.</summary>
    public int RouteX { get; }

    /// <summary>The cell a route over pieces heads for.</summary>
    public int RouteZ { get; }

    internal Func<HashSet<long>> Pieces { get; }
}
