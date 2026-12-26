# Changesets

A changeset is one coherent unit of change: what we are adding or altering, the code it requires,
and the blueprint updates it entails. A changeset in progress lives here as `<slug>.md`; once
implemented it is stamped `YYMMDDHHMM-slug.md` and moved to `completed/`. Plans we expect to want
but are not building yet are parked in `future/` until their time comes. (The lifecycle and naming
rules are in ../development.md.)

## Future

Parked plans, not approved; see `future/`.

- **graphics-settings** - The renderer choice (Forward+ or Mobile, on restart, with a first-launch
  default by GPU) as a row in the Options screen; the rest of the graphics settings shipped with
  Options Screen.
- **base-marks** - A small HQ picture beside the marker of every planet where the player has a base,
  in place of what the name "Home" told them before System Identity.

## Completed

Newest last. One line each; open the file for the full spec.

- **2611100901-project-foundation** - Stands up the Godot C# project, the sim/presentation
  architecture, the fixed-step loop, and the orthographic camera.
- **2611100902-player-and-grid** - Adds the tile grid, a drivable player with camera-relative
  movement, and a follow camera with zoom.
- **2611100903-resources-and-harvest** - Adds resource nodes, the stockpile, hand-harvesting, and
  the HUD.
- **2611100904-buildings-and-production** - Adds grid building placement and the Ore to Metal to
  Fuel production chain.
- **2611100905-ship-launch** - Adds the ship launch win condition (500 Fuel, 100 Metal).
- **2611100906-model-asset-pipeline** - Renders resource nodes with footprint-capped CC0 models and
  a colored box fallback.
- **2611100907-animated-character** - Renders the player from an animated character scene with a
  capsule fallback.
- **2611100908-terrain** - Adds tile-based terrain (grass, water, mountain) with a fixed layout and
  colored tiles with shoreline previews.
- **2611100909-impassability** - Blocks movement and placement on water, mountain, resource nodes,
  and buildings.
- **2611110949-world-map-cells** - Splits the world into map cells (terrain, resource fields) and
  fine cells (buildings, movement); adds staged resource fields, building footprints and facing,
  and extractor work areas.
- **2611111121-sim-project-split** - Moves the Godot project to `src/Game` and the simulation into its
  own `Game.Sim` class library, which the game references.
- **2611111128-sim-unit-tests** - Adds the engine-free xUnit sim test project, a seam check that the
  sim references only Godot math types, and the test gate before Implemented.
- **2611111204-scenario-runner** - Adds JSON scenarios that drive the real game (setup, input,
  screenshots, expectations), `Simulation.Debug`, and headless integration tests, one per scenario.
- **2611111216-live-control** - Adds a loopback HTTP control channel that drives a running game with the
  scenario commands, plus `pause`, `resume`, and frame-exact `step`.
- **2611111234-block-placement-on-player** - Blocks placing a building with the player inside its
  footprint, and records when a change needs a changeset.
- **2611111238-scenario-schema-checks** - Fixes the scenario schema's duplicate `step` definition and
  adds tests that check the schema and validate every scenario against it.
- **2611111426-biome-terrain-model** - Adds eight terrain types with rules in a `TerrainDef` table, eight
  biomes per map cell, mountain and river features (rivers with stored flow and derived shape and
  channel), and a test map repainted to show every biome.
- **2611111615-mountain-models** - Replaces the mountain cone with six required generated models
  (stone and snow families of three shapes, chosen by the ground beneath), each a standalone peak
  inside its map cell with flat edges.
- **2611111733-initial-world-assets** - Replaces every remaining placeholder with generated models (ground tiles,
  transition pieces, river pieces, buildings, and model-based build ghosts), makes all models
  required, and starts the art-style blueprint.
- **2611111844-raw-resources** - Adds the eight raw resources the first ship needs (six deposits, two
  terrain-sourced) with a definitions table, biome deposits, a multi-deposit Mine, the Oil Well,
  placeholder Smelter and Refinery recipes, and generated deposit models.
- **2611112100-procedural-world** - Runs the game on a generated world: 64 x 64 map-cell chunks made on demand from
  a seed and the starter planet (climate-driven biome regions, terrain patches, mountain ranges,
  rivers, deposits, and a spawn with an exit), drawn in 16 x 16 render tiles, with HUD
  diagnostics; the test map stays as a bounded world for tests.
- **2611112121-field-batching-and-perf-hud** - Batches resource field models into one multimesh per model per render tile,
  and adds frame-budget performance numbers to the HUD (F3), snapshots, and scenario reports, with
  the `perf-walk` benchmark and `--uncapped` for measurement runs.
- **2611112139-camera-zoom-per-pixel** - Makes the camera zoom world units per 720 pixels of window height, so resizing
  the window shows more or less map at the same scale, and backs the camera off as the view grows
  so tall windows no longer clip the ground.
- **2611112146-generated-trees** - Replaces the CC0 trees with generated tree families by biome (conifers in
  Forest, broadleaf in Grassland, swamp trees in Swamp), so every world model is generated.
- **2611121827-building-costs-and-gather-rates** - Gathering takes one unit at a time over a gather time per
  deposit, base extractors work at 0.75x hand speed, processors at half an extractor's pace, and
  buildings cost resources and unlock once their materials have been held.
- **2611122002-ui-style-and-build-menu** - Starts the UI style blueprint (tokens, theme, UI scale, modal and side-panel
  overlays) and replaces the HUD's build line with a build menu on B (discovered buildings in
  color or gray, undiscovered silhouettes, cost tooltips) and a placement tooltip.
- **2611122022-building-detail-overlay** - Clicking a placed building opens a detail side panel: a turning picture, status
  rows (power, state, fields in range, what it works on, recipe, progress), turn off or on, and
  destroy (asks once) for half the cost back; the sim gains switching off, status, and destroying.
- **2611122105-resource-icons** - Adds a generated item model per resource (`item_gen.py`) and renders each once at
  startup into a resource icon through a shared picture stage.
- **2611122116-hud-overlays-and-inventory** - Replaces the text HUD with a top bar (raw resources as icons, launch
  progress), a hint overlay, an F3 debug overlay (off by default), and an I inventory panel, and
  names the kinds of UI modal, panel, and overlay.
- **2611122136-field-detail-panel** - Clicking a resource field opens a field detail panel: the resource's name, a
  picture of a full field drawn once at startup (per tree family for Wood), Remaining, and Worked
  by.
- **2611141051-fog-of-war** - Hides the world until the player sees it (reveal once, 24 units of
  sight): unexplored cells are soft-edged darkness, their contents are not drawn or pickable, and
  buildings need explored ground.
- **2611141241-free-camera** - Right drag or Ctrl + left drag pans the camera without moving the
  character, within the explored area; moving or Space brings it back (sliding when the character
  is on screen, jumping when not). UI buttons no longer take keyboard focus, and maps without fog
  no longer draw a dark rim at their edge.
