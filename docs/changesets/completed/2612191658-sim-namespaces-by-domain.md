# The sim's files move into folders, one namespace per folder, by domain

- Status: Implemented
- Id: 2612191658-sim-namespaces-by-domain
- Depends-on: none

## Summary

`Telaelus.Sim` stops being one flat folder in one namespace. Its 60 files move into folders, and
each folder is its own namespace: what any context can use (resources, saves, the clock) is split
from what only a planet uses (the `Simulation` class, buildings, the surface, world generation,
research). A namespace that does not match its folder becomes a build error in the sim. Nothing
changes behavior, no type is renamed, and the save format is unchanged.

## Motivation

- Phase 2 adds a second domain (space, probably one sim per solar system) and a session layer that
  owns several planet sims and several space sims. Its code needs an obvious place to go, and the
  shared pieces a space sim reuses need to be told apart from planet-only ones.
- Doing the move once, before phase 2 code exists, costs one mechanical pass over the consumers.
  Doing it later costs the same pass plus whatever phase 2 code has been written by then, and
  doing it in pieces repeats the pass for each piece.
- `Telaelus` (`Telaelus.Presentation`, `Telaelus.Presentation.Ui`, `Telaelus.Testing`) and
  `Telaelus.Bots` (`.Bot`, `.Planning`, `.Run`) already put one namespace in each folder. The sim is
  the one project that does not.
- An assessment before this changeset found the sim already safe to run as many instances in one
  process (every static is read-only definition data; scratch buffers are per instance; the bot
  runner already runs sims in parallel), so no code beyond the move is needed for multiplayer.

## Design

### Layout

Folder paths are under `src/Telaelus.Sim/`; each folder's namespace is `Telaelus.Sim` plus the
folder path with `/` as `.`.

| Folder (namespace) | Holds | Files |
|---|---|---|
| (root) `Telaelus.Sim` | The fixed-step clock | `SimClock` |
| `Resources` | Resource types and their rules: what any context can hold or move | `ResourceType`, `ResourceDefs` (`ResourceKind`, `ResourceDef`), `ResourceAmount`, `ResourceStorage` (`StorageClass`) |
| `Saves` | The save file: envelope, header, versions | `SaveFormat` (`SaveHeader`, `SaveFile`, `SaveProblem`, `SaveFormatException`) |
| `Planets` | One planet's simulation and its units | the 22 `Simulation*.cs` partials (with `Bridge`, `RoadCellState`, `RoadPlanCell`, `RoadPlan`, `SpeedParts` declared in them), `Player`, `PlayerIntent`, `Truck` (`TruckState`, `TruckDefs`), `SimEvent` (`SimEventKind`), `SaveData` (and its `*Data` classes), `PlanetDef` (`PlanetDefs`), `DayCycle` |
| `Planets/Buildings` | Buildings, their production, and the network's capacities | `Building`, `BuildingDefs` (`BuildingDef`, `NetworkRole`, `StorageRole`), `BuildingType`, `BuildingStatus` (`BuildingState`), `CapacityType` (`CapacityResources`, `CapacityState`, `CapacityReading`, `Placement`), `CraftOrder`, `HoldOrder`, `Recipe`, `Recipes` |
| `Planets/Surface` | The ground: chunks, terrain, biomes, features, fields | `Chunk`, `TerrainType`, `TerrainDefs` (`TerrainDef`), `BiomeType`, `BiomeDefs` (`BiomeDef`), `MapFeature`, `RiverShape`, `Facing`, `ResourceField`, `MotherlodeDefs` (`MotherlodeType`, `MotherlodeDef`) |
| `Planets/Generation` | Making a planet's world | `WorldGenerator`, `WorldGeneratorRivers` (`GeneratedChunk`), `Noise`, `WorldSettings` (`WorldKind`), `DemoTown` |
| `Planets/Research` | A planet's research tree | `ResearchDefs` (`ResearchProject`, `ResearchState`, `ResearchDef`) |

