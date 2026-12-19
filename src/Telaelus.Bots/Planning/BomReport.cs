using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Planning;

/// <summary>Prints a bill of materials as Markdown tables or as JSON.</summary>
public static class BomReport
{
    public static string Json(BillOfMaterials bom)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return JsonSerializer.Serialize(bom, options);
    }

    public static string Markdown(BillOfMaterials bom)
    {
        var text = new StringBuilder();
        text.AppendLine($"# Bill of materials: {bom.Goal}");
        text.AppendLine();
        string preferences = bom.Preferences.Count == 0 ? "none" : string.Join(", ", bom.Preferences.Select(Names.Of));
        text.AppendLine($"Input preferences: {preferences}");
        text.AppendLine();

        text.AppendLine("## Buildings");
        text.AppendLine();
        Table(text, new[]
            {
                "Building",
                "Tier",
                "Count",
                "Why",
                "Cost (each)",
                "Building-seconds"
            },
            bom.Buildings.Select(b => new[]
            {
                b.Name,
                b.Tier.ToString(),
                b.Count.ToString(),
                string.Join("; ", b.Reasons),
                Amounts(b.Cost),
                b.BuildingSeconds > 0 ? Time(b.BuildingSeconds) : ""
            }));

        text.AppendLine("## Research");
        text.AppendLine();
        if (bom.Projects.Count == 0)
        {
            text.AppendLine("None.");
            text.AppendLine();
        }
        else
        {
            Table(text, new[]
                {
                    "Project",
                    "Tier",
                    "Fee",
                    "Work"
                },
                bom.Projects.Select(p => new[]
                {
                    p.Name,
                    p.Tier.ToString(),
                    Amounts(p.Fee),
                    Time(p.Work)
                }));
        }

        text.AppendLine("## Items");
        text.AppendLine();
        Table(text, new[]
            {
                "Item",
                "Needed",
                "Cycles",
                "Made",
                "Maker",
                "Each cycle takes"
            },
            bom.Items.Select(i => new[]
            {
                i.Name,
                Number(i.Needed),
                i.Cycles.ToString(),
                Number(i.Made),
                i.Maker,
                i.Inputs
            }));

        text.AppendLine("## Raw resources");
        text.AppendLine();
        Table(text, new[]
            {
                "Resource",
                "Goal",
                "Buildings",
                "Research",
                "Fuel",
                "Total"
            },
            bom.Raw.Select(r => new[]
            {
                r.Name,
                Number(r.Goal),
                Number(r.Buildings),
                Number(r.Research),
                Number(r.Fuel),
                $"**{Number(r.Total)}**"
            })
            .Append(new[]
            {
                "**All**",
                Number(bom.Raw.Sum(r => r.Goal)),
                Number(bom.Raw.Sum(r => r.Buildings)),
                Number(bom.Raw.Sum(r => r.Research)),
                Number(bom.Raw.Sum(r => r.Fuel)),
                $"**{Number(bom.Raw.Sum(r => r.Total))}**"
            }));

        text.AppendLine("## Capacity");
        text.AppendLine();
        if (bom.Capacity.Count == 0)
        {
            text.AppendLine("None drawn.");
            text.AppendLine();
        }
        else
        {
            Table(text, new[]
                {
                    "Type",
                    "Largest draw",
                    "All at once",
                    "Providers",
                    "Supplied"
                },
                bom.Capacity.Select(c => new[]
                {
                    c.Type.ToString(),
                    $"{Number(c.LargestDraw)} ({c.LargestDrawBy})",
                    Number(c.AllAtOnce),
                    $"{c.ProviderCount} x {c.Provider}",
                    Number(c.Supplied)
                }));
        }

        text.AppendLine("## Time floor");
        text.AppendLine();
        text.AppendLine($"- Research at one lab: {Time(bom.TimeFloor.ResearchSeconds)}");
        text.AppendLine($"- Busiest building ({bom.TimeFloor.BusiestBuilding}): {Time(bom.TimeFloor.BusiestBuildingSeconds)}");
        text.AppendLine($"- **Floor: {Time(bom.TimeFloor.Floor)}** of game time; no playthrough with one of each building and one lab beats it.");
        text.AppendLine();

        text.AppendLine("## Notes");
        text.AppendLine();
        foreach (string note in bom.Notes)
        {
            text.AppendLine($"- {note}");
        }
        return text.ToString();
    }

    /// <summary>Game seconds as h:mm:ss.</summary>
    public static string Time(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Round(seconds));
        return $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}";
    }

    private static string Number(double value)
    {
        return value.ToString("0.##");
    }

    private static string Amounts(IEnumerable<ResourceAmount> amounts)
    {
        return string.Join(", ", amounts.Select(a => $"{Number(a.Amount)} {Names.Of(a.Type)}"));
    }

    private static void Table(StringBuilder text, string[] headers, IEnumerable<string[]> rows)
    {
        text.AppendLine("| " + string.Join(" | ", headers) + " |");
        text.AppendLine("|" + string.Concat(headers.Select(_ => "---|")));
        foreach (string[] row in rows)
        {
            text.AppendLine("| " + string.Join(" | ", row) + " |");
        }
        text.AppendLine();
    }
}
