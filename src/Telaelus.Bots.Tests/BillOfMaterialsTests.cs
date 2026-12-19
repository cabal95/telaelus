using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Bots.Planning;
using Telaelus.Sim.Planets.Buildings;
using Telaelus.Sim.Planets.Research;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

public class BillOfMaterialsTests
{
    private static BillOfMaterials Bom(string goal, params ResourceType[] preferred)
    {
        return BillOfMaterials.For(Goal.Parse(goal), new InputPreferences(preferred));
    }

    private static int CountOf(BillOfMaterials bom, BuildingType type, int level = 1)
    {
        return bom.Buildings.FirstOrDefault(b => b.Type == type && b.Level == level)?.Count ?? 0;
    }

    private static BomRaw? RawOf(BillOfMaterials bom, ResourceType type)
    {
        return bom.Raw.FirstOrDefault(r => r.Resource == type);
    }

    [Fact]
    public void TenIronMatchesTheHandCount()
    {
        BillOfMaterials bom = Bom("item:Iron:10");

        Assert.Equal(
            new[]
            {
                BuildingType.Mine,
                BuildingType.LumberCamp,
                BuildingType.Smelter
            },
            bom.Buildings.Select(b => b.Type).ToArray());
        Assert.All(bom.Buildings, b => Assert.Equal(1, b.Count));
        Assert.Empty(bom.Projects);

        // The goal: 10 Iron Ore. Buildings: Mine 25 Wood 15 Stone, Lumber Camp 10 Wood, Smelter 40
        // Stone 15 Wood. Fuel: 10 cycles of 16 s at Coal's 1.3 speed over its 40 s burn is 3.08: 4.
        Assert.Equal(new BomRaw(ResourceType.Wood, "Wood", 0, 50, 0, 0), RawOf(bom, ResourceType.Wood));
        Assert.Equal(new BomRaw(ResourceType.Stone, "Stone", 0, 55, 0, 0), RawOf(bom, ResourceType.Stone));
        Assert.Equal(new BomRaw(ResourceType.IronOre, "Iron Ore", 10, 0, 0, 0), RawOf(bom, ResourceType.IronOre));
        Assert.Equal(new BomRaw(ResourceType.Coal, "Coal", 0, 0, 0, 4), RawOf(bom, ResourceType.Coal));
        Assert.Equal(4, bom.Raw.Count);
    }

    [Fact]
    public void LaunchNeedsTheWholeChain()
    {
        BillOfMaterials bom = Bom("launch");

        Assert.Equal(1, CountOf(bom, BuildingType.Shipyard));
        Assert.Equal(1, CountOf(bom, BuildingType.AssemblyPlant));
        Assert.Equal(1, CountOf(bom, BuildingType.Mine, 2));
        Assert.Equal(1, CountOf(bom, BuildingType.Smelter, 3));
        Assert.Equal(1, CountOf(bom, BuildingType.Kiln, 3));
        var projects = new[]
        {
            ResearchProject.Computers,
            ResearchProject.Electronics,
            ResearchProject.SteelWorks,
            ResearchProject.PoweredMining,
            ResearchProject.ElectricSmelting,
            ResearchProject.TileFiring,
            ResearchProject.Cement
        };
        foreach (ResearchProject project in projects)
        {
            Assert.Contains(bom.Projects, p => p.Project == project);
        }

        // 500 Rocket Fuel is over one Tank Farm's 300; the Shipyard's cost is over the HQ's 150 Cargo.
        Assert.True(CountOf(bom, BuildingType.TankFarm) >= 1);
        Assert.True(CountOf(bom, BuildingType.Warehouse) >= 1);
    }

    [Fact]
    public void SteelTakesCoalUnlessCharcoalIsPreferred()
    {
        BillOfMaterials coal = Bom("item:Steel:10");
        Assert.Equal(0, CountOf(coal, BuildingType.Kiln));
        Assert.Contains(coal.Items, i => i.Resource == ResourceType.Steel && i.Inputs.Contains("1 Coal (or Charcoal)"));
        Assert.NotNull(RawOf(coal, ResourceType.Coal));

        BillOfMaterials charcoal = Bom("item:Steel:10", ResourceType.Charcoal);
        Assert.Equal(1, CountOf(charcoal, BuildingType.Kiln));
        Assert.Null(RawOf(charcoal, ResourceType.Coal));
        Assert.Contains(charcoal.Items, i => i.Resource == ResourceType.Steel && i.Inputs.Contains("1 Charcoal (or Coal)"));
        Assert.Contains(charcoal.Items, i => i.Resource == ResourceType.Iron && i.Inputs.Contains("fuel Charcoal"));
        BomItem made = charcoal.Items.Single(i => i.Resource == ResourceType.Charcoal);
        Assert.Equal("Charcoal Kiln", made.Maker);
        Assert.True(RawOf(charcoal, ResourceType.Wood)!.Total >= 2 * made.Cycles);
    }

    [Theory]
    [InlineData("launch")]
    [InlineData("tier:2")]
    [InlineData("tier:4")]
    [InlineData("item:Steel:100")]
    [InlineData("building:Shipyard")]
    public void RawRowsAreWholeAndAddUp(string goal)
    {
        foreach (BomRaw raw in Bom(goal).Raw)
        {
            foreach (double part in new[]
                {
                    raw.Goal,
                    raw.Buildings,
                    raw.Research,
                    raw.Fuel
                })
            {
                Assert.True(part >= 0, $"{raw.Name} has a negative column");
                Assert.Equal(Math.Floor(part), part);
            }
            Assert.Equal(raw.Goal + raw.Buildings + raw.Research + raw.Fuel, raw.Total);
        }
    }

    [Theory]
    [InlineData("launch")]
    [InlineData("tier:4")]
    public void PrerequisitesComeFirst(string goal)
    {
        var seen = new HashSet<ResearchProject>();
        foreach (BomProject project in Bom(goal).Projects)
        {
            Assert.All(ResearchDefs.For(project.Project).Prerequisites, prerequisite => Assert.Contains(prerequisite, seen));
            seen.Add(project.Project);
        }
    }

    [Fact]
    public void TierTwoNeedsSteelWorksAndItsGlass()
    {
        BillOfMaterials bom = Bom("tier:2");
        Assert.Contains(bom.Projects, p => p.Project == ResearchProject.SteelWorks);
        Assert.Equal(1, CountOf(bom, BuildingType.Glassworks));
        Assert.Equal(1, CountOf(bom, BuildingType.SandPit));
        Assert.Equal(0, CountOf(bom, BuildingType.SandCollector));
        Assert.Equal(1, CountOf(bom, BuildingType.ResearchLab));
    }

    [Fact]
    public void RunsAreIdentical()
    {
        Assert.Equal(BomReport.Json(Bom("launch")), BomReport.Json(Bom("launch")));
    }
}