60 files: 1 + 4 + 1 + 29 + 9 + 10 + 5 + 1.

Placement notes:

- **`Simulation` stays one partial class**, all of it in `Planets/`. A partial class lives in one
  namespace, so its files cannot spread into the subfolders.
- **`SaveData` is in `Planets`** because it is one planet's state; `SaveFile` (in `Saves`) holds it.
  A session save that holds several planets and systems later grows `SaveFile`, not `SaveData`.
- **Research is in `Planets/Research`**, since research is per planet (decided with this
  changeset). Research on ships or starbases, when it comes, gets its own namespace beside the
  ship code rather than sharing this one.
- **`Recipe` stays with `Recipes` in `Buildings`.** `Recipe` alone touches only resources, but
  every recipe today belongs to a building; it moves to `Resources` if space fabrication shares it.
- **`Truck` is in `Planets`** with `Player`, as a unit that moves over the surface, not a building.
- **Child namespaces see their parents.** Code in `Telaelus.Sim.Planets.Generation` uses
  `Simulation` (for `FineCellsPerMapCell`, `MapCellOf`, `EdgeOffset`) with no `using`; code in
  `Telaelus.Sim.Planets` names the subfolders it uses.
- **Sibling namespaces may refer to each other.** `Building` holds a `ResourceField`, and a
  `ResourceField` names the `Building` working it, so `Buildings` and `Surface` use each other.
  Namespaces here sort code for finding it; the one direction that is enforced is the shared/planet
  seam below.

### Rules (what sets the pattern)

- **Namespace matches folder, enforced.** `.editorconfig` sets `dotnet_style_namespace_match_folder
  = true` and `dotnet_diagnostic.IDE0130.severity = error` for `src/Telaelus.Sim/**.cs`, so a file in
  the wrong place, or a new file with the wrong namespace, fails `dotnet build`. The project's
  existing `EnforceCodeStyleInBuild` is enough; no csproj change is needed.
- **Shared code does not reach into planets, enforced.** A new `SeamTests` check reads every
  `.cs` file under `src/Telaelus.Sim`, skips the `Planets` and `Saves` folders, strips comments and
  strings, and fails, naming the files, if the word `Planets` is left: shared code cannot use a
  planet type without naming the namespace, by a `using` or a qualified name. `Saves` is the
  envelope above planets and is exempt. Space code (`Telaelus.Sim.Space`, later) is checked as soon
  as its folder exists, so the planet and space sims cannot reference each other.
- **The session layer gets its own namespace.** The future session (the root that owns every planet
  and space sim, steps the active ones on each tick, and moves ships and cargo between them) uses
  both planets and space, so it cannot live in the checked root namespace. It goes in its own
  namespace (for example `Telaelus.Sim.Sessions`), exempt from the check like `Saves`.
- **One namespace per folder, no deeper than needed.** A folder is added when a domain or a clear
  family needs one, not for every few files; the rule is written into `docs/code-style.md`.

### Consumers

Each file that uses the sim names the namespaces it uses with explicit `using` lines; no project
gets global usings, so each file shows what it depends on.

