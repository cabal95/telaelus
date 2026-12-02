# Bill of Materials

- Status: Implemented
- Id: 2612011941-bill-of-materials

## Summary

A new console tool, `src/Telaelus.Bots`, starts with one command, `bom`. It works out from the
definitions alone what a goal costs (by default, launching one ship): which buildings and research
it needs, how many of every item the chain makes, and the raw resources it all comes to, split by
where they go. It also gives a lower bound on the time it takes. The calculation lives in a
library the balance bots (the next changeset, balance-bots) plan from, so the tool and the bots
agree on what a goal needs.

## Motivation

- TODO.md asks for "a table that lists all raw resources and quantities required to launch a
  ship", assuming the fewest buildings, with building, research, and ship costs, in raw resources
  only. Working that out by hand across 39 buildings, 27 projects, and four tiers is slow and
  goes stale with every balance change.
- The balance bots need the same dependency closure (what to build, research, and make, in what
  order) to plan a playthrough. Building it first, on its own and tested, keeps the bot changeset
  smaller and gives a theoretical floor to set the bots' real results against.

## Design

### Usage

`dotnet run --project src/Telaelus.Bots -- bom [--goal <goal>] [--prefer <resource>]... [--json]`

- `--goal` (default `launch`) is one of:
  - `launch`: one ship launched (`ShipsLaunched` at least 1); its bill of materials needs
    `Simulation.LaunchCost` in storage and a Shipyard.
  - `tier:<n>`: the unlocked tier is at least n (2 to 4).
  - `item:<resource>:<count>`: storage holds count of a resource (`item:Steel:100`).
  - `building:<type>[:<level>]`: one building of a type and level stands (`building:Smelter:2`);
    a level's display name names that level (`building:Steel Mill` is the Smelter at level 2).
  Resource and building names take the enum name or the display name, ignoring case and spaces,
  as the survey tool's `--find` does. An unknown name prints the valid ones and exits with code 2.
- `--prefer` (repeatable) names a resource to pick wherever it is one of the options (Input
  choices, below): `--prefer Charcoal` makes every carbon input and every fire Charcoal. A
  resource that is never an option is refused with exit code 2.
- The report prints as Markdown tables by default; `--json` prints the same data as JSON.
- It reads only the definitions (`BuildingDefs`, `Recipes`, `ResearchDefs`, `ResourceDefs`,
  `Simulation.LaunchCost`, the storage amounts). It runs no simulation and needs no world.

### Makers: who makes what

- **A raw resource** is a deposit (it has a `GatherSeconds`) or capacity (Sand, Water). Every other
  resource has at least one recipe that makes it.
- **A deposit's maker** is the lowest level of the lowest-tier extractor family whose `Works`
  includes it: the Mine for the Mine's ores and Stone, the Lumber Camp for Wood, the Oil Well for
  Crude Oil, and the Drill Rig (Mine level 2) for Rare Earths, Uranium Ore, and Crystals. The
  Quarry, Forester, and deep levels are never chosen.
- **A made item's maker** is the building and level with a recipe for it of the lowest tier, then
  the lowest level, then `BuildingType` order (so Iron comes from the Smelter, Charcoal from the
  Charcoal Kiln, Steel from the Steel Mill, Silicon from the Electric Smelter).
- **Input choices**: an alternative input (`Recipe.Alternatives`: Steel's and Silicon's carbon is
  Coal or Charcoal) and a fire's fuel (`BuildingDef.Fuels`: Coal, Charcoal, or Wood) are each a
  choice among options. The calculation takes an `InputPreferences`: an ordered list of preferred
  resources. Each choice takes the first preferred resource among its options, else its first
  option (Coal, in both cases today). The default is no preferences.
- Preferences are a setting of the calculation, not a fact of the world. The bots start from no
  preferences and change their own as they learn the world (balance-bots); `--prefer` is for
  asking "what if" from the command line.
- **Recipes with no inputs** (Hydrogen, Liquid Oxygen, Lithium, Glass) cost no items; their cost
  is their maker and the capacity it draws.

### The closure

Starting from the goal, it repeats until nothing new is added:

- **Items**: every resource the goal, a needed building's cost, or a needed project's fee calls
  for, and every input of a needed item's recipe, is needed.