- **2611141406-mobile-renderer** - Switches to the Mobile renderer on Direct3D 12 (about 3 times
  faster fullscreen on the laptop's integrated GPU), keeping the look with no ambient light and
  hard shadows; the debug line's frame figure becomes the larger of CPU and GPU time.
- **2611141757-resource-tree** - Plans the resource tree (raw to first ship, with a Mermaid
  chart) and the economy around it: Stored and Capacity supply, fuel and input pickers, storage
  limits, brownout, the HQ hub network, Depot trucks, motherlodes, and renewable sources; a
  planning changeset that updates game-plan.md and orders the follow-on changesets.
- **2611141930-resource-catalog** - Adds every resource in the catalog (63, by tier) with item models
  and icons, discovery (a deposit when first revealed on the map, anything when first held), and an
  inventory grouped by tier with undiscovered resources darkened; startup pictures draw in batches.
- **2611142016-storage-limits** - Adds storage limits: a per-type limit for raw materials, fluids, and
  secure resources and a shared Cargo pool for made goods; the HQ placed by every world, and the
  Silo, Stockyard, Tank Farm, Warehouse, and Vault; gathering and production stop at the limit
  ("Storage full"); top bar pins with amount over limit.
- **2611142047-hq-network** - Adds the HQ network: the HQ, Small Hubs, and Relays link and cover
  buildings, which are online or offline; collectors fill local buffers the player collects by
  hand (E), online processors use storage, offline ones run from buffers loaded by hand; storage
  counts only online; the network overlay (N), a selected hub's coverage, and offline markers.
- **2611142117-power** - Adds power on the HQ network: online generators supply, online powered
  buildings draw, a brownout slows consumers by twice the overload and past 25% over a blackout
  stops them; fuel slots with burn times and a Best fuel picker (the Smelter now burns fuel); the
  Water Wheel, Burner Generator, Lumber Mill, and Drill Rig; the Refinery draws power.
- **2611142141-terrain-capacity** - Makes Power, Water, and Sand one Capacity model on the HQ network:
  the Water Pump and Pumping Station beside water, the Sand Collector and Sand Dredge on Sand; the
  Glassworks makes Glass from fuel and 2 Sand; the Refinery draws 2 Water; Sand and Water readouts
  on the top bar, inventory, panel, and placement tooltip.
- **2611142204-depot-trucks** - Adds the Depot and its trucks: an online Depot comes with one truck and
  buys up to four; trucks dispatch themselves to the fullest collector buffer (10 or more), load one
  resource, drive it to the HQ, unload into storage, and park; A* paths in the sim over walkable
  cells; truck models with their cargo, the Depot panel, and a collector's Truck row.
- **2611142231-field-rebalance** - Makes fields fewer and larger (four times the amount, a third the
  density, the Forest half); a starter set of two Wood and one Stone in sight of the spawn; fields
  and field models for Bauxite, Quartz, Limestone, Sulfur, Titanium Ore, Rare Earths, Uranium Ore,
  and Crystals, worked by the Mine and Drill Rig.
- **2611150937-renewables** - Adds the renewable bypasses: the Forester (a tree plot that regrows its
  own Wood field), the Quarry (endless Stone or Limestone beside a mountain), the Charcoal Kiln, the
  Rock Crusher (Sand from Stone), and the Deep Well and Deep Mine over worked-out cells; depleted
  fields leave worked-out markers; rare 8 x 8 motherlodes, endless, each worked by one centered Deep
  Mine or Deep Well yielding one chosen resource at its share's rate.
- **2611151006-production-refining** - Adds tier-1 refining: processors with several recipes (a Recipe
  picker) and Coal-or-Charcoal inputs (an Auto picker); the Smelter's Copper, the Refinery's
  Kerosene, and the Steel Mill, Electrolyzer, Fuel Plant, Chemical Plant, Aluminum Smelter, and
  Electric Furnace with their models; Rocket Fuel from Kerosene and Hydrogen; the launch adds 200
  Liquid Oxygen.
- **2611151033-first-ship-parts** - Adds the first ship's parts: the Fabricator, Electronics Works,
  and Tile Kiln (tier 2), the Assembly Plant (tier 3), and the Shipyard (tier 4) with 13 recipes; the
  launch needs 4 Hull Sections, an Engine, a Control Module, 500 Rocket Fuel, and 200 Liquid Oxygen
  and an online Shipyard; display stands show what a building makes, and the ship grows on the
  Shipyard's pad as its parts arrive.
- **2611151049-later-tiers** - Gives every catalog item a maker: Sulfuric Acid, Magnet, Electric
  Motor, Armor Plate, Insulated Cable, Battery, Computer, Heat Shield, Life Support Unit, and Sensor
  Array as new recipes; the Sawmill, Cement Kiln, Concrete Mixer, Brine Well (Lithium on Desert
  Sand), Semiconductor Fab, Air Separator, and Enrichment Plant with their models; the new
  buildings cost Lumber, Concrete, and parts.
- **2611151108-power-consumers** - Adds a ten-minute day and night (the light warming at dawn and
  dusk, a dim moonlight at night, its angle fixed), the Solar Array (Power by daylight), the Battery Bank (stored Power that
  charges from a surplus and covers a shortage), and the Fission Reactor (Fuel Rods for 400 Power,
  cooled by Water); fuels by building; the top bar's clock, power bolt, and battery readout.
- **2611151236-research** - Adds global research: one project at a time, progress in game time that
  is never lost, one-time fees, prerequisites, and research speed from Research Labs (each less than
  the last, down to a quarter); Material Transfer (Wood, Stone, Iron Ore, Copper Ore, Coal) and
  Advanced Material Transfer (every other raw resource) drain online collectors into storage; the
  research tree (T) and the Research Lab.
- **2611151313-shutdown-crash** - Fixes the intermittent crash on quit (C# wrappers of injected input
  events finalized while Godot freed them): injected events are disposed once delivered, and the
  game root finishes .NET's finalizers on exit; adds the scenario stress script with crash dumps,
  shutdown breadcrumbs, and a forced-race knob.
- **2611151337-scenario-camera** - Fixes the `trucks` click flake: scenario runs start from seed 1,
  `initMap` and `teleportPlayer` jump the camera onto the player, and `click` fails when the aim is
  outside the window instead of clicking there.
- **2611151401-roads-and-bridges** - Adds roads (2 x 2 gravel tiles on walkable land, 1.5x speed for
  trucks and the player, laid as an L by drag) and bridges (straight spans over ShallowWater or across
  a straight river), with costs, half refunds, buildings kept off them, truck paths using them, the
  build menu's Infrastructure cells, and the joining road and bridge pieces.
- **2611151428-loading-and-menu** - Adds a loading screen (the town splash image, "Loading", and a
  progress bar while every model loads and the pictures draw, once per run) and a main menu over the
  live town with a blurred panel (New Game, Quit); an editable town scene and `--render-splash`; games
  created on New Game; scenarios start at the menu with a `newGame` step.
- **2611151454-save-and-load** - Saves and loads a game: the sim's whole state as versioned gzip
  JSON that continues exactly, named saves and two rotating autosaves with thumbnails in the
  player's data folder, an in-game menu on Escape (Resume, Save Game, Load Game, Main Menu, Quit)
  that pauses the game and asks before throwing away unsaved play, and Continue and Load Game on
  the main menu; `saveGame` and `loadGame` scenario commands.
- **2611151521-telaelus-rename** - Names the game Telaelus: the window title, main menu, C#
  namespaces and assemblies, project folders (`src/Telaelus*`), solution (`Telaelus.slnx`), and
  docs, plus a root README that introduces the game, its name and pronunciation, and how it is built.
- **2611151728-ci-builds** - Exports Windows (x64, arm64) and macOS (universal) builds with one
  script, `ci/export.py`, that sets up Godot and runs the same locally and on GitHub; a GitHub
  Actions workflow that tests every push and pull request and uploads the builds as artifacts;
  `act` support for running the workflow in Docker; Godot pointed at the repo's solution.
- **2611161735-export-on-tags** - Runs the workflow's export job only for `v*` tags and manual
  runs; pushes to `main` and pull requests only test.
- **2611161741-etc2-astc-import** - Turns on ETC2/ASTC texture import explicitly so the macOS export
  works on GitHub's x64 runner (Godot's default is on only for ARM64 editors).
