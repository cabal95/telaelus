# Extractors split their work across every type in range

- Status: Implemented
- Id: 2612141256-split-extractor-work
- Depends-on: 2612141042-collector-and-hub-reach

## Summary

An extractor works one field of every resource type it can reach, sharing its speed evenly
among them, instead of working only the nearest field until it runs out. A type whose next unit
has nowhere to go drops out of the split until there is room, so the others speed up. Each
resource gets its own output buffer, so a Mine beside Iron Ore and Copper Ore holds up to 20 of
each.

## Motivation

A Mine placed to reach two Iron Ore fields often also reaches Stone. Today it works whichever
field is nearest, and if that is Stone it works Stone alone until the field runs out, which can
take hours. The player cannot place an extractor for the field they want without keeping every
other type out of its radius. With the split, the Mine still works Iron Ore at half speed from
the start, and at full speed once Stone storage fills.

## Design

### Worked fields

- An extractor keeps one **worked field per type** (`Building.WorkedFields`, a map from resource
  type to field), in place of its single current field. For each type it works (`Def.Works`) with
  a live field in its work area, the worked field is the one it already has while that field
  lasts, else the nearest live field of that type (the same distance rule as today). A second
  field of the same type is never worked at the same time: a Mine reaching two Iron Ore fields
  works one of them at its share, then the other when the first runs out.
- It looks again for fields when one of its worked fields depletes or is removed, and when a
  field is added to the world (a Forester's plot, for example). Otherwise its worked fields stay
  as they are.
- Progress is kept **per type** (`Building.FieldProgress`, seconds toward that type's next unit),
  so switching shares never loses work. A type that loses its last field in range loses its
  progress.

### The split

- Each tick, a worked type is **active** when its next unit (one unit, or what is left in the
  field if less) has room: storage when the network transfers that resource, else that type's
  buffer. With *n* active types, each gains `dt × speed / n` progress. Blocked types hold their
  progress. With iron, copper, and stone in range and stone storage full, iron and copper each work
  at half speed.
- A type delivers its unit when its progress reaches its time per unit (`UnitSeconds(type)`), as
  one type does today. Different types keep their own unit times, so a Mine working Iron Ore and
  Coal delivers each at its own pace over its share.
- A deep level (Deep Mine, Deep Well) with any live field in range works its fields this way;
  with none it works its site as today.

### Buffers

- A collector's buffer limit applies **per resource**: it may hold up to `OutputBuffer` of each
  type it yields that the network does not transfer. A Mine beside Iron Ore and Copper Ore
  before Material Transfer holds up to 20 of each, 40 in all. This applies to every collector, so
  a Quarry switched from Stone to Limestone also starts its Limestone at an empty buffer. Once a
  resource transfers, it goes into storage as today and takes no buffer.
- A truck still loads one resource per trip (`LoadFor`, unchanged). A collector counts as full
  for dispatch when any one resource is at its limit.
- The building panel's buffer row lists each resource against its own limit ("Iron Ore 12 / 20,
  Copper Ore 3 / 20").

### Status and the panel

- An extractor is working while any type is active. When every worked type is blocked, it is
  idle with the reason of the first worked type in its `Works` order ("Storage full: Stone" or
  "Full: waiting for pickup"). With no field in range it reads "No fields in range" as today.
- The panel's "Working on" row lists each worked type with its share and what its field has left
  ("Iron Ore 50% (120 left), Copper Ore 50% (80 left)"); a blocked type reads "waiting" in place
  of its share. The progress bar follows the active type nearest its next unit.
- `ExtractorsWorking(field)` lists the extractors that have the field among their worked fields.

### The bot

- The bot today places an extractor only where the nearest field in its radius is the wanted
  type. It now accepts any spot that reaches the wanted field. A search beside a field first looks,
  online only, for a spot that reaches no other type the extractor works, then for any spot.
- When every anchor near a target is full, the bot researches a Network Expansion only once that
  expansion's tier is unlocked; otherwise it places an Outpost. A locked tier waits on its unlock,
  which can wait on the very building being reached for. A first big run of this change stalled
  world 23 (bot seed 6) this way for 14 hours: the only Crude Oil in reach lay past a full Outpost,
  Network Expansion I is tier 3, and tier 3 waited on Electronics, which needed Plastic from that
  Oil Well. The split did not cause the deadlock, but it moved that run's hubs onto it.
- Wherever it reads an extractor's current field (what deposits an extractor works, whether a
  collector yields only Plenty resources, which collectors need trucks), it reads every worked
  type instead.

### Saves

- A save stores the worked fields and per-type progress. An older save's single current field
  loads as the worked field of its type with the building's progress; the other types are
  picked up on the first tick.

## Trials

Big runs (seeds 1 to 48, bot seeds 1 to 8, 30 h cap) against `20261214-090454-bigrun-reach`:

| | Baseline | Split only | Split with the tier check |
|---|---|---|---|
| Reached | 384 of 384 | 383 of 384 | 384 of 384 |
| Median | 11.5 h | 11.7 h | 11.7 h |
| Total game time | 4816.4 h | 4827.1 h | 4800.4 h |
| Total blackout | 160.2 h | 156.3 h | 166.7 h |

The first run (`20261214-112859-bigrun-split`) stalled world 23, bot seed 6, on the locked
Network Expansion described under "The bot". With the tier check
(`20261214-123208-bigrun-split-fix`), every run reaches the goal. Paired over all 384 runs, each
is 0.04 h faster (± 0.07 h standard error), 179 faster and 203 slower: no measurable change. By
world, the largest moves are world 47 (2.0 h faster) and world 32 (1.3 h slower).

The bot rarely puts an extractor where a second type would slow the one it wants, so the split
mostly changes play for a player who places by hand, as intended. The wall time split moved from
46% think, 52% sim to 43% think, 55% sim, which may be the split's cost in the sim (a list of
active types per extractor each tick); the bot run speed is looked at on its own next.

