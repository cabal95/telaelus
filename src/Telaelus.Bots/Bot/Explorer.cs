using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;

namespace Telaelus.Bots.Bot;

/// <summary>
/// Exploring: the player heads for the nearest unexplored map cell on the edge of the explored
/// area, ring by ring outward from the HQ, within a radius, walking to the explored cell beside it
/// (from where its sight shows the strip beyond). Of the
/// frontier cells within 10% of the nearest ring it takes one near where the player stands, so it
/// follows the edge around rather than crossing the explored area; the Explore stream picks among
/// the four nearest the player. Only a cell beside explored ground the player can walk is taken:
/// one seen only across a lake or lava stays in the fog, as a player would leave it. A cell the
/// player cannot get to is given up.
/// </summary>
public sealed class Explorer
{
    private readonly HashSet<(int X, int Z)> _givenUp = new();
    private (int X, int Z)? _lastGivenUp;
    private (int X, int Z)? _target;

    public Explorer(BotRandom random)
    {
        Random = random;
    }

    private BotRandom Random { get; }

    /// <summary>The most legs one walk to a frontier cell takes before the cell is given up.</summary>
    private const int MaxLegs = 40;

    // How much of the way was left, in map cells, when the current leg began, and how many legs the walk has taken.
    private double _left;
    private int _legs;

    /// <summary>
    /// Picks (or keeps) a frontier cell and returns its center, the player walking toward it; null
    /// when nothing unexplored is left within the radius that can be reached.
    /// </summary>
    public Vector3? Next(Simulation sim, KnownWorld known, (int X, int Z) home, int radius)
    {
        if (_target is (int tx, int tz))
        {
            if (sim.Player.Walking)
            {
                return Simulation.MapCellCenter(tx, tz);
            }
            if (!sim.IsExplored(tx, tz))
            {
                // A long walk goes in legs (each stops where one path search or route waypoint ends):
                // a leg that left less of the way to go walks on; one that did not cannot reach the cell.
                if (++_legs < MaxLegs && WalkToward(sim, (tx, tz), _left))
                {
                    return Simulation.MapCellCenter(tx, tz);
                }
                GiveUp((tx, tz));
            }
            _target = null;
        }

        var frontier = new List<(double Ring, int X, int Z)>();
        foreach ((int x, int z) in known.Frontier)
        {
            int dx = x - home.X;
            int dz = z - home.Z;
            double distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance > radius || _givenUp.Contains((x, z)) || !BesideWalkable(sim, x, z))
            {
                continue;
            }
            frontier.Add((distance, x, z));
        }
        if (frontier.Count == 0)
        {
            return null;
        }
        double nearest = frontier.Min(f => f.Ring);
        Vector3 at = sim.Player.Position;
        double FromPlayer((double Ring, int X, int Z) f)
        {
            Vector3 center = Simulation.MapCellCenter(f.X, f.Z);
            return (center.X - at.X) * (center.X - at.X) + (center.Z - at.Z) * (center.Z - at.Z);
        }
        List<(double Ring, int X, int Z)> band = frontier.Where(f => f.Ring <= nearest * 1.1).ToList();
        band.Sort((a, b) => (FromPlayer(a), a.X, a.Z).CompareTo((FromPlayer(b), b.X, b.Z)));
        (double _, int cellX, int cellZ) = band[Random.Pick(BotStream.Explore, Math.Min(band.Count, 4))];
        _target = (cellX, cellZ);
        _legs = 0;
        if (WalkToward(sim, (cellX, cellZ), double.PositiveInfinity))
        {
            return Simulation.MapCellCenter(cellX, cellZ);
        }
        GiveUp((cellX, cellZ));
        _target = null;
        return Next(sim, known, home, radius);
    }

    /// <summary>
    /// Walks toward a frontier cell along the route over explored, walkable map cells: to a waypoint
    /// along it while the route is long (a straight search round a lake stops at its shore), else to
    /// the explored cell beside the frontier cell, which a path search can reach (one into the fog
    /// searches its whole limit); with no route, straight at the cell. False when not even one step
    /// can be taken, or when no less of the way is left than <paramref name="leftBefore"/> (the
    /// route length, or the straight distance with no route).
    /// </summary>
    private bool WalkToward(Simulation sim, (int X, int Z) frontier, double leftBefore)
    {
        List<(int X, int Z)>? route = MapRoute.FromPlayer(sim, frontier);
        Vector3 at = sim.Player.Position;
        int atX = Simulation.MapCellOf((int)MathF.Floor(at.X));
        int atZ = Simulation.MapCellOf((int)MathF.Floor(at.Z));
        double left = route?.Count ?? Math.Sqrt((frontier.X - atX) * (frontier.X - atX) + (frontier.Z - atZ) * (frontier.Z - atZ));
        if (left > leftBefore - 1)
        {
            return false;
        }
        _left = left;
        (int X, int Z) to = MapRoute.Waypoint(route, frontier);
        Vector3 center = Simulation.MapCellCenter(to.X, to.Z);
        return sim.WalkTo(center.X, center.Z);
    }

    /// <summary>Whether any of a map cell's eight neighbours is explored ground the player can walk.</summary>
    private static bool BesideWalkable(Simulation sim, int x, int z)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                if ((dx != 0 || dz != 0) && sim.MapInBounds(x + dx, z + dz) && sim.IsExplored(x + dx, z + dz) && MapRoute.Walkable(sim, x + dx, z + dz))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public void Stop()
    {
        _target = null;
    }

    /// <summary>The last frontier cell given up since it was taken, or null.</summary>
    public (int X, int Z)? TakeGivenUp()
    {
        (int X, int Z)? cell = _lastGivenUp;
        _lastGivenUp = null;
        return cell;
    }

    /// <summary>
    /// Tries the given-up frontier cells within <paramref name="radius"/> map cells of a cell again
    /// (a bridge there may reach them); cells given up elsewhere stay given up.
    /// </summary>
    public void Retry((int X, int Z) near, int radius)
    {
        _givenUp.RemoveWhere(c => (c.X - near.X) * (c.X - near.X) + (c.Z - near.Z) * (c.Z - near.Z) <= radius * radius);
        _lastGivenUp = null;
    }

    private void GiveUp((int X, int Z) cell)
    {
        _givenUp.Add(cell);
        _lastGivenUp = cell;
    }
}
