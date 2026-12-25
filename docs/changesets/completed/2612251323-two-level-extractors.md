# Two-Level Resource Buildings

- Status: Implemented
- Id: 2612251323-two-level-extractors
- Depends-on: none

## Summary

The five buildings that bring in raw resources (Mine, Lumber Camp, Water Pump, Sand Collector, and
Oil Well) go from three levels to two. The middle levels go, and the top levels move from Tier 3 to
Tier 2, with their research paid in Tier 2 goods.

## Motivation

- **The middle levels go unused.** The user has never needed one in play. In 48 finished bot games,
  no bot built a Lumber Mill, Pumping Station, Sand Sifter, or Oil Rig. They built 42 Drill Rigs,
  because that is the first building that works Rare Earths. (An older bot test save does hold one
  Pumping Station.)
- **They add steps, not choices.** Each middle level has its own research, cost, model, and build
  menu cell, and is replaced one tier later by a building that does the same job faster.
- **A Deep Well at Tier 2 needs no Crude Oil to reach.** At Tier 3 it does: Electronics takes 60
  Plastic, made from 120 Crude Oil. This lets a later changeset give Ice worlds their oil from a
  motherlode alone.

## Design

### The two levels

| Family | Level 1 | Level 2 (all Tier 2) |
|---|---|---|
| Mine | Mine (Tier 1) | Deep Mine: 20 Power, radius 18, +115%, adds Rare Earths, Uranium Ore, and Crystals, deep |
| Lumber Camp | Lumber Camp (Tier 1) | Lumber Mill: 10 Power, radius 18, +115% |
| Water Pump | Water Pump (Tier 1): 4 Water | Pumping Station: 10 Power, 16 Water |
| Sand Collector | Sand Collector (Tier 2): 1 Sand every 16 s | Sand Dredge: 15 Power, 1 Sand every 8 s |
| Oil Well | Oil Well (Tier 2) | Deep Well: 15 Power, +115%, deep |

- **Level 2 is today's level 3,** with the same cost, speed, Power, and deep sites. Only its tier
  and its research change.
- **Two are renamed.** "Advanced Lumber Mill" becomes "Lumber Mill" and "Advanced Pumping Station"
  becomes "Pumping Station", since nothing plainer is left for "Advanced" to stand above.
- **Going up a level costs more than the first step did,** and gives more. For the Mine it is 5
  Stone, 30 Iron, 60 Steel, and 30 Concrete for +115%, where the Drill Rig was 5 Stone and 30 Iron
  for +75%.
- **The Smelter, Kiln, and Small Hub keep three levels.** Their middle levels do a job of their own:
  the Steel Mill adds Steel, the Cement Kiln adds Cement, and the Medium Hub covers more ground.

### Research

Five projects go: Powered Mining, Powered Logging, Powered Pumping, Sand Sifting, and Oil Rigs. The
five that unlock the top levels move to Tier 2, into the places those leave in the tree:

| Project | Fee | Needs | Place | Unlocks |
|---|---|---|---|---|
| Deep Mining | 60 Steel, 30 Concrete, 10 Copper | none | column 1, row 2 | Deep Mine |
| Powered Logging (was Advanced Logging) | 40 Steel, 20 Copper | none | column 1, row 3 | Lumber Mill |
| Powered Pumping (was Advanced Pumping) | 40 Steel, 20 Concrete, 10 Copper | none | column 0, row 4 | Pumping Station |
| Dredging | 40 Steel, 10 Copper | Sand Collection | column 1, row 5 | Sand Dredge |
| Deep Drilling | 60 Steel, 20 Concrete, 10 Copper | none | column 0, row 6 | Deep Well |

- **Copper replaces the Electric Motors** in each fee, in the same amounts. Motors are a Tier 3 item
  made from Rare Earths, and only the Deep Mine will work Rare Earths, so a Deep Mining fee in
  motors could never be paid.
- Each keeps its 1500 s of work.
- The Better Mining, Logging, and Drilling projects, and Extended Reach, do not change.

### How it plays

- **Endless sources arrive a tier earlier.** Motherlodes and worked-out cells can be worked from
  Tier 2, so a field running out matters less from then on. The Steel, Concrete, and Power a deep
  building takes are what hold it back.
