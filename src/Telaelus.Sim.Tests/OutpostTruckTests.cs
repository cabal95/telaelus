using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

/// <summary>
/// Trucks and Outposts: a Depot's trucks unload at the anchor it belongs to, and a collector is
/// left to its own anchor's Depot once that anchor has one online.
/// </summary>
public class OutpostTruckTests
{
    // The empty map's HQ center is (89, 10). The Outpost (8 x 8, facing North) stands in the
    // south-west corner, center (6, 86), linked home by a Relay at (52, 52). Its pad is 2.6 in
    // front of its center, toward -z.
    private const int HqDepotX = 46;
    private const int HqDepotZ = 14;

    private static (Simulation Sim, Building Outpost, Building Mine) OutpostMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        Building outpost = sim.Debug.PlaceBuilding(BuildingType.Outpost, 2, 82, Facing.North);
        sim.Debug.PlaceBuilding(BuildingType.Relay, 50, 50, Facing.North);
        // Covered by the Outpost (18 from its center), past the HQ's coverage (98 from its center).
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 24, 88, Facing.North);
        Assert.True(outpost.Online);
        Assert.Same(outpost, mine.Anchor);
        return (sim, outpost, mine);
    }

    /// <summary>A Depot the Outpost covers and the HQ does not (96 from the HQ's center).</summary>
    private static Building OutpostDepot(Simulation sim)
    {
        return sim.Debug.PlaceBuilding(BuildingType.Depot, 12, 72, Facing.North);
    }

    /// <summary>Steps until a truck has unloaded (its load gone after carrying one), or a limit passes.</summary>
    private static void UntilDelivered(Simulation sim, Truck truck)
    {
        bool carried = false;
        for (int i = 0; i < 30 * 400; i++)
        {
            sim.Step(SimTestHelpers.TickSeconds);
            carried |= truck.Amount > 0f;
            if (carried && truck.Amount == 0f)
            {
                return;
            }
        }
        Assert.Fail($"the truck never delivered (it is {truck.State})");
    }

    [Fact]
    public void ADepotByAnOutpost_UnloadsAtTheOutpostsPad_IntoTheNetworksStorage()
    {
        (Simulation sim, Building outpost, Building mine) = OutpostMap();
        Building depot = OutpostDepot(sim);
        mine.Output[ResourceType.Stone] = 15f;
        Truck truck = Assert.Single(sim.TrucksOf(depot));

        Assert.Same(outpost, depot.Anchor);
        Assert.Same(outpost, Simulation.DropOffOf(depot));
        bool onPad = false;
        for (int i = 0; i < 30 * 400 && SimTestHelpers.Stock(sim, ResourceType.Stone) < 15f; i++)
        {
            sim.Step(SimTestHelpers.TickSeconds);
            onPad |= truck.State == TruckState.Unloading && truck.Position.DistanceTo(Simulation.PadOf(outpost)) < 0.5f;
        }

        Assert.Same(outpost, truck.DropOff);
        Assert.True(onPad);
        Assert.Equal(15f, SimTestHelpers.Stock(sim, ResourceType.Stone));
    }

    [Fact]
    public void TheHqsDepot_HaulsAnOutpostsCollectors_UntilTheOutpostHasADepot()
    {
        (Simulation sim, Building outpost, Building mine) = OutpostMap();
        Building hqDepot = sim.Debug.PlaceBuilding(BuildingType.Depot, HqDepotX, HqDepotZ, Facing.North);
        Truck hqTruck = Assert.Single(sim.TrucksOf(hqDepot));
        mine.Output[ResourceType.Stone] = 15f;

        SimTestHelpers.Ticks(sim, 2);
        Assert.Same(mine, hqTruck.Target);
        UntilDelivered(sim, hqTruck);
        Assert.Same(SimTestHelpers.Hq(sim), hqTruck.DropOff);
        Assert.Equal(15f, SimTestHelpers.Stock(sim, ResourceType.Stone));

        // With a Depot of its own, the Outpost's collectors are left to it.
        Building local = OutpostDepot(sim);
        Truck localTruck = Assert.Single(sim.TrucksOf(local));
        mine.Output[ResourceType.Stone] = 15f;
        SimTestHelpers.Ticks(sim, 2);

        Assert.Same(mine, localTruck.Target);
        Assert.Null(hqTruck.Target);
    }

    [Fact]
    public void WhereCoverageOverlaps_ADepotBelongsToTheNearestAnchor()
    {
        (Simulation sim, Building outpost, _) = OutpostMap();
        // Its nearest point is inside both the HQ's 80 and the Outpost's 40; its center is 41 from
        // the Outpost's and 71.5 from the HQ's.
        Building depot = sim.Debug.PlaceBuilding(BuildingType.Depot, 33, 55, Facing.North);
        Building hq = SimTestHelpers.Hq(sim);

        Assert.True(Simulation.DistanceToFootprint(hq.Position, depot) <= 80f);
        Assert.True(Simulation.DistanceToFootprint(outpost.Position, depot) <= 40f);
        Assert.Same(outpost, Simulation.DropOffOf(depot));
    }

    [Fact]
    public void ATruckWhoseOutpostIsDestroyed_UnloadsAtTheHqInstead()
    {
        (Simulation sim, Building outpost, Building mine) = OutpostMap();
        Building depot = OutpostDepot(sim);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        mine.Output[ResourceType.Stone] = 15f;
        for (int i = 0; i < 30 * 200 && truck.State != TruckState.ToHq; i++)
        {
            sim.Step(SimTestHelpers.TickSeconds);
        }
        Assert.Equal(TruckState.ToHq, truck.State);
        Assert.Same(outpost, truck.DropOff);

        sim.TryDestroyBuilding(outpost.Id);
        UntilDelivered(sim, truck);

        Assert.Same(SimTestHelpers.Hq(sim), truck.DropOff);
        Assert.True(SimTestHelpers.Stock(sim, ResourceType.Stone) >= 15f);
    }

    [Fact]
    public void ATrucksDropOff_SurvivesASave()
    {
        (Simulation sim, Building outpost, Building mine) = OutpostMap();
        Building depot = OutpostDepot(sim);
        Truck truck = Assert.Single(sim.TrucksOf(depot));
        mine.Output[ResourceType.Stone] = 15f;
        for (int i = 0; i < 30 * 200 && truck.State != TruckState.ToHq; i++)
        {
            sim.Step(SimTestHelpers.TickSeconds);
        }

        var loaded = new Simulation();
        loaded.Load(sim.Save());

        Truck again = Assert.Single(loaded.Trucks);
        Assert.Equal(outpost.Id, again.DropOff?.Id);
        Assert.True(loaded.Buildings.Single(b => b.Id == outpost.Id).Online);
    }
}