- **2611161830-ci-cleanup** - Clears the C# build warnings (formatting, a null recipe list, an
  unused `SaveDialog.SetName`, and `end_of_line = lf` for C#), moves the workflow's actions to their
  Node.js 24 versions, and uploads each build's zip as is (`archive: false`), skipped under `act`.
- **2611161851-demo-save** - Adds a demo save shipped with the game and loaded from the main menu's
  Demo: a working mining town (`DemoTown`, built in code and run 5 game minutes, balanced so its
  trucks keep running) written with its thumbnail by `--write-demo-save`; the `loadDemo` command
  and the `demo` scenario.
- **2611161940-click-to-move** - The character walks where the player right-clicks (or Ctrl +
  left-clicks), in place of WASD and the arrows; the same press dragged still pans. `WalkTo` paths
  over explored cells round what is in the way (to the nearest reachable cell when the target is
  blocked, on into the fog as it clears), and a ring marks the destination. The road and bridge
  tools remove with Shift alone.
- **2611162030-truck-balance** - Trucks drive at 3 (from 8) and load and unload at 0.25 s a unit, so
  one keeps up with about three collectors 40 units from the HQ (from eight); they load only what
  storage has room for once other trucks' loads are counted, and unload everything (past the limit
  if room was taken on the way), so a truck never waits at the HQ. A Depot sells trucks for half a
  bought one's cost back. The demo save is rewritten.
- **2611162105-top-bar-cleanup** - The ship bill and launch leave the top bar for a Ship launch
  section in the Shipyard's panel with a Launch ship button (no L key); Water and Sand move beside
  Power as capacity readouts, and all three show only once the network has any; Sand and Water can
  no longer be pinned. Pins show their amount alone (red when full, dim with no storage, the limit
  in the tooltip), and the bar's entries sit twice as far apart.
- **2611162133-low-poly-character** - The player character is a generated low-poly colonist in an
  orange work suit: rigid parts on joints, with looping idle and run clips, replacing the textured
  CC0 import. The asset factory's exporter writes animated models.
- **2611191008-notifications** - Toast notifications on the right below the top bar: brief ones (5 s)
  for a building unlocked and a resource first discovered, lasting ones (15 s, an X and a
  countdown bar) for research complete, a blackout, and a ship launched. Bursts merge, hover holds
  a toast, and a new world or load notifies nothing. The sim raises `Happened` events.
- **2611191051-trainer** - An optional trainer teaches the controls and the opening in 13 steps on a
  step card above the notifications (walk, pan, zoom, recenter, gather, the inventory, choose,
  turn, and place a Lumber Camp, its panel, collect from it, the network, research and the game
  menu), each done by doing it, with a pulsing ring on the place it means. The first New Game asks;
  the game menu's Trainer starts it again; a save keeps the step.
- **2611191129-collectors-need-network** - Collectors work only online: a Mine, Lumber Camp, or Oil
  Well off the network idles "Offline: outside the network", going offline drops the unit in
  hand, and trucks serve only online collectors (hand collection still works). The HQ reaches
  further (coverage 19, link 22) and so does the Small Hub (9, 14); placing off the network warns
  "Offline: will not work".
- **2611191223-pin-and-truck-fixes** - Bug fixes: the top bar starts with no pins, a new game pins what
  it discovered and each later discovery pins itself, up to 8; trucks drive round their own Depot's
  shed instead of through it (only the apron is open to them).
- **2611191242-hq-unloading-pad** - Trucks unload on the HQ's landing pad: one at a time, backing on
  with the bed to the entrance and driving off nose first, the others waiting in a line in front of
  it. Unloading beside the HQ remains only when the pad's front cannot be reached.
- **2611191244-building-descriptions** - Every buildable building has a one-line description of what
  it makes or gives and what it needs, shown first in the build menu's tooltip (hidden for an
  undiscovered building).
- **2611191433-toasts-under-modals** - While a modal is open the notification stack (the trainer's
  card too) fades out and its timers hold, then fades back in when it closes, so no toast shows half
  covered beside the build menu or runs out unread behind it.
- **2611191454-building-table** - The buildings blueprint gains an "At a glance" table of every
  building's cost, draws, supplies, fuel, and recipes; `BuildingTableTests` rebuilds it from the
  code and fails when the blueprint's copy differs.
- **2611191751-crafting-queue** - Processors craft from a queue of up to four orders set in the
  building panel (recipe, quantity, Craft, and a removable row per order) and idle when it is
  empty, still drawing their capacity; the Electrolyzer, Brine Well, and Air Separator run without
  one.
- **2611241218-trucks-explored-paths** - Trucks path only through explored map cells, like the player;
  a collector reachable only through fog is unreachable until a map cell is newly explored.
- **2611241302-network-only-processing** - Every building works only while online: hand loading goes,
  with the input buffer and fuel slot; offline processors hold their cycle; the panel's Buffer and
  Burning rows lose their empty parts.
- **2611241306-destroy-refund-tooltip** - The Destroy button reads "Destroy" with its refund in a hover
  tooltip, and side panels hold their width whatever their content.
- **2611241311-collect-all-by-hand** - Holding E at a building collects its whole output buffer, every
  type, in one 0.5 s hold, as far as storage has room.
- **2611241315-recipe-requirements-line** - A dim line under a processor's Recipe picker spells out
  the chosen recipe, with inputs storage is short of in the danger color.
- **2611241331-salt-flats** - Deserts gain salt flats, a new terrain placed about one per 400 desert
  map cells, and the Brine Well stands only on them.
- **2611241358-hub-ranges** - The HQ's reach doubles, a Small Hub covers 11 and links 22 so two at full
  range leave no gap, and a Relay links 90 for 5 Wood, 10 Stone, 5 Iron.
- **2611241405-advanced-transfer-exclusions** - Advanced Material Transfer no longer carries Titanium
  Ore, Rare Earths, Uranium Ore, or Crystals; those come by hand or truck.
- **2611241419-power-provider-tuning** - The Water Wheel supplies 5 Power and the Burner Generator 35 at
  4 x 4; an old save's generator grows around its center or is refunded.
- **2611241427-fuel-speed** - Buildings that make things work 15% faster on Charcoal and 30% faster on
  Coal than on Wood; generators supply the same on any fuel.
- **2611241432-flat-network-overlay** - Network coverage draws as one even tint however many hubs
  overlap, online over offline, with the placement ghost on top.
- **2611241441-hold-to-repeat-steppers** - Up/down buttons step on press and repeat 15 a second after a
  0.5 s hold; the crafting quantity uses them and loses its Shift step.
- **2611242051-hold-mode** - A queueing processor can hold its output's stock at a target instead of
  running orders, chosen from a Mode picker in its panel.
- **2611260835-model-folders** - Models are named by their folder with no kind prefix (`items/iron_ore`,
  `icons/moon`), and the asset factory keeps its sources and previews in the same folders.
- **2611261041-ui-patterns-and-detail-panel** - UI patterns for the whole game (status strip, segmented
  picker, icon toggle, buttons sized to their labels, section headings), and the building detail
  panel rebuilt with them.
