using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

/// <summary>Collectors work only on the HQ's network; what they hold stays collectable by hand.</summary>
public class CollectorNetworkTests
{
    // The empty map's HQ center is (89, 10), its coverage 80: the map's south-west corner is outside it.
    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        return sim;
    }

    /// <summary>A Lumber Camp beside a Wood field at map cell (2, 21), its footprint 103 units from the HQ's center.</summary>
    private static Building FarCamp(Simulation sim)
    {
        sim.Debug.PlaceField(ResourceType.Wood, 2, 21);
        return sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 13, 85, Facing.North);
    }

    [Fact]
    public void OfflineExtractors_MakeNothing_AndSaySo()
    {
        Simulation sim = EmptyMap();
        Building camp = FarCamp(sim);
        sim.Debug.PlaceField(ResourceType.Stone, 1, 18);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 9, 72, Facing.North);
        sim.Debug.PlaceField(ResourceType.CrudeOil, 6, 22);
        Building well = sim.Debug.PlaceBuilding(BuildingType.OilWell, 29, 89, Facing.North);

        SimTestHelpers.Seconds(sim, 60.0);

        foreach (Building building in new[] { camp, mine, well })
        {
            Assert.False(building.Online);
            Assert.Equal(0f, building.OutputCount);
            Assert.Equal(new BuildingStatus(BuildingState.Idle, "Offline: outside the network"), sim.BuildingStatusOf(building));
        }
    }

    [Fact]
    public void AHubBringsACollectorOnline_AndGoingOfflineDropsTheUnitInHand()
    {
        Simulation sim = EmptyMap();
        Building camp = FarCamp(sim);
        SimTestHelpers.Connect(sim, camp.Position.X, camp.Position.Z);
        Assert.True(camp.Online);

        SimTestHelpers.Seconds(sim, 2.0);
        Assert.True(camp.FieldProgress[ResourceType.Wood] > 0f);
        Assert.Equal(new BuildingStatus(BuildingState.Working, null), sim.BuildingStatusOf(camp));

        // Destroying its hub cuts it off.
        SimTestHelpers.Disconnect(sim);
        SimTestHelpers.Ticks(sim, 1);
        Assert.False(camp.Online);
        Assert.Empty(camp.FieldProgress);

        SimTestHelpers.Connect(sim, camp.Position.X, camp.Position.Z);
        SimTestHelpers.Seconds(sim, 10.0);
        Assert.True(camp.OutputCount >= 1f);
    }

    [Fact]
    public void AnOfflineCollectorsBuffer_CanStillBeCollectedByHand()
    {
        Simulation sim = EmptyMap();
        Building camp = FarCamp(sim);
        camp.Output[ResourceType.Wood] = 3f;

        SimTestHelpers.CollectByHand(sim, camp);

        Assert.Equal(3f, SimTestHelpers.Stock(sim, ResourceType.Wood));
        Assert.Equal(0f, camp.OutputCount);
    }

    [Fact]
    public void Trucks_ServeOnlyOnlineCollectors_AndTurnHomeWhenOneGoesOffline()
    {
        Simulation sim = EmptyMap();
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, 46, 14, Facing.North);
        Building camp = FarCamp(sim);
        camp.Output[ResourceType.Wood] = 15f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        SimTestHelpers.Seconds(sim, 10.0);
        Assert.Equal(TruckState.Parked, truck.State);

        SimTestHelpers.Connect(sim, camp.Position.X, camp.Position.Z);
        SimTestHelpers.Ticks(sim, 2);
        Assert.Equal(TruckState.ToCollector, truck.State);
        Assert.Same(camp, truck.Target);
        SimTestHelpers.Seconds(sim, 3.0);
        Assert.Equal(TruckState.ToCollector, truck.State);

        SimTestHelpers.Disconnect(sim);
        SimTestHelpers.Ticks(sim, 2);

        Assert.Equal(TruckState.ToDepot, truck.State);
        Assert.Null(truck.Target);
        Assert.Equal(15f, camp.OutputCount);
    }

    [Fact]
    public void TheNetworksReach_IsAnchorsHubsAndRelays()
    {
        BuildingDef hq = BuildingDefs.For(BuildingType.Hq);
        BuildingDef outpost = BuildingDefs.For(BuildingType.Outpost);
        Assert.Equal((80f, 180f, 4), (hq.CoverageRadius, hq.HubReach, hq.HubSlots));
        Assert.Equal((40f, 150f, 3), (outpost.CoverageRadius, outpost.HubReach, outpost.HubSlots));
        Assert.Equal(new[] { 32f, 44f, 56f }, new[] { 1, 2, 3 }.Select(level => BuildingDefs.For(BuildingType.SmallHub, level).CoverageRadius));
        Assert.Equal(180f, BuildingDefs.For(BuildingType.Relay).LinkRadius);
        Assert.Equal(0f, hq.LinkRadius);
    }
}
