using System;
using System.Collections.Generic;
using Godot;
using Telaelus.Sim.Planets.Surface;

namespace Telaelus.Sim.Planets;

/// <summary>
/// Walk regions: every cell the player can walk carries a label, and two cells share a region
/// exactly when a path joins them (ignoring the search limit). Steps never cut corners, so a
/// diagonal step always has both orthogonal cells passable and regions are 4-connected. Exploring
/// and freeing cells join regions incrementally (a union-find over labels); closing cells clears
/// their labels and, when a local check cannot show the cells around them still join, marks the
/// labels stale for one full rebuild the next time a region is asked for. Derived, never saved.
/// </summary>
public sealed partial class Simulation
{
    private const int ChunkFine = Chunk.Size * FineCellsPerMapCell;

    /// <summary>How far round a closed area the check that it split nothing may look, in fine cells.</summary>
    private const int SplitCheckMargin = 24;

    /// <summary>The farthest the scan for the reachable cell nearest a target looks, in fine cells.</summary>
    private const int MaxNearestRadius = 1024;

    private readonly Dictionary<(int, int), int[]> _regionLabels = new();
    private readonly List<int> _regionParent = new() { 0 };
    private bool _regionsStale = true;
    private (int X, int Z, int[] Labels)? _lastLabels;

    private void PathCellsReset()
    {
        TilesReset();
        _regionsStale = true;
    }

