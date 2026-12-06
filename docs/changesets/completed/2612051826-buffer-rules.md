# Buffer Rules

- Status: Implemented
- Id: 2612051826-buffer-rules
- Depends-on: none

## Summary

Processors lose their output buffers: a finished cycle waits for storage room, and a full storage
stops new cycles at once. Collectors put a resource that Material Transfer covers straight into
storage instead of their buffer, and wait at the field when storage is full. When a transfer
project completes, every collector's buffered units of the resources it covers move into storage
at once, past the limits if they must. Buffers stay for what still needs hand collection or
trucks.

## Motivation

From `TODO.md`: "A smelter was seen holding a local buffer of Iron when the HQ ran out of
storage. Check whether buffers fill when they should not", and the Ponderings item "Should we
disable building buffers once a Material Transfer tier covers that building?"

An inquiry of the 30 buildings with an output buffer found two problems:

- **Processors** (19 at 10 units, the Shipyard at 2) work only online and drain their buffer into
  storage every tick, so the buffer holds anything only when storage is full. Then the processor
  keeps starting cycles, taking inputs from storage and hiding up to 10 outputs, and reports
  Working until the buffer fills (`OutputsHaveRoom`, `Deliver`). After a recipe switch the old
  output stays in the buffer, counts against it, and can block the new recipe when that output's
  storage is full too. Trucks never serve processors, so the buffer does nothing else.
- **Collectors** (the Mine, Lumber Camp, Oil Well, Quarry, Drill Rig, and their levels;
  10 to 40 units) keep units for hand collection and trucks, which is their design before
  research. Once Material Transfer covers a resource, each unit still goes into the buffer, which
  drains into storage each tick as room allows (`TransferFromCollectors`). So every collector is
  hidden storage past the limit: with storage full a Lumber Camp fills its 20 Wood, and when the
  player spends Wood the camp refills storage the next tick, so the reserve seems not to move.

## Design

### Processors

- No processor has an output buffer (`OutputBuffer` 0 on all 20). A cycle starts only when its
  inputs are in storage and its outputs fit in storage (`OutputsFit`); a finished cycle whose
  outputs no longer fit waits, progress held at the cycle time, and delivers as soon as they do,
  as it does today once its buffer is full.
- So a processor with full storage takes no inputs and shows "Storage full: Iron" at once. A
  recipe switch has nothing left behind to carry.
- The detail panel shows no Buffer row for a processor, nor for a collector whose buffer is empty
  and whose every yield (its fields in range, or its output choices) is transferred
  (`Simulation.UsesBuffer`). A Mine beside Titanium Ore keeps the row.

### Collectors

