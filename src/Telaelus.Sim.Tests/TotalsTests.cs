using System.Collections.Generic;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class TotalsTests
{
    [Fact]
    public void AnExtractorsUnits_CountAsGathered()
    {
        var sim = new Simulation();
        // This Mine works Iron Ore at (10, 9), 16 s a unit.
        SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 44, 33);

        SimTestHelpers.Seconds(sim, 32.2);

        Assert.Equal(new Dictionary<ResourceType, float> { [ResourceType.IronOre] = 2f }, sim.Gathered);
        Assert.Empty(sim.Made);
    }

    [Fact]
    public void ASmeltersCycles_CountAsMade_AndItsFuelAsBurned()
    {
        var sim = new Simulation();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 10f);
        sim.Debug.SeedStockpile(ResourceType.Coal, 5f);
        SimTestHelpers.Order(sim, sim.Debug.PlaceBuilding(BuildingType.Smelter, SimTestHelpers.ClearX, SimTestHelpers.ClearZ, Facing.North));

        // Two 16 s cycles finish in a little over 33 s, on the one unit of Coal (40 s) taken at the start.
        SimTestHelpers.Ticks(sim, 1000);

        Assert.Equal(new Dictionary<ResourceType, float> { [ResourceType.Iron] = 2f }, sim.Made);
        Assert.Equal(new Dictionary<ResourceType, float> { [ResourceType.Coal] = 1f }, sim.Burned);
        Assert.Empty(sim.Gathered);
    }
}
