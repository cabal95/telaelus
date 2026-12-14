# Wider extractor work radius and hub reach

- Status: Implemented
- Id: 2612141042-collector-and-hub-reach
- Depends-on: 2612131554-natural-spawn-biome

## Summary

Every extractor works fields twice as far from its center as before, and two research projects
widen that by 25% and then 50%. The HQ and Outposts take hubs nearly twice as far out, so the
farthest hub leaves a clear gap between its coverage and its anchor's.

## Motivation

From the TODO (Balancing):

- "Base range of collectors needs to be doubled now that we have the new network reach pattern.
  Research projects should exist to extend the range by 25% and 50%." The range here is an
  extractor's work radius (confirmed with the user).
- "Link range for small hubs should be nearly double what it is. Currently, the furthest distance
  you can place one still overlaps the HQ network by ~30%."

Today a Small Hub at the edge of the HQ's hub reach (100) covers from 68 to 132 along that line,
inside the HQ's own coverage (80) for its first 12 units. An Outpost (coverage 40, reach 80) is the
same: its farthest Small Hub starts covering at 48.

## Design

### Work radius

The base work radius doubles for every extractor level. The radius is still measured from the
building's center to the nearest cell of the field.

| Family | Level 1 | Level 2 | Level 3 |
|---|---|---|---|
| Mine (Mine, Drill Rig, Deep Mine) | 7 to 14 | 9 to 18 | 9 to 18 |
| Lumber Camp (Lumber Camp, Lumber Mill, Advanced Lumber Mill) | 7 to 14 | 9 to 18 | 9 to 18 |
| Sand Pit | 7 to 14 | | |
| Oil Well (Oil Well, Oil Rig, Deep Well) | 4 to 8 | 4 to 8 | 4 to 8 |

The radius a building works is no longer read straight from its definition.
`Simulation.WorkRadius(BuildingDef)` gives the definition's radius times 1 plus the reach part:
0, 0.25 with Extended Reach I, or 0.5 with Extended Reach II (the second replaces the first, as
speed projects do). Every caller that reads `Def.WorkRadius` today moves to it: the sim's field
choice and buffer check, the build ghost's work area and field count, the building drawer, the
bot's placement and upkeep, and the bot run's snapshots. Since the radius is read live, a built
extractor works the wider area as soon as a project completes, and completing one settles buffers
the way any project does already.

### Research

Two projects on a new row of their own (row 12), shaped like a speed chain, each showing the Mine's
level 1 picture:

| Project | Tier | Work | Fee | Prerequisites | Place | Effect |
|---|---|---|---|---|---|---|
| Extended Reach I | 2 | 900 s | 40 Iron, 20 Copper | none | column 0, row 12 | extractors work 25% farther |
| Extended Reach II | 3 | 1500 s | 40 Steel, 30 Concrete | Extended Reach I | column 0, row 12 | 50%, in place of 25% |

Described as "Extractors work fields 25% farther away, at every level." and "..., in place of
Extended Reach I's 25%." A new `ResearchDef.Reaches` (the part, or 0) carries the effect. The bot
does not research them, as it does not research speed projects.

### Hub reach

| Anchor | Coverage | Hub reach |
|---|---|---|
| HQ | 80 | 100 to 180 |
| Outpost | 40 | 80 to 150 |

The farthest Small Hub then leaves a gap of about 68 units from the HQ's coverage, and 78 from an
Outpost's: more than a Small Hub's whole width of coverage. Hub reach is the anchor's, so Medium and
Large Hubs reach the same distance (the farthest Large Hub still leaves a gap of 44 from the HQ's
coverage). Hub slots and coverage are unchanged.

## Trials

A big run (seeds 1 to 48, bot seeds 1 to 8, 30 h cap), `20261214-090454-bigrun-reach`,
against `20261213-153412-bigrun-natural-spawn-final`:

| | Baseline | This change |
|---|---|---|
| Reached | 384 of 384 | 384 of 384 |
| Median | 12.8 h | 11.5 h |
| Total game time | 5209.6 h | 4816.4 h |
| Total blackout | 219.3 h | 160.2 h |

Paired over all 384 runs, each run is 1.02 h faster (± 0.08 h standard error); 287 runs got
faster and 97 slower. By world, 45 of 48 got faster, the most being world 29 (14.5 h to
10.6 h) and world 32 (14.3 h to 11.2 h). Three got slower: world 16 by 0.1 h, world 45 by
0.2 h, and world 6 by 1.0 h (17.0 h to 18.0 h). The wider hub reach lets the bot set up
outposts and fuel earlier (Outposts researched at 3.9 h instead of 5.3 h on world 1).
Neither reach project is in the bot's closure, so these gains come from the base radii and
hub reach alone.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: the doubled work radii; HQ and Outpost `HubReach`.
- `src/Telaelus.Sim/ResearchDefs.cs`, `ResearchProject`: the two projects, `Reaches`, a
  `ReachProject` helper beside `SpeedProject`.
- `src/Telaelus.Sim`: `ReachPart` and `WorkRadius(BuildingDef)` (cached until research changes),
  and the field choice and `UsesBuffer` reading it. `WorldSettings.EmptySize` and
  `Debug.ResetToEmptyMap(fog, size)`: the 24-cell empty map is narrower than the new hub reach, so
  the network tests need a wider one (up to a chunk, 64 map cells; only the default round-trips
  through a save).
- `src/Telaelus/Presentation`: the build ghost and building drawer read `WorkRadius`; the research
  tree shows the reach projects with the Mine's picture (the tree grows a row by itself).
- `src/Telaelus.Bots`: placement, upkeep, and snapshots read `WorkRadius`.
- Tests:
  - The HQ and Outpost reach assertion and the building table snapshot.
  - `BuildingSizeTests`: a Mine reaches a field 8 cells past its wall but not 12; a new test that
    Extended Reach I and II widen a built Mine's radius to 17.5 and 21 and it takes the farther
    field.
  - `NetworkTests` move to a 64-cell empty map, with hubs and Outposts placed past the new reach
    (a hub 179.8 from the HQ links, one 197 away does not).
  - The Oil Well seep test's far seep moves out past 8.
  - `DeepWellStallTests` (world 32 at 11.5 h): with the HQ's reach at 180 a live Crude Oil field
    comes in a hub's reach, so the bot builds an Oil Well there instead of meeting the Deep Well
    with no spot; the test now asserts that Oil Well.
- Docs: buildings.md (work radius tables, hub reach, the home area), research.md (the reach
  projects), bots.md (snapshot regions, closure), presentation.md (the anchor drawer line),
  simulation.md, world-generation.md, and testing.md.
