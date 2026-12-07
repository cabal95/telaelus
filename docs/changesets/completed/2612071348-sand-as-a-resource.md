# Sand as a resource

- Status: Implemented
- Id: 2612071348-sand-as-a-resource
- Depends-on: none

## Summary

Sand stops being capacity and becomes a stored resource like Stone. Deserts get **Sand fields**,
which the player harvests by hand and a new single-level extractor, the **Sand Pit**, works. The Glassworks and Concrete Mixer take Sand as
a recipe input instead of drawing it. The Rock Crusher becomes a plain processor that turns Stone
into Sand. The Sand Collector moves behind a new tier 2 research, **Sand Collection**, and becomes a
slow collector that gathers Sand from any desert ground without a field, like the Quarry; its
Sand Sifter and Sand Dredge levels gather faster. Capacity is left with Power and Water.

## Motivation

Sand is the only capacity that is fed from storage (the Rock Crusher eats Stone to supply it) and
the only input of a tier gate (Glass for the Steel Works research, and with Outposts, for the
Outposts research too). That mix breaks the rules everything else follows:

- **Demand stops at the capacity.** A recipe chain (Glass from Sand, Sand from Stone) is something
  a player or the bot can follow back to a field. A capacity has no stock to want, so "the
  Glassworks is in blackout" never turns into "go and get Stone".
- **It competes unseen.** A Rock Crusher drains Stone from the pile builds pay from, 12 a minute
  each at the Outposts values, with no hold and nothing on screen tying a stalled build to it.
- **It cannot be bootstrapped by hand.** Every other tier 1 chain falls back to the player's hands
  when no extractor can reach its field. Sand cannot, because there is nothing to carry.

The Outposts changeset (`docs/changesets/outposts.md`, Accepted, not yet landed) limits how far
the network reaches before tier 2, which turned this from an oddity into a wall: the first bot
batch stalled on 19 of 24 worlds for want of Sand in reach. Its interim answer (the Rock Crusher
at tier 1, rested and fed by bot rules written for it alone) worked on some worlds, but each rule
exposed the next edge case: crushers eating a build's Stone, waking for a single unit, a demand
that fed back on itself, crushers feeding a Concrete Mixer whose Concrete nobody wanted. As a
stored resource, Sand uses the machinery every other resource already has (holds, storage
limits, trucks, recipe demand, hand harvest), and "this world is slow" stays distinct from "this
world cannot be won", which the bots need to report for a future hard mode that lands the
player in any biome.

## Design

### Sand, the resource

- `ResourceType.Sand` becomes a Deposit (it was TerrainSourced): hand-harvestable, 4 s a unit by
  hand (Stone takes 6). It is Bulk, so it has its own per-type limit and shares no room with
  Stone, at Stone's amounts: 100 from the HQ, 300 per Silo set to it, 200 per Stockyard.
- It is no longer capacity: `CapacityResources.CapacityOf(Sand)` is null and `CapacityType` is
  Power and Water. Sand shows in the top bar and pins like any stored resource; its capacity
  readout goes.
- It is still discovered when a Sand map cell is first explored, and also when a Sand field is
  seen, so the build menu and top bar show it as soon as either exists.

### Sand fields

- A new deposit field type, Sand, placed only in the Desert biome (where all generated Sand
  terrain is). Desert field weights become Sand (3), Crude Oil (2), Copper Ore (1), Bauxite (1),
  Titanium Ore (1), so about three in eight desert fields are Sand, at the desert's amount of
  1000 a field.
- The **Sand Pit** (new, `BuildingType.SandPit`) is the extractor for Sand fields and works
  nothing else: tier 1, 6 x 6, 20 Wood and 10 Stone, work radius 7, speed 1, so it makes 1 Sand
  every 4 s, enough for one and a half Glassworks. It has one level and no upgrades. The Mine's
  works list is unchanged. Its model is a shallow excavated pit with a sand heap and a wooden
  sluice, in the Sand Collector's tan identity color.
- No Sand is placed near the spawn on purpose: a world with no desert in reach gets its tier 1
  Sand by hand from the nearest desert.
- A Sand field is a low mound of rippled sand, three variants (`sand_a`, `sand_b`, `sand_c`) like
  every deposit, and blocks movement until depleted like any field.
- Chunks saved before this change keep the fields they were generated with, so a desert explored
  in an older save has no Sand fields; its Sand comes from the Rock Crusher or, after the research,
  the Sand Collector.

### What uses Sand

| Building | Was | Becomes |
|---|---|---|
| Glassworks | draws 2 Sand; no inputs to 1 Glass, 12 s | 2 Sand to 1 Glass, 12 s; burns fuel as now |
| Concrete Mixer | draws 10 Power, 2 Sand, 2 Water; 1 Cement to 2 Concrete, 10 s | draws 10 Power, 2 Water; 1 Cement and 2 Sand to 2 Concrete, 10 s |

