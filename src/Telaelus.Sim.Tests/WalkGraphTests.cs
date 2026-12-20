using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Telaelus.Sim.Planets;
using Telaelus.Sim.Planets.Paths;

namespace Telaelus.Sim.Tests;

public class WalkGraphTests
{
    /// <summary>
    /// A ground for the graph alone: a walkable test per fine cell, roads at 1.5, and every map cell
    /// over the area explored. <see cref="FromRows"/> draws it as text, one character per fine cell
    /// (rows run along z, characters along x): <c>.</c> walkable, <c>#</c> blocked, <c>=</c> road.
    /// </summary>
    private sealed class FakeGround : IWalkGround
    {
        private readonly int _width;
        private readonly int _depth;
        private readonly Func<int, int, char> _cellAt;
        private readonly Dictionary<(int, int), char> _changed = new();

        public FakeGround(int width, int depth, Func<int, int, char> cellAt)
        {
            _width = width;
            _depth = depth;
            _cellAt = cellAt;
        }

        public static FakeGround FromRows(params string[] rows)
        {
            return new FakeGround(rows[0].Length, rows.Length, (x, z) => rows[z][x]);
        }

        public int CanWalkCalls { get; set; }

        public void Set(int x, int z, char cell)
        {
            _changed[(x, z)] = cell;
        }

        private char At(int x, int z)
        {
            if (x < 0 || z < 0 || x >= _width || z >= _depth)
            {
                return '#';
            }
            return _changed.TryGetValue((x, z), out char cell) ? cell : _cellAt(x, z);
        }

        public bool CanWalk(int x, int z)
        {
            CanWalkCalls++;
            return At(x, z) != '#';
        }

        public float SpeedAt(int x, int z)
        {
            return At(x, z) == '=' ? Simulation.RoadSpeed : 1f;
        }

        public float FastestSpeed => Simulation.RoadSpeed;

        public IEnumerable<(int MapX, int MapZ)> ExploredMapCells()
        {
            int fine = Simulation.FineCellsPerMapCell;
            for (int mx = 0; mx * fine < _width; mx++)
            {
                for (int mz = 0; mz * fine < _depth; mz++)
                {
                    yield return (mx, mz);
                }
            }
        }
    }

    private static Vector3 Center(int x, int z)
    {
        return new Vector3(x + 0.5f, 0f, z + 0.5f);
    }

    // Every step of a path is to a walkable neighbour, and it ends on the goal cell.
    private static void AssertWalkablePath(FakeGround ground, Vector3 from, List<Vector3>? path, int goalX, int goalZ)
    {
        Assert.NotNull(path);
        Assert.NotEmpty(path);
        (int px, int pz) = Simulation.CellAt(from.X, from.Z);
        foreach (Vector3 point in path)
        {
            (int x, int z) = Simulation.CellAt(point.X, point.Z);
            Assert.True(Math.Abs(x - px) <= 1 && Math.Abs(z - pz) <= 1, $"step from ({px}, {pz}) to ({x}, {z})");
            Assert.True(ground.CanWalk(x, z), $"({x}, {z}) is blocked");
            (px, pz) = (x, z);
        }
        Assert.Equal((goalX, goalZ), (px, pz));
    }

    [Fact]
    public void CellsJoinedByAWindingCorridor_ShareARegion_AndAWalledPocketDoesNot()
    {
        var ground = FakeGround.FromRows(
            ".......#",
            "######.#",
            ".......#",
            ".#######",
            "......##",
            "#####.#.",
            "......#.");
        var graph = new WalkGraph(ground);

        int start = graph.RegionOf(0, 0);
        Assert.NotEqual(0, start);
        Assert.Equal(start, graph.RegionOf(0, 6));
        Assert.NotEqual(start, graph.RegionOf(7, 6));
        Assert.NotEqual(0, graph.RegionOf(7, 6));
        Assert.Equal(0, graph.RegionOf(7, 0));
    }

