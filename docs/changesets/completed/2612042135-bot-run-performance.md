# Bot Run Performance

- Status: Implemented
- Id: 2612042135-bot-run-performance
- Depends-on: 2612041957-balance-bots

## Summary

Makes bot runs about three times faster by fixing where nearly all their time goes: the player's
walk path search. Most walks are aimed at a cell nobody can stand on (a building, a field, a rock),
so the search can never finish and runs to its 60,000-cell limit before settling for the nearest
cell it saw. The walk now heads for the edge of whatever stands on its target, the search's
estimate stops assuming roads where there are none, and the search itself does less work per
cell. The game gains too: clicking a building or a field to walk to it costs one short search
instead of a full one.

## Motivation

- A full 24-world run takes 16 minutes on 12 threads and the 500-run spread about 4 hours
  (2612041957-balance-bots, Results), against a target of under five minutes for the full run.
  At that speed a balance change takes a coffee break to check, and a spread run an afternoon.
- Profiling three slow worlds (2, 12, and 18) with `dotnet-trace`, early and late in their runs:
  92 to 99% of each run thread's time is `Simulation.FindPath` called from the player's walk
  (`PlanWalk`). About 70% comes from the bot's walks (exploring, collecting, harvesting) and about
  25% from the sim replanning a walk that stopped short once more ground is explored. Stepping
  buildings, trucks, and capacity is under 3%.
- Counting searches on world 2 over its first 4 game hours: 2,307 walk searches, 56.5 million
  cells expanded, average 24,486. 840 searches (36%) ran to the 60,000 limit and account for
  about 50 million of those expansions. Of the 1,081 walks that did not arrive, 1,058 aimed at a
  cell the player cannot stand on: A* only ends on its goal cell, so it searches until the limit
  (or until it has seen everything reachable) and then walks to the nearest cell it found. A walk
  that stops short is then planned again as exploring reveals more, repeating the full search.
- The search's estimate is the octile distance at road speed (1.5), so it stays exact where roads
  exist; on a world with no roads (every bot run, and any early game) it underestimates every
  remaining step by a third, which widens every search.

## Design

### Walking to what stands on a cell

A walk target is a world point (`WalkTo(x, z)`). When the target's fine cell is walkable,
nothing changes: the path ends on the point itself. When it is not (a building, a field, a
blocking feature, water, lava), the walk heads for the edge of the blocked area the target lies
in:

- The **blocked area** is found by a flood over unwalkable explored fine cells from the target's
  cell, in 4 directions, up to `MaxBlockedFlood` (1,024) cells. A building's footprint, a field,
  a rock cluster, or a pond is well inside that.
- The walk's **goal** is any passable cell sharing an edge with the blocked area; the search's
  estimate is the octile distance to the area's bounding rectangle, which never overestimates.
  So the walk ends at the nearest point of the building's or field's edge by path, and the search
  stops as soon as it gets there.
- When the flood passes `MaxBlockedFlood` (a lake, a mountain range, the fog: unexplored cells
  are not flooded, so a target under the fog keeps today's rule), the walk keeps today's rule: it
  searches for the target itself and, failing that, ends on the reachable cell nearest it.

For the player this is how walking to a building already looks: they stop beside it. What
changes is that they stop at the side nearest them by path rather than at the cell the search's
estimate placed nearest the target's center, and that the search ends early.

Collecting needs the player within 1.2 units of the building (`DistanceToReach`) and harvesting
within `HarvestRange` of the field: an edge cell meets both, as the nearest cell does today.

### An estimate that matches the ground

The search's estimate divides the octile distance by the fastest speed a step can have: the road
speed (1.5) while any road or bridge exists, else 1 (Grass, Rock, and Salt Flat; nothing walkable
is faster). It stays a lower bound, so paths stay the cheapest; the search simply looks at fewer
cells. Trucks and the player share it.

### Less work per searched cell

`FindPath` keeps the same order of expansion and the same tie-breaking, so every path it returns
is identical, but:

- It reuses its open set and per-search tables between searches instead of allocating new
  dictionaries each time.
- It tests each cell's passability once per search (a cell is tested again from each of its
  neighbours and for corner cutting today), caching the answer for the search.
- Passability looks a chunk up once per chunk, not once per test, where the cell's chunk lookup
  (`GetOrGenerateChunk`, 13 to 15% of run time) dominates.

### Not in scope

- The bot's own choices (where it walks and when) stay as they are; only how the sim finds a
  walk's path changes.
- The 60,000-cell limit stays.
- Multi-process or GPU runs, and changing the bot's think rate.

## Code changes

- `src/Telaelus.Sim/SimulationWalking.cs`: `PlanWalk` works out the blocked area when the
  target cell is not walkable and searches for its edge (goal and estimate as above), falling
  back to today's search when the flood passes `MaxBlockedFlood`. The replan on newly explored
  ground uses the same goal.
- `src/Telaelus.Sim/SimulationPaths.cs`: the estimate's speed (road speed only while paving
  exists); `FindPath` reuses its tables and caches passability per search.
- `src/Telaelus.Sim/SimulationWorld.cs`: a cheaper chunk lookup for a run of tests in one chunk
  (the last chunk found is kept); `SimulationFog.cs` and `SimulationSave.cs` clear it with the
  chunk table.
- `src/Telaelus.Sim/SimulationTrucks.cs`: a dispatch works out each resource type's room once.
- `src/Telaelus.Bots/Run/Runner.cs`: runs are handed to threads one at a time.
- `src/Telaelus.Integration.Tests/Scenarios/walk.json`: the click on the Smelter ends on the side
  nearest by path.
