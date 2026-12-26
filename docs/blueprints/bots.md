# Bots Blueprint

## Overview

Balance tooling that needs no Godot: `src/Telaelus.Bots`, a console app referencing only
`Telaelus.Sim`. It reads the game's definitions to work out what a goal costs (the bill of
materials), and plays the sim headless with bots toward a goal (bot runs), so balance changes can
be checked against numbers instead of long play sessions. Its planning code is a library inside
the app, tested by `src/Telaelus.Bots.Tests`.

## Current state

### Project and commands

- `src/Telaelus.Bots/Telaelus.Bots.csproj` is a net10.0 console app referencing `Telaelus.Sim`,
  with the code-style analyzers on as in the other projects. `src/Telaelus.Bots.Tests` is an xunit.v3
  project referencing it. Both are in `Telaelus.slnx`, and the GitHub workflow runs the tests
  (builds.md).
- `dotnet run --project src/Telaelus.Bots -- <command>`. The commands are `bom`, `check`, `run`,
  `explored`, and `ai-bench` (space AI, below). No
  command or an unknown one prints usage and exits with code 2.

### Goals

- A `Goal` (`Goal.cs`) is what a plan works toward, written as text on the command line:

  | Text | Goal | Met in a running sim (`IsMet`) | What the bill of materials needs |
  |---|---|---|---|
  | `launch` | `LaunchGoal` | `ShipsLaunched` at least 1 | `Simulation.LaunchCost` in storage and a Shipyard (one switched off, shed for power or to save fuel, is switched back on once the bill is in storage) |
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
- **Raw** resources are deposits (`ResourceKind.Deposit`) and capacity (Water). Every other
  resource is made, including Lithium (the Brine Well's) and the no-input recipes (Hydrogen,
  Liquid Oxygen). A deposit can have a maker too (`HasMaker`: Sand, from the Rock Crusher), which
  a plan uses only when it makes that deposit instead (Input choices, below).
- **A deposit's extractor** is the lowest level of the lowest-tier extractor family whose `Works`
  includes it: the Mine for Stone and the Mine's ores, the Sand Pit for Sand,
  the Lumber Camp for Wood, the Oil Well for Crude Oil, and the Deep Mine (Mine level 2) for Rare Earths, Uranium Ore,
  and Crystals. The Quarry, Forester, and Sand Collector family (not extractors) are never chosen,
  so the bots do not build Sand Collectors.
- **A made item's maker** (`MakerOf`, a building, level, and recipe index) is the buildable
  building and level with a recipe for it of the lowest tier, then lowest level, then
  `BuildingType` order: Iron from the Smelter, Steel from the Steel Mill, Silicon from the
  Electric Smelter, Charcoal from the Charcoal Kiln.
- **Providers** (`ProviderOf`): the Burner Generator for Power and the Water Pump for Water.
  **Stores**: the lowest-tier class store of a storage class (`StoreFor`:
  Stockyard, Tank Farm, Vault) and the Warehouse for Cargo (`CargoStore`).

### Input choices

- An alternative recipe input (`Recipe.Alternatives`: Steel's and Silicon's carbon, Coal or
  Charcoal) and a burner's fuel (`BuildingDef.Fuels`: Coal, Charcoal, or Wood) are choices.
  `InputPreferences` is an ordered list of preferred resources: a choice takes the first preferred
  resource among its options, else its first option (Coal today). `InputPreferences.None` has
  none; `With` adds one after the rest.
