using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Bots.Run;

/// <summary>
/// How much of the world a game has explored, measured the same way for a bot run and a save: the
/// explored map cells, the farthest of them from the HQ, and per resource the fields known (in an
/// explored cell, not worked out) and the nearest one's distance from the HQ, all in map cells.
/// </summary>
public sealed record ExplorationMetrics(
    int ExploredCells,
    double FarthestCells,
    IReadOnlyDictionary<string, int> FieldsKnown,
    IReadOnlyDictionary<string, double> NearestField,
    IReadOnlyList<int[]> CellsOverTime,
    double ExploringSeconds);

public static class Exploration
{
    /// <summary>Whether any map cell of a field is explored (a player can see it).</summary>
    public static bool Explored(Simulation sim, ResourceField field)
    {
        for (int x = field.MapX; x < field.MapX + field.Size; x++)
        {
            for (int z = field.MapZ; z < field.MapZ + field.Size; z++)
            {
                if (sim.IsExplored(x, z))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>The HQ's map cell (fractional, its center).</summary>
    private static (double X, double Z) HomeCell(Simulation sim)
    {
        Building hq = sim.Buildings.First(b => b.Def.Storage == StorageRole.Hq);
        return (hq.Position.X / Simulation.FineCellsPerMapCell, hq.Position.Z / Simulation.FineCellsPerMapCell);
    }

    /// <summary>Measures a sim; <paramref name="cellsOverTime"/> and the exploring seconds come from a run's recorder (empty for a save).</summary>
    public static ExplorationMetrics Measure(Simulation sim, IReadOnlyList<int[]>? cellsOverTime = null, double exploringSeconds = 0)
    {
        (double homeX, double homeZ) = HomeCell(sim);
        double farthest = 0;
        if (sim.ExploredBounds is (int minX, int minZ, int maxX, int maxZ))
        {
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (sim.IsExplored(x, z))
                    {
                        farthest = Math.Max(farthest, Distance(x + 0.5, z + 0.5, homeX, homeZ));
                    }
                }
            }
        }
        var known = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var nearest = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach (ResourceField field in sim.Fields)
        {
            if (!field.Workable || !Explored(sim, field))
            {
                continue;
            }
            string name = Names.Of(field.Type);
            known[name] = known.GetValueOrDefault(name) + 1;
            double distance = Math.Round(Distance(field.MapX + field.Size * 0.5, field.MapZ + field.Size * 0.5, homeX, homeZ), 1);
            nearest[name] = nearest.TryGetValue(name, out double best) ? Math.Min(best, distance) : distance;
        }
        return new ExplorationMetrics(sim.ExploredCount, Math.Round(farthest, 1), known, nearest,
            cellsOverTime ?? Array.Empty<int[]>(), Math.Round(exploringSeconds, 1));
    }

    private static double Distance(double x, double z, double homeX, double homeZ)
    {
        double dx = x - homeX;
        double dz = z - homeZ;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>The measure as Markdown lines, for the console and the summary.</summary>
    public static IEnumerable<string> Lines(ExplorationMetrics metrics)
    {
        yield return $"Explored map cells: {metrics.ExploredCells}, farthest {metrics.FarthestCells:0.#} from the HQ";
        yield return "| Resource | Fields known | Nearest (map cells) |";
        yield return "|---|---:|---:|";
        foreach ((string name, int count) in metrics.FieldsKnown)
        {
            yield return $"| {name} | {count} | {metrics.NearestField[name]:0.#} |";
        }
    }
}
