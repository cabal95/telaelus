using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class NetworkTests
{
    // A wide empty map (64 map cells, 256 x 256 fine cells) has its HQ anchored at (84, 2), 10 x 16:
    // its center is (89, 10), its coverage 80, its hub reach 180, and it has 4 hub slots. A Small Hub
    // (4 x 4) covers 32; an Outpost (8 x 8) covers 40, reaches hubs 150 away, and has 3 slots; a Relay links 180.
    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap(size: 64);
        return sim;
    }

    /// <summary>A Small Hub whose center is at a point (it is 4 x 4, so it is anchored 2 cells back).</summary>
    private static Building HubAt(Simulation sim, int x, int z)
    {
        return sim.Debug.PlaceBuilding(BuildingType.SmallHub, x - 2, z - 2, Facing.North);
    }

    [Fact]
    public void AHub_LinksToAnAnchorWithinItsReach_AndNeverToAnotherHub()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);
        // Center (20, 176): 179.8 from the HQ's, inside its 180 reach.
        Building near = HubAt(sim, 20, 176);
        // Center (4, 188): 197.3 from the HQ's, past its reach, though only 20 from the near hub.
        Building far = HubAt(sim, 4, 188);

        Assert.True(near.Online);
        Assert.Same(hq, near.Anchor);
        Assert.False(far.Online);
        Assert.Null(far.Anchor);
        Assert.Equal("no anchor in reach", sim.NetworkProblem(far));
        Assert.Equal(new[] { hq }, sim.LinkedHubs(near));
    }

    [Fact]
    public void HubSlots_FillInTheOrderHubsWerePlaced_AndAFreedSlotGoesToTheNext()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);
        Building[] hubs = { HubAt(sim, 40, 40), HubAt(sim, 40, 60), HubAt(sim, 60, 60), HubAt(sim, 60, 80), HubAt(sim, 30, 70) };

        Assert.Equal(4, sim.SlotsOf(hq));
        Assert.All(hubs.Take(4), hub => Assert.True(hub.Online));
        Assert.False(hubs[4].Online);
        Assert.Equal("no free hub slot in reach", sim.NetworkProblem(hubs[4]));
        Assert.Equal(hubs.Take(4), sim.HubsOf(hq));

        sim.TryDestroyBuilding(hubs[1].Id);
        Assert.True(hubs[4].Online);
    }

    [Fact]
    public void AHubUnderConstruction_HoldsItsSlot()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);
        Building building = sim.Debug.PlaceBuilding(BuildingType.SmallHub, 38, 38, Facing.North, built: false);
        HubAt(sim, 40, 60);
        HubAt(sim, 60, 60);
        HubAt(sim, 60, 80);
        Building last = HubAt(sim, 30, 70);

        Assert.False(building.Online);
        Assert.Same(hq, building.Anchor);
        Assert.False(last.Online);
    }

    [Fact]
    public void PlacingAHubWithNoFreeSlotInReach_IsRefused()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Stone, 500f);
        sim.Debug.SeedStockpile(ResourceType.Lumber, 500f);
        foreach ((int x, int z) in new[] { (38, 38), (38, 58), (58, 58), (58, 78) })
        {
            Assert.True(sim.TryPlaceBuilding(BuildingType.SmallHub, x, z, Facing.North));
        }

        Assert.True(sim.NoHubSlotFor(BuildingType.SmallHub, 28, 68, Facing.North));
        Assert.False(sim.TryPlaceBuilding(BuildingType.SmallHub, 28, 68, Facing.North));
        Assert.False(sim.NoHubSlotFor(BuildingType.Smelter, 28, 68, Facing.North));
        Assert.Equal(260f, SimTestHelpers.Stock(sim, ResourceType.Stone));
    }

    [Fact]
    public void NetworkExpansion_AddsTwoSlotsAtEveryAnchor()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);
        Building outpost = sim.Debug.PlaceBuilding(BuildingType.Outpost, 2, 82, Facing.North);
        Building[] hubs = { HubAt(sim, 40, 40), HubAt(sim, 40, 60), HubAt(sim, 60, 60), HubAt(sim, 60, 80), HubAt(sim, 30, 70) };
        Assert.False(hubs[4].Online);

        sim.Debug.SetResearchProgress(ResearchProject.NetworkExpansion1, ResearchDefs.For(ResearchProject.NetworkExpansion1).Work);

        Assert.Equal(6, sim.SlotsOf(hq));
        Assert.Equal(5, sim.SlotsOf(outpost));
        Assert.True(hubs[4].Online);
    }

    [Fact]
    public void AnOutpost_ComesOnlineOnlyThroughARelay_AndItsHubsWithIt()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);
        // Center (6, 184): 192.8 from the HQ's, past its coverage; anchors never link to each other directly.
        Building outpost = sim.Debug.PlaceBuilding(BuildingType.Outpost, 2, 180, Facing.North);
        // Center (20, 200) is past the HQ's reach (202), inside the Outpost's 150.
        Building hub = HubAt(sim, 20, 200);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 12, 168, Facing.North);
        Assert.False(outpost.Online);
        Assert.False(hub.Online);
        Assert.Equal("its Outpost is not linked to the HQ", sim.NetworkProblem(hub));
        Assert.False(smelter.Online);

        // A Relay between them links both (it links up to 180).
        Building relay = sim.Debug.PlaceBuilding(BuildingType.Relay, 50, 50, Facing.North);

        Assert.True(relay.Online);
        Assert.True(outpost.Online);
        Assert.Same(relay, outpost.LinkedFrom);
        Assert.Equal(1, outpost.RelayHops);
        Assert.Same(outpost, hub.Anchor);
        Assert.True(hub.Online);
        Assert.True(smelter.Online);
        Assert.Same(outpost, smelter.Anchor);
        Assert.Contains((relay, hq), sim.NetworkLinks());
        Assert.Contains((outpost, relay), sim.NetworkLinks());
        Assert.Contains((hub, outpost), sim.NetworkLinks());
    }

    [Fact]
    public void ARelay_NeverLinksAHub()
    {
        Simulation sim = EmptyMap();
        Building far = HubAt(sim, 4, 188);
        sim.Debug.PlaceBuilding(BuildingType.Relay, 8, 184, Facing.North);

        Assert.False(far.Online);
    }

    [Fact]
    public void DestroyingAnOutpost_MovesItsHubsToAnAnchorInReach_OrTakesThemOffline()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);
        Building outpost = sim.Debug.PlaceBuilding(BuildingType.Outpost, 2, 180, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Relay, 50, 50, Facing.North);
        // Both are nearer the Outpost; the first is also in the HQ's reach (157.8), the second is not (208).
        Building shared = HubAt(sim, 40, 160);
        Building remote = HubAt(sim, 4, 200);
        Assert.Same(outpost, shared.Anchor);
        Assert.Same(outpost, remote.Anchor);

        sim.TryDestroyBuilding(outpost.Id);

        Assert.Same(hq, shared.Anchor);
        Assert.True(shared.Online);
        Assert.False(remote.Online);
    }

    [Fact]
    public void TheOutpostsProject_UnlocksTheOutpostAndTheRelay()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SetResearchProgress(ResearchProject.SteelWorks, 1e9f);
        Assert.False(sim.IsUnlocked(BuildingType.Outpost));
        Assert.False(sim.IsUnlocked(BuildingType.Relay));

        sim.Debug.SetResearchProgress(ResearchProject.Outposts, 1e9f);

        Assert.True(sim.IsUnlocked(BuildingType.Outpost));
        Assert.True(sim.IsUnlocked(BuildingType.Relay));
    }

    [Fact]
    public void AHubSwitchedOffInASave_ComesBackOn()
    {
        Simulation sim = EmptyMap();
        Building hub = HubAt(sim, 40, 40);
        SaveData data = sim.Save();
        data.Buildings.Single(b => b.Id == hub.Id).Enabled = false;

        var loaded = new Simulation();
        loaded.Load(data);

        Building again = loaded.Buildings.Single(b => b.Id == hub.Id);
        Assert.True(again.Enabled);
        Assert.True(again.Online);
    }

    [Fact]
    public void Coverage_ReachesTheNearestPointOfAFootprint()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);

        // From the HQ's center (89, 10): this Smelter's nearest corner (28, 60) is 78.9 away, inside
        // the 80 coverage, though its center (24, 64) is 84.5 away.
        Building corner = sim.Debug.PlaceBuilding(BuildingType.Smelter, 20, 60, Facing.North);
        // This one's nearest point (18, 64) is 89.2 away.
        Building beyond = sim.Debug.PlaceBuilding(BuildingType.Smelter, 10, 64, Facing.North);

        Assert.True(hq.Position.DistanceTo(corner.Position) > 80f);
        Assert.True(corner.Online);
        Assert.False(beyond.Online);
    }

    [Fact]
    public void NetworkBuildings_CannotBeSwitchedOff_AndDestroyingAHubTakesWhatOnlyItCoversOffline()
    {
        Simulation sim = EmptyMap();
        Building hub = HubAt(sim, 20, 80);
        Building relay = sim.Debug.PlaceBuilding(BuildingType.Relay, 50, 50, Facing.North);
        // Its nearest point (12, 84) is 106.8 from the HQ's center and 8.9 from the hub's.
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 4, 84, Facing.North);
        Assert.True(smelter.Online);

        Assert.False(sim.SetBuildingEnabled(hub.Id, false));
        Assert.False(sim.SetBuildingEnabled(relay.Id, false));
        Assert.True(hub.Enabled);

        sim.TryDestroyBuilding(hub.Id);
        Assert.False(smelter.Online);
    }

    [Fact]
    public void AHubUpgrading_KeepsCoveringAtItsOldLevel()
    {
        Simulation sim = EmptyMap();
        Building hub = HubAt(sim, 20, 80);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 4, 84, Facing.North);
        sim.Debug.SetResearchProgress(ResearchProject.SteelWorks, 1e9f);
        sim.Debug.SetResearchProgress(ResearchProject.Electronics, 1e9f);
        sim.Debug.SetResearchProgress(ResearchProject.MediumHubs, 1e9f);
        sim.Debug.SeedStockpile(ResourceType.Stone, 100f);
        sim.Debug.SeedStockpile(ResourceType.Lumber, 100f);
        sim.Debug.SeedStockpile(ResourceType.Steel, 100f);

        Assert.True(sim.TryUpgrade(hub.Id));

        Assert.False(hub.Built);
        Assert.True(hub.Online);
        Assert.True(smelter.Online);
        Assert.Equal(32f, Simulation.CoverageOf(hub));
        SimTestHelpers.Seconds(sim, 10.0);
        Assert.Equal(44f, Simulation.CoverageOf(hub));
    }

    [Fact]
    public void AnExtractor_FillsItsBuffer_ThenWaitsForPickup()
    {
        Simulation sim = EmptyMap();
        ResourceField ore = sim.Debug.PlaceField(ResourceType.IronOre, 3, 3, 100f);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 12, 6);

        // 16 s a unit at base speed; 20 units fill the buffer at 320 s.
        SimTestHelpers.Seconds(sim, 360.0);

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
        SimTestHelpers.Seconds(sim, 40.0);

        SimTestHelpers.CollectByHand(sim, mine);

        Assert.True(sim.InteractBlocked);
        Assert.Equal(60f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        Assert.Equal(2f, mine.OutputCount);
    }

    [Fact]
    public void AnOfflineProcessor_DoesNothing_AndCannotBeLoadedByHand()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, SimTestHelpers.FarX, SimTestHelpers.FarZ, Facing.North);
        SimTestHelpers.Order(sim, smelter);
        Assert.False(smelter.Online);

        SimTestHelpers.Teleport(sim, smelter.Position.X, smelter.Position.Z);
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
        Building smelter = SimTestHelpers.PlaceOnline(sim, BuildingType.Smelter, SimTestHelpers.FarX, SimTestHelpers.FarZ);
        SimTestHelpers.Order(sim, smelter);
        SimTestHelpers.Seconds(sim, 8.0);
        Assert.True(smelter.Crafting);
        float progress = smelter.Progress;
        Assert.True(progress > 0f);

        SimTestHelpers.Disconnect(sim);
        Assert.False(smelter.Online);
        SimTestHelpers.Seconds(sim, 30.0);

        Assert.True(smelter.Crafting);
        Assert.Equal(progress, smelter.Progress, 3);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Iron));

        SimTestHelpers.Connect(sim, smelter.Position.X, smelter.Position.Z);
        SimTestHelpers.Seconds(sim, 16.0);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Iron));
    }

    [Fact]
    public void CancellingAnOfflineCycle_ReturnsItsInputsToStorage()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        Building smelter = SimTestHelpers.PlaceOnline(sim, BuildingType.Smelter, SimTestHelpers.FarX, SimTestHelpers.FarZ);
        SimTestHelpers.Order(sim, smelter);
        SimTestHelpers.Ticks(sim, 1);
        Assert.True(smelter.Crafting);
        Assert.Equal(9f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
        SimTestHelpers.Disconnect(sim);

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
        SimTestHelpers.Seconds(sim, 80.5);

        sim.TryDestroyBuilding(mine.Id);

        Assert.Equal(65f, SimTestHelpers.Stock(sim, ResourceType.IronOre));
    }

    [Fact]
    public void StorageBuildings_CountOnlyOnline()
    {
        Simulation sim = EmptyMap();
        Building farm = sim.Debug.PlaceBuilding(BuildingType.TankFarm, SimTestHelpers.FarX, SimTestHelpers.FarZ, Facing.North);
        Assert.Equal(0f, sim.StorageLimit(ResourceType.CrudeOil));

        SimTestHelpers.Connect(sim, farm.Position.X, farm.Position.Z);

        Assert.Equal(300f, sim.StorageLimit(ResourceType.CrudeOil));
    }

    [Fact]
    public void WouldBeOnline_TellsThePlacementGhostWhetherASpotIsConnected()
    {
        Simulation sim = EmptyMap();
        Building hq = SimTestHelpers.Hq(sim);

        Assert.True(sim.WouldBeOnline(BuildingType.Smelter, 50, 12, Facing.North));
        Assert.False(sim.WouldBeOnline(BuildingType.Smelter, 4, 84, Facing.North));
        Assert.True(sim.WouldBeOnline(BuildingType.SmallHub, 30, 6, Facing.North));
        Assert.Same(hq, sim.WouldJoin(BuildingType.SmallHub, 30, 6, Facing.North));
        Assert.False(sim.WouldBeOnline(BuildingType.SmallHub, 2, 188, Facing.North));
        Assert.True(sim.WouldBeOnline(BuildingType.Relay, 50, 50, Facing.North));
        Assert.False(sim.WouldBeOnline(BuildingType.Outpost, 2, 82, Facing.North));
    }
}