    /// <summary>Cells in a fine-cell rectangle became passable (opened) or may have stopped being so.</summary>
    private void PathCellsChanged(int x0, int z0, int x1, int z1, bool opened)
    {
        TilesChanged(x0, z0, x1, z1);
        if (_regionsStale)
        {
            return;
        }
        if (opened)
        {
            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    if (RawLabel(x, z) == 0 && PlayerCanWalk(x, z))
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
                if (RawLabel(x, z) != 0 && !PlayerCanWalk(x, z))
                {
                    SetLabel(x, z, 0);
                    any = true;
                }
            }
        }
        if (any && !StillJoined(x0, z0, x1, z1))
        {
            _regionsStale = true;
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
        var seen = new HashSet<long>(CellKeyComparer.Instance);
        var queue = new Queue<(int X, int Z)>();
        foreach ((int sx, int sz, int root) in ring)
        {
            if (!done.Add(root))
            {
                continue;
            }
            seen.Clear();
            queue.Clear();
            seen.Add(PathKey(sx, sz));
            queue.Enqueue((sx, sz));
            while (queue.Count > 0)
            {
                (int cx, int cz) = queue.Dequeue();
                foreach ((int dx, int dz) in PathSteps.AsSpan(0, 4))
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < bx0 || nx > bx1 || nz < bz0 || nz > bz1 || RawLabel(nx, nz) == 0 || !seen.Add(PathKey(nx, nz)))
                    {
                        continue;
                    }
                    queue.Enqueue((nx, nz));
                }
            }
            foreach ((int x, int z, int r) in ring)
            {
                if (r == root && !seen.Contains(PathKey(x, z)))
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
        foreach ((int dx, int dz) in PathSteps.AsSpan(0, 4))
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
                _regionParent[root] = label;
            }
        }
        if (label == 0)
        {
            label = _regionParent.Count;
            _regionParent.Add(label);
        }
        SetLabel(x, z, label);
    }

    private int FindRegion(int label)
    {
        while (_regionParent[label] != label)
        {
            _regionParent[label] = _regionParent[_regionParent[label]];
            label = _regionParent[label];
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
        if (!_regionLabels.TryGetValue((cx, cz), out int[]? labels))
        {
            if (!create)
            {
                return null;
            }
            labels = new int[ChunkFine * ChunkFine];
            _regionLabels[(cx, cz)] = labels;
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
    public int WalkRegionOf(int x, int z)
    {
        EnsureRegions();
        return RegionAt(x, z);
    }

    /// <summary>The region of a fine cell (0 when the player cannot walk it).</summary>
    private int RegionAt(int x, int z)
    {
        int label = RawLabel(x, z);
        return label == 0 ? 0 : FindRegion(label);
    }

    private void EnsureRegions()
    {
        if (!_regionsStale)
        {
            return;
        }
        _regionsStale = false;
        _regionLabels.Clear();
        _lastLabels = null;
        _regionParent.Clear();
        _regionParent.Add(0);
        var queue = new Queue<(int X, int Z)>();
        foreach (Chunk chunk in _chunks.Values)
        {
            for (int lx = 0; lx < Chunk.Size; lx++)
            {
                for (int lz = 0; lz < Chunk.Size; lz++)
                {
                    int mapX = Chunk.Origin(chunk.ChunkX) + lx;
                    int mapZ = Chunk.Origin(chunk.ChunkZ) + lz;
                    if (!IsExplored(mapX, mapZ))
                    {
                        continue;
                    }
                    for (int fx = mapX * FineCellsPerMapCell; fx < (mapX + 1) * FineCellsPerMapCell; fx++)
                    {
                        for (int fz = mapZ * FineCellsPerMapCell; fz < (mapZ + 1) * FineCellsPerMapCell; fz++)
                        {
                            if (RawLabel(fx, fz) != 0 || !PlayerCanWalk(fx, fz))
                            {
                                continue;
                            }
                            int label = _regionParent.Count;
                            _regionParent.Add(label);
                            SetLabel(fx, fz, label);
                            queue.Enqueue((fx, fz));
                            while (queue.Count > 0)
                            {
                                (int cx, int cz) = queue.Dequeue();
                                foreach ((int dx, int dz) in PathSteps.AsSpan(0, 4))
                                {
                                    int nx = cx + dx, nz = cz + dz;
                                    if (RawLabel(nx, nz) == 0 && PlayerCanWalk(nx, nz))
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
        }
    }

    /// <summary>
    /// The cell of a region with the least octile distance to a target cell (ties to the one nearer a
    /// start cell, then the lower z, then the lower x), scanning square rings outward; null past <see cref="MaxNearestRadius"/>.
    /// </summary>
    private (int X, int Z)? NearestInRegion(int root, int tx, int tz, int fromX, int fromZ)
    {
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
                    float distance = RegionOctile(Math.Abs(x - tx), Math.Abs(z - tz));
                    float fromPlayer = RegionOctile(Math.Abs(x - fromX), Math.Abs(z - fromZ));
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

    private static float RegionOctile(int dx, int dz)
    {
        int low = Math.Min(dx, dz);
        int high = Math.Max(dx, dz);
        return high - low + low * MathF.Sqrt(2f);
    }

    // The regions of the walkable cells within two cells of a point (a truck on its Depot's apron
    // stands on no region itself).
    private HashSet<int> RegionsNear(int x, int z)
    {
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

    /// <summary>
    /// Whether no goal cell can be reached from a point: the start's regions share none with the
    /// goal's. False when either side has no region to go by (the search then decides).
    /// </summary>
    private bool CertainlyUnreachable(Vector3 from, HashSet<int> goalRegions)
    {
        EnsureRegions();
        (int sx, int sz) = CellAt(from.X, from.Z);
        HashSet<int> start = RegionsNear(sx, sz);
        if (start.Count == 0 || goalRegions.Count == 0)
        {
            return false;
        }
        return !start.Overlaps(goalRegions);
    }

    private HashSet<int> RegionsBeside(int ax, int az, int width, int depth)
    {
        EnsureRegions();
        var roots = new HashSet<int>();
        for (int x = ax - 1; x <= ax + width; x++)
        {
            for (int z = az - 1; z <= az + depth; z++)
            {
                if (IsBesideRect(ax, az, width, depth, x, z) && RegionAt(x, z) is int root && root != 0)
                {
                    roots.Add(root);
                }
            }
        }
        return roots;
    }
}