- **Buildings**: every needed resource's maker is needed. A needed level above 1 counts as that
  level only (its cost already includes the levels below, buildings.md), and needs its level
  project.
- **Capacity providers**: every capacity type a needed building draws needs its provider: the
  Burner Generator for Power (fuel below), the Water Pump for Water, and the Sand Collector for
  Sand. Enough of each are listed to run the largest single consumer of the type, plus one
  Research Lab for Power when research is needed (the fewest that let every building run, one at
  a time).
- **Research**: a needed building above tier 1 needs its tier's unlock project; every needed
  project needs its prerequisites. One Research Lab is needed whenever any project is.
- **Storage**: for each resource, the most that must sit in storage at once is the largest of
  the goal's amount, any one needed building's cost, any one needed project's fee, and any one
  needed recipe's inputs. Where that is over the HQ's limit, it adds the fewest class stores to
  hold it (Stockyards for Bulk, Tank Farms for Fluid, Vaults for Secure, Warehouses for the Cargo
  pool, with the Cargo pool counted for the whole of each cost, fee, or bill at once). Silos are
  never chosen.
- Material Transfer, Depots, hubs, roads, and speed research are not in the closure: the minimal
  path collects by hand and builds next to the HQ. They are the bots' business.

### Quantities

- Once the closure is settled, demand is the goal's amounts, plus one of each needed building's
  cost (the needed level's cost), plus each needed project's fee.
- Demand flows down the item graph in topological order: each made item's total is summed from
  all its demands first, then turned into whole cycles of its maker's recipe once
  (`ceil(total / output per cycle)`), and those cycles' inputs become demand on the items below.
  The graph has no cycles today; the tool fails with the loop's items named if one ever appears.
- **Fuel**: each fuel-burning processor's cycles burn its chosen fuel (Input choices, above;
  Coal by default): cycle seconds over the fuel's speed, over its burn seconds, summed per
  building and fuel, rounded up once. A fuel that is made (Charcoal) becomes demand on its maker
  like any item, so the Charcoal Kiln and its Wood join the closure. Burner Generator fuel depends on
  how long things run, so it is left out and the report says so (the bots measure it).
- Every raw total is a whole number. The raw columns come from four cumulative flows (the goal;
  plus buildings; plus research; plus fuel), each rounded the same way, so each column is the
  difference of two flows: whole, never negative, and summing to the total. Float noise is
  rounded away at three decimals before each round-up (Coal's fuel speed is the float 1.3, so an
  exact 828 comes out as 828.00003).

### The report

1. **Buildings**: each needed building and level, why it is needed (the items it makes, or the
   capacity or storage it supplies), its cost, and its building-seconds (its cycles times its
   cycle time at base speed, the time one of it would take to make its share alone).
