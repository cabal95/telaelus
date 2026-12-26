# Testing Blueprint

## Overview

Automated tests guard behavior that already works, at two levels. **Sim unit tests** test the
simulation in a plain xunit.v3 project that runs without the engine. **Scenarios** are JSON files
that drive the real game (setup, injected input, waits, screenshots, expectations); kept
scenarios run headless as **integration tests**, one test per file. Both gate a changeset before
it is stamped Implemented (see `docs/development.md`). The **live control channel** accepts the
same commands over local HTTP, so an agent can drive a running game interactively, including
pausing it and stepping frame by frame.

## Current state

### Sim unit tests

- **Project:** `src/Telaelus.Sim.Tests/Telaelus.Sim.Tests.csproj`, net10.0, xunit.v3, with a
  `ProjectReference` to `Telaelus.Sim`. It is listed in `Telaelus.slnx` and sits beside the Godot project,
  so Godot never imports it.
- **Engine-free:** `Telaelus.Sim` uses only Godot's math types from the `GodotSharp` package, which
  are plain managed structs, so the tests need no Godot install, window, or editor.
- **Run:** `dotnet test src/Telaelus.Sim.Tests`. The suite takes about 5 s.
- **Test runner:** the three test projects (sim, bots, integration) are xunit.v3 test executables
  (`OutputType` `Exe`) on the Microsoft Testing Platform. `global.json` at the repo root sets
  `dotnet test` to that platform's mode, which needs the .NET SDK 10.0 or later; Visual Studio and
  Rider run the projects in Test Explorer directly.
