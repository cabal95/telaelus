using System.Collections.Generic;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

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
    public void A6x6Mine_ReachesAField8CellsPastItsWall_ButNot12()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        // The Mine covers x 38..43; its east wall is at x 44 and its center 41. Map cell 13 starts at
        // x 52 (11 from the center, inside its 14 radius); map cell 14 at x 56 (15, outside).
        ResourceField near = sim.Debug.PlaceField(ResourceType.IronOre, 13, 10);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 38, 38);
        SimTestHelpers.Ticks(sim, 2);
        Assert.Same(near, SimTestHelpers.OnlyWorked(mine));

        sim.Debug.RemoveField(13, 10);
        sim.Debug.PlaceField(ResourceType.IronOre, 14, 10);
        SimTestHelpers.Ticks(sim, 2);
        Assert.Null(SimTestHelpers.OnlyWorked(mine));
    }

    [Fact]
    public void ExtendedReach_WidensABuiltMinesWorkRadius_ByItsPart()
    {
        var sim = new Simulation();
        sim.Debug.ResetToEmptyMap();
        // 15 from the Mine's center: past its 14, inside 17.5 (+25%).
        ResourceField far = sim.Debug.PlaceField(ResourceType.IronOre, 14, 10);
        Building mine = SimTestHelpers.PlaceOnline(sim, BuildingType.Mine, 38, 38);
        SimTestHelpers.Ticks(sim, 2);
        Assert.Null(SimTestHelpers.OnlyWorked(mine));

        sim.Debug.SetResearchProgress(ResearchProject.ExtendedReach1, 1e9f);
        SimTestHelpers.Ticks(sim, 2);

        Assert.Equal(17.5f, sim.WorkRadius(mine.Def));
        Assert.Same(far, SimTestHelpers.OnlyWorked(mine));

        sim.Debug.SetResearchProgress(ResearchProject.ExtendedReach2, 1e9f);
        Assert.Equal(21f, sim.WorkRadius(mine.Def));
        Assert.Equal(12f, sim.WorkRadius(BuildingDefs.For(BuildingType.OilWell)));
    }
}
