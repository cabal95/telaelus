using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Telaelus.Bots.Run;

/// <summary>The <c>check</c> command's Markdown: a verdict per world, then how tight each resource runs across the worlds.</summary>
public static class PreCheckReport
{
    private const int TightestWorlds = 3;

    public static string Markdown(string goal, IReadOnlyList<(int World, PreCheckResult Result)> results)
    {
        var md = new StringBuilder();
        md.AppendLine($"# Pre-check: {goal}");
        md.AppendLine();
        int reach = results.Count > 0 ? results[0].Result.Reach : 0;
        md.AppendLine($"{results.Count(r => r.Result.Winnable)} of {results.Count} worlds winnable; fields counted within {reach} map cells of the HQ.");
        md.AppendLine();
        md.AppendLine("| World | Verdict | Tightest | In reach / needed | Inputs |");
        md.AppendLine("|---|---|---|---|---|");
        foreach ((int world, PreCheckResult result) in results)
        {
            PreCheckLine? tightest = result.Tightest;
            string verdict = result.Winnable ? "pass" : $"**Unwinnable**: {result.Blocker}";
            string ratio = tightest is null ? "" : $"{tightest.InReach:0} / {tightest.Needed:0} ({Ratio(tightest.Ratio)})";
            string inputs = result.Preferences.Count == 0 ? "" : string.Join(", ", result.Preferences);
            md.AppendLine($"| {world} | {verdict} | {tightest?.Resource} | {ratio} | {inputs} |");
        }
        md.AppendLine();
        md.AppendLine("## Resources");
        md.AppendLine();
        md.AppendLine("In reach divided by needed, over the worlds that need the resource.");
        md.AppendLine();
        md.AppendLine("| Resource | Worlds short | Lowest | Median | Tightest worlds |");
        md.AppendLine("|---|---|---|---|---|");
        var byResource = results
            .SelectMany(r => r.Result.Lines.Where(l => l.Needed > 0).Select(l => (r.World, Line: l)))
            .GroupBy(x => x.Line.Resource)
            .Select(g => (Resource: g.Key, Worlds: g.OrderBy(x => x.Line.Ratio).ToList()))
            .OrderBy(g => g.Worlds[0].Line.Ratio);
        foreach ((string resource, List<(int World, PreCheckLine Line)> worlds) in byResource)
        {
            double median = worlds[worlds.Count / 2].Line.Ratio;
            string tight = string.Join(", ", worlds.Take(TightestWorlds).Select(x => $"{x.World} ({Ratio(x.Line.Ratio)})"));
            md.AppendLine($"| {resource} | {worlds.Count(x => x.Line.Short)} | {Ratio(worlds[0].Line.Ratio)} | {Ratio(median)} | {tight} |");
        }
        return md.ToString();
    }

    private static string Ratio(double ratio)
    {
        // A deep level's endless supply (PreCheckLine.Unlimited).
        if (ratio == double.MaxValue)
        {
            return "unlimited";
        }
        return ratio.ToString("0.0", CultureInfo.InvariantCulture) + "x";
    }
}
