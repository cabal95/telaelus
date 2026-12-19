using Godot;
using Telaelus.Bots.Bot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Generation;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Bots.Tests;

/// <summary>The explorer on the fogged empty map: 24 map cells square, the player at map cell (8, 8) seeing 6 cells around.</summary>
public class ExplorerTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void TheExplorer_LeavesTheFogOverALake_ForTheEdgeOfDryGround(int botSeed)
    {
        var sim = new Simulation(WorldSettings.Empty with
        {
            Fog = true
        });
        // A lake to the west, north and south, leaving dry ground only east (map cells x 6 up, z 6 to 10):
        // the fog past the shore is seen only across water, which no one walks.
        for (int x = 0; x < sim.MapWidth; x++)
        {
            for (int z = 0; z < sim.MapHeight; z++)
            {
                if (x <= 5 || z <= 5 || z >= 11)
                {
                    sim.Debug.SetTerrain(x, z, TerrainType.DeepWater);
                }
            }
        }
        var known = new KnownWorld(sim, sim.Player.Position);
        var explorer = new Explorer(new BotRandom(botSeed));

        Vector3? target = explorer.Next(sim, known, (8, 8), 320);

        Assert.NotNull(target);
        int cellX = Simulation.MapCellOf((int)target.Value.X);
        int cellZ = Simulation.MapCellOf((int)target.Value.Z);
        // On the dry ground's edge, or a shore cell touching it (seen from where the player stands).
        Assert.True(cellX >= 5 && cellZ >= 5 && cellZ <= 11, $"headed for map cell ({cellX}, {cellZ}), out over the lake");
        Assert.Null(explorer.TakeGivenUp());
    }
}
