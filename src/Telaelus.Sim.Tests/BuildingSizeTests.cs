using System.Collections.Generic;

namespace Telaelus.Sim.Tests;

public class BuildingSizeTests
{
    private static readonly Dictionary<BuildingType, (int Width, int Depth)> Custom = new()
    {
        [BuildingType.Hq] = (10, 16),
        [BuildingType.Shipyard] = (12, 20),
        [BuildingType.SmallHub] = (4, 4),
        [BuildingType.Relay] = (4, 4)
    };

    [Fact]
    public void EveryBuilding_IsAStandardSquare_OrOneOfTheFourCustomSizes()
    {
        foreach ((BuildingType type, int level) in BuildingDefs.AllLevels())
        {
            (int width, int depth) = BuildingDefs.For(type, level).Footprint(Facing.North);
            if (Custom.TryGetValue(type, out (int Width, int Depth) custom))
            {
                Assert.Equal(custom, (width, depth));
            }
            else
            {
                Assert.Equal(width, depth);
                Assert.Contains(width, new[] { 6, 8, 10 });
            }
        }
    }

    [Fact]
    public void A6x6Mine_ReachesAField4CellsPastItsWall_ButNot8()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        // The Mine covers x 38..43; its east wall is at x 44 and its center 41.
        ResourceField near = sim.Debug.PlaceField(ResourceType.IronOre, 12, 10);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 38, 38);
        SimTestHelpers.Ticks(sim, 2);
        Assert.Same(near, mine.CurrentField);

        sim.Debug.RemoveField(12, 10);
        sim.Debug.PlaceField(ResourceType.IronOre, 13, 10);
        SimTestHelpers.Ticks(sim, 2);
        Assert.Null(mine.CurrentField);
    }
}
