using System;
using System.Collections.Generic;
using System.Linq;

namespace Telaelus.Bots.Bot;

/// <summary>Placement searches of one kind: how many ran and the wall seconds they took (which vary run to run).</summary>
public sealed record SearchRow(string Building, string Purpose, string Outcome, int Count, double Seconds);

/// <summary>
/// The placement searches a bot ran, counted by building, purpose (what the building was for), and
/// outcome. Each bot keeps its own, so parallel runs never share one.
/// </summary>
public sealed class SearchLog
{
    private readonly Dictionary<(string Building, string Purpose, string Outcome), (int Count, double Seconds)> _rows = new();

    public void Add(string building, string purpose, string outcome, double seconds)
    {
        var key = (building, purpose, outcome);
        (int count, double total) = _rows.GetValueOrDefault(key);
        _rows[key] = (count + 1, total + seconds);
    }

    /// <summary>Every kind of search, the costliest first.</summary>
    public IReadOnlyList<SearchRow> Rows()
    {
        return _rows
            .Select(pair => new SearchRow(pair.Key.Building, pair.Key.Purpose, pair.Key.Outcome, pair.Value.Count, Math.Round(pair.Value.Seconds, 3)))
            .OrderByDescending(row => row.Seconds)
            .ThenBy(row => row.Building, StringComparer.Ordinal)
            .ThenBy(row => row.Purpose, StringComparer.Ordinal)
            .ThenBy(row => row.Outcome, StringComparer.Ordinal)
            .ToList();
    }
}
