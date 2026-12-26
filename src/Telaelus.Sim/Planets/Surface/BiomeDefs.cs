using System.Collections.Generic;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets.Surface;

/// <summary>
/// What a biome puts in its map cells: its base terrain and the deposits it offers
/// as resource fields, each with its field amount, plus how densely generation
/// places fields (the chance a free map cell holds one) and how often each deposit
/// type is chosen. A biome carries no gameplay rule of its own; walk and build
/// rules come from terrain and features.
/// </summary>
public sealed record BiomeDef(
    TerrainType BaseTerrain,
    IReadOnlyDictionary<ResourceType, float> Fields,
    float FieldDensity,
    IReadOnlyDictionary<ResourceType, int> FieldWeights)
{
    /// <summary>The amount a field gets when placed without one and the biome does not list its type.</summary>
    public const float DefaultFieldAmount = 350f;

    /// <summary>The biome's amount for a field type, or the global default when it does not list the type.</summary>
    public float FieldAmount(ResourceType type)
    {
        return Fields.TryGetValue(type, out float amount) ? amount : DefaultFieldAmount;
    }

    /// <summary>Picks a deposit type by weight from a roll in [0, 1); null when the biome offers none.</summary>
    public ResourceType? PickDeposit(float roll)
    {
        int total = 0;
        foreach (int weight in FieldWeights.Values)
        {
            total += weight;
        }
        if (total == 0)
        {
            return null;
        }

        float target = roll * total;
        foreach ((ResourceType type, int weight) in FieldWeights)
        {
            if (target < weight)
            {
                return type;
            }
            target -= weight;
        }
        return null;
    }
}

/// <summary>The definition table for every biome.</summary>
public static class BiomeDefs
{
    private static readonly BiomeDef Grassland = new(
        TerrainType.Grass,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.Wood] = 150f,
            [ResourceType.Stone] = 350f,
            [ResourceType.IronOre] = 350f,
            [ResourceType.Limestone] = 350f
        },
        0.013f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.Wood] = 2,
            [ResourceType.Stone] = 1,
            [ResourceType.IronOre] = 1,
            [ResourceType.Limestone] = 1
        });

    private static readonly BiomeDef Forest = new(
        TerrainType.Grass,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.Wood] = 250f
        },
        0.15f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.Wood] = 1
        });

    private static readonly BiomeDef Highlands = new(
        TerrainType.Rock,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.IronOre] = 550f,
            [ResourceType.CopperOre] = 400f,
            [ResourceType.Coal] = 550f,
            [ResourceType.Stone] = 550f,
            [ResourceType.Bauxite] = 550f,
            [ResourceType.Limestone] = 550f,
            [ResourceType.Quartz] = 550f,
            // Dead trees, on a planet that grows them there (PlanetDef.HighlandsDeadTrees).
            [ResourceType.Wood] = 35f
        },
        0.023f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.IronOre] = 3,
            [ResourceType.CopperOre] = 2,
            [ResourceType.Coal] = 2,
            [ResourceType.Stone] = 2,
            [ResourceType.Bauxite] = 1,
            [ResourceType.Limestone] = 1,
            [ResourceType.Quartz] = 1
        });

    private static readonly BiomeDef Desert = new(
        TerrainType.Sand,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.Sand] = 350f,
            [ResourceType.CopperOre] = 350f,
            [ResourceType.CrudeOil] = 700f,
            [ResourceType.Bauxite] = 350f,
            [ResourceType.TitaniumOre] = 350f
        },
        0.013f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.Sand] = 3,
            [ResourceType.CopperOre] = 1,
            [ResourceType.CrudeOil] = 2,
            [ResourceType.Bauxite] = 1,
            [ResourceType.TitaniumOre] = 1
        });

    private static readonly BiomeDef Swamp = new(
        TerrainType.Mud,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.Wood] = 150f,
            [ResourceType.Sulfur] = 350f
        },
        0.02f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.Wood] = 2,
            [ResourceType.Sulfur] = 1
        });

    private static readonly BiomeDef Tundra = new(
        TerrainType.Snow,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.IronOre] = 350f,
            [ResourceType.Quartz] = 350f,
            [ResourceType.TitaniumOre] = 350f,
            [ResourceType.RareEarths] = 200f,
            [ResourceType.UraniumOre] = 200f
        },
        0.01f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.IronOre] = 2,
            [ResourceType.Quartz] = 1,
            [ResourceType.TitaniumOre] = 1,
            [ResourceType.RareEarths] = 1,
            [ResourceType.UraniumOre] = 1
        });

    private static readonly BiomeDef Volcanic = new(
        TerrainType.Rock,
        new Dictionary<ResourceType, float>
        {
            [ResourceType.IronOre] = 550f,
            [ResourceType.Stone] = 550f,
            [ResourceType.Sulfur] = 550f,
            [ResourceType.Crystals] = 150f,
            [ResourceType.Wood] = 35f
        },
        0.013f,
        new Dictionary<ResourceType, int>
        {
            [ResourceType.IronOre] = 2,
            [ResourceType.Stone] = 2,
            [ResourceType.Sulfur] = 2,
            [ResourceType.Crystals] = 1,
            [ResourceType.Wood] = 2
        });

    private static readonly BiomeDef Ocean = new(
        TerrainType.DeepWater,
        new Dictionary<ResourceType, float>(),
        0f,
        new Dictionary<ResourceType, int>());

    public static BiomeDef For(BiomeType type)
    {
        return type switch
        {
            BiomeType.Grassland => Grassland,
            BiomeType.Forest => Forest,
            BiomeType.Highlands => Highlands,
            BiomeType.Desert => Desert,
            BiomeType.Swamp => Swamp,
            BiomeType.Tundra => Tundra,
            BiomeType.Volcanic => Volcanic,
            BiomeType.Ocean => Ocean,
            _ => throw new System.ArgumentOutOfRangeException(nameof(type), type, "no biome definition")
        };
    }
}
