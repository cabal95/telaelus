using Telaelus.Bots.Bot;
using Telaelus.Bots.Run;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Bots.Tests;

public class CrossingTests
{
    private const float Plenty = 5000f;

    // The empty map is 24 x 24 map cells with its HQ at the north edge (map cells 21 to 23, 0 to 4);
    // the player starts beside it.
    private const int WallZ = 6;

    /// <summary>
    /// The empty map with wood, stone and limestone on the HQ's side of a strip of shallow water at
    /// <see cref="WallZ"/>, and Iron Ore and Coal beyond it. The strip runs from x 0 to
    /// <paramref name="wallEndX"/>; at 23 it reaches the map edge and walls the map in two. (A river
    /// cannot wall a map: its upstream end leaves a bank to walk past, as a source does.)
    /// </summary>
    private static Simulation Divided(int wallEndX = 23)
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(72f, 14f);
        sim.Debug.PlaceField(ResourceType.Wood, 17, 1, Plenty);
        sim.Debug.PlaceField(ResourceType.Wood, 14, 3, Plenty);
        sim.Debug.PlaceField(ResourceType.Stone, 19, 4, Plenty);
        sim.Debug.PlaceField(ResourceType.Limestone, 11, 2, Plenty);
        sim.Debug.PlaceField(ResourceType.IronOre, 16, 11, Plenty);
        sim.Debug.PlaceField(ResourceType.Coal, 19, 12, Plenty);
        for (int x = 0; x <= wallEndX; x++)
        {
            sim.Debug.SetTerrain(x, WallZ, TerrainType.ShallowWater);
        }
        return sim;
    }

    private static RunSpec Spec(string goal)
    {
        return new RunSpec(Goal.Parse(goal), 1, 1, MaxHours: 3);
    }

    [Fact]
    public void WaterBetweenTheBotAndWhatItNeedsIsBridged()
    {
        RunReport report = BotRun.Play(Spec("item:Iron:10"), () => Divided());

        Assert.True(report.Outcome == RunOutcome.Reached, $"{report.Outcome} at {report.GameSeconds:0} s: {report.Blocker}");
        Assert.True(report.Bridges >= 1);
        Assert.Contains(report.Milestones, m => m.Name == "Built Bridge");
        Assert.Empty(report.RefusedDetails);
    }

    [Fact]
    public void WaterWithAWayRoundIsWalkedRound()
    {
        RunReport report = BotRun.Play(Spec("item:Iron:10"), () => Divided(wallEndX: 19));

        Assert.True(report.Outcome == RunOutcome.Reached, $"{report.Outcome} at {report.GameSeconds:0} s: {report.Blocker}");
        Assert.Equal(0, report.Bridges);
    }

    [Fact]
    public void ACrossingIsFoundOverWaterThatWallsTheMap()
    {
        Simulation sim = Divided();

        Assert.NotNull(Crossing.Find(sim, (16, 11)));
    }
}
