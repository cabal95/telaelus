using System;
using System.Collections.Generic;
using System.Linq;
using Telaelus.Sim.Planets.Surface;
using Telaelus.Sim.Resources;

namespace Telaelus.Sim.Planets;

/// <summary>A bridge span: its 2 x 2 tiles (corner cells, in order from one end) and whether it runs along X.</summary>
public sealed record Bridge(int Id, IReadOnlyList<(int X, int Z)> Tiles, bool AlongX);

/// <summary>
/// Roads and bridges. A road is a set of paved cells, painted by a 2 x 2 brush that may sit on any
/// cell, so strokes cross and merge and a road fits any 2-cell gap. A bridge is a straight span of
/// 2 x 2 tiles on the even grid (a tile is named by its corner cell, both coordinates even) over
/// water that makes its cells walkable. Both are faster to cross (<see cref="RoadSpeed"/> in place
/// of the terrain's speed), cost per cell, refund half, and keep buildings off them.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The speed on a road or bridge, in place of the terrain's.</summary>
    public const float RoadSpeed = 1.5f;

    /// <summary>The most tiles a bridge spans.</summary>
    public const int MaxBridgeTiles = 6;

    private readonly HashSet<(int X, int Z)> _roadCells = new();
    private readonly List<Bridge> _bridges = new();
    private readonly Dictionary<(int X, int Z), Bridge> _bridgeCells = new();
    private int _nextBridgeId = 1;

    /// <summary>The paved road cells.</summary>
    public IReadOnlyCollection<(int X, int Z)> RoadCells => _roadCells;

    public IReadOnlyList<Bridge> Bridges => _bridges;

    /// <summary>Counts every change to roads or bridges, so views know to rebuild.</summary>
    public int RoadVersion { get; private set; }

    /// <summary>The bridge tile (corner cell, on the even grid) holding a fine cell.</summary>
    public static (int X, int Z) TileOf(int x, int z)
    {
        return (x - Mod2(x), z - Mod2(z));
    }

    private static int Mod2(int v)
    {
        return ((v % 2) + 2) % 2;
    }

    /// <summary>The four cells of a 2 x 2 tile or brush stamp, by its corner (lowest) cell.</summary>
    private static IEnumerable<(int X, int Z)> CellsOf((int X, int Z) tile)
    {
        yield return (tile.X, tile.Z);
        yield return (tile.X + 1, tile.Z);
        yield return (tile.X, tile.Z + 1);
        yield return (tile.X + 1, tile.Z + 1);
    }

    public bool IsRoad(int x, int z)
    {
        return _roadCells.Contains((x, z));
    }

    public bool IsBridge(int x, int z)
    {
        return _bridgeCells.ContainsKey((x, z));
    }

    /// <summary>Whether a fine cell is paved (road or bridge): no building may stand on it, and crossing it is faster.</summary>
    public bool IsPaved(int x, int z)
    {
        return _roadCells.Contains((x, z)) || _bridgeCells.ContainsKey((x, z));
    }

    /// <summary>The speed multiplier of a fine cell: the road speed on paving, else its terrain's.</summary>
    public float CellSpeed(int x, int z)
    {
        return IsPaved(x, z) ? RoadSpeed : TerrainDefs.For(TerrainAt(x, z)).Speed;
    }

    // ---- Lines ---------------------------------------------------------------

    /// <summary>
    /// The corners of a drag from one corner to another: along X then Z, an L whose longer leg comes
    /// first, one step apart, in order from the start. Steps are <paramref name="step"/> cells (1 for a
    /// road's brush stamps, 2 for bridge tiles).
    /// </summary>
    private static List<(int X, int Z)> LCorners(int ax, int az, int bx, int bz, int step)
    {
        var corners = new List<(int X, int Z)>();
        bool xFirst = Math.Abs(bx - ax) >= Math.Abs(bz - az);
        (int cx, int cz) = (ax, az);
        corners.Add((cx, cz));
        void Walk(int tx, int tz)
        {
            while (cx != tx || cz != tz)
            {
                cx += Math.Sign(tx - cx) * step;
                cz += Math.Sign(tz - cz) * step;
                corners.Add((cx, cz));
            }
        }
        if (xFirst)
        {
            Walk(bx, az);
            Walk(bx, bz);
        }
        else
        {
            Walk(ax, bz);
            Walk(bx, bz);
        }
        return corners;
    }

    /// <summary>
    /// The 2 x 2 tiles of a drag from one cell to another, each snapped to its even-grid tile: an L
    /// whose longer leg comes first, every tile between in order from the start. Bridges are laid
    /// and removed along it.
    /// </summary>
    public static List<(int X, int Z)> TileLine(int fromX, int fromZ, int toX, int toZ)
    {
        (int ax, int az) = TileOf(fromX, fromZ);
        (int bx, int bz) = TileOf(toX, toZ);
        return LCorners(ax, az, bx, bz, 2);
    }

    /// <summary>The bridge tiles of a drag, or null when it is not straight along X or Z.</summary>
    public static List<(int X, int Z)>? BridgeLine(int fromX, int fromZ, int toX, int toZ)
    {
        (int ax, int az) = TileOf(fromX, fromZ);
        (int bx, int bz) = TileOf(toX, toZ);
        if (ax != bx && az != bz)
        {
            return null;
        }
        return TileLine(fromX, fromZ, toX, toZ);
    }

    // ---- Roads ---------------------------------------------------------------

    /// <summary>
    /// The cells a road stroke paints, in order from the start, each once: the 2 x 2 brush, named by
    /// its corner (lowest) cell, stamped at every corner one cell apart along an L from one corner to
    /// the other, its longer leg first. The band is 2 cells wide and turns its corner cleanly.
    /// </summary>
    public static List<(int X, int Z)> RoadStroke(int fromX, int fromZ, int toX, int toZ)
    {
        var cells = new List<(int X, int Z)>();
        var seen = new HashSet<(int X, int Z)>();
        foreach ((int X, int Z) corner in LCorners(fromX, fromZ, toX, toZ, 1))
        {
            foreach ((int X, int Z) cell in CellsOf(corner))
            {
                if (seen.Add(cell))
                {
                    cells.Add(cell);
                }
            }
        }
        return cells;
    }

    /// <summary>
    /// The stroke a drag lays: the drag's own band, or that band moved one cell to either side across
    /// its first leg (either axis for a single stamp) when the move covers fewer blocked cells. The
    /// whole stroke moves, so a road never jogs; a tie keeps the drag's own band. Pointing into either
    /// cell of a 2-cell gap between buildings lays the road down the gap.
    /// </summary>
    public (int FromX, int FromZ, int ToX, int ToZ) FitRoad(int fromX, int fromZ, int toX, int toZ)
    {
        var offsets = new List<(int Dx, int Dz)> { (0, 0) };
        if (fromX == toX && fromZ == toZ)
        {
            offsets.AddRange(new[] { (-1, 0), (1, 0), (0, -1), (0, 1) });
        }
        else if (Math.Abs(toX - fromX) >= Math.Abs(toZ - fromZ))
        {
            offsets.AddRange(new[] { (0, -1), (0, 1) });
        }
        else
        {
            offsets.AddRange(new[] { (-1, 0), (1, 0) });
        }
        (int Dx, int Dz) best = (0, 0);
        int fewest = int.MaxValue;
        foreach ((int dx, int dz) in offsets)
        {
            int blocked = RoadStroke(fromX + dx, fromZ + dz, toX + dx, toZ + dz).Count(c => !IsRoad(c.X, c.Z) && !CanPaveCell(c));
            if (blocked < fewest)
            {
                fewest = blocked;
                best = (dx, dz);
            }
        }
        return (fromX + best.Dx, fromZ + best.Dz, toX + best.Dx, toZ + best.Dz);
    }

    /// <summary>Whether a road cell can be paved: explored, walkable land, unbuilt, with no field, and not paved.</summary>
    public bool CanPaveCell((int X, int Z) cell)
    {
        (int x, int z) = cell;
        return InBounds(x, z) && IsChunkGenerated(Chunk.Of(MapCellOf(x)), Chunk.Of(MapCellOf(z)))
            && IsExplored(MapCellOf(x), MapCellOf(z)) && IsWalkable(x, z) && !IsPaved(x, z);
    }

    /// <summary>Whether a road cell is on soft ground (Sand, Snow, or Mud), which costs more to pave.</summary>
    private bool IsSoftGround((int X, int Z) cell)
    {
        return TerrainAt(cell.X, cell.Z) is TerrainType.Sand or TerrainType.Snow or TerrainType.Mud;
    }

    /// <summary>
    /// A road's cost for this many cells on firm ground and this many on Sand, Snow, or Mud: 0.5 Stone
    /// a cell, 0.75 on soft ground, summed and rounded with halves up. A 2 x 2 patch is 2 Stone on
    /// firm ground and 3 on soft; a single new cell rounds up to 1.
    /// </summary>
    public static IReadOnlyList<ResourceAmount> RoadCostWith(int firmCells, int softCells)
    {
        if (firmCells + softCells == 0)
        {
            return Array.Empty<ResourceAmount>();
        }
        float stone = 0.5f * firmCells + 0.75f * softCells;
        return new[] { new ResourceAmount(ResourceType.Stone, MathF.Round(stone, MidpointRounding.AwayFromZero)) };
    }

    private IReadOnlyList<ResourceAmount> RoadCost(IEnumerable<(int X, int Z)> cells)
    {
        int firm = 0;
        int soft = 0;
        foreach ((int X, int Z) cell in cells)
        {
            if (IsSoftGround(cell))
            {
                soft++;
            }
            else
            {
                firm++;
            }
        }
        return RoadCostWith(firm, soft);
    }

    /// <summary>
    /// A drag's road plan, after <see cref="FitRoad"/>: each cell of the stroke and whether it is
    /// already paved (free, skipped), can be paved and is paid for, short (the stock ran out first),
    /// or blocked; how many cells would be paved, and the cost of every cell that can be. The stroke is
    /// paid for in order while the rounded running cost stays within the stock.
    /// </summary>
    public RoadPlan PlanRoad(int fromX, int fromZ, int toX, int toZ)
    {
        (int fx, int fz, int tx, int tz) = FitRoad(fromX, fromZ, toX, toZ);
        var cells = new List<RoadPlanCell>();
        int firm = 0, soft = 0, paidFirm = 0, paidSoft = 0;
        bool broke = false;
        foreach ((int X, int Z) cell in RoadStroke(fx, fz, tx, tz))
        {
            if (IsRoad(cell.X, cell.Z))
            {
                cells.Add(new RoadPlanCell(cell, RoadCellState.Paved));
                continue;
            }
            if (!CanPaveCell(cell))
            {
                cells.Add(new RoadPlanCell(cell, RoadCellState.Blocked));
                continue;
            }
            bool isSoft = IsSoftGround(cell);
            firm += isSoft ? 0 : 1;
            soft += isSoft ? 1 : 0;
            if (!broke)
            {
                broke = !HasAll(RoadCostWith(paidFirm + (isSoft ? 0 : 1), paidSoft + (isSoft ? 1 : 0)));
                if (!broke)
                {
                    paidFirm += isSoft ? 0 : 1;
                    paidSoft += isSoft ? 1 : 0;
                }
            }
            cells.Add(new RoadPlanCell(cell, broke ? RoadCellState.Short : RoadCellState.Ready));
        }
        return new RoadPlan(cells, paidFirm + paidSoft, RoadCostWith(firm, soft), RoadCostWith(paidFirm, paidSoft));
    }

    /// <summary>Lays a road stroke: every cell the stockpile pays for, in order from the start. Returns the cells paved.</summary>
    public int TryLayRoad(int fromX, int fromZ, int toX, int toZ)
    {
        return LayRoad(PlanRoad(fromX, fromZ, toX, toZ), pay: true);
    }

    private int LayRoad(RoadPlan plan, bool pay)
    {
        if (pay)
        {
            foreach (ResourceAmount cost in plan.Paid)
            {
                AddToStockpile(cost.Type, -cost.Amount);
            }
        }
        int laid = 0;
        foreach (RoadPlanCell planned in plan.Cells)
        {
            // The debug path paves cells the stockpile could not pay for too.
            if (planned.State == RoadCellState.Ready || (!pay && planned.State == RoadCellState.Short))
            {
                _roadCells.Add(planned.Cell);
                laid++;
            }
        }
        if (laid > 0)
        {
            RoadsChanged();
        }
        return laid;
    }

    /// <summary>
    /// Removes the road cells under a stroke (the drag's own band, with no fit), refunding half their
    /// cost, rounded up. Bridges are not touched. Returns the cells removed.
    /// </summary>
    public int TryRemoveRoad(int fromX, int fromZ, int toX, int toZ)
    {
        var removed = new List<(int X, int Z)>();
        foreach ((int X, int Z) cell in RoadStroke(fromX, fromZ, toX, toZ))
        {
            if (_roadCells.Remove(cell))
            {
                removed.Add(cell);
            }
        }
        var refund = new Dictionary<ResourceType, float>();
        Add(refund, RoadCost(removed), 1f);
        Refund(refund);
        if (removed.Count > 0)
        {
            RoadsChanged();
        }
        return removed.Count;
    }

    // ---- Bridges -------------------------------------------------------------

    /// <summary>A bridge tile's cost: 3 Wood and 1 Stone a cell.</summary>
    public static IReadOnlyList<ResourceAmount> BridgeTileCost { get; } = new ResourceAmount[]
    {
        new(ResourceType.Wood, 12f),
        new(ResourceType.Stone, 4f)
    };

    /// <summary>Why a bridge cannot be laid on a line, or null when it can (cost aside).</summary>
    public string? BridgeProblem(IReadOnlyList<(int X, int Z)>? tiles)
    {
        if (tiles is null)
        {
            return "A bridge runs straight";
        }
        if (tiles.Count > MaxBridgeTiles)
        {
            return $"At most {MaxBridgeTiles * 2} cells long";
        }
        bool alongX = tiles.Count < 2 || tiles[0].Z == tiles[^1].Z;
        foreach ((int X, int Z) tile in tiles)
        {
            if (!CanBridgeTile(tile, alongX))
            {
                return "Not over open water";
            }
        }
        if (tiles.Count == 1)
        {
            // A single tile could run either way: it needs land on two opposite sides.
            alongX = IsLandTile((tiles[0].X - 2, tiles[0].Z)) && IsLandTile((tiles[0].X + 2, tiles[0].Z));
            if (!alongX && !(IsLandTile((tiles[0].X, tiles[0].Z - 2)) && IsLandTile((tiles[0].X, tiles[0].Z + 2))))
            {
                return "It must land at both ends";
            }
            return null;
        }
        (int dx, int dz) = alongX ? (Math.Sign(tiles[^1].X - tiles[0].X) * 2, 0) : (0, Math.Sign(tiles[^1].Z - tiles[0].Z) * 2);
        if (!IsLandTile((tiles[0].X - dx, tiles[0].Z - dz)) || !IsLandTile((tiles[^1].X + dx, tiles[^1].Z + dz)))
        {
            return "It must land at both ends";
        }
        return null;
    }

    /// <summary>
    /// Whether a tile can carry a bridge running along X (or Z): each cell explored, unbuilt, with no
    /// field or paving, and either walkable land, ShallowWater, or the channel of a straight river
    /// running across the bridge; and at least one cell water or channel.
    /// </summary>
    private bool CanBridgeTile((int X, int Z) tile, bool alongX)
    {
        bool wet = false;
        foreach ((int x, int z) in CellsOf(tile))
        {
            if (!InBounds(x, z) || !IsChunkGenerated(Chunk.Of(MapCellOf(x)), Chunk.Of(MapCellOf(z)))
                || !IsExplored(MapCellOf(x), MapCellOf(z)) || _occupied.Contains((x, z)) || FieldAt(x, z) is not null || IsPaved(x, z))
            {
                return false;
            }
            if (IsRiverChannel(x, z))
            {
                int mapX = MapCellOf(x);
                int mapZ = MapCellOf(z);
                bool northSouth = RiverConnects(mapX, mapZ, Facing.North) || RiverConnects(mapX, mapZ, Facing.South);
                if (RiverShapeAt(mapX, mapZ) != RiverShape.Straight || northSouth != alongX)
                {
                    return false;
                }
                wet = true;
            }
            else if (TerrainAt(x, z) == TerrainType.ShallowWater)
            {
                wet = true;
            }
            else if (!IsWalkable(x, z))
            {
                return false;
            }
        }
        return wet;
    }

    /// <summary>Walkable land a bridge can land on: each cell walkable (paved or not).</summary>
    private bool IsLandTile((int X, int Z) tile)
    {
        foreach ((int x, int z) in CellsOf(tile))
        {
            if (!InBounds(x, z) || !IsChunkGenerated(Chunk.Of(MapCellOf(x)), Chunk.Of(MapCellOf(z))) || !IsWalkable(x, z))
            {
                return false;
            }
        }
        return true;
    }

    public bool CanAffordBridge(int tiles)
    {
        return HasAll(BridgeCost(tiles));
    }

    /// <summary>A bridge span's cost: <see cref="BridgeTileCost"/> per tile.</summary>
    public static IReadOnlyList<ResourceAmount> BridgeCost(int tiles)
    {
        return BridgeTileCost.Select(c => new ResourceAmount(c.Type, c.Amount * tiles)).ToList();
    }

    /// <summary>Lays a whole bridge span when it is valid and the stockpile pays for it. False otherwise, with nothing taken.</summary>
    public bool TryLayBridge(int fromX, int fromZ, int toX, int toZ)
    {
        List<(int X, int Z)>? tiles = BridgeLine(fromX, fromZ, toX, toZ);
        if (BridgeProblem(tiles) is not null || !HasAll(BridgeCost(tiles!.Count)))
        {
            return false;
        }
        foreach (ResourceAmount cost in BridgeCost(tiles.Count))
        {
            AddToStockpile(cost.Type, -cost.Amount);
        }
        AddBridge(tiles);
        return true;
    }

    private void AddBridge(List<(int X, int Z)> tiles)
    {
        bool alongX = tiles.Count < 2 ? IsLandTile((tiles[0].X - 2, tiles[0].Z)) : tiles[0].Z == tiles[^1].Z;
        var bridge = new Bridge(_nextBridgeId++, tiles, alongX);
        _bridges.Add(bridge);
        foreach ((int X, int Z) tile in tiles)
        {
            foreach ((int, int) cell in CellsOf(tile))
            {
                _bridgeCells[cell] = bridge;
                _walk.CellsChanged(cell.Item1, cell.Item2, cell.Item1, cell.Item2, opened: true);
            }
        }
        RoadsChanged();
    }

    /// <summary>
    /// Removes every bridge with a tile on the line, refunding half its cost, rounded up. A bridge with
    /// the player or a truck on it stays. Returns the bridges removed.
    /// </summary>
    public int TryRemoveBridge(int fromX, int fromZ, int toX, int toZ)
    {
        var spans = TileLine(fromX, fromZ, toX, toZ)
            .Select(t => _bridgeCells.GetValueOrDefault(t))
            .Where(b => b is not null)
            .Distinct()
            .ToList();
        var refund = new Dictionary<ResourceType, float>();
        int removed = 0;
        foreach (Bridge bridge in spans!)
        {
            if (IsOnBridge(bridge))
            {
                continue;
            }
            _bridges.Remove(bridge);
            foreach ((int X, int Z) tile in bridge.Tiles)
            {
                foreach ((int, int) cell in CellsOf(tile))
                {
                    _bridgeCells.Remove(cell);
                    _walk.CellsChanged(cell.Item1, cell.Item2, cell.Item1, cell.Item2, opened: false);
                }
            }
            Add(refund, BridgeCost(bridge.Tiles.Count), 1f);
            removed++;
        }
        Refund(refund);
        if (removed > 0)
        {
            RoadsChanged();
        }
        return removed;
    }

    private bool IsOnBridge(Bridge bridge)
    {
        if (_bridgeCells.GetValueOrDefault(CellAt(Player.Position.X, Player.Position.Z)) == bridge)
        {
            return true;
        }
        return _trucks.Any(t => _bridgeCells.GetValueOrDefault(CellAt(t.Position.X, t.Position.Z)) == bridge);
    }

    // ---- Shared --------------------------------------------------------------

    private static void Add(Dictionary<ResourceType, float> into, IReadOnlyList<ResourceAmount> amounts, float sign)
    {
        foreach (ResourceAmount a in amounts)
        {
            into[a.Type] = into.GetValueOrDefault(a.Type) + sign * a.Amount;
        }
    }

    /// <summary>Half of what was spent, rounded up per resource, back into storage (past limits, as building refunds).</summary>
    private void Refund(Dictionary<ResourceType, float> spent)
    {
        foreach ((ResourceType type, float amount) in spent)
        {
            AddToStockpile(type, MathF.Ceiling(amount / 2f));
        }
    }

    private void RoadsChanged()
    {
        RoadVersion++;
        _unreachable.Clear();
    }

    private void ResetRoads()
    {
        _roadCells.Clear();
        _bridges.Clear();
        _bridgeCells.Clear();
        _walk.Reset();
        RoadVersion++;
    }

    private void PlaceRoadForDebug(int fromX, int fromZ, int toX, int toZ)
    {
        if (LayRoad(PlanRoad(fromX, fromZ, toX, toZ), pay: false) == 0)
        {
            throw new InvalidOperationException($"no road cell can be paved from ({fromX}, {fromZ}) to ({toX}, {toZ})");
        }
    }

    private void PlaceBridgeForDebug(int fromX, int fromZ, int toX, int toZ)
    {
        List<(int X, int Z)>? tiles = BridgeLine(fromX, fromZ, toX, toZ);
        if (BridgeProblem(tiles) is string problem)
        {
            throw new InvalidOperationException($"no bridge from ({fromX}, {fromZ}) to ({toX}, {toZ}): {problem}");
        }
        AddBridge(tiles!);
    }
}

/// <summary>What a road stroke would do with a cell.</summary>
public enum RoadCellState
{
    /// <summary>Already a road: free, skipped.</summary>
    Paved,

    /// <summary>Can be paved and is paid for.</summary>
    Ready,

    /// <summary>Can be paved, but the stockpile runs out before it.</summary>
    Short,

    /// <summary>Cannot be paved here.</summary>
    Blocked
}

public readonly record struct RoadPlanCell((int X, int Z) Cell, RoadCellState State);

/// <summary>
/// A road stroke's plan: its cells in order, how many would be paved, the cost of every cell that
/// can be, and what the stock pays for now.
/// </summary>
public sealed record RoadPlan(IReadOnlyList<RoadPlanCell> Cells, int Laid, IReadOnlyList<ResourceAmount> Cost, IReadOnlyList<ResourceAmount> Paid);
