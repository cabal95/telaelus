using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets.Generation;

/// <summary>
/// The demo save's town: a working mining town on a generated world, laid out around the HQ and run
/// a few game minutes so it is busy when loaded. Its fields are placed where the layout needs them
/// (the world's own fields near the spawn are cleared first), and its buildings are paid for and
/// placed the way a player places them, so they unlock as they would in play.
/// </summary>
public static class DemoTown
{
    /// <summary>The world the town is built on.</summary>
    public const int Seed = 20261116;

    /// <summary>Game seconds the town runs before it is saved.</summary>
    public const double RunSeconds = 300.0;

    /// <summary>The fixed step the run uses (the game's own).</summary>
    public const double StepSeconds = 1.0 / 30.0;

    // The time of day the run starts at: early morning, so the save lands near midday.
    private const float StartTimeOfDay = 0.95f;

    // How far from the spawn (in map cells) the world's own fields are cleared.
    private const int ClearRadius = 18;

    // The square (in map cells from the spawn) the player walks to explore, and the walk's spacing.
    private const int ExploreRadius = 16;
    private const int ExploreStep = 4;

    /// <summary>Each field: its type and map cell relative to the spawn's.</summary>
    private static readonly (ResourceType Type, int Dx, int Dz)[] FieldLayout =
    {
        (ResourceType.CopperOre, -14, -6),
        (ResourceType.Coal, -14, 4),
        (ResourceType.Wood, 10, -3),
        (ResourceType.Wood, 11, -2),
        (ResourceType.Wood, 11, -1),
        (ResourceType.Stone, 12, 3),
        (ResourceType.IronOre, 1, 8)
    };

    private const float FieldAmount = 2000f;

    // Declared before BuildingLayout, which reads it: static fields initialize in order.
    /// <summary>The anchor (fine cells from the spawn cell's corner) of the Mine the demo upgrades to a Deep Mine.</summary>
    private static readonly (int X, int Z) DeepMineAnchor = (0, 36);

    /// <summary>
    /// Each building in placing order: its type, its anchor in fine cells from the spawn cell's
    /// corner, and its facing. The HQ stands at x -3 to 6, z -17 to -2, its pad to the south, and
    /// covers all of it, so one Small Hub is enough (on the way to the west Mines).
    /// </summary>
    private static readonly (BuildingType Type, int X, int Z, Facing Facing)[] BuildingLayout =
    {
        (BuildingType.SmallHub, -32, -4, Facing.North),
        // Storage: room for the Smelters' Iron and Copper (the Cargo pool) for well over half an hour.
        (BuildingType.Stockyard, 12, -20, Facing.North),
        (BuildingType.Warehouse, 12, -12, Facing.North),
        (BuildingType.Warehouse, 20, -12, Facing.North),
        (BuildingType.Warehouse, -28, -16, Facing.North),
        // Mining, matched to what the town uses so the trucks never wait on full storage: the Deep
        // Mine's and three Mines' Iron Ore feed four Smelters, the Copper Ore Mine one, the Coal Mine and
        // the Charcoal Kiln fuel them and the generator, and the Lumber Camp feeds the Kiln.
        (BuildingType.LumberCamp, 36, -8, Facing.North),
        (BuildingType.Mine, -52, -24, Facing.North),
        (BuildingType.Mine, -52, 16, Facing.North),
        // Hauling.
        (BuildingType.Depot, -16, -14, Facing.South),
        // Refining: the last Smelter makes Copper.
        (BuildingType.Smelter, -44, 6, Facing.North),
        (BuildingType.Smelter, -34, 6, Facing.North),
        (BuildingType.Smelter, -24, 6, Facing.North),
        (BuildingType.Smelter, -34, 18, Facing.North),
        (BuildingType.Smelter, -24, 18, Facing.North),
        (BuildingType.Kiln, 24, 2, Facing.North),
        // Power, the Mine upgraded to a Deep Mine (DeepMineAnchor), and research.
        (BuildingType.BurnerGenerator, 12, -28, Facing.North),
        (BuildingType.Mine, DeepMineAnchor.X, DeepMineAnchor.Z, Facing.North),
        (BuildingType.Mine, DeepMineAnchor.X + 6, DeepMineAnchor.Z, Facing.North),
        (BuildingType.Mine, DeepMineAnchor.X, DeepMineAnchor.Z - 10, Facing.North),
        (BuildingType.Mine, DeepMineAnchor.X + 6, DeepMineAnchor.Z - 10, Facing.North),
        (BuildingType.ResearchLab, -14, -30, Facing.North)
    };