- A deposit with a maker is a choice too: extracted or made. `InputPreferences.Made` lists the
  deposits the plan makes from their recipe instead (`Making` adds one). `Extracts` is whether the
  plan gets a resource from fields (a deposit not in `Made`), `IsRaw` whether it is raw to the plan
  (extracted, or capacity), and `SourceOf` its source (an extracted deposit's extractor, a made
  resource's maker, null for capacity). `Names` lists every choice for reports: the preferred
  options, then each made deposit as "Sand (made)".
- Preferences are a setting of a plan, not a fact of the world. `InputOptions` lists every
  resource that is an option somewhere (Wood, Coal, Charcoal today; the Fission Reactor's Fuel Rod
  is its only fuel, so not a choice).

### Bill of materials

`BillOfMaterials.For(goal, preferences)` returns a plain result. It runs no simulation.

- **The closure** grows from the goal until a pass adds nothing:
  - every resource the goal, a needed building's cost, or a needed project's fee calls for is
    needed, and so is the chosen input of each needed made item's recipe (a made deposit counts as
    a made item);
  - each needed resource's maker or extractor is needed (a capacity resource's provider);
  - a needed building above tier 1 needs its tier's unlock project, and a level with a level
    project its project (`ResearchDefs.UnlockingLevel`; every level above 1, and the Sand
    Collector's level 1); a building counts as its level only, since its cost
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
  - Material Transfer, Depots, hubs, roads, and speed and reach research are never in the closure.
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

### Pre-check

Before a run plays, `PreCheck.Of` (`Run/PreCheck.cs`) judges whether the goal can be met from the
fields the bot could ever reach, and the run ends at once as **Unwinnable** when it cannot.

- **The world it reads.** It makes its own copy of the run's world from the same factory and
  generates every chunk overlapping the square within reach of the HQ (`GenerateChunksWithin`,
  which explores nothing; a bounded world already holds all its chunks). The run's own world never
  sees those chunks, so a checked run plays exactly as a forced one. Amounts are the sim's own: a
  biome's amount for the type, any debug amount a test set.
- **Reach.** A field counts when its nearest cell lies within the drawn `MaxExploreRadius` (320)
  plus `SightMargin` (`SightRadius` in map cells, plus one: 7) of the HQ's map cell, measured in a
  straight line as the explorer measures it, since the explorer sees that far past the last
  frontier cell it walks to. Water and mountains are not checked, so a counted field may be out of
  reach in fact.
- **What counts.** Only fields the bot can work (`Workable`), each adding its amount, and the HQ's
  starting stock. Motherlodes add no amount.
- **Unlimited.** When the goal's bill reaches a deep level's tier and that level's own bill
  (`building:Mine:2`, `building:Oil Well:2`) is covered by what is in reach (a deposit with too
  little in reach that can be made, as Sand can, counts as what it is made from), what the level
  works without end counts as unlimited (`PreCheckLine.Unlimited`, ratio `unlimited` in `check`):
  each yield of a motherlode it works in reach, and each of its `DeepSites` deposits with a field in
  reach (whose worked-out cells it works). An unlimited resource is never short, and can always be
  switched to.
- **What is needed.** Each raw resource's total in the bill of materials for the goal and the
  starting preferences (none for a run). The bill leaves out generator fuel, hubs, roads, Depots,
  and speed research, so it is a floor: the check bails only runs that cannot win, and a run that
  passes can still run short.
- **Switching inputs.** For the first short resource (in the bill's order) the check asks
  `Fallback.Instead` what the bot would switch to, with "any in reach" as its sourcing test. The
  bot switches once the short resource's fields run out, so the need becomes a blend: the old bill
  as far as the short resource's supply goes, the new bill (with the switch preferred) for the
  rest. This repeats until nothing is short (pass) or a short resource has no switch left
  (Unwinnable). When `Fallback.Instead` has no switch, a short deposit with a maker may be made
  instead (`Fallback.MakeInstead`, Sand from the Rock Crusher). When reaching the maker's tier
  takes some of the deposit itself (a bill of materials for that tier lists it), it switches only
  with some of it in reach; a tier 1 maker, like the Rock Crusher, can always be switched to.
- **Verdict.** `PreCheckResult`: whether winnable, the blocker (`Rare Earths: need 10, 9 in reach
  (13 fields, nearest 123 map cells)`, or `..., none within 327 map cells`), the preferences it
  ended with, the reach, and per needed resource a line with needed, in reach, field count, and the
  nearest field's distance. Every run report carries it, forced or not.

### The `check` command

`dotnet run --project src/Telaelus.Bots -- check [--seeds <list>] [--goal <goal>] [--prefer
<resource>]... [--radius <map cells>] [--planet <Starter|Barren|Ice>] [--json]` runs the pre-check
on each world seed (default `1-24`, in parallel) without playing it, for tuning how often deposits
appear and how much each field holds. It prints (`Run/PreCheckReport.cs`) how many worlds are
winnable, a line per world (verdict, tightest resource as in reach over needed, preferences), and
per resource how many worlds are short, the lowest and median ratio, and the three tightest worlds;
`--json` prints each world's verdict as JSON. The 24 default worlds take about 4 seconds. At the
current amounts every world passes the launch with plenty to spare (the tightest, Coal and Crude
Oil, have about 90 times the need in reach).

### Bot runs

`dotnet run --project src/Telaelus.Bots -c Release -- run [--seeds <list>] [--bot-seeds <list>]
[--goal <goal>] [--label <name>] [--max-hours <h>] [--threads <n>] [--planet <Starter|Barren|Ice>]
[--force] [--out <dir>]`

- `--seeds` (default `1-24`) and `--bot-seeds` (default `1`) are lists of ranges and commas
  (`1-24`, `3,7,10-12`; `Run/SeedList.cs`). Every world seed runs once with every bot seed. Each
  world is `WorldSettings.Generated(seed, planet)` with a 600 s day (a game's own start planet has a
  day of its size; space.md).
- `--planet` picks the planet whose rules make every world: `Starter` (Temperate, the default),
  `Barren`, or `Ice`. Each report records it (`Planet`), and the summary names it after the goal.
- `--goal` takes the goal syntax above (default `launch`); `--label` (letters, digits, `-`, `_`;
  default `run`) names the output folder and is recorded in every report; `--max-hours` (default
  10) ends a run as Timeout; `--threads` defaults to the processor count; `--force` plays a world the pre-check finds
  unwinnable (its report still carries the verdict); `--out` defaults to
  `test-output/bots/<yyyyMMdd-HHmmss>-<label>/` under the repo root.
- Runs are handed to the threads one at a time as each thread frees up (`Runner.RunAll`), so a
  slow world never waits queued behind another on a busy thread. The full run (`--seeds 1-24
  --max-hours 30 --threads 12`) takes about 2.5 minutes (152 s; the slowest worlds, 2 and 12,
  take a little over 2 minutes each). Twelve runs at once slow each other down: a world takes three
  to four times as long in the full run as alone (world 2: 131 s against 35 s), so compare
  speed-ups on single worlds run alone.
- The runner uses server garbage collection (`ServerGarbageCollection` in
  `Telaelus.Bots.csproj`): a heap per core, collected in parallel, so the runs do not all stop
  for one shared heap. Seeds 1 to 16 at once run 17% faster with it (82 s against 99 s), using
  about 1 GB against 600 MB, with a 2.5 GB spike at the start. Wall times vary with whatever else
  the machine is doing (one batch ran twice as slow and did not repeat), so run a batch twice
  before trusting its wall time: repeats on a quiet machine agree within about a percent.
- The console prints one line per run (seeds, outcome, game time, wall time, and the blocker for a
  Stalled or Unwinnable run), or past 100 runs a
  progress line every 5%, then the outcome counts and the summary's path. Exit code 0 when every
  run ends, 1 when any crashed, 2 for bad arguments.

**The run loop** (`Run/BotRun.cs`). A run first runs the pre-check; unless `RunSpec.Force` is set,
an unwinnable goal ends it at once as **Unwinnable**, at game time 0 with the pre-check's blocker.
Otherwise it makes the world, then steps it at 1/30 s, calling the
bot every `ThinkSeconds` (5 game seconds) with a budget of `ActionsPerThink` (5) world-changing
commands (placing, upgrading, demolishing, research, holds and queues, trucks, switching a
building on or off), and sooner when the player's walk ends (`ThinkWhenIdle`): the interval stops
at the step the walk ends on, so the player never stands idle waiting for the next think. A think
that comes early acts in proportion to the time since the last (`max(1, round(ActionsPerThink ×
elapsed / ThinkSeconds))`), so the bot acts no more often per game hour than at 1 s. Each think
charges the game seconds since the previous one (`BotContext.Elapsed`, a full interval before the
first) to its time-weighted counts: seconds waited on a resource (kept at 0.999 per second),
exploring, blocked storage, Plenty, switched-off load, building idle reasons, and the blocker's
seconds. A snapshot that falls inside an interval is taken on its own mark, with no think. Walking
and the harvest intent are free. `run --think-seconds <s>` sets another cadence for experiments,
with `ActionsPerThink` scaled to `max(1, round(s))` (`BotSettings.AtCadence`). Measured on 24 worlds
with 3 bot seeds each (2612112318-think-when-idle): 5 s with the early think played as well as
1 s (game time -0.16 h ± 0.20 per run, all 72 reaching launch) for 27% less think time; 5 s
without it was 0.39 h ± 0.14 per run slower, and 10 s with it saved no more think time and
blacked out 0.27 h more per run. A run ends **Reached** when the goal
is met, **Stalled** when neither the plan's progress, any milestone, the explored map cell
count, nor the running research's progress moves, no building is placed or upgraded, and no
wanted resource in storage (each counted up to its amount, `IBot.Gathered`) sets a new high of
its own since the last step or building (one input rising slowly is progress while Wood burned as
it comes in falls), for `StallMinutes` (60; a long search for a far deposit, a long
research on one lab, or a slow hand-harvested chain is not a stall; `Run/StallWatch.cs` decides
this from each think's `RunSignals`), **Timeout** at `--max-hours`, or **Crashed** on an exception (with the stack trace); one
run's crash never stops the others. `BotRun.Play` also takes a world factory, so tests hand it a
world prepared with the debug tools.

**Fair play.** The bot reads public sim state and acts only through public commands. It never
touches `Simulation.Debug` or `DebugTools`, which `FairPlayTests` checks in the assembly's
metadata. It sees only explored cells and discovered resources, places anywhere explored, and
walks (at the player's speed) to harvest, collect, and explore. It reads which walk region a fine
cell is in (`Simulation.WalkRegionOf`, 0 for cells no one can walk) to find crossings.

**Determinism and bot seeds** (`Bot/BotRandom.cs`). The sim has no randomness, and the bot's only
randomness is its bot seed, split into streams that each have their own `Random`, so a change to
one kind of choice does not reshuffle the others: **Ties** (placement spots and fields within 10%
of the best), **Order** (which of the first ready plan steps comes first), **Thresholds** (each
threshold setting scaled once per run by 0.75 to 1.25; `ShedLimit` and `StorageLookahead` rounded,
at least 1), **Explore** (near ties among frontier cells), and
**Research** (support projects). A world seed, bot seed, and commit always give the same run, and
runs share nothing, so parallel runs equal serial ones. Two comparisons follow: many bot seeds
compared by distribution, or the same pairs compared one to one. One bot seed of a world swings by
hours on unchanged code, so a bot change is judged on 24 worlds with 3 bot seeds each
(`--seeds 1-24 --bot-seeds 1-3`) by the paired mean and its standard error from `compare`, not by
any one run.

**The bot** (`Bot/PlannerBot*.cs`). `PlannerBot` plays to a goal from its **plan** (`Bot/Plan.cs`):
the goal's bill of materials with the bot's input preferences, as ordered steps (each needed
building, expanded by count, and each project, by tier, then dependency order). A step is done
when enough buildings stand at its level or above (higher levels count for lower ones). Progress
is steps done; once all are done, the goal bill's fraction in storage is added. The step worked
is kept while it stays ready; otherwise the Order stream picks among the first three ready ones.

Each think it runs its needs in order, each spending from the shared budget:

1. **Upkeep** (`PlannerBot.Upkeep.cs`): an extractor whose fields ran out ("No fields in range"
   for 60 s) is demolished, its refund and buffer coming back, unless a Forester stands within its
   work radius (its plot regrows after each cutting). A Forester that has no Lumber Camp beside it
   and no spot left where one could reach its plot is demolished too. An online Outpost that once
   had a building on its network and has served nothing for 5 minutes since (no building of its network but Relays, none being built within
   its hub reach plus a Small Hub's coverage, and no field in that reach of a deposit wanted this
   think or the last, beyond the network, or being saved as fuel) is demolished, and then each
   Relay that no online Outpost is reached through, one a think (none while an Outpost waits
   offline for its Relays). The next deposit beyond the network gets an Outpost beside it instead.
   Sand Collectors and Quarries need no such rule: Sand and mountainsides never run out. A fuel-burning provider the load
   does not need (removing it would still leave 30% of the remaining supply free) is switched off
   to save fuel, at most one a minute; a rested one is switched back on before any shedding or
   building for its type, and counts as supply when checking headroom. A fuel deposit whose own extractor costs it (Wood: a Lumber Camp costs 10) below that cost, or below what is
   wanted of it (capped at its storage: a Mine waiting on 25 Wood while burners eat every unit),
   while something burns it, with no extractor working or for 180 s, is **saved**: each think one
   more of its consumers is switched off and one more extractor for it is sought (through
   `PlaceExtractor`, so a field beyond the network has the network reach out to it); saving ends with that new extractor or once the
   stock is back above half its storage, and the switched-off buildings come back on. A provider
   switched off to save fuel counts as supply when checking headroom, as a rested one does. A fuel
   deposit wanted beyond its stock with no extractor of it working (Coal for Steel, harvested by
   hand) is **spared**: each think the first switched-on burner on Best that would burn it
   (providers first, then by id) is set to the other fuel it can burn with the most in storage, if
   that fuel holds 50 over what is held for it (its extractor's cost of it or what is wanted of it,
   capped at its storage, whichever is more). A moved burner goes back to Best, one a think, once
   the fuel it burns has run out (under 1 in storage) or is below what is held for it, or an
   extractor of the spared fuel works; one upgraded to a level that burns nothing is forgotten. Sparing switches nothing off.
2. **Capacity** (`PlannerBot.Capacity.cs`): for each type in Blackout, or in Brownout past
   `BrownoutToleranceMinutes` (2): fix a supply that fell first (wake a rested burner; get fuel to
   a burner "Waiting for fuel", collecting a buffer of it by hand; reconnect an offline provider),
   then **shed** idle consumers (a Research Lab with no project first, then by the latest plan
   step served, then id; a collector of only Plenty resources counts as idle; never a provider,
   hub, store, Depot, or anything needed now; an extractor is needed when something waits on what it
   works, a deep building's yield included), then build the type's provider when shedding cannot
   help or has happened `ShedLimit` (3) times in `ShedWindowMinutes` (10). Shed buildings are
   switched back on when needed and their draw fits what is free (no headroom: a generator for
   it may need what it makes), the first that fits, so one that does not fit holds up none behind
   it. When none fits, the capacity the first one lacks gets room: an idle consumer of it is shed
   by the same choice (not counted toward `ShedLimit`), and only with none left is the provider
   built (a switched-off building's draw is no demand, so no shortfall would build it). Before placing a consumer, the bot keeps
   `HeadroomFraction` (10%) of supply free, building a provider first when it would not. Water
   with no online spot for another pump (checked at most once a minute, over the pump's searches)
   raises a pump already standing instead: one level more on the oldest of the lowest level (a
   Pumping Station), researching that level first when it is
   locked and its research can start now (prerequisites done, fee paid or in stock; a fee short of
   what the Water is for could wait on it forever); with every pump at its top level, or its next level out of reach that way, a new
   pump's search reaches the network out. When that search finds no spot at all and the network
   is not reaching out to one, the bot works toward the next pump level anyway (its research's fee
   and prerequisites, such as Steelmaking for Powered Pumping's Steel) rather than explore for
   water that is not there. No new
   burning provider goes up while one of its type is out of fuel or switched off to save fuel: fuel
   is what is short, and another burner would starve beside it (a Water Wheel still may). Power
   comes from a Water Wheel first when an explored bank takes one (the river check); when the
   wheel then finds no spot it can place and the network is not reaching out to one, the bot
   forgets the river until the next check and builds the Burner Generator in the same think.
3. **Storage** (`Bot/StorageManager.cs`): the largest batch per resource (a cost, a fee, a
   recipe's inputs, the goal bill) over the next `StorageLookahead` (3) steps, and for a per-type
   resource a standing building's recipe takes, no less than what is wanted of it now (a Chemical
   Plant's Crude Oil, in no step's batch; not the launch's Rocket Fuel, wanted long before); when a limit is under it, the class store (or a Warehouse for Cargo). A Warehouse also comes when a wanted
   Cargo item is short and has no room for what its maker delivers in one cycle (the pool is full of
   finished parts; a maker of two Copper Wire a cycle cannot unload into room for one, and holds
   them, so it cannot start its Circuit recipe either). A
   step waiting on a batch that cannot fit is Blocked. A resource at its limit with nothing waiting on it is **Plenty**: no more makers,
   trucks, or hand trips for it.
4. **Hauling** (`PlannerBot.Hauling.cs`): collectors holding or working a resource the network
   does not carry (all before Material Transfer), that the plan needs and storage has room for,
   are wanted. Without a Depot the bot collects the fullest wanted buffer by hand once half full
   and builds one. With one, it buys a truck per `CollectorsPerTruck` (3) wanted collectors, and
   more whenever a wanted buffer sits "Full: waiting for pickup" with no truck on it, each at the
   Depot whose anchor has the most wanted collectors per truck; with every bay full, another
   Depot. An online Outpost with wanted collectors and no Depot of its own gets one in its
   coverage, nearer it than any other anchor, so its trucks unload at the Outpost.
5. **Research**: no project running and a planned one startable: start it.
6. **The next step**: do it if it can be done now; otherwise every missing resource becomes
   **demand** (`PlannerBot.Demand.cs`).
7. **Throughput**: with nothing above to act on, one more extractor or maker for the resource the
   plan has waited on longest (not Plenty, followed down its inputs), when affordable without
   starving the plan and every existing one is Working (and, for an untransferred deposit, the
   trucks keep up).

**Demand.** A made item needs a standing maker set to Hold it (`SetHold`, target what the plan
still needs) or `SetRecipe` for makers without a queue; a maker keeps its hold while that item is
short and takes up items no other maker is making first, except that a maker whose recipe waits
on an input it can make itself (an Electronics Works holding Circuits that waits for Copper Wire)
switches to that input first. A second maker comes only after the item
has waited `OverbuildMinutes` (5) with every maker busy. Inputs and fuel are demanded in turn
(fuel choices stay on Best, except while a fuel is spared, in upkeep). A raw deposit needs an online extractor working its nearest explored
field to the HQ, among the unworked fields the network already reaches (covered by an online anchor
or hub, or within an anchor's hub reach plus a hub's coverage while it has a free slot) when any
is known, since a nearer field that waits for an Outpost may wait on Steel this very deposit
supplies (Wood for Charcoal); while no extractor of it stands built and online (the first is not affordable
yet, or the network cannot reach the field until an Outpost and its Relays stand) the player
harvests it by hand, as long as something waits on it or it fills less than half its storage (past
that, the player is free for what is short). A kept field beyond the network is chosen again 30 s after it was chosen
(`RechooseSeconds`), so one in reach, or come in reach, is found. With every forest beyond the network (those at home cut out), a Forester goes up
in reach, one at a time, only on a spot where a Lumber Camp could also stand and reach its plot.
The camp goes up right after the Forester, while the plot is still growing, so later buildings do
not take its room; another Forester comes only once each standing one has its camp. **What the
player has seen** (`Bot/KnownWorld.cs`) is kept from the sim's `CellsRevealed` events rather than
searched for: per deposit, the fields in explored cells sorted by distance from the HQ, the
explored Sand cells, water cells (ShallowWater, DeepWater, or a river channel), and river cells
nearest the HQ first, and the frontier (unexplored cells next to explored ones). Every Forester's plot is known too, since it
is planted in a cell explored long before. A resource not yet found is **explored** for
(`Bot/Explorer.cs`), and so is Sand while a building that stands on Sand has no spot, and Water while one that
must face water has none: the player
heads for a frontier cell in the nearest ring from the HQ (within 10% of it), taking one near
where it stands so it follows the edge around, and only one beside explored ground it can walk
(one of its eight neighbours): fog seen only across a lake or lava is left alone, as a player
leaves it, while a shore cell touching dry ground is still taken; up to `MaxExploreRadius` (320 map cells), which
also covers a deposit whose known fields the network could not reach, since the way round to them
may lie farther out. The walk follows the route over explored map cells the player can walk (tested
at each cell's center, so rocks and trees count as well as terrain) to the frontier cell
(`Bot/MapRoute.cs`): to a waypoint 40 map cells along it while the route is longer, then to the
explored cell beside the frontier cell, from where its sight shows the strip beyond. A walked route
passes between two cells that touch only at a corner when at least one of the two cells beside that
corner can be walked, from the player's own cell on (a river running diagonally bars it, as it bars
the game's own paths). Only the step onto the target itself is free of this, since the player stops
short of it. It never aims into the fog, where a path search cannot arrive and so searches its whole
limit (and, cut short, may stop on a lake shore without a step taken). With no route it walks
straight at the cell. The walk goes on in legs while each leg leaves less of the route to go, up to
40 legs; a frontier cell the player stops short of without seeing is given up for good.

**Player tasks** (`Bot/PlannerBot.Tasks.cs`). Each think the passes propose what the player could
do: collecting a buffer by hand (priority 5), bootstrap harvesting for an unaffordable first
extractor (4), exploring for a deposit a step needs (3), harvesting a demanded deposit no online
extractor works yet (2), idle harvesting the wanted deposit shortest of its want (1), and exploring
for a field of a stopgap deposit while none is known (0). A player on a task keeps it; each think
only checks, in order, whether it ends:

1. **Emergency.** A Collect is proposed (fuel for a burner in a power shortfall, or a full buffer
   that stopped a building no truck reaches) and the task is not one: `emergency`.
2. **Work.** Filler (an idle harvest, a stopgap Explore, a Wander) gives way to anything above an
   idle harvest, and a Wander also to a stopgap Explore: `work`.
3. **Done.** A Harvest when no step wants its resource any more, or once the stock has covered the
   want for 30 s; a Collect when the buffer is empty; an Explore when no pass proposes the same
   Explore (its deposit found, or its step fallen back); a Wander after 1,500 new explored cells.
4. **Prevented.** `prevented: field gone`, `unreachable`, `storage full`, `building gone`,
   `cannot collect` (skipped), or `no frontier` (nothing left to explore within the radius).
5. **No progress.** 120 s for a Harvest (the field giving to the player in range, or the walk to it
   closing by a unit) and a Collect (the buffer emptying, or the walk closing); 600 s for an
   Explore or a Wander (new explored cells).
6. **Time limit.** 1,800 s on any task.

A prevented or no-progress task marks its way failed for 600 s: `harvest <deposit> #<field>`,
`collect #<building>`, `explore <deposit>`, or `wander`. A free player takes the first proposal by
priority, in the order proposed, that is not marked; with none it wanders (the explorer's frontier
from the HQ, as exploring does). A Harvest takes the workable field of its resource nearest the
player, not marked and not found unreachable, since what the player harvests reaches the stockpile
wherever it stands; extractors still take fields by distance from the HQ. A harvest consumers eat
as it lands (Smelters taking the Copper Ore) is still progress; the time limit bounds it. An
Explore marked `prevented: no frontier` tells its step the deposit is not to be found, which falls
back or stays the blocker. A collect the sim would serve from another building is skipped for 300 s; one
it would serve from a nearer field (the player stopped between the building and a field) walks
first to just outside the middle of the building's side farthest from that field. Collectors no truck can
reach (`NoTruckCanReach`: too far for one path search, or across water, as of each truck's last
search) are collected by hand. A
walk that stops short where one path search ends walks on from there while each leg gets at least
4 units nearer. One that gets no nearer (a band of rocks between) follows the route over explored
walkable map cells instead, in legs of up to 40 cells as exploring does, and is given up when there
is no route or a leg leaves no less of it.

**Crossings** (`Bot/Crossing.cs`, `PlannerBot.Crossing.cs`). Something the player cannot reach (a
frontier cell the explorer gave up, a field the harvest walk could not reach, a building a collect
walk could not reach) asks for a crossing toward it, one at a time. After the storage need, the
bot looks within `SearchRadius` (64 fine cells) of the player and of the target for every straight
span that starts beside a tile wholly in the player's walk region, is a valid bridge as the sim
judges it (a Straight river or ShallowWater under every tile, at most `MaxBridgeTiles`), and lands
on explored, walkable ground; the shortest per tile and direction. Each scores the distance from
the player to its near end plus from its far landing to the target, with 1000 added unless the
landing is in the target's own region. Spans are taken best first, and the first whose landing is
**cut off** is laid: one in another walk region at once; one in the player's own region only when
the sim's path search over explored ground (`FindPathTo`, the test the player's walk uses) from
its near tile finds no path to the landing, or one longer than the straight way plus
`DetourMargin` (30 map cells). At most `MaxDetourChecks` (8) such searches are made in one look.
(A river can always be walked round at its source, so both banks share a region however far away
the source is.) Short of the cost (12 Wood and 4 Stone a tile), it demands Wood and Stone;
otherwise it lays the bridge (milestone "Built Bridge"), the explorer tries again the frontier
cells it gave up within 48 map cells of the landing (the rest stay given up, so the bot does not
walk back to every lake shore near the HQ), and the unreachable fields and skipped collects are
all tried again. With no span, it looks again only once the explored cell count has grown. A
frontier cell given up within `BridgedRadius` (24 map cells) of where an earlier exploring bridge
was aimed asks for no crossing: that bridge did not reach it, and another beside it rarely will.

**Construction.** A building the bot places, or upgrades, builds for a few seconds first
(buildings.md), and the bot counts it as coming, not missing: a provider under construction
counts toward the supply `CapacityFits` checks (when it will be online once built), and
`FixSupply` waits for it rather than reaching the network out to it; while a hub builds, no
other hub or Relay is placed (`ExtendNetwork` waits, its reach is on the way); a maker under
construction counts as set to its item (it takes its hold once built) and is not read as starved
of an input; a Depot under construction is offline, so it is offered no trucks; and the bot never
switches off a building under construction. It waits through construction as it waits for
anything else.

**Building.** Locked buildings are unlocked first; a planned higher level upgrades a building one
level below when one stands. **Placement** (`Bot/Placement.cs`) searches explored cells outward
from a center (radii 30, 40, 60, 80 around the HQ; an extractor's work radius around its field),
keeping a one-cell clear ring free of buildings and fields and requiring the spot to be online,
with near ties picked by the Ties stream. It tries the facings South and East, and all four for a
building that must face water (the pumps). An extractor's spot must reach its field; since an
extractor shares its speed among every type in reach, a search beside a field first looks, online
only, for a spot reaching no other type it works (`PlaceRequest.Prefer`), then for any spot. One pass tests each candidate once and keeps two
results, the nearest spots off Sand and the nearest on any ground, each with its own 10% window
and at most 8 ties, and returns the off-Sand pick if there is one. Candidates are bucketed by whole
distance and each ring is sorted (distance, then x, z, facing) only when the search reaches it, so
a search that finds its spot near the center never sorts the rest. Widening around the same
center, the search skips the disc the smaller radius already tested (0 to 40, then 40 to 80, and
so on). When the only fit is offline, the bot reaches the
network out to it (`ExtendNetwork`), one step a think. When an online anchor whose hub reach
(plus a Small Hub's coverage) takes the target has a free slot, a Small Hub is placed within its
coverage of the target, where it would join an anchor (`WouldBeOnline`), clear of the target's
footprint and its one-cell ring so it never takes the spot it reaches out for. When every anchor
in reach is full, the bot first upgrades the hub nearest the target whose next level (unlocked by
tier) would cover it, a Medium Hub reaching 44 cells and a Large Hub 56. Failing that, it
researches the next Network Expansion, but only when its tier is unlocked and its fee can come
from fields the network reaches now: Expansion I takes Electric Motors, whose Rare Earths may lie
beyond it, so an Outpost goes first; and a locked tier waits on its unlock, which may wait on the
very building being reached for (world 23 once waited 14 hours for an Oil Well whose Plastic
Electronics needed for tier 3). Past every anchor (or with both Expansions done, locked, or out of
reach), it researches Outposts, places an Outpost within its coverage of the target
(it may stand offline while it builds), then Relays from the online Relay or anchor nearest the
Outpost, each nearer it than every one standing and within link reach, until one links it. When
no Relay can step straight toward the Outpost (a lake wider than a Relay's link),
the bot finds the shortest run of explored, buildable map cells from a cell the network reaches to
the Outpost (`Bot/MapRoute.cs` over buildable cells, breadth-first over 8 neighbours, past any
corner since Relays link by distance, worked out again whenever a Relay or anchor is added). A cell counts as reached within a Relay's search reach
(`LinkRadius - 10`, 170 units) of an online Relay or anchor, the margin the straight step keeps.
The next Relay goes within 10 units of the route's step, its farthest reached cell
(`RouteStep`, `PlaceOnRoute`), with no nearer-the-Outpost test: a route bending round a lake can
lead away from the Outpost in a straight line, and each Relay still widens the reached cells, so
the next route starts about 170 units further along and the chain walks around the obstacle.
(Seed 2 once aimed past the reached cells toward a cell 20 further on, and so searched along the
straight line into the same mud the straight step had failed on; its oil stayed stranded for 8 h.) When explored ground joins no route, it is looked for again at most every 30 s while
exploring reveals new ground; until
then the spot counts as having none, so an extractor moves on to its next field. A field with no buildable spot in reach even off the network (Mud all round) is given up for
good; one the network could not reach is tried again after 600 s. A field searched in a think
that found no online spot is not searched again that think (several passes demand the same
deposit, and while the network reaches out for it every pass would repeat the search). Across
thinks, an extractor search beside a field that found only an offline spot, while the network took
a step out toward it, is remembered with that spot (`_reachOuts`). While the network stands as it
did (the same count of online anchors, hubs, and Relays, and of hubs and Relays under
construction), the spot can still be placed, and less than 120 s have passed
(`ReachOutRetrySeconds`), the next think hands the spot straight to the network's next step
without searching. Reaching out often waits on a hub's cost or a research project, and the
repeated search took most think time: removing it cut think time on seeds 1, 2, 6, and 24 from
450 s to 159 s. A spot found in a think with no action left is **held** (`_heldSpots`, by building
key, field, and the request's center): the next search for the same key and field checks it with
`Placement.Fits` and returns it while it fits, for at most 60 s (`HeldSpotSeconds`), and placing
it drops the hold. The network's own searches (a Small Hub reaching out, an Outpost anchoring far
out, a Relay linking an Outpost or on the land route) hold their spots the same way, by type,
purpose, and center (`FindNetworkSpot`). `SpotSearches` counts the searches that do run. A building
on Sand searches beside the nearest seen Sand cells, and a building that must face water beside
the nearest seen water cells within 160 of the HQ (the pumps' widest radius), up to 12 cells at
least 3 map cells apart (`BesideSearches`), then beside up to 12 more seen water cells farther out
that touch land and lie where an online anchor or hub covers (`CoveredShores`: an Outpost's lake
shore), online spots only. With no water left to try within 160 (a spawn far from any lake), it
also searches beside the nearest seen shores farther out (`Shores`), offline spots too, so the
network reaches out to one (an Outpost and its Relays); with no water seen at all, it searches the
radii. Beside water, it looks for an online spot by every cell before reaching out to the
nearest within 160. A cell with no spot is skipped for good (a covered shore for 600 s, as its
network may grow), and one the network could not reach for 600 s. The Water Wheel
(facing a river) searches beside the seen river cells within 80 of the HQ, and only there
(`RiverSearches`; the radius in a world without fog); the power check that prefers it (a river
bank in reach takes one, checked at most once a minute) asks the same searches. The reach-out
memo covers a search with no field too (keyed -1), so a wheel whose bank the network is reaching
out to is not searched for again each think.

**Falling back** (`Bot/Fallback.cs`). When a raw resource that is only one option of a choice
(Coal for Steel's carbon and for fires) is not found within `MaxExploreRadius`, or its extractor has
had only fields beyond the network for `FallbackSearchMinutes` (20) (counting the thinks it waits
for its own cost without searching, as a Mine short of Wood does), and another option can be
sourced (after a wait beyond the network, only an option with a field the network reaches now, so
two fuels both beyond it never trade places), the bot adds that option to its preferences, records a milestone ("Coal to
Charcoal"), and re-plans. Failing that, a deposit with a maker is made instead
(`Fallback.MakeInstead`): when the plan does not make it already, the maker's tier and research
are open, and every input of its recipe (by the preferences) can be sourced and is not the deposit
itself, the bot adds it to `Made`, records a milestone ("Sand to Rock Crusher"), and re-plans. A
resource that is neither stays the blocker. Making a deposit is a stopgap (`EndStopgaps`, each
think): until a field of it lies where the network reaches, or a hub could from an anchor with a
free slot, the player explores for one while none is known, below every other task
(`ExploreForStopgaps`); once one does, the bot takes it out of `Made`
("Sand back to fields"), re-plans, and extracts it again, leaving its makers idle.
A fallback from a deposit lasts the same way (`EndFallbacks`, each think): once an unworked field
of the blocked deposit lies where the network reaches, or a hub could from an anchor with a free
slot, the bot takes the option out of its preferences (`InputPreferences.Without`), records a
milestone ("Charcoal back to Coal"), and re-plans; the 20 minutes beyond the network start again,
so it may fall back once more if those fields run out. Makers of the dropped option that make
nothing the plan uses (the Charcoal Kilns) are switched off, one per think, once the deposit keeps
up (an extractor of it working, not waited on for a minute), so a hold they keep cannot eat Wood
(`RestDroppedMakers`); one whose output the plan uses again (a second fallback to
Charcoal) is switched back on first.

**Deep sites** (`Bot/PlannerBot.Deep.cs`). From Tier 2 the bot works deposits with no live field
through the deep levels (the Deep Mine and Deep Well): a seen motherlode that yields the deposit
(`KnownWorld.Motherlodes`), or a seen worked-out cell of it (`KnownWorld.WorkedOut`). A site is a
`DeepSite`: its deep level, the deposit, its fine cells, and the seconds one unit takes there
(`MotherlodeDef.UnitSeconds`, or the deep level's `ProduceSeconds`).

- **A live field first.** Where an extractor or more throughput is wanted (`PlaceExtractor`,
  `ThroughputNeed`), an unworked live field the network reaches always wins. With none known, the
  player explores as before.
- **When a deep site pays.** When the nearest live field lies beyond the network, a site the
  network reaches is weighed against it by game hours to bring in what the plan still needs of the
  deposit (`RemainingNeed`: the deposit's share of the bill for the steps not done, plus the goal
  bill, less storage; never less than what is wanted now and not in storage). A deep site takes
  the deep level's research still to do, then one unit at a time (`DeepEstimate.DeepHours`). The
  field takes `OutpostSetupHours` (0.5), then the known fields within an Outpost's coverage of it,
  up to 4, each worked by one extractor of the best level unlocked (`DeepEstimate.FieldHours`). The
  site wins when it is no slower ("pays"). So a little Iron Ore comes from a motherlode at hand,
  and 2,000 from an Outpost that reaches four fields (1.6 h against 2.8 h).
- **When a deep site must.** With no live field of a deposit known for `FallbackSearchMinutes` of
  exploring, or no frontier left, the bot builds beside a known site of it (one the network
  reaches first, then the nearest) before any input switch ("must").
- **Placing.** The deep level goes where its footprint touches or borders the site, online, with no
  live field of its family in its work radius (it would work that field instead). The clear ring a
  building keeps (`Placement.ClearRing`) ignores a motherlode its family works. A site that has no
  such spot is left alone for `NoSpotSeconds` (first, a deep building already standing at a
  motherlode switches to the deposit, unless what it yields now is wanted and short:
  `SwitchStanding`), unless its own search found one offline that the network is reaching out to
  (another build reaching out earlier in the think does not count). The first deep building per
  deposit records a milestone ("Iron Ore from the Laterite motherlode", detail "pays" or "must").
- **In place.** An extractor whose fields ran out (idle "No fields in range" for 60 s), bordering a
  worked-out cell of a deposit the plan still needs, with no unworked live field of it the network
  reaches, is upgraded a level toward its deep level instead of demolished (`UpgradeTowardDeep`,
  from Tier 2).
- **Its yield.** A deep building on a motherlode yields the deposit it was placed for. After that,
  each `DeepSwitchMinutes` (60) of game time at most, it switches to the yield the plan still needs
  most and is not Plenty (`ManageDeepOutputs`, `SetOutputChoice`). `WorkedDeposits` counts it for
  that yield.

**Blocker.** The bot keeps a one-line description of what it is stuck on ("Copper Ore not found
within 8 map cells", "waiting for 40 Steel for Vault"). A step reached by upgrading waits for its
upgrade price, not the whole building's cost; storage plans for the same batch. A run that ends without reaching its goal
reports the description held for the most thinks since plan progress last moved, not the last
think's, which can be a passing dip in a stock.

**Metrics** (`Run/RunRecorder.cs`, `Run/RunReport.cs`). Outcome, game and wall seconds, seeds,
label, goal, drawn settings, and the commit; milestones (each discovery, building type and level
placed, project, tier, fallback, goal met) and the ended preferences; per capacity type the
Brownout and Blackout seconds, shortfalls by cause, sheds, seconds switched off, and providers
built for a shortfall or ahead; per resource the seconds Blocked and Plenty, and stores built;
idle building-seconds by status reason; player time walking, harvesting, collecting, and
standing; exploration (explored map cells, the farthest from the HQ, per deposit the fields known
and the nearest one's distance, explored cells every 30 game minutes, and seconds spent exploring,
in `Run/Exploration.cs`); bridges and bridge tiles built; commands and refused commands by kind (a refused command is a bot bug), a digest of the
command sequence; and `wallThinkSeconds`, `wallSimSeconds`, and `wallSnapshotSeconds` (wall time in
the bot's thinks, in stepping the sim, and in taking and writing snapshots and the task log, each
from its own stopwatch), with `wallPassSeconds`, the think time per pass by name
(`PlannerBot.PassSeconds`, timed around each of the 15 passes), and `spotSearches`, every
placement search by building, purpose (such as "supplies Water" or "reaches the network out"), and
outcome (found online, found offline, none), with its count and wall seconds, costliest first
(`Bot/SearchLog.cs`, counted in `Placement.Find` for every caller). These are the only numbers in a
report that vary from run to run, and are outside the digest.

**Snapshots** (`Run/Snapshots.cs`). Every run takes a snapshot on its first think, every 5 game
minutes after (`run --snapshot-minutes <n>` sets another interval), and when it ends (whatever the outcome), and the runner writes them as JSON
Lines (one compact object per line) to `runs/<world>-<bot>.snapshots.jsonl`. They let a run that
went wrong be read back instead of replayed with probes. Fields are counted in regions, where `R`
is the largest base work radius of any extractor level that works the field's type and distances run
from a building's center to the field's nearest edge (`inRange` and `worked` widen `R` by the reach
research part, though the bot never researches it):

| Region | A field is in it when |
|---|---|
| `hq` | within the HQ's coverage + `R` |
| `hqHubs` | within the HQ's hub reach + the Large Hub's coverage (56) + `R`: what hubs at the HQ could reach |
| `outposts` | within a built Outpost's hub reach + 56 + `R` |
| `inRange` | within the coverage of an online building that covers ground + `R`: an extractor placed in the network now could work it |
| `worked` | within the work radius (`Simulation.WorkRadius`) of a built extractor of its type, on or off |

Only generated chunks hold fields, so a region past them counts what is generated. A snapshot
holds `t` (game seconds), `tier`, `progress` and `steps`, `blocker`, `task` (the player's, such as
`Harvest Wood #812`), `research` (the active project and its seconds of work), `researched` (completed projects), `player` (`[x, z,
distance from the HQ]`), `explored`, `chunks`; `fields` (per region, per deposit, `[fields,
amount]`); `known` (per deposit, `[fields, amount]` of the fields the bot knows, which in fog are
those it has seen); `depleted` (per `hq`, `hqHubs`, `outposts` and `all`, per deposit, the fields seen at
an earlier snapshot and since worked out, Forester plots aside); `networks` (per anchor, such as
`HQ #1`, and `offline`, per building name, `{on, off, unbuilt, idle}`, `idle` counting idle
reasons); `capacity` (per type, `{supply, draw, maxSupply, maxDraw, state}`, the max being every
built provider's or consumer's full rate, switched off or not); `fuel` (per burner type, `{burning, out, seconds}`: how many fires burn
each fuel, how many are out, and the seconds left in all of them); `stock`, `cargo` (`[used, pool]`),
`trucks`; the sim's lifetime `gathered`, `made`, and `burned`; `plan` (`{preferred, made,
stopgaps}`: the inputs preferred, the deposits made from a recipe, and those made only until a
field is in reach); `wants` (the ten first wanted resources in plan order, each `[name, amount,
stock]`); `waiting` (the plan step being worked, `{step, batch, constructing}`: its batch as
`[amount, stock]` per resource, and every building under construction as `[count, longest seconds
left]` per name, or null with no step); `nearest` (per deposit the plan needs, `[distance from the
HQ, in reach]` of the nearest known workable field, none known writing no entry); and since the last
snapshot `commands` by kind and building type (`place Forester`, `demolish Outpost`, or the kind
alone for one with no building, such as `research`), `refused` by kind, `demolished` by reason
(`fields ran out`, `no room to cut its plot`, `serves nothing`, `links no Outpost`), and
`capacityEvents` (per type, the five shortfall, shed, and provider counts in the order of the
report's capacity metrics); and `failed` (each way the player's tasks marked failed, with the game
seconds left on its mark). The report keeps the list in memory (`RunReport.Snapshots`) but does
not serialize it.

**Task log.** Each run also writes `runs/<world>-<bot>.tasks.jsonl`: a line each time the player's
task starts, `{t, task, for, by, player, explored}`, and a line when it ends, the same fields for
the ended task plus `ended`, why (`done`, `prevented: <why>`, `no progress`, `time limit`,
`emergency`, `work`). `task` names it as a snapshot does (`Harvest Wood #812`, `Explore for Sand`,
`Wander`, `Idle` with none), `for` is its purpose (`explore for Crude Oil`, `harvest Stone
(bootstrap)`, `explore for Sand (stopgap)`, `nothing else to do`), `by` the pass that proposed it
(`Explore`, `HandHarvest`, `PlaceExtractor`, `IdlePlayer`, `ExploreForStopgaps`,
`CollectFuelByHand`, `CollectByHand`, `ChooseTask` for a Wander), `player` its `[x, z]`, and
`explored` the explored cells then.
The report keeps it in memory (`RunReport.Tasks`).

**Save.** Each run whose sim is readable (all but an Unwinnable world, which never starts, and a
crash whose sim will not save) ends by writing `runs/<world>-<bot>.save`: an ordinary save
(`BotRun.SaveOf`), its header filled as the game fills it but with the run's commit as the game
version and the run's game seconds as the play time, and no presentation part. The report keeps it
in memory (`RunReport.Save`). It lets a finished run be drawn (`--map --save` in the survey, with
`--trail` on its snapshots; see world-generation.md), measured (`explored --save`), or opened in
the game: copy it into the game's saves folder (`%APPDATA%/Godot/app_userdata/Telaelus/saves`),
where the load list shows it under its file name, with the default zoom and no pins. Seed 2's
30-hour run left a 224 KB save, against 1.5 MB of snapshots.

**Output** (`Run/Runner.cs`, `Run/Summary.cs`). `runs/<world>-<bot>.json`,
`runs/<world>-<bot>.snapshots.jsonl`, `runs/<world>-<bot>.tasks.jsonl`, and `runs/<world>-<bot>.save` per run, and
`summary.json` and `summary.md`: outcome counts, the wall time over all runs in thinks, sim, and
snapshots with each one's share (also the batch's last console line, so a slowdown shows at once),
then the five passes that took the most think time with their shares and the three costliest
spot searches over all runs, with each Unwinnable run's blocker, each Stalled
run's blocker (grouped when many) and each crash's first line, fallbacks, refused commands, and per milestone the runs that
reached it with mean, standard deviation, 95% confidence interval, median, 10th and 90th
percentiles; Brownout and Blackout time per type; the ten largest idle reasons; storage Blocked
time; and exploration (explored cells, farthest, nearest field per deposit, exploring time, and
bridges built). The statistics leave out Unwinnable runs, which never played.
`explored --save <name or path>` measures a save's exploration the same way, to compare a bot run
with a player's game (a save's nearest fields leave out fields already worked out). With several worlds and several bot seeds, it repeats per world seed.

**Compare** (`Run/Compare.cs`). `compare <baseline dir> <run dir>` reads two batch folders' run
reports and prints markdown: a row per run both hold (outcome and game hours in each, the change,
and blackout hours); totals over those runs (outcomes, total game time, total blackout, median, and
think time when every report has it); the **paired change**, the mean change in game time over the
runs that reached the goal in both with its standard error, how many got faster or slower (by more
than 0.005 h), and how many played exactly as before (the same command digest); **by world**, when
any world was played with more than one bot seed, each world's mean game time in each batch, the
change, and how many runs missed the goal; the runs whose **outcome changed**; and per run the
milestones that moved more than half an hour or appear in only one. Runs in only one
batch are listed and left out of the totals. It writes nothing.

### The `ai-bench` command

`dotnet run --project src/Telaelus.Bots -c Release -- ai-bench [--ships 30] [--seconds 120]
[--seed 1] [--armed] [--baseline <file>] [--out <file>]` measures what the space AI costs
(`Space/AiBench.cs`; "AI ships" in space.md), engine-free and repeatable:

- It makes a system of the seed with the player's Scout in open space flying a weave at 250 m/s,
  spawns patrols of 3 Patrol ships (the last one smaller when the count does not divide) 1.5 to
  3.5 km round it, provokes the first patrol as a ram would (without `--armed` the Patrol's guns
  are taken away, so the grudge is a flight; with it, a dogfight with the gunners firing), steps 2 s to warm up, then steps the time asked
  for with `AiStats.Timing` on.
- It prints each layer's (senses, tree, pilot, gunner, rays, and the total) average, 99th percentile, and
  largest microseconds per sim tick, the tree ticks with their average and most node visits, and
  whether the total's average is within the budget (500 µs, `BudgetMicros`). It writes the
  result as JSON to `--out`, or `test-output/ai-bench/<yyyyMMdd-HHmmss>.json`.
- With `--baseline` (an earlier result's JSON) it prints the change beside each average and flags
  each layer more than 20% and more than 1 µs slower (`Slower`); any flagged layer makes the exit
  code 1.
- As of Lasers, in Release on the development laptop at 30 ships for 120 s: unarmed, 23.4 µs a
  tick on average (83.7 at the 99th percentile) and 6.1 node visits per tree tick (10 at most);
  armed, 20.5 µs (70.2), the gunner 0.3 of it, and 6.5 node visits (16 at most).

Its tests (`AiBenchTests`): a short bench timing every layer and its JSON round-tripping; `Slower`
flagging only layers over both the share and the floor.

## AI arena

### Teams and the setup (`Arena`, in the sim)

Every AI ship has a team (`Team`; space.md, "Teams"), and a grudge may name any ship. `Arena.Place`
sets up one fight round a point: two new teams of armed Patrol ships (up to 3 a side, a patrol's
slots), or a single Scout flown by the same AI as the first side, placed 3 km apart
(`Separation`) on a random line, each side at a random heading moving at the combat speed, made
enemies at once (`SetHostile`). Each ship's random stream comes from the fight's seed, its side,
and its slot, so the same seed places and flies the same fight in any system. `ArenaTeams.Parse`
reads "2v2", "1v3", "scoutv2", or "chase"; `Arena.FightSeed(arenaSeed, number)` is fight
`number`'s seed.

**The chase** (`--teams chase`, `ArenaTeams.ChaseTeams`) asks whether a player can follow a
patrol, with a stand-in for the player: one Patrol (the first side, which `--set` changes) and a
Scout 500 m behind it on the same heading, 30 m/s faster (`ChaseDistance`, `ChaseClosing`), flown
by the AI with a person's limits (`AiSettings.Pursuer`): it sees the target's velocity a quarter
second late (`reaction`, a smoothed lag) with no acceleration term in its lead, and turns at 70% of
its rate at most. Its lead turn is still fed forward: without it the pursuer hit 1.5% of its
shots and held the tail 29% of the time, far below a person flying by eye. It keeps its own
station behind the Patrol as Pursue does, which is what matching speed (F) gives a player.

### The `ai-arena` command

`dotnet run --project src/Telaelus.Bots -c Release -- ai-arena [--teams 2v2] [--fights 200]
[--seed 1] [--scout] [--set <name>=<value>]... [--plain] [--trails] [--baseline <summary.json>] [--checks]
[--label <name>] [--out <dir>]` (`Space/AiArena.cs`):

- **A fight** is a fresh system of the fight's seed, the fight placed just above Field A's rock box
  (`Arena.FieldSpot`, in the start system of the fight's seed as a server seed) and the player's
  Scout parked 40 km away (`ParkDistance`, so no generated patrol wakes), stepped until one side is
  destroyed or 5 minutes pass (`MaxSeconds`). Fights run in parallel, each its own system, so a run
  is the same however many threads it gets.
- **`--set`** changes a named AI number for the first team only (`AiSettings`; space.md):
  `aimError`, `fireCone`, `aimSeconds`, `combatSpeed`, `standoff`, `passOffset`, `jink`,
  `jinkSeconds`, `commitSeconds`, `fleeHull`, `leadNose`, `maxTurn`, `turnSpeed`, `pullSeconds`,
  `minRange`, `gunRange`, `breakSeconds`, `separation`, `stuckSeconds`, `stuckNose`, `turnEffort`,
  `hardBreakSeconds`, `hardBreakCooldown`, `extendSeconds`, `reaction`, `feedForward`. `--set help`
  lists them with their defaults. Each ship flies its own personality round these (space.md,
  "Teams and the AI's settings"); **`--plain`** turns that off, every ship on the numbers as set.
- **A side is out** when every ship of it is destroyed or fleeing (`ArenaFight.Winner`,
  `Arena.InFight`): a ship that flees below 30% hull is driven off, and a fight with one would
  otherwise end only in a tail chase to the time limit.
- **Output** goes to `test-output/arena/<yyyyMMdd-HHmmss>-<label>/` (or `--out`): `summary.md` (a
  table of the measures, each side's and overall, with the correct range and whether it held),
  `summary.json`, and `fights.jsonl` (each fight's seed, winner, length, stalemate, and each side's
  counts). With `--baseline` (an earlier `summary.json`) the table shows the baseline beside each
  measure and marks any that moved past its tolerance; that, or a failed check, makes the exit code
  1.

### The measures

Each measure, the range a correct fight keeps it in, and how far it may move from a baseline. The
ranges were set from Dogfight's runs (below) and are held.

| Measure | Correct | Tolerance |
|---|---|---|
| Win share (each side) | 40% to 60% each, between identical teams | 0.1 |
| Flips: ticks at or above the combat speed with the nose more than 90° off the velocity, not within 5 s of a collision (a bounce turns the velocity) | 0 | 0 |
| Branch changes per ship-second | under 1 | 0.1 |
| Neutral share of the time (also Defensive, Offensive, and Turning, reported) | under 50% | 0.1 |
| Hit rate overall, by the shooter's situation, and on an evading target or a steady one (reported) | | 0.05 |
| Shots and hits taken per ship-minute | | 10, 2 |
| Time to kill, median and longest | 99% of fights within the 5 minute limit | 15 s, 60 s |
| Stalemates: 60 s with no hits while both sides fight | under 5% of fights | 0.05 |
| Rock and ship collisions per fight | rare: under 0.5 | 0.25 |
| Lowest speed in a Fight branch, after the first 5 s and not within 5 s of Turning or a collision | at or above 140 m/s (the combat speed less 10) | 20 |
| On the tail share: time a side's ships are within 1 km behind their target with the nose within 5° of the lead (`TailDistance`, `TailNose`; reported) | | 0.05 |
| The chase only: the pursuer's on the tail share | at least 30% | 0.05 |
| The chase only: the pursuer kills the Patrol within 60 s (`ChaseKillSeconds`) | over 50% of fights | 0.1 |
| The chase only: the pursuer's time to kill, median (reported) | | 15 s |

A hit's situation is the shooter's at the hit (the bolt flew up to 1.5 s). Shots at an evading or
a steady target count only from behind (the shooter within 90° of the target's tail); a shot is
"at an evading target" when its target's goal was Evade as it fired. Both hit-rate splits are
reported only: with a lead that bends with the target's turn a head-on pass hits as often as a
shot from behind, and a ship attacked from behind is nearly always evading, so the steady shots
are mostly a wingmate's other fight; the `hardBreakSeconds` check asks whether evading works
instead.

### Direction checks

`--checks` runs the fights once as they are, then once per standard check
(`ArenaCheck.Standard`) with its setting on the first team, and reports whether the first team's
measure moved the expected way (`checks.md`): `aimError=0` raises its win share; `commitSeconds=0`
raises its branch changes; `fireCone=0.5` lowers its shots; `turnEffort=1` raises its win share
(it out-turns a team held to 40%); `hardBreakSeconds=0` raises the hits it takes; `gunRange=400`
lowers its shots. With `--teams chase` the checks are `ArenaCheck.Chase`, on the Patrol:
`turnEffort=1` and `extendSeconds=0` each lower the pursuer's time on the tail, and
`hardBreakSeconds=0` raises the hits the Patrol takes. A setting that moves nothing is usually a
setting nothing reads. (Dogfight's `jink=1.2` and `turnSpeed=150` checks stopped moving their
measures once the pilot turned at 40%, and were replaced.)

### Trails

With `--trails`, each fight is drawn from above (the field's plane) as `trails/<fight>.png`
(`Telaelus.Imaging`'s `Png`, shared with the survey's maps): each ship's path in its side's color
(blue first, red second), fainter with age, its start as a dot, bolt hits as orange dots, a
destroyed ship's last place as a cross, rocks in grey, a scale bar, and the fight's number,
teams, outcome, and length. A lufbery shows as two tight circles; a flip as a sharp hook.

### Watching a fight in the game

The scenario command `spawnFight` (testing.md) places the arena's fight of an arena seed and fight
number 2 km ahead of the player's ship (which no side holds a grudge against); its ships' markers
are in their team's color. With `ride: true` the camera rides along with the first side's first
ship, its AI's situation and branch on the ride panel, and moves on to its killer when it is
destroyed; Tab steps through the ships in range (space.md, "Riding along").

### As of Dogfight Tuning: a patrol can be followed

The runs that set the ranges (seed 1, Release, personality on, 200 fights each, 5-minute limit),
with the pilot turning at 40% of its rate (space.md, "The pilot's effort"):

| Setup | Wins (first, second) | Ended | Median kill | Stalemates | Flips | Rock, ship collisions a fight |
|---|---|---|---|---|---|---|
| 1v1 | 47%, 53% | 100% | 38 s | 0% | 0 | 0.03, 0 |
| 2v2 | 45.5%, 54% | 99.5% | 96 s | 1.5% | 0 | 0.41, 0.01 |
| scoutv1 (the Scout first) | 71%, 29% | 100% | 36 s | 0% | 0 | 0.21, 0.02 |
| scoutv2 | 0.5%, 99.5% | 100% | 48 s | 0% | 0 | 0.33, 0 |
| chase (the Patrol first) | 1%, 98% | 99% | 79 s | 3.5% | 0 | 0.36, 0 |

Dogfight's three misses are met: 1v1 stalemates fell from 10% to none, 99.5% of 2v2 fights end
(was 96%), and identical teams stay within 40% to 60%. The Scout's edge was its turn rate, so at
40% it wins 71% of `scoutv1` (was 98%) and a pair of Patrols beats it (`scoutv2`, was even); the
chase replaces both as the measure of the player's side. In the chase the pursuer holds the tail
89% of the time (76% against a full-rate Patrol), but kills the Patrol within 60 s in only 27% of
chases (median 79 s), short of "most": a Patrol takes 20 hits and a pursuer a quarter second late
lands 5% of its shots (0.15 s late, 61% within 60 s; 0.1 s, 86%). Following is no longer the
limit; aiming by eye is (the HUD has no lead marker).

Every check held: in 2v2, `turnEffort=1` won 77% against 45.5% and `hardBreakSeconds=0` was hit
8.5 times a ship-minute against 7.8; in the chase, `turnEffort=1` cut the pursuer's time on the
tail from 89% to 76%, `extendSeconds=0` to 87.6%, and `hardBreakSeconds=0` doubled the hits the
Patrol took (18.6 against 9.7). An armed `ai-bench` costs 39 µs a sim tick for 30 ships (35 µs
before; the pilot's blocked-path ray is most of the rise), well within the 500 µs budget.

### As of Ship Scale: bigger, slower ships

Ships flew at half speed and grew (the Patrol 23 x 6 x 23 m, the Scout 16 x 4.5 x 16 m; space.md).
At the old 0.75° aim error the AI hit 90% of its shots in 1v1 and the median kill fell to 24 s.
Sweeping the aim error for both teams (100 fights each): 3.5° hit 44% with a 30 s median kill,
5° hit 25% with 38 s. The aim error is now 5°, which keeps a fight's pace where it was (11 hits
taken a ship-minute against 11.4 before) while the bigger targets are hit more often (25% against
18%). Wingmates' separation stayed at 150 m (250 m raised the ship collisions).

| Setup | Wins (first, second) | Ended | Median kill | Stalemates | Flips | Rock, ship collisions a fight |
|---|---|---|---|---|---|---|
| 1v1 | 47.5%, 52.5% | 100% | 38 s | 0.5% | 0 | 0.03, 0 |
| 2v2 | 46%, 52.5% | 98.5% | 76 s | 2% | 0 | 0.23, 0.44 |
| scoutv1 (the Scout first) | 76%, 24% | 100% | 38 s | 0% | 0 | 0.18, 0 |
| scoutv2 | 0%, 100% | 100% | 87 s | 0% | 0 | 0.34, 0.04 |
| chase (the Patrol first) | 0%, 100% | 100% | 19.5 s | 0% | 0 | 0.02, 0 |

The chase is the change that matters for the player's side: the pursuer holds the tail 76% of the
time and kills the Patrol within 60 s in every chase (median 19.5 s; was 27% of chases).

Not every check holds. `hardBreakSeconds=0` now takes fewer hits, not more, in 1v1 (9.8 against
11.5 a ship-minute), 2v2 (8.0 against 9.3), and the chase (27.2 against 41.8): a ship rolling into
a hard break shows the shooter its 23 m wing face instead of its 6 m edge, and the hull box is the
hit area, so the break that once spoiled the aim now offers a bigger target. In 2v2 `turnEffort=1`
won 35% against 46% (it held in 1v1, 77.5% against 47.5%), and 98.5% of 2v2 fights ended within
the limit (the check asks 99%). `aimError=0` still wins more in both, and the chase's
`turnEffort=1` and `extendSeconds=0` checks hold. An armed `ai-bench` costs 29 µs a sim tick for
30 ships.

## Related

- buildings.md, research.md, resources.md (the definitions it reads); testing.md; builds.md (the
  workflow runs its tests).
