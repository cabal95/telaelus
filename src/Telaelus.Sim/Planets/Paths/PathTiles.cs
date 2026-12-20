using System;
using System.Collections.Generic;

namespace Telaelus.Sim.Planets.Paths;

/// <summary>
/// The coarse graph long trips route over: the world is cut into square tiles, and each tile labels
/// its walkable cells into the pieces that join inside it (4-connected, like walk regions). Pieces
/// of neighbouring tiles that touch across a border are joined. A tile is relabelled when anything
/// in it changes, the next time it is read. Derived, never saved.
/// </summary>
public sealed class PathTiles
{
    /// <summary>A tile's side in fine cells (8 map cells).</summary>
    private const int TileFine = 8 * Simulation.FineCellsPerMapCell;

    private sealed class Tile
    {
        public bool Dirty = true;
        public readonly int[] Labels = new int[TileFine * TileFine];
        // Per piece (index = label): cells, the sum of their positions, and the sum of their step costs per unit.
        public readonly List<(int Cells, double SumX, double SumZ, double SumCost)> Pieces = new() { default };
    }

    private readonly IWalkGround _ground;
    private readonly Dictionary<(int, int), Tile> _tiles = new();
    private (int X, int Z, Tile Tile)? _lastTile;

    public PathTiles(IWalkGround ground)
    {
        _ground = ground;
    }

    /// <summary>Drops every tile.</summary>
    public void Reset()
    {
        _tiles.Clear();
        _lastTile = null;
    }

    /// <summary>Marks the tiles a fine-cell rectangle touches for relabelling.</summary>
    public void CellsChanged(int x0, int z0, int x1, int z1)
    {
        for (int tx = TileOf(x0); tx <= TileOf(x1); tx++)
        {
            for (int tz = TileOf(z0); tz <= TileOf(z1); tz++)
            {
                if (_tiles.TryGetValue((tx, tz), out Tile? tile))
                {
                    tile.Dirty = true;
                }
            }
        }
    }

    private static int TileOf(int fine)
    {
        return (int)MathF.Floor(fine / (float)TileFine);
    }

    private Tile TileAt(int tx, int tz)
    {
        if (_lastTile is (int lx, int lz, Tile cached) && lx == tx && lz == tz && !cached.Dirty)
        {
            return cached;
        }
        if (!_tiles.TryGetValue((tx, tz), out Tile? tile))
        {
            tile = new Tile();
            _tiles[(tx, tz)] = tile;
        }
        if (tile.Dirty)
        {
            Label(tx, tz, tile);
        }
        _lastTile = (tx, tz, tile);
        return tile;
    }