- **Rare Earths, Uranium Ore, and Crystals need a Deep Mine.** Rare Earths are first needed at Tier
  3, for Electric Motors, so they stay in reach in time.
- **Measured** on 24 Temperate worlds with 3 bot seeds each, before and after: all 72 games launch
  both times. The launch comes 0.38 h later on average (standard error 0.10 h), and the median goes
  from 11.4 h to 11.8 h. Time in blackout does not change.

### Saves

`SaveFormat.Version` goes from 4 to 5, and older saves stop loading. A saved building holds its
level by number, and a saved game its research by project, and both change meaning here.

A save that names a removed project cannot be read at all, so it would have been called damaged.
The version is now read before the rest of the file, and such a save is "Saved by an older
version".

### Out of scope

- Ice worlds and a Tar Pit motherlode: the next changeset, which replaces the `winnable-ice` draft.
- Making the Smelter's levels separate buildings, as `TODO.md` wonders.

## Code changes

- `BuildingDefs.cs`: the five middle definitions go. The top ones become level 2 at Tier 2, two of
  them renamed, with `LevelDescriptions` to match.
- `ResearchDefs.cs`: five projects go from `ResearchProject` and the table. The other five change as
  above.
- `SaveFormat.cs`: `Version` 5, and `Read` checks the header's version before it reads the rest.
- `DemoTown.cs`: the demo researches Cement and Deep Mining and upgrades its Mine to a Deep Mine,
  with the Power it draws. The demo save is written again.
- **Models:** each family's `_2` model is deleted and its `_3` becomes `_2`, in the generator
  (`building_gen.py`), the `.obj` and `.mtl` sources, the `.glb` files, and the previews. A `-` in
  `preview.py --each` leaves a tile empty, for the two-level rows of `building_levels.png`.
- **Presentation:** the build menu, building panel, and research tree read the levels from the
  definitions. Only wording and comments that name a removed building change.
- **Bots:**
  - `Makers.BuildExtractors` left deep levels out, so nothing would work Rare Earths. It now takes a
    deep level for a deposit that no other level works.
  - The pump upgrade and deep site code follows the levels by definition and should need no change.
- **Tests and scenarios:** those that name a removed level or project, or level 3 of these families.
  They include `LevelTests`, `RenewablesTests`, `PowerTests`, `PumpTests`, and `DeepSiteTests`, and
  the scenarios `building-upgrade`, `power`, `power-consumers`, `process-speed`, `renewables`,
  `research`, and `showcase`.
- **The bots' test saves** (`Fixtures/*.save`) are converted: removed projects dropped, renamed ones
  renamed, and the version raised. Six of the ten hold level 2 Mines, and one a level 2 Water Pump.
  These become Deep Mines and a Pumping Station, which draw more Power, so each of those tests is
  checked to still show the situation it was saved for.
- **One bot test goes,** `PumpUpgradeTests`, with its save `seed33-pump-research`. It checked that a
  bot does not wait on a pump project whose fee takes Electric Motors, and no pump project does now.
- `SwitchBackTests` sets its Power up again around the Deep Mine's 20 (the Drill Rig drew 10).
- **The README's screenshot** is taken again from the `showcase` scenario.

## Blueprint updates

- `buildings.md`: the at a glance table, the tier table, Levels, and every mention of a removed
  level.
- `research.md`: the project table and Level projects.
- `resources.md`: what works each deposit and motherlode.
- `bots.md`: which building works Rare Earths.
- `saving.md`: the version.
- `presentation.md`, `testing.md`, `art-style.md`: names, test lists, and models.
- `docs/asset-pipeline.md`: how the levels overview is rendered.

## Verification

- **Unit tests:**
  - The five families have two levels and the other three have three.
  - Every level's project can be paid for with goods that can be made before it is done. This is a
    general check over all projects, so a cost like Deep Mining's motors cannot lock the game again.
  - The Deep Well can be reached with no Crude Oil.
  - A version 4 save is refused.
- `dotnet test` passes for the sim, bots, and integration projects.
- **Bots:** 24 Temperate worlds with 3 bot seeds each, before and after, judged by `compare`. At
  least as many launch, and the mean launch is no more than half an hour later. If it is later than
  that, the fees and costs are tuned before this is stamped.
- **By eye:** the build menu, the research tree with its new places, a Mine upgraded to a Deep Mine,
  and the demo town, windowed.
