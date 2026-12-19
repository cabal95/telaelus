using System.Collections.Generic;
using Godot;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class TruckTests
{
    // The empty map's HQ stands at fine x 84..93, z 2..17 and covers this Depot spot; the Mines
    // placed further out are off its network.
    private const int DepotX = 46;
    private const int DepotZ = 14;

    /// <summary>
    /// The empty map with a network over its south-west, where the tests' Mines stand (trucks serve
    /// only online collectors): two Small Hubs, each in the HQ's hub reach, covering (20, 40), (10,
    /// 50), (20, 50), and (30, 50). Two Relays stand between them and the HQ (from when hubs linked
    /// through Relays); they link only to the HQ now, and stay because the tests' paths run past them.
    /// </summary>
    private static Simulation EmptyMap(bool fog = false)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap(fog);
        sim.Debug.PlaceBuilding(BuildingType.Relay, 36, 2, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Relay, 28, 24, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 15, 46, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 26, 46, Facing.North);
        return sim;
    }

    private static (Simulation Sim, Building Depot, Building Mine) Haul(float ore)
    {
        Simulation sim = EmptyMap();
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 20, 40, Facing.North);
        mine.Output[ResourceType.IronOre] = ore;
        return (sim, depot, mine);
    }

    [Fact]
    public void ANewDepot_ComesWithOneTruck_AndBuysUpToFour()
    {
        Simulation sim = EmptyMap();
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North);
        Truck first = Assert.Single(sim.TrucksOf(depot));
        Assert.Equal(TruckState.Parked, first.State);
        Assert.Equal(Simulation.BayPosition(depot, 0), first.Position);

        Assert.False(sim.TryBuyTruck(depot.Id));
        sim.Debug.SeedStockpile(ResourceType.Iron, 50f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 50f);
        Assert.True(sim.TryBuyTruck(depot.Id));
        Assert.True(sim.TryBuyTruck(depot.Id));
        Assert.True(sim.TryBuyTruck(depot.Id));
        Assert.False(sim.TryBuyTruck(depot.Id));

        Assert.Equal(new[] { 0, 1, 2, 3 }, sim.TrucksOf(depot).Select(t => t.Bay));
        Assert.Equal(5f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.Equal(20f, SimTestHelpers.Stock(sim, ResourceType.Wood));
    }

    [Fact]
    public void SellingATruck_GivesHalfABoughtOnesCostBack_AndTheFreeOneNothing()
    {
        Simulation sim = EmptyMap();
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North);
        sim.Debug.SeedStockpile(ResourceType.Iron, 30f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 20f);
        Assert.True(sim.TryBuyTruck(depot.Id));
        Assert.True(sim.TryBuyTruck(depot.Id));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Iron));

        // Bought trucks go first (the highest bays): 8 Iron and 5 Wood back each.
        Assert.True(sim.TrySellTruck(depot.Id));
        Assert.True(sim.TrySellTruck(depot.Id));
        Assert.Equal(16f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.Wood));

        // The truck the Depot came with sells for nothing, leaving none.
        Assert.True(sim.TrySellTruck(depot.Id));
        Assert.Empty(sim.TrucksOf(depot));
        Assert.Equal(16f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.False(sim.TrySellTruck(depot.Id));

        // A Depot with none can buy again, into its first bay.
        Assert.True(sim.TryBuyTruck(depot.Id));
        Assert.Equal(0, Assert.Single(sim.TrucksOf(depot)).Bay);
    }

    [Fact]
    public void SellingATruck_TakesAParkedOneFirst_AndALoadComesBack()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 15f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 10f);
        Assert.True(sim.TryBuyTruck(depot.Id));
        Truck working = sim.TrucksOf(depot)[0];
        Truck parked = sim.TrucksOf(depot)[1];
        while (working.State != TruckState.ToHq)
        {
            SimTestHelpers.Ticks(sim, 1);
        }
        Assert.Equal(TruckState.Parked, parked.State);

        Assert.Same(parked, sim.TruckToSell(depot));
        Assert.True(sim.TrySellTruck(depot.Id));
        Assert.Same(working, Assert.Single(sim.TrucksOf(depot)));

        // The loaded one sells next: its 12 Iron Ore go into storage (it came with the Depot).
        Assert.True(sim.TrySellTruck(depot.Id));
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(0f, mine.OutputCount);
    }

    [Fact]
    public void ATruck_HaulsACollectorsBufferToTheHq_AndParks()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        Assert.True(mine.Online);
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(TruckState.ToCollector, truck.State);
        Assert.Same(mine, truck.Target);
        Assert.Same(truck, sim.TruckFor(mine));

        // Out, load, round to the pad's front, back on, unload, and home again.
        SimTestHelpers.Seconds(sim, 60.0);
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(0f, mine.OutputCount);
        Assert.Equal(TruckState.Parked, truck.State);
        Assert.Equal(Simulation.BayPosition(depot, 0), truck.Position);
    }

    [Fact]
    public void ATruck_WaitsForTenUnits()
    {
        (Simulation sim, Building depot, Building mine) = Haul(9f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Seconds(sim, 1.0);
        Assert.Equal(TruckState.Parked, truck.State);

        mine.Output[ResourceType.IronOre] = 10f;
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(TruckState.ToCollector, truck.State);
    }

    [Fact]
    public void Dispatch_TakesTheFullest_ThenOneNoOtherTruckIsOn()
    {
        (Simulation sim, Building depot, Building near) = Haul(12f);
        Building fuller = sim.Debug.PlaceBuilding(BuildingType.Mine, 10, 50, Facing.North);
        fuller.Output[ResourceType.Coal] = 15f;
        SimTestHelpers.Ticks(sim, 1);
        Assert.Same(fuller, sim.TrucksOf(depot)[0].Target);

        sim.Debug.SeedStockpile(ResourceType.Iron, 15f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 10f);
        Assert.True(sim.TryBuyTruck(depot.Id));
        SimTestHelpers.Ticks(sim, 1);
        Assert.Same(near, sim.TrucksOf(depot)[1].Target);
    }

    [Fact]
    public void ATruck_LoadsOneResource_UpToTwenty()
    {
        (Simulation sim, Building depot, Building mine) = Haul(25f);
        mine.Output[ResourceType.Coal] = 4f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        SimTestHelpers.Seconds(sim, 90.0);

        // What is left (9 in all) is under a trip's worth, so the truck parks.
        Assert.Equal(20f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Coal));
        Assert.Equal(5f, mine.Output[ResourceType.IronOre]);
        Assert.Equal(4f, mine.Output[ResourceType.Coal]);
        Assert.Equal(TruckState.Parked, truck.State);
    }

    [Fact]
    public void ATruck_LoadsOnlyWhatStorageHasRoomFor()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        float limit = sim.StorageLimit(ResourceType.IronOre);
        sim.Debug.SeedStockpile(ResourceType.IronOre, limit - 5f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        // Room for 5 is under a trip's worth: no job, though the buffer holds 12.
        SimTestHelpers.Seconds(sim, 5.0);
        Assert.Equal(TruckState.Parked, truck.State);

        // A full buffer is a job for what fits.
        mine.Output[ResourceType.IronOre] = 20f;
        SimTestHelpers.Seconds(sim, 60.0);
        Assert.Equal(limit, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(15f, mine.Output[ResourceType.IronOre]);
        Assert.Equal(TruckState.Parked, truck.State);
    }

    [Fact]
    public void ABufferIsFull_OnlyWhenOneResourceIsAtItsLimit()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        mine.Output[ResourceType.CopperOre] = 8f;
        sim.Debug.SeedStockpile(ResourceType.IronOre, sim.StorageLimit(ResourceType.IronOre) - 5f);
        sim.Debug.SeedStockpile(ResourceType.CopperOre, sim.StorageLimit(ResourceType.CopperOre));
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        // 20 in all, but each resource has a limit of its own: no job for the 5 that fit.
        SimTestHelpers.Seconds(sim, 5.0);
        Assert.Equal(TruckState.Parked, truck.State);

        mine.Output[ResourceType.IronOre] = 20f;
        SimTestHelpers.Seconds(sim, 60.0);
        Assert.Equal(15f, mine.Output[ResourceType.IronOre]);
    }

    [Fact]
    public void Room_CountsTheLoadsOtherTrucksAreCarrying()
    {
        (Simulation sim, Building depot, Building first) = Haul(10f);
        Building second = sim.Debug.PlaceBuilding(BuildingType.Mine, 20, 50, Facing.North);
        second.Output[ResourceType.IronOre] = 10f;
        float limit = sim.StorageLimit(ResourceType.IronOre);
        sim.Debug.SeedStockpile(ResourceType.IronOre, limit - 15f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 15f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 10f);
        Assert.True(sim.TryBuyTruck(depot.Id));

        SimTestHelpers.Seconds(sim, 80.0);

        // The first truck's 10 left room for 5 from the second Mine, never more than storage holds.
        Assert.Equal(limit, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(5f, first.OutputCount + second.OutputCount);
    }

    [Fact]
    public void ATruck_UnloadsItAll_WhenItsRoomWasTakenOnTheWay()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        float limit = sim.StorageLimit(ResourceType.IronOre);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        while (truck.State != TruckState.ToHq)
        {
            SimTestHelpers.Ticks(sim, 1);
        }

        // The player fills storage by hand while the truck drives.
        sim.Debug.SeedStockpile(ResourceType.IronOre, limit - SimTestHelpers.Stock(sim, ResourceType.IronOre));
        SimTestHelpers.Seconds(sim, 70.0);

        Assert.Equal(limit + 12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Null(truck.Cargo);
        Assert.Equal(TruckState.Parked, truck.State);
    }

    [Fact]
    public void ATruck_DropsItsJob_WhenTheCollectorIsDestroyedOrEmptied()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Ticks(sim, 2);
        Assert.Equal(TruckState.ToCollector, truck.State);

        Assert.True(sim.TryDestroyBuilding(mine.Id));
        Assert.Null(truck.Target);
        Assert.Equal(TruckState.ToDepot, truck.State);

        Building second = sim.Debug.PlaceBuilding(BuildingType.Mine, 20, 40, Facing.North);
        second.Output[ResourceType.IronOre] = 12f;
        SimTestHelpers.Ticks(sim, 1);
        Assert.Same(second, truck.Target);
        second.Output.Clear();
        SimTestHelpers.Ticks(sim, 1);
        Assert.Null(truck.Target);
        Assert.Equal(TruckState.ToDepot, truck.State);
    }

    [Fact]
    public void ATruck_FindsAWayRoundABuildingPlacedInItsPath()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Ticks(sim, 1);

        // A Warehouse across the path a few cells ahead.
        Godot.Vector3 ahead = truck.Path[6];
        Building wall = sim.Debug.PlaceBuilding(BuildingType.Warehouse, (int)ahead.X - 1, (int)ahead.Z - 1, Facing.North);
        bool enteredWall = false;
        for (int i = 0; i < 30 * 20 && truck.State == TruckState.ToCollector; i++)
        {
            SimTestHelpers.Ticks(sim, 1);
            (int x, int z) = Simulation.CellAt(truck.Position.X, truck.Position.Z);
            enteredWall |= x >= wall.AnchorX && x < wall.AnchorX + wall.Width && z >= wall.AnchorZ && z < wall.AnchorZ + wall.Depth;
        }

        Assert.Equal(TruckState.Loading, truck.State);
        Assert.False(enteredWall);
    }

    [Fact]
    public void NothingCanBePlaced_OnTheCellATruckStandsOn()
    {
        (Simulation sim, Building depot, Building _) = Haul(12f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Seconds(sim, 2.0);
        Assert.Equal(TruckState.ToCollector, truck.State);
        (int x, int z) = Simulation.CellAt(truck.Position.X, truck.Position.Z);

        Assert.False(sim.CanPlace(BuildingType.Warehouse, x - 1, z - 1, Facing.North));
        Assert.Throws<System.InvalidOperationException>(
            () => sim.Debug.PlaceBuilding(BuildingType.Warehouse, x - 1, z - 1, Facing.North));
    }

    /// <summary>Four 6 x 6 Warehouses in a pinwheel round a truck's cell, covering all eight neighbours.</summary>
    private static void WallIn(Simulation sim, Truck truck)
    {
        (int x, int z) = Simulation.CellAt(truck.Position.X, truck.Position.Z);
        sim.Debug.PlaceBuilding(BuildingType.Warehouse, x - 6, z - 5, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Warehouse, x, z - 6, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Warehouse, x + 1, z, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Warehouse, x - 5, z + 1, Facing.North);
    }

    [Fact]
    public void ALoadedTruckWalledIn_JumpsToTheHqsPad_AndDelivers()
    {
        (Simulation sim, Building depot, Building _) = Haul(12f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        for (int i = 0; i < 30 * 60 && truck.State != TruckState.ToHq; i++)
        {
            SimTestHelpers.Ticks(sim, 1);
        }
        // Past the Mine, the Relays, and the Depot, so the walls have room.
        SimTestHelpers.Seconds(sim, 14.0);
        Assert.Equal(TruckState.ToHq, truck.State);

        WallIn(sim, truck);
        // It may first finish crossing its own cell; then it finds the wall.
        SimTestHelpers.Seconds(sim, 1.0);
        Assert.NotEqual(TruckState.ToHq, truck.State);

        SimTestHelpers.Seconds(sim, 30.0);
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
    }

    [Fact]
    public void ATruckWalledInOnTheWayHome_JumpsToItsBay()
    {
        (Simulation sim, Building depot, Building _) = Haul(12f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        for (int i = 0; i < 30 * 120 && !(truck.State == TruckState.ToDepot && SimTestHelpers.Stock(sim, ResourceType.IronOre) > 0f); i++)
        {
            SimTestHelpers.Ticks(sim, 1);
        }
        // Clear of the HQ, so the walls have room.
        SimTestHelpers.Seconds(sim, 8.0);
        Assert.Equal(TruckState.ToDepot, truck.State);

        WallIn(sim, truck);
        // It may first finish crossing its own cell; then it finds the wall.
        SimTestHelpers.Seconds(sim, 1.0);

        Assert.Equal(TruckState.Parked, truck.State);
        Assert.Equal(Simulation.BayPosition(depot, 0), truck.Position);
    }

    [Fact]
    public void ATruck_DrivesRoundItsDepotsShed_NotThroughIt()
    {
        Simulation sim = EmptyMap();
        // The Depot faces North: its apron (bays) is z 14..16, its shed z 17..19. The Mine is behind it.
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 47, 21, Facing.North);
        Assert.True(mine.Online);
        mine.Output[ResourceType.IronOre] = 12f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        bool inShed = false;
        for (int i = 0; i < 30 * 20 && truck.State != TruckState.Loading; i++)
        {
            SimTestHelpers.Ticks(sim, 1);
            (int x, int z) = Simulation.CellAt(truck.Position.X, truck.Position.Z);
            inShed |= x >= DepotX && x < DepotX + 6 && z >= DepotZ + 3 && z < DepotZ + 6;
        }

        Assert.Equal(TruckState.Loading, truck.State);
        Assert.False(inShed);
    }

    [Fact]
    public void ACollectorNoTruckCanReach_IsSkipped()
    {
        Simulation sim = EmptyMap();
        // An island of map cells (3..5, 4..5), fine x 12..23, z 16..23: room for the 6 x 6 Mine and a hub beside it.
        Island(sim);
        Building island = sim.Debug.PlaceBuilding(BuildingType.Mine, 12, 16, Facing.North);
        // A hub on the island, linked to the second Relay, puts the Mine online.
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 18, 16, Facing.North);
        Assert.True(island.Online);
        island.Output[ResourceType.IronOre] = 15f;
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North);
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        SimTestHelpers.Ticks(sim, 2);

        Assert.Equal(TruckState.Parked, truck.State);
        Assert.True(sim.NoTruckCanReach(island));
    }

    [Fact]
    public void ABridgeToAnIsland_LetsATruckHaulFromItsCollector()
    {
        Simulation sim = EmptyMap();
        Island(sim);
        Building island = sim.Debug.PlaceBuilding(BuildingType.Mine, 12, 16, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 18, 16, Facing.North);
        island.Output[ResourceType.IronOre] = 15f;
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, DepotX, DepotZ, Facing.North);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Ticks(sim, 2);
        Assert.True(sim.NoTruckCanReach(island));

        // Two tiles east across map cell (6, 5), from the island's free strip to the mainland.
        sim.Debug.SeedStockpile(ResourceType.Wood, 24f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 8f);
        Assert.True(sim.TryLayBridge(24, 22, 26, 22));
        SimTestHelpers.Seconds(sim, Simulation.UnreachableRetrySeconds + 1.0);

        Assert.False(sim.NoTruckCanReach(island));
        Assert.Equal(TruckState.ToCollector, truck.State);
        SimTestHelpers.Seconds(sim, 300.0);
        Assert.Equal(15f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
    }

    /// <summary>Water round map cells (3..5, 4..5), an island of fine x 12..23, z 16..23.</summary>
    private static void Island(Simulation sim)
    {
        for (int x = 2; x <= 6; x++)
        {
            for (int z = 3; z <= 6; z++)
            {
                if (z is 3 or 6 || x is 2 or 6)
                {
                    sim.Debug.SetTerrain(x, z, TerrainType.ShallowWater);
                }
            }
        }
    }

    /// <summary>
    /// The empty map with fog: only the map cells around the player at the center start explored.
    /// A Mine stands on explored map cells (2..3, 7..8), ringed by water but for map cell (1, 7), so
    /// its only way in by land runs through the fog to the west. A Relay, two Small Hubs, and a Depot
    /// put it and the Depot online.
    /// </summary>
    private static (Simulation Sim, Building Depot, Building Mine) FoggedPeninsula()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap(fog: true);
        for (int x = 1; x <= 4; x++)
        {
            for (int z = 6; z <= 9; z++)
            {
                bool inside = x is 2 or 3 && z is 7 or 8;
                if (!inside && (x, z) != (1, 7))
                {
                    sim.Debug.SetTerrain(x, z, TerrainType.ShallowWater);
                }
            }
        }
        sim.Debug.PlaceBuilding(BuildingType.Relay, 40, 20, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 21, 30, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 34, 34, Facing.North);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 8, 28, Facing.North);
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, 38, 36, Facing.North);
        Assert.True(mine.Online);
        Assert.True(depot.Online);
        Assert.False(sim.IsExplored(1, 7));
        return (sim, depot, mine);
    }

    [Fact]
    public void ACollectorReachableOnlyThroughFog_IsTriedAgain_OnlyAfterTheRetryDelay()
    {
        (Simulation sim, Building depot, Building mine) = FoggedPeninsula();
        mine.Output[ResourceType.IronOre] = 15f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        SimTestHelpers.Ticks(sim, 2);

        Assert.Equal(TruckState.Parked, truck.State);
        Assert.True(sim.NoTruckCanReach(mine));

        // Exploring the way in does not send the truck at once: it waits out the retry delay.
        sim.Debug.RevealAll();
        SimTestHelpers.Seconds(sim, Simulation.UnreachableRetrySeconds - 1.0);

        Assert.Equal(TruckState.Parked, truck.State);
        Assert.True(sim.NoTruckCanReach(mine));

        SimTestHelpers.Seconds(sim, 1.5);

        Assert.False(sim.NoTruckCanReach(mine));
        Assert.Equal(TruckState.ToCollector, truck.State);
    }

    [Fact]
    public void ACollectorStillCutOff_StaysUnreachable_WhileNothingIsExplored()
    {
        (Simulation sim, Building depot, Building mine) = FoggedPeninsula();
        mine.Output[ResourceType.IronOre] = 15f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        SimTestHelpers.Seconds(sim, Simulation.UnreachableRetrySeconds * 3);

        Assert.Equal(TruckState.Parked, truck.State);
        Assert.True(sim.NoTruckCanReach(mine));
    }

    [Fact]
    public void PlacingABuilding_LetsACutOffCollectorBeSearchedAtOnce()
    {
        (Simulation sim, Building depot, Building mine) = FoggedPeninsula();
        mine.Output[ResourceType.IronOre] = 15f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Ticks(sim, 2);
        Assert.True(sim.NoTruckCanReach(mine));
        sim.Debug.RevealAll();

        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 44, 44, Facing.North);
        SimTestHelpers.Ticks(sim, 2);

        Assert.False(sim.NoTruckCanReach(mine));
        Assert.Equal(TruckState.ToCollector, truck.State);
    }

    [Fact]
    public void ATrucksPath_NeverEntersAnUnexploredCell()
    {
        (Simulation sim, Building depot, Building mine) = FoggedPeninsula();
        Vector3 start = depot.Position;
        Assert.Null(sim.FindPathBeside(start, mine, depot));

        // Walking out west explores the way round to the Mine, but not all the fog near it.
        sim.Debug.TeleportPlayer(2f, 22f);
        SimTestHelpers.Ticks(sim, 1);
        List<Vector3>? path = sim.FindPathBeside(start, mine, depot);

        Assert.NotNull(path);
        Assert.All(path!, p => Assert.True(sim.IsExplored(Simulation.MapCellOf((int)p.X), Simulation.MapCellOf((int)p.Z))));
    }

    [Fact]
    public void ASwitchedOffDepot_FinishesTheTrip_ThenParks()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        SimTestHelpers.Ticks(sim, 1);
        sim.SetBuildingEnabled(depot.Id, false);
        Building other = sim.Debug.PlaceBuilding(BuildingType.Mine, 30, 50, Facing.North);
        other.Output[ResourceType.Stone] = 20f;

        SimTestHelpers.Seconds(sim, 60.0);

        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(20f, other.Output[ResourceType.Stone]);
        Assert.Equal(TruckState.Parked, truck.State);
    }

    [Fact]
    public void AnOfflineDepotsTrucks_StayParked()
    {
        // No hubs: only the HQ, whose coverage stops well short of this corner.
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        Building far = sim.Debug.PlaceBuilding(BuildingType.Depot, 5, 40, Facing.North);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 5, 55, Facing.North);
        mine.Output[ResourceType.IronOre] = 12f;
        Truck idle = Assert.Single(sim.TrucksOf(far));
        SimTestHelpers.Seconds(sim, 2.0);

        Assert.False(far.Online);
        Assert.Equal(TruckState.Parked, idle.State);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Offline: trucks stay parked"), sim.BuildingStatusOf(far));
    }

    [Fact]
    public void ADestroyedDepot_RefundsItsBoughtTrucksAndTheirLoads()
    {
        (Simulation sim, Building depot, Building mine) = Haul(12f);
        sim.Debug.SeedStockpile(ResourceType.Iron, 15f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 10f);
        Assert.True(sim.TryBuyTruck(depot.Id));
        Truck first = sim.TrucksOf(depot)[0];
        for (int i = 0; i < 30 * 30 && first.State != TruckState.ToHq; i++)
        {
            SimTestHelpers.Ticks(sim, 1);
        }
        Assert.Equal(12f, first.Amount);

        Assert.True(sim.TryDestroyBuilding(depot.Id));

        Assert.Empty(sim.Trucks);
        // Half the Depot (20 Wood, 10 Stone), half the bought truck (8 Iron, 5 Wood), and the load.
        Assert.Equal(25f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.Equal(8f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
    }
}
