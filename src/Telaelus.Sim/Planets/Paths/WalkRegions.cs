using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Planets.Paths;

/// <summary>
/// Walk regions: every cell the player can walk carries a label, and two cells share a region
/// exactly when a path joins them (ignoring the search limit). Steps never cut corners, so a
/// diagonal step always has both orthogonal cells passable and regions are 4-connected. Exploring
/// and freeing cells join regions incrementally (a union-find over labels); closing cells clears
/// their labels and, when a local check cannot show the cells around them still join, marks the
/// labels stale for one full rebuild the next time a region is asked for. Derived, never saved.
/// </summary>
public sealed class WalkRegions
{
    private const int ChunkFine = Chunk.Size * Simulation.FineCellsPerMapCell;

    /// <summary>How far round a closed area the check that it split nothing may look, in fine cells.</summary>
    private const int SplitCheckMargin = 24;

    /// <summary>The farthest the scan for the reachable cell nearest a target looks, in fine cells.</summary>
    private const int MaxNearestRadius = 1024;

    private readonly IWalkGround _ground;
    private readonly Dictionary<(int, int), int[]> _labels = new();
    private readonly List<int> _parent = new() { 0 };
    private bool _stale = true;
    private (int X, int Z, int[] Labels)? _lastLabels;

    public WalkRegions(IWalkGround ground)
    {
        _ground = ground;
    }

    /// <summary>Drops every label; they are rebuilt the next time a region is asked for.</summary>
    public void MarkStale()
    {
        _stale = true;
    }