    /// <summary>Each road line, as map cells relative to the spawn's (from and to, at the cell's corner).</summary>
    private static readonly (int FromDx, int FromDz, int ToDx, int ToDz)[] RoadLayout =
    {
        (-12, 0, 8, 0)
    };

    /// <summary>The stockpile the town is left with once it is built (before the run).</summary>
    private static readonly ResourceAmount[] StartingStock =
    {
        new(ResourceType.Wood, 120f),
        new(ResourceType.Stone, 120f),
        new(ResourceType.IronOre, 20f),
        new(ResourceType.CopperOre, 10f),
        new(ResourceType.Coal, 40f),
        new(ResourceType.Iron, 30f),
        new(ResourceType.Copper, 15f)
    };

    /// <summary>The demo town, built and run: what the demo save holds.</summary>
    public static Simulation Create()
    {
        var sim = new Simulation(WorldSettings.Generated(Seed));
        Build(sim);
        Run(sim, RunSeconds);
        return sim;
    }

    /// <summary>Lays the town out on a new generated world (before any run).</summary>
    public static void Build(Simulation sim)
    {
        (int sx, int sz) = SpawnCell(sim);

        // Explore the town's ground the way a player would, by walking over it.
        Godot.Vector3 spawn = sim.Player.Position;
        for (int dx = -ExploreRadius; dx <= ExploreRadius; dx += ExploreStep)
        {
            for (int dz = -ExploreRadius; dz <= ExploreRadius; dz += ExploreStep)
            {
                sim.Debug.TeleportPlayer(spawn.X + dx * Simulation.FineCellsPerMapCell, spawn.Z + dz * Simulation.FineCellsPerMapCell);
                sim.Step(StepSeconds);
            }
        }
        sim.Debug.TeleportPlayer(spawn.X, spawn.Z);
        sim.Step(StepSeconds);

        foreach (ResourceField field in sim.Fields
            .Where(f => Math.Abs(f.MapX - sx) <= ClearRadius && Math.Abs(f.MapZ - sz) <= ClearRadius)
            .ToList())
        {
            sim.Debug.RemoveField(field.MapX, field.MapZ);
        }
        foreach ((ResourceType type, int dx, int dz) in FieldLayout)
        {
            sim.Debug.PlaceField(type, sx + dx, sz + dz, FieldAmount);
        }

        // Its Deep Mine is a tier 2 level, so Steel Works and Deep Mining are researched first, their
        // fees paid as a player's would be.
        foreach (ResearchProject project in new[] { ResearchProject.Cement, ResearchProject.SteelWorks, ResearchProject.DeepMining })
        {
            ResearchDef def = ResearchDefs.For(project);
            Pay(sim, def.Fee);
            if (!sim.StartResearch(project))
            {
                throw new InvalidOperationException($"the demo could not start {def.Name}");
            }
            sim.Debug.SetResearchProgress(project, def.Work);
        }

        int originX = sx * Simulation.FineCellsPerMapCell;
        int originZ = sz * Simulation.FineCellsPerMapCell;
        foreach ((BuildingType type, int x, int z, Facing facing) in BuildingLayout)
        {
            Place(sim, type, originX + x, originZ + z, facing);
        }
        FinishConstruction(sim);

        // The Mine on the Iron Ore goes up to a Deep Mine in place, its price paid as a player's would be.
        Building deepMine = sim.Buildings.First(b => b.Type == BuildingType.Mine
            && b.AnchorX == originX + DeepMineAnchor.X
            && b.AnchorZ == originZ + DeepMineAnchor.Z);
        Pay(sim, sim.UpgradePrice(deepMine));
        if (!sim.TryUpgrade(deepMine.Id))
        {
            throw new InvalidOperationException("the demo could not upgrade its Mine to a Deep Mine");
        }
        FinishConstruction(sim);

        foreach ((int fromDx, int fromDz, int toDx, int toDz) in RoadLayout)
        {
            int fromX = (sx + fromDx) * Simulation.FineCellsPerMapCell;
            int fromZ = (sz + fromDz) * Simulation.FineCellsPerMapCell;
            int toX = (sx + toDx) * Simulation.FineCellsPerMapCell;
            int toZ = (sz + toDz) * Simulation.FineCellsPerMapCell;
            RoadPlan plan = sim.PlanRoad(fromX, fromZ, toX, toZ);
            Pay(sim, plan.Cost);
            sim.TryLayRoad(fromX, fromZ, toX, toZ);
        }

        // Orders: the Smelters 99 Iron, but the last 99 Copper, and the Charcoal Kiln 99 Charcoal.
        List<Building> smelters = sim.Buildings.Where(b => b.Type == BuildingType.Smelter).ToList();
        foreach (Building smelter in smelters)
        {
            Order(sim, smelter, smelter == smelters[^1] ? 1 : 0);
        }
        Order(sim, sim.Buildings.First(b => b.Type == BuildingType.Kiln), 0);

        Building depot = sim.Buildings.First(b => b.Type == BuildingType.Depot);
        for (int truck = 1; truck < depot.Def.TruckSlots; truck++)
        {
            Pay(sim, TruckDefs.Cost);
            if (!sim.TryBuyTruck(depot.Id))
            {
                throw new InvalidOperationException("the demo Depot could not buy a truck");
            }
        }

        Pay(sim, ResearchDefs.For(ResearchProject.MaterialTransfer).Fee);
        if (!sim.StartResearch(ResearchProject.MaterialTransfer))
        {
            throw new InvalidOperationException("the demo could not start Material Transfer");
        }

        foreach (ResourceAmount amount in StartingStock)
        {
            float have = sim.Stockpile.TryGetValue(amount.Type, out float held) ? held : 0f;
            if (amount.Amount > have)
            {
                sim.Debug.SeedStockpile(amount.Type, amount.Amount - have);
            }
        }
        sim.Debug.SetTimeOfDay(StartTimeOfDay);
    }