- When a collector's unit is ready, its resource decides where it goes:
  - **Transferred** (`Transfers(type)`: a complete Material Transfer project covers it, and the
    collector is online, as every working collector is): straight into storage. With no room for
    the unit, it waits at the field (progress held at the unit's time), and the collector is idle
    with "Storage full: Wood".
  - **Not transferred** (before the research, and Titanium Ore, Rare Earths, Uranium Ore, and
    Crystals always): into the buffer, as today, for hand collection and trucks; "Full:
    waiting for pickup" when it has no room.
- A collector that works several resources decides per unit: a Mine on Titanium Ore beside Iron
  Ore buffers the Titanium and stores the Iron.
- Trucks and hand collection are unchanged; they find only the resources that still buffer.
- `TransferFromCollectors` goes: nothing transferred is buffered after the settle below.

### Settling buffers

- **When a project completes** (by research or `Debug.SetResearchProgress`), every collector,
  online or offline, moves all it holds of the resources that project transfers into storage at
  once, past the limits if storage has no room (as a building's return does today). Storage over
  its limit takes nothing more of that resource until it falls under, as with any return.
- **When a save loads**, the same settle runs for every complete project, and every processor's
  buffered output moves into storage past the limits, so old saves meet the new rules.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: `OutputBuffer` removed from every processor.
- `src/Telaelus.Sim/Simulation.cs`: `OutputsHaveRoom` and `Deliver` lose the buffer branch;
  `StepExtractor` delivers a transferred unit to storage when it fits, else holds it; a
  transferred unit's status "Storage full: <type>".
- `src/Telaelus.Sim/SimulationRenewables.cs`: `StepProducer` (the Quarry and the deep levels'
  sites) the same.
- `src/Telaelus.Sim/SimulationResearch.cs`: one place completes a project (`CompleteResearch`,
  used by the research step and the debug setter), which settles collector buffers;
  `TransferFromCollectors` removed.
- `src/Telaelus.Sim/SimulationNetwork.cs`: `DrainOutput` removed; a settle helper moving a
  building's buffered types into storage past the limits (from `ReturnBuffers`).
- `src/Telaelus.Sim/SimulationSave.cs`: the settle on load.
- `src/Telaelus/Presentation/Ui/BuildingDetail.cs`: the Buffer row asks `UsesBuffer` (new, in
  `SimulationNetwork.cs`).
- `src/Telaelus.Bots`: the planner's hauling and hand collection read buffers; they should see
  only untransferred resources there now. Checked by a batch run, adjusted only if it regresses.
- Tests:
  - `StorageTests`: the two processor buffer tests become: with storage full a Smelter takes no
    Iron Ore and reports "Storage full: Iron"; a finished cycle waits and delivers when room
    appears.
  - New collector cases: with Material Transfer, a Lumber Camp's Wood goes to storage and its
    buffer stays empty; with storage full the unit waits and the status says so; spending Wood
    lowers the stock and it does not jump back; a Mine buffers Titanium Ore but stores Iron Ore.
  - New settle cases: completing Material Transfer moves a camp's 20 buffered Wood into storage
    past the limit (offline camps too), leaving untransferred types; a save with buffered
    processor output loads with it in storage.
  - Existing tests that read a processor's buffer, and scenarios using `fillBuffer` on a
    processor, updated.

## Blueprint updates

- `docs/blueprints/buildings.md`: Buffers (collectors only, and only for what is not transferred),
  Production (processors deliver to storage or wait; collectors' transferred units to storage),
  the status texts, the consumers table's Buffer column and the "output buffer of 10" mentions.
- `docs/blueprints/research.md`: Transfer becomes delivery at the collector plus the settle on
  completion.
- `docs/blueprints/resources.md`: hand collection only from collectors.
- `docs/blueprints/bots.md`, if the planner changes.

## Verification

- `dotnet test src/Telaelus.Sim.Tests`: 493 pass.
- `dotnet test src/Telaelus.Bots.Tests`: 80 pass.
- `dotnet test src/Telaelus.Integration.Tests`: 93 pass.
- Bot batch `20261205-182233-buffer-rules` (`run --seeds 1-24 --max-hours 30`) against
  `20261205-155300-bridge-judgement`: all 24 worlds reach the goal in both. Goal met, mean
  12:12:26 (was 12:14:25), median 10:30:32 (was 10:25:02). Material Transfer researched at 3:08:42
  in both, Advanced Material Transfer at 6:11:17 (was 6:10:42), Shipyard built at 11:02:04 (was
  11:00:39). The batch summary carries no hauling counts, so those were not compared; the times
  show no regression, and the planner was left unchanged.
- Windowed look: a Smelter with full Iron storage reads "Idle: Storage full: Iron" with its 10
  Iron Ore untouched and no Buffer row. A Lumber Camp after Material Transfer took Wood from 95
  to 100, then read "Idle: Storage full: Wood" with no Buffer row.

## Notes

- The Brine Well was first listed here as a collector. It is a processor (a recipe building), so
  it is one of the 20 that lose their buffer, and its Lithium goes to storage like any processor
  output; the Design and Code changes text was corrected.
- The planned recipe-switch test was dropped: it passed on the old code too, so it proved
  nothing. With no processor buffer, nothing is left behind to carry into a new recipe.
- Refinery tests gained a Tank Farm: Kerosene has no storage without one, and the old buffer had
  been its only sink.
- The first build still showed a transferred collector's Buffer row ("empty / 20"); review caught
  it, and the row now hides through `UsesBuffer`.
