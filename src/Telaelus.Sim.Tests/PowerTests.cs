using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class PowerTests
{
    private static Simulation EmptyMap()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        return sim;
    }

    /// <summary>
    /// Six Refineries (20 each), two Lumber Mills (10 each), and three Burner Generators (35 each) on
    /// Coal, around one Small Hub (center (46, 48), 57.4 from the HQ's, inside its 66 link) linked to
    /// the HQ, all online: 140 against 105.
    /// </summary>
    private static (Simulation Sim, Building[] Refineries, Building[] Mills) PoweredBlock()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 60f);
        var refineries = new Building[6];
        for (int i = 0; i < 6; i++)
        {
            refineries[i] = sim.Debug.PlaceBuilding(BuildingType.Refinery, 26 + 8 * i, 34, Facing.North);
        }
        Building[] mills =
        {
            sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 30, 52, Facing.North, 2),
            sim.Debug.PlaceBuilding(BuildingType.LumberCamp, 36, 52, Facing.North, 2)
        };
        SimTestHelpers.Burners(sim, 3, 54, 52);
        sim.Debug.PlaceBuilding(BuildingType.SmallHub, 44, 46, Facing.North);
        SimTestHelpers.Ticks(sim, 1);
        return (sim, refineries, mills);
    }

    [Fact]
    public void Brownout_RunsAtThreeQuarters_HoweverFarOver_AndPastAQuarterOverIsABlackout()
    {
        (Simulation sim, Building[] refineries, Building[] mills) = PoweredBlock();
        Assert.All(SimTestHelpers.Placed(sim), b => Assert.True(b.Online));

        // Demand counts the idle Refineries (no Crude Oil) as well: 140 / 105.
        Assert.Equal(105f, sim.Capacity(CapacityType.Power).Supply);
        Assert.Equal(140f, sim.Capacity(CapacityType.Power).Demand);
        Assert.Equal(CapacityState.Blackout, sim.Capacity(CapacityType.Power).State);
        Assert.Equal(0f, sim.Capacity(CapacityType.Power).Speed);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Blackout: Power"), sim.BuildingStatusOf(mills[0]));

        sim.SetBuildingEnabled(refineries[0].Id, false);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(CapacityState.Brownout, sim.Capacity(CapacityType.Power).State);
        // 120 / 105 and then 110 / 105: three quarters speed either way.
        Assert.Equal(Simulation.BrownoutSpeed, sim.Capacity(CapacityType.Power).Speed);
        Assert.Equal(0.75f, Simulation.BrownoutSpeed);

        sim.SetBuildingEnabled(mills[0].Id, false);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(CapacityState.Brownout, sim.Capacity(CapacityType.Power).State);
        Assert.Equal(0.75f, sim.Capacity(CapacityType.Power).Speed);

        sim.SetBuildingEnabled(refineries[1].Id, false);
        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(CapacityState.Normal, sim.Capacity(CapacityType.Power).State);
        Assert.Equal(1f, sim.Capacity(CapacityType.Power).Speed);
    }

    [Fact]
    public void OfflineBuildings_NeitherDrawNorSupply()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 10f);
        Building deep = sim.Debug.PlaceBuilding(BuildingType.Mine, SimTestHelpers.FarX, SimTestHelpers.FarZ, Facing.North, 2);
        Building burner = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, SimTestHelpers.FarX + 6, SimTestHelpers.FarZ, Facing.North);
        SimTestHelpers.Ticks(sim, 1);

        Assert.Equal(0f, sim.Capacity(CapacityType.Power).Supply);
        Assert.Equal(0f, sim.Capacity(CapacityType.Power).Demand);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "No Power: offline"), sim.BuildingStatusOf(deep));
        // Offline it cannot reach storage for fuel either.
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Offline: supplies nothing"), sim.BuildingStatusOf(burner));
    }

    [Fact]
    public void ABurnerGenerator_BurnsWheneverItIsOn_BestFuelFirst_AndAUnitBurningIsSpent()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 1f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 2f);
        Building burner = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 50, 14, Facing.North);
        Assert.True(burner.Online);
        SimTestHelpers.Ticks(sim, 1);

        // Nothing draws power, yet it burns: Best takes the Coal (40 s) before the Wood (10 s).
        Assert.Equal(ResourceType.Coal, burner.Burning);
        Assert.Equal(35f, sim.Capacity(CapacityType.Power).Supply);
        SimTestHelpers.Seconds(sim, 40.5);
        Assert.Equal(ResourceType.Wood, burner.Burning);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Wood));

        // Switched off, it stops burning.
        sim.SetBuildingEnabled(burner.Id, false);
        float left = burner.BurnLeft;
        SimTestHelpers.Seconds(sim, 5.0);
        Assert.Equal(left, burner.BurnLeft);
        Assert.Equal(0f, sim.Capacity(CapacityType.Power).Supply);

        // Destroyed, the half-burned unit is not returned.
        sim.TryDestroyBuilding(burner.Id);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Wood));
    }

    [Fact]
    public void AFuelChoice_BurnsOnlyThatFuel()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 1f);
        sim.Debug.SeedStockpile(ResourceType.Wood, 1f);
        Building burner = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 50, 14, Facing.North);
        Assert.True(sim.SetFuelChoice(burner.Id, ResourceType.Wood));
        Assert.False(sim.SetFuelChoice(burner.Id, ResourceType.Iron));

        SimTestHelpers.Ticks(sim, 1);
        Assert.Equal(ResourceType.Wood, burner.Burning);
        Assert.Equal(ResourceType.Coal, sim.BestFuelAt(burner));

        // When the Wood burns out it waits rather than touching the Coal.
        SimTestHelpers.Seconds(sim, 11.0);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Coal));
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for fuel"), sim.BuildingStatusOf(burner));
    }

    [Fact]
    public void TheSmelter_RunsOnlyWhileFuelBurns()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 5f);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 48, 14, Facing.North);
        SimTestHelpers.Order(sim, smelter);
        Assert.True(smelter.Online);
        SimTestHelpers.Seconds(sim, 5.0);

        Assert.False(smelter.Crafting);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for fuel"), sim.BuildingStatusOf(smelter));

        // One Wood burns 10 s: the cycle gets 10 of its 16 s, then waits for fuel.
        sim.Debug.SeedStockpile(ResourceType.Wood, 1f);
        SimTestHelpers.Seconds(sim, 14.0);
        Assert.True(smelter.Crafting);
        Assert.Equal(10f, smelter.Progress, 1);
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Waiting for fuel"), sim.BuildingStatusOf(smelter));

        sim.Debug.SeedStockpile(ResourceType.Wood, 1f);
        SimTestHelpers.Seconds(sim, 6.5);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Iron));
    }

    [Theory]
    [InlineData(ResourceType.Wood, 16.0)]
    [InlineData(ResourceType.Charcoal, 16.0 / 1.15)]
    [InlineData(ResourceType.Coal, 16.0 / 1.3)]
    public void ABetterFuel_RunsASmelterFaster(ResourceType fuel, double cycle)
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.IronOre, 1f);
        sim.Debug.SeedStockpile(fuel, 2f);
        Building smelter = sim.Debug.PlaceBuilding(BuildingType.Smelter, 48, 14, Facing.North);
        Assert.True(sim.SetFuelChoice(smelter.Id, fuel));
        SimTestHelpers.Order(sim, smelter);

        SimTestHelpers.Seconds(sim, cycle - 0.2);
        Assert.Equal(0f, SimTestHelpers.Stock(sim, ResourceType.Iron));
        SimTestHelpers.Seconds(sim, 0.4);
        Assert.Equal(1f, SimTestHelpers.Stock(sim, ResourceType.Iron));
    }

    [Fact]
    public void ABetterFuel_GivesABurnerGeneratorNoMorePower()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 1f);
        Building burner = sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 50, 14, Facing.North);
        SimTestHelpers.Ticks(sim, 1);

        Assert.Equal(ResourceType.Coal, burner.Burning);
        Assert.Equal(1f, Simulation.FuelSpeed(burner));
        Assert.Equal(35f, sim.Capacity(CapacityType.Power).Supply);
    }

    [Fact]
    public void ADeepMine_GathersAtItsSpeed_ScaledByPower()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SeedStockpile(ResourceType.Coal, 5f);
        sim.Debug.PlaceField(ResourceType.IronOre, 11, 4, 100f);
        Building deep = sim.Debug.PlaceBuilding(BuildingType.Mine, 48, 13, Facing.North, 2);
        sim.Debug.PlaceBuilding(BuildingType.BurnerGenerator, 54, 13, Facing.North);
        Assert.True(deep.Online);

        // Iron Ore takes 16 s at a level 1 Mine; at the Deep Mine's 215% that is 7.4 s a unit: 3 units in 23 s.
        SimTestHelpers.Seconds(sim, 23.0);

        Assert.Equal(3f, deep.Output[ResourceType.IronOre]);
    }

    /// <summary>
    /// A river flowing South through map cells (4, 4) to (4, 6): fine cells x 16..19, z 16..27,
    /// its channel the middle two (x 17..18) and a bank cell either side.
    /// </summary>
    private static Simulation RiverMap()
    {
        Simulation sim = EmptyMap();
        for (int z = 4; z <= 6; z++)
        {
            sim.Debug.SetFeature(4, z, MapFeature.River, Facing.South);
        }
        return sim;
    }

    [Fact]
    public void AWaterWheel_StandsOnTheBank_FacingTheRiver()
    {
        Simulation sim = RiverMap();

        // East bank, front edge at x 19 facing West onto the channel at x 18; west bank facing East.
        Assert.True(sim.CanPlace(BuildingType.WaterWheel, 19, 18, Facing.West));
        Assert.True(sim.CanPlace(BuildingType.WaterWheel, 11, 18, Facing.East));
        // Facing away from the river, along it, or across it as the old wheel stood.
        Assert.False(sim.CanPlace(BuildingType.WaterWheel, 19, 18, Facing.East));
        Assert.False(sim.CanPlace(BuildingType.WaterWheel, 19, 18, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.WaterWheel, 15, 19, Facing.North));
        Assert.False(sim.CanPlace(BuildingType.WaterWheel, 39, 39, Facing.North));

        Building wheel = sim.Debug.PlaceBuilding(BuildingType.WaterWheel, 19, 18, Facing.West);
        SimTestHelpers.Connect(sim, 22f, 21f);
        SimTestHelpers.Ticks(sim, 1);
        Assert.True(wheel.Online);
        Assert.Equal(10f, sim.Capacity(CapacityType.Power).Supply);
    }

    [Fact]
    public void AWaterWheel_DoesNotFaceStillWater_AsAPumpDoes()
    {
        Simulation sim = EmptyMap();
        sim.Debug.SetTerrain(5, 5, TerrainType.ShallowWater);

        // Map cell (5, 5) is fine cells 20..23; a footprint at x 24..29 faces it West.
        Assert.True(sim.CanPlace(BuildingType.WaterPump, 24, 20, Facing.West));
        Assert.False(sim.CanPlace(BuildingType.WaterWheel, 24, 20, Facing.West));
    }

    [Fact]
    public void AWheelAcrossTheRiver_InAnOlderSave_IsRemovedOnLoad_WithItsCostBack()
    {
        Simulation sim = RiverMap();
        Building kept = sim.Debug.PlaceBuilding(BuildingType.WaterWheel, 19, 18, Facing.West);
        Building stranded = sim.Debug.PlaceBuilding(BuildingType.WaterWheel, 11, 18, Facing.East);
        SaveData save = sim.Save();
        // Where the old wheel stood: across map cell (4, 5), its middle strip on the channel.
        BuildingData old = save.Buildings.Single(b => b.Id == stranded.Id);
        old.AnchorX = 15;
        old.AnchorZ = 19;
        old.Facing = Facing.North;
        float wood = sim.Stockpile.GetValueOrDefault(ResourceType.Wood);
        float stone = sim.Stockpile.GetValueOrDefault(ResourceType.Stone);

        Simulation loaded = Simulation.FromSave(save);
        var heard = new List<SimEvent>();
        loaded.Happened += heard.Add;
        SimTestHelpers.Ticks(loaded, 1);

        Assert.NotNull(loaded.BuildingById(kept.Id));
        Assert.Null(loaded.BuildingById(stranded.Id));
        Assert.Equal(wood + 40f, loaded.Stockpile.GetValueOrDefault(ResourceType.Wood));
        Assert.Equal(stone + 20f, loaded.Stockpile.GetValueOrDefault(ResourceType.Stone));
        SimEvent removed = Assert.Single(heard, e => e.Kind == SimEventKind.BuildingsRemoved);
        Assert.Equal(BuildingType.WaterWheel, removed.Building);
        Assert.Equal(1, removed.Count);
        // The cells it stood on are free again.
        Assert.True(loaded.CanPlace(BuildingType.WaterWheel, 11, 18, Facing.East));
    }
}