    private void Label(int tx, int tz, Tile tile)
    {
        tile.Dirty = false;
        Array.Clear(tile.Labels);
        tile.Pieces.Clear();
        tile.Pieces.Add(default);
        int ox = tx * TileFine, oz = tz * TileFine;
        var stack = new Stack<int>();
        for (int i = 0; i < TileFine * TileFine; i++)
        {
            if (tile.Labels[i] != 0)
            {
                continue;
            }
            int x = ox + i / TileFine, z = oz + i % TileFine;
            if (!_ground.CanWalk(x, z))
            {
                tile.Labels[i] = -1;
                continue;
            }
            int label = tile.Pieces.Count;
            int cells = 0;
            double sumX = 0, sumZ = 0, sumCost = 0;
            tile.Labels[i] = label;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                int cx = ox + c / TileFine, cz = oz + c % TileFine;
                cells++;
                sumX += cx + 0.5;
                sumZ += cz + 0.5;
                sumCost += 1.0 / _ground.SpeedAt(cx, cz);
                foreach ((int dx, int dz) in Cells.Edges)
                {
                    int lx = c / TileFine + dx, lz = c % TileFine + dz;
                    if (lx < 0 || lz < 0 || lx >= TileFine || lz >= TileFine)
                    {
                        continue;
                    }
                    int n = lx * TileFine + lz;
                    if (tile.Labels[n] != 0)
                    {
                        continue;
                    }
                    if (_ground.CanWalk(ox + lx, oz + lz))
                    {
                        tile.Labels[n] = label;
                        stack.Push(n);
                    }
                    else
                    {
                        tile.Labels[n] = -1;
                    }
                }
            }
            tile.Pieces.Add((cells, sumX, sumZ, sumCost));
        }
    }

    // A piece as one key, never negative: its tile (23 bits of x, 24 of z) and its label.
    private static long PieceKey(int tx, int tz, int label)
    {
        return ((long)(tx & 0x7FFFFF) << 40) | ((long)(tz & 0xFFFFFF) << 16) | (uint)label;
    }

    private static (int TX, int TZ, int Label) PieceOf(long key)
    {
        int tx = (int)(key >> 40);
        tx = (tx << 9) >> 9;
        int tz = (int)((key >> 16) & 0xFFFFFF);
        tz = (tz << 8) >> 8;
        return (tx, tz, (int)(key & 0xFFFF));
    }

    /// <summary>The piece a fine cell belongs to, or -1 when the player cannot walk it.</summary>
    public long PieceAt(int x, int z)
    {
        int tx = TileOf(x), tz = TileOf(z);
        Tile tile = TileAt(tx, tz);
        int label = tile.Labels[(x - tx * TileFine) * TileFine + (z - tz * TileFine)];
        return label > 0 ? PieceKey(tx, tz, label) : -1;
    }

    /// <summary>A piece's centre and the mean cost per unit of crossing its cells.</summary>
    public (double X, double Z, double Cost) PieceCenter(long key)
    {
        (int tx, int tz, int label) = PieceOf(key);
        var p = TileAt(tx, tz).Pieces[label];
        return (p.SumX / p.Cells, p.SumZ / p.Cells, p.SumCost / p.Cells);
    }

    /// <summary>The pieces of the neighbouring tiles that touch a piece across its tile's borders.</summary>
    public void PieceNeighbours(long key, HashSet<long> into)
    {
        into.Clear();
        (int tx, int tz, int label) = PieceOf(key);
        int last = TileFine - 1;
        foreach ((int dx, int dz) in Cells.Edges)
        {
            Tile other = TileAt(tx + dx, tz + dz);
            Tile tile = TileAt(tx, tz);
            for (int k = 0; k < TileFine; k++)
            {
                (int ax, int az, int bx, int bz) = (dx, dz) switch
                {
                    (1, 0) => (last, k, 0, k),
                    (-1, 0) => (0, k, last, k),
                    (0, 1) => (k, last, k, 0),
                    _ => (k, 0, k, last)
                };
                if (tile.Labels[ax * TileFine + az] != label)
                {
                    continue;
                }
                int otherLabel = other.Labels[bx * TileFine + bz];
                if (otherLabel > 0)
                {
                    into.Add(PieceKey(tx + dx, tz + dz, otherLabel));
                }
            }
        }
    }

    /// <summary>
    /// The pieces of the walkable cells near a cell: its own, or those within two cells (a truck on
    /// its Depot's apron stands on none itself).
    /// </summary>
    public HashSet<long> PiecesNear(int x, int z)
    {
        var pieces = new HashSet<long>();
        long own = PieceAt(x, z);
        if (own >= 0)
        {
            pieces.Add(own);
            return pieces;
        }
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                long piece = PieceAt(x + dx, z + dz);
                if (piece >= 0)
                {
                    pieces.Add(piece);
                }
            }
        }
        return pieces;
    }

    /// <summary>The pieces of the cells in a fine-cell rectangle that pass a test.</summary>
    public HashSet<long> PiecesWhere(int x0, int z0, int x1, int z1, Func<int, int, bool> include)
    {
        var pieces = new HashSet<long>();
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                if (include(x, z) && PieceAt(x, z) is long piece && piece >= 0)
                {
                    pieces.Add(piece);
                }
            }
        }
        return pieces;
    }

    /// <summary>
    /// The route over pieces from any start piece to any goal piece (start to goal, both ends
    /// included), or null when none joins them.
    /// </summary>
    public List<long>? Route(HashSet<long> starts, HashSet<long> goals, double goalX, double goalZ)
    {
        float fastest = _ground.FastestSpeed;
        double Estimate(long key)
        {
            (double x, double z, _) = PieceCenter(key);
            return Cells.Octile((int)Math.Abs(x - goalX), (int)Math.Abs(z - goalZ)) / fastest;
        }
        var cost = new Dictionary<long, double>();
        var came = new Dictionary<long, long>();
        var open = new PriorityQueue<long, double>();
        foreach (long start in starts)
        {
            cost[start] = 0;
            came[start] = start;
            open.Enqueue(start, Estimate(start));
        }
        var neighbours = new HashSet<long>();
        while (open.TryDequeue(out long piece, out double priority))
        {
            double here = cost[piece];
            if (priority - Estimate(piece) > here + 1e-6)
            {
                continue;
            }
            if (goals.Contains(piece))
            {
                var route = new List<long> { piece };
                while (came[piece] != piece)
                {
                    piece = came[piece];
                    route.Add(piece);
                }
                route.Reverse();
                return route;
            }
            (double px, double pz, double pc) = PieceCenter(piece);
            PieceNeighbours(piece, neighbours);
            foreach (long next in neighbours)
            {
                (double nx, double nz, double nc) = PieceCenter(next);
                double step = Math.Sqrt((nx - px) * (nx - px) + (nz - pz) * (nz - pz)) * (pc + nc) / 2;
                double total = here + step;
                if (cost.TryGetValue(next, out double known) && known <= total)
                {
                    continue;
                }
                cost[next] = total;
                came[next] = piece;
                open.Enqueue(next, total + Estimate(next));
            }
        }
        return null;
    }
}