    [Fact]
    public void OpeningTheGapInAWall_JoinsTheRegions_AndClosingItSplitsThem()
    {
        var ground = FakeGround.FromRows(
            "...#...",
            "...#...",
            "...#...",
            "...#...");
        var graph = new WalkGraph(ground);
        Assert.NotEqual(graph.RegionOf(0, 0), graph.RegionOf(6, 3));

        ground.Set(3, 2, '.');
        graph.CellsChanged(3, 2, 3, 2, opened: true);
        Assert.Equal(graph.RegionOf(0, 0), graph.RegionOf(6, 3));

        ground.Set(3, 2, '#');
        graph.CellsChanged(3, 2, 3, 2, opened: false);
        Assert.NotEqual(graph.RegionOf(0, 0), graph.RegionOf(6, 3));
    }

    [Fact]
    public void ClosingACellInOpenGround_KeepsOneRegion_WithoutARebuild()
    {
        var ground = new FakeGround(48, 48, (_, _) => '.');
        var graph = new WalkGraph(ground);
        int region = graph.RegionOf(0, 0);

        ground.Set(24, 24, '#');
        graph.CellsChanged(24, 24, 24, 24, opened: false);
        ground.CanWalkCalls = 0;

        Assert.Equal(graph.RegionOf(0, 0), graph.RegionOf(47, 47));
        Assert.Equal(region, graph.RegionOf(23, 24));
        Assert.Equal(0, graph.RegionOf(24, 24));
        // A rebuild would test every cell again.
        Assert.Equal(0, ground.CanWalkCalls);
    }

    [Fact]
    public void APath_TakesTheRoad_WhereThatIsFaster()
    {
        var ground = FakeGround.FromRows(
            "..............................",
            "..............................",
            "..............................",
            "..............................",
            "..............................",
            "..............................",
            "==============================");
        var graph = new WalkGraph(ground);

        Vector3 from = Center(0, 3);
        List<Vector3>? path = graph.Find(from, graph.ToCell(29, 3), ground.CanWalk).Path;

        AssertWalkablePath(ground, from, path, 29, 3);
        Assert.Contains(path!, p => Simulation.CellAt(p.X, p.Z).Z == 6);
    }

    [Fact]
    public void ATripPastTheSearchLimit_ArrivesByLegs()
    {
        // A wall down x = 200 with its one gap at the far end: the plain search floods the 80,000
        // cells before it, past its 60,000-cell limit, so only the route over tiles gets through.
        var ground = new FakeGround(400, 400, (x, z) => x == 200 && z < 399 ? '#' : '.');
        var graph = new WalkGraph(ground);

        Vector3 from = Center(190, 5);
        PathResult result = graph.Find(from, graph.ToCell(210, 5), ground.CanWalk);

        Assert.True(result.Reached);
        AssertWalkablePath(ground, from, result.Path, 210, 5);
        Assert.Contains(result.Path!, p => Simulation.CellAt(p.X, p.Z) == (200, 399));
    }

    [Fact]
    public void TheNearestCellOfARegion_BreaksTiesByTheStart_ThenLowerZ_ThenLowerX()
    {
        var hole = FakeGround.FromRows(
            ".....",
            ".....",
            "..#..",
            ".....",
            ".....");
        var graph = new WalkGraph(hole);
        int region = graph.RegionOf(0, 0);

        // Four cells lie 1 from the target: the one nearer the start wins.
        Assert.Equal((1, 2), graph.NearestInRegion(region, 2, 2, 0, 2));
        // (2, 1) and (1, 2) are as near the start: the lower z wins.
        Assert.Equal((2, 1), graph.NearestInRegion(region, 2, 2, 0, 0));

        var column = FakeGround.FromRows(
            ".....",
            "..#..",
            "..#..",
            "..#..",
            ".....");
        graph = new WalkGraph(column);
        region = graph.RegionOf(0, 0);

        // (1, 2) and (3, 2) are as near the target and the start, on the same z: the lower x wins.
        Assert.Equal((1, 2), graph.NearestInRegion(region, 2, 2, 2, 0));
    }
}