2. **Research**: each needed project in an order that respects prerequisites (tier, then the
   tree's column and row), its fee, and its work in seconds.
3. **Items**: every made item with its total, the cycles that make it, and its maker. An input
   that was a choice shows its options with the one taken first ("Coal (or Charcoal)").
   The report's header lists the preferences in effect, or "none".
4. **Raw resources**: one row per raw resource with columns for the goal's share, buildings,
   research fees, fuel, and the total. Sand and Water show the providers instead of amounts.
5. **Capacity**: per type, the largest single draw, the draw with every needed building running
   at once, and the providers listed.
6. **Time floor**: total research work at one lab, the busiest building's building-seconds, and
   the larger of the two, labelled as a floor no playthrough can beat with one of each building.

## Code changes

- `src/Telaelus.Bots/Telaelus.Bots.csproj`: a net8.0 console app referencing `Telaelus.Sim`, with
  code-style analyzers on as in the other projects.
- `src/Telaelus.Bots/Program.cs`: command dispatch (`bom` only for now; an unknown command prints
  usage and exits with code 2) and the report printing.
- `src/Telaelus.Bots/Goal.cs`: `Goal` (a record per kind), `Goal.Parse`, and `Goal.IsMet(Simulation)`
  (for the bots).
- `src/Telaelus.Bots/Planning/Makers.cs`: the maker rules above, as lookups built once from the
  definitions.
- `src/Telaelus.Bots/Names.cs`: the name lookup for resources and buildings (including level
  display names).
- `src/Telaelus.Bots/Planning/InputPreferences.cs`: the ordered preference list, `Choose(options)`,
  and `With(resource)`.
- `src/Telaelus.Bots/Planning/InputOptions.cs`: every resource that is an option somewhere, for
  checking `--prefer`.
- `src/Telaelus.Bots/Planning/BomReport.cs`: the Markdown and JSON printers.
- `src/Telaelus.Bots/Planning/BillOfMaterials.cs`: `BillOfMaterials.For(Goal, InputPreferences)` runs the closure
  and quantities and returns a plain result (buildings, projects, items, raw rows, capacity, time
  floor) that the printer and the bots read.
- `src/Telaelus.Bots.Tests/`: an xunit project like `Telaelus.Sim.Tests`, referencing
  `Telaelus.Bots`.
- `Telaelus.slnx`: lists both new projects.
- `.github/workflows/build.yml`: a "Bots tests" step after the sim tests.

## Blueprint updates

- New blueprint `docs/blueprints/bots.md` ("Bots"): the Overview (engine-free tooling that reads
  the definitions and, later, plays the sim to test balance), and under Current state the goal
  syntax, the maker rules, the closure, quantities, and the `bom` report, as above.
- `docs/blueprints/INDEX.md`: a line for bots.md.
- `docs/development.md`: add `bots` to the list of current areas.
- `CLAUDE.md`: a line under "Building and running" with the `bom` command and how to run the new
  tests (`dotnet test src/Telaelus.Bots.Tests`).
- `docs/blueprints/builds.md`: the test job runs the bots tests too.

## Verification

- `dotnet build Telaelus.slnx -c Debug` builds with no errors or style warnings.
- New tests in `Telaelus.Bots.Tests`:
  - `GoalTests`: each goal kind parses; names match by enum or display name, ignoring case and
    spaces; unknown names are rejected.
  - `MakersTests`: Iron's maker is the Smelter, Steel's the Steel Mill, Rare Earths' the Drill
    Rig, Silicon's the Electric Smelter.
  - `BillOfMaterialsTests`:
    - `item:Iron:10` gives 10 Iron Ore, one Smelter, one Mine, one Lumber Camp, the Smelter's
      Coal for 10 cycles, and building costs equal to the Smelter's, Mine's, and Lumber Camp's,
      checked by hand.
    - `launch` needs the Shipyard, Assembly Plant, Drill Rig, Electric Smelter, Tile Kiln, and
      the projects Computers, Electronics, Steel Works, Powered Mining, Electric Smelting, Tile
      Firing, and Cement; it needs at least one Tank Farm (500 Rocket Fuel is over one Tank Farm's
      300) and a Warehouse (the Shipyard's cost is over the HQ's 150 Cargo).
    - `item:Steel:10` with no preferences takes Coal for Steel's carbon and the Smelter's fire
      and needs no Charcoal Kiln; with `Charcoal` preferred, it needs a Charcoal Kiln, its
      Charcoal covers both, its Wood is three per Charcoal, and the raw rows have no Coal.
    - A preference that is not among a choice's options leaves that choice on its first option.
    - Every raw row's total is the sum of its columns and a whole number; every needed project's
      prerequisites come before it; two runs give identical results.
- `dotnet run --project src/Telaelus.Bots -- bom` prints the report; the totals are reviewed by
  hand against the At a glance table for a few rows. `--goal bogus` and `--prefer Steel` exit
  with code 2.
- Result (39 tests pass): the launch needs 28 building types (2 Burner Generators, 2 Tank Farms,
  1 Stockyard, 1 Vault, 1 Warehouse among them) and 8 projects, and comes to 8,009 raw units:
  2,307 Iron Ore, 1,712 Coal (850 of it Smelter, Glassworks, and Cement Kiln fuel), 915 Wood, 876
  Limestone, 860 Crude Oil, 755 Stone, 384 Copper Ore, 140 Bauxite, 26 Quartz, 16 Titanium Ore, 10
  Rare Earths, 8 Sulfur. The time floor is the Mine's 11:58:48 (research alone is 3:00:00). With
  `--prefer Charcoal` there is no Coal; Wood rises to 7,357 and the total to 12,769.
- `dotnet test src/Telaelus.Sim.Tests` passes (no sim code changes).