    /// <summary>Runs the sim until every building is built, as a player would wait.</summary>
    private static void FinishConstruction(Simulation sim)
    {
        while (sim.Buildings.Any(b => !b.Built))
        {
            sim.Step(StepSeconds);
        }
    }

    /// <summary>Runs the sim for a span of game time at the game's fixed step.</summary>
    public static void Run(Simulation sim, double seconds)
    {
        int steps = (int)Math.Round(seconds / StepSeconds);
        for (int step = 0; step < steps; step++)
        {
            sim.Step(StepSeconds);
        }
    }

    /// <summary>The spawn's map cell.</summary>
    public static (int X, int Z) SpawnCell(Simulation sim)
    {
        return (Simulation.MapCellOf((int)MathF.Floor(sim.SpawnPoint.X)), Simulation.MapCellOf((int)MathF.Floor(sim.SpawnPoint.Z)));
    }

    // Places a building as the player does: its cost is added to the stockpile first, then it is
    // placed and paid for.
    private static void Place(Simulation sim, BuildingType type, int anchorX, int anchorZ, Facing facing)
    {
        if (!sim.CanPlace(type, anchorX, anchorZ, facing))
        {
            throw new InvalidOperationException($"the demo cannot place a {type} at ({anchorX}, {anchorZ}) facing {facing}");
        }
        Pay(sim, BuildingDefs.For(type).Cost);
        if (!sim.TryPlaceBuilding(type, anchorX, anchorZ, facing))
        {
            throw new InvalidOperationException($"the demo could not place a {type} at ({anchorX}, {anchorZ})");
        }
    }

    // Tops the stockpile up to a cost, so the next purchase can pay for it.
    private static void Order(Simulation sim, Building building, int recipe)
    {
        if (!sim.QueueCraft(building.Id, recipe, 99))
        {
            throw new InvalidOperationException($"the demo could not queue work at the {building.Def.Name}");
        }
    }

    private static void Pay(Simulation sim, IEnumerable<ResourceAmount> cost)
    {
        foreach (ResourceAmount amount in cost)
        {
            float have = sim.Stockpile.TryGetValue(amount.Type, out float held) ? held : 0f;
            if (amount.Amount > have)
            {
                sim.Debug.SeedStockpile(amount.Type, amount.Amount - have);
            }
        }
    }
}