- **2611261421-tier-model** - Buildings, items, and research share four tiers: tier 1 buildable from
  the start, tiers 2 to 4 unlocked by the Steel Works, Electronics, and Computers research, in
  place of unlocking a building by holding its cost.
- **2611261445-tier-pickers** - The build menu and research tree show one tier at a time under a
  segmented tier picker (locked tiers disabled, completed research tiers checked), and the
  inventory under a new arrow picker, with undiscovered resources named and grayed.
- **2611261642-save-version** - Saves carry a save version (1); older saves, including every save
  from before this change, are listed as "Saved by an older version", and the load screen offers to
  delete them.
- **2611261650-research-tree-sections** - The research tree is one screen again, a section per tier
  side by side (headed with the research that unlocks a locked tier, checked once complete), with
  prerequisite lines across sections, in place of its tier picker.
- **2611261712-level-models** - 4 x 4 models for every level of the seven leveled building families
  (`<family>_<level>`), refits scaled up a little and new upgrades, with a levels overview; not
  loaded yet.
- **2611261944-leveled-buildings** - Seven building families (Mine, Lumber Camp, Water Pump, Sand Collector, Oil
  Well, Smelter, Kiln) merged into leveled types at 4 x 4, each level above 1 unlocked by its own
  research and built directly or upgraded in place; deep levels work the cells around them; the
  Air Separator and Aluminum Smelter dropped; save version 2.
- **2611262034-process-speed-research** - Eight speed research projects (Better Mining, Logging, Smelting, and Drilling,
  two steps each, +25% then +50%) and speed as parts added to a 100% level 1 base, scaled by any
  shortage, shown in the detail panel's Speed entry.
- **2611262051-git-tag-versioning** - The version comes from the latest `v*` git tag: MinVer
  stamps every C# project, the game reads it for saves and a main menu label, and the export
  stamps it into the Godot project and presets, then restores them.
- **2611262116-tag-releases** - A `v*` tag push publishes the tag's GitHub Release with the three build
  zips attached and generated notes, a prerelease for a prerelease tag.
- **2611262141-readme-showcase** - A `showcase` scenario builds a busy, fully working town of 55
  buildings of 36 types, and its screenshot heads the README's "The game" section.
- **2611271909-world-survey-tool** - Adds `src/Telaelus.Survey`, a console tool that prints each
  chunk's biome mix and fields around a world's spawn (from a seed or a save), and with `--find`
  lists every field of a resource.
- **2611271940-minimap** - Adds a minimap in the bottom-right corner: the explored world around the
  camera, turned to match the screen, with fields in their resource colors; a click moves the
  camera there, M hides it, and the wheel over it changes its scale.
- **2612011941-bill-of-materials** - Adds `src/Telaelus.Bots` with a `bom` command that works out
  from the definitions what a goal (default: launching a ship) costs in buildings, research,
  items, and raw resources, with input preferences (`--prefer Charcoal`) and a time floor.
