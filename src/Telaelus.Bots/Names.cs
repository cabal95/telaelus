using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots;

/// <summary>
/// Looks up resources and buildings by the names people type: the enum name or the display name,
/// ignoring case and spaces ("Iron Ore", "ironore", "IronOre"). A building also answers to each
/// level's display name ("Steel Mill" is the Smelter at level 2).
/// </summary>
public static class Names
{
    public static string Of(ResourceType type)
    {
        return ResourceDefs.For(type).Name;
    }

    public static string Of(BuildingType type, int level)
    {
        return BuildingDefs.For(type, level).Name;
    }

    public static ResourceType? FindResource(string text)
    {
        string wanted = Normalize(text);
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            if (Normalize(type.ToString()) == wanted || Normalize(Of(type)) == wanted)
            {
                return type;
            }
        }
        return null;
    }

    /// <summary>A building type and the level its name names (1 for the enum name), or null.</summary>
    public static (BuildingType Type, int Level)? FindBuilding(string text)
    {
        string wanted = Normalize(text);
        foreach (BuildingType type in Enum.GetValues<BuildingType>())
        {
            if (Normalize(type.ToString()) == wanted)
            {
                return (type, 1);
            }
        }
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            if (Normalize(Of(type, level)) == wanted)
            {
                return (type, level);
            }
        }
        return null;
    }

    public static string AllResources()
    {
        return string.Join(", ", Enum.GetValues<ResourceType>().Select(Of));
    }

    public static string AllBuildings()
    {
        var names = new List<string>();
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            if (BuildingDefs.For(type, level).Buildable)
            {
                names.Add(Of(type, level));
            }
        }
        return string.Join(", ", names);
    }

    private static string Normalize(string text)
    {
        return text.Replace(" ", "").ToLowerInvariant();
    }
}