    /// <summary>Cells in a fine-cell rectangle became passable (opened) or may have stopped being so.</summary>
    public void CellsChanged(int x0, int z0, int x1, int z1, bool opened)
    {
        if (_stale)
        {
            return;
        }
        if (opened)
        {
            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    if (RawLabel(x, z) == 0 && _ground.CanWalk(x, z))
                    {
                        JoinCell(x, z);
                    }
                }
            }
            return;
        }
        bool any = false;
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                if (RawLabel(x, z) != 0 && !_ground.CanWalk(x, z))
                {
                    SetLabel(x, z, 0);
                    any = true;
                }
            }
        }
        if (any && !StillJoined(x0, z0, x1, z1))
        {
            _stale = true;
        }
    }

    // Whether the labelled cells just outside a closed rectangle that shared a region still join
    // each other within a margin round it; false when that cannot be shown (the region may have split).
    private bool StillJoined(int x0, int z0, int x1, int z1)
    {
        var ring = new List<(int X, int Z, int Root)>();
        for (int x = x0 - 1; x <= x1 + 1; x++)
        {
            for (int z = z0 - 1; z <= z1 + 1; z++)
            {
                if (x >= x0 && x <= x1 && z >= z0 && z <= z1)
                {
                    continue;
                }
                int root = RegionAt(x, z);
                if (root != 0)
                {
                    ring.Add((x, z, root));
                }
            }
        }
        int bx0 = x0 - SplitCheckMargin, bz0 = z0 - SplitCheckMargin, bx1 = x1 + SplitCheckMargin, bz1 = z1 + SplitCheckMargin;
        var done = new HashSet<int>();
        var seen = new HashSet<long>(Cells.Comparer);
        var queue = new Queue<(int X, int Z)>();
        foreach ((int sx, int sz, int root) in ring)
        {
            if (!done.Add(root))
            {
                continue;
            }
            seen.Clear();
            queue.Clear();
            seen.Add(Cells.Key(sx, sz));
            queue.Enqueue((sx, sz));
            while (queue.Count > 0)
            {
                (int cx, int cz) = queue.Dequeue();
                foreach ((int dx, int dz) in Cells.Edges)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < bx0 || nx > bx1 || nz < bz0 || nz > bz1 || RawLabel(nx, nz) == 0 || !seen.Add(Cells.Key(nx, nz)))
                    {
                        continue;
                    }
                    queue.Enqueue((nx, nz));
                }
            }
            foreach ((int x, int z, int r) in ring)
            {
                if (r == root && !seen.Contains(Cells.Key(x, z)))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private void JoinCell(int x, int z)
    {
        int label = 0;
        foreach ((int dx, int dz) in Cells.Edges)
        {
            int root = RegionAt(x + dx, z + dz);
            if (root == 0)
            {
                continue;
            }
            if (label == 0)
            {
                label = root;
            }
            else if (root != label)
            {
                _parent[root] = label;
            }
        }
        if (label == 0)
        {
            label = _parent.Count;
            _parent.Add(label);
        }
        SetLabel(x, z, label);
    }

    private int FindRoot(int label)
    {
        while (_parent[label] != label)
        {
            _parent[label] = _parent[_parent[label]];
            label = _parent[label];
        }
        return label;
    }

    private int[]? LabelsOf(int x, int z, bool create)
    {
        int cx = (int)MathF.Floor(x / (float)ChunkFine);
        int cz = (int)MathF.Floor(z / (float)ChunkFine);
        if (_lastLabels is (int lx, int lz, int[] cached) && lx == cx && lz == cz)
        {
            return cached;
        }
        if (!_labels.TryGetValue((cx, cz), out int[]? labels))
        {
            if (!create)
            {
                return null;
            }
            labels = new int[ChunkFine * ChunkFine];
            _labels[(cx, cz)] = labels;
        }
        _lastLabels = (cx, cz, labels);
        return labels;
    }

    private static int LabelIndex(int x, int z)
    {
        int lx = ((x % ChunkFine) + ChunkFine) % ChunkFine;
        int lz = ((z % ChunkFine) + ChunkFine) % ChunkFine;
        return lx * ChunkFine + lz;
    }

    private int RawLabel(int x, int z)
    {
        int[]? labels = LabelsOf(x, z, create: false);
        return labels is null ? 0 : labels[LabelIndex(x, z)];
    }

    private void SetLabel(int x, int z, int label)
    {
        int[]? labels = LabelsOf(x, z, create: label != 0);
        if (labels is not null)
        {
            labels[LabelIndex(x, z)] = label;
        }
    }

    /// <summary>
    /// The walk region of a fine cell: two cells with the same nonzero region are joined by
    /// explored ground the player can walk; 0 when the player cannot walk the cell. A region's
    /// number can change when regions join, so compare numbers read at the same time.
    /// </summary>
    public int RegionOf(int x, int z)
    {
        Ensure();
        return RegionAt(x, z);
    }

    /// <summary>The region of a fine cell (0 when the player cannot walk it), with the labels already current.</summary>
    private int RegionAt(int x, int z)
    {
        int label = RawLabel(x, z);
        return label == 0 ? 0 : FindRoot(label);
    }

    private void Ensure()
    {
        if (!_stale)
        {
            return;
        }
        _stale = false;
        _labels.Clear();
        _lastLabels = null;
        _parent.Clear();
        _parent.Add(0);
        var queue = new Queue<(int X, int Z)>();
        const int fine = Simulation.FineCellsPerMapCell;
        foreach ((int mapX, int mapZ) in _ground.ExploredMapCells())
        {
            for (int fx = mapX * fine; fx < (mapX + 1) * fine; fx++)
            {
                for (int fz = mapZ * fine; fz < (mapZ + 1) * fine; fz++)
                {
                    if (RawLabel(fx, fz) != 0 || !_ground.CanWalk(fx, fz))
                    {
                        continue;
                    }
                    int label = _parent.Count;
                    _parent.Add(label);
                    SetLabel(fx, fz, label);
                    queue.Enqueue((fx, fz));
                    while (queue.Count > 0)
                    {
                        (int cx, int cz) = queue.Dequeue();
                        foreach ((int dx, int dz) in Cells.Edges)
                        {
                            int nx = cx + dx, nz = cz + dz;
                            if (RawLabel(nx, nz) == 0 && _ground.CanWalk(nx, nz))
                            {
                                SetLabel(nx, nz, label);
                                queue.Enqueue((nx, nz));
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// The cell of a region with the least octile distance to a target cell (ties to the one nearer a
    /// start cell, then the lower z, then the lower x), scanning square rings outward; null past <see cref="MaxNearestRadius"/>.
    /// </summary>
    public (int X, int Z)? NearestInRegion(int root, int tx, int tz, int fromX, int fromZ)
    {
        Ensure();
        (int X, int Z)? best = null;
        float bestDistance = float.PositiveInfinity;
        float bestFrom = float.PositiveInfinity;
        for (int r = 0; r <= MaxNearestRadius && r < bestDistance; r++)
        {
            for (int x = tx - r; x <= tx + r; x++)
            {
                bool edgeX = x == tx - r || x == tx + r;
                for (int z = tz - r; z <= tz + r; z += edgeX ? 1 : 2 * r)
                {
                    if (RegionAt(x, z) != root)
                    {
                        if (r == 0)
                        {
                            break;
                        }
                        continue;
                    }
                    float distance = Cells.Octile(Math.Abs(x - tx), Math.Abs(z - tz));
                    float fromPlayer = Cells.Octile(Math.Abs(x - fromX), Math.Abs(z - fromZ));
                    if (distance < bestDistance || (distance == bestDistance && (fromPlayer < bestFrom
                        || (fromPlayer == bestFrom && best is (int bx, int bz) && (z < bz || (z == bz && x < bx))))))
                    {
                        best = (x, z);
                        bestDistance = distance;
                        bestFrom = fromPlayer;
                    }
                    if (r == 0)
                    {
                        break;
                    }
                }
            }
        }
        return best;
    }

    /// <summary>
    /// The regions of the walkable cells near a cell: its own, or when it has none, those within two
    /// cells of it (a truck on its Depot's apron stands on no region itself).
    /// </summary>
    public HashSet<int> RegionsNear(int x, int z)
    {
        Ensure();
        var roots = new HashSet<int>();
        int own = RegionAt(x, z);
        if (own != 0)
        {
            roots.Add(own);
            return roots;
        }
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                int root = RegionAt(x + dx, z + dz);
                if (root != 0)
                {
                    roots.Add(root);
                }
            }
        }
        return roots;
    }

    /// <summary>The regions of the cells in a fine-cell rectangle that pass a test.</summary>
    public HashSet<int> RegionsWhere(int x0, int z0, int x1, int z1, Func<int, int, bool> include)
    {
        Ensure();
        var roots = new HashSet<int>();
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                if (include(x, z) && RegionAt(x, z) is int root && root != 0)
                {
                    roots.Add(root);
                }
            }
        }
        return roots;
    }

    /// <summary>
    /// Whether no goal cell can be reached from a point: the start's regions share none with the
    /// goal's. False when either side has no region to go by (the search then decides).
    /// </summary>
    public bool CertainlyUnreachable(Vector3 from, HashSet<int> goalRegions)
    {
        (int sx, int sz) = Simulation.CellAt(from.X, from.Z);
        HashSet<int> start = RegionsNear(sx, sz);
        if (start.Count == 0 || goalRegions.Count == 0)
        {
            return false;
        }
        return !start.Overlaps(goalRegions);
    }
}
