# Balance Bots

- Status: Implemented
- Id: 2612041957-balance-bots

## Summary

Adds a `run` command to `src/Telaelus.Bots`: a headless runner that plays the sim with bots, many
at once, with no Godot and no UI. A run is a world seed and a bot seed: the world seed fixes the
world, and the bot seed fixes the bot's choices among equally good options, so one world can be
played thousands of different ways and any one of them replayed exactly. Each bot plays through the same public
commands a player has (walking, harvesting, placing, research, crafting, trucks) toward a goal,
by default launching a ship. Each run writes a report of when each milestone was reached, where
time was lost (blackouts, full storage, idle buildings by reason), and how it ended. A summary
gathers the runs into per-milestone medians and spreads, so the effect of a balance change can be
measured across dozens of playthroughs in about a quarter of an hour.

## Motivation

- Balance changes (TODO.md lists a dozen: extractor speeds, power draws, field sizes, research
  placement) are judged today by playing for hours. A bot cannot tell whether the game is fun,
  but it can tell whether a change makes the launch 30% slower, makes a tier unreachable on some
  seeds, or leaves Smelters waiting for Coal most of the game.
- The sim is ready for it: it is engine-free, has no randomness (a seed fixes the world), and its
  every player action is a public command. Measured headless, `DemoTown` (30 buildings) steps one
  game day (18,000 ticks) in 0.27 s, about 2,190 times realtime, and 24 towns run a day each in
  1.56 s on 12 cores. A playthrough of several game hours takes seconds.
- This is the base for A/B comparison (a later changeset), in two forms: many bot seeds on one
  world before and after a change, comparing averages; or the same world and bot seed pairs on
  both sides, compared pair by pair.

## Design

### Usage

`dotnet run --project src/Telaelus.Bots -c Release -- run [--seeds <list>] [--bot-seeds <list>]
[--goal <goal>] [--label <name>] [--max-hours <h>] [--threads <n>] [--timeline] [--out <dir>]`

- `--seeds`: a list of world seeds, as ranges and commas (`1-24`, `3,7,10-12`); default `1-24`.
  Each world is `WorldSettings.Generated(seed)`, the Starter planet, as New Game makes.
- `--bot-seeds`: a list of bot seeds in the same form; default `1`. Every world seed runs once
  with every bot seed, so `--seeds 7 --bot-seeds 1-5000` is 5,000 runs on one world and
  `--seeds 1-24 --bot-seeds 1-5` is 120 runs.
- `--goal`: the goal syntax from the bill-of-materials changeset (bots.md); default `launch`.
- `--label`: names the output folder and is recorded in every report (`baseline`, `mine-speed`).
- `--max-hours`: game hours before a run ends as Timeout; default 10.
- `--threads`: runs at once; default the processor count.
- `--timeline`: also record each run's timeline (Metrics, below). It is off by default because a
  timeline is most of a report's size, which matters at thousands of runs.
- `--out`: the output folder; default `test-output/bots/<yyyyMMdd-HHmmss>-<label>/` under the
  repo root.
- Console output is one line per finished run (world seed, bot seed, outcome, game time, wall
  time), or, past 100 runs, a progress line every 5% instead; then the summary's outcome counts
  and its path.
- Exit code 0 when every run ends (whatever the outcome), 1 when any run crashed, 2 for bad
  arguments.

### The run loop

- A run makes the world, then steps it at the game's fixed step (1/30 s), calling the bot every
  `ThinkSeconds` (1 game second). Between thinks the sim runs on whatever the bot set: its
  harvest intent and its walk.
- Each think the bot may issue at most `ActionsPerThink` (1) commands that change the world
  (placing, upgrading, destroying, research, queue and hold changes, buying trucks, switching a
  building). Walking and the harvest intent are not counted. This keeps the bot near a player's
  pace rather than building a base in one tick. Both values are bot settings, recorded in the
  report.
