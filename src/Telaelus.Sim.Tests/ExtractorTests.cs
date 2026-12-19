using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

public class ExtractorTests
{
    // A Mine anchored here (center 47, 36) has Ore (10, 9) 3 away and
    // Ore (11, 10) 4 away, both within its 7-unit work radius.
    private const int NearOreX = 44;
    private const int NearOreZ = 33;

    [Fact]
    public void ALevel1Extractor_IsTheBase_TheLevelsFaster_AndThePlayerFasterByHand()
    {
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            BuildingDef def = BuildingDefs.For(type, level);
            if (def.IsExtractor)
            {
                Assert.True((level switch { 2 => 1.75f, 3 => 2.15f, _ => 1f }) == def.Speed, def.Name);
            }
        }
        Assert.Equal(4f / 3f, Simulation.HandGatherSpeed);
    }

    [Fact]
    public void Mine_WorksTheNearestOreFieldInRange_OneUnitAtATime()
    {
        var sim = new Simulation();
        SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, NearOreX, NearOreZ);
        Building mine = Assert.Single(SimTestHelpers.Placed(sim));

        // Iron Ore's gather time is 8 s; a level 1 Mine takes twice it, 16 s (6 s by hand, at +33%).
        SimTestHelpers.Seconds(sim, 15.9);
        Assert.Same(SimTestHelpers.FieldAtMapCell(sim, 10, 9), SimTestHelpers.OnlyWorked(mine));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));

        SimTestHelpers.Seconds(sim, 0.2);
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
    }

    [Fact]
    public void Mine_MovesToTheNextFieldWhenOneDepletes()
    {
        var sim = new Simulation();
        ResourceField first = SimTestHelpers.FieldAtMapCell(sim, 10, 9);
        ResourceField second = SimTestHelpers.FieldAtMapCell(sim, 11, 10);
        sim.Debug.SetFieldAmount(10, 9, 2f);
        SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, NearOreX, NearOreZ);
        Building mine = Assert.Single(SimTestHelpers.Placed(sim));

        // Two units empty the first field at 32 s; the next unit comes from the second at 48 s.
        SimTestHelpers.Seconds(sim, 48.2);

        Assert.True(first.Depleted);
        Assert.DoesNotContain(first, sim.Fields);
        Assert.Same(second, SimTestHelpers.OnlyWorked(mine));
        Assert.Equal(349f, second.Amount);
        Assert.Equal(3f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
    }

    [Fact]
    public void Mine_IdlesWithNoFieldInRange()
    {
        var sim = new Simulation();
        SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, SimTestHelpers.ClearX, SimTestHelpers.ClearZ);
        Building mine = Assert.Single(SimTestHelpers.Placed(sim));

        SimTestHelpers.Seconds(sim, 9.0);

        Assert.Null(SimTestHelpers.OnlyWorked(mine));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
    }

    [Fact]
    public void LumberCamp_IgnoresOreFields()
    {
        var sim = new Simulation();
        SimTestHelpers.PlaceOnline(sim, BuildingType.LumberCamp, NearOreX, NearOreZ);
        Building camp = Assert.Single(SimTestHelpers.Placed(sim));

        SimTestHelpers.Seconds(sim, 9.0);

        Assert.Null(SimTestHelpers.OnlyWorked(camp));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.Wood));
    }

    [Fact]
    public void TwoMines_ShareAField()
    {
        var sim = new Simulation();
        ResourceField field = SimTestHelpers.FieldAtMapCell(sim, 10, 9);
        SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, NearOreX, NearOreZ);
        // Center (53, 29): the Ore 11 away is the only field it reaches.
        SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 50, 26);

        SimTestHelpers.Seconds(sim, 16.1);

        // One unit each.
        Assert.Equal(348f, field.Amount);
        Assert.Equal(2f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
    }

    [Fact]
    public void AMine_WorksTheCommonNewDeposits_AndADrillRigThePreciousOnes()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        sim.Debug.PlaceField(ResourceType.Limestone, 5, 5);
        sim.Debug.PlaceField(ResourceType.Crystals, 10, 5);
        Building mine = sim.Debug.PlaceBuilding(BuildingType.Mine, 22, 24, Facing.North);
        Building rig = sim.Debug.PlaceBuilding(BuildingType.Mine, 41, 24, Facing.North, 2);
        SimTestHelpers.Connect(sim, mine.Position.X, mine.Position.Z);
        SimTestHelpers.Connect(sim, rig.Position.X, rig.Position.Z);
        SimTestHelpers.Ticks(sim, 1);

        Assert.Equal(ResourceType.Limestone, SimTestHelpers.OnlyWorked(mine)?.Type);
        Assert.Equal(ResourceType.Crystals, SimTestHelpers.OnlyWorked(rig)?.Type);
        Assert.DoesNotContain(ResourceType.Crystals, BuildingDefs.For(BuildingType.Mine).Works);
    }
}
