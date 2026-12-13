# Slower Mines and Lumber Camps, a stronger Water Wheel, cheaper roads, and no pump-level wait

- Status: Implemented
- Id: 2612121927-balance-extractors-wheel-roads
- Depends-on: 2612121825-charcoal-kiln-two-wood-to-three

## Summary

Four balance items from the TODO:

- Every level of the Mine and Lumber Camp families takes twice as long per unit.
- The Water Wheel supplies 10 Power, up from 5.
- A road tile costs 2 Stone, or 3 Stone where it covers soft ground.

It also fixes a bot deadlock the slower extractors exposed: Water for a building no longer waits on
a pump level whose research fee needs that building.

## Motivation

From the TODO's Balancing list. The Mine and Lumber Camp gather too fast for how cheap they are.
The Water Wheel's 5 Power is too little to be worth building. Roads cost 4 Stone a tile on firm
ground and 8 on soft ground, which is a lot for something laid tile by tile.

## Design

**Extractor time per unit.** A deposit's gather time (`ResourceDef.GatherSeconds`) is also the
time a hand-gathering player divides by `HandGatherSpeed`, so it stays as it is. Instead, a
building definition gets a gather-time factor (`BuildingDef.GatherTimeFactor`, default 1). The
time an extractor takes per unit at 100% speed is the deposit's gather time times the factor
(`BuildingDef.UnitSeconds`). The Mine, Drill Rig, Deep Mine, Lumber Camp, Lumber Mill, and
Advanced Lumber Mill have a factor of 2, so each level keeps its speed over the level below but
does half the work. A level 1 Mine takes 16 s for Iron Ore, and a Drill Rig takes 9.1 s. The Sand Pit and
the Oil Well family keep a factor of 1. So do the Deep Mine's worked-out rate (`ProduceSeconds`)
and hand gathering. The bot's rate estimates (the bill of materials, a deep site's field hours)
and the building panel's progress bar use the same time per unit.

**Water Wheel.** Its Power supply is 10.

**Road cost.** A road tile is 2 x 2 cells and is laid whole. Its Stone is 0.5 a cell, or 0.75 on
Sand, Snow, and Mud, rounded to a whole number, with halves rounding up. So a tile is 2 Stone on
firm ground, 2 with one soft cell, and 3 with two or more. Terrain is set per map cell (4 x 4 fine
cells) and a tile lies inside one, so today a tile is all firm (2) or all soft (3); the rounding
holds should terrain get finer. The build menu and placement tooltip read the cost from the sim
(`Simulation.RoadTileCostWith`). Bridges are unchanged.

**Pump-level wait.** With Water short and no online spot for a new pump, the bot upgrades a pump
standing first, researching the level when it is locked. It now does so only when the level is open
or its research runs or can start now (prerequisites done, fee paid or in stock,
`Simulation.CanStartResearch`). Otherwise it goes on to a new pump, whose search reaches the
network out. Advanced Pumping's fee takes 10 Electric Motors, made from Copper Wire that only the
Electronics Works makes; an Electronics Works waiting on Water for itself would wait forever.

**Unchanged.** Hand gathering, the Sand Pit, the Oil Well family, the Quarry, the Deep Mine's
worked-out rate, and the extractors' costs and draws.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: `GatherTimeFactor` and `UnitSeconds`; factor 2 on the six
  levels; the Water Wheel's supply.
- `src/Telaelus.Sim/Simulation.cs`: an extractor's unit takes `UnitSeconds`.
- `src/Telaelus.Sim/SimulationRoads.cs`: `RoadTileCost` and `RoadTileCostWith`;
  `src/Telaelus/Presentation/Ui/BuildMenu.cs` and `src/Telaelus/Presentation/BuildController.cs`
  read the road cost from it.
- `src/Telaelus.Bots/Bot/PlannerBot.Deep.cs`, `src/Telaelus.Bots/Planning/BillOfMaterials.cs`,
  `src/Telaelus/Presentation/Ui/BuildingDetail.cs`: time per unit from `UnitSeconds`.