A Glassworks at full speed takes 1 Sand every 6 s, the same pace its 2 Sand draw implied.

### The Rock Crusher

- A processor with one recipe: 2 Stone to 1 Sand, 10 s, drawing 15 Power. Tier 2 and its cost
  (30 Iron, 10 Steel, 20 Stone) are unchanged on main.
- It takes Stone from storage like every processor, so the bot's and the player's holds, storage
  limits, and "Waiting for Stone" all apply to it, and it stops when its Sand is at its limit.
- `BuildingDef.Eats`, `Building.FeedLeft` and `Starved`, and `Simulation.Feed` go: the crusher was
  their only user.

### The Sand Collector family

- The **Sand Collection** research (tier 2, 600 s, 30 Iron and 10 Glass, no prerequisite)
  unlocks the Sand Collector. Sand Sifting now requires Sand Collection; Dredging still requires
  Sand Sifting.
- Each level becomes a collector without a field (`ProduceSeconds`, like the Quarry): it stands on
  Sand (placement OnSand, unchanged) and gathers 1 Sand each cycle into its buffer of 40, which
  trucks and the player collect like any collector's. Each level now draws Power, and its costs
  take Lumber where they took Wood.

| Level | Cost | Draws | Gathers |
|---|---|---|---|
| Sand Collector | 20 Lumber, 10 Stone, 10 Concrete | 5 Power | 1 Sand every 16 s |
| Sand Sifter | 20 Lumber, 10 Stone, 20 Iron, 10 Steel | 10 Power | 1 Sand every 12 s |
| Sand Dredge | 20 Lumber, 10 Stone, 20 Iron, 40 Steel, 20 Concrete | 15 Power | 1 Sand every 8 s |

A Glassworks takes 1 Sand every 6 s, so the Collector feeds under two fifths of one, the Sifter
half, and the Dredge three quarters, all slower than a Sand Pit on a field; their worth is that they
need no field and never run out. The Collector's 10 Concrete makes no deadlock: Concrete needs
Sand, but by tier 2 a Sand Pit, the player's hands, or a Rock Crusher already supply it, and the
Collector was never the first source. These are placeholders for the bots and play to tune.

### Tier 1 Sand

At tier 1 Sand comes from desert Sand fields, by hand or a Sand Pit; on main the network can chain hubs
out to a desert. The crusher and the collector both wait for tier 2. When Outposts lands after
this change, its "Sand within tier 1 reach" section is reworked against this one: the likely shape
is the Rock Crusher at tier 1 as the costly no-desert route (a plain recipe now, so no bot rest or
feed rules), and far desert fields harvested by hand until an Outpost reaches them.

### Existing saves and the demo

- The save keeps its version if loading needs nothing new. Sand in an old save's stockpile is
  absent, so it starts at 0. A Glassworks or Concrete Mixer in an old save simply starts waiting
  for Sand; a Rock Crusher loads as the processor; a Sand Collector loads as the collector with an
  empty buffer and stays placed even before Sand Collection is researched.
- `DemoTown` and the demo save are rewritten if the demo uses a Sand Collector or a Glassworks.

### Presentation

- Sand drops out of the capacity readouts: the top bar's capacity row, the building detail's
  draws and supplies, the placement tooltip's capacity line, the blackout notifications, and the
  `StateSnapshot` capacity list.
- Sand gains what any stored resource has: a top bar pin, the item icon it already has, storage
  rows, buffer and recipe rows on the Glassworks, Concrete Mixer, Rock Crusher, and the Sand
  Collector family, and the new Sand Pit (build menu, tier 1, after the Mine).
- Building descriptions: Sand Pit "Digs Sand from a Sand field."; Glassworks "Makes Glass from
  Sand; burns fuel."; Rock Crusher "Crushes Stone into Sand; needs Power."; Sand Collector "Slowly
  gathers Sand from desert ground; needs Power."; Sand Sifter "Gathers Sand faster than a
  Collector; needs Power."; Sand Dredge "Gathers Sand twice as fast as a Collector; needs
  Power."; Concrete Mixer "Mixes Cement and Sand into
  Concrete; needs Power and Water.".

### Bots

- Sand is a deposit to the planner: it explores for a Sand field, places a Sand Pit on one, and
  harvests by hand until the Sand Pit stands, the same path as Copper Ore.
- The Rock Crusher is a second maker of Sand, chosen the way a fallback is (Coal to Charcoal) when
  no Sand field is found within the search time or reach.
- The Sand capacity code goes: the provider choice that swapped in a Rock Crusher with no Sand
  discovered, and the Sand Collector as a capacity provider. The Sand Collector is built (after
  Sand Collection) as a collector beside its demand, using the existing OnSand placement search.
- The bill of materials and the pre-check count Sand fields like any deposit's.

## Code changes

