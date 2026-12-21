using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>A toast to show: its style, icon, title, and detail line.</summary>
public sealed record Toastable(ToastStyle Style, Texture2D? Icon, string Title, string? Detail);

/// <summary>
/// Turns one frame's sim events into toasts. Discoveries merge into one toast; research, blackouts, launches, and
/// buildings a load removed get one each, in order, and a project that unlocks a tier adds "Tier 2 buildings and research are now available" after
/// its own.
/// </summary>
public static class NotificationText
{
    public static List<Toastable> For(IReadOnlyList<SimEvent> events, Simulation sim, ResourceIcons icons, BuildingPictures pictures)
    {
        var toasts = new List<Toastable>();
        var discovered = events.Where(e => e.Kind == SimEventKind.Discovered).Select(e => e.Resource).Distinct().ToList();
        if (discovered.Count > 0)
        {
            string names = string.Join(", ", discovered.Select(t => ResourceDefs.For(t).Name));
            toasts.Add(new Toastable(ToastStyle.Brief, icons.For(discovered[0]), "Discovered: " + names,
                discovered.Count == 1 ? WorkedBy(discovered[0]) : null));
        }
        foreach (SimEvent e in events)
        {
            switch (e.Kind)
            {
                case SimEventKind.ResearchComplete:
                    ResearchDef def = ResearchDefs.For(e.Project);
                    Texture2D? icon = ResearchTree.Picture(e.Project, icons, pictures);
                    toasts.Add(new Toastable(ToastStyle.Lasting, icon, "Research complete: " + def.Name, def.Description));
                    if (def.Unlocks is int tier)
                    {
                        toasts.Add(new Toastable(ToastStyle.Lasting, icon, $"Tier {tier} buildings and research are now available",
                            $"{InputActions.Bracketed(InputActions.BuildMenu)} to build"));
                    }
                    break;
                case SimEventKind.Blackout:
                    CapacityReading reading = sim.Capacity(e.Capacity);
                    toasts.Add(new Toastable(ToastStyle.Lasting, CapacityIcon(e.Capacity, icons), "Blackout: " + e.Capacity,
                        $"Demand {Mathf.CeilToInt(reading.Demand)} over supply {Mathf.FloorToInt(reading.Supply)}"));
                    break;
                case SimEventKind.BuildingsRemoved:
                    string name = BuildingDefs.For(e.Building).Name;
                    toasts.Add(new Toastable(ToastStyle.Lasting, pictures.Color(e.Building), $"{name}s removed: {e.Count}",
                        "They now stand beside a river, facing it. Their cost was refunded."));
                    break;
                case SimEventKind.ShipLaunched:
                    toasts.Add(new Toastable(ToastStyle.Lasting, pictures.Color(BuildingType.Shipyard), "Ship launched",
                        $"Ships launched: {sim.ShipsLaunched}"));
                    break;
                case SimEventKind.OutpostFounded:
                    toasts.Add(new Toastable(ToastStyle.Lasting, icons.For(ResourceType.OutpostKit), "Outpost founded",
                        "The HQ and its Landing Pad stand, stocked with 50 Wood, 50 Stone, and 35 Iron. Your ship is on the pad."));
                    break;
                case SimEventKind.StationCoreLaunched:
                    toasts.Add(new Toastable(ToastStyle.Lasting, icons.For(ResourceType.StationCore), "Station deployed",
                        "The Station Core is in orbit. Launch the ship to dock at it, or send it cargo from a Cargo Launcher."));
                    break;
                case SimEventKind.CargoLaunched:
                    toasts.Add(new Toastable(ToastStyle.Brief, pictures.Color(BuildingType.CargoLauncher), "Cargo launched to the station",
                        $"Station: {Mathf.FloorToInt(sim.Station?.StationRoom ?? 0f)} Cargo free"));
                    break;
            }
        }
        return toasts;
    }

    /// <summary>"A Mine can work it", "A Mine or a Drill Rig can work it", or null when nothing extracts it.</summary>
    public static string? WorkedBy(ResourceType type)
    {
        var names = BuildingDefs.AllLevels()
            .Select(entry => BuildingDefs.For(entry.Type, entry.Level))
            .Where(d => d.Buildable && d.Works.Contains(type))
            .Select(d => Article(d.Name) + " " + d.Name)
            .ToList();
        if (names.Count == 0)
        {
            return null;
        }
        string list = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " or " + names[^1];
        return char.ToUpperInvariant(list[0]) + list[1..] + " can work it";
    }

    private static string Article(string name)
    {
        return "AEIOU".Contains(char.ToUpperInvariant(name[0])) ? "an" : "a";
    }

    private static Texture2D? CapacityIcon(CapacityType type, ResourceIcons icons)
    {
        return type switch
        {
            CapacityType.Water => icons.For(ResourceType.Water),
            _ => icons.Icon("power")
        };
    }
}
