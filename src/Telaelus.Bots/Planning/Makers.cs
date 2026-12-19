using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Planning;

/// <summary>A building type at a level: one entry in the build list.</summary>
public readonly record struct BuildingKey(BuildingType Type, int Level)
{
    public BuildingDef Def => BuildingDefs.For(Type, Level);

    public string Name => Def.Name;
}

/// <summary>A made item's maker: the building and level, and which of its recipes makes the item.</summary>
public readonly record struct Maker(BuildingKey Building, int RecipeIndex)
{
    public Recipe Recipe => Recipes.For(Building.Type, Building.Level)[RecipeIndex];
}

/// <summary>
/// Who makes what, from the definitions. A deposit comes from the lowest level of the lowest-tier
/// extractor family that works it (never the Quarry, Forester, or a deep level); a made item from
/// the building and level with a recipe for it of the lowest tier, then level, then type order.
/// Water is capacity, supplied by a provider rather than made. A deposit can have a maker too (Sand,
/// from the Rock Crusher), which a plan uses only when it makes that deposit instead.
/// </summary>
public static class Makers
{
    private static readonly Dictionary<ResourceType, BuildingKey> Extractors = BuildExtractors();
    private static readonly Dictionary<ResourceType, Maker> MadeBy = BuildMakers();

    /// <summary>A deposit: gathered from fields.</summary>
    public static bool IsDeposit(ResourceType type)
    {
        return ResourceDefs.For(type).Kind == ResourceKind.Deposit;
    }

    /// <summary>Raw: a deposit or a capacity resource.</summary>
    public static bool IsRaw(ResourceType type)
    {
        return IsDeposit(type) || CapacityResources.CapacityOf(type) is not null;
    }

    public static BuildingKey ExtractorFor(ResourceType deposit)
    {
        return Extractors.TryGetValue(deposit, out BuildingKey key)
            ? key
            : throw new InvalidOperationException($"no extractor works {deposit}");
    }

    /// <summary>Whether a recipe makes the resource (every made item; a deposit only sometimes).</summary>
    public static bool HasMaker(ResourceType type)
    {
        return MadeBy.ContainsKey(type);
    }

    public static Maker MakerOf(ResourceType item)
    {
        return MadeBy.TryGetValue(item, out Maker maker)
            ? maker
            : throw new InvalidOperationException($"nothing makes {item}");
    }

    /// <summary>The level 1 provider that supplies a capacity type (the Burner Generator for Power).</summary>
    public static BuildingKey ProviderOf(CapacityType type)
    {
        return type switch
        {
            CapacityType.Power => new BuildingKey(BuildingType.BurnerGenerator, 1),
            CapacityType.Water => new BuildingKey(BuildingType.WaterPump, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
    }

    /// <summary>The class store that raises a per-type storage class's limits (a Stockyard for Bulk).</summary>
    public static BuildingKey StoreFor(StorageClass storageClass)
    {
        return Buildable()
            .Where(key => key.Def.Storage == StorageRole.ClassStore && key.Def.StoresClass == storageClass)
            .OrderBy(key => key.Def.Tier)
            .First();
    }

    /// <summary>The building that adds to the Cargo pool (the Warehouse).</summary>
    public static BuildingKey CargoStore()
    {
        return Buildable().Where(key => key.Def.Storage == StorageRole.Warehouse).OrderBy(key => key.Def.Tier).First();
    }

    private static IEnumerable<BuildingKey> Buildable()
    {
        return BuildingDefs.AllLevels()
            .Select(pair => new BuildingKey(pair.Type, pair.Level))
            .Where(key => key.Def.Buildable);
    }

    private static Dictionary<ResourceType, BuildingKey> BuildExtractors()
    {
        var table = new Dictionary<ResourceType, BuildingKey>();
        IEnumerable<BuildingKey> extractors = Buildable()
            .Where(key => key.Def.IsExtractor && !key.Def.IsDeep)
            .OrderBy(key => key.Def.Tier)
            .ThenBy(key => key.Level)
            .ThenBy(key => key.Type);
        foreach (BuildingKey key in extractors)
        {
            foreach (ResourceType deposit in key.Def.Works)
            {
                table.TryAdd(deposit, key);
            }
        }
        return table;
    }

    private static Dictionary<ResourceType, Maker> BuildMakers()
    {
        var table = new Dictionary<ResourceType, Maker>();
        IEnumerable<BuildingKey> makers = Buildable()
            .OrderBy(key => key.Def.Tier)
            .ThenBy(key => key.Level)
            .ThenBy(key => key.Type);
        foreach (BuildingKey key in makers)
        {
            IReadOnlyList<Recipe> recipes = Recipes.For(key.Type, key.Level);
            for (int i = 0; i < recipes.Count; i++)
            {
                table.TryAdd(recipes[i].Outputs[0].Type, new Maker(key, i));
            }
        }
        return table;
    }
}
