# Simulation Blueprint

## Overview

The simulation is the authoritative game state and logic. It is free of Godot nodes and input
devices, and advances on a fixed-timestep clock. In single-player it runs in-process; it is the
future authoritative "server". The presentation layer (see presentation.md) reads simulation state
and mirrors it onto nodes.

## Current state

### Project and dependencies

- The simulation is the `Telaelus.Sim` class library in `src/Telaelus.Sim` (laid out in folders,
  one namespace each; see "Code layout" below). It
  references the `GodotSharp` package, for Godot's math types (`Vector2`, `Vector3`, `Quaternion`,
  `Mathf`), whose version matches the Godot.NET.Sdk version of the game project, and
  `Box3D.LargeWorlds`, the physics engine of space (space.md), which needs `AllowUnsafeBlocks`.
- The game project (`src/Telaelus/Telaelus.csproj`) references `Telaelus.Sim`; `Telaelus.Sim` never references
  the game, so the compiler keeps the sim free of presentation code.
- The sim may use Godot math types only (`Vector2`, `Vector3`, `Quaternion`, `Mathf`), never engine objects.
  The unit test project checks this (see testing.md).

### Code layout

Each folder under `src/Telaelus.Sim/` is one namespace: `Telaelus.Sim` plus the folder path. Code
any context can use (resources, saves, the clock) is apart from code only a planet uses.

| Folder (namespace) | Holds |
|---|---|
| (root) `Telaelus.Sim` | `SimClock`, the fixed-step clock |
| `Resources` | Resource types and their rules: `ResourceType`, `ResourceDefs`, `ResourceAmount`, `ResourceStorage` |
| `Saves` | The save file: `SaveFormat`, `SaveFile`, `SaveHeader` |
| `Sessions` | Where a game starts, and the session that owns the planets and the system and steps the one the player is in: `StartPoint`, `StartRules`, `Session`, `Location`, `SessionEvent`, `SessionSaveData` (space.md) |
| `Sessions/Chat` | The chat's log and command runner: `ChatLog`, `ChatCommands`, `ChatCommand`, `ChatNames`, `IChatHost`, and the admin commands (chat.md) |
| `Space` | Which system (`SystemKey`, `SystemNames`, `StartSystems`) and one system's simulation: `StarSystem`, `SystemGenerator`, `SystemRandom`, `Ship`, `ShipDef`, `ShipIntent`, `Rock`, `SpacePos`, `SpacePhysics` (the only file that names Box3D), `SpaceSaveData`, and patrols: `Patrol`, `PatrolRoute`, `AiShip` (space.md) |
| `Space/Ai` | How AI ships think: the generic behavior tree (`BehaviorTree`, its nodes, `NodeStatus`), `PatrolTree`, `Blackboard`, `AiSenses`, `FightGeometry`, `AiPilot`, `AiStats` ("AI ships" in space.md) |
| `Planets` | One planet's simulation and its units: the `Simulation` partial class (all its `Simulation*.cs` files), `Player`, `PlayerIntent`, `Truck`, `SimEvent`, `SaveData` (one planet's saved state), `PlanetDef`, `DayCycle` |
| `Planets/Buildings` | Buildings, production, and the network's capacities: `Building`, `BuildingDefs`, `BuildingType`, `BuildingStatus`, `CapacityType` (and `Placement`), `CraftOrder`, `HoldOrder`, `Recipe`, `Recipes` |
| `Planets/Paths` | Paths over a planet's fine cells: `WalkGraph` (the search and long-trip legs), `WalkRegions`, `PathTiles`, `PathGoal`, `Cells`, and `IWalkGround` (what the graph asks of the planet) |
| `Planets/Surface` | The ground: `Chunk`, `TerrainType`, `TerrainDefs`, `BiomeType`, `BiomeDefs`, `MapFeature`, `RiverShape`, `Facing`, `ResourceField`, `MotherlodeDefs` |
| `Planets/Generation` | Making a planet's world: `WorldGenerator`, `Noise`, `WorldSettings`, `DemoTown` |
| `Planets/Research` | A planet's research tree: `ResearchDefs` (research is per planet) |

- A `Simulation` owns one `WalkGraph`, built over a private `IWalkGround` that answers from the
  planet's ground, and tells it when cells change. The graph never sees the `Simulation`.
- **Namespace matches folder.** `.editorconfig` sets IDE0130 to error for `src/Telaelus.Sim`, so a
  file whose namespace does not match its folder fails `dotnet build`.
- **Shared code never names planets.** The root folder and every top-level folder but `Planets`,
  `Saves`, and `Sessions` never refer to `Telaelus.Sim.Planets`; `SeamTests` checks it (see
  testing.md). Space code falls under the same check, and planet code never names `Space` or
  `Sessions`, so a planet sim and a space sim cannot depend on each other. Space code never names
  `Sessions` either: `Sessions` alone names both contexts.