## Code changes

- `src/Telaelus.Sim/Building.cs`: `WorkedFields` and `FieldProgress` replace `CurrentField`.
- `src/Telaelus.Sim/Simulation.cs`: `StepExtractor` refreshes the worked fields and splits the
  speed among active types; `BufferHasRoom` checks the one type's amount; `BuildingStatusOf`
  for extractors; `ExtractorsWorking`; `RemoveField` clears the field from worked fields; a field
  counter tells extractors when to look again.
- `src/Telaelus.Sim/SimulationRenewables.cs`: `StepDeep` checks for any live field.
- `src/Telaelus.Sim/SimulationCapacity.cs`: the level part reads any worked field.
- `src/Telaelus.Sim/SimulationTrucks.cs`: the full check for dispatch is per resource.
- `src/Telaelus.Sim/SimulationSave.cs`, `SaveData.cs`: worked fields and progress, with the old
  field loaded as above.
- `src/Telaelus/Presentation/Ui/BuildingDetail.cs`: the buffer and "Working on" rows, and the
  progress bar.
- `src/Telaelus.Bots`: the tier check before a Network Expansion (`ExtendNetwork`), placement preference (`PlaceRequest.Prefer`, tried online only before the
  request's own test), `WorkedDeposits` (from `WorkShares`), `CollectsOnlyPlenty`,
  `WantedCollectors`, and the hand collection threshold (`HandCollectFraction` against the fullest
  resource).
- `src/Telaelus.Sim/SimulationTerrain.cs`: the test map's Titanium Ore field moves from map cell
  (13, 11) to (14, 12), still on the Desert, so the tests' Mine beside the Iron Ore reaches Iron
  Ore alone with the doubled work radius.
- `src/Telaelus/Testing/StateSnapshot.cs`: a building's `currentField` becomes `workedFields`.
- Tests: new `SplitWorkTests` (two types at half each, a full type dropping out, two fields of
  one type worked one at a time, per-resource buffers, loading an older save) and a truck test for
  the per-resource full check. Existing tests read the worked fields (`SimTestHelpers.OnlyWorked`).
  Tests whose extractors now reach a second type move their fields or buildings
  (`TwoMines_ShareAField`, the Material Transfer test), or now expect the split
  (`Mine_WorksEveryMineralDepositInRange_AtAShareEach`). With storage full, a transferred resource
  is no longer worked up to a waiting unit, so the storage-full research test expects no unit to
  come in after spending. In the bots, `FieldChoiceTests` also counts a Mine placed for another
  deposit that works Copper Ore (a Coal Mine reaches it now), and `BotRunTests` compares the
  report's play time to its tenth. A new `LockedExpansionTests` replays the world 23 save
  (`Fixtures/seed23-locked-expansion.save`) and expects an Outpost and the Oil Well.
- Scenarios: `building-detail.json` expects the Mine's "Working on" row to show Iron Ore and Stone
  at 50% each, and `resource-fields.json` expects its Mine to fill with Iron Ore and Coal at half
  speed each (and waits twice as long).
- Docs: buildings.md (Production, Buffers, status, truck dispatch), presentation.md (Working on,
  Buffer), resources.md (`ExtractorsWorking`, the test map's fields), saving.md, bots.md
  (placement), and testing.md.