- `src/Telaelus.Sim.Tests`: tests for the walk's new goal (to a building ends beside it, on the
  near side; to a field ends at its edge; to a point in a big lake keeps the nearest-cell rule;
  a target under the fog keeps today's rule), for the estimate (a path on a roadless world is the
  same path as before), and that `FindPath`'s internals change no path (a fixed set of searches
  gives the same paths as before).

## Blueprint updates

- `docs/blueprints/player.md`: a blocked walk target ends at the near edge of what stands on it,
  with the flood limit and the fallback.
- `docs/blueprints/buildings.md` (Paths): the estimate's speed is the road speed only while
  paving exists, else 1.
- `docs/blueprints/bots.md`: the run speed measured after this change, and how runs are handed to
  threads.

## Verification

Each of the three parts lands and is measured on its own, in this order, so each number belongs
to one change:

1. **Less work per cell first**: every run of a 6-world batch (`--seeds 1-6`) gives the same
   command digest and finish time as before, and its wall time drops.
2. **The estimate**: the full 24-world run still has 24 of 24 Reached, with launch times close
   to the baseline (paths cost the same; only ties may break differently).
3. **The walk goal**: 24 of 24 Reached, and the median launch time within about 5% of the
   baseline's 9:40.

Then:

- `dotnet test src/Telaelus.Sim.Tests`, `dotnet test src/Telaelus.Bots.Tests`, and
  `dotnet test src/Telaelus.Integration.Tests` pass (the walk change touches input: clicking to
  walk).
- The full run (`run --seeds 1-24 --max-hours 30 --threads 12`) finishes in under five minutes,
  against 16 minutes (949 s, 7,359 core-seconds) for the baseline (`full-5`). The core-seconds
  and each world's wall time are recorded in the changeset.
- In the game: clicking a building, a field, and open water walks the player to the near edge,
  the edge, and the nearest shore.

## Results

Every batch is `run --seeds 1-24 --max-hours 30 --threads 12` on the same machine. Core-seconds is
the sum of the runs' wall times; the same code varies by about 10% between batches (perf-4 and
perf-5 are the same code: 2,073 and 2,326).

| Batch | Change | Wall | Core-seconds | Same runs as before | Reached | Median launch |
|---|---|---|---|---|---|---|
| full-5 | baseline | 949 s | 7,359 | | 24 | 9:40 |
| perf-1 | less work per cell (tables, cached passability, chunk lookup) | 582 s | 4,504 | 24 of 24 | 24 | 9:40 |
| perf-2 | the estimate | 548 s | 3,896 | 0 (ties break differently) | 24 | 9:17 |
| perf-3 | the walk goal | 510 s | 3,285 | 0 | 24 | 9:37 |
| perf-4 | a hash for cell keys | 311 s | 2,073 | 24 of 24 | 24 | 9:37 |
| perf-5 | runs handed out one at a time | 337 s | 2,326 | 24 of 24 | 24 | 9:37 |
| perf-6 | a dispatch's room worked out once per type | 325 s | 2,283 | 24 of 24 | 24 | 9:37 |
| perf-7 | the walk goal only for things on walkable ground | 316 s | 2,300 | 0 | 24 | 9:43 |

The final code (perf-7) runs the full batch 3.0 times faster in wall time and 3.2 times in
core-seconds. Launch times by world seed: 1 10:21, 2 20:24, 3 7:29, 4 7:32, 5 8:41, 6 17:00,
7 7:27, 8 7:46, 9 10:59, 10 10:19, 11 10:18, 12 16:44, 13 8:46, 14 8:03, 15 8:50, 16 7:58,
17 9:07, 18 14:19, 19 8:00, 20 13:26, 21 8:46, 22 11:47, 23 12:55, 24 23:53. Median 9:43 (0.5%
above the baseline), mean 11:17 (SD 4:23), P10 7:31, P90 18:43. Each world's wall time in seconds:
1 101, 2 215, 3 45, 4 57, 5 75, 6 147, 7 50, 8 59, 9 82, 10 77, 11 110, 12 196, 13 57, 14 53,
15 74, 16 44, 17 78, 18 140, 19 83, 20 106, 21 54, 22 79, 23 114, 24 206.

A profile of world 24 after these changes: about half its time is still path search (mostly
exploring walks to far frontier cells), about a fifth storage limits and truck dispatch, and about
a seventh stepping buildings.

**Deviations.**
- The target of under five minutes is narrowly missed: 316 s (perf-4's 311 s is the best seen,
  within the noise). The batch's wall is now held by its slowest worlds (2 and 24, about 3.5
  minutes each) more than by the total work (2,300 core-seconds over 12 threads is 192 s).
- Three changes not in the design were measured on their own (perf-4 to perf-6). The cell key's
  hash: a `long` hashes as its two halves XORed, so nearby cells collided and 59% of search time
  went to the node table; a multiplying hash (`CellKeyComparer`) fixed it. Runs handed to threads
  one at a time: `Parallel.For` gave each thread a block of worlds up front, so a slow world could
  wait behind another. A truck dispatch worked out each candidate load's room again per truck and
  collector; it now does so once per type per dispatch.
- Water and lava keep the old rule (the reachable cell nearest the click): the blocked-area flood
  covers only cells on walkable ground (buildings, fields, features). Flooding water too sent a
  click on a pond to the shore nearest the player by path, not the shore by the click.
- `walk.json`: the click on the Smelter now expects the side nearest the player by path
  ([43.5, 29.5], was [43.5, 30.5]).
- Tests: the walk's goal has unit tests (a building, a field, a pond, a big lake; the fog rule
  keeps its existing test). That `FindPath`'s internals change no path is shown by the batches
  instead of a unit test: perf-1, perf-4, perf-5 and perf-6 each give all 24 runs the same command
  digest and finish time as the batch before.
- `TruckTests`: the walled-in truck tests wait one second instead of one tick, since a truck may
  first finish crossing its own cell.