- Sibling namespaces may use each other (a `Building` holds a `ResourceField`, and a field names
  the building working it). Code in a child namespace sees its parents' types without a `using`.
- Files that use the sim name the namespaces they use with `using` lines; no project has global
  usings for the sim.

### Debug surface and map changes

- `Simulation.Debug` (a `DebugTools` instance) holds setup operations the normal game never
  performs: `ResetToEmptyMap` (all Grassland grass with no features, no fields, buildings,
  stockpile, or launches, player at the map center; 24 map cells across, or up to 64 with `size`, which
  only the default round-trips through a save), `SetTerrain` (throws if the cell's feature
  cannot sit on the new terrain), `SetBiome`, `SetFeature` (a River needs a flow, other features
  take none; throws on terrain that cannot take a feature or on a field), `PlaceField` (amount
  optional, defaulting to the biome's; throws on a feature cell), `SetFieldAmount` (0 or less removes the field),
  `RemoveField`, `PlaceBuilding` (through the normal placement rules), `RemoveBuilding` (freeing
  its cells), `TeleportPlayer`, `SeedStockpile`, and `SetTimeOfDay` (0 up to 1; throws outside). Invalid requests throw
  `InvalidOperationException`. It is used by the unit tests, scenarios, and (later) the live
  control channel.
- The `MapChanged` event is raised by the debug operations that change terrain, biomes, features,
  or fields, so views
  built once at startup (the terrain) can rebuild.
- Field and building ids keep counting up across `ResetToEmptyMap`, so a view never mistakes a new
  field for an old one.

### Ownership and the loop

- `GameRoot` (presentation, one per game, created on New Game; presentation.md) owns a
  `Session` and a `SimClock`. The session owns the planets' `Simulation`s and the
  `StarSystem`, and `Session.Step` steps only the one the player is in; the rest stand
  still (space.md). Each rendered frame `GameRoot`
  reads input into intent, advances the clock, steps the session zero or more times, then syncs
  the views.
- `SimClock` runs a fixed tick of **30 Hz**. It accumulates real frame time and releases it in
  fixed `1/30 s` steps, clamping the backlog to 8 steps so a stall cannot trigger a runaway
  catch-up. Its `Speed` (1 normally; 0.25 to 8 by `/speed`, chat.md) multiplies the time each
  frame feeds it, so a faster game runs more fixed steps a frame, never longer ones, and the
  backlog cap grows with it.
- `Simulation.Step(dt)` runs in order: move the player, update the harvest target, harvest (if
  intended), advance the time of day, then step buildings (capacity, then each building, then
  research and the transfer from collectors; research.md), then trucks.
- **The time of day** (`TimeOfDay`, 0 to 1 over the planet's day, `DaySeconds`: `DayLength`, 600 s,
  on the starter planet, and longer or shorter on other planets by their size, space.md; 0
  midnight, 0.5 midday)
  advances with the fixed tick, so peers agree on it, and wraps. A new or reset world starts at
  `StartTimeOfDay` 0.3 (7:12). `Daylight` (0 to 1) comes from the planet's day cycle
  (`Planet.Day.DaylightAt(TimeOfDay)`; `Simulation.Planet` is the world's planet, or
  `PlanetDefs.Starter` for the bounded test maps, which have none; world-generation.md). On the
  starter planet it is 0 until first light at 5:00, rises linearly through dawn to 1 at 6:30, is 1
  until 17:30, and falls through dusk to 0 at 19:00: 14 hours of light, about 4 minutes 35 s of
  full light, 37.5 s of each twilight, and 4 minutes 10 s of dark in the 600 s day. The Solar
  Array reads it (buildings.md).

### Saving and loading

- `Simulation.Save()` captures the whole state as plain data (`SaveData`); `Simulation.Load` puts
  a save's state back, rebuilding what is derived, and `Simulation.FromSave` makes a sim from one.
  Walk regions (player.md) are derived and never saved: loading marks them stale, and the first
  query after it floods every walkable, explored cell once (about half a second for 4 million
  cells).
  A loaded sim continues exactly as the saved one would have. The format, the files, and the UI
  are in saving.md.

### Events

- `Simulation.Happened` (an `Action<SimEvent>`) tells the presentation about moments during play:
  `SimEventKind.Discovered` (a resource
  discovered for the first time, `Resource`), `ResearchComplete` (`Project`), `Blackout` (a
  capacity type went into blackout, `Capacity`; raised again for that type only after it has been
  back to normal), and `ShipLaunched`.
- Each is raised once, on the change itself. A world reset or a load raises nothing (they run
  quietly), so a new game and a loaded save start with no events.
- `CellsRevealed`, `ChunkGenerated`, and the debug surface's `MapChanged` are the other events, for
  the views.

### Input: intent and commands

- Continuous, per-tick input is a `PlayerIntent` struct the presentation sets before each step:
  `Harvest` (held) and `Move` (the way a controller's stick steers the player; player.md). In space it is a `ShipIntent` on the `StarSystem` (throttle, strafe, and turn;
  space.md).
- Discrete actions are command methods on the simulation that the presentation calls on an event:
  `TryPlaceBuilding`, `TryCancelConstruction`, `TryLaunchShip`, `WalkTo` and `StopWalking` (player.md). They validate and apply, returning success.
  The session's `TryLaunch` and `TryLand` move the player between the planet and space (space.md).
- The simulation never reads devices; it only reads intent and receives commands. This seam is what
  makes the planned co-op multiplayer feasible.

### The grid (two levels)

- A **fine cell** is 1 x 1 world unit. Buildings, collision, movement, and placement live on fine
  cells.
- A **map cell** is `FineCellsPerMapCell` x `FineCellsPerMapCell` (4 x 4) fine cells. Terrain,
  biomes, features (mountains and rivers), and resource fields live on map cells; a river's
  channel is the one rule that resolves to individual fine cells.
- Coordinates are signed integers. Fine cell `(x, z)` spans `[x, x+1) x [z, z+1)`;
  `CellCenter(x, z)` is `(x + 0.5, 0, z + 0.5)` and `CellAt` maps a world point to its fine cell
  by floor. `MapCellOf` converts a fine coordinate to its map coordinate by floor division, so
  negative coordinates map correctly; `MapCellCenter` gives a map cell's world center.
- Map cells are stored in **chunks** of 64 x 64 map cells, and a world is either **bounded** (the
  16 x 16 test map, fine cells `[0, 63]` on each axis, or the 24 x 24 empty map, `[0, 95]`, with
  the world origin at its corner; `WorldSettings.BoundedSize` gives the size in map cells; `MapWidth`, `MapHeight`, `GridWidth`, `GridHeight`, `InBounds`, and `MapInBounds`
  describe it) or **generated** (no edge; every cell in bounds). See world-generation.md.
- The player spawns at `(32, 0, 32)` on a bounded map (`WorldSettings.BoundedSpawn`: the test
  map's center, and the same spot on the empty map), or at a generated world's spawn point.
- Each step first generates any missing chunk within one chunk of the player (a generated world
  only), then moves the player, reveals what the player can see (fog of war, below), harvests,
  and steps the buildings.
- **Fog of war (reveal once):** in a world with fog (`WorldSettings.Fog`: always for a generated
  world; the bounded maps only when asked), each map cell has an explored flag, stored in its
  chunk. When the player enters a map cell (and when the world is built), every map cell whose
  center lies within `Sight` of the player becomes explored, for good (`SightRadius`, 24 units, 6
  map cells; 1.5 times that, 36 units, while the ship scouts a planet with no base, space.md): nothing is ever hidden again, and only the player reveals. `IsExplored(mapX,
  mapZ)` reads it (out of bounds: false; in a world without fog every in-bounds cell is explored),
  `ExploredCount` counts the explored cells, `ExploredBounds` is the smallest rectangle of map
  cells holding them all (display only; the free camera stays inside it), and `CellsRevealed`
  reports each batch of newly explored cells. Explored is world state, shared by everyone. The one rule it changes is
  placement: a building's footprint must lie on explored cells (buildings.md). Exploring a cell
  also discovers the resources it shows (resources.md).
- **Discovery** (`IsDiscovered`) records which resources the player has found. Like explored
  cells it is world state, never clears during play, and resets with the world (resources.md).
- **Lifetime totals** (`SimulationTotals.cs`): `Gathered` (units taken from fields, by hand or by
  an extractor, and from terrain), `Made` (recipe outputs), and `Burned` (fuel units taken into a
  fire), per resource, since the simulation was created or loaded. They are not saved; the bot runs
  and tests read them.
- The walk and build rules (`IsWalkable`, `IsBuildable`) are defined in terrain.md.

### Architecture posture (single-player now, multiplayer-ready)

- The simulation is authoritative and Godot-node-free, advanced on the fixed tick.
- Player actions are explicit intent and commands, the natural network message unit later.
- Planet and space are intended to be contexts within one shared session.
- Target networking model is server-authoritative state replication; we do not target deterministic
  lockstep, so no strict-determinism tax is paid.

## Related

- presentation.md (the loop driver and view sync), player.md, terrain.md, resources.md, buildings.md.
