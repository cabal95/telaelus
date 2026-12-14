# Roads painted on any cell

- Status: Implemented
- Id: 2612141509-roads-as-cells

## Summary

A road becomes a set of paved cells instead of a set of 2 x 2 tiles on the even grid. The Road
tool paints a 2-cell-wide stroke that can start on any cell, so a road fits any 2-cell gap the
player leaves between buildings. Strokes that cross or touch merge into one road, and each cell is
drawn from which of its neighbors are paved. Buildings still place on any cell, and bridges are
unchanged.

## Motivation

Roads are 2 x 2 tiles whose corner cell has even coordinates (`Simulation.TileOf`). Buildings place
on any cell. A player who lays out buildings first, with a 2-cell gap left for a road, finds about
three gaps in four straddle the tile grid, and the road will not go in. The HQ on a generated
world sits on an odd cell, so a town built in line with it is off the grid from the start.

We considered snapping buildings to the even grid instead (drafted, never approved). It needed exceptions: a river's channel has odd edges, so
the Water Wheel and the pumps could not snap. It also needed the HQ moved, and it made placement
coarser. Allowing 2 x 2 tiles at any offset breaks where roads meet. A crossing at another offset
overlaps half a tile and is blocked, and the piece choice looks for a neighbor tile exactly two
cells away, so misaligned joins render as stubs. Making the cell the unit removes both problems.

## Design

### The road in the sim

- `_roadCells` is the road. `_roadTiles` and `RoadTiles` go away. `IsRoad`, `IsPaved`, and
  `CellSpeed` already read cells and do not change, so the player, trucks, paths, and building
  placement are unaffected. `RoadCells` exposes the set to views and tests.
- A cell can be paved when it is explored, walkable land, unbuilt, with no field, and not paved
  (`CanPaveCell`). This is the old per-tile check applied to one cell.
- **Cost.** 0.5 Stone a cell, 0.75 on Sand, Snow, and Mud, the same per-cell rate as today. A
  stroke costs the sum over its new cells, rounded with halves up (`RoadCostWith`), so a 2 x 2
  patch on Grass is still 2 Stone and a stroke of seven 2-cell steps on Grass costs about what
  seven tiles did.
- **Refund.** Removing a stroke refunds half the cost of the cells it takes, rounded up, past
  storage limits as today.

### The stroke

- **The brush** is 2 x 2 cells centered on a cell corner (a grid vertex): the vertex `(vx, vz)`
  paves cells `vx - 1` to `vx` and `vz - 1` to `vz`. The pointer picks the vertex nearest to it.
- **A stroke** (`RoadStroke(from, to)`, replacing `RoadLine`) runs from the start vertex to the end
  vertex as an L, its longer leg first, as lines do now. The brush is stamped at every vertex one
  cell apart along it, which gives a continuous 2-wide band that turns its corner cleanly. It
  returns the cells in order from the start, each once.
- **Fit.** A stroke whose band would cover blocked cells is tried one cell to either side, across
  its first leg. The fewest blocked cells wins, and a tie keeps the pointer's own band. The
  pointer in either cell of a 2-cell gap between buildings then lays the road down the gap. The
  fit moves the whole stroke, so a road never jogs.
- **Planning.** `PlanRoad` walks the stroke's cells. An already paved cell is free and skipped, so
  strokes cross and merge. A cell that cannot be paved is blocked. The rest are ready while the
  rounded running cost stays within the stock, and short after that. `TryLayRoad` paves the ready
  cells and pays.
- **Mending.** Because paved cells are free and the band is 2 wide, the brush mends misaligned
  roads by painting over them, with no special tool:
  - A road offset by one cell from the road it continues already overlaps it by one cell, so the
    two join. A stamp over the join widens it into a clean one-cell jog. The verges follow the
    outline, so it reads as a short S-bend.
  - A one-cell gap between two road ends is closed by a stamp over it: one row is already paved,
    so only the gap's two cells are new and cost 1 Stone. A single new cell costs 0.5 Stone,
    which rounds up to 1, so the minimum charge of 1 needs no rule of its own.
  - A click without a drag stamps the brush once, the natural way to mend.
