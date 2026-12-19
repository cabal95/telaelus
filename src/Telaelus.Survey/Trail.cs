using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Telaelus.Sim.Planets;

namespace Telaelus.Survey;

/// <summary>
/// A bot run's trail: the player's position in each line of its snapshots file, in map cells.
/// Only <c>player</c> is read, as plain JSON, so the survey needs no reference to the bots.
/// </summary>
public static class Trail
{
    public static IReadOnlyList<(double X, double Z)>? Read(string path, int seed, out string? problem)
    {
        if (!File.Exists(path))
        {
            problem = $"No trail file {path}.";
            return null;
        }
        // The run's report sits beside its snapshots and names the world it played.
        string report = path.EndsWith(".snapshots.jsonl") ? path[..^".snapshots.jsonl".Length] + ".json" : "";
        if (File.Exists(report) && JsonNode.Parse(File.ReadAllText(report))?["worldSeed"]?.GetValue<int>() is int runSeed && runSeed != seed)
        {
            problem = $"The trail is from world {runSeed}, not the save's world {seed}.";
            return null;
        }
        var points = new List<(double X, double Z)>();
        foreach (string line in File.ReadLines(path))
        {
            if (JsonNode.Parse(line)?["player"] is JsonArray player)
            {
                points.Add((player[0]!.GetValue<double>() / Simulation.FineCellsPerMapCell, player[1]!.GetValue<double>() / Simulation.FineCellsPerMapCell));
            }
        }
        problem = null;
        return points;
    }
}
