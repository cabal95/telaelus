# Walk Regions

- Status: Implemented
- Id: 2612050827-walk-regions
- Depends-on: 2612042305-truck-unreachable-retry

## Summary

The sim keeps track of which walkable, explored cells join up (walk regions). A walk to the fog,
to water, or across a gap goes straight to the reachable cell nearest its target with one search
that ends, instead of a search that runs to its 60,000-cell limit. A truck search whose two ends
lie in different regions returns at once. Bot runs get about 1.5 times faster, and twice as fast
on the slowest world. In the game a click into the fog or onto a lake costs one short search.

## Motivation

- After 2612042305-truck-unreachable-retry, path planning for walks was 61% of world 24's run time
  (`dotnet-trace`), nearly all of it the bot's explorer walking toward fog it has no route to.
- A* ends only on its goal, so when no goal cell is reachable it searches until the limit (world
  24's explored ground is about 4 million fine cells, so the limit always comes first), then
  settles for the nearest cell it saw. A walk into the fog replans on each arrival short of its
  target, repeating that full search, and the explorer walks up to 40 legs per frontier target.
- Measured on world 24 at 22 h (median per query): a walk into the fog nearby costs 21.6 ms, a
  walk onto water nearby 22.4 ms, a walk over open land nearby 2.0 ms.

## Design

### Walk regions

A **walk region** is a set of fine cells the player can walk (the player's passability: in
bounds, chunk generated, explored, walkable) joined by steps a path can take. Steps never cut
corners, so regions are 4-connected. Two cells share a region exactly when a path joins them,
ignoring the search limit.

- Labels live per chunk (an `int` per fine cell, 0 for not walkable), with a union-find over label
  numbers so regions merge cheaply.
- **Opening cells** (exploring a map cell, generating a chunk with fog off, removing a building,
  removing a used-up field, building a bridge) labels each newly walkable cell and joins it to its
  walkable neighbours, merging regions.
- **Closing cells** (placing a building, adding a field, removing a bridge) clears their labels,
  then checks that the labelled cells just round the closed rectangle that shared a region still
  join within 24 fine cells of it. When they do, nothing else changes. When that cannot be shown,
  the region may have split, so labels are marked stale.
- **Stale labels** are rebuilt with one flood over every walkable, explored cell the next time a
  region is asked for. A world reset, loading a save, clearing roads, and `Debug` terrain or
  feature edits mark them stale.
- Regions are derived and never saved. The first query after loading a large save floods it once
  (about half a second on world 24 at 22 h, 4.1 million cells). A world played from the start
  builds them a map cell at a time.

### Walks to a target no path reaches

- When the target cell is walkable and in the player's region, or the target's blocked area
  (`BlockedArea`) touches the player's region, the walk searches as today and reaches its goal.
- Otherwise the walk's goal is the **reachable cell nearest the target**: the cell of the player's
  region with the least octile distance to the target cell, scanning square rings outward from it
  (up to 1,024 fine cells away). Ties go to the cell nearer the player, then the lower z, then the
  lower x. The search then runs to that one cell and reaches it.
- When the player stands on no region (it is never so in play) or no region cell lies within
  1,024 cells, the walk searches as today.
- A walk that ends short of a target under the fog still plans again on arrival once more is
  explored, so a click into the fog keeps the player walking as it clears. Each replan is now a
  search that ends.

### Trucks

- `FindPathBeside` and `FindPathTo` return no path at once when the regions near the start (its
  own cell, or within 2 cells for a truck standing on its Depot's apron) share none with the
  goal's (the cells beside the building, or the goal cell or within 2 cells of it). When either
  side has no region, the search decides, as today.
- Regions use the player's passability. A truck's only difference is its own Depot's apron, which
  the 2-cell look round the start and goal covers, so a skipped search is one that would have
  failed.
- A truck's route in progress is untouched. Trucks still search only on dispatch, on leaving a
  collector or the HQ, and when the next cell of the path has become impassable.

### Not in scope

- Long trips. A trip whose ends share a region but which is longer than the search limit covers
  (past about 1,000 fine cells, about 4 chunks) still fails for trucks, and a far walk still stops
  short. Routing those reliably is a separate change, to be measured against this one.
- The unreachable set's retry rule (any newly explored cell, after 5 s). Its retries now cost
  almost nothing for collectors in another region.
- `StorageLimit` in truck dispatch, now the largest single cost in world 24 (30% self time).

## Code changes

- `src/Telaelus.Sim/SimulationRegions.cs` (new): per-chunk labels and union-find,
  `PathCellsChanged` (join opened cells, clear closed cells and run the split check),
  `PathCellsReset`, `EnsureRegions` (the full rebuild), `RegionAt`, `NearestInRegion`,
  `RegionsNear`, `RegionsBeside`, and `CertainlyUnreachable`.
- `src/Telaelus.Sim/SimulationFog.cs`: exploring a map cell opens its cells.
- `src/Telaelus.Sim/SimulationWorld.cs`: a reset marks regions stale; a chunk generated with fog
  off opens its cells.
- `src/Telaelus.Sim/Simulation.cs`: placing and removing a building, adding and removing a field
  close and open their cells.
- `src/Telaelus.Sim/SimulationRoads.cs`: building and removing a bridge open and close its cells;
  clearing roads marks regions stale.
- `src/Telaelus.Sim/SimulationSave.cs`: loading marks regions stale.
- `src/Telaelus.Sim/SimulationDebug.cs`: terrain and feature edits mark regions stale.
- `src/Telaelus.Sim/SimulationWalking.cs`: `PlanWalk` checks reachability by region and walks to
  the nearest reachable cell when no goal cell is reachable; `AreaTouchesRegion`.
- `src/Telaelus.Sim/SimulationPaths.cs`: `FindPathBeside` and `FindPathTo` skip searches whose ends
  share no region.
- `src/Telaelus.Sim.Tests/WalkRegionTests.cs` (new): an island ringed by water is walked to its
  nearest shore cell; draining the moat lets the walk reach it; flooding its one gap cuts it off;
  buildings across the gap cut it off until removed; a loaded save still reaches it.

## Blueprint updates

- `docs/blueprints/player.md`: walk regions, and a blocked or fogged target that no path reaches
  walks to the exact nearest reachable cell.
- `docs/blueprints/buildings.md` (Paths): truck searches whose ends share no region return at once.
- `docs/blueprints/simulation.md`: regions are derived and rebuilt, not saved.
- `docs/blueprints/bots.md`: the run time measured after this change.

## Verification

- `dotnet test src/Telaelus.Sim.Tests`, `dotnet test src/Telaelus.Bots.Tests`, and
  `dotnet test src/Telaelus.Integration.Tests` pass (the walk change touches clicking to walk).
- Microbenchmark on world 24 at 22 h: a walk into the fog nearby drops from 21.6 ms to 1.7 ms and
  onto water nearby from 22.4 ms to 4.9 ms; land walks and truck trips are unchanged.
- The 24-world bot batch, run side by side with the previous commit on 6 threads each: 1,983 to
  1,277 core-seconds (1.55 times faster), slowest world 233 s to 115 s, 24 of 24 launched, median
  launch 9.62 h to 9.85 h (within run-to-run spread).
- The full run (`run --seeds 1-24 --max-hours 30 --threads 12`): 24 of 24 Reached in 235 s wall and
  2,070 core-seconds, against 316 s and 2,300 before. The slowest worlds are now 12 (172 s) and 2
  (147 s); world 24 takes 92 s.
- In the game: clicking far into the fog and onto the middle of a lake walks the player to the
  nearest reachable ground at once, with no hitch.
