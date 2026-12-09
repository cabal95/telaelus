# Bot run snapshots

- Status: Implemented
- Id: 2612082140-bot-run-snapshots
- Depends-on: 2612082123-outposts

## Summary

Every bot run records a snapshot of the world every 15 game minutes, written beside its report as
`runs/<world>-<bot>.snapshots.jsonl`: what fields the HQ and the Outposts can reach and how much
they hold, what has been worked out, every network's buildings and their states, capacity drawn
against what could be drawn, storage, and lifetime totals gathered, made, and burned. The opt-in
`--timeline` (a 60 s sample of stock, building counts, and capacity, inside the report) goes: the
snapshots cover it.

## Motivation

Diagnosing a timed-out or stalled run has meant adding probes to the bot, rerunning the world, and
taking the probes out again. A question such as "how much Wood was in the HQ's reach, and when did
it run out?" or "why did it build 160 Burner Generators?" needs the run's state over time, which
the report (totals and milestones) does not keep. Recording it on every run lets a run that went
wrong be read back instead of replayed.

## Design

### When and where

- A snapshot is taken on the think at the start of the run and every 15 game minutes after, and
  one more when the run ends, whatever the outcome (a crash included, as far as the sim allows).
- The runner writes the snapshots as JSON Lines, one compact JSON object per line, in
  `runs/<world>-<bot>.snapshots.jsonl` beside `runs/<world>-<bot>.json`. JSON Lines suits a long
  series: a tool can read one line at a time, and `grep` or `jq` can pick out a snapshot.
- Always on: there is no flag. `--timeline`, `RunSpec.Timeline`, `RunnerOptions.Timeline`,
  `TimelineSample`, and `RunReport.Timeline` go.

### Regions

Fields are counted in regions around the anchors. A field's reach for an extractor is the largest
work radius of any extractor level that works its type (Lumber Camp to Advanced Lumber Mill: 9),
`R` below. Distances are from the building's center to the field's nearest edge
(`Simulation.DistanceToField`).

| Region | A field is in it when |
|---|---|
| `hq` | within the HQ's coverage + `R` |
| `hqHubs` | within the HQ's hub reach + the largest hub coverage (Large Hub, 56) + `R`: what hubs placed at the HQ's slots could reach |
| `outposts` | within an Outpost's hub reach + 56 + `R`, for any built Outpost (none before the first) |
| `inRange` | within the coverage of an online building that covers ground (the HQ, an Outpost, a hub, a Relay) + `R`: an extractor placed in the network now could work it |
| `worked` | within the work radius of a built extractor of its type (on or off) |

The `hq`, `hqHubs` and `outposts` regions are what properly placed buildings could reach (the
"potentially available" fields); `inRange` and `worked` are what the network reaches now. Only
generated chunks hold fields, so a region running past them counts what is generated
(`chunks` says how many).

### A snapshot

Keys are short, since a run writes over a hundred of them. Names are display names; numbers are
rounded to one decimal.

- `t` game seconds; `tier`; `progress` and `steps` (plan steps done and in all); `blocker`; `task`
  (the player's task, such as `Harvest Wood #812`); `research` (the active project and its
  progress); `researched` (completed projects); `player` (`[x, z, distance from the HQ]`); `explored` (explored cells); `chunks`.
- `fields`: for each region, for each deposit type, `[fields, amount]` (motherlodes counted too,
  as fields of their type; a Forester's plot counted as a Wood field).
- `known`: for each deposit type, `[fields, amount]` of the fields the bot knows (in fog, those it
  has seen), which can differ from what lies in a region.
- `fuel`: per burner type, `{burning, out, seconds}`: how many fires burn each fuel, how many are
  out, and the seconds left in all of them.
- `depleted`: for each of `hq`, `hqHubs`, `outposts`, and `all`, for each type, the fields seen in
  an earlier snapshot that have since been worked out.
- `networks`: one entry per anchor (`HQ #1`, `Outpost #57`) plus `offline` for buildings on no
  network; each maps a building name to `{on, off, unbuilt, idle}`, where `idle` counts the idle
  reasons of its buildings (`{"Waiting for fuel": 80}`).
- `capacity`: for each capacity type, `{supply, draw, maxSupply, maxDraw, state}`: the sim's
  reading (`supply`, `draw`), and every built provider's and consumer's full rate, switched off
  or not (`maxSupply`, `maxDraw`).
- `stock` (everything in storage), `cargo` (`[used, pool]`), `trucks`.
- `gathered` (taken from fields and terrain over the run), `made` (recipe outputs), `burned`
  (fuel units burned), each lifetime totals from the sim.
- `commands`: the bot's commands by kind since the last snapshot (`switch off`, `place`, and so
  on), and `refused` likewise.
- `capacityEvents`: since the last snapshot, per capacity type, shortfalls (supply fell, demand
  rose), sheds, and providers built (for a shortfall, for headroom).

### Lifetime totals in the sim

`Simulation` counts, per resource, what it has taken from fields and terrain (`Gathered`), what
recipes have made (`Made`), and the fuel units it has burned (`Burned`), from when the simulation
is created or loaded. They are not saved: they serve tools and tests, and a loaded game starts
them at zero.

## Code changes

- `src/Telaelus.Sim`: `Simulation.Gathered`, `Made`, `Burned` (read-only dictionaries), counted in
  `TakeFromField` and the terrain collectors (`PutUnit`), `ProduceOutputs`, and `TakeFuel`.
- `src/Telaelus.Bots/Run/Snapshots.cs`: the snapshot taker (regions, depleted tracking, networks,
  capacity) and the `Snapshot` records.
- `RunRecorder` hands the snapshot taker the commands and capacity events since the last snapshot;
  `BotRun` takes a snapshot every 15 minutes and at the end; `RunReport` carries the list (not
  serialized into the report); `Runner` writes the `.snapshots.jsonl` file.
- `PlannerBot` exposes its current task's description for `task`.
- Remove `--timeline` and the timeline sample.

## Blueprint updates

- `docs/blueprints/bots.md`: the snapshot file, its regions and fields, in "Bot runs"; drop
  `--timeline`.
- `docs/blueprints/simulation.md` (or wherever the sim's public surface is listed): the lifetime
  totals.
- `CLAUDE.md`: drop nothing (it does not mention `--timeline`).

## Verification

- A sim test: harvesting, a recipe, and a burner raise `Gathered`, `Made`, and `Burned` by what
  they take, make, and burn.
- A bot test: a short run's snapshots start at 0 s, step by 15 minutes, end at the run's end, and
  show the HQ region's Wood falling as it is worked.
- One full run of a timed-out world (seed 13), to measure the file's size and check the data
  answers the questions we have been rerunning for.

## Results

- Seed 13 at 30 h (`test-output/bots/20261208-200810-snapshots`) wrote 121 snapshots, about 3.7 KB
  each and 446 KB in all; the per-network building table is over half of each snapshot. Its
  command digest matched the run without snapshots, so taking them does not change what the bot
  does.
- The 24-world batch `20261208-204949-overbuild-fix-batch` wrote 5.6 MB of snapshots, the largest
  617 KB (a 30 h run).
- What they answered without a rerun: seed 13's home Wood (7 fields, 7,000) was cut out by hour
  3; its 118 Burner Generators came from fuel-saved generators not counting as supply (fixed in
  2612082123-outposts); seed 2 spent hours 1 to 18 exploring for Sand with no field known, then
  played a normal game.
- The sim tests (534) and bot tests (83) pass.
