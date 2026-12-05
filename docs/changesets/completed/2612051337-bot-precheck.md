# Bot Run Pre-check

- Status: Implemented
- Id: 2612051337-bot-precheck
- Depends-on: 2612051222-storage-and-research-caches

## Summary

Before a bot run plays, it checks whether the goal can be met from the fields the bot could ever
reach. For every raw resource the goal needs, the fields within the bot's explore radius must
hold at least the amount the bill of materials asks for. If any resource falls short, and no
input the bot could switch to covers it, the run ends at once as **Unwinnable**, with the
shortfall as its reason. A `--force` flag plays the run anyway. A new `check` command prints the
same verdict for a range of worlds in seconds, without playing them, so field frequency and
field amounts can be tuned against it.

## Motivation

- A world with no Rare Earths in reach plays for hours of game time (tens of seconds of wall
  time) before it stalls. The stall and its reason are known before the first step.
- Having one field is not enough. The launch needs 10 Rare Earths today (`bom`). If that goal
  needed 80 and the only field in reach held 70, the run cannot win, and should bail as surely
  as a world with none.
- Next we want to tune how often each deposit appears (a biome's `FieldDensity` and
  `FieldWeights`) and how much each field holds (`Fields` amounts, `StarterFieldAmount`). A check
  that reads the generated world tells us in seconds how many of 24 worlds a change makes
  unwinnable, and how tight the rest are, before spending a batch run on it.

## Design

- **The world it reads.** The check builds its own copy of the run's world from the same
  function the run uses (`WorldSettings.Generated(seed)`, or the prepared world a test hands in),
  and generates every chunk within reach on that copy. The real run never sees those chunks, so
  a checked run plays out exactly as a forced or unchecked one. Fields come from the sim itself,
  so amounts are the sim's own (a biome's amount for the type, `StarterFieldAmount` for starters,
  any debug amount a test set).
- **Reach.** A field counts when any of its cells lies within `MaxExploreRadius` (320 map cells)
  of the HQ's map cell, plus the sight margin (`SightRadius` in map cells, plus one: 7), since the
  explorer reveals that far past the last frontier cell it walks to. Distance is measured as the
  explorer measures it (straight line, in map cells). Walls the bot cannot cross (water,
  mountains) are not checked, so a field counted may in fact be out of reach.
- **What counts.** Only fields the bot can work: not motherlodes (the bot skips them) and not the
  Deep Mine or Deep Well renewals (the bot does not build them). Each counted field adds its
  starting amount. When the bot learns to work motherlodes or build Deep Mines, the check should
  learn the same sources, as unlimited supply of their yields.
- **What is needed.** The bill of materials for the run's goal and input preferences
  (`BillOfMaterials.For(goal, preferences)`): each raw resource's total (goal, buildings,
  research and fuel), less what the HQ holds at the start. The bill leaves out generator fuel,
  hubs, roads, Depots and speed research, so it is a floor: the check bails only runs that cannot
  win. A run that passes can still run short.