- **2612041957-balance-bots** - Adds a `run` command that plays generated worlds headless with a
  planner bot, many at once, and reports milestones, lost time, and outcomes per run with a
  summary; also an `explored` command, a few sim speedups, and two truck rules (nothing placed on
  a truck; a walled-in truck jumps to the HQ's pad or its bay).
- **2612042135-bot-run-performance** - Makes bot runs about three times faster (a full 24-world
  run in 316 s, from 949 s): a walk to a building, field, or feature heads for its near edge, the
  path search's estimate stops assuming roads where there are none, and the search does less work
  per cell.
- **2612042305-truck-unreachable-retry** - A truck that found no path to a collector searches for it again only once
  more ground is explored and 5 game seconds have passed, not on every newly explored map cell;
  a field running out now also lets it search again at once.
- **2612050827-walk-regions** - Tracks which walkable cells join up, so a walk into the fog or onto
  water heads straight for the nearest reachable cell and a truck search between cut-off ground
  returns at once instead of running to the search limit.
- **2612050830-long-trip-legs** - Finishes a search that runs out on a reachable trip by refining a
  route over coarse tiles a few tiles at a time, so trucks and walks reach the far side of a large
  explored map.
- **2612051222-storage-and-research-caches** - Keeps storage limits and research speed parts until what sets them changes,
  instead of recomputing them on every check, so the slowest worlds run about 1.6 times faster.
- **2612051337-bot-precheck** - Checks before a bot run whether the fields in the bot's reach hold
  enough of every raw resource the goal needs (switching inputs as the bot would), ending a run
  that cannot win at once as Unwinnable; adds `run --force` and a `check` command for tuning field
  frequency and amounts.
- **2612051458-traced-rivers** - Traces rivers downhill from upland sources, so they run for
  hundreds of map cells with no diagonal gaps, adds river measures to the survey tool, and teaches
  the planner bot to bridge water and rivers between it and what it needs.
- **2612051557-bot-bridge-judgement** - Lays a bridge only when the sim's path search finds no
  walk round over explored ground, or a long one, and only one toward each frontier, cutting the
  bridges a run builds from a median of 7 to 2.5.
- **2612051634-ui-polish** - Sorts the inventory by name, shows a Battery Bank's top rate, lets the
  build menu browse locked tiers, moves the Trainer to the main menu as Learn to Play, outlines
  completed research in green, gives road and bridge costs per tile, and draws the inventory's
  Pin toggle as a pin icon.
- **2612051800-planet-daylight** - Makes the hours of daylight a planet rule (`DayCycle` on
  `PlanetDef`) and gives the starter planet 14 hours of light: first light at 5:00, full sun
  6:30 to 17:30, dark at 19:00.
- **2612051826-buffer-rules** - Takes the output buffer off every processor (a full storage stops
  new cycles at once) and sends a collector's Material Transfer resources straight to storage;
  completing a transfer, or loading a save, empties those buffers into storage past the limits.
- **2612051855-pump-facing** - Makes the Water Pump family face water (its front, where the
  intake is, must reach it); the placement ghost turns itself to face water, and R steps only
  among the facings that work there.
- **2612061527-building-sizes** - Brings buildings to three standard sizes (6 x 6, 8 x 8, 10 x 10)
  and four custom ones (HQ 10 x 16, Shipyard 12 x 20, Small Hub and Relay 4 x 4), scaling the models
  to fit and growing work, network, and pad distances to match; older saves are refused.
- **2612061729-construction** - A placed building, or an upgrade, builds for 6 to 16 s by size
  before it works, showing scaffolding (wood and stone buildings) or a steel frame and swinging
  crane (anything with metal) made of 2-cell pieces; under construction its panel shows only its
  progress and Cancel, a full refund that puts an upgrade back.
- [2612061807-moving-sun](completed/2612061807-moving-sun.md): the sun crosses the sky through the day and shadows are softened.
- [2612071348-sand-as-a-resource](completed/2612071348-sand-as-a-resource.md): Sand becomes a stored deposit from desert Sand fields and a Sand Pit; the Glassworks, Concrete Mixer, and Rock Crusher use it in recipes, and the Sand Collector gathers it from desert ground after Sand Collection research.
- [2612082123-outposts](completed/2612082123-outposts.md): the network becomes a tree of anchors (the HQ and researched Outposts), each holding a few hubs, with Relays linking Outposts home; hubs level up to Medium and Large, the HQ and hubs cover more ground, and the bots reach far deposits by hand, Outposts, and Foresters.
- [2612082140-bot-run-snapshots](completed/2612082140-bot-run-snapshots.md): every bot run writes a snapshot every 15 game minutes (fields in reach, what is worked out, networks, capacity, fuel, storage, lifetime totals) to a JSON Lines file beside its report; the sim counts what it gathers, makes, and burns; `--timeline` goes.
- [2612091131-bot-network-reach](completed/2612091131-bot-network-reach.md): the bots place a Forester only where a Lumber Camp can reach its plot and build the camp at once, demolishing a Forester left with no room; with every hub slot taken they upgrade a hub toward the target, and research a Network Expansion only when its fee is in reach, else go for Outposts; an Outpost whose buildings are all gone comes down with its Relays.
- [2612091346-tier-1-rock-crusher](completed/2612091346-tier-1-rock-crusher.md): the Rock Crusher moves to tier 1 (30 Iron, 20 Stone, 20 Lumber) and turns 4 Stone into 1 Sand every 30 s, 20 s after Better Crushing research; the bots crush Sand only until a Sand field is in reach, then go back to Sand fields.
- [2612091447-bot-diagnostics](completed/2612091447-bot-diagnostics.md): each bot run writes a task log (what the player does, what for, and which pass chose it), snapshots every 5 minutes gain the plan, wants, the step's batch, the nearest field per deposit, and commands by building type and demolish reason; `compare` sets two batches side by side; reports time thinks, sim, and snapshots.
- [2612091716-committed-player-tasks](completed/2612091716-committed-player-tasks.md): the bots' player commits to a task (harvest, collect, explore, or wander when there is nothing to do) until its goal is met, something prevents it, it stops making progress, or an emergency takes over, instead of choosing again every second; failed ways are marked for 10 minutes, a harvest takes the field nearest the player, and the task log records why each task ended.
- [2612091733-map-command](completed/2612091733-map-command.md): the survey's `--map` draws a world around its spawn as a PNG (terrain, chunk lines, the spawn, and the fields of the deposits listed with `--fields`), `--radius 0` being the spawn chunk alone.
- [2612091746-save-replay](completed/2612091746-save-replay.md): every bot run writes its end state as a `.save` beside its report, and the survey's `--map --save` draws a save's fog, buildings, and player, with `--trail` for a bot run's path.
- [2612091809-relay-route-step](completed/2612091809-relay-route-step.md): when no Relay can step straight toward an Outpost, the next one goes on the land route at its farthest reached cell, not toward a point past it; seed 2's stranded oil is linked and the run reaches launch.
- [2612091901-think-cadence](completed/2612091901-think-cadence.md): an extractor search that found only an offline spot is remembered while the network reaches out, cutting think time by more than half; think time per pass in every report; `--think-seconds` measured 5 s and 15 s cadences as worse, so the cadence stays 1 s.
- [2612111510-server-gc](completed/2612111510-server-gc.md): the bot runner uses server garbage collection, so parallel runs stop sharing one heap; seeds 1 to 16 run 17% faster, with about twice the memory.
- [2612112129-spot-search-cost](completed/2612112129-spot-search-cost.md): the bot's placement search tests each candidate once and sorts only the rings it reaches; a spot found with no action left, and the network's own spots, are held for the next think; pumps search beside known water; every run reports its searches by building, purpose, and outcome. Think time fell about 5× over 72 runs, with game time unchanged.
- [2612112159-water-wheel-side-wheel](completed/2612112159-water-wheel-side-wheel.md): the Water Wheel is a mill house on the bank with a side wheel, placed facing river channel like a pump faces water; wheels from older saves that stood across a river are removed on load with their cost refunded; the bot searches beside seen rivers and remembers a reach-out for any search.
- [2612112224-power-provider-fallback](completed/2612112224-power-provider-fallback.md): the bot builds a Burner Generator when no Water Wheel can be placed instead of waiting on the river; an upgrade step waits for its upgrade price; three fuel-saving changes tried for the blackouts were all worse and left out.
- [2612112239-stall-per-resource](completed/2612112239-stall-per-resource.md): a bot run is Stalled only when no wanted resource sets a new high of its own, so one input rising slowly is progress while Wood falls.
- [2612112246-explorer-skips-lakes](completed/2612112246-explorer-skips-lakes.md): the explorer takes only frontier cells beside walkable explored ground, leaving fog seen across a lake; about an hour faster per run.
- [2612112258-compare-paired](completed/2612112258-compare-paired.md): `compare` reports the paired change with its standard error, a table by world over bot seeds, and the runs whose outcome changed; bot changes are judged on 3 bot seeds per world.
- [2612112318-think-when-idle](completed/2612112318-think-when-idle.md): the bot thinks every 5 s and as soon as the player's walk ends; plays as well as 1 s for 27% less think time. The chain of walk targets was not built.
- [2612121306-bot-deep-sites](completed/2612121306-bot-deep-sites.md): the bot builds a Deep Mine or Deep Well beside a motherlode or worked-out cell when it must or when it pays, picks a motherlode's most needed yield at most once an hour, and the pre-check counts that supply as unlimited.
- [2612121338-bot-back-to-coal](completed/2612121338-bot-back-to-coal.md): a fallback from a deposit (Coal to Charcoal) is undone once a field of it is in reach, and the dropped option's makers rest once the deposit keeps up; blackout 61.5 h to 49.2 h, paired change -0.22 h per run.
- [2612121429-bot-reach-wood](completed/2612121429-bot-reach-wood.md): while saving Wood the bot seeks a Lumber Camp every think, not only once every consumer is off; blackout 49.2 h to 38.7 h with no measurable change in speed, single runs swinging more (18-2 +4.9 h, 18-1 -3.8 h).
- [2612121550-bot-pumps-across-the-network](completed/2612121550-bot-pumps-across-the-network.md): a Water Pump also looks beside shores an Outpost or hub already covers, and with no spot left the bot upgrades a pump; all 8 world 48 runs reach launch (5 stalled), in 7.7 to 9.0 h, with no measurable change elsewhere.
- [2612121627-bot-store-what-is-wanted](completed/2612121627-bot-store-what-is-wanted.md): the Storage need also counts what is wanted of a standing recipe's input, so Crude Oil gets a Tank Farm; 27-7 reaches launch in 10.5 h (stalled), and the 72-run batch plays exactly as before.
- [2612121755-bot-switch-back-without-headroom](completed/2612121755-bot-switch-back-without-headroom.md): a needed building switched off for capacity comes back when its draw fits what is free, without the headroom; 26-2 reaches launch in 15.7 h (stalled), and the 72 runs are neutral.
- [2612121756-bot-repick-fields-on-time](completed/2612121756-bot-repick-fields-on-time.md): a kept field beyond the network is chosen again 30 s after it was chosen, not on whole-second multiples of 30 a drifting clock can miss; 40-3 reaches launch in 12.9 h (stalled), the 72 runs are neutral, and all 384 big-run runs reach.
- [2612121825-charcoal-kiln-two-wood-to-three](completed/2612121825-charcoal-kiln-two-wood-to-three.md): the Charcoal Kiln turns 2 Wood into 3 Charcoal (was 3 to 1), cycle still 15 s; all 384 big-run runs reach, 0.52 h faster per run, total blackout 204.1 h to 63.7 h.
- [2612121927-balance-extractors-wheel-roads](completed/2612121927-balance-extractors-wheel-roads.md): every Mine and Lumber Camp level takes twice the gather time per unit, the Water Wheel supplies 10 Power, a road tile costs 2 Stone (3 on soft ground), and Water no longer waits on a pump level whose research needs the building it is for; all 384 big-run runs reach, +0.93 h per run.
- [2612122135-balance-power-water-draws](completed/2612122135-balance-power-water-draws.md): most Power draws cut (the Electric Smelter 60 to 30, the Electrolyzer 50 to 25), the Solar Array at 50 and the Battery Bank at 9,000 so one carries the other through the night, Water moved toward siting (Fission Reactor 30, Enrichment Plant 10, Electrolyzer 6), and the bot working toward the next pump level when no pump fits; all 384 big-run runs reach, -0.47 h per run.
- [2612122204-flat-brownout-speed](completed/2612122204-flat-brownout-speed.md): a brownout runs at a flat 0.75 speed however far over supply, in place of 1 less twice the overload; neutral in the big run (+0.01 h per run, all 384 reach).
- [2612130928-transfer-tiers-2-and-3](completed/2612130928-transfer-tiers-2-and-3.md): Material Transfer moves to tier 2 (40 Steel, 20 Copper) and Advanced Material Transfer to tier 3 (60 Steel, 20 Plastic, 20 Aluminum), so tier 1 hauls every raw resource by hand or truck; 0.19 h per run faster in the big run, all 384 reach.
- [2612131100-smaller-fields](completed/2612131100-smaller-fields.md): deposit fields hold about a third of what they did (Wood 250 in Forest, 150 elsewhere; starters 350), so a base works through several fields of each common resource; +3.3 h per run in the big run, 380 of 384 reach, the four stalls bot "no spot for" failures.
- [2612131241-spare-wanted-fuel](completed/2612131241-spare-wanted-fuel.md): burners move off a wanted fuel deposit no extractor works (Coal for Steel) onto another fuel in stock, so hand-harvested Coal goes to Steel; the four "no spot for" stalls reach, 383 of 384 in the big run, +0.16 h per run.
- [2612131304-deep-no-spot-reach-flag](completed/2612131304-deep-no-spot-reach-flag.md): a deep site with no spot is set aside unless its own search reaches out, not another build's earlier in the think; ends the Deep Well stall in world 32, 384 of 384 in the big run.
- [2612131554-natural-spawn-biome](completed/2612131554-natural-spawn-biome.md): the HQ stands on its spawn region's own biome (any but Ocean and Swamp), with no Grassland safe zone; the bot pumps from far shores through an Outpost and falls back to Charcoal when Coal stays beyond the network; 384 of 384 in the big run, median 13.2 h to 12.8 h.
- [2612141042-collector-and-hub-reach](completed/2612141042-collector-and-hub-reach.md): extractor work radii double, with Extended Reach I and II widening them 25% and 50%; the HQ takes hubs to 180 and an Outpost to 150; 384 of 384 in the big run, median 12.8 h to 11.5 h.
- [2612141256-split-extractor-work](completed/2612141256-split-extractor-work.md): an extractor works one field of every type in reach, sharing its speed among the types with room, and buffers each resource to its own limit; the bot researches a Network Expansion only once its tier is unlocked; 384 of 384 in the big run, median 11.5 h to 11.7 h.
- [2612141340-truck-dispatch-allocations](completed/2612141340-truck-dispatch-allocations.md): truck dispatch and the extractor step stop allocating every tick, with play unchanged; a 48-world batch takes 137 s against 161 s before the reach and split changes.
- [2612141509-roads-as-cells](completed/2612141509-roads-as-cells.md): roads become paved cells painted by a 2 x 2 brush on any cell, so a road fits any 2-cell gap and strokes cross, merge, and mend misaligned joins; each cell is drawn from four quarter pieces by its neighbors.
- [2612191530-godot-from-path-and-auto-import](completed/2612191530-godot-from-path-and-auto-import.md): Godot runs as `godot` and `godot_console` from PATH unless `tools.json` overrides it, and the integration tests and the stress script import the project before their first run, so assets changed by a pull are converted first.
- [2612191610-xunit-v3-and-package-updates](completed/2612191610-xunit-v3-and-package-updates.md): the test projects move to xunit.v3 4.0.4 on the Microsoft Testing Platform with tests in a class running in parallel (sim 15 s to 5.5 s, bots 102 s to 57 s, integration 66 s to 20 s), and MinVer 8.0.0, JsonSchema.Net 9.7.3, and CI on SDK 10.
- [2612191658-sim-namespaces-by-domain](completed/2612191658-sim-namespaces-by-domain.md): the sim's files move into folders, one namespace each (`Resources`, `Saves`, `Planets` with `Buildings`, `Surface`, `Generation`, `Research`), with namespace-matches-folder enforced by IDE0130 and a `SeamTests` check that shared code never names planets; no behavior or save change.
- [2612191718-walk-graph](completed/2612191718-walk-graph.md): the path search, walk regions, and long-trip tiles leave `Simulation` for `WalkGraph`, `WalkRegions`, and `PathTiles` in `Planets/Paths`, reading the planet only through `IWalkGround`; one `Find` call per search, goal pieces worked out only when legs need them; bot runs play exactly as before.
- [2612191753-phase-2-direction](completed/2612191753-phase-2-direction.md): phase 2 (space) is set: flown in full 3D (flight or hybrid by prototype), solar systems and jumps, hazards then AI hostiles, several planets with outpost kits, ships and parts launched, unvisited planets paused with a capped catch-up off the clock, multiplayer after phase 2, and Box3D proposed for space physics pending a throwaway flight prototype; game-plan.md only.
- [2612191831-space-flight-decisions](completed/2612191831-space-flight-decisions.md): the flight prototype's results: flight only (no hybrid), a cockpit view with an outside view for landing and docking, flight assist always on with a throttle for forward speed, Box3D's double-precision build with one world per solar system and serialized world creation, .NET 10 on Godot 4.7.2, and Intel Macs an accepted gap; game-plan.md only.
- [2612191836-dotnet-10](completed/2612191836-dotnet-10.md): every project targets net10.0 (C# 14) on Godot 4.7.2; two pattern variables named `field` renamed, CI installs the 10.0 SDK only, and the docs that named .NET 8 updated. Bot runs play exactly as before.
- [2612191952-first-flight](completed/2612191952-first-flight.md): launching flies the ship. A `Session` owns the home planet and a Box3D star system (a 200 km planet, an asteroid field 30 km out) and steps the one the player is in; the Scout flies with assist from a cockpit or an outside view, lands within 10 km of the surface beside its Shipyard, and relaunches for its fuel. Saves hold the session; New Game asks to start on the planet or in space (temporary); macOS exports Apple Silicon only.
- [2612192048-part-b-roadmap](completed/2612192048-part-b-roadmap.md): Part B's milestones after First flight, in order: away time (catch-up on landing), a generated system (cruise drive, cargo hold, outpost kits, landing without flying down), the station and cargo launches, fuel and hull, and neutral patrols with weapons; then jumps and new ship types. Each open question names the milestone that settles it. Game plan only.
- [2612200920-away-time](completed/2612200920-away-time.md): The planet catches up on landing for the time the player was away, up to 3 game days, on a background task behind a "Landing" screen; a "While you were away" summary lists the stock that rose and fell and what happened. Saves keep the session's ticks; the start choice stays.
- [2612201018-generated-system](completed/2612201018-generated-system.md): The starter system is generated from the seed: Home plus 0 to 5 planets of five kinds (three landable) and 1 to 3 more asteroid fields, with points of interest and HUD markers. A cruise drive (C) flies a fixed heading, locks a marker within 3°, and crosses the system in 2 to 3 minutes, with speed streaks and a blue shift. Strafing down moves to Ctrl.
- [2612201120-outposts](completed/2612201120-outposts.md): Every landable planet can be landed on. The first landing unpacks the outpost kit (a full HQ, a Landing Pad with the ship on it, and 50 Wood, 50 Stone, and 35 Iron); the ship lands on and launches from its pad. The session holds every planet landed on, each catching up on its own time away and researching on its own. A planet's kind sets its biome mix (Barren, Ice) and its size its day.
- [2612201254-qualcomm-d3d12-shadows](completed/2612201254-qualcomm-d3d12-shadows.md): on a Qualcomm GPU under Direct3D 12, whose driver draws the 8192 shadow map as a checkerboard, the shadow map is 4096 and shadows let a third of the sun through; `--shadows=reduced` or `full` overrides the check, and the debug line says which.
- [2612201343-planet-looks](completed/2612201343-planet-looks.md): planets in space are painted from three base maps per kind, colored by one of four palettes per kind nudged per planet, turned and leaned, with clouds, a glowing atmosphere, a soft terminator, close-up detail, and rings on about two in five gas giants; each planet's look is rolled from its own stream, so no system changed; `--render-planets` draws a look sheet.
- [2612201413-sun-size](completed/2612201413-sun-size.md): the star has a radius (1,500 km) and its disc is drawn at the angle that covers from the ship, with a soft halo, so the sun grows as the ship closes in.
- [2612201531-station](completed/2612201531-station.md): A tier 4 Cargo Launcher launches a Station Core (made at the Shipyard) to deploy its planet's station, one per planet, 8 km off the launch point with 100 Cargo of storage and 50 Power; then it loads a manifest of up to 50 Cargo and launches it there, by hand or on repeat, for 100 Rocket Fuel and 40 Liquid Oxygen. The ship docks at a station's berth (L, in range and slow) and sees its storage.
- [2612201638-hold-and-upgrades](completed/2612201638-hold-and-upgrades.md): The Scout gets a 25 Cargo hold, loaded and unloaded with a quantity picker wherever the ship stands on a planet and at a docked station. Docked, the ship is fitted with Cargo Racks (hold 50, then 75) and Thrusters (top speed x 1.25, then x 1.5) from the station's storage. A ship type states its top speed and its time to reach it; the cruise drive scales with the top speed, so the stock Scout cruises 50% slower and Thrusters 2 restore the old speed.
- [2612201658-clock-only-away-time](completed/2612201658-clock-only-away-time.md): `advanceSpaceTime` gains `clockOnly`, counting time as passed in space without stepping it (`Session.AdvanceClock`); `away-time` uses it and drops from about 68 s, past the 60 s test limit, to about 2 s.
- [2612201733-outpost-kit](completed/2612201733-outpost-kit.md): the outpost kit becomes the Outpost Kit, a 20 Cargo resource made at the Assembly Plant behind the Outpost Kits project (the first recipe unlock); landing on a planet with no base scouts it, the ship flying over any terrain at 12 u/s and seeing 36 units, L leaving with the fog kept, B deploying a kit as an HQ and Landing Pad placed together; "In space" starts with one kit.
- [2612201819-home-unclaimed](completed/2612201819-home-unclaimed.md): New Game "In space" leaves Home with no base; landing there scouts it like any unsettled planet, and the one Outpost Kit settles Home or another planet.
- [2612201852-fuel-and-hull](completed/2612201852-fuel-and-hull.md): The Scout burns Fuel (1 Rocket Fuel and 0.4 Liquid Oxygen) and loses hull in collisions; refuel and repair by hand where it stands or is docked; at 0 hull its cargo floats in a pod to recover and it is towed to the nearest station or base; the cockpit's screens are the gauges.
- [2612202034-ai-ships](completed/2612202034-ai-ships.md): Patrols of AI ships (one per field, 1 to 3 Patrol ships) fly loops round the asteroid fields by the player's flight model, on rails when far; a behavior tree, a pilot, and 3D fight geometry, with the dogfight behind an Armed gate; a rammed patrol flees; timing tools (an F3 line, `--ai-timing`, `ai-bench`, and a node budget); diagonal turns clamped for every ship.
- [2612202100-lasers](completed/2612202100-lasers.md): Forward lasers for the Scout and the Patrol (bolts at 2,000 m/s, 4 a second, 3 km, 3 hull a hit, no ammunition); AI gunners lead with a seeded 1.5° error; the armed Patrol fights a grudge and flees below 30% hull; a destroyed ship leaves salvage (Steel, Circuits, Fuel) in a pod that lasts 10 minutes and respawns 10 minutes later; bolts, flashes, debris, a hit marker, and the salvage countdown.
- [2612202124-ai-arena](completed/2612202124-ai-arena.md): Teams for every ship (grudges may name any ship, hostility for arenas), named AI settings, and `ai-arena` in the Bots program: seeded fights between teams with measures, baseline comparison, direction checks, and trail PNGs (a PNG library shared with the survey); `spawnFight` and team-colored markers in the game. Its first runs found AI against AI never ends a fight (a lufbery) and wingmates colliding.
- [2612202221-dogfight](completed/2612202221-dogfight.md): AI ships finish fights: a Turning state for a turning fight with no progress, broken by tightening at a slower turn speed or pulling out of the plane; a nose that holds a moving lead (the lead's turn fed forward, the target's acceleration in the lead, the aim error in the nose); snap shots and a 1.2 km gun range; break turns that reverse, a weave, wingmates kept apart and ships in the avoidance ray; a two-pass AI tick; per-ship personality; and the arena's ranges set and its waiting tests on.
- [2612210819-ride-along](completed/2612210819-ride-along.md): Ride along with an AI ship: the camera behind it (presentation only), Tab stepping through the ships in range and back to your own, the ride moving to the killer when the ridden ship is destroyed, and a ride panel with its situation and branch; `spawnFight`'s `ride`, `rideAlong`, `space.ride`, and the `ride-along` scenario.
- [2612210946-dogfight-tuning](completed/2612210946-dogfight-tuning.md): AI pilots turn at 40% of their rate (`turnEffort`), break hard at the full rate only under a gun in range (1.5 s, then 4 s cooldown), and extend near straight for 2 s after each 2 s break; F matches speed with the ship ahead; the arena's `chase` (a human-like pursuer) with on-the-tail measures and checks; a loaded fight flying on exactly; and the `match-speed` scenario.
- [2612211007-flight-input](completed/2612211007-flight-input.md): the mouse turns the ship by a virtual stick by default (a point that stays where it is left is a held turn, through a 1.6 curve, with a centering zone where it drifts home), or Direct as before, chosen in the `flight` settings; the stick cue round the reticle; the `flightStick` command, `space.stick` and `space.spin`, and the `flight-stick` scenario.
- [2612211128-target-practice](completed/2612211128-target-practice.md): a debug target practice Patrol (the `targetPractice` command: scaled hull box and model, flying a 10 s box at a share of its top speed, never fighting), keys 1 to 0 setting its speed, `ShipDef.ModelScale`, `space.practice`, and M switching the mouse mode in flight (saved).
- [2612211148-ship-scale](completed/2612211148-ship-scale.md): ships at half speed and sized to fight (the Scout 16 x 4.5 x 16 m, the Patrol 23 x 6 x 23 m, both rebuilt with wings to the hull's sides), running lights and an AI rim light, the berth and pad ship resized, the chase camera by ship length, and the AI's aim error 5° (arena results in bots.md, "As of Ship Scale").
- [2612211159-combat-hud](completed/2612211159-combat-hud.md): wingtip guns firing in turn and converging on the player's target (`GunTarget`, the ship F matches first), the HUD's lead marker, corner marks round AI ships with their text beside, points' markers fading near the reticle in a fight, the match line below the stick's ring, and the `combat-hud` scenario.
- [2612211417-guns-on-the-reticle](completed/2612211417-guns-on-the-reticle.md): the player's guns aim down the reticle's line of sight (`ShipIntent.AimFrom`, `AimAlong`, `GunAim`, a 10° swing), the reticle and hit marker as exactly centered crosses, and the `guns-on-the-reticle` scenario.
- [2612211500-chat-commands](completed/2612211500-chat-commands.md): a chat line (Enter or `/`) and log in the bottom-right corner (the minimap moved to the top right, notifications under it), with `/` admin commands run by the session (`ChatCommands`, the admin check, `AdminCommandsUsed` saved): `/give`, `/take`, `/fuel`, `/hull`, `/repair`, `/wreck`, `/tp`, `/face`, `/spawn`, `/wake`, `/kill`, `/ride`, `/build`, `/field`, `/research`, `/time`, `/reveal`, `/kit`, `/speed`, `/away`, `/help`; names with `_`, a completion list, the `chat` scenario command, and the new chat.md blueprint.
- [2612211540-options-screen](completed/2612211540-options-screen.md): an Options screen on the main menu and the game menu (Display, Graphics, Controls, Gameplay; applied at once and saved), with the display mode, window size, UI scale, render scale and upscaler, vsync, frame cap, shadows (Full, Reduced, Off), the flight and camera settings, autosave interval, pause in the background, the controls line, and the trainer question; the main menu cut to five centered buttons (Learn to Play in New Game's choice, the demo in the Load Game list); the `option` command, the snapshot's `options`, the `options` scenario, and the new options.md blueprint.
- [2612211613-key-cleanup](completed/2612211613-key-cleanup.md): four flight keys removed before the keys become actions: M (the mouse mode, now set in Options only), the strafe keys (A, D, Space, Ctrl; the AI still strafes), X (S takes the throttle to zero; `ShipIntent.ThrottleZero` gone), and the debug digits, replaced by the `/practice <speed %>` chat command; a shorter flight controls line.
- [2612211633-input-actions](completed/2612211633-input-actions.md): every key and mouse button the game acts on is a named action in Godot's input map, from one table in code (`InputActions`) with contexts (global, menus, planet, space, world) checked for shared bindings at launch; code reads actions, never keys; on-screen key names come from the action labels; the snapshot's `actions`, the `input` scenario, `InputSourceTests`, and the new input.md blueprint. The first step toward remapping and controller play.
- [2612211658-gamepad-pointer](completed/2612211658-gamepad-pointer.md): part 1 of Gamepad Play (`2612211710-gamepad-play`): the device in use (`InputDevice`), the controller's pointer (`GamepadPointer`: the right stick moves the real mouse pointer, A clicks and drags, the left stick scrolls in menus), B and Start as the menu action, labels by device, a Gamepad heading in Options (deadzone, pointer speed, flight sensitivity, invert, vibration), the `pad`, `padDown`, `padUp`, and `padStick` scenario commands, and the `gamepad-menus` scenario.
- [2612211703-gamepad-planet](completed/2612211703-gamepad-planet.md): part 2 of Gamepad Play: the left stick walks relative to the view (through the walk command, so pathing is the sim's); LT or RT held turns the stick to zoom or pan; X, Y, RB, LB, the d-pad, R3, and L3 on the planet's actions; dialogs take controller buttons, so B closes them; the trainer worded for the device in use; the `gamepad-planet` scenario.
- [2612211710-gamepad-play](completed/2612211710-gamepad-play.md): Gamepad Play, the plan for the whole game with a controller, stamped with its part 3: flight (the left stick throttle and roll, the right stick turning through the flight stick's curve with its own sensitivity and invert, RT fire, LT match speed, A cruise, X view, LB ride along), trigger presses counted once (`InputActions.Track`), rumble on hits, the ship destroyed, and the cruise drive engaging, the controller's controls line, and the `gamepad-flight` scenario.
- [2612251213-system-identity](completed/2612251213-system-identity.md): every solar system identified by the server seed and a 16-bit id (`SystemKey`), which always give the same planets, fields, patrols, and unique two-word name (`SystemNames`, reversible); one generator path with no home system or Home planet, drawn from our own random streams (`SystemRandom`); where a player starts as plain data (`StartPoint`, `StartRules.Default`, `Session.New`) on a Temperate planet, else a Barren one, and `Session.StartPlanet`; the survey tool's `--systems` and `--system`; save version 4.
- [2612251323-two-level-extractors](completed/2612251323-two-level-extractors.md): the Mine, Lumber Camp, Water Pump, Sand Collector, and Oil Well go from three levels to two, with the top levels (Deep Mine, Lumber Mill, Pumping Station, Sand Dredge, Deep Well) at Tier 2 and their research paid in Tier 2 goods; five research projects removed; `ProgressionTests` checks that no fee or cost can lock the game; save version 5, read before the rest of the file.
- [2612251500-winnable-ice](completed/2612251500-winnable-ice.md): every Ice world holds a Tar Pit, an endless motherlode of Crude Oil and a little Sulfur within reach of the start, so a new game may start on Ice; the bots build beside motherlodes, switch a standing Deep Well's yield, and take `--planet`; saves are version 6
- [2612251613-bot-route-corners](completed/2612251613-bot-route-corners.md): a bot's walking routes no longer pass between two map cells that touch only at a blocked corner (a river running diagonally), which had stalled every game on Ice World 15
- [2612251649-bot-wood-stall](completed/2612251649-bot-wood-stall.md): a bot's burners go back to any fuel once the one they were set to runs out, and its player cuts Wood by hand only while Wood is needed or low, which had stalled games with no forest in reach
- [2612261013-barren-without-grassland](completed/2612261013-barren-without-grassland.md): Barren worlds have no Grassland and little grass, dead trees in Volcanic and Barren's Highlands give a little Wood, no planet has a starter set, and Foresters stand on any buildable ground
- [2612261048-bot-make-room](completed/2612261048-bot-make-room.md): a bot that needs a switched-off building back switches off an idle machine to free Water or Power for it, and one that does not fit holds up none behind it, which had stalled Barren World 8
- [2612261230-system-sample-tolerance](completed/2612261230-system-sample-tolerance.md): the test that generated systems never move compares 50 systems with a recorded sample within a small tolerance, since an exact hash of their numbers differs between processors and operating systems and failed in the GitHub build

## Adding a changeset

Copy the template below to `docs/changesets/<slug>.md`. When it is implemented, stamp its prefix,
move it to `completed/`, and add a one-line entry above.

```markdown
# <Title>

- Status: Proposed | Accepted | Implemented
- Id: <YYMMDDHHMM-slug> (assigned when Implemented)
- Depends-on: <id(s), or none>

## Summary

One or two sentences: what this changeset does.

## Motivation

Why we are making this change.

## Design

How it works: usage, construction, features, and key values (sizes, rates, costs).

## Code changes

The C# and asset or scene changes required: files, types, methods, and behavior.

## Blueprint updates

Which blueprint(s) change and how, so each reflects the new present after this lands.

## Verification

How we confirm it works: build, headless run, and the in-game check.
```
