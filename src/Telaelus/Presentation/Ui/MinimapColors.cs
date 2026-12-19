using System.Collections.Generic;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;
using Godot;

namespace Telaelus.Presentation.Ui;

/// <summary>
/// The minimap's colors: one per terrain, per feature, and per deposit, and the color of an
/// unexplored cell. Every minimap color lives here.
/// </summary>
public static class MinimapColors
{
    /// <summary>An unexplored cell (and the disc behind the map): a near-black, darker than a panel.</summary>
    public static readonly Color Unexplored = new(0.04f, 0.05f, 0.05f);

    private static readonly Dictionary<TerrainType, Color> TerrainColors = new()
    {
        [TerrainType.Grass] = new Color(0.33f, 0.52f, 0.27f),
        [TerrainType.Sand] = new Color(0.80f, 0.73f, 0.52f),
        [TerrainType.Snow] = new Color(0.90f, 0.92f, 0.95f),
        [TerrainType.Rock] = new Color(0.55f, 0.52f, 0.48f),
        [TerrainType.Mud] = new Color(0.40f, 0.33f, 0.24f),
        [TerrainType.ShallowWater] = new Color(0.32f, 0.58f, 0.78f),
        [TerrainType.DeepWater] = new Color(0.15f, 0.32f, 0.55f),
        [TerrainType.Lava] = new Color(0.90f, 0.35f, 0.12f),
        [TerrainType.SaltFlat] = new Color(0.88f, 0.86f, 0.80f)
    };

    private static readonly Dictionary<MapFeature, Color> FeatureColors = new()
    {
        [MapFeature.Mountain] = new Color(0.47f, 0.45f, 0.43f),
        [MapFeature.River] = new Color(0.30f, 0.55f, 0.80f)
    };

    private static readonly Dictionary<ResourceType, Color> DepositColors = new()
    {
        [ResourceType.Wood] = new Color(0.16f, 0.33f, 0.14f),
        [ResourceType.Stone] = new Color(0.68f, 0.68f, 0.66f),
        [ResourceType.IronOre] = new Color(0.62f, 0.36f, 0.28f),
        [ResourceType.CopperOre] = new Color(0.85f, 0.52f, 0.25f),
        [ResourceType.Coal] = new Color(0.12f, 0.12f, 0.13f),
        [ResourceType.CrudeOil] = new Color(0.25f, 0.15f, 0.30f),
        [ResourceType.Sand] = new Color(0.96f, 0.80f, 0.40f),
        [ResourceType.Bauxite] = new Color(0.72f, 0.40f, 0.45f),
        [ResourceType.Limestone] = new Color(0.86f, 0.84f, 0.72f),
        [ResourceType.Quartz] = new Color(0.95f, 0.85f, 0.95f),
        [ResourceType.TitaniumOre] = new Color(0.55f, 0.62f, 0.70f),
        [ResourceType.Sulfur] = new Color(0.95f, 0.90f, 0.20f),
        [ResourceType.RareEarths] = new Color(0.45f, 0.80f, 0.55f),
        [ResourceType.UraniumOre] = new Color(0.55f, 0.95f, 0.30f),
        [ResourceType.Crystals] = new Color(0.40f, 0.85f, 0.95f)
    };

    public static Color Terrain(TerrainType terrain)
    {
        return TerrainColors.TryGetValue(terrain, out Color color) ? color : Unexplored;
    }

    /// <summary>A feature's color, or null for none.</summary>
    public static Color? Feature(MapFeature feature)
    {
        return FeatureColors.TryGetValue(feature, out Color color) ? color : null;
    }

    /// <summary>A deposit's color, or null for a resource with none (it shows the ground).</summary>
    public static Color? Deposit(ResourceType type)
    {
        return DepositColors.TryGetValue(type, out Color color) ? color : null;
    }

    /// <summary>Whether every terrain, both features, and every deposit resource has a color.</summary>
    public static bool Complete()
    {
        foreach (TerrainType terrain in System.Enum.GetValues<TerrainType>())
        {
            if (!TerrainColors.ContainsKey(terrain))
            {
                return false;
            }
        }
        foreach (MapFeature feature in System.Enum.GetValues<MapFeature>())
        {
            if (feature != MapFeature.None && !FeatureColors.ContainsKey(feature))
            {
                return false;
            }
        }
        foreach (ResourceType type in System.Enum.GetValues<ResourceType>())
        {
            if (ResourceDefs.For(type).Kind == ResourceKind.Deposit && !DepositColors.ContainsKey(type))
            {
                return false;
            }
        }
        return true;
    }
}