- **Switching inputs.** When a resource falls short, the check tries what the bot's fallback
  would try (`Fallback.Instead`, with "any in reach" as its test of whether a resource can be
  sourced, as the bot's own test is "a field found"): another accepted input, such as Charcoal in
  place of Coal, then the bill again with that preference. The bot switches only once the short
  resource's fields run out, so the need becomes a blend: the old bill as far as the short
  resource's supply goes, the new bill for the rest. The run is Unwinnable only when every set of inputs the fallback can reach
  leaves some resource short. The verdict names the set it judged and the resource that sank it.
- **Capacity.** Sand and Water are capacity resources, drawn from providers and not from
  stock, and are not checked here.
- **Outcome.** `RunOutcome` gains `Unwinnable`. An unwinnable run writes its report like any
  other, with no timeline, game time 0, and a blocker such as
  `Rare Earths: need 80, 70 in reach (1 field, nearest 212 map cells)`. The run summary counts
  Unwinnable runs beside Reached, Stalled, Timeout and Crashed, lists each with its blocker, and
  leaves them out of the launch time figures.
- **Every report carries the check.** A run that plays (passed, or forced) records the check's
  table in its report: per raw resource, needed, in reach, field count, nearest field. A forced
  run that was judged Unwinnable says so, and keeps whatever outcome it actually reached.
- **`--force`.** `run --force` plays every world regardless of the check.
- **`check` command.** `dotnet run --project src/Telaelus.Bots -- check [--seeds 1-24] [--goal
  launch] [--prefer Charcoal] [--json]` prints one line per world (pass or Unwinnable, and the
  tightest resource as in reach divided by needed), then a table of each resource's tightest
  worlds. It plays nothing.

## Code changes

- `src/Telaelus.Sim/SimulationWorld.cs`: a public way to generate every chunk within a radius of a
  map cell without exploring it (the generator call `EnsureChunksAroundPlayer` already makes,
  over a wider square).
- `src/Telaelus.Bots/Run/PreCheck.cs` (new): reads fields in reach on a world copy, compares them
  with the bill of materials, walks the fallback choices, and returns the verdict and per-resource
  table.
- `src/Telaelus.Bots/Run/BotRun.cs`: runs the check unless forced; an Unwinnable verdict finishes
  the run at once.
- `src/Telaelus.Bots/Run/RunReport.cs`: `RunOutcome.Unwinnable`; the check's table in the report.
- `src/Telaelus.Bots/Run/Summary.cs`, `src/Telaelus.Bots/Run/Runner.cs`: count and list Unwinnable
  runs; print the blocker on the console line as for Stalled.
- `src/Telaelus.Bots/Run/PreCheckReport.cs` (new): the `check` command's Markdown.
- `src/Telaelus.Bots/Run/RunRecorder.cs`: passes the verdict into the report.
- `src/Telaelus.Bots/Program.cs`: the `--force` flag and the `check` command (with `--radius`).
- `Fallback.Instead` needed no change: it already takes its sourcing test from the caller and
  never reads the sim it is handed.

## Blueprint updates

- `docs/blueprints/bots.md`: the pre-check (what it reads, what counts, that it is a floor), the
  Unwinnable outcome, `--force`, the `check` command, and the check's table in run reports and
  the summary.
- `CLAUDE.md`: the `check` command beside `bom` and `run`.

## Verification

- `dotnet test src/Telaelus.Bots.Tests` (76) and `src/Telaelus.Sim.Tests` (478) pass. New tests in
  `PreCheckTests`:
  - A Quartz field 10 under the goal's need is Unwinnable, with the exact blocker (both amounts,
    one field, its distance); a field holding the need passes.
  - A world with no Quartz in reach ends at once as Unwinnable, at game time 0, naming the reach.
  - A world short of Coal with Wood in reach passes by way of Charcoal.
  - A field at exactly the radius plus margin counts; one cell further does not.
  - Generated world 1 passes the launch, with Rare Earths fields in reach.
- Two existing tests that check how the bot stalls on a resource it cannot find now set
  `Force`, and also check that the pre-check predicted the failure.
- `check` on the 24 default worlds takes about 4 seconds and passes all of them. The tightest
  resources are Coal and Crude Oil, at about 90 times the need in reach.
- The 24-world batch with the pre-check plays every run identically to the batch before it (same
  outcome, game time, command digest and count; 12 compared at the default 10 h, 12 rerun at
  30 h as the baseline ran). Total wall time was unchanged (1150 s against 1165 s summed over runs).
- With Rare Earths cut to 0.75 per field locally (then restored), `check` reports world 16 as
  Unwinnable (`Rare Earths: need 10, 9 in reach (13 fields, nearest 123 map cells)`) and `run`
  ends it at once. `run --force` plays it, and it timed out at 10 h, held up on Electric Motors
  (which need Magnets), with no milestone after 6.9 h. Unchanged, the same world launches at
  8.4 h. The forced run timed out instead of stalling because its exploring still counts as
  progress.
