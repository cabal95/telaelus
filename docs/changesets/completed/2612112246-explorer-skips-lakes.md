# The explorer leaves the fog over a lake

- Status: Implemented
- Id: 2612112246-explorer-skips-lakes
- Depends-on: 2612112239-stall-per-resource

## Summary

The explorer now takes a frontier cell only when one of its eight neighbours is explored ground
the player can walk. Fog seen only across a lake or a lava field stays fog, as a player would
leave it, and the explorer goes on to the next ring of dry ground instead of walking to the shore
for each lake cell in turn.

## Motivation

The TODO said the explorer could get stuck behind a ring of Mud and water (world 11, bot seed 1).
The real cause was water, not Mud. In world 11 a lake lies 32 map cells northwest of the HQ.
Exploring goes ring by ring from the HQ, so once the dry ground nearer than the lake was explored,
every frontier cell in the nearest ring was deep water beyond what the player had seen from the
shore. The explorer took them one at a time. It walked to the shore for each, could not reach it,
and gave it up, which took 2 to 30 seconds per cell. Between cells it crossed the base from one
side of the lake to the other. In one trial build (world 11, bot seed 3) the explored count
stayed at 28,171 cells for the last hour, and the run stalled at 4.1 h, still "working on Oil
Well" with Crude Oil 129 cells out. A probe of that save found 235 of its 738 frontier cells
beside only water or other ground no one walks. The nearest frontier cell beside dry ground was
85 cells out.

## Design

- `Explorer.Next` skips a frontier cell with no explored, walkable neighbour (`BesideWalkable`,
  eight neighbours, walkable as `MapRoute.Walkable` tests it: terrain, features, fields, and
  buildings at the cell's center). The test runs on each pick against the current map, so a bridge
  over a river brings the cells beyond it back.
- A shore cell that touches dry ground, even at a corner, is still taken. The player stands beside
  it and its sight shows the water beyond.
- Nothing else about choosing changes: the nearest ring (within 10%), then one of the four nearest
  the player.

## Code changes

- `src/Telaelus.Bots/Bot/Explorer.cs`: `BesideWalkable`, used when the frontier is collected.
- `src/Telaelus.Bots.Tests/ExplorerTests.cs`: new. A lake on three sides of the player on the
  fogged empty map. The first target is on the dry edge or a shore cell touching it, with nothing
  given up, for bot seeds 1 to 6. Five of the six fail without the change.

## Blueprint updates

- `docs/blueprints/bots.md`: exploring.

## Results

Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30` (`20261211-224014-lake2` against
`20261211-223547-stall`):

- 71 of 72 reach launch. Total game time is 835.7 h against 903.6 h. The paired change is
  -0.99 h ± 0.24 per run, with 51 runs faster and 20 slower.
- World 11: 13.7, 15.4 and 14.3 h became 10.6, 11.7 and 10.4 h. World 12: 14.3, 16.2 and 17.1 h
  became 9.1, 9.6 and 10.4 h.
- World 2 with bot seed 2 timed out at 30 h; the base reached launch at 27.7 h. It was ahead for
  most of the run: Crude Oil found at 12.6 h against 18.7 h, and Tier 4 at 20.7 h against 26.2 h.
  It then waited 7.7 h for 40 Steel Beam for the Shipyard, with Steel near 0 and its Wood burned as
  it came in. The base built the Shipyard half an hour after Tier 4. This is the Wood starvation
  that the TODO's fuel-blackout item describes, met at a different moment, so the change is kept
  and the run is noted there.
- Blackout 59.1 h against 60.8 h. Think time 1,885 s against 1,698 s. Most of the rise is world 2
  bot seed 2 running 2.3 h longer.
- Bot tests: all 114 pass.
