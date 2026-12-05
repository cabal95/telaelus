using Telaelus.Bots.Run;
using Telaelus.Sim;

namespace Telaelus.Bots.Tests;

public class CrossingTests
{
    private const float Plenty = 5000f;

    // The empty map is 16 x 16 map cells with its HQ at the north edge (map cells 13 to 15, 0 to 1);
    // the player starts beside it.
    private const int WallZ = 6;

    /// <summary>
    /// The empty map with wood, stone and limestone on the HQ's side of a strip of shallow water at
    /// <see cref="WallZ"/>, and Iron Ore and Coal beyond it. The strip runs from x 0 to
    /// <paramref name="wallEndX"/>; at 15 it reaches the map edge and walls the map in two. (A river
    /// cannot wall a map: its upstream end leaves a bank to walk past, as a source does.)
    /// </summary>
    private static Simulation Divided(int wallEndX = 15)
    {
        var sim = new Simulation(WorldSettings.Empty);
        sim.Debug.TeleportPlayer(40f, 14f);
        sim.Debug.PlaceField(ResourceType.Wood, 9, 1, Plenty);
        sim.Debug.PlaceField(ResourceType.Wood, 6, 3, Plenty);
        sim.Debug.PlaceField(ResourceType.Stone, 11, 4, Plenty);
        sim.Debug.PlaceField(ResourceType.Limestone, 3, 2, Plenty);
        sim.Debug.PlaceField(ResourceType.IronOre, 8, 11, Plenty);
        sim.Debug.PlaceField(ResourceType.Coal, 11, 12, Plenty);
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
        RunReport report = BotRun.Play(Spec("item:Iron:10"), () => Divided(wallEndX: 11));

        Assert.True(report.Outcome == RunOutcome.Reached, $"{report.Outcome} at {report.GameSeconds:0} s: {report.Blocker}");
        Assert.Equal(0, report.Bridges);
    }
}