- `Telaelus` (48 files today use `Telaelus.Sim`), `Telaelus.Bots` (33), `Telaelus.Survey` (4),
  `Telaelus.Bots.Tests` (31), and `Telaelus.Sim.Tests` (all 50 files; they are in namespace
  `Telaelus.Sim.Tests` and today see the sim's types through the parent namespace).
- Fully qualified names change: `Telaelus.Sim.Placement` (in `BuildController`, the bot's
  `Placement` and `PlannerBot.Demand`, where the bot's own `Placement` class needs the
  qualification), `Telaelus.Sim.Facing` (`ModelLibrary`), `Telaelus.Sim.Simulation` and
  `Telaelus.Sim.PlanetDefs` (`TownLife`). They become `Telaelus.Sim.Planets.Buildings.Placement`
  and so on, or a `using` alias where the long name hurts reading.
- `Telaelus.Integration.Tests` names no sim type and does not change.

The pass is done by a script (kept out of the repo): `git mv` each file to its folder, rewrite its
`namespace` line, then for every `.cs` file in the solution add a `using` for each sim namespace
whose type names appear in the file's code or `cref`s (comments and strings stripped), skipping its
own namespace and parents. A one-off build with IDE0005 (unnecessary using) raised to a warning and
documentation files on then lists the usings the script added that nothing needs, and they are
removed; the repo's `.editorconfig` is left without IDE0005.

### Unchanged

- No type, member, or file is renamed. `Simulation` keeps its name (`Telaelus.Sim.Planets.Simulation`).
- Saves: the JSON names properties and enum values, never CLR namespaces, so `SaveFormat.Version`
  is not bumped and `demo.save` and players' saves load as before.
- The Godot project and its scenes reference no sim type by namespace string.

## Code changes

- `src/Telaelus.Sim/`: 59 files moved by `git mv` into `Resources/`, `Saves/`, `Planets/`,
  `Planets/Buildings/`, `Planets/Surface/`, `Planets/Generation/`, `Planets/Research/`; each file's
  `namespace` line updated and `using` lines added. `SimClock.cs` stays at the root.
- `.editorconfig`: the namespace-match-folder rule at error severity for `src/Telaelus.Sim/**.cs`.
- `src/Telaelus.Sim.Tests/SeamTests.cs`: `SharedCode_NeverNamesPlanets`.
- `src/Telaelus`, `src/Telaelus.Bots`, `src/Telaelus.Survey`, `src/Telaelus.Bots.Tests`,
  `src/Telaelus.Sim.Tests`: `using` lines added, fully qualified names updated. No other edits.

## Blueprint updates

- `simulation.md`, "Project and dependencies": "(namespace `Telaelus.Sim`)" points to a new "Code
  layout" section holding the layout table above (folder, namespace, what it holds), the two
  enforced rules (namespace matches folder; shared code never names `Planets`), the session
  layer's own namespace, and how consumers name the namespaces they use.
- `saving.md`: `src/Telaelus.Sim/SaveData.cs` becomes `src/Telaelus.Sim/Planets/SaveData.cs` and
  `src/Telaelus.Sim/SaveFormat.cs` becomes `src/Telaelus.Sim/Saves/SaveFormat.cs`.
- `testing.md`: "The seam rule" and the `SeamTests` entry gain the shared/planet check.
- Bare file names in `buildings.md`, `player.md`, `simulation.md` (`SimulationLegs.cs`,
  `SimulationWalking.cs`, `SimulationRegions.cs`, `SimulationTotals.cs`) stay as they are: the
  files keep their names.

Process docs (not blueprints), edited in the same commit:

- `docs/code-style.md`, "Enforced": namespace matches folder (IDE0130), and one namespace per
  folder, added when a domain or family needs one.
- `CLAUDE.md`: the demo-save command's `src/Telaelus.Sim/DemoTown.cs` becomes
  `src/Telaelus.Sim/Planets/Generation/DemoTown.cs`; the architecture section names the
  shared/planet split.

## Verification

- `dotnet build Telaelus.slnx -c Debug` with no warnings. A file in `Planets/Surface/` declaring
  `Telaelus.Sim.Resources` failed the build with IDE0130 and was deleted.
- A file in `Resources/` using `Planets.Simulation` (and mentioning planets in a comment) failed
  `SharedCode_NeverNamesPlanets`, naming only that file, and was deleted.
- `dotnet test src/Telaelus.Sim.Tests` (555, including the new check), `dotnet test
  src/Telaelus.Bots.Tests` (144), and `dotnet test src/Telaelus.Integration.Tests` (99) pass.
- `<godot.editor> --headless --path src/Telaelus --quit-after 20` prints nothing on stderr.
- `git diff -M --stat` shows the 59 moves as renames with small edits, so `git log --follow` keeps
  each file's history.
- The demo save is unchanged: no type name or namespace is written into a save, and the save tests
  and scenarios that load saves pass.