- `src/Telaelus.Sim/DemoTown.cs`: two more Mines on the Iron Ore field (the demo save rewritten).
- `src/Telaelus.Bots/Bot/PlannerBot.Capacity.cs`: the pump upgrade only when its level is within
  reach (`LevelWithin`).
- `src/Telaelus.Integration.Tests/Scenarios/roads.json`: the Stone a road takes and gives back.
- Tests: extractor rates, road tile costs, the Water Wheel's supply, the building table, the truck
  balance, the demo town, and a bot test on the 33-4 save (`PumpUpgradeTests`, fixture
  `seed33-pump-research.save`).

## Blueprint updates

- `docs/blueprints/buildings.md`: the extractor rate, the "At a glance" table, the Water Wheel.
- `docs/blueprints/resources.md`: the gather time is a level 1 extractor's at factor 1.
- `docs/blueprints/terrain.md`: road tile cost.
- `docs/blueprints/testing.md`: the tests that changed.
- `docs/blueprints/saving.md`: the demo town's Iron Ore Mines.
- `docs/blueprints/bots.md`: the pump upgrade's research must be startable.

## Verification

- Sim, bot, and integration tests pass.
- Three 48x8 runs (worlds 1 to 48, bot seeds 1 to 8) against `20261212-181419-bigrun-kiln`: the
  extractor change alone, all four balance changes, and all four with the deadlock fix. Each is
  checked for stalls and compared with the one before.

## Results

- Part 1, the extractor change alone (`20261212-184448-bigrun-extractors`) against
  `20261212-181419-bigrun-kiln`: 383 reach and 1 stalls (all 384 reached before); +0.96 h per run
  ± 0.07 h (90 faster, 293 slower); median 9.3 h to 10.2 h; total game time 3937.8 h to 4319.6 h;
  total blackout 63.7 h to 110.0 h. The biggest slowdowns are 40-2 (+7.4 h), 2-3 (+6.6 h), and
  34-8 (+6.0 h).
- The stall, 33-4 at 7.3 h ("working on Electronics Works"), is a bot deadlock the new timing
  exposes. The Electronics Works needs 2 Water with Water at 10 of 10. With no online spot for a
  new pump, the bot upgrades its Pumping Station to an Advanced Pumping Station first. That level
  needs Advanced Pumping research, whose fee takes 10 Electric Motors, which need Copper Wire from
  the Electronics Works. The upgrade reports Waiting, not Blocked, so the bot never reaches out for
  a new pump instead.
- Part 2, all four balance changes (`20261212-190049-bigrun-balance4`) against part 1: the same
  383 reach and 33-4 stalls the same way; -0.03 h per run ± 0.01 h (41 faster, 21 slower; 320 of
  384 play exactly as before, since only a Water Wheel the bot builds changes anything: it lays no
  roads); total blackout 110.0 h to 106.4 h. Against `20261212-181419-bigrun-kiln`: +0.93 h per run
  ± 0.07 h.
- Final, all four with the deadlock fix (`20261212-191434-bigrun-balance4-pumpfix`) against
  part 2: all 384 reach (33-4 at 10.4 h); -0.00 h per run ± 0.03 h elsewhere (177 faster, 157
  slower), so neutral; total blackout 106.4 h to 117.1 h. Against
  `20261212-181419-bigrun-kiln`: all 384 reach, as before; +0.93 h per run ± 0.07 h (95 faster,
  289 slower); median 9.3 h to 10.2 h; total game time 3937.8 h to 4294.8 h; total blackout 63.7 h
  to 117.1 h.
- The pump test fails without the fix: no Water Pump is placed and no Electronics Works stands.
- Sim (538), bot (137), and integration (97) tests pass; `field-detail.json` and
  `resource-fields.json` wait twice as long for a Mine's unit.
- The demo town needs two more Mines on its Iron Ore field to keep its four Smelters fed.

## Decisions

- Slow the extractors through a factor on the building, not the deposit's gather time, so hand
  gathering keeps its pace.
- Leave the Deep Mine's worked-out rate as it is: the TODO is about field work.
- Round a road tile's cost with halves up, so a tile half on soft ground costs 3.
