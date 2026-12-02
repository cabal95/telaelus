# Bots Blueprint

## Overview

Balance tooling that needs no Godot: `src/Telaelus.Bots`, a console app referencing only
`Telaelus.Sim`. It reads the game's definitions to work out what a goal costs (the bill of
materials), so balance changes can be checked against numbers instead of long play sessions. Its
planning code is a library inside the app, tested by `src/Telaelus.Bots.Tests`.

## Current state

### Project and commands

- `src/Telaelus.Bots/Telaelus.Bots.csproj` is a net8.0 console app referencing `Telaelus.Sim`,
  with the code-style analyzers on as in the other projects. `src/Telaelus.Bots.Tests` is an xUnit
  project referencing it. Both are in `Telaelus.slnx`, and the GitHub workflow runs the tests
  (builds.md).
- `dotnet run --project src/Telaelus.Bots -- <command>`. The one command is `bom`. No command or
  an unknown one prints usage and exits with code 2.

### Goals

- A `Goal` (`Goal.cs`) is what a plan works toward, written as text on the command line:

  | Text | Goal | Met in a running sim (`IsMet`) | What the bill of materials needs |
  |---|---|---|---|
  | `launch` | `LaunchGoal` | `ShipsLaunched` at least 1 | `Simulation.LaunchCost` in storage and a Shipyard |
  | `tier:<n>` (2 to 4) | `TierGoal` | `UnlockedTier` at least n | the unlock projects for tiers 2 to n |
  | `item:<resource>:<count>` | `ItemGoal` | storage holds the count | the count in storage |
  | `building:<type>[:<level>]` | `BuildingGoal` | a building of the type at the level or above stands | one building of the type and level |

- Names (`Names`) match the enum name or the display name, ignoring case and spaces (`Iron Ore`,
  `ironore`, `IronOre`). A building also matches each level's display name, which names that
  level: `building:Steel Mill` is the Smelter at level 2. Without a level, a type's enum name
  means level 1.
- A bad goal (unknown kind, unknown name, tier outside 2 to 4, count under 1, a level the type
  lacks, or a building that cannot be built such as the HQ) throws `FormatException` naming the
  problem and, for an unknown name, listing the valid ones. A goal's `ToString` is its text.

### Makers: who makes what

- `Makers` builds its tables once from the definitions.
- **Raw** resources are deposits (`ResourceKind.Deposit`) and capacity (Sand, Water). Every other
  resource is made, including Lithium (the Brine Well's) and the no-input recipes (Glass,
  Hydrogen, Liquid Oxygen).
- **A deposit's extractor** is the lowest level of the lowest-tier extractor family whose `Works`
  includes it, deep levels excluded: the Mine for Stone and the Mine's ores, the Lumber Camp for
  Wood, the Oil Well for Crude Oil, and the Drill Rig (Mine level 2) for Rare Earths, Uranium Ore,
  and Crystals. The Quarry and Forester (not extractors) are never chosen.
- **A made item's maker** (`MakerOf`, a building, level, and recipe index) is the buildable
  building and level with a recipe for it of the lowest tier, then lowest level, then
  `BuildingType` order: Iron from the Smelter, Steel from the Steel Mill, Silicon from the
  Electric Smelter, Charcoal from the Charcoal Kiln.
- **Providers** (`ProviderOf`): the Burner Generator for Power, the Water Pump for Water, the Sand
  Collector for Sand. **Stores**: the lowest-tier class store of a storage class (`StoreFor`:
  Stockyard, Tank Farm, Vault) and the Warehouse for Cargo (`CargoStore`).

### Input choices

- An alternative recipe input (`Recipe.Alternatives`: Steel's and Silicon's carbon, Coal or
  Charcoal) and a burner's fuel (`BuildingDef.Fuels`: Coal, Charcoal, or Wood) are choices.
  `InputPreferences` is an ordered list of preferred resources: a choice takes the first preferred
  resource among its options, else its first option (Coal today). `InputPreferences.None` has
  none; `With` adds one after the rest.
- Preferences are a setting of a plan, not a fact of the world. `InputOptions` lists every
  resource that is an option somewhere (Wood, Coal, Charcoal today; the Fission Reactor's Fuel Rod
  is its only fuel, so not a choice).