- `Telaelus.Sim`: `ResourceDefs` (Sand a Deposit with Bulk storage), `CapacityType` and
  `CapacityResources` (no Sand), `BuildingDefs` (Glassworks and Concrete Mixer recipes and draws,
  Rock Crusher recipe, Sand Collector family as `ProduceSeconds` collectors with their new
  costs and draws, the new Sand Pit, descriptions), `BuildingType` (SandPit), `ResearchDefs` (Sand Collection, Sand Sifting's prerequisite), the Desert
  `BiomeDef.FieldWeights`, `SimulationDiscovery` (a seen Sand field), and removal of `Eats`,
  `FeedLeft`, `Starved`, and `Feed`.
- `Telaelus/Presentation`: top bar, building detail, placement tooltip, notifications, status
  strip, and node models (the Sand field spec); `Testing/StateSnapshot.cs`.
- `src/asset-factory`: a Sand field generator for `sand_a`, `sand_b`, `sand_c` (exported under
  `assets/models/nature/`) and a Sand Pit building model (under `assets/models/buildings/`), with
  their kept previews; `BuildingModels` maps the Sand Pit.
- `Telaelus.Bots`: `Planning/Makers.cs` (Sand's deposit and crusher routes), `PlannerBot.Capacity`
  (no Sand provider path), the Sand Collector as a collector, and the BOM and pre-check.
- Tests: `CapacityTests`, `RenewablesTests`, `ResourceTests`, `StorageTests`, `DiscoveryTests`,
  `LevelTests`, `LaterTiersTests`, `BuildingTableTests`, `ResearchTests`, and the bot tests that
  name Sand (`StorageTests`, `PlacementTests`, `BillOfMaterialsTests`).

## Blueprint updates

- **resources.md**: Sand a hand-harvestable Deposit with Bulk storage; the capacity section lists
  only Water; the Unlimited storage row only Water; Sand fields in the deposit and amount tables.
- **buildings.md**: capacity is Power and Water; the Glassworks, Concrete Mixer, and Rock Crusher
  rows and recipes; the Sand Collector family as collectors without a field, with their new costs
  and draws; the Sand Pit (type list, tier 1, extractor rows, description, model); tiers (Sand
  Collector at tier 2 by Sand Collection); descriptions; the `Eats` text goes.
- **research.md**: Sand Collection, and Sand Sifting's prerequisite.
- **world-generation.md** and **terrain.md**: the Desert field weights and fields.
- **presentation.md** and **ui-style.md**: Sand out of the capacity readouts and colors, in as a
  stored resource.
- **art-style.md**: the Sand field models.
- **bots.md**: Sand as a deposit, the crusher as its fallback maker, the Sand Collector as a
  collector.
- **testing.md**: the changed tests and scenarios.
- **docs/game-plan.md**: Sand moves from "Raw, infinite" capacity to a deposit.

## Verification

- Sim tests: a Sand field harvested by hand and by a Sand Pit, and a Sand Pit working nothing else; a Glassworks making Glass from stored
  Sand and waiting without it; a Concrete Mixer taking Cement and Sand; a Rock Crusher turning 2
  Stone into 1 Sand each 10 s and stopping at the Sand limit; each Sand Collector level gathering
  at its rate on Sand ground and refusing other ground; Sand Collection unlocking the Collector;
  desert world generation placing Sand fields and no other biome doing so; an old save loading
  with its Glassworks waiting for Sand.
- Integration scenarios: the top bar without a Sand capacity readout and with a Sand pin; the build
  menu with the Sand Collector locked at tier 1; the Glassworks detail showing its Sand input.
- Bot runs: the 24-seed batch, compared with the last batch before this change, reporting per seed
  whether it reached, how long it took, and whether a stall is slow or stopped.
- Kept previews for the Sand field and Sand Pit models, reviewed.

## Decisions

1. Sand fields get a dedicated extractor, the Sand Pit: one level, no upgrades.
2. No Sand is forced near the spawn.
3. The Sand Collector family's costs take Lumber for Wood, and the Collector adds 10 Concrete.
   Sand Collection's research cost (30 Iron, 10 Glass) is a placeholder; it sits before Sand
   Sifting in that column of the tree.
4. Every Sand Collector level draws Power: 5, 10, 15.

## Implementation notes

- The Sand Sifter costs 10 Concrete too (the table above left it out), so each level's cost
  includes the level below's, as every family's does.
- Old saves store a Sand capacity reading. The save's capacity entries now keep their type as
  text, and a load skips a type that no longer exists, so those saves still load.
- The bots get Sand from Sand fields and fall back to the Rock Crusher through a new "made
  instead" choice in their input preferences (the milestone reads "Sand to Rock Crusher"). They do
  not build Sand Collectors.
- The minimap gives Sand fields their own color, brighter than Sand ground.
- The integration scenario `capacity.json` became `sand.json`; at tier 1 the build menu hides the
  Sand Collector like any tier 2 building, and lists it locked on the Tier 2 page.
