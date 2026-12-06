using System.Linq;

namespace Telaelus.Sim.Tests;

public class NetworkTests
{
    // The empty map's HQ is anchored at (84, 2), 10 x 16: its center is (89, 10), coverage 57, link 66.
    // A Small Hub (4 x 4) has coverage 16.5 and link 33; a Relay (4 x 4) link 135.
    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        return sim;
    }

    [Fact]
    public void Hubs_LinkWithinTheLargerOfTheirLinkRadii()
    {
        Simulation sim = EmptyMap();
        // A Small Hub (center (40, 10)) 49 units from the HQ's center: past its own 33, inside the HQ's 66.
        Building near = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 38, 8, Facing.North);
        // Center (10, 32): 37.2 units on from that one (past both Small Hubs' 33) and 82 from the HQ (past its 66).
        Building far = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 8, 30, Facing.North);

        Assert.True(near.Online);
        Assert.False(far.Online);

        // A Relay (link 135) at (32, 62), 77.2 from the HQ's center and 37.2 from the far hub, links both.
        sim.Debug.PlaceBuilding(BuildingType.Relay, 30, 60, Facing.North);
        Assert.True(far.Online);
    }

    [Fact]
    public void SmallHubsAtFullLinkRange_LeaveNoGapInCoverage()
    {
        Simulation sim = EmptyMap();
        // Hub A's center (40, 10) is 49 from the HQ's; hub B's (7, 10) is exactly 33 (the Small Hub
        // link radius) from A and 82 from the HQ, so B links through A alone.
        Building a = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 38, 8, Facing.North);
        Building b = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 5, 8, Facing.North);
        // A Silo straddling the midpoint (23.5, 10), past the HQ's 57 coverage.
        Building silo = sim.Debug.PlaceBuilding(BuildingType.Silo, 21, 7, Facing.North);

        Assert.True(a.Online);
        Assert.True(b.Online);
        Assert.True(silo.Online);
        sim.SetBuildingEnabled(a.Id, false);
        Assert.False(silo.Online);
    }

    [Fact]
    public void Coverage_ReachesTheNearestPointOfAFootprint()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);

        // From the HQ's center (89, 10): this Smelter's nearest corner (34, 20) is 55.9 away, inside
        // the 57 coverage, though its center (30, 24) is 60.6 away.
        Building corner = sim.Debug.PlaceBuilding(BuildingType.Smelter, 26, 20, Facing.North);
        // This one's nearest point (24, 20) is 65.8 away.
        Building beyond = sim.Debug.PlaceBuilding(BuildingType.Smelter, 16, 20, Facing.North);

        Assert.True(hq.Position.DistanceTo(corner.Position) > 57f);
        Assert.True(corner.Online);
        Assert.False(beyond.Online);
    }

    [Fact]
    public void SwitchingAHubOff_CutsItsBranch_AndDestroyingOneDoesToo()
    {
        Simulation sim = EmptyMap();
        // HQ center (89, 10); hub A's center (40, 10) is 49 from it; hub B's (12, 22) is 30.5 from A
        // and 77.9 from the HQ, so B reaches the HQ only through A. The Smelter is covered by B alone
        // (its nearest point (8, 28) is 7.2 from B and 36.7 from A).
        Building a = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 38, 8, Facing.North);
        Building b = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 10, 20, Facing.North);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 0, 28, Facing.North);
        Assert.True(b.Online);
        Assert.True(smelter.Online);

        sim.SetBuildingEnabled(a.Id, false);
        Assert.False(b.Online);
        Assert.False(smelter.Online);

        sim.SetBuildingEnabled(a.Id, true);
        Assert.True(smelter.Online);

        sim.TryDestroyBuilding(a.Id);
        Assert.False(b.Online);
        Assert.False(smelter.Online);
    }

    [Fact]
    public void AnExtractor_FillsItsBuffer_ThenWaitsForPickup()
    {
        Simulation sim = EmptyMap();
        ResourceField ore = sim.Debug.PlaceField(ResourceType.IronOre, 3, 3, 100f);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 12, 6);

        // 8 s a unit at base speed; 20 units fill the buffer at 160 s.
        SimTestHelpers.Seconds(sim, 200.0);

        Assert.Equal(20f, mine.Output[ResourceType.IronOre]);
        Assert.Equal(80f, ore.Amount);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Full: waiting for pickup"), sim.BuildingStatusOf(mine));
    }

    [Fact]
    public void CollectingByHand_TakesTheWholeBuffer_InOneHalfSecondHold()
    {
        Simulation sim = EmptyMap();
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 12, 6, Facing.North);
        mine.Output[ResourceType.IronOre] = 12f;
        mine.Output[ResourceType.Stone] = 5f;

        SimTestHelpers.Teleport(sim, 11.5f, 9f);
        sim.Intent = new PlayerIntent
        {
            Harvest = true
        };
        SimTestHelpers.Ticks(sim, 1);
        Assert.Same(mine, sim.InteractTarget);
        Assert.Null(sim.HarvestTarget);
        // The hint names the first type in table order (Stone) and counts the rest.
        Assert.Equal((5f, 1), sim.InteractHeld());

        // Nothing moves before the hold is done, then everything does.
        SimTestHelpers.Seconds(sim, 0.4);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        SimTestHelpers.Seconds(sim, 0.15);
        Assert.Equal(12f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(5f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.Equal(0f, mine.OutputCount);
    }

    [Fact]
    public void CollectingByHand_LeavesWhatStorageHasNoRoomFor()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 55f);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 12, 6, Facing.North);
        mine.Output[ResourceType.IronOre] = 8f;
        mine.Output[ResourceType.Stone] = 3f;

        SimTestHelpers.CollectByHand(sim, mine);

        Assert.Equal(60f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(3f, SimTestHelpers.Stock(sim, ResourceType.Stone));
        Assert.Equal(3f, mine.Output[ResourceType.IronOre]);
        Assert.True(sim.InteractBlocked);
    }

    [Fact]
    public void CollectingByHand_StopsWhenStorageIsFull()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 60f);
        sim.Debug.PlaceField(ResourceType.IronOre, 3, 3, 100f);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 12, 6);
        SimTestHelpers.Seconds(sim, 20.0);

        SimTestHelpers.CollectByHand(sim, mine);

        Assert.True(sim.InteractBlocked);
        Assert.Equal(60f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(2f, mine.OutputCount);
    }

    /// <summary>Switches every Small Hub off or on, taking whatever they cover off or onto the network.</summary>
    private static void SwitchHubs(Simulation sim, bool enabled)
    {
        foreach (int id in sim.Buildings.Where(b => b.Type == BuildingType.SmallHub).Select(b => b.Id).ToArray())
        {
            Assert.True(sim.SetBuildingEnabled(id, enabled));
        }
    }

    [Fact]
    public void AnOfflineProcessor_DoesNothing_AndCannotBeLoadedByHand()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 18, 20, Facing.North);
        SimTestHelpers.Order(sim, smelter);
        Assert.False(smelter.Online);

        SimTestHelpers.Teleport(sim, 21.5f, 21.5f);
        sim.Intent = new PlayerIntent
        {
            Harvest = true
        };
        SimTestHelpers.Seconds(sim, 30.0);

        Assert.Null(sim.InteractTarget);
        Assert.False(smelter.Crafting);
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.Coal));
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Offline: outside the network"), sim.BuildingStatusOf(smelter));
    }

    [Fact]
    public void AProcessorGoingOffline_HoldsItsCycle_ThenFinishesItOnline()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        Building smelter = SimTestHelpers.PlaceOnline(sim, BuildingType.Smelter, 18, 20);
        SimTestHelpers.Order(sim, smelter);
        SimTestHelpers.Seconds(sim, 8.0);
        Assert.True(smelter.Crafting);
        float progress = smelter.Progress;
        Assert.True(progress > 0f);

        SwitchHubs(sim, false);
        Assert.False(smelter.Online);
        SimTestHelpers.Seconds(sim, 30.0);

        Assert.True(smelter.Crafting);
        Assert.Equal(progress, smelter.Progress, 3);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Iron));

        SwitchHubs(sim, true);
        SimTestHelpers.Seconds(sim, 16.0);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Iron));
    }

    [Fact]
    public void CancellingAnOfflineCycle_ReturnsItsInputsToStorage()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        Building smelter = SimTestHelpers.PlaceOnline(sim, BuildingType.Smelter, 18, 20);
        SimTestHelpers.Order(sim, smelter);
        SimTestHelpers.Ticks(sim, 1);
        Assert.True(smelter.Crafting);
        Assert.Equal(9f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        SwitchHubs(sim, false);

        Assert.False(smelter.Online);
        Assert.True(sim.CancelCraft(smelter.Id, 0));

        Assert.False(smelter.Crafting);
        Assert.Equal(10f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
    }

    [Fact]
    public void Destroying_ReturnsTheBuffers_PastTheLimit()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 60f);
        sim.Debug.PlaceField(ResourceType.IronOre, 3, 3, 100f);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 12, 6);
        SimTestHelpers.Seconds(sim, 40.5);

        sim.TryDestroyBuilding(mine.Id);

        Assert.Equal(65f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
    }

    [Fact]
    public void StorageBuildings_CountOnlyOnline()
    {
        Simulation sim = EmptyMap();
        sim.Debug.PlaceBuilding(BuildingType.TankFarm, 20, 20, Facing.North);
        Assert.Equal(0f, sim.StorageLimit(ResourceType.CrudeOil));

        SimTestHelpers.Connect(sim, 21f, 21f);

        Assert.Equal(300f, sim.StorageLimit(ResourceType.CrudeOil));
    }

    [Fact]
    public void WouldBeOnline_TellsThePlacementGhostWhetherASpotIsConnected()
    {
        Simulation sim = EmptyMap();

        Assert.True(sim.WouldBeOnline(BuildingType.Smelter, 50, 12, Facing.North));
        Assert.False(sim.WouldBeOnline(BuildingType.Smelter, 5, 30, Facing.North));
        Assert.True(sim.WouldBeOnline(BuildingType.SmallHub, 30, 6, Facing.North));
        Assert.False(sim.WouldBeOnline(BuildingType.SmallHub, 10, 30, Facing.North));
    }
}