### Bill of materials

`BillOfMaterials.For(goal, preferences)` returns a plain result. It runs no simulation.

- **The closure** grows from the goal until a pass adds nothing:
  - every resource the goal, a needed building's cost, or a needed project's fee calls for is
    needed, and so is the chosen input of each needed made item's recipe;
  - each needed resource's maker or extractor is needed (a capacity resource's provider);
  - a needed building above tier 1 needs its tier's unlock project, and a level above 1 its level
    project (`ResearchDefs.UnlockingLevel`); a building counts as its level only, since its cost
    includes the levels below;
  - a burner's chosen fuel is needed (the Burner Generator's included, though its amount is not
    counted, below);
  - every capacity type a needed building draws needs its provider, enough of them to run the
    largest single consumer of that type, plus one Research Lab for Power when research is
    needed (so every building can run, one at a time);
  - a needed project needs its prerequisites, its tier's unlock project, and a Research Lab;
  - **storage**: for each per-type resource, the most that sits in storage at once is the largest
    of the goal's amount, any one needed building's cost, any one needed project's fee, and any one
    needed recipe's inputs; over its HQ base, it needs the fewest of its class store that hold it
    (the largest need in a class decides the count). The Cargo pool's need is the largest Cargo
    any one of those batches takes together; over the HQ's pool it needs the fewest Warehouses.
    Silos are never chosen.
  - Material Transfer, Depots, hubs, roads, and speed research are never in the closure.
- **Quantities**: demand is the goal's amounts, plus each needed building's cost times its count,
  plus each needed project's fee. It flows down the made items in topological order (consumers
  first): an item's total is summed from all its demand, turned into whole cycles of its maker's
  recipe once, and those cycles' chosen inputs become demand below. A loop in the item graph
  throws, naming its items.
- **Fuel**: each fire-burning processor (`BurnsFuel` and not a provider: the Smelter, Glassworks,
  and Cement Kiln) burns its chosen fuel for its cycles' seconds over the fuel's `FuelSpeed`, over
  its `BurnSeconds`, rounded up per building and fuel. The fuel is demand like any other (Charcoal
  flows on to its kiln and Wood), and the flow repeats until the fuel stops changing. Burner
  Generator fuel is not counted.
- **Columns**: the raw totals come from four cumulative flows (the goal alone; plus buildings;
  plus research; plus fuel), each rounded the same way, so each column is the difference between
  two flows: whole, never negative, and summing to the total. Rounding away float noise (Coal's
  fuel speed is the float 1.3) happens before each round-up, at three decimals.
- **The result** (`BillOfMaterials`): the goal's text and preferences; the buildings (type, level,
  name, tier, count, reasons, cost each, building-seconds) in tier, type, level order; the
  projects in prerequisite order (tier, column, row, then enum as the tie order); the made items
  (needed, cycles, made, maker, and what each cycle takes, with each choice's other options and
  any fire's fuel); the raw deposits with Goal, Buildings, Research, and Fuel columns and a total;
  capacity per drawn type (the largest single draw and by what, the draw of every needed building
  at once, the providers and what they supply); the time floor; and notes on what is left out.
- **Building-seconds**: a maker's cycles times their cycle times, and an extractor's units times
  each deposit's gather time over its speed: the time one of it would take to make its share
  alone, at base speed. **The time floor** is the larger of the total research work at one lab and
  the busiest building's building-seconds.

### The `bom` command

`dotnet run --project src/Telaelus.Bots -- bom [--goal <goal>] [--prefer <resource>]... [--json]`

- `--goal` defaults to `launch`. `--prefer` (repeatable) adds a preference; a resource that is
  never an option is refused, listing the options. A bad goal or preference, or an unknown
  argument, exits with code 2.
- It prints Markdown (a header with the goal and preferences, then Buildings, Research, Items,
  Raw resources with an All row, Capacity, Time floor, and Notes, with game times as `h:mm:ss`) or,
  with `--json`, the result as JSON with enums as names.

## Related

- buildings.md, research.md, resources.md (the definitions it reads); testing.md; builds.md (the
  workflow runs its tests).