- A run ends when the goal is met (**Reached**), when no milestone is reached and the plan makes
  no progress for `StallMinutes` (60 game minutes; exploring new ground and a running research
  count as progress; **Stalled**, with the bot's blocker, below),
  at `--max-hours` (**Timeout**), or on an exception (**Crashed**, with the stack trace). A
  crash in one run never stops the others.

### Fair play

- The bot reads the sim's public state and acts only through its public commands, as the
  presentation does. It never calls `Simulation.Debug`; a test enforces this (Verification).
- It reads only what a player could see: fields, terrain, and features in explored map cells
  (`IsExplored`), and discovered resources (`IsDiscovered`). Unexplored cells are unknown to it.
- It may place anywhere explored without walking there, as the player can with the camera, but
  it walks to harvest, to collect from buffers, and to explore, at the player's speed.

### Determinism and bot seeds

- The sim has no randomness. The bot's only randomness comes from its bot seed; it uses no other
  source (no `Random.Shared`, clock, or thread timing), and it never iterates a hash set or
  dictionary keyed by object reference. So a world seed, a bot seed, and a commit always give the
  same run, move for move, and any run in a report can be replayed exactly to debug it.
- Runs share nothing: each has its own `Simulation` and bot, so running in parallel gives the same
  reports as running one at a time.

**What a bot seed varies.** Only choices where a player could reasonably go either way; never
whether the bot does something sensible. Each kind of choice draws from its **own stream**, a
`Random` made from the bot seed and the stream's fixed number, so that a change that affects one
kind of choice does not reshuffle the others:

| Stream | Varies |
|---|---|
| Ties | Among candidates within 10% of the best by the need's measure (placement spots by distance, fields by distance, providers by cost), which one is taken, rather than always the first. |
| Order | When several plan steps are ready at once (their makers and inputs in hand), which comes first. Prerequisites always come first. |
| Thresholds | Each threshold is scaled once per run by a factor drawn from 0.75 to 1.25: `OverbuildMinutes`, the half-full buffer that triggers hand collection, trucks per collector, `HeadroomFraction`, `ShedLimit` (rounded, at least 1), `ShedWindowMinutes`, `BrownoutToleranceMinutes`, and `StorageLookahead` (rounded, at least 1). So some bot seeds lean toward switching things off and others toward building supply, and some build storage further ahead than others. |
| Explore | The direction the exploring ring starts from and turns, and which of the frontier cells within 10% of the nearest it walks to. |
| Research | Which support project (Material Transfer, Advanced Material Transfer) is started when both are startable, and whether one is started before a planned project whose fee is nearly in storage. |

Within each stream, choices draw in the order the bot makes them. A balance change that alters
what the bot sees (a building finishing sooner, say) can change how many draws come before a
later choice, so on the changed commit the same bot seed may diverge from its old game once the
change first shows. The separate streams keep that divergence to the kind of choice the change
touches.

**Two ways to compare.** These are for the later comparison changeset, and the run reports carry
what each needs:

- **By distribution**: many bot seeds on one world (or several), before and after a change,
  comparing averages and spreads. This answers "how does this change play across many players
  on this world", and divergence does not matter.
- **Pair by pair**: the same world and bot seed pairs on both commits, compared run by run. Until
  the change first shows, both runs are identical, so the difference is due to the change; it
  needs far fewer runs to show a small effect.

**Scale.** At the measured 2,190 times realtime, a launch run of 4 to 6 game hours is about 7 to
10 seconds of one core, plus the bot's own thinking. 5,000 runs on 12 cores is then roughly an
hour; 500 runs about five minutes. (Measured, runs were far slower: see Results.)

### The bot

One bot, `PlannerBot`, plays to a goal using the bill of materials (bots.md). Its plan is the
goal's closure as an ordered list of **steps**: each needed building (in tier, then
dependency order: a building comes after the makers of its cost's items) and each needed project
(prerequisites first). The closure is worked out with the bot's own input preferences, which
start empty (every choice on its first option, so Coal) and change only as the bot falls back
(Falling back, below); a change re-plans, keeping the steps already done. The plan's progress is the number of steps done. Each think it walks a
fixed list of **needs**, top to bottom, and acts on the first one it can make progress on:

1. **Capacity**: a capacity type in Blackout, or in Brownout past its tolerance, or a planned
   building whose draw would not fit (supply less demand under its draw, less the headroom kept):
   worked as in Capacity shortfalls, below.
2. **Storage**: a resource whose limit (or the Cargo pool's free room, for a Cargo resource) is
   under its largest batch in the next `StorageLookahead` (3) plan steps: build its class store
   (Stockyard, Tank Farm, Vault, or Warehouse). Worked as in Storage and plenty, below; a
   resource being full is never a reason to build storage.
3. **Hauling**: before Material Transfer is complete, keep a Depot online with one truck per three
   **wanted collectors** (rounded up, up to its four bays; a second Depot past twelve): collectors
   holding or working a resource the plan still needs and storage has room for, so collectors of
   a Plenty resource buy no trucks. Until the first Depot stands, the bot walks to the fullest
   wanted buffer and collects it by hand when it is at least half full. Titanium Ore, Rare Earths,
   Uranium Ore, and Crystals always need trucks.
4. **Research**: no project running and a planned project startable (its fee in storage): start
   it. Material Transfer and Advanced Material Transfer are started when no planned project is
   startable. A Research Lab is a planned building whenever a project is planned.
5. **The next step**: the first plan step not done. If it can be done now (unlocked, affordable,
   a spot found), do it. Otherwise each missing resource becomes **demand**, worked as below.
6. **Throughput**: with nothing above to do, add one more maker for the resource the plan has
   waited on longest (the bottleneck), when it can afford one. A Plenty resource is never the
   bottleneck.

**Storage and plenty.** Storage only has to hold what is spent at once, not what is spent in
all, the same rule the bill of materials uses (bots.md):

- **A batch** is an amount that must sit in storage together: a building's cost, a research
  fee, one cycle's recipe inputs, or the goal's bill (the launch bill). A resource's **largest
  upcoming batch** is the largest of these over the next `StorageLookahead` plan steps, for
  per-type resources by amount and for the Cargo pool by the Cargo of the whole batch.
- **Building storage**: only when a limit is under the largest upcoming batch, the fewest class
  stores (or Warehouses) that lift it there. A step that waits because its batch cannot fit is
  **Blocked** (Metrics, below).
- **Plenty**: a resource at its limit (no room for one more unit) with no step waiting on it is
  Plenty. Production is ahead of use, which is good. While a resource is Plenty, the bot builds
  no more of its extractors or makers, buys no trucks for it, and makes no hand trips for it.
  Its idle collectors cost nothing (trucks already skip loads storage cannot take, buildings.md),
  but an idle powered one (a Lumber Mill whose Wood is Plenty) still holds its draw, so it is a
  shedding candidate (Capacity shortfalls, below). Made items reach Plenty less often because
  makers on Hold stop at their target.
- A resource stops being Plenty as soon as it falls below its limit.

**Capacity shortfalls.** A consumer reserves its whole draw while switched on and online,
working or idle (buildings.md, Capacity), so a base run on Hold has many idle consumers holding
capacity. Building a provider is not always the answer, and in a Blackout it can deadlock (the
provider's cost may need a powered maker). For each capacity type (Power, Water, Sand, in
`CapacityType` order), the bot works a shortfall in this order:

1. **Find the cause.** If supply has fallen rather than demand risen, it fixes the supply: a
   fuel-burning provider "Waiting for fuel" makes its chosen fuel the top demand (the bot collects
   it by hand from a buffer if one holds any), and a provider offline puts its hub back in reach
   (Network, below). A second provider is not built for a supply problem.
2. **Shed idle load** (free and instant). It switches off (`SetBuildingEnabled`) switched-on
   consumers of the type that are idle (`BuildingStatusOf`: Idle) and in no chain of the current
   plan step, one per action, in this order: a Research Lab with no project running, then the
   rest from the latest plan step they serve to the earliest, ties by id. A powered collector
   whose resources are all Plenty counts as idle and serving no step. It never switches off a
   provider, a hub, a storage building, or anything the current step needs. It stops once the type
   reads Normal. It keeps a list of what it switched off, and switches each back on (as a demand
   action) when that building is needed again and the type has room for its draw.
3. **Build supply** (permanent): when shedding cannot bring the type back to Normal, or the bot
   has shed load for the type `ShedLimit` times (3) within `ShedWindowMinutes` (10 game minutes),
   which means the base has outgrown its supply rather than hit a spike. It builds the type's
   provider (Power: Burner Generator; Water: Water Pump beside water; Sand: Sand Collector on sand,
   else a Rock Crusher once tier 2 is open). While in a Blackout it sheds first, so the provider's
   chain can run.
4. **Brownout** runs the same steps more calmly: everything still works, slower, so the bot only
   sheds idle load, and builds supply only when the Brownout lasts `BrownoutToleranceMinutes` (2
   game minutes).
5. **Planning ahead**: before placing a consumer, it keeps `HeadroomFraction` (10%) of the type's
   supply free beyond the new draw, and builds supply first when there is not enough. Switched-off
   buildings do not count against the headroom.

Switching a building counts against the action budget like any other command, so shedding five
buildings takes five thinks, as it would take a player five clicks.

**Working demand** for a resource, in order:

- **Made items**: make sure a maker stands (a plan step in its own right), then set it to Hold
  the item with a target of what the plan still needs (`SetHold`). A maker with several demanded
  recipes holds the one the earliest step needs, moving to the next when that one's target is
  met. If a demanded item has waited behind another recipe on its only maker for
  `OverbuildMinutes` (5 game minutes), the bot builds a second maker. Input choices and fuel
  choices in the buildings stay on Auto and Best, so a building uses whichever option is at hand
  whatever the plan expected.
- **Raw deposits**: make sure an online extractor works a field of it. Pick the nearest explored
  field of the resource to the HQ that is not depleted; place the maker so the field is within its
  work radius (fields within 10% of the nearest are a tie for the Ties stream). If the resource
  is not discovered, or no field of it is in an explored cell,
  **explore**. If the bot cannot afford the extractor (the first Lumber Camp and Mine), **harvest
  by hand**: walk beside the nearest field and hold the harvest intent until the cost is met.
- **Exploring**: walk to the nearest unexplored map cell on the edge of the explored area, ring by
  ring outward from the HQ (its start, turn, and near-ties from the Explore stream), until the
  resource is discovered and a field of it is explored. Past
  `MaxExploreRadius` (320 map cells from the HQ) with none found, that resource is the blocker.

**Upgrades**: a planned level above 1 upgrades an existing building of the family that is not
the only maker of something still in demand (`TryUpgrade`); otherwise it places the level
directly.

**Placement** (`Placement.Find`): candidate anchors are searched outward from a center (the HQ,
or the target field), nearest first, and among those within 10% of the nearest one the Ties
stream picks (Determinism and bot seeds, above) one that passes `CanPlace` for the
type's placement rule, is online (`WouldBeOnline`), and leaves a clear ring one fine cell wide
around the footprint (no building, field, or blocking terrain on the ring's buildable cells), so
the bot never walls in trucks, the player, or a field. The search covers explored cells within
the radius the need allows (an extractor's work radius around its field; 40 units around the HQ
otherwise, widening by 20 when nothing fits).

**Network**: when a needed spot is out of the network (an extractor's field beyond every hub's
coverage), the bot places a Small Hub within link range of an online hub, as near the target as
the placement rules allow, and repeats on later thinks until the target is covered. Relays and
roads are not used yet.

**Falling back**: the bot is never told which option to use; it finds out from the world, as a
player would. When a raw resource the plan needs only as one option of a choice (Coal, for
Steel's carbon and for fires) becomes the blocker, because it is not found within
`MaxExploreRadius` (or anywhere, once nothing in reach is left unexplored) or every explored
field of it is depleted and exploring finds no more, and
another option of that choice can be sourced (its maker is unlocked or plannable, and its own
raw inputs are discovered), the bot adds that option to its preferences and re-plans (Coal to
Charcoal from Wood, then to Wood as fuel). It records the switch (Metrics, below). A resource
that is not an option anywhere it is needed (Quartz for Silicon) stays the blocker, and the run
can still end Stalled. So a run on a coal-sparse world plays on through Charcoal, and comparing
coal-rich and coal-sparse worlds measures what that costs, rather than what an instruction to
skip Coal costs. Choosing an option upfront from what the world offers (a far Coal field against
a near forest) is left for later (Scope, below).

**Blocker**: the bot always keeps a one-line description of what it is stuck on, if anything
("Quartz not found within 48 map cells", "no spot for Water Pump beside water", "waiting for 40
Steel: Steel Mill waiting for Limestone"). A Stalled run reports it.

### Metrics

Each run records, sampled at every think unless noted:

- **Outcome**, game seconds at the end, wall seconds, world seed, bot seed, label, goal, bot
  settings (with this run's drawn threshold factors), and the git commit (from `git rev-parse
  HEAD` when available, else "unknown").
- **Milestones** (game seconds when first reached): each resource discovered, each building type
  and level first placed, each project complete, each tier unlocked, each fallback ("Coal to
  Charcoal", with the reason), the goal met. The report also lists the preferences the run ended
  with, and the summary counts how many runs fell back, per switch.
- **Capacity**: game seconds in Brownout and in Blackout per capacity type; per type, the
  shortfalls by cause (supply fell, demand rose), load-shed actions, building-seconds spent
  switched off by the bot, and providers built, split into built for a shortfall and built ahead
  for headroom. Together these tell "supply is tight" apart from "the bot is wasteful".
- **Storage**, per resource, two measures kept apart: game seconds **Blocked** (a plan step
  waited because storage could not hold its batch: a balance problem, listed in the summary) and
  game seconds **Plenty** (full with nothing waiting: harmless, but a resource Plenty for most of
  every run is probably too easy to get). Also storage buildings built, by class.
- **Idle time**: building-seconds idle, grouped by status reason (`BuildingStatusOf`, with the
  resource names kept: "Waiting for Coal", "Storage full: Iron", "Full: waiting for pickup").
- **Player time**: game seconds spent walking, harvesting by hand, collecting by hand, and
  standing.
- **Commands**: count by kind, and refused commands by kind (a refused command is a bot bug and
  is listed in the summary).
- **Timeline** (with `--timeline`, every 60 game seconds): stockpile, building count by type,
  capacity supply and demand, unlocked tier, and plan progress.

### Output

- `runs/<world seed>-<bot seed>.json`: one run's full report.
- `summary.json` and `summary.md`: outcome counts (with each Stalled run's seeds and blocker, the
  blockers grouped and counted when there are many, and each Crashed run's seeds and first line).
  Per milestone: how many runs reached it, and over those that did, the mean, standard
  deviation, the 95% confidence interval of the mean, the median, and the 10th and 90th
  percentiles of game time. The same statistics for game time in Brownout and Blackout per type;
  the ten largest idle reasons by mean building-seconds; and refused commands. Times read as
  `h:mm:ss` of game time. With several world seeds and several bot seeds, the summary gives
  these for all runs together and again for each world seed.

### Scope

Not in this changeset: A/B comparison of two result folders, bot personas (skill levels and
styles), overriding balance values at run time, roads and relays, speed research, multiple
players, choosing input options upfront from what the world offers (beyond falling back), and
choosing the planet (only the Starter planet exists; a coal-rich against coal-sparse comparison
needs planet types first). Each is a later changeset; personas and comparison are the expected
next two.

## Code changes

- `src/Telaelus.Bots/Program.cs`: the `run` command and its arguments.
- `src/Telaelus.Bots/Bot/BotRandom.cs`: the bot seed's streams (Ties, Order, Thresholds, Explore,
  Research), each a `Random` seeded from the bot seed and its stream number, and the drawn
  threshold factors.
- `src/Telaelus.Bots/Run/Runner.cs`: expands the two seed lists into (world seed, bot seed) pairs,
  runs `BotRun`s with
  `Parallel.ForEach` at `--threads`, catches each run's exceptions, writes the files.
- `src/Telaelus.Bots/Run/BotRun.cs`: one run: the world, the step loop, think calls, end
  conditions, and the recorder. It takes the world as a factory, so tests can hand it a world
  they prepared with `Simulation.Debug` (the test's code, not the bot's; the fair-play test reads
  only `Telaelus.Bots.dll`).
- `src/Telaelus.Bots/Bot/Fallback.cs`: the falling-back check and the preference change.
- `src/Telaelus.Bots/Bot/CapacityManager.cs`: capacity shortfalls: the cause, shedding and
  switching back on, the shed history, and when to build supply.
- `src/Telaelus.Bots/Bot/StorageManager.cs`: upcoming batches, when to build storage, and which
  resources are Plenty (read by hauling, throughput, and shedding).
- `src/Telaelus.Bots/Run/RunRecorder.cs` and `RunReport.cs`: the metrics above as plain records,
  serialized with `System.Text.Json`.
- `src/Telaelus.Bots/Run/Summary.cs`: reads the run reports and writes `summary.json` and
  `summary.md`.
- `src/Telaelus.Bots/Bot/IBot.cs`: `Think(BotContext)`, where `BotContext` holds the sim, the
  action budget, and the clock.
- `src/Telaelus.Bots/Bot/PlannerBot.cs`: the plan, the needs list, and demand working.
- `src/Telaelus.Bots/Bot/Placement.cs`, `Explorer.cs`, `Hauling.cs`, `NetworkBuilder.cs`: the
  placement search, exploring, hand collection and trucks, and hub chains.
- `src/Telaelus.Bots.Tests/`: the tests below.
- `src/Telaelus.Bots/Bot/MapRoute.cs`: the shortest run of explored map cells from a target back
  to a reached cell, breadth-first; hub chains route over buildable cells, the player's walks
  (exploring, and any walk a band of rocks stops short) over walkable ones.
- `Telaelus.Sim`, a deviation found during implementation: no new accessors were needed, but bot
  runs spend most of their time stepping the sim, so a few hot paths were made cheaper without
  changing behaviour (every run's command digest and finish time stayed the same, and a six-world
  batch ran 1.54x faster):
  - `Simulation.FieldsInRange` looks up only the map cells a small radius covers (through the
    existing map-cell index) instead of every field, and returns fields in id order.
  - The player's harvest target is picked from `FieldsInRange` over the new
    `ResourceDefs.HandHarvestables` instead of every field, every tick.
  - `ResourceDefs.For` reads an array indexed by type instead of a dictionary.
  - `StorageLimit` looks the resource's storage rule up once per call, not once per building.
  - The player's interaction target skips buildings with nothing to collect before measuring
    their distance.
  A full performance pass is its own later changeset.
- `Telaelus.Sim`, a second deviation, a game rule the bots exposed (world 15 stalled when the bot
  placed a Chemical Plant on a passing truck, which then never moved again, so the bot never saw
  the far Rare Earths rigs as truck-unreachable and never collected them by hand):
  - Placement refuses the cell a truck stands on, as it already refused the player's
    (`UnitOn`, used by every placement rule).
  - A truck walled in by buildings no longer waits for ever: loaded with no way to the HQ, it
    jumps to the pad's front and joins the line; empty with no way home, it jumps to its bay.
  `buildings.md` describes both.

## Blueprint updates

- `docs/blueprints/bots.md`: a "Bot runs" section covering usage, the run loop, fair play,
  determinism and bot seeds, the bot's plan, needs, storage and plenty, capacity shortfalls,
  demand, falling back,
  placement, and network rules, metrics, and output, as above.
- `docs/blueprints/testing.md`: a short "Bot runs" subsection pointing to bots.md, with the
  command, so the testing blueprint lists every kind of test run.
- `docs/blueprints/buildings.md`: trucks count as units for placement, and a walled-in truck
  jumps to the HQ's pad or its bay (the second sim deviation above).
- `CLAUDE.md`: a line under "Building and running" with the `run` command and where its output
  goes.

## Verification

- `dotnet build Telaelus.slnx -c Debug` builds with no errors or style warnings.
- New tests in `Telaelus.Bots.Tests`:
  - `FairPlayTests`: reads `Telaelus.Bots.dll`'s metadata, as `SeamTests` does for the sim, and
    fails, naming the member, if it references `Simulation.Debug` or any `DebugTools` member.
  - `SeedListTests`: `1-24`, `3,7,10-12`, and bad lists; `--seeds 1-3 --bot-seeds 1-2` makes six
    runs, one per pair.
  - `BotRandomTests`: two streams from the same bot seed give different sequences; a stream's
    sequence depends only on the bot seed and its number, so drawing from one stream never shifts
    another's; threshold factors stay within 0.75 to 1.25.
  - `PlacementTests`: on the empty map, a found spot passes `CanPlace` and keeps its clear ring; an
    extractor's spot has its field in range; a Water Pump's spot is beside water on the test
    map's pond; with nothing that fits, it reports none.
  - `StorageTests` (on the empty map, prepared with `Simulation.Debug`):
    - Wood at its HQ limit (100) with the next steps' largest Wood batch 40: Wood is Plenty, and
      the bot builds no storage, no Lumber Camp, and buys no truck for the Lumber Camps.
    - A next step costing 150 Wood (over the HQ's 100): the bot builds one Stockyard and no more,
      and the step's wait counts as Blocked until it fits.
    - A powered Lumber Mill idle with Wood Plenty and Power short is switched off before any
      other consumer the plan needs.
  - `CapacityTests` (on the empty map, prepared with `Simulation.Debug`, the bot thinking with no
    goal step needing the buildings involved):
    - One fueled Burner Generator (35 Power) with two idle Steel Mills (20 each) and an idle
      Research Lab (10), 50 against 35: the bot switches off the Research Lab, then one Steel
      Mill, and stops with Power Normal (20 against 35), building no provider.
    - The same base once its demand returns: the switched-off buildings are switched back on as
      they are needed and Power allows.
    - A Burner Generator out of fuel with Coal in a Mine's buffer: the bot gets fuel to it (Coal
      becomes the top demand) and builds no second generator.
    - Shedding three times within the window builds a Burner Generator.
  - `BotRunTests` (short goals, to stay fast):
    - `item:Iron:20` on one seed is Reached within 30 game minutes.
    - `tier:2` on one seed is Reached.
    - Running the same world and bot seed twice gives identical reports apart from wall time;
      running three pairs in parallel gives the same reports as running them one at a time.
    - On one world seed, `item:Steel:50` with bot seeds 1 to 10 gives more than one distinct
      sequence of commands and more than one finish time, and all ten are Reached (variation
      changes how the bot plays, not whether it plays sensibly).
    - A goal for a resource the world never has nearby within a tiny `MaxExploreRadius` ends
      Stalled with that resource in the blocker, not Timeout.
    - Falling back: on the empty map prepared with Wood, Stone, and Iron Ore fields and no Coal,
      `item:Iron:10` is Reached, with a "Coal to Charcoal" fallback milestone and Charcoal in the
      ended preferences; the same world with a Coal field placed is Reached with no fallback.
    - A needed resource that is no choice's option still blocks: the same prepared map with Coal
      and no Iron Ore ends `item:Iron:10` Stalled with Iron Ore in the blocker and no fallback.
- A full run: `dotnet run --project src/Telaelus.Bots -c Release -- run --seeds 1-24` finishes in
  under five minutes on a 12-core machine, with no Crashed runs and no refused commands; the
  target is at least 20 of 24 Reached, and every other run Stalled with a blocker that names a
  real cause. The summary is reviewed by hand against a playthrough's feel (rough milestone
  times), and the results go into the changeset as the baseline.
- A spread run: `run --seeds 7 --bot-seeds 1-500` finishes with no Crashed runs; its summary's
  launch time shows a spread (standard deviation above zero), and its wall time is recorded in the
  changeset to check the Scale estimate.
- `dotnet test src/Telaelus.Sim.Tests` passes, and the sim speedups leave a batch's command digests and finish times unchanged.

## Results

**Full run (the baseline).** `run --seeds 1-24 --max-hours 30 --threads 12` (label `full-5`): 24 of
24 Reached, no Crashed runs and no refused commands. Launch times by world seed: 1 9:46, 2 22:34,
3 7:36, 4 7:26, 5 8:51, 6 16:02, 7 7:37, 8 7:26, 9 10:49, 10 10:08, 11 11:30, 12 16:14, 13 8:48,
14 8:29, 15 8:51, 16 8:20, 17 9:12, 18 14:14, 19 7:41, 20 12:40, 21 9:34, 22 11:02, 23 11:29,
24 21:58. Median 9:40, mean 11:11 (SD 4:15), P10 7:37, P90 16:11. Save 1, played by hand, launched
at 8:14, inside the bots' spread. The slowest worlds have far deposits: world 24's only Rare
Earths lie behind a Mud swamp at the end of a 375-cell land route (kept as an outlier map for
rebalancing), world 12's Rare Earths are 188 cells out, and world 2 searches far for Crude Oil.
World 6 (16:02) and 18 (14:14) are not yet looked into.

**Spread run.** `run --seeds 7 --bot-seeds 1-500` (label `spread-7`, on the code before the last
round of fixes): no Crashed runs, 464 Reached; launch median 7:40, mean 8:26, SD 3:24, P10 7:16.
Its 36 Stalled runs showed several blockers but were traced to one cause (Wood starved while
fuelling the Coal Mine's chain), fixed after; rerunning those 36 seeds Reached all 36.

**Deviations.**
- Run speed: the Scale estimate was far off. Launch runs take 7 to 22 game hours, not 4 to 6, and
  the bot's thinking (path and placement searches) costs much more than stepping the sim, so a run
  goes about 130 times realtime per core, not 2,190. The full run took 16 minutes on 12 threads
  (target: under five), and the 500-run spread about 4 hours (estimate: five minutes). The sim
  speedups above are the low-hanging part; a full performance pass is its own later changeset.
- The sim changes listed under Code changes (two deviations: hot-path speedups, and the truck
  placement and walled-in jump rules).
