# Long Trip Legs

- Status: Implemented
- Id: 2612050830-long-trip-legs
- Depends-on: 2612050827-walk-regions

## Summary

A path search that runs out on a trip walk regions show is reachable no longer gives up. The trip
is routed over coarse tiles and refined a few tiles at a time, so a truck can serve a collector
on the far side of a large explored map, and a far click walks all the way there. Trips a plain
search already finishes are unchanged.

## Motivation

- The fine search stops after 60,000 cells. On world 24 at 22 h (explored width 2,360 fine cells),
  trucks reach 299 of 300 trips within a chunk but 1 of 60 trips between 1,180 and 2,124 fine
  cells (half to nine tenths of the explored width), though walk regions show every one of those
  60 is joined. A far walk stops about 860 fine cells short of its target.
- So today's longest truck trip is set by the search limit, by accident. With trips routed
  reliably, a maximum truck distance becomes a design choice.

## Design

- **Tiles and pieces.** The world is cut into tiles of 8 by 8 map cells (32 by 32 fine cells).
  Each tile labels its walkable cells (the player's passability) into **pieces**, the parts that
  join inside the tile (4-connected, like walk regions). Pieces of neighbouring tiles that share a
  border edge are joined. A tile is relabelled, when next read, after any change inside it
  reported to walk regions; a world reset or load drops all tiles. Tiles are derived, never saved.
- **When legs run.** Every walk and truck search first runs the plain search as today. Only when it
  ends without reaching its goal, and the start and goal both lie on pieces, does a route over
  pieces run (A* over piece centres, each step costing its length times the pieces' mean cell
  cost, the estimate octile distance over the fastest speed). No route means the plain result
  stands.
- **Legs.** The route is refined 3 pieces at a time: each leg is a fine search confined to those
  pieces and their neighbours, toward the piece 3 steps on, and the last leg to the real goal.
  The legs join into one path. Should any leg fail, the plain result stands.
- Paths a plain search finds are exact, as today. Paths found by legs are about 2% to 3% longer
  than the cheapest, because legs meet at tile seams.

## Code changes

- `src/Telaelus.Sim/SimulationLegs.cs` (new): tiles and pieces, `TilesChanged`, `TilesReset`,
  `PieceRoute`, and `WithLegs` (legs after a plain search that ran out).
- `src/Telaelus.Sim/SimulationRegions.cs`: `PathCellsChanged` and `PathCellsReset` also mark tiles.
- `src/Telaelus.Sim/SimulationPaths.cs`: `FindPathBeside` and `FindPathTo` go through `WithLegs`.
- `src/Telaelus.Sim/SimulationWalking.cs`: each of `PlanWalk`'s searches goes through `WithLegs`.

## Blueprint updates

- `docs/blueprints/buildings.md` (Paths): long trips by legs.
- `docs/blueprints/player.md`: a far walk reaches its target.
- `docs/blueprints/bots.md`: the run time measured after this change.

## Verification

- `dotnet test src/Telaelus.Sim.Tests`, `src/Telaelus.Bots.Tests`, `src/Telaelus.Integration.Tests`.
- Microbenchmark on world 24 at 22 h against walk-regions (median per query): far trucks reach 60
  of 60 trips (was 1) at 32 ms (was 23 ms, failing); far walks end on their target (was about
  860 fine cells short) at 31 ms (was 23 ms); trips within a chunk unchanged (truck 2.0 ms, land
  walk 2.0 ms, fog 1.6 ms, water 4.5 ms against 2.0, 2.2, 1.7, 5.1).
- The 24-world bot batch side by side with walk-regions (6 threads each): 1,206 against 1,171
  core-seconds; 4.29 against 4.35 wall seconds per game hour played; the five runs that played
  identically took 204 against 199 core-seconds. 24 of 24 launched, but the runs that differed
  played 4.5% more game hours in all (median launch 9.99 h against 9.85 h; world 24 25:23 against
  22:21), with collectors waiting for pickup about 20% longer in the slowest worlds.
- The full run (`run --seeds 1-24 --max-hours 30 --threads 12`): 24 of 24 Reached in 259 s wall and
  2,290 core-seconds, against 235 s and 2,070 with walk-regions alone; world 24 again launched at
  25:23 against 22:21, so the extra time is longer games rather than search cost.