- **Removing.** `TryRemoveRoad` takes the same stroke without the fit (it removes what lies under
  the pointer's band) and clears every road cell it covers. Bridges are not touched.

### Drawing

- Each road cell is drawn as four quarter cells. Each quarter takes its piece from the two cells
  beside it on its outer edges and the one cell diagonal to it:
  - open (both sides and the diagonal paved);
  - edge (one side paved: a verge along the other);
  - outer corner (neither side paved), with its verge rounded so a jog or a corner reads as a
    curve, not a step;
  - inner corner (both sides paved, the diagonal not: a small verge notch).

  Bridge cells count as paved, so a road joins a bridge end at any offset.
- **Art.** Four new pieces in `assets/models/infrastructure/` (`road_quarter_open`,
  `road_quarter_edge`, `road_quarter_outer`, `road_quarter_inner`), each 0.5 x 0.5. They keep the
  gravel slab 0.03 high and the darker verge, made by the asset factory with kept previews. The
  six 2 x 2 road pieces are retired. Pebbles are placed per cell from a hash of its coordinates, so
  they stay put as roads change.
- `RoadViews` builds one `MultiMeshInstance3D` per quarter piece, not a node per piece. A town's
  roads run to thousands of quarters.
- **Line ghost.** A plate on each cell of the stroke (green ready, amber short, red blocked, the
  remove tint when removing), and before a drag the 2 x 2 brush at the pointer. The tooltip gives
  the price ("2 Stone per 4 cells, 3 on Sand, Snow, and Mud") and during a drag the
  cells and cost ("Road: 28 cells, 14 Stone").

### Unchanged

- Bridges stay 2 x 2 tile spans on the even grid with their own rules, cost, and pieces. The bot's
  crossings use `BridgeLine` and are unaffected. Bots never lay roads.
- Building placement and the HQ.

### Saving

- The save writes `RoadCells` (each `[x, z]`, by row). A save with the older `RoadTiles` loads each
  tile as its four cells. The save version does not change, since older saves must still load.

## Trials

- **Save 1's town.** Loaded read-only in a scratch scenario, with roads painted down its gaps
  (below the HQ at z 127..128 and between the Kiln and the Research Labs at x 107..108, both on odd
  cells). Both took the full 2-cell width with no blocked cells. The truck drove the new street.
- **Joins.** On the empty map:
  - an even road crossing an odd one;
  - a road meeting a bridge, and an odd road leaving the bridge's far end;
  - a one-cell jog onto that road;
  - a plaza of three strokes side by side.

  All rendered with continuous verges, rounded ends and corners, and notches at inside corners.
- **Mending.** `road-gaps.json` closes a one-cell gap with one click for exactly 1 Stone.
  `RoadTests` covers the jog: two new cells for 1 Stone, and a truck path through it stays on the
  road.
- **Frame time.** On the empty map at zoom 90, windowed and uncapped, 4,020 road cells (16,080
  quarters) average 1.49 ms a frame against 0.58 ms with none. The difference is almost all GPU
  (1.22 ms against 0.30), and the roads add 10 draw calls, well inside the 16.7 ms budget.
- **Tests.** The sim (554), bot (144), and integration (99) suites pass, and the headless runtime
  check is clean.

## Code changes

- `src/Telaelus.Sim/SimulationRoads.cs`:
  - cells instead of tiles;
  - `RoadStroke`, the fit, `PlanRoad`, `TryLayRoad`, `TryRemoveRoad`;
  - `CanPaveCell`, `RoadCostWith`;
  - `RoadLine` replaced by `TileLine` for bridges (`TileOf` now names bridge tiles only).
- `src/Telaelus.Sim/SaveData.cs` and `SimulationSave.cs`: `RoadCells`, and loading `RoadTiles`.
- `src/Telaelus/Presentation/RoadViews.cs`: quarter pieces by neighbor mask in multimeshes.
- `src/Telaelus/Presentation/BuildController.cs`: per-cell plates, the brush ghost, and the
  tooltip text.
- `src/Telaelus/Testing/StateSnapshot.cs`: `roads` lists road cells.
- `src/asset-factory`:
  - the four quarter pieces, `road_pebbles`, and `road_icon` (the build menu's picture, in place of
    `road_cross`), with previews and the `infrastructure.png` overview;
  - `tools/roads.py`, the quarter rule for models and scenes built there;
  - `town_layout.py` drawing the town scene's road in quarters.

  The six old road pieces are removed.
- `src/Telaelus/scenes/Town.tscn`: its road redrawn in quarter pieces, and the splash image
  re-rendered.
- Tests:
  - `RoadTests` rewritten: a stroke's band and its L, the fit into an odd gap, crossings merging,
    costs and rounding, removal and refunds, mending a jog and a one-cell gap (1 Stone), and old
    saves' tiles loading as cells.
  - The quarter-piece choice for each neighbor mask.
  - `roads.json` and `showcase.json` updated.
  - A new scenario for the odd gap.
- Blueprints:
  - terrain.md: the Roads and bridges section.
  - buildings.md: the line tool's ghost and tooltip.
  - presentation.md: road drawing.
  - art-style.md: the road pieces.
  - saving.md: `RoadCells`.
  - testing.md: `roads`, `RoadTests`.
