using System.Linq;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Tests;

/// <summary>An extractor works one field of every type in its reach, sharing its speed among them.</summary>
public class SplitWorkTests
{
    // A Mine anchored here (center 15, 18) on the empty map reaches map cells (2, 4) 3 away,
    // (5, 4) 5 away, and (4, 6) 6 away.
    private const int MineX = 12;
    private const int MineZ = 15;

    private static (Simulation Sim, Building Mine) MineAmong(params (ResourceType Type, int MapX, int MapZ)[] fields)
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        foreach ((ResourceType type, int mapX, int mapZ) in fields)
        {
            sim.Debug.PlaceField(type, mapX, mapZ, 100f);
        }
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, MineX, MineZ);
        return (sim, mine);
    }

    [Fact]
    public void TwoTypes_EachGetHalfTheSpeed()
    {
        (Simulation sim, Building mine) = MineAmong((ResourceType.IronOre, 2, 4), (ResourceType.CopperOre, 5, 4));

        // Iron Ore and Copper Ore take 16 s a unit each at full speed, 32 s at half.
        SimTestHelpers.Seconds(sim, 31.8);
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
        Assert.Equal(0f, SimTestHelpers.Gathered(sim, ResourceType.CopperOre));

        SimTestHelpers.Seconds(sim, 0.4);
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.CopperOre));
        Assert.Equal(new[] { 0.5f, 0.5f }, sim.WorkShares(mine).Select(entry => entry.Share));
    }

    [Fact]
    public void AFullType_DropsOut_AndTheOthersShareItsPart()
    {
        (Simulation sim, Building mine) = MineAmong(
            (ResourceType.IronOre, 2, 4), (ResourceType.CopperOre, 5, 4), (ResourceType.Stone, 4, 6));
        mine.Output[ResourceType.Stone] = mine.Def.OutputBuffer;

        SimTestHelpers.Seconds(sim, 32.2);

        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.CopperOre));
        Assert.Equal(mine.Def.OutputBuffer, mine.Output[ResourceType.Stone]);
        Assert.Equal(
            new[] { (ResourceType.IronOre, 0.5f), (ResourceType.CopperOre, 0.5f), (ResourceType.Stone, 0f) },
            sim.WorkShares(mine).Select(entry => (entry.Field.Type, entry.Share)));
        Assert.Equal(new BuildingStatus(BuildingState.Working, null), sim.BuildingStatusOf(mine));
    }

    [Fact]
    public void TwoFieldsOfOneType_AreWorkedOneAtATime_AtFullSpeed()
    {
        (Simulation sim, Building mine) = MineAmong((ResourceType.IronOre, 2, 4), (ResourceType.IronOre, 5, 4));
        ResourceField near = SimTestHelpers.FieldAtMapCell(sim, 2, 4);

        SimTestHelpers.Seconds(sim, 16.2);

        Assert.Same(near, SimTestHelpers.OnlyWorked(mine));
        Assert.Equal(99f, near.Amount);
        Assert.Equal(100f, SimTestHelpers.FieldAtMapCell(sim, 5, 4).Amount);
        Assert.Equal(1f, SimTestHelpers.Gathered(sim, ResourceType.IronOre));
    }

    [Fact]
    public void EachResource_HasItsOwnBuffer()
    {
        (Simulation sim, Building mine) = MineAmong((ResourceType.IronOre, 2, 4), (ResourceType.CopperOre, 5, 4));
        float limit = mine.Def.OutputBuffer;
        mine.Output[ResourceType.IronOre] = limit;

        // Iron Ore's buffer is full, so Copper Ore has the whole speed, and room of its own.
        SimTestHelpers.Seconds(sim, 16.2);
        Assert.Equal(limit, mine.Output[ResourceType.IronOre]);
        Assert.Equal(1f, mine.Output[ResourceType.CopperOre]);

        mine.Output[ResourceType.CopperOre] = limit;
        Assert.Equal(new BuildingStatus(BuildingState.Idle, "Full: waiting for pickup"), sim.BuildingStatusOf(mine));
    }

    [Fact]
    public void AnOlderSavesOneField_LoadsAsItsTypesWorkedField_WithItsProgress()
    {
        (Simulation sim, Building mine) = MineAmong((ResourceType.IronOre, 2, 4));
        ResourceField field = SimTestHelpers.FieldAtMapCell(sim, 2, 4);
        SaveData save = sim.Save();
        BuildingData data = save.Buildings.Single(b => b.Id == mine.Id);
        data.WorkedFields.Clear();
        data.FieldProgress.Clear();
        data.CurrentField = field.Id;
        data.Progress = 10f;

        Simulation loaded = Simulation.FromSave(save);
        Building again = loaded.BuildingById(mine.Id)!;

        Assert.Equal(field.Id, again.WorkedFields[ResourceType.IronOre].Id);
        Assert.Equal(10f, again.FieldProgress[ResourceType.IronOre]);
        Assert.Equal(0f, again.Progress);
        // The unit's 6 s of work left finish at full speed.
        SimTestHelpers.Seconds(loaded, 6.2);
        Assert.Equal(1f, SimTestHelpers.Gathered(loaded, ResourceType.IronOre));
    }
}
