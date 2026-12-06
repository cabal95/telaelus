# Building Sizes

- Status: Implemented
- Id: 2612061527-building-sizes
- Depends-on: none

## Summary

Buildings come in three standard sizes, 6 x 6, 8 x 8, and 10 x 10, plus four custom ones (the HQ,
the Shipyard, the Small Hub, and the Relay), down from 17 sizes today. Nearly every building gets
bigger, so a launch-ready town spreads well past one screen. Existing models are scaled up to fit,
and the Water Wheel gets a new 6 x 6 model. Distances that assumed the old sizes (collector work
radii, network coverage and link radii, the HQ's landing pad) grow to match, so the game plays as
before at the larger scale. The real coverage and network redesign comes later (Outposts, and a
collector coverage pass).

## Motivation

From `TODO.md`: "Adjust building sizes. There are currently 17 different sizes. We should
probably get that down to 8 or less ... Right now my launch city looks incredibly haphazard
because of so many different sizes. Part of this would also be increasing the size of most
buildings. I feel like a full launch capable city shouldn't fit on a single screen."

Screenshots of a Smelter at 4 x 4, 6 x 6, and 8 x 8 beside the player, the HQ, and a tree field
(`test-output/size-look/`) set the scale: 8 x 8 reads right for a processing building, which
makes 6 x 6 the smallest standard size. The sizes are even numbers so construction pieces 2 cells
wide (the construction animations item, which comes after this) tile every standard size.

## Design

### Sizes

A leveled family keeps one size for all three levels, since it upgrades in place.

| Size | Buildings |
| --- | --- |
| 6 x 6 | Mine family (Drill Rig, Deep Mine); Lumber Camp family (Lumber Mill, Advanced Lumber Mill); Oil Well family (Oil Rig, Deep Well); Water Pump family (Pumping Station, Advanced Pumping Station); Sand Collector family (Sand Sifter, Sand Dredge); Quarry; Rock Crusher; Brine Well; Silo; Stockyard; Tank Farm; Warehouse; Vault; Burner Generator; Battery Bank; Sawmill; Concrete Mixer; Depot; Forester; Water Wheel |
| 8 x 8 | Smelter family (Steel Mill, Electric Smelter); Kiln family (Charcoal, Cement, Tile); Refinery; Glassworks; Electrolyzer; Fuel Plant; Chemical Plant; Fabricator; Electronics Works; Research Lab; Solar Array |
| 10 x 10 | Semiconductor Fab; Assembly Plant; Enrichment Plant; Fission Reactor |
| Custom | HQ 10 x 16 (from 6 x 10); Shipyard 12 x 20 (from 8 x 12); Small Hub 4 x 4 (from 1 x 1); Relay 4 x 4 (from 2 x 2) |

The Solar Array goes to 8 x 8 so a solar field looks substantial.

The hubs and the Relay share 4 x 4 as the network's own size class, ready for the Medium and
Large Hubs that Outposts will add as Small Hub levels.

### Distances that grow with the buildings

- **Collector work radii** grow by 1, so each collector reaches as far past its walls as it does
  today. The radius is measured from the building's center, which moves 1 cell further from its
  wall at 6 x 6. The changes: Mine and Lumber Camp 6 to 7; Lumber Mill, Advanced Lumber Mill, Drill
  Rig, and Deep Mine 8 to 9; Oil Well, Oil Rig, and Deep Well 3 to 4.
- **Network radii** grow by 1.5 (4 to 6 cells), so the same town needs the same hubs: the HQ's
  coverage 38 to 57 and link 44 to 66, the Small Hub's 11 to 16.5 and 22 to 33, and the Relay's 3
  to 4.5 and 90 to 135. Outposts retunes these properly later.
- **The HQ's landing pad** keeps its place on the HQ's front: `PadOffset` grows with the HQ's depth,
  3.6 to 6.6, so it stays 1.4 inside the HQ's front edge as before. A Depot's bays already scale with its footprint (`BayPosition`).

### Placement rules at the new sizes

- **OnSand and OnSaltFlat stay as they are:** every footprint cell on Sand (or SaltFlat). A 6 x 6
  footprint needs a 2 x 2 block of Sand map cells, so the Sand Collector family and the Brine Well
  need a real desert or salt flat, not a stray Sand cell. The bot pre-check shows whether every
  world still has such spots in reach.
- **The Forester** (OpenGrassCell) today is exactly one map cell, and its Wood plot grows on that
  cell. At 6 x 6 its footprint wraps one map cell with a one-cell ring: the center map cell is all
  Grass and grows the plot as today, and the ring is buildable ground (the model's fence and
  shed). Its ghost snaps to that (anchor at the map cell's corner less one).
- **The Water Wheel** (AcrossStraightRiver) becomes 6 x 6 the same way. Its footprint wraps one
  Straight river map cell with a one-cell ring, so the river's 2-cell channel runs through the
  center 2 x 6 strip, along the flow. The cells of that strip are river channel. The map cells
  upstream and downstream carry the river too, so the strip's end rows are channel. The two
  columns on each side are buildable bank. Facing works as today (North or South on a
  North-South river, East or West on an East-West one). Its ghost snaps to the river cell under
  the pointer, as the Forester's does.
- **Every other rule** (FacingWater, BesideMountain, the deep levels' sites, hub coverage by
  footprint) already works from the footprint and needs no change.

### Models

- **Scaled, not remodeled.** The asset factory scales each existing model to its new footprint
  with one uniform scale (the smaller of the width and depth ratios), centered. Where the shape
  changes (the Refinery 2 x 3 to 8 x 8, the Glassworks 3 x 6 to 8 x 8, and the others that become
  square), the model fills the footprint's long way, and a ground pad covers the rest so the
  footprint reads as the building's yard. Remodeling the worst-fitting ones is later work.
- **The Water Wheel's new model:** the wheel at about today's size, centered over the channel,
  with small support structures on the banks (a gear house, a footbridge or walkway, a power pole
  with its line).
- Every changed model ships with its kept preview, and the family overviews are re-rendered.

### Worlds, saves, and the town

- **The empty map** grows from 16 to 24 map cells so the larger HQ and the tests' layouts fit
  (`WorldSettings.BoundedSize`); the player still spawns at (32, 32) (`BoundedSpawn`). The test
  map stays 16 x 16, since terrain tests rely on its hand-made layout. Both HQ anchors move: the
  empty map's to (84, 2), the test map's to (22, 20). A generated world's spawn clearing (10 map
  cells) already holds a 10 x 16 HQ.
- **Older saves are refused:** `SaveFormat.Version` goes from 2 to 3, so a save from before this
  change shows as unsupported in the load list (the existing "Older" result) and does not load.
  `Save 1` and other saves from before are left behind.
- **The demo town** (`DemoTown.cs`) is laid out again at the new sizes, and the demo save and the
  splash image are rewritten.

### Camera

- The zoom limits stay (`MinSize` 16, `MaxSize` 40) unless the look shows the largest buildings
  cannot be seen whole. The intent is that a launch town no longer fits on one screen.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: every footprint, the collector work radii, and the network
  radii.
- `src/Telaelus.Sim/Simulation.cs` and `SimulationRenewables.cs`: the Forester's and the Water Wheel's wrapped footprints (`CanPlaceAcrossRiver`, the
  OpenGrassCell check), and `SnapAnchor` for both.
- `src/Telaelus.Sim/SimulationPad.cs`: `PadOffset`.
- `src/Telaelus.Sim/WorldSettings.cs` and `SimulationWorld.cs`: the empty map's size and both HQ anchors.
- `src/Telaelus.Sim/SaveFormat.cs`: `Version` 3.
- `src/Telaelus.Sim/DemoTown.cs`: the new layout.
- `src/asset-factory/tools/building_gen.py` (or the export step): the per-model scale and ground
  pad, and the new `water_wheel()`. Then the `.glb` files and previews.
- `src/Telaelus/Presentation`: nothing expected beyond the models. The ghost, outlines, plates, and
  minimap already follow the footprint. Checked in the look.
- `src/Telaelus.Bots`: placement search radii and the clear ring are in cells and may need to grow
  by 1.5. Adjusted if the batch run regresses.
- Tests: the sim tests (about 280 fixed placements), integration scenarios (about 185), and bot
  tests (about 24) are laid out again at the new sizes. This is the largest share of the work.
  New tests:
  - the footprint table;
  - a 6 x 6 collector reaching a field 4 cells past its wall;
  - OnSand refusing a 6 x 6 footprint with one cell off the Sand;
  - the Forester's wrapped plot;
  - the Water Wheel across a straight river, refused where the channel misses its center strip;
  - a version 2 save refused as older.

## Blueprint updates

- `docs/blueprints/buildings.md`: every size in the tables, the placement rules, the work radii,
  the network radii, the pad, and the Forester and Water Wheel.
- `docs/blueprints/art-style.md` and `docs/asset-pipeline.md`: model scaling and the ground pad.
- `docs/blueprints/world-generation.md` and `simulation.md`: the bounded map size.
- `docs/blueprints/bots.md`, if the planner changes.
- `docs/blueprints/testing.md`: the new tests.

## Verification

- `dotnet test src/Telaelus.Sim.Tests`, `src/Telaelus.Bots.Tests`, and
  `src/Telaelus.Integration.Tests` pass.
- The bot pre-check (`check --seeds 1-24`) still finds every world winnable, which shows the full
  Sand rule still leaves Sand spots in reach at 6 x 6, and a batch run against the last one still reaches the goal on
  every world. Launch times compared.
- A windowed look:
  - a town with one building of each size beside the player, HQ, and a tree field;
  - the Water Wheel on a river, with its wheel over the channel;
  - the Forester's plot inside its ring;
  - the rewritten demo save loading.
- A save from before this change shows as unsupported in the load list.

Results:

- Sim tests 493 pass, bot tests 79 pass, integration scenarios 95 pass.
- The pre-check finds all 24 worlds winnable. The batch run (`building-sizes-2`) reaches the
  launch on all 24, median 10.05 h against 10.49 h for the last batch (`pump-facing`); per world
  the median run is 1.5% longer (0.64 to 1.14 times).
- Looked at windowed: a Water Wheel across a straight river with its wheel over the channel, a
  Forester's saplings inside its ring, the showcase town, the building models scenario, the
  rewritten demo save, and the splash.

## Decisions

- The Small Hub is 4 x 4, matching the Relay.
- The Solar Array is 8 x 8.
- Older saves are refused rather than re-fitted.
- One changeset.
- Sand and salt flat buildings stay wholly on Sand or SaltFlat, so they need a real desert.

## Notes

- The test map stays 16 x 16: terrain tests rely on its hand-made layout. Only the empty map grew
  to 24 (Worlds above).
- `PadOffset` is 6.6, not the drafted 5.8: at 5.8 a truck's stop before backing on fell inside
  the 10 x 16 HQ's last row, so no truck could reach the pad. 6.6 keeps the pad 1.4 inside the
  HQ's front edge, as before.
- The load step that grew an older save's 2 x 2 Burner Generator to 4 x 4 (or refunded it) is
  removed with its "refunded" notification and tests: older saves are now refused before it
  could run.
- The Forester's model is scaled to 6 x 6 like the others (missed in the first pass).
- The hub detail's Reach row shows one decimal place (`BuildingDetail`), since the Small Hub's
  coverage is now 16.5.
- The first batch reached the launch on 22 of 24 worlds; two bot fixes brought it to 24:
  - A collect the sim would serve from a nearer field: the player had stopped in the one-cell gap
    between a Lumber Camp and a Stone field, nearer the field, and harvested Stone (storage full)
    for an hour. It now walks to the building's far side from that field first.
  - A hub placed to bring an offline spot onto the network now keeps clear of that spot's
    footprint and ring; a Relay had taken the only Mine spot beside a Sulfur field.
- One crossing bot test, `NoCrossingIsFound_WhenTheWayRoundPassesCellsWithBlockedCenters`, is
  removed: blocking a gap cell's center with a 4 x 4 hub now fills the whole cell, so the layout it
  tested can no longer be built, and on the larger empty map it passed whatever the code did.
- The menu town (`town_layout.py`, `Town.tscn`) is spread out 1.75 times with its camera pulled
  back (size 58), so the larger models do not overlap.
- Two scaled models are much taller than before: the Small Hub (4 times, about 6.2) and the Silo
  (3 times, about 7.5), against the HQ's 6.6. Left for a later remodel.
- After the `.glb` files change, Godot keeps drawing the old models until it imports again (the
  editor does this on open; headless runs need `--import`).