- **Parallel:** each test project's `AssemblyInfo.cs` sets `[assembly: Parallelization(Mode =
  ParallelMode.All)]` (from `Xunit.v3` and `Xunit.Sdk`), so tests in the same class, and the rows of
  one theory, run in parallel with each other, one thread per CPU thread. A test shares nothing
  mutable with another: each builds its own `Simulation` or bot run, and shared statics are
  read-only tables, `Lazy<T>`, or thread-safe caches.
- **Picking tests:** `--filter-class` and `--filter-method` take names with `*` wildcards (for
  example `dotnet test src/Telaelus.Sim.Tests --filter-class "*TruckBalanceTests"`); the VSTest
  form `--filter "FullyQualifiedName~TruckBalanceTests"` also works.

### The seam rule

- The sim may use Godot math types only: `Vector2`, `Vector3`, `Quaternion`, and `Mathf`. Any engine object
  (anything derived from `GodotObject`) needs the native engine.
- `SeamTests` reads `Telaelus.Sim.dll`'s metadata and fails, naming the type, if the sim references
  any Godot type outside that allow-list. This matters because actually *running* engine code
  outside the engine does not fail a test cleanly: it crashes the test host with an access
  violation and the whole run is reported as aborted.
- Shared sim code never names the planet namespace (see "Code layout" in simulation.md).
  `SeamTests` reads every `.cs` file under `src/Telaelus.Sim`, skips the `Planets`, `Saves`, and
  `Sessions` folders, strips comments and strings, and fails, naming the files, if the word
  `Planets` is left.
- Planet code never names space or sessions, and space code never names sessions (simulation.md):
  the same reading fails on `Sim.Space` or `Sessions` under `Planets`, and on `Sessions` under
  `Space`. Only `Sessions` names both contexts.

### Setup

- Tests drive the sim the way the presentation does: set `Intent`, call commands, call `Step`.
- Where setup would mean playing out a long sequence, tests use `Simulation.Debug` (see
  simulation.md), the same setup surface scenarios use.
- Tests use the fixed test map's known layout (pond, mountains, rivers, biomes, and the eight fields) for
  coordinates. `SimTestHelpers` holds tick helpers and a known clear grass spot near the spawn.

### Test classes

- `GridTests`: floor-division map cells (including negatives), `CellAt`, `CellCenter`,
  `InBounds`, terrain lookup, and the spawn point.
- `FieldTests`: stages, depletion, field bounds, distance to a field, `FieldAt` coverage,
  `FieldsInRange`, and that the starting fields hold enough for a launch.
- `TerrainModelTests`: every terrain and biome has a definition, walk and build rules per
  terrain, player speed per terrain, mountains blocking their map cell over Grass and Snow,
  biome field amounts and the default, and the test map's biomes.
- `RiverTests`: river connections and shapes (pool, end, straight, bend, junction, mouths into
  water and off the map, a flow edge facing dry land, parallel rivers staying separate), the
  channel blocking while banks keep their terrain on Grass, Sand, and Snow, the test map's river
  shapes, `SetFeature` rejections, and reset clearing biomes and features.
- `PlacementTests`: footprints by facing, each `CanPlace` rejection (water, mountain, field,
  occupied, out of bounds, rotated footprint), extractors placeable with no field in range,
  occupancy, and derived size and center.
- `MovementTests`: walking at the player's speed and stopping on the point; round a building;
  a click on water ending on the nearest ground; no walk with no way out; paths never crossing the
  fog while the walk keeps going into it; walking round a building placed across the path;
  teleporting stopping a walk; and the map's edge.
- `SaltFlatTests`: on generated worlds, about one salt flat per 400 desert map cells (300 to 500
  over four seeds), each 2 to 6 cells across and most at least 3 x 3; every flat cell in the
  Desert, bordered only by salt flat or Sand, and in a 2 x 2 block of flat; no field, motherlode,
  or feature on a flat; the test map's flat at x 14 to 15, z 5 to 6.
- `WorldGenTests`: the same seed gives identical chunks and generation order changes nothing; chunk
  biomes match the generator; rivers flow into rivers or water across chunk borders; the spawn is
  open ground of its region's own base terrain at the center of chunk (0, 0) for seed 1 (Grassland)
  and seed 3 (Forest); the spawn moves when the center has no exit (seed 8) or lies in a region
  nothing is built on (seed 2's Ocean, seed 7's Swamp); the spawn search takes the first candidate
  with an exit or settles for the last; deposits sit on free walkable cells, apart, from their
  biome, at its amount; the biome mix follows the planet's weights on average (the starter planet's,
  Barren's, and Ice's); chunks generate around the player and on demand; a generated world has no
  edge while bounded worlds keep theirs; resets switch the world kind.
- `ResourceTests`: the resource definitions (65 by tier, raw resources at tier 0, the new
  deposits' gather times, an item model file for each, `items/<resource>.glb`), biome deposits, the Mine and Oil Well, and
  hand-harvest rules.
- `BarrenWorldTests`: no Grassland and no standing water near a Barren start or far from it, nor any
  Grassland over 24,000 map cells; a little grass in Barren's Highlands and more in Temperate's;
  Wood in Volcanic and the Highlands, 35 a field, and none in other planets' Highlands; a save from
  when Barren had Grassland keeping its ground and fields and exploring new ground without any
  (`Fixtures/barren-with-grassland.save`).
- `WorldGenTests` (added for the field rebalance): every newer deposit generating on some seed.
  `ExtractorTests`: a Mine working Limestone and a Deep Mine Crystals. `ResourceTests`: the new
  amounts and densities, and every deposit offered by some biome.
- `RenewablesTests`: a depleted Iron Ore field leaving a worked-out record and Wood none; a Forester
  wrapping one map cell, on grass, sand, snow, or rock but not mud or water, its field unworkable
  while growing, cut by a Lumber Camp, regrowing 30 s after, stopping in a Water blackout, gone with
  the building; a Quarry only beside a mountain, Stone every 6 s, Limestone only in the Highlands,
  served by a truck; the Charcoal Kiln's recipe; the deep buildings only exactly over a worked-out
  cell they work, at their rates; a Deep Mine on a Laterite's center (snapping, refused off-center
  or twice), yielding its chosen resource at its share's rate, collected from beside the motherlode
  by the player and a truck; one on walkable Swamp mud; a motherlode not worked by a Mine or by
  hand, and discovered with its yields. `WorldGenTests` adds motherlodes being rare, one a chunk at
  most, and far from the spawn.
- `TarPitTests`: on 48 Ice worlds the sure Tar Pit in its range, on Tundra, in its chunk alone, and
  reached on foot from the spawn; the same pit whatever order chunks are made in; pits only on Ice,
  with more by chance; Starter and Barren chunks hashing to recorded values, recorded again
  only when a change means to alter their ground.
  `RenewablesTests` has a Deep Well beside one at 10 s per Crude Oil and 30 s per Sulfur.
- `PathTests`: a straight path on open ground; a path round a building ending beside its target;
  no path to a collector on an island; a path round slow ground when that is cheaper.
- `WalkGraphTests`: the `WalkGraph` alone over a fake ground drawn as text (or, for the long trip,
  built from a function): cells joined by a winding corridor share a region and a walled pocket
  does not; opening the gap in a wall joins two regions and closing it splits them; closing a cell
  in open ground keeps one region without a rebuild; a path takes a road where that is faster; a
  trip past the 60,000-cell search limit arrives by legs; `NearestInRegion` breaks ties by the
  start, then the lower z, then the lower x.
- `TruckBalanceTests`: Stone Mines about 40 units from the HQ hauled for ten minutes: one truck
  nearly keeps up with four (at least 90%) and falls behind six, and two nearly keep up with eight,
  at least 90% since trucks unload on the HQ's pad (each run writes what it delivered).
- `PadTests`: a truck backing onto the HQ's pad (its bed to the entrance), unloading there, and
  driving off home; a second truck waiting in line in front of the pad, facing the HQ, and never
  two on the pad; a truck unloading beside the HQ when the pad's front is blocked.
- `TruckTests`: a new Depot's one truck and buying up to four; selling trucks for half a bought
  one's cost back (the free one for nothing) down to none, and buying again; selling a parked
  truck first, and a loaded one's load coming back; a truck hauling a Mine's
  buffer to the HQ and parking (the HQ's coverage takes the tests' Mines); waiting for 10 units; dispatch taking the fullest, then one no
  other truck is on; loading one resource up to 20 (and parking when what is left is under a
  trip); loading only what storage has room for (no job for less than a trip unless the buffer is
  full); a buffer counting as full only when one resource is at its limit; room counting the loads other trucks carry; unloading everything when the room was taken
  on the way; dropping a job when the collector is destroyed or emptied;
  finding a way round a building placed in its path; driving round its own Depot's shed, not through it; skipping a collector no truck can reach; a
  collector reachable only through fog tried again only after the retry delay once the fog lifts,
  a cut-off collector staying unreachable while nothing is explored, placing a building letting
  it be searched at once, and a path never entering an
  unexplored map cell; a
  switched-off Depot's truck finishing its trip and parking; an offline Depot's truck staying
  parked; a destroyed Depot refunding its bought
  truck and the load.
- `CapacityTests`: Water supply and demand over online, switched-on buildings only; the Refinery
  stopping without Water; a consumer of two types running at the slower (Water at three quarters
  speed with Power plenty); a Pumping Station supplying at its power speed (12 at 0.75) and nothing in a
  power blackout; Water providers only with their front on water (a pond or a river channel; either side in
  a lake's inside corner; every level the same); Water never stored.
- `SandTests`: Sand a hand-harvestable stored deposit with Stone's limits (100 at the HQ); a Sand
  field harvested by hand; a Sand Pit working a Sand field and idle ("No fields in range") beside
  only Iron Ore; a Glassworks waiting for Sand, then making Glass from stored Sand on Coal; a Rock Crusher
  turning 4 Stone into 1 Sand each 30 s (20 s after Better Crushing) and stopping at the Sand limit
  ("Storage full: Sand");
  each Sand Collector level gathering one Sand at its rate (16 and 8 s) on Sand ground, with
  Sand its only output; Sand Collectors only wholly on Sand; the Sand Pit open at tier 1 and the
  Sand Collector locked until Sand Collection, even at tier 2, its level 2 still locked, and Sand
  Collection a prerequisite of Dredging; a save from when Sand was capacity loading with its
  Glassworks waiting for Sand.
- `PowerTests`: a brownout at three quarters speed however far over, and a blackout past a quarter over, demand counting idle
  consumers; offline buildings neither drawing nor supplying; the Burner Generator burning whenever
  on, Best fuel first, stopping when switched off, its burning unit not refunded; a fuel choice
  burning only that fuel; the Smelter's cycle advancing only while fuel burns, and finishing in
  16 s on Wood, 13.9 s on Charcoal, 12.3 s on Coal; a Burner Generator supplying no more on Coal; a Deep Mine's speed
  215%; the Water Wheel only on a bank facing river channel (not still water, not across the river),
  supplying 5 online; a wheel across the river in an older save removed on load with its whole
  cost back and one `BuildingsRemoved` event.
- `NetworkTests` (on a 64-cell empty map, wide enough to pass the HQ's 180 hub reach): a hub linking to an anchor within its reach and never to another hub; hub slots
  filling in placing order, a freed slot going to the next; a hub under construction holding its
  slot; placing a hub with no free slot refused; Network Expansion adding two slots at every
  anchor; an Outpost coming online only through a Relay, with its hubs; a Relay never linking a
  hub; destroying an Outpost moving its hubs or taking them offline; the Outposts project
  unlocking the Outpost and the Relay; a hub switched off in a save coming back on; coverage
  reaching a footprint's nearest point; network buildings refusing to switch off, and destroying
  a hub taking offline what only it covers; an upgrading hub covering at its old level; an extractor filling its
  buffer and waiting for pickup; collecting a whole two-type buffer by hand in one 0.5 s hold, leaving what storage has no room for, and stopping on
  full storage; an offline processor doing nothing and offering nothing to load; a processor
  going offline holding its cycle and finishing it once online; cancelling an offline cycle
  returning its inputs to storage; destroying
  returning buffers past the limit; storage counting only online; `WouldBeOnline`.
- `CollectorNetworkTests`: an offline Mine, Lumber Camp, and Oil Well making nothing and reading
  "Offline: outside the network"; a hub bringing a camp online, and destroying it dropping the
  unit in hand; an offline buffer still collected by hand; a truck never sent to an offline
  collector, and one on its way turning home when it goes offline; the anchors', hubs', and
  Relay's radii.
- `OutpostTruckTests`: a Depot by an Outpost unloading at the Outpost's pad into the network's
  storage; the HQ's Depot hauling an Outpost's collectors until the Outpost has a Depot; where
  coverage overlaps, a Depot belonging to the nearest anchor; a truck whose Outpost is destroyed
  unloading at the HQ; a truck's drop-off surviving a save.
  `SimTestHelpers.Connect` places a Small Hub within the HQ's reach covering a spot (`Disconnect`
  destroys it; `FarX` and `FarZ` are a corner off the network) (`PlaceOnline` places a building
  and connects it, for tests about extraction rather than the network), `Burners` places a row of
  Burner Generators (along the empty map's north edge by default), `Gathered` counts the stockpile
  plus every output buffer, and `CollectByHand` empties a building by holding E on it.
- `StorageTests`: every resource's storage class and amounts; the HQ's base; limits summing the
  HQ and storage buildings; a Silo's step following its resource; Cargo room as the free pool over
  the weight; hand-harvest, extractors, and processors stopping at the limit and resuming; a
  processor with its output storage full taking no inputs and buffering nothing ("Storage full:
  Iron"); a finished cycle waiting for room and delivering when it appears; refunds passing the limit; destroying storage leaving stock
  over the limit; the HQ permanent, placed in every kind of world, and on clear ground with no
  field under it in generated worlds; every building cost but the Vault's fitting the HQ's base.
  `SimTestHelpers.Placed` lists the buildings other than the HQ and the hubs `Connect` placed, for
  tests that count them.
- `DiscoveryTests`: nothing discovered on an all-grass map; a field discovers its deposit when
  placed in an explored cell or when its cell is revealed; Sand, Water, and rivers discover from
  terrain; a debug edit to an explored cell discovers; holding a resource discovers it; discovery
  outlasts the field and resets with the world; the test map discovers its deposits and Water but
  no new deposit.
- `HarvestTests`: edge-based harvest range, one whole unit at the gather time, partial progress
  dropped on release or a new target, and field removal reopening cells.
- `ExtractorTests`: a level 1 extractor at the 100% base, the levels at 175% and 215%, and the
  player by hand at 4/3; one unit per time per unit over speed (a level 1 Mine's Iron Ore in 16 s), nearest field, moving on
  after depletion, idling, resource type filtering, and two extractors sharing a field.
- `SplitWorkTests`: an extractor's speed split evenly between two types, a full type dropping out
  so the others share its part, two fields of one type worked one at a time at full speed, a
  buffer limit per resource, and an older save's one field loading with its progress.
- `ProductionTests`: Smelter and Refinery cycles, waiting for inputs, and recipe definitions.
- `BuildingControlTests`: switching off (an extractor drops its unit in hand; a processor returns
  its cycle's inputs), status and idle reasons, destroying (half the cost back, rounded up, plus a
  running cycle's inputs; cells freed), `BuildingAt`, and `ExtractorsWorking` (the switched-on
  extractors on a field).
- `ConstructionTests`: build times by size (6 to 16 s, by the long side) and the crane rule; a
  placed Depot is under construction (status Building, offline, no truck) and then online with its
  truck; a Mine under construction gathers nothing; a Stockyard under construction raises no
  storage limit; a hub under construction links nothing until built; an offline building still
  builds; no setting changes while it builds; Cancel refunds the whole cost and removes it (and
  refuses a built building); an upgrade stops the building for its build time, and cancelling it
  refunds the upgrade's price and restores the previous level; a Forester plants its plot when
  built; construction (and an upgrade's level to go back to) survives a save.
- `BuildingSizeTests`: every building is a 6 x 6, 8 x 8, or 10 x 10 square or one of the four
  custom sizes (HQ 10 x 16, Shipyard 12 x 20, Small Hub and Relay 4 x 4); a 6 x 6 Mine reaches a
  field 8 cells past its wall but not one 12 past; Extended Reach I and II widening a built Mine's
  work radius to 17.5 and 21, so it takes up the farther field.
- `BuildingTableTests`: buildings.md's "At a glance" table matches one rebuilt from
  `BuildingDefs` and `Recipes` (the failure prints the table as it should read).
- `BuildingDescriptionTests`: every buildable building has a description under 80 characters
  with no long dash; the HQ has none.
- `CostTests`: an unlocked building staying unlocked when the stock runs out, placement
  deducting the cost, refusal with nothing deducted when locked, unaffordable, or blocked, free
  debug placement, and every building having a cost and every deposit a gather time.
- `EventTests`: `Happened` raised once per first discovery, per completed project, and per launch; a blackout raised once, and again only
  after the capacity was back to normal; nothing from a new world or a load.
- `LaunchTests`: the first launch needing the whole ship bill and an online Shipyard, consuming the bill
  and counting the ship, and an end-to-end run on the empty map from placed fields through the
  refining chain (Refineries, Electrolyzers on each gas, Fuel Plants) to the launch's Rocket Fuel
  and Liquid Oxygen, hauling by hand.
- `PartsTests`: each parts building's recipes, the recipes making two units, a Copper Wire cycle
  putting two wires in storage, and an end-to-end run from seeded tier-1 materials through five
  Fabricators, two Electronics Works, a Tile Kiln, three Assembly Plants, and two Shipyards (on
  Burner Generators, with Warehouses for the parts) to a launch.
- `ResearchTests` (with tier 2 unlocked, since Material Transfer is tier 2): the fee taken once and
  refused short; Advanced Material Transfer locked until Material Transfer and Electronics are complete, and never carrying Titanium Ore, Rare Earths, Uranium Ore, or
  Crystals; pausing keeping progress and the fee, resuming charging nothing;
  research speed at 0, 1, 2, 3, and 5 labs; one lab finishing Material Transfer in two game days;
  two labs at 1.5x; no lab working leaving research waiting; completing Material Transfer moving
  every Mine's buffered Iron Ore into storage (the offline one's too), then new ore going straight to
  storage while a Deep Mine's Bauxite buffers until Advanced Material Transfer; completing a
  transfer emptying buffers past the storage limit and leaving Titanium Ore; with storage full a
  transferred resource not worked ("Storage full: Iron Ore") so spending is not refilled from a
  buffer, and work starting again once there is room; a Mine still buffering Titanium Ore (and using its buffer) after every transfer;
  a Mine on Iron Ore no longer using its buffer once Material Transfer completes.
- `RoadTests`: a stroke's 2-wide band along an L on any cell; costs per cell rounded per stroke (a
  2 x 2 patch 2 Stone, 3 on soft ground, one cell 1) and laying them; a stroke skipping paved cells
  and stopping when Stone runs out; roads refused on water, Lava, a mountain, a field, a river
  channel, and a building; a building refused over a road; a stroke fitting an odd 2-cell gap
  between Silos from either of its cells; strokes crossing at another offset and merging; mending a
  one-cell gap for 1 Stone and a one-cell jog (a truck path stays on the road); an older save's
  road tiles loading as cells; the player at road speed over Mud; a truck path taking a road that
  saves time; a bridge over ShallowWater
  letting a path cross and refusing a building; bridges refused when not straight, along the water,
  over dry land, too long, or over DeepWater; a bridge across a straight river only at right angles
  and not over a bend; removing refunding half, and a bridge with the player on it staying.
- `SaveTests`: a save loaded into a fresh sim saving identically; a game saved at a tick and
  loaded continuing identically to the one that ran on; every kind of state (buildings mid-cycle,
  fuel, choices, trucks mid-trip, roads and bridges, research, the clock, Battery charge) surviving;
  a generated fog world round trip that keeps exploring the same; a switched-off extractor whose
  field was removed saving and loading with no worked field, and a save naming a missing one
  loading with none; an older save's input buffer and fuel slot going to storage; an older save's buffered processor
  output and transferred ore going to storage while its Titanium Ore stays buffered; and the file
  format's round trip, a newer version refused (`Newer`), an older one (version 0, or 4 from before the resource buildings had two levels) refused
  (`Older`, "Saved by an older version"), and a damaged file refused (`Damaged`); a file written
  before save versions (a `FormatVersion` and no `SaveVersion`) refused as `Older`; an older save naming a research project since removed refused as `Older`, not
  `Damaged`.
- `ProgressionTests`: from an empty start, every research project and every building level can be
  reached with goods that can be made before it is done, so no fee or cost locks the game; the Deep
  Well reached with no Crude Oil or Sand fields.
- `DemoTownTests`: the demo town (saving.md) built and run as the demo save is: every building
  online and working, power normal, four trucks, Material Transfer running; every collector on a
  field and the Smelters fed by truck; no truck waiting on storage and every Smelter working 15
  minutes later; and every building it has unlocked (Steel Works complete, so its tier 2 Deep
  Mine).
- `TierTests`: tier 1 unlocked from the start and nothing above it; holding a tier 2 cost not
  unlocking it; each unlock project raising the unlocked tier by one; a Steel Mill placeable after
  Steel Works; a project in a locked tier locked until its tier unlocks; a loaded building in a
  locked tier working while no more can be placed; every buildable building tier 1 to 4 costing
  nothing above its tier; each tier's gateways built from the tier below; a tier N building making
  tier N items (Lithium and the Rock Crusher's Sand excepted, and a level judged by the recipes it
  adds); a level 1 behind research (the Sand Collector) locked until its project too; each unlock
  project in the tier below the one it unlocks and paid in its own tier.
- `VersionTests`: the sim assembly's informational version is MinVer's (`0.2.0` or `0.2.1-dev.5`)
  and the commit, never the SDK's default `1.0.0`.
- `ProcessSpeedTests`: each speed project's family, part, tier, place, and needs; a level 1 Mine
  at today's rate and 25% faster after Better Mining I; Better Mining II replacing I (150%, not
  175%); a Deep Mine with Better Mining I at 240% and with Better Mining II at 265% on a field; a brownout scaling the whole sum; a Smelter on
  Coal with Better Smelting I at 155%; a faster Steel Mill drawing the same Power; a second step
  locked until its first is done; a save keeping the boost.
- `LevelTests`: each family's level names, tiers, one square footprint (6 x 6, or 8 x 8 for the Smelter and Kiln), and unlocking projects; the
  Smelter's and Kiln's recipes by level, each level keeping the one below's in order; every level
  above 1 waiting for research, and the Sand Collector's level 1 too; a level above 1 locked with
  its tier open until its project is done, and still locked while the tier is closed; placing at a level paying and recording that level's cost; `UpgradePrice` as the
  difference per resource, empty at the top level; each level's cost including the level below's,
  so a Smelter upgraded twice pays what an Electric Smelter costs; `TryUpgrade` refused while locked or one unit
  short; an upgrade paying, keeping the id, queue, hold, and input choices, and adding the new
  recipes; a Smelter upgraded mid-cycle to a Steel Mill putting out its fire while the running
  cycle finishes; `DestroyRefund` half of the placing cost plus the upgrade price, rounded up; and
  a save round trip keeping `Level`, `Def`, `Paid`, and the recipes.
- `PowerStoreTests`: the clock starting mid-morning, advancing, and wrapping; the starter planet's
  14 hours of light (dark before 5:00 and after 19:00, half at 5:45 and 18:15, full 6:30 to
  17:30); a `DayCycle` centered on midday; the Solar Array's supply by daylight and its night status; a Battery Bank charging at its
  rate up to its capacity, covering a shortage at Normal until it runs dry, giving at most its rate
  (a brownout past it), and off neither charging nor discharging; one Solar Array and one Battery
  Bank, from the morning point where the light is half and the bank empty, carrying a
  Semiconductor Fab's 25 at Normal for a full day (the bank peaking over 7,000, so the old 6,000
  would black out, and some 600 left); the Fission Reactor on eight Water Pumps burning a Fuel Rod
  every 300 s for 400 Power and three quarters of that in a Water brownout; Fuel Rods only in the
  reactor and nothing else in it.
- `LaterTiersTests`: each building's recipe list (the new buildings and the added recipes), every
  refined resource having a maker, a Silicon Wafer cycle making two, the Brine Well's placement (on
  a salt flat, refused on Desert Sand and off the flat) and its Lithium into a Stockyard, the Air
  Separator's Liquid Oxygen with no Water, the Cement Kiln waiting for fuel and then burning it
  with no Power, the Concrete Mixer drawing Power and Water, waiting for Sand, then taking Cement
  and Sand to make Concrete, and an
  end-to-end run from seeded materials through two Semiconductor Fabs, an Electronics Works, an
  Assembly Plant, and two Enrichment Plants to a Computer and a Fuel Rod.
- `RefiningTests`: each building's recipes; the Steel Mill on Auto taking Coal, on Charcoal only
  Charcoal, waiting for it, and back on Auto; the next order's recipe waiting for the running
  cycle; the Electrolyzer's two gases and the Fuel Plant's Rocket
  Fuel; the Chemical Plant's and the Smelter levels' recipes; two Electric Smelters on Aluminum
  drawing 30 Power each.
- `CraftingQueueTests`: the Outpost Kit recipe (its bill and 90 s) refused by `QueueCraft` and
  `SetHold` until Outpost Kits is researched on that planet, then made; a Charcoal Kiln taking
  only the Wood its order needs, then idle "Queue empty"; a later order of the same recipe going after another's, one in a row growing the last;
  four orders at most; orders running in turn, the first waiting for its inputs; a Copper Wire
  order counted in whole cycles; cancelling the running order returning its inputs, and a later one
  leaving the running one alone; an idle Electric Smelter still drawing its 30 Power; an idle
  Smelter taking no new fuel while its burning unit burns out; the Electrolyzer and Brine Well
  running without a queue and the Glassworks queueing; input choices kept per
  recipe; the queue and choices surviving a save; an older save loading with an empty queue.
- `HoldTests`: entering Hold emptying the queue and stopping a cycle of another recipe (its Ore
  back), or letting one of the held recipe run; a held Charcoal Kiln making up to its target,
  idle "Holding: 6 Charcoal" taking no more Wood, and making more once Charcoal is used; a cycle
  started under the target finishing past it; the target starting at the stock and at least one
  cycle (two for Copper Wire); leaving Hold finishing the running cycle with an empty queue; a hold
  surviving a save.
- Sim tests that need a processor working queue an order large enough for the test
  (`SimTestHelpers.Order`).
- `SeamTests`: the seam rules above (Godot math types only; shared code never names planets;
  planets never name space or sessions; space never names sessions).
- `SpaceFlightTests` (space.md): the launch point 20 km above the surface; a set throttle holding
  its speed; strafing settling to zero sideways speed once released; turning stopping once
  released; a turn past a right angle at 250 m/s keeping the speed, with the path following the
  nose; speed never past top speed; a ship flown into the planet stopping on its surface; a
  small rock moved by the ship hitting it; systems created on parallel threads; a body 1e8 m out
  keeping its precision; the same seed giving the same rocks, with the field 30 km ahead.
- `SystemKeyTests` (space.md): for five server seeds, negative ones included, all 65,536 names and
  content seeds distinct and every name leading back to its id; a few names, content seeds, and
  start systems pinned; a name found whatever its case, and an unknown one not; the word lists'
  rules (256 each, 3 to 10 letters, unique, no resource or planet kind); 1,000 players starting in
  1,000 systems, each with a default start planet; `SystemRandom`'s first draws pinned, and its
  ranges.
- `StartPointTests` (space.md): a new game on its system's default start planet with its HQ;
  a start the default rule would never give (an Ice planet that is not planet 0)
  used as given on the planet and in space, through a save and load; that planet always having room
  to land, and a wreck with nowhere to go waiting over it; a start on no planet, or one that cannot
  be landed on, refused.
- `SystemGeneratorTests` (space.md): 50 systems' planets, looks, fields, patrols, and three rocks a
  field as recorded in `Fixtures/systems.txt`, names, kinds, and counts exactly, positions within
  1 cm, and other numbers within 0.0001 (a mismatch writes `systems.actual.txt` beside the built
  copy, to copy over the sample when the change is meant); over 1,000 systems, 1 to 6 planets named
  from "I", every kind, and systems with no landable one; orbits in range, in order, and
  45% apart, with each kind's sizes and the tilt; the
  default start planet the innermost Temperate one, else the innermost Barren one, else none; Field
  A at its near place with a one-ship patrol when there is a default start planet, and no other
  field near; 2 to 4 fields and no arrival spheres overlapping but a near field's inside its
  planet's; only a landable planet having a landing zone, with the altitude from the nearest planet;
  a system with no landable planet made and stepped;
  looks the same for a seed and different across seeds; over 400 seeds every map, palette, and
  cloud map in use for each kind, clouds only on the kinds with weather, bands only on Gas giants,
  rings on 30% to 50% of them and on no other kind; and two planets of one kind in a system sharing
  map and palette about one time in twelve, and then turned apart.
- `CruiseDriveTests` (space.md): no engaging in the landing zone or inside a field; a 3 s charge
  the ship flies through, cancelled by a press; cruising ignoring turns, strafes, and the
  throttle; the speed rule each tick over two minutes; a lock at 2.5° and none at 4°; locked
  trips from the launch point to every planet with a clear path (seeds 2, 3, 5, 8) arriving at the
  sphere with the nose on its limb in under 5 minutes; the nose level until the planet covers
  12°, then pitching up a little each tick; a path through a field dropping out there; a press
  dropping out to the throttle's speed; a save mid-cruise loading mid-cruise and finishing the
  same trip.
- `OutpostTests` (space.md): a landing zone over every landable planet of 12 systems and none
  over the others; a first landing scouting the planet over its spawn with no base and no kit
  used (the planet's own seed and def, no buildings or stock, no hold transfers); deploying the
  kit (the HQ at the anchor and its pad where `KitPadAnchor` puts it, both built, exactly the
  kit's stock, the ship on the pad, the kit gone from the hold, `OutpostFounded` with the HQ's
  id); with no kit aboard nothing deployed though the spot fits; a spot refused under the fog or
  with the pad's footprint blocked; the pad 3 cells off the HQ's side, centered, for each facing;
  the ship flying straight at twice walking speed and seeing 1.5 times as far; nothing built
  while scouting; leaving while scouting for nothing, keeping the explored cells, and landing
  again over the spawn after a catch-up; a scouted planet saving and loading still scouting with
  its fog; a launch from the pad taking nothing, freeing it, and starting 20 km over
  that planet; coming back catching up on that planet's own time away and landing on the same
  pad; the start planet catching up on all its time away after a visit elsewhere; no landing, and
  why, with no free pad; a new outpost starting with no research, and research completed there not
  counting on the start planet; a Shipyard not launching while the ship stands on a pad; each
  planet's day from its radius (360 s to 900 s), setting how fast its time of day runs; a save with
  two planets loading both where they were, research still each planet's own, and the ship landing
  back on the outpost's pad; a session save with no other planets loading with the start planet
  alone.
- `SessionTests` (space.md): a launch taking the bill and putting the ship at the launch point;
  only the current context stepping; landing failing outside the zone and, inside it, parking the
  ship and standing the character beside the Shipyard; a relaunch taking only the fuel; a game
  started in space (the start planet with no base and the same spawn, one kit in the hold, no launch
  counted) scouting it over its spawn on landing, and the kit founding its base; a save in space
  round-tripping through `SaveFormat`; a save with no session loading on the planet. Away time:
  the session's ticks counting in both contexts; a landing after 5 minutes owing exactly those
  ticks, standing still until `CatchUp`, then matching the same base stepped 5 minutes on the
  ground, with the report's stock changes (rises first) and the Iron discovery; a landing after 4
  game days catching up only the cap; away time surviving a save and load in space; a game
  started in space catching up from its start.
- `StationTests` (space.md, buildings.md "Cargo Launcher"): the Station Core's recipe and weight;
  hold weights for every resource; the launcher's def; a launcher with no station offering only
  the core launch (with a core and the fuel), making the planet's one station, a second core going
  up as cargo; the station's place, body, capacity, power, and point of interest; manifest limits,
  merging, and the return of what a change drops; loading line by line from storage; a launch
  taking the fuel and delivering the payload; repeat launching until the station is full; switched
  off and offline launching nothing; a planet with no session link having no station; destroying a
  launcher refunding its payload; docking only in range, slow, and not cruising; the docking and
  undocking eases; a docked ship ignoring the cruise drive; saving and loading stations, a docked
  ship, and a launcher; older saves with no stations; and launches during a catch-up reaching the
  station.
- `CargoHoldTests` (space.md, "The hold", "Upgrades"): the hold's room in whole units by hold
  weight and its order; the Scout's 25 Cargo and today's 60 m/s²; loading on a planet only whole
  units storage has and what fits; unloading leaving aboard what storage has no room for; nothing
  moving with no ship standing or in flight; trading at a station only while docked, within both
  sides' room; the hold through a landing, a launch, and a save; fitting a level at a time from
  the docked station's bill, changing the hold and the ship at once, and not undocked; upgrades
  saving and loading onto the ship; older saves with an empty hold and none; and the cruise speed
  for the stock Scout and with Thrusters 2 (today's). `CruiseDriveTests` also checks that a stock
  trip takes 1.5 times as long as one with Thrusters 2.
- AI ships (space.md, "AI ships"). `AiTestHelpers.cs` holds `Duel`: a system with the player's
  Scout and a spawned patrol in open space 60 km above the launch point, with helpers to fly the
  player straight or in a circle, provoke the patrol, step, and measure the fight angles
  (`Duel.Armed` is the Patrol with guns).
  - `BehaviorTreeTests`: a Selector stops at the first child that does not fail and a Sequence at
    the first that does not succeed; Running carries through; a higher branch takes over the tick
    its condition comes true; Invert and Cooldown; the branch path and node visits.
  - `AiPilotTests`: a diagonal turn no faster than a straight one (within 2%) for the Scout and
    the Patrol; arriving at a point within 5 m and at rest with no overshoot past 2%; the nose
    settling within 1° in under 3 s without oscillating; avoidance flying past a rock on the path
    with no collision.
  - `DogfightTests` (an armed ship): a Defensive ship breaking in arcs (velocity within 60° each
    half second, above 150 m/s, never its nose more than 90° off its velocity) and off the
    threat's nose within 3 s; Attack holding 250 to 600 m behind a circling target's tail for 20 s;
    a head-on pass at least 100 m wide getting onto the tail (Offensive or Turning) within 15 s; a pass from slightly above
    passing above; an overshoot turning a Defensive ship Offensive; the 3D situations (a dive from
    above, a climb from below, a run from the side, a pass overhead); the break direction; the
    hysteresis (no more than one change per 2 s near a boundary); an unarmed ship never
    reaching Fight; and the turning fight (Dogfight): against a target circling as tight as a
    Patrol turns, the patrol judging the fight Turning and bringing its nose within 8°, flying
    below the combat speed only while breaking it; no AI shot at a target 1.6 km dead ahead (the
    1.2 km gun range); a snap shot (a nose sweeping through the aim between ticks); a personality
    the same for a seed, different between seeds, and within its 15% band; and the ships of one
    patrol each flying their own, the same in two systems of one seed.
  - `TargetPracticeTests`: a practice target spawned 1 km ahead at its speed share, its hull box
    and `ModelScale` scaled and a 300 hull; flying straight for its first leg, a quarter turn
    round on its second, and back within 600 m of its start after four; provoked, never firing
    nor leaving its leg; the speed share set on every practice target; nothing spawned with the
    ship out of space.
  - `DogfightTuningTests`: an attacking ship's spin never over its turn effort (outside Turning and
    a hard break); a gun on it within range starting a hard break at more than that rate, at most
    1.5 s long, the next not within 4 s of its end; no hard break from a nose 1.6 km off; in the
    arena's chase the Patrol both breaking and extending, the extension within 15° of its heading;
    matching speed offering the ship ahead within 2 km (not one behind or 3 km off); and a match
    speed holding the throttle at it until a throttle change takes it back.
  - `ArenaTests`: the teams (the player's, the patrols', an arena's); a grudge naming an AI ship;
    a patrol's bolts landing on another patrol's ship without a grudge; two arena teams fighting
    each other and never a third ship or the player; an arena ship turning on the next enemy when
    its target is destroyed, and the winner; the same seed placing the same fight in two systems;
    a Scout side; `ArenaTeams.Parse`; the named settings defaulting to the constants; a setting
    reaching only the first team and changing how it flies; and a fleeing ship out of the fight,
    so the other side wins.
  - `ChatCommandsTests`: a plain line a message; commands without regard to case, an unknown one
    suggesting, a missing or bad argument replying with the usage, a misspelled resource
    suggesting the nearest names; `/give` to the room on a planet (60 Iron Ore at the start, the
    rest cut with "storage full"), `all` and `raw` leaving out the Cargo pool, a factory item into
    the hold in space; `/take`; `/fuel`, `/hull`, `/repair`; space commands refused on a planet and
    planet ones in space; `/tp` outside a field's arrival sphere, nose toward it; `/research
    complete`; `/time`; `/speed` and `/field` through a stand-in view, and refused without one;
    a non-admin refused; admin commands counted and the count saved; completion (the top matches
    for the word in each place); names with underscores.
  - `CombatHudTests`: the player's bolts leaving the left and right wingtip guns in turn, four a
    second; with no target either gun's bolt crossing the nose line 600 m ahead; with a target
    900 m ahead converging at its distance and hitting it; the target being the ship nearest the
    nose within 30° and 3 km (not one 45° off or 3.5 km out), the focus winning within range; an
    AI ship firing from its wingtips in turn and hitting the player; with an aim line 7.2 m above
    and 35.2 m behind, either gun's bolt crossing it 600 m ahead; an aim line 20° off the nose
    swinging the guns only 10°.
  - `LaserTests`: the intercept; a crossing Scout hit by every aimed bolt; the seeded aim error the
    same in two runs; a bolt at 67 m a tick never missing and costing 3 hull; a 2.8 km shot landing
    and a 3.3 km one not; 4 shots a second; a bolt hit making the whole patrol fight and fire; an
    armed ship fleeing below 30% hull and returning; destruction with salvage, its rolls in range
    and the same for a seed, and no pod when nothing rolled; recovery filling the tank and the
    hold, keeping the rest; a salvage pod expiring after 600 s and keeping its time through a
    save, lost cargo never; respawn awake and on rails; a Scout shot to 0 hull towed; saves of
    hulls, aim, the dogfight's blackboard fields, and respawn times; an older save loading.
  - `PatrolTests`: one patrol per field of 1 to 3 ships (a near field's one), the same for a seed; a
    route looping round its field outside the rocks; the rails formula; waking within 20 km at the
    ship's place and sleeping past 30 km; no waking while cruising; away time moving a patrol
    along its loop; landing sleeping every patrol; a ram making an unarmed patrol and its
    wingmates flee past sensor range, return to their places, and forgive after 60 s; a docking
    bump being no attack; the node budget (at most 12 visits per tree tick on average and 25 at
    most, unarmed and armed); the same node counts every run, and timing changing no ship's path;
    the timing window filling while on; a save continuing an awake fight within 1 m; an older save
    loading with every patrol on rails; the tuning's fields (the hard break, the extension, the
    gunner's track, the last aim) saved, and a save without them loading with none.
- `DebugTests`: each `Simulation.Debug` operation and the `MapChanged` event.

### Scenarios

- A scenario is a JSON file: `name`, optional `description`, and an ordered `steps` array, one
  command per step. Any step may also carry a `comment` string, which is ignored. Comments and
  trailing commas in the file are tolerated. `src/Telaelus.Integration.Tests/scenario.schema.json`
  defines the format; scenarios reference it with `$schema`.
- **Commands:**
  - Map setup: `initMap` `{}` (the bounded empty map: all-Grassland grass with no features, player
    at the center, fully explored; `{ fog: true }` gives it fog of war) or `{ generate: <seed> }`
    (a generated world from that seed, player at its spawn, always with fog), either way with build mode reset: nothing selected, facing North, no aim override, and the camera jumped onto the player (`CameraRig.JumpTo`: attached, no slide or easing), and the pins started afresh as a new game's (`GameRoot.PinDiscovered`); `changeTiles`
    `{ type?, biome?, feature?, flow?, cells: [[x, z], ...] }` or the same with `from, to` (map
    cells, inclusive; at least one of `type`, `biome`, `feature`; `flow` goes with a River and
    sets biome, then terrain, then feature),
    `placeResource` `{ type, mapCell, amount? }` (default: the biome's amount), `setResourceAmount`
    `{ mapCell, amount }` (0 removes), `removeResource` `{ mapCell }`, `removeBuilding`
    `{ anchor }`.
  - Other setup: `placeBuilding` `{ type, anchor, facing?, level?, built? }` (the spatial placement rule,
    free and whether or not unlocked; level 1 by default; already built unless `built` is false,
    then under construction; a click through the build menu places under construction, as a
    player does), `teleportPlayer` `{ x, z }` (the camera jumps onto the player too), `seedStockpile` `{ type, amount }`, `seedHold` `{ type, amount }` (debug: puts resources in
    the ship's hold, as far as it has room for whole units), `setShip` `{ fuel?, hull?, wreck? }`
    (debug: sets the tank and hull; with `wreck`, wrecks the ship in space at once, so it is towed
    on the next step), `wakePatrol` `{ behind?, closing? }` (debug: wakes the patrol nearest the
    ship at once; with `behind`, also puts the ship that far behind its leader along its path,
    nose along it, at the leader's velocity plus `closing` m/s, so a closing above 10 is a ram),
    `spawnFight` `{ teams?, seed?, fight?, ahead? }` (debug: the AI arena's fight of that arena seed
    and fight number, default 1v1 (or "scoutv2", or "chase"), seed 1, fight 1, centered `ahead` m (default 2000) in front of
    the ship's nose; with `ride: true`, riding along with the first side's first ship; bots.md, "AI
    arena"), `rideAlong` `{ ship? }` (rides along with the AI ship of that target id, the nearest
    in sensor range with none, or the player's own ship with 0; space.md, "Riding along"),
    `targetPractice` `{ scale?, ahead?, speed? }` (debug: a target practice Patrol, `scale` times
    the size (default 1), `ahead` m in front of the ship's nose (default 1000), flying its box at
    `speed` of its top speed (default 0.5); space.md, "Target practice"),
    `flightStick` `{ mode?, x?, y?, center? }` (sets how the mouse turns the ship, `stick` or
    `direct`, and puts the stick at a point in its unit disc, x yaw and y pitch on screen axes,
    clamped to it, or with `center` at the center; injected mouse motion is not used, so the stick
    is set directly; space.md, "Controls"),
    `setPatrol` `{ hull }` (debug: sets the hull of the awake AI ship nearest the player's ship; 0
    destroys it, leaving its salvage), `fire` `{ seconds }` (holds the ship's trigger for that much
    sim time, as the left mouse button would), `chat` `"line"` (sends a chat line as Enter would:
    a message, or a `/` command and its reply; chat.md) or `{ type }` (types it into the chat line,
    opening it, without sending, so the completion list shows), `option` `{ section, key, value }`
    (sets one of the player's settings as the Options screen would: `section` `display`,
    `graphics`, `flight`, `camera`, or `gameplay`, `key` as in the snapshot's `options`, and a bool,
    number, or word; options.md),
    `deployKit` `{ anchor?, facing?, free? }`
    (while scouting, deploys an Outpost Kit from the hold with the HQ at the anchor, or at the
    nearest spot to the ship that takes it, facing South unless given; `free: true` founds the
    outpost as a kit would without taking one, debug; fails when it cannot), `fillBuffer` `{ anchor, type, amount }` (sets one
    resource in the output buffer of the building at that anchor; 0 removes it), `setRecipe`
    `{ anchor, index }` (chooses the recipe of the running processor at that anchor, as its picker
    does; a queueing processor refuses it), `queueCraft` `{ anchor, recipe, count }` (queues an
    order at the processor at that anchor, as its Craft button does; fails when it does not queue
    or its queue is full),
    `newGame` `{ seed?, trainer?, start? }` (see above; `trainer: true` starts it as Learn to Play does;
    `start: "Space"` starts it in space as the New Game choice does), `launch` (`{}`; launches as the
    Shipyard's button does; fails when it cannot), `land` (`{}`; lands as L does; fails outside the
    landing zone; every later command waits while the planet catches up on the time away),
    `moveShip` `{ altitude, over? }` (debug: the ship straight over the start planet's center, or
    the named planet's ("III"), at that altitude in meters, level and at rest, keeping its throttle;
    fails for an unknown planet; or `{ near, offset? }`: at an offset `[x, y, z]` in meters from a
    point of interest's center, "I Station", at rest with its nose toward it), `aimShip` `{ at }`
    (debug: turns the ship's nose to a point of interest by name, "II", "Field B", or "Star", at
    rest where it is, keeping its throttle; fails on the planet or for an unknown name),
    `advanceSpaceTime` `{ seconds, clockOnly? }` (debug: steps the game in space for that much game
    time within one frame, the ship flying as set; with `clockOnly: true` only counts the time as
    passed (`Session.AdvanceClock`: the planets' away time grows, nothing moves), for tests of away
    time that do not need a minute of rock physics; fails on the planet), `saveGame` `{ name,
    version? }` (a version other than the current one plants an old or newer save; saves the game in
    play, as the save dialog does), `loadGame` `{ name }` (loads a save whatever the state; the next
    command runs once the loaded game is in play; fails when the save cannot be loaded), `loadDemo`
    (`{}`; loads the demo save, as the menu's Demo does), `setTimeOfDay` (a number from 0 up to 1,
    0.5 midday), `placeRoad` and `placeBridge` `{ from: [x, z], to: [x, z] }` (lay a road line or
    bridge span free, as `placeBuilding` places; fail when nothing can be laid), `removeRoad` and
    `removeBridge` (the same, with the refund), `startResearch` (a project name; fails when it
    cannot start), `pauseResearch` (`{}`), `startTrainer` (`{}`, or `{ step }` 1-based: start or
    restart the trainer there), `askTrainer` (`{}`: open the first New Game's question, which test
    runs never ask on their own), `setResearchProgress` `{ project, seconds }` (at full work it
    completes; scenarios that select a tier 2 or higher building through the menu complete Steel
    Works or the tier's project this way first), `placeMotherlode` `{ kind, mapCell }`,
    `setWorkedOut` `{ mapCell, deposit }` `cameraZoom` `{ size }` (the camera's zoom: world units
    across 720 pixels of window height, so at the 1280 x 720 scenario resolution it is the visible
    world height).
  - Input: `press` (key down now, up at the start of the next frame), `keyDown`, `keyUp`, `hold`
    `{ key, frames }` (down, wait, up), `pad` (a controller button by its Xbox name, `A`, `B`, `X`,
    `Y`, `LB`, `RB`, `LT`, `RT` (a trigger pulled fully), `Start`, `View`, `L3`, `R3`, `DpadUp`,
    `DpadDown`, `DpadLeft`, `DpadRight`: pressed for one frame, or `{ button, frames }` held),
    `padDown` and `padUp` (a button down until up), `padStick` `{ stick: left|right, x, y, frames }`
    (a stick held there, each -1 to 1 with y down positive, then let go; injected through `Input`
    as a controller's events, so no controller need be connected), `aimDrag` `{ from: [x, z], to: [x, z], button?: left|right,
    shift? }` (world points: aims at `from` and presses now, aims at `to`, releases at the start
    of the next frame; fails if either end is outside the window; drives the line tools),
    `aimAt` `{ cell: [x, z] }` (a fine cell's center) or
    `{ world: [x, z] }`, `click` `{ button?: left|right, ctrl? }` (that button, left unless given, at the aim, up the
    next frame; a right click or Ctrl + left on the world walks; it fails, "click at
    (x, y) is outside the window", when the aim projects outside the window, since a player cannot
    click there), `drag`
    `{ button: right|left, ctrl?, from: [x, y], to: [x, y], frames? }` (screen pixels: pressed at
    `from` now, moved in even steps over `frames` (default 5), released the frame after; the
    scenario waits until the release; pushed through the viewport like real input), `clickUi`
    `{ id }` (moves the pointer over a registered UI control and clicks it, released the next
    frame), `hoverUi` `{ id }` (moves the pointer over one, so its hover state and tooltip
    show), `selectUi` `{ id, item }` (picks a picker's item by its text: a dropdown's, as choosing
    it from the list does, or a segmented picker's in either of its forms, as clicking its cell
    does), `holdUi` `{ id, frames }` (moves the pointer over one and holds the left button down
    for the frames, released on the last; the scenario waits for the release; a control clipped by
    a scroll container must be hovered into view first), and `scrollUi` `{ id, ticks }` (turns the wheel over one: positive ticks down,
    negative up). When a scroll container clips the control, `clickUi` and `hoverUi` first scroll
    it into view, as a player would, and act a frame later, once the layout has settled. Keys are Godot `Key` names (`R`, `E`, `B`, `Escape`). UI ids are a dialog's id and a
    control's name: `buildMenu/<level name without spaces>` for a cell (`buildMenu/Mine`, `buildMenu/DeepMine`; `buildMenu/Road` and `buildMenu/Bridge` for the line tools), `buildingDetail/toggle` (the on/off icon
    toggle), `buildingDetail/upgrade`, and `buildingDetail/destroy` for the detail panel's actions, `buildingDetail/siloResource` for the
    Silo picker, `buildingDetail/mode`, `buildingDetail/input`, and `buildingDetail/fuel` for its
    segmented pickers (for `selectUi`) and `buildingDetail/mode/Hold` and the like for a picker's
    cell (for `clickUi`), `inventory/<ResourceType>` for an inventory row, `inventory/pin/<ResourceType>`
    for a row's Pin toggle (shown only on discovered rows, and only clickable while the row is
    scrolled into view), `trainer` and `trainer/close` for the step card and its X, `choice/yes` and `choice/no` for the choice dialog's answers, `toast/<n>` for a notification (0 is the newest) and `toast/<n>/close` for its X, `topBar/<ResourceType>` for a top bar entry (top bar ids work while no dialog is
    open), and `<dialog>/close` for the Close button. Buttons act on release, the frame after a `clickUi`, so check their effect after
    `wait` 2. UI pointer events go straight to the viewport (`PushInput`), so they reach the GUI in
    headless runs too.
  - Time and capture: `wait` (frames), `screenshot` (label; records a snapshot and saves the next
    drawn frame as `NN-<label>.png`, taking one frame), `snapshot` (label; records state only).
  - Pause: `pause` `{}`, `resume` `{}`, and `step` `{ frames }` (see "Pause and frame stepping").
  - Check: `expect` with a snapshot path and exactly one of `equals`, `notEquals`, `gte`, `lte`,
    `approx` (optional `tolerance`, default 0.001), `exists`, or `matches` (a regular expression a
    string value must match). Paths use dots and indexes
    (`build.ghost.width`, `fields[0].visibleModels`, `player.position[0]`). Numbers compare by
    value. `expect` reads a fresh snapshot.
- Commands that take no frames run back to back in the same frame, so several inputs with no
  `wait` between them arrive together. `wait` and `screenshot` hold the next step until their
  frames pass.
- **The state snapshot** (`StateSnapshot`) is the contract for `expect`, the report, and the live
  channel: `frame` (game frames processed since the executor started; paused frames do not
  count); `paused`; `input` (`heldKeys`: keys the executor pressed that are still down); `world`
  (`kind`, `seed` or null, `chunks` generated, `tiles` of terrain built, `fieldBatches` built,
  `fog` whether the world has fog of war, `explored` the count of explored map cells or null
  without fog);
  `perf` (`headlineMs` (the larger of the CPU and GPU times), `workMs`, `scriptMs`, `renderCpuMs`, `gpuMs` or null, `simMs`, `frameMs` (wall time
  since the last frame), `worstMs`, `fps`, `draws`, `objects`, as of that frame; see
  presentation.md); `player` (`position`
  [x, z], `walking`, `destination` [x, z] (where the walk ends) or null, `harvestTarget` field id or null, `harvestProgress` (0 to 1), `interactTarget` building
  id or null, `interactProgress`, the `terrain`, `biome`, and `feature` under the player,
  and their `chunk` [x, z]); `build` (null when not in build
  mode, else `selected`, `facing`, `fieldsInRange`, and `ghost`: `anchor`, `width`, `depth`,
  `placeable` (the spot), `affordable` (the cost), or null, and `tooltip`: the placement
  tooltip's lines, or null; with a line tool instead, `line` (`Road` or `Bridge`), `drag`
  (`from`, `to`, `removes`) or null, and `tooltip`); `ui` (`open`: the open dialog's id or null,
  `options`: the Options modal's `section`, how far its rows are `scrolled` (pixels), and shown
  `rows` while it is open, else null, `scale`:
  the UI scale, `renderer`: the renderer line with the render scale and shadows, `width`: its width in UI units or null, `debug`: whether the debug overlay shows,
  `network`: `overlay` (whether N has it on), `shownHubs` (the ids of the hubs whose coverage is
  drawn), and `offlineMarkers` (how many offline markers are drawn),
  `topBar`: its `items` (each pinned resource's `type`, `amount`, `limit` (null for a Cargo or
  unlimited resource), `full`, the `text` shown (the amount), and its `tone`: `normal`,
  `danger` when full, or `dim` with no storage), its `power` and `water` readouts ("45 / 100", "Blackout: 140 / 100", or null
  while hidden) and their `powerTone` and `waterTone`, its `clock` ("14:00"), and its
  `store` (the Battery Banks' readout, or null with none), `hint`: the hint's `text`, `progress`,
  and `storageFull` or null, `toasts`: the notifications shown, newest first, each `style`
  (`brief` or `lasting`), `title`, `detail` (or null), `remaining` seconds (one decimal), and
  `shown` (false while the stack is hidden under a modal), `toastsTop` (where the stack starts, UI
  units from the top: under the minimap while it shows, else under the top bar),
  `trainer`: the trainer's `step` (1-based) and `total`, its card's `header`, `text`, and `hint`,
  `done` (the card reads Done), and the pointer ring's `pointer` [x, z] or null; or null with the
  trainer off, `choice`: the choice dialog's question while it is open, or null, `tooltip`: the hover
  tooltip's lines or null, `worldTip`: the truck tooltip's lines outside build mode, or null,
  `playTime` (game seconds played) and `unsaved` (unsaved progress), while the game menu is open
  its `buttons`, `confirm` (the question shown, or null), and `status`, while the save dialog is
  open its `name` and `confirm`, while the load dialog is open its `savesPrompt` (the list's question or null) and `saves` (each `name`, `outdated`, and
  `loadable`) and `confirm`, and while the build menu is open, its `tier` (1 to 4), `lockedNote` (the warning line while a locked tier is chosen, else null), `tiers` (each picker cell's `label`,
  `locked`, and `checked`), and `cells`, the chosen tier's cells in display order (on Tier 1
  `Road` and `Bridge` sorted in by name, locked levels last), each `type`, `level`, `state`
  (`affordable`, `unaffordable`, or `locked`), and `label`; while the research tree is open, its `header`, `sections` (each tier's
  `tier`, `heading` as shown, `locked`, and `checked` when every project of the tier is complete),
  its `cards` (every project, each `project`, `running`, `progress` 0 to 1, `selected`,
  `locked`, and `outline`: `running`, `complete`, `selected`, or `none`), and its `drawer` (the selected `project`, its `state` as shown,
  `button`, `enabled`, `fee`, `time`, and `progress` 0 to 1); while the
  detail panel is open, `building` (its id), `strip` (the status strip in order, each entry's
  `id` (`switch` for the on/off toggle, then `network`, `power`, `water`, `charge`,
  `burning`, `speed`, `truck`), `value` as shown ("-10", "+35", "53%", "22 s", or null), `tone`
  (`normal`, `dim`, `good`, `warning`, or `danger`), and `tip`, its tooltip), `state` (the state
  line, "Working" or "Idle: " and the reason, or null) and `stateTone`, `title` (the panel's
  title, the building's level name), `rows` (each shown status
  row, keyed in camel case: `research`, `site`, `plot`, `inRange`, `workingOn`, `recipe`,
  `buffer`, `links`, `reach`), `trucks` (a Depot's bays in order, each `state`, its truck's state
  in camel case or `empty`, and `tip`, as "Truck 2: Parked" or "Empty bay"; null for other
  buildings),
  `fuel` (the fuel picker's choice, or null), `output` (the Output picker's choice as shown, or
  null), `recipe` (the Recipe picker's choice, or null), `recipeNeeds` (the line under it: its
  `text` and the `short` inputs' names, or null), `input` (the input picker's `choice` and
  `note`, or null), `order` (a queueing processor's `quantity` as shown and `canCraft`, or null; null in Hold),
  `mode` (its Mode picker, "Queue" or "Hold", or null), `hold` (in Hold, the `target` as shown and the
  storage `line`, or null),
  `queue` (its queue rows as shown, "Iron x 5 (crafting)" or "Queue empty", or null), `buyTruck` and `sellTruck` (a Depot's buttons: `text`, `enabled`, and `tip`, its tooltip, or null), `launch` (a
  Shipyard's Ship launch section: its `bill` ("have / need" per entry), the `button` text,
  `enabled`, the `note` saying why not or null, and `ships` ("Ships launched: n") or null; null for
  other buildings), `adds` (what a storage building adds, by
  resource name, as "+300"), `upgrade` (the Upgrade button's `text`, `enabled`, and `tip` lines, or
  null when hidden), `parts` (the parts of the panel showing, top to bottom, from `turntable`,
  `strip`, `state`, `rows`, `progress`, each section by name, `upgrade`, `destroy`), `progress`
  (the progress bar's value while it shows, else null), `destroy` (the Destroy button's text,
  "Cancel" under construction, or null when hidden), `destroyTip`
  (its tooltip, "Refund: 13 Wood, 8 Stone", or null when hidden), and
  `turnDegrees`; while the field detail panel is open, `field` (its id), `title`, and `rows`
  (`remaining`, `workedBy`); while the inventory is open, `inventory`: the chosen choice's rows in
  display order, each `type`, `name` (its label as shown, "Wood (30 / 100)" or "Coal"), `amount`,
  `limit` (null for a Cargo or unlimited resource), `section` (`raw`, `tier1` to `tier4`),
  `discovered`, `pinned`, and `pinTip` (its pin's tooltip as shown, or null for a row with no pin), `inventoryChoice` ("Resources", "Tier 1"), `inventoryArrows`
  (`prev` and `next`, whether each arrow can step), `inventoryPicker` (`currentWidth`, the current
  cell's width, and `nextX`, the right arrow's x in the picker), and `cargo`, the Cargo row's
  text); `buildings` (`id`, `type`, `level`, `anchor`, `facing`, `width`, `depth`,
  `workedFields` (ids), `enabled`, `built`, `buildLeft` (seconds left to build it or its upgrade),
  `online`, and `output` (amounts by type),
  `burning` (the fuel burning, or null), `status`
  (`working`, `idle`, or `off`), and `idleReason` or null);
  `trucks` (`id`, `depot`, `bay`, `state` (`parked`, `toCollector`, `loading`, `toHq`, `unloading`,
  `waitingForRoom` (older saves only), `toDepot`), `position` [x, z], `cargo` or null, `amount`, and `target` or null);
  `workedOut` (each worked-out map cell's `mapCell` and `deposit`); each building also has
  `producing` (a collector without a field's output, or null), `recipe` (the name of the
  recipe a processor runs, or null), `queue` (a queueing processor's orders, each `recipe` and
  `remaining`, or null for any other building), `hold` (a held processor's `recipe` and `target`, or
  null), `display` (the item its display stand shows, or null), and
  `charge` (a Battery Bank's stored Power, or null);
  `hoveredBuilding` (the id of the building under the pointer outside build mode, or null);
  `focusedBuilding` (the id of the building the detail panel shows and outlines, or null);
  `hoveredField` and `focusedField` (the same for resource fields);
  `camera` (`zoom`: world units across 720 pixels, `target` [x, z]: the ground point at the view's
  center, `detached`: whether a drag has moved it off the player);
  `minimap` (`shown`: on screen, so false while hidden by M or under a modal; `scale`: UI units per
  map cell; `center` [x, z]: the world point at its middle; `colorsComplete`: every terrain,
  feature, and deposit has a minimap color);
  `fields` (`id`, `type`, `mapCell`, `amount`, `stage`, `visibleModels`, `explored`, `growing`,
  `motherlode` or null);
  `app` (`loading`, `menu`, or `game`; before a game the snapshot is only `app`, `loading` (the
  progress, 0 to 1), `options`, and `ui` with `open` (`mainMenu` on the menu) and `menu` (`title`, `version` (the version label), `buttons`:
  the shown, enabled ones of the panel showing, `showing` (`buttons`, `start`, `load`, or
  `options`), `saves`: the main menu's save list (each `name`, `loadable`, and `outdated`, the
  demo first) while it shows, else null, `savesPrompt`, the list's question or null, `options`
  (the Options screen's `section`, `scrolled`, and the keys of the setting `rows` it shows, while it shows,
  else null), and `fits`: whether the title and buttons are inside the window and clear of the
  version line));
  `options` (every setting by section and key, as `option` takes them; options.md);
  `actions` (every input action by id: its `context` and the `labels` of its bindings; input.md);
  `device` (the device in use, `keyboardMouse` or `gamepad`); `rumble` (the controller's pulses:
  `count` asked for, and the `last` as weak, strong, and seconds, or null); `pointer` (the controller's pointer:
  `shown`, whether it is the player's now, and its `position` in window units);
  `chat` (`open`, the chat line's `text`, its completion list's `choices`, how many log lines are
  `shown` now, the log's latest 12 `lines` (each `kind`: `message`, `command`, `reply`, or
  `error`, and `text`), and `adminCommands`, the admin commands run in the game);
  `stockpile` (every resource); `capacity` (`power` and `water`, each with `supply`,
  `demand`, `speed`, and `state`: `normal`, `brownout`, or `blackout`, and once there is a Battery
  Bank, `stored`, `storeCapacity`, and `storeFlow`); `timeOfDay` and `daylight`; `research` (its
  `active` project or null, `speed`, and `projects`, each camel-cased with `state`, `progress`, and
  `paid`); `roads` (each road cell, by row); `bridges` (each span's `tiles` and
  `alongX`); `discovered` (the discovered resources' type names, in enum
  order); `unlockedTier` (1 to 4); `unlockedBuildings` (type names, in enum order); and
  `shipsLaunched` and `shipsLanded`; and `space` (`location`, `Planet` or `Space`, and while a
  ship is in space its `altitude` above the nearest planet's surface, `speed`, `throttle`,
  `spin` (the ship's spin in its own frame, rad/s: `pitch`, `yaw`, `roll`),
  `canLand`, `view` (`cockpit` or `outside`), `nearest` (that planet's name), and `cruise`
  (`state`, `off`, `charging`, or `cruising`; `chargeLeft`; `speed`; `locked`; `blockedBy`; the
  HUD's `aimed`; and `streak`, 0 to 1); space.md), with `away` (game seconds since the player
  left the planet, 0 on it), `points` (each point of interest's label, in order), `planet` (the
  planet the player is on or last was), `planets` (the start planet and every other landed on, in
  orbit order), `outpost` and `shipOnPad` (that planet's), `landText` (the HUD's land prompt, or
  null), `hold` (the ship's hold: `used`, `capacity`, `contents`, and in space the HUD's line as
  `hud`), `upgrades` (`cargoRacks` and `thrusters` levels), `topSpeed` (the fitted ship's), `fuel`
  and `hull`, `gauges` in space (the HUD's `fuel`, `hull`, `noFuel`, and `message` lines, and
  `controlsLine`, whether the line of keys shows), `pods`
  (each `name`, `contents`, `fuel`, and `timeLeft`, seconds, or null for a pod that never
  expires), `recoverable` (the pod L would recover, or null), `patrols` (each
  patrol's `index`, `field` (-1 when spawned), `team` ("Patrols", or "Arena 1" and on), `awake`, and `ships`: each `id`, `awake`, and while
  awake its `position`, `branch`, and `fromStation` (meters from its place on the loop), with its
  `situation` (`neutral`, `defensive`, `offensive`, or `turning`) and `grudge` (against anyone, now); and
  every ship's `hull` and `destroyed`),
  `aiShipsShown` (AI ship models drawn), `patrolMarkers` (the HUD's ship markers by id: `id`,
  `grudge`, `team`, and `text`), `aiLine` (the overlay's AI line while it shows, else null),
  `ride` (the AI ship ridden along with: `id`, `targetId`, `team`, `situation`, `branch`, and the
  ride panel's text as `panel`; null on the player's own ship), `practice` (each target practice
  ship: `id`, `scale`, `speedShare`, `speed`, `leg`, `heading`, and `hull`), `match` (the AI ship F matches the
  speed of: `id`, its `speed`, and `gap`, the player's throttle less it; null when not matching)
  and `matchLine` (the HUD's "F: match Patrol" or "Matching Patrol"; null when hidden) with
  `matchAt` (its top on screen, UI units), `bolts` (laser bolts in flight), `boltSides` (the
  player's bolts in flight by gun, -1 left and 1 right), `target` (the HUD's target: `id`, `lead`
  the lead marker's place on screen or null, and `marks` with the corner marks' `center` and
  `size`; null with none), `aimLine` (the intent's aim line in the ship's frame: `from` and
  `along`; null with none), `faded` (the labels of points' markers faded near the reticle),
  `boltsShown` (drawn), `hitMarker` (whether the reticle's hit marker shows), `stick` (how the
  mouse turns the ship: `mode`, `stick` or `direct`; the stick's point `x` and `y`; the length of
  its shaped `turn`, 0 in Direct mode; and `cue`, whether the HUD draws its rings), and with the
  station's panel open `stationPanel` (`title`, `storage`, `power`, `contents`, its `hold` section,
  its `service` rows, and `upgrades`: each `upgrade`, `level`, `next`, `bill`, and `fit`); and in
  `ui`, `awaySummary` (the summary's row texts while it is open, else null), `shipHold` (a
  building's Hold section: `fill`, and `rows`, each `resource`, `there`, `aboard`, `quantity`,
  `load`, `unload`; null when hidden), and `shipService` (its Fuel and Hull rows: `fuel`,
  `refuelNote`, `refuel`, `hull`, `repairNote`, `repair`; null when hidden). New
  checks are added as snapshot fields.
- **Input injection:** keys and mouse buttons go through `Input.ParseInputEvent` followed by
  `Input.FlushBufferedEvents()`, so they are delivered in the current frame (Godot otherwise
  buffers them until its next flush). Every injected event's C# wrapper is disposed once it is
  delivered (UI pushes too): Godot holds its own reference while it needs one, and a wrapper left
  to the garbage collector could be finalized while the engine shuts down, racing Godot's own
  cleanup of the same object and crashing the process. Aiming uses `BuildController.PointerOverride`, a world
  point projected to the screen each frame; injected mouse motion is not used because a windowed
  game reports the real OS cursor instead.

### Pause and frame stepping

- `pause` uses Godot's scene-tree pause: game nodes stop processing (sim clock, camera, views,
  animation). The scenario runner and the control channel run with `ProcessMode.Always`, so they
  keep taking commands; rendering continues, so screenshots show the frozen frame.
- `step` `{ frames: n }` pauses first if running, then runs exactly n game frames and stays
  paused. At `--fixed-fps 30` each frame is one sim tick, so `step 1` is one tick.
- **While paused, input waits for `step`:** `press`, `keyDown`, `keyUp`, and `click` are queued,
  and the next `step` unpauses, injects the queue, flushes it, and runs its frames, so everything
  queued since the last step arrives together in that step's first frame (two keys, or a key and
  a click, in the same frame). Godot drops input flushed while the tree is paused, which is why
  the executor unpauses before injecting.
- A paused `press` or `click` delivers its down event in the next step and its up event in the
  step after, so it reads as held for exactly one frame; until that later step, the snapshot still
  lists the key as held. `wait` and `hold` run as steps while paused (a `hold`'s key-up waits for
  the next step). `resume` delivers any queued input and resumes normal running.

### Running a scenario

- Windowed, with screenshots: `<godot.editor> --path src/Telaelus --fixed-fps 30 --resolution
  1280x720 -- --scenario=<file> [--output=<dir>] [--no-screenshots]`. Add `--shadows=reduced` or
  `--shadows=full` to choose the shadows instead of letting the machine decide (presentation.md,
  "Reduced shadows").
- **The planet look sheet:** `<godot.editor> --path src/Telaelus -- --render-planets
  [--output=<file>]` draws every planet kind's maps and rolls into one image (space.md).
- **Import first.** Launching the game does not import assets; only the editor and
  `<godot.editor> --headless --path src/Telaelus --import` do. A run started by hand after a pull
  that adds or changes assets needs that import first, or a model whose converted file is missing
  fails to load. The import takes about 2 s when nothing changed.
- Headless, state only: `<godot.editor> --headless --path src/Telaelus --fixed-fps 30 --
  --scenario=<file> [--output=<dir>]`. Headless implies `--no-screenshots`, which turns each
  `screenshot` into a `snapshot`. A headless window is 64 x 64 and ignores `--resolution`, so
  the scenario runner sizes it to 1280 x 720, and the UI lays out and UI clicks land as they do
  windowed.
- **A scenario starts at the main menu.** Its first command runs once the loading screen is done
  (the models loaded and the pictures drawn, so screenshots show them). `newGame` `{ seed?, trainer? }` goes
  into a new game whatever the current state, from the menu or replacing the game in play (the seed
  when given, else the scenario seed, 1); the next command runs a frame later. Every game scenario
  begins with it; commands that need a game fail with "no game yet: start one with newGame" before
  one. `wait`, `pause`, `step`, `expect`, `snapshot`, and `screenshot` work on the menu too. Clicks
  on the main menu's buttons come later.
- **A run's saves are its own:** the executor points `SaveStore.Folder` at `<output>/saves`, so a
  scenario or live run never reads or changes the player's saves, and every run's menu starts
  with none.
- **Wait a frame or two after opening a dialog before `clickUi`:** a control's place comes from its
  layout, and a dialog opened the frame before (the game menu on Escape in a freshly loaded game)
  has not been laid out yet, so the click lands where the control is not.
- Relative `--scenario` and `--output` paths resolve against the repo root, because Godot changes
  its working directory to the project folder when given `--path`.
- `--fixed-fps 30` matches the sim's 30 Hz tick, so every frame advances exactly one sim tick:
  frame counts in `wait` and `hold` are tick counts, and runs repeat exactly. It also guarantees
  that input held for a single frame (a `press`) overlaps a sim tick; at 60 fps the sim ticks only
  every other frame, so a one-frame press of a polled key (E) could be missed. If the
  sim tick rate changes, this value changes with it.
- `AppRoot` attaches the `ScenarioRunner` only with `--scenario` and only in debug builds. The
  runner processes with `ProcessMode.Always`, so scenarios can use `pause` and `step`, and with a
  process priority after the game's, as when it was the game's child. Its report's perf summary
  samples whichever game is in play.
- **A fixed start:** a scenario's game is built from `AppRoot.ScenarioSeed` (10551, a server seed
  whose start system has a Temperate planet I, a gas giant II, a Barren III, and clear flight paths)
  unless `newGame` or `--seed` names another, so the world, spawn, and camera before the next
  command are the same every run (interactive runs keep a random world). Together with the camera
  jump in `initMap` and `teleportPlayer`, a scenario's first frames do not depend on chance.
- **Output:** by default `test-output/runs/<yyMMdd-HHmmss>-<name>/` at the repo root
  (git-ignored), or `--output`. It holds the PNGs and `report.json`: scenario name and file,
  result, exit code, message, frame count, a run-level `perf` summary, and one record per
  executed command (step index,
  command, frame, the step's JSON, outcome, message, and detail: expectation results with
  expected and actual values, or the snapshot for a capture). `hold` records as its three parts.
- **Performance summary:** the report's `perf` covers every frame of the run: `mode` (`windowed`
  or `headless`), `uncapped`, `frames`, `renderer`, `budgetMs`, the average and worst
  `headlineMs` (the larger of the CPU and GPU times) and `workMs`, the average
  `scriptMs`, `renderCpuMs`, and `gpuMs`, the average and worst `simMs` and `frameMs`, the
  average and worst `aiMs` while AI timing was on (`aiMsAvg`, `aiMsWorst`; null with it off), and
  the average and peak `draws` and `objects`. A scenario run with `--ai-timing` also writes
  `ai-timing.jsonl` into its folder (presentation.md, Performance). Headless runs use a dummy renderer, so their timings and
  render counts are not measurements; measure windowed, with `--uncapped` for true frame times.
  Scenarios never assert on timings or draw counts, which vary by machine. To compare a change,
  run `perf-walk` several times before and after (`<godot.editor> --path src/Telaelus --fixed-fps 30
  --resolution 1280x720 -- --uncapped --scenario=src/Telaelus.Integration.Tests/Scenarios/perf-walk.json`)
  and compare the medians: run-to-run noise is about 10%.
- **Exit codes:** 0 passed; 1 an expectation failed; 2 the scenario was invalid (unreadable file,
  bad JSON, unknown command, bad arguments) or a step threw. A run stops at its first failure and
  still writes its report. The last lines of stdout are `SCENARIO PASSED|FAILED|ERROR: ...` and
  `SCENARIO REPORT: <path>`.
- **Shutdown trace:** a run also writes `shutdown.log` in its output folder (`ShutdownTrace`),
  flushed line by line, each line the milliseconds since the trace started and a step: the trace
  started, the report written and quit requested, the game root leaving the tree and finishing
  .NET's finalizers, and the last node's deletion. A run that dies while quitting shows how far it
  got.
- **`--exit-garbage=<n>`** (a stress knob, after `--`): just before quitting, the runner drops n C#
  input events and starts a garbage collection without waiting, so finalizers are still running as
  the engine shuts down. With the shutdown handling in place such runs still exit cleanly; it
  exists to prove that.

### Stress runs

- **`src/Telaelus.Integration.Tests/tools/stress_scenarios.py`** runs scenarios many times to catch
  intermittent failures: `python src/Telaelus.Integration.Tests/tools/stress_scenarios.py <names...>
  [--all] [--runs N] [--jobs J] [--timeout S] [--dumps] [--dump-type 1-4] [--exit-garbage N]
  [--keep-ok]` (Godot is `godot.editor` from `tools.json` if set, else `godot` on `PATH`). It
  imports the project once before its runs, and stops with Godot's exit and log if that fails. Each run is the headless launch the integration tests
  use, in its own folder under `test-output/stress/<yyMMdd-HHmmss>/`.
- **Classes:** ok (exit 0, report passed), failed (the scenario failed: its report's exit code),
  shutdown (the report passed, then the process died), crash (died before its report), timeout.
  Problem runs keep stdout, stderr, the report, and `shutdown.log`; ok runs are deleted unless
  `--keep-ok`.
- **Output:** a progress line (a dot per ok run, a letter per problem run, with its exit as a
  named Windows code and its crash signature: the .NET fatal or unhandled-exception lines and top
  stack frames from stderr), a table of classes per scenario, how many runs left C# references to
  Godot objects at exit ("Leaked unsafe reference" in stderr, the shutdown crash's precondition),
  the distinct crash signatures, and `summary.json`.
- **Dumps:** `--dumps` sets `DOTNET_DbgEnableMiniDump` and its settings on the Godot process, so
  the .NET runtime writes `crash-<pid>.dmp` in the run's folder when it dies (type 2, with heap,
  by default: enough for managed stacks in `dotnet-dump`). No system setting changes.

### Bot runs

- **`dotnet run --project src/Telaelus.Bots -c Release -- run [--seeds 1-24] [--bot-seeds 1]
  [--goal launch]`** plays generated worlds headless with the planner bot and writes one report
  per run plus `summary.md` and `summary.json` under `test-output/bots/<yyyyMMdd-HHmmss>-<label>/`.
  It measures balance (milestone times, capacity shortfalls, idle reasons) rather than passing or
  failing. See bots.md, "Bot runs". The bot's own tests are in `src/Telaelus.Bots.Tests`
  (`dotnet test src/Telaelus.Bots.Tests`).
- **`ai-arena`** (bots.md, "AI arena") measures AI dogfights over many seeded fights. Its tests
  (`AiArenaTests`, 2-minute fights to stay quick): no flips in 20 fights of 1v1 and of a Scout
  against one Patrol; the same seed giving the same `fights.jsonl` lines; a 15° fire cone on the
  first team firing more; identical 1v1 teams each winning 30% to 70% of 20 five-minute fights,
  with 90% of them ended; under 5% stalemates in 40 of 2v2; the chase parsing, running, and
  holding the tail at least 30%; a full-rate Patrol (`turnEffort=1`) held to less time on the
  tail; no aim error on the first team hitting
  more; the baseline flagging a measure moved past its tolerance and not one
  inside it; the summary's JSON round-tripping; and a trail PNG written, the same bytes for the
  same fight.

### Integration tests

- **Project:** `src/Telaelus.Integration.Tests/`, xunit.v3, separate from the engine-free sim tests. A
  `ProjectReference` to `Telaelus.csproj` with `ReferenceOutputAssembly="false"` builds the game first.
- **One test per file:** `ScenarioTests.Scenario` is a `[Theory]` over the file names in
  `Scenarios/*.json`, so each file is its own test in Test Explorer and `dotnet test`.
- **Parallel:** the scenarios run in parallel, at most 4 Godot processes at once (`MaxThreads = 4`
  in the project's `AssemblyInfo.cs`, matching the stress script's 4 jobs), after the one import.
  The suite takes about 20 s.
- Each test runs Godot headless with `--fixed-fps 30`, an output folder under
  `test-output/integration/`, and a 60 s timeout (or until the test run is cancelled). It passes on exit code 0; a failure message
  gives the exit code, the report's message, the run folder, and the end of stderr.
- **Godot path:** the `GODOT_EDITOR` environment variable, else `godot.editor` in `tools.json` at
  the repo root (found by walking up to `Telaelus.slnx`), else `godot` from `PATH`.
- **Import first:** the `ProjectImport` class fixture imports the project headless (`--import`,
  with Godot's output in a log file) once, before the first scenario: about 2 s when nothing
  changed, up to 5 minutes allowed for a fresh clone. If it exits non-zero or times out, every
  scenario fails with its exit and the end of its log.
- **In CI:** the GitHub workflow's test job runs the sim tests and these on Linux, with
  `GODOT_EDITOR` set to the editor `ci/export.py setup` downloads (builds.md).
- **Schema checks:** `ScenarioSchemaTests`, in the same project but without launching Godot,
  checks that `scenario.schema.json` has no duplicate keys (JSON lets a later key silently replace
  an earlier one) and validates every scenario file against it with JsonSchema.Net, one test per
  file. This keeps the `$schema` that editors use accurate.
- **Input source check:** `InputSourceTests`, also without Godot, fails when a presentation file
  other than `InputActions.cs` and `ChatView.cs` names a key or reads one directly (input.md).
- **Run:** `dotnet test src/Telaelus.Integration.Tests`, or `dotnet test Telaelus.slnx` for everything.
- **What belongs here:** what only the running game can show (input reaching the right place,
  presentation state, views mirroring the sim). Sim rules belong in the unit tests. Screenshot
  steps in a kept scenario are for manual runs; the test suite skips them.
- **Current scenarios:** `boot` (the game starts; player at the center, nothing on the map but
  the HQ in the empty map's north-east corner),
  `field-detail` (clicking a field opens its panel with its name, Remaining, and Worked by; the
  field keeps its outline; two Mines show as "2 Mines" and Remaining falls as they dig; a
  building and a Forest Wood field switch the panel; empty ground closes it; it closes when its
  field depletes),
  `free-camera` (a right drag pans the camera and not the player, keeping the grabbed ground under
  the pointer, and a 2-pixel drag does not; Space slides it back; Ctrl + left drags the same; a
  building can be clicked while panned; Space after clicking a button does not press it again;
  with the player under an open panel, Space jumps the camera back; a 2-pixel drag is a click that
  walks; a right click to walk leaves a panned camera where it is, and Space then slides it back; the camera stops at the map's edge; a drag over the build menu does nothing; a Ctrl +
  left drag in build mode places nothing),
  `minimap` (on generated world 1: shown at scale 2 with every color present; a trail of
  teleports reveals a path; a click 10 pixels above the disc's center moves the camera 5 map cells
  along the view, detached, without walking; a drag moves it with the pointer; a click far into
  the dark stops at the explored area's edge; a right click on it does not walk; the wheel steps
  the scale to 1 and then 4 without zooming the camera; M hides and shows it, the notifications
  starting under the top bar while it is hidden and under the disc while it shows; the build menu hides
  it; its hidden state and scale come back through a save and load),
  `fog` (on the empty map with fog, a field beyond sight is not drawn and cannot be hovered;
  coming into sight reveals it, and it stays revealed after the player leaves),
  `hud` (the debug overlay starts hidden and F3 toggles it; the top bar starts with no pins on the
  empty map, then shows each discovery pinned in table order as amounts, Crude Oil dim with no storage, with tooltips of name, amount, and limit, and no Power, Water, or ship bill with none on the network; the hint overlay shows the harvest hint
  and its bar; I opens and closes the inventory, grouped by tier with discovered resources first;
  the inventory and a building's detail replace each other; a panel covers the debug overlay),
  `power` (a Lumber Mill with no supply is in a blackout; two Burner Generators on Coal power it; three
  Refineries and a Chemical Plant push demand into a brownout at 75%, and an Electrolyzer into a
  blackout, on the top bar; the
  generator's panel shows its supply and Best fuel),
  `crafting-queue` (a Smelter idle "Queue empty"; its panel's "+" held 1.5 s climbing to 17
  cycles, "-" held back to one, and a click stepping one cycle; Craft adding an order; its status strip's burning entry naming Coal's +30% speed; a later Iron order going after
  a Copper one; an order's X removing it;
  the first order counting down and the Smelter idle when the queue is done; the line under the
  picker naming the recipe's needs, and its input short once storage runs out; windowed screenshots
  of the empty queue, the queue, and the end),
  `hold-mode` (a Smelter switched to Hold from its Mode picker holding at the 2 Iron in storage;
  "+" making one more and holding "Holding: 3 Iron"; Iron used elsewhere made back; "-" held down
  to one cycle; back in Queue mode, by clicking the Queue cell, with an empty queue; windowed screenshots making and holding),
  `refining` (a Steel Mill's Auto input picker and its note and recipe text; an Electrolyzer on
  Hydrogen feeding a Fuel Plant to Rocket Fuel; no ship bill on the top bar),
  `menu` (the loading screen done and the menu showing its title, its version label (matching "v0.2.0" or "v0.2.1-dev.5 (3b42f27)"), and New Game, Load Game, Options, and Quit,
  fitting the window; New Game's choice with Learn to Play and Escape back; Load Game's list with
  Demo first; Options shown and Back; `newGame`
  going into a game, and a second replacing it with a fresh world; a Learn to Play game on trainer step 1 with no question; windowed screenshots of the menu,
  the start choice, the list, Options, and the game),
  `input` (the input actions' contexts and default labels on the menu and in a game; T reaching
  the research action, opening the research tree and closing it),
  `gamepad-flight` (a controller in flight: the left stick raising the throttle, which stays; the
  right stick yawing at -1.59 at a full push and -0.386 at half, through the curve; X the view; a
  hit of half the hull rumbling at 0.8, 0.8, 0.3 s and nothing with Vibration off; A charging and
  engaging the cruise drive with its pulse; "LT: match Patrol" and LT matching; RT firing bolts),
  `gamepad-planet` (a controller on the planet: the right stick walking up and right relative to
  the view and stopping on release; RT held panning with the player still and R3 recentering; LT
  held zooming in 5.3 in 10 frames; X harvesting with the hint reading "[X] Harvest Wood"; d-pad up
  opening and closing research, d-pad down the inventory, B closing it; RB, the pointer, and A
  choosing a Mine, LB turning it, A placing it; L3 walking to the pointer; the trainer's first step
  in controller wording, rewritten for the mouse after a key),
  `gamepad-menus` (a controller on the main menu: A making it the device in use and showing the
  pointer; A clicking New Game where the pointer rests; B backing out; the left stick moving the
  pointer 30 units a frame at a full push; the right stick scrolling the Controls rows; A held
  dragging the deadzone slider; the mouse moving making the keyboard and mouse the device again),
  `options` (the game menu's Options opening the modal on Display; the sections switching; Direct
  clicked showing its row in place of the stick's; Invert Y-axis; Reset section restoring the
  defaults; render scale 50% showing the upscaler and naming "50% FSR" in the renderer; shadows Off;
  UI scale 150% and back to Auto; Back and Escape returning to the game menu, which opens Options
  on the section shown last; autosave every 2 minutes writing one at 8x speed and Off writing no
  more; in space the controls line hidden by its setting; windowed screenshots of each section),
  `save-load` (Escape opening the game menu and standing the game still; Save Game saving "Save
  1" through the dialog; Load Game asking first with unsaved progress and bringing the saved
  stockpile back; `saveGame` and `loadGame`; Main Menu asking first, and the menu then showing
  Continue and Load Game; windowed screenshots of the game menu, the dialogs, and the menu),
  `save-version` (two saves planted at version 0 listed as "Saved by an older version", not
  loadable; opening Load Game asking to delete them; Keep dismissing it until the list is reopened;
  Delete leaving only the current save, which loads),
  `demo` (Load Game's list offering Demo first, and Load on it opening the town at the widest zoom, powered, with
  Material Transfer running and four trucks, and its Iron still rising a minute later; windowed
  screenshots),
  `roads` (Bridge first and Road among the menu's Tier 1 cells; the menu's Road tool painting a 2-cell-wide L by drag and taking its Stone, a Shift drag
  removing part of it for half back, a right drag panning instead, Escape leaving build mode; a Mine across a strip of ShallowWater out
  of a truck's reach until the Bridge tool spans it, then the truck hauling its ore home over it),
  `road-gaps` (the Road tool aimed at one cell of a 2-cell gap between two Silos off the even grid
  laying the road down the gap, and one click closing a one-cell gap between two road ends for 1
  Stone),
  `research` (a Research Lab and every Tier 1 project complete; T opening the tree on Material
  Transfer, the tree in Tier 1 to 4 sections, Tier 1's heading checked and Tiers 3 and 4 headed with
  the research that unlocks them; selecting Deep Mining showing it in the drawer; starting
  Material Transfer from the drawer taking its fee; pausing keeping progress; resuming without a
  second fee; the project completing, Advanced Material Transfer staying locked until Electronics
  unlocks tier 3; a running card outlined `running` and a complete one `complete`; then Advanced
  Material Transfer's card selected, available; and an online Mine's Iron Ore reaching storage),
  `power-consumers` (at midday a Solar Array's 50 Power charging a Battery Bank at 50, with the
  clock, power, and store readouts; at night the bank carrying a Lumber Mill at Normal; a Fission
  Reactor on Fuel Rods and eight Water Pumps' Water adding 400),
  `later-tiers` (a Sawmill's Lumber; a Cement Kiln's Cement and stored Sand turned into Concrete by
  a Concrete Mixer on Power and Water; a Brine Well on a salt flat pumping Lithium into a Stockyard; a
  Semiconductor Fab's display stand and recipe changing to Processor when its Silicon Wafer order
  is done),
  `first-ship` (a Fabricator making Hull Plate, its display stand showing the part and changing
  when its Hull Plate order is done and the Steel Beam order runs; a Shipyard's panel showing the bill short and Launch ship
  disabled with why; with the bill seeded, the ship on its pad and the button enabled; L doing
  nothing; the button launching it, the bill counting down again, and "Ships launched: 1"),
  `first-flight` (a launch from a placed Shipyard putting the ship 20 km up in the cockpit view;
  the throttle climbing and holding; V switching views; in the landing zone, L landing it beside
  the Shipyard), `space-start` (a new game in space over planet I with no base and an Outpost Kit in
  the hold, no launch counted; landing scouting it, "Scouting I", and the kit founding its
  base: the HQ, the pad with the ship on it, and the kit's stock), `cruise` (the start system's
  points of interest; aimed at II, a gas giant 2.6 million km out, C charging for 3 s and locking
  it; held W doing nothing while cruising; the streaks at half strength or more after 90 s; dropped
  out 30 km above II with the streaks gone; C dropping out by hand on the way to Field B; planet I's
  landing zone blocking the drive), `outposts` (the start system's III, a Barren world: "L: Land on
  III" over it; the first landing handing over to a game for III, scouting with no base ("Scouting
  III", "B: Deploy Outpost Kit", the kit in the hold); a right click flying the ship 12 units and
  exploring 46 more cells; L leaving and a later landing coming down over the spawn with the
  explored cells kept; B and two R presses showing the kit's ghost placeable facing South, and a
  click deploying it: the HQ, pad, ship, and 50 Wood, 50 Stone, and 35 Iron, the kit gone; a launch
  from the pad taking nothing and starting 20 km up; landing back on the same pad; planet I, with no
  base in a game started in space, scouted with no kit left ("B: needs an Outpost Kit in the hold");
  a save and load keeping both planets), `away-time` (5 minutes in space leaving the planet still;
  the landing catching it up, half a day of time of day and Iron from a Smelter; the summary opening
  after the fade with Iron's rise first and adding no toasts, closed by Enter; a trip of 3 days and
  5 minutes catching up only the cap, the summary closed by Escape), `station` (a Cargo Launcher's
  panel offering only "Launch station core", disabled without a core; the core launch taking the
  core and fuel, a pod lifting off, and I Station in orbit; the panel turning to the manifest, two
  lines picked and stepped, loaded from storage at once, and launched to the station; the ship
  launched, I Station off the right wing, "L: Dock at I Station" within 300 m of the berth and not
  at 420 m; L switching to the outside view and easing the ship in; the station's panel with 37 /
  100 Cargo, Power 15 / 50, and the payload; Undock backing out to rest and closing it),
  `cargo-hold` (Thruster parts launched to I Station; no hold before the first launch; the ship
  landed back at planet I, the Shipyard's panel showing the Hold section, Iron and Glass loaded; the
  HUD's "Hold 20 / 25" in space; docked, Glass unloaded into the station, Thrusters 1 fitted (top
  speed 312.5 m/s, its bill gone) and Glass loaded back; at III, scouting, the outpost founded
  without a kit (`deployKit` `free`, the hold being too full for one), the Landing Pad's panel with
  the hold, and Unload everything putting it all in the outpost's storage),
  `fuel-and-hull` (a Shipyard launch filling the tank and the HUD's gauges; an empty tank's
  warning and no cruise; a wreck with Iron aboard towed to planet I with a lasting toast and a "Lost
  cargo" pod; the Shipyard's panel repairing 25 hull for a plate and refuelling 200 Fuel for 200
  Rocket Fuel and 80 Liquid Oxygen; L beside the pod bringing the Iron back aboard),
  `ai-ships` (a game started in space: every patrol on rails and none drawn; near Field A its
  one-ship patrol awake and following its loop; its grey marker reading "Patrol" and the distance,
  in the outside view and up close; a 30 m/s ram giving it a grudge, a
  "Grudge/Respond/Fight" branch, and a red marker; with the ship 45 km away and the grudge run
  out, back on rails; back near, on its loop again; F3's AI line),
  `arena` (near Field A, `spawnFight` a 1v1 ahead: two markers in their teams' colors, neither red;
  20 s of fighting each other with the player's hull whole; one shooting the other down within
  two and a half minutes, one marker left),
  `ride-along` (`spawnFight` with `ride`: the ride panel naming an Arena ship, one marker (its
  target); W held not opening the player's throttle; after the kill the ride on the ship left
  with no markers; Tab back to the player's cockpit),
  `flight-stick` (the stick held half way right: no drift, a turn of 0.33 and a steady yaw of
  0.53 rad/s; the center settling the spin; a point inside the centering zone turning at once
  and back at the center within a second; the game menu centering it; Direct mode with no stick,
  cue, or turn; riding along centering it and hiding the cue),
  `target-practice` (a x3 practice Patrol 1 km ahead at half speed, on its first leg; `/practice
  30` slowing it to 60 m/s; its second leg after 10 s; M, X, A, Ctrl, and 3 doing nothing in
  space (the mouse mode, the throttle, the speed, and the target's speed unchanged); S held
  taking the throttle to zero),
  `match-speed` (`spawnFight` a chase 1.2 km ahead: "F: match" offered; F holding the throttle
  within 5 m/s of the ship's speed with "Matching" shown; W ending the match),
  `chat` (Enter opening the chat line and Escape closing it without the game menu; `/give
  iron_ore 50` and `/give hull_plate 20` replying and filling storage; a misspelled resource's
  suggestion; the completion list for `/give hu`; the log's panel fading after 10 s and a new
  line bringing it back with the older lines; in space `/spawn
  practice`, `/fuel 10`, `/repair`, `/tp field_b`, and W not flying the ship while the chat line
  is open, then flying it once closed),
  `combat-hud` (6 km over Field A, nose toward it: with no target two shots from the left gun
  then the right; a practice Patrol 400 m ahead the target, its corner marks centered on it at
  least 25 units across, the lead marker near the center, the match line below the stick's ring,
  and planet I's and Field A's markers faded; destroyed, no target and nothing faded),
  `guns-on-the-reticle` (a practice Patrol 400 m dead ahead: the aim line from the cockpit eye,
  all 8 bolts of a 2 s burst hitting; then in the outside view the aim line from the chase camera,
  the Patrol about 8 units below the reticle, and a burst passing over it),
  `lasers` (at Field A, firing on its patrol ship from behind, from the cockpit: bolts drawn, the hit marker, hull
  down by 3 a hit, a grudge and a Fight branch; at 3 hull a last volley destroying it, leaving a
  "Salvage" pod with 10 minutes on it; L beside it recovering goods and Fuel; ten minutes on, the
  ship back on its loop and whole; rammed, it fights, and the Scout at 6 hull is shot down and
  towed),
  `trainer` (a generated world: the question starting it; all 13 steps done by doing them, each
  reading Done before the next; the ring on the nearest Wood and on the camp; a step already done
  completing at once; the "Trainer complete" toast; the card's X asking to stop, Keep going and
  Stop; a save resuming the step; the game menu without a Trainer button),
  `notifications` (no toasts in a new world; seeding Wood showing only "Discovered: Wood"; the
  build menu hiding the stack and holding its time, a discovery
  under it joining the hidden stack, all showing again once it closes and gone after 5 s; a finished project's lasting toast held while
  hovered and closed by its X (Better Mining I's); Steel Works showing its research toast and "Tier 2 buildings and
  research are now available" above it; a Water blackout and a ship launch each a lasting toast; a burst of
  discoveries as one toast without detail; a fifth and sixth toast pushing out the oldest brief
  ones; the lasting ones gone after 15 s),
  `renewables` (a Forester on Water growing its trees, a Lumber Camp idle until they are
  grown and then cutting; a Quarry beside a mountain; a Deep Mine on a Laterite producing Iron Ore,
  its panel's Site row and Output picker; a worked-out Crude Oil marker named on hover; a Rock
  Crusher crushing seeded Stone into at least 2 Sand in 90 s),
  `trucks` (a new Depot online beside the HQ with one truck, its panel showing a bay per truck
  slot, buying a second from its panel,
  selling it for 8 Iron and 5 Wood back (the first then selling for nothing) and buying it again, a
  Mine linked by Small Hubs
  filled to 12 getting a truck that loads, carries it round to the HQ's pad, backs on, unloads it
  into storage there (hovering it reads Unloading), and parks, the
  Mine's truck entry in its status strip, hovering a parked truck),
  `sand` (a Sand field discovers Sand, which pins itself on the top bar with Stone's limit and no
  Sand capacity readout; a Glassworks waits for Sand, makes Glass from 4 seeded Sand, and waits
  again; its panel's recipe row reads "2 Sand to 1 Glass, 12 s"),
  `network` (a Mine out of reach is offline with the warning marker and makes nothing; E still
  collects what its buffer holds; N shows the overlay; one Small Hub in the HQ's link range brings it
  online and working; the placement tooltip's
  online line; a selected hub's panel shows it online and only its own coverage),
  `storage` (Wood at the HQ's 100 shows full, in red, on the top bar and the harvest hint says Storage
  full; a Silo raises the limit to 400 and harvesting resumes; the inventory's Cargo row; a
  discovery pinning itself, unpinning and pinning again from the inventory in table order, the pin's tooltip, and
  the bar filling at 8 so a ninth discovery does not pin itself and its row's pin is disabled with "The top bar holds 8: unpin one first"; the Silo's detail lists what it adds),
  `inventory` (it opens on Resources, every raw row named and darkened with "Not yet found";
  the rows in name order within discovered and undiscovered; a field in sight and a held resource are discovered, pinned, and move to the top; the right
  arrow steps to Tier 1, whose rows say "Not yet made", and stops there while Tier 2 is locked; it
  reopens on Tier 1; after Steel Works the arrow reaches Tier 2's 13 rows),
  `arrow-picker` (the current cell keeping one width so the right arrow never moves; each arrow
  disabled at its end; hidden locked tiers skipped until research shows them),
  `building-detail` (clicking a building opens its panel with the on/off toggle and Network in
  its status strip, the state line in its tone, and the right status rows; the world
  keeps its hover with it open; it turns the building off and on; clicking another building
  switches it; empty ground, B, and Escape close it; the panel is a third of the window wide; Destroy shows
  its refund on hover, asks once, then refunds half the cost),
  `build-menu` (B opens the menu on Tier 1, Road and Bridge sorted in with the buildings,
  affordable in color and short ones gray; a locked tier chosen showing "Locked: unlocked by Steel Works research" and its buildings as
  locked cells, a click on one keeping the menu open; a level whose research is not done a locked cell, last,
  its tooltip naming that research and a click on it doing nothing; after Steel Works Tier 2
  showing its 11 open buildings and 8 locked levels (the Sand Collector's level 1 among them, behind
  Sand Collection) and the menu reopening on the tier last viewed; the modal menu stops the world; a hover shows the
  description and then the cost; B, Escape, and Close close it; clicking an unaffordable cell
  selects it with the placement tooltip),
  `process-speed` (a level 1 Mine with no Speed entry, then "+25%" in green after Better Mining I;
  a Deep Mine in a blackout at "-100%" in the warning tone, its tooltip naming its level and
  research parts and the blackout's share; powered, "+140%" in green),
  `building-upgrade` (a Mine's Upgrade to Deep Mine disabled and naming Deep Mining while
  locked, then marking the short amounts, then enabled; pressing it pays the difference and builds
  the upgrade, its panel showing only the turntable, Under construction, the progress bar, and
  Cancel (refunding the upgrade's price); once built it keeps the
  id and anchor, makes a level 2 Deep Mine whose panel title and picture follow, offers no further
  upgrade, and raises the refund to half of all it has cost),
  `construction` (a Mine and a Burner Generator clicked into place show their scaffolding and
  crane scenes rising stage by stage; the Mine's panel under construction shows only the turntable,
  Under construction, the progress bar, and Cancel with its full refund; Cancel on the Generator
  refunds its whole cost at once with no confirming; the Mine is built after 8 s),
  `build-rotate` (R rotates the Refinery ghost 2 x 3 to 3 x 2 and back), `pump-facing` (a Water Pump's ghost
  turns to face the water at a spot, R steps only among the facings that face water there and
  leaves a single one alone, away from water R turns as usual, and a click places it facing
  the water; a Water Wheel's ghost cannot be placed beside the pond, turns East on a river's west
  bank, and a click places it facing East), `place-at-mouse` (aim and
  click places a Mine at the expected anchor; the ghost counts an Iron Ore field in range),
  `walk` (a right click walks there with the destination ring, and Ctrl + left the same; a left
  click on ground does not walk; a right click with a building's panel open walks and keeps it
  open; a right click on the building walks beside it, and on a pond to its nearest shore; a right
  drag pans without walking; in build mode a left click places and a right click walks),
  `harvest-input` (holding E fills the progress bar and harvests one Wood at 3 s), `field-stage-views` (visible models track the stage and
  vanish with the field), `pause-step` (a right click and a key, while paused, wait for `step`, the walk starting
  with the release,
  and steps advance exact ticks), `place-on-player` (a building cannot be placed on the player;
  right beside them it can, and a click still walks the player away), `terrain-types` (every terrain, with a salt flat in a ring of sand
  and a screenshot of it, a mountain on each ground that takes one, and rivers in every shape on several bank terrains render; the ghost is blocked on a
  river channel and allowed on its bank; the snapshot reports the terrain, biome, and feature under
  the player), `building-models` (every building model in every facing, the tinted ghost for each
  type, red over a blocked spot, and placement still works), `resource-fields` (every deposit's
  field model renders; Crude Oil cannot be hand-harvested; a Mine fills from the nearest mineral
  deposit and an Oil Well from its seep), `generated-world` (a generated world from a fixed seed
  starts the player on open Grassland in chunk (0, 0) with the 3 x 3 chunks around them generated
  and tiles drawn; crossing into chunk (1, 0) generates the chunks around it and the tiles
  follow), `field-batches` (every built terrain tile has a field batch, and batches follow the
  tiles into another chunk), `perf-walk` (the standing performance benchmark: seed 4 at the widest
  zoom, nine clicks of walking for about 30 seconds; in the suite it is a smoke test of a long walk
  across chunks that checks the walk ended where it should), `showcase` (the README's screenshot:
  a town of 57 buildings of 36 types on the demo save's world, placed providers first so the
  Fission Reactor has its Water (two more Pumping Stations come last, for the Water the
  rest draws), every queueing processor given an order, Material Transfer done
  and Steel Works running; after 20 seconds power and water are normal and the last
  building is online, then a shot at zoom 50 that is copied to `docs/images/showcase.png` by hand).

### Live control channel

- **Starting:** `<godot.editor> --path src/Telaelus --fixed-fps 30 --resolution 1280x720 --
  --control-port=<n> [--start-paused] [--output=<dir>] [--no-screenshots]`. Debug builds only;
  ignored if `--scenario` is also given. `--start-paused` pauses once the world is built.
  Screenshots and the session log go to `test-output/runs/<yyMMdd-HHmmss>-live/` or `--output`.
- **Transport:** a `TcpListener` bound to `IPAddress.Loopback` (127.0.0.1 only; nothing else can
  connect) with a minimal HTTP/1.1 parser on a background thread. It needs no URL reservation or
  admin rights, unlike `HttpListener` on Windows. Each request is queued and run on the main
  thread by `ControlChannel` (a `ProcessMode.Always` node) with the shared `CommandExecutor`; one
  request runs at a time, in arrival order. Responses close the connection.
- **Endpoints:**
  - `GET /status`: `ready`, `paused`, `frame`, and the run folder `output`.
  - `GET /snapshot`: the current state snapshot.
  - `POST /commands`: one step object or an array of them, in the scenario format. The response
    comes when the last command finishes (so `wait`, `step`, and `hold` hold it) and has
    `passed` (every `expect` passed), `error` (null, or a runtime failure such as an invalid
    placement, which stops the rest of the request), `results` (per command: `index`,
    `command`, `input`, `outcome` ok/failed/error, `message`, `detail`; a screenshot's detail
    includes its absolute `path`), and the final `snapshot`. A failed `expect` is HTTP 200 with
    `passed: false`; the game keeps running.
  - `POST /quit`: responds, then exits the game.
  - An invalid request (bad JSON, unknown command, bad arguments) is HTTP 400 with `error`, and
    nothing in it runs. An unknown path or method is HTTP 404.
- **Session log:** every request and response is written to `session.json` in the run folder, so
  a session can be reviewed or trimmed into a scenario file.

### Agent workflow

- During implementation, write an ad hoc scenario (for example under `test-output/`), run it
  windowed, and read the PNGs and `report.json`. To keep it, add `expect` steps for its state and
  move it into `Scenarios/`.
- To explore interactively, start the game in the background with `--control-port`, poll
  `/status` until it answers, send commands with `curl -s localhost:<n>/commands -d '<json>'`,
  open the returned screenshot paths, and finish with `curl -s -X POST localhost:<n>/quit`. Use
  `--start-paused` and `step` to inspect changes frame by frame.

## Related

- simulation.md (the sim, `Simulation.Debug`), presentation.md (`GameRoot`, testing code),
  buildings.md (the pointer override), `docs/development.md` (the test gates).
