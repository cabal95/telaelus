# Bot diagnostics: why the player does what it does, and a batch compare

- Status: Implemented
- Id: 2612091447-bot-diagnostics
- Depends-on: 2612091346-tier-1-rock-crusher

## Summary

Every bot run also writes a log of the player's tasks with the reason for each, and its snapshots
gain the plan's state, what each unbuilt building waits for, the nearest field of each needed
deposit, and commands by building type. A new `compare` command sets two batches side by side, and
each report records how much wall time went to bot thinking, to the sim, and to snapshots. Nothing the bot decides
changes.

## Motivation

The last four changesets (Outposts, snapshots, network reach, the tier 1 Rock Crusher) each spent
most of their wall time finding out why a run was slow, not fixing it. The snapshots answered what
the run looked like every 15 minutes but not why:

- Seed 11 stalled with the player exploring near the HQ. The snapshot named the task ("Explore
  (-14, 46)") but not which part of the bot claimed it or what it was looking for; finding out
  took a throwaway test that read the bot's private search list every 2 minutes.
- Seed 2's Oil Well waited about 7 h. At 10 h the snapshot shows "waiting for 25 Iron" with 180
  Iron Ore in stock and 1 Iron, but nothing says what the unbuilt Oil Well or the Smelters were
  waiting on.
- The switch to the Rock Crusher, and whether the bot ever switched back, could only be read from
  milestones; seed 10's late Sand Pit needed stock compared with demand by hand.
- The Forester build-and-demolish loop showed up only as 1,018 demolishes in all; the Outposts
  torn down too soon were traced by hand through the command log.
- Seed 2's Sand 253 cells out took survey runs to find.
- Every batch was compared with a fresh one-off script, written about six times in one session.

The next changeset, committed player tasks, will lean on all of these, and on knowing how much
time thinking costs: a timed seed 7 run spent 88 s of wall time in the bot's thinks and 9 s in the
sim.

## Design

### Task log

Each run writes `runs/<world>-<bot>.tasks.jsonl` beside its snapshots: one line each time the
player's task changes (a task the same as the last think's writes nothing).

| Field | Meaning |
|---|---|
| `t` | Game seconds. |
| `task` | The task as the snapshot names it ("Explore (818, 166)", "Harvest Stone #12"). |
| `for` | Its purpose: the need and resource, e.g. "explore for Crude Oil", "harvest Stone for Oil Well", "explore for Sand (stopgap)", "trip". |
| `by` | The pass that claimed it (`Explore`, `IdlePlayer`, `HoldTrip`, `ShareWithExplore`, `ExploreForStopgaps`, ...). |
| `player` | The player's cell. |
| `explored` | Explored cells, so a run of explore lines with no growth shows at a glance. |

A run that turns the player round every think writes a line every think; that is the signal, so
nothing collapses it. A seed 11 style stall would read as a column of `explore for Crude Oil` lines
from `Explore` with `explored` unchanged.

### Snapshot fields

Added to each snapshot (see "Bot runs" in bots.md):

- `plan`: the input preferences (`preferred`, and `made` with each stopgap marked).
- `wants`: the ten first wanted resources in plan order, each `[amount, stock]`.
- `waiting`: the plan step being worked, its batch as `[amount, stock]` per resource, and the
  buildings under construction as `[count, longest seconds left]`. (Construction is paid in full at
  placement and counts down on its own, so an unbuilt building waits on nothing; what waits is the
  step the bot cannot yet afford or place.)
- `nearest`: for each deposit the plan's raw materials list, the map distance from the HQ to the
  nearest known workable field and whether it is in network reach; none known writes no entry.
- `commands` keyed by kind and building type ("place Forester", "demolish Outpost"), replacing the
  per-kind counts, and `demolished` counting each demolish reason ("worked out", "no room to cut",
  "idle Outpost", ...).

### Compare

`dotnet run --project src/Telaelus.Bots -- compare <baseline> <run>` reads two batch folders and
writes markdown: a row per world (outcome, game hours, blackout, and the change), the milestones
whose times moved more than 30 minutes or that appear in only one run, and totals (outcomes, total
hours, total blackout, median). It writes nothing into either folder. Worlds in only one batch are
listed and left out of the totals.

### Snapshot interval

Snapshots move from every 15 game minutes to every 5, and `run --snapshot-minutes <n>` sets any
other interval.

### Think and sim time

Each run report gains `wallThinkSeconds`, `wallSimSeconds`, and `wallSnapshotSeconds` (taking and
writing snapshots and the task log), each from its own stopwatch. `summary.md` totals all three for
the batch, and the batch's console output ends with them on one line, so a slowdown in snapshots
shows at once. They are the only non-deterministic numbers in a report and are kept out of the
command digest.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.cs`: `PlayerTask` gains `For` and `By`, set where each pass
  claims; `Claim` callers pass them. The bot exposes the plan's preferences, its wants in order,
  and its stopgaps for the snapshot.
- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs` (and each demolish site): pass a reason to the
  recorder with each demolish.
- `src/Telaelus.Bots/Run/RunRecorder.cs`: commands counted by kind and building type; demolish
  reasons; the task log lines.
- `src/Telaelus.Bots/Run/Snapshots.cs`: `plan`, `wants`, `waiting`, `nearest`, `commands`,
  `demolished`.
- `src/Telaelus.Bots/Bot/IBot.cs`: `Act` takes the building type and a demolish reason.
- `src/Telaelus.Bots/Run/BotRun.cs`: write the task log; time thinks, steps, and snapshots; the
  snapshot interval from the run options.
- `src/Telaelus.Bots/Run/Compare.cs` and `Program.cs`: the `compare` command.
- `src/Telaelus.Bots/Run/RunReport.cs`, `Summary.cs`, and `Runner.cs`: the wall times, and the
  closing console line.

## Blueprint updates

- `docs/blueprints/bots.md`: the task log, the new snapshot fields, `compare`, and the wall times in
  "Bot runs".
- `CLAUDE.md`: a line for `compare` beside the other bot commands.

## Verification

- Bot tests: a task claimed by each pass carries its `For` and `By`; the task log writes a line only
  on a change; `waiting` names the owed resources of a placed, unbuilt building; `compare` on two
  small fixed batches gives the expected table and totals.
- The 24-world batch at 30 h gives the same outcomes, game times, and command digests as
  `20261209-132922-stopgap-batch4`, since nothing the bot decides changes.
- The batch's closing line and `summary.md` show think, sim, and snapshot wall time, and the
  snapshot share stays small at 5 minutes.
- `compare test-output/bots/20261209-101733-reach-fixes-batch
  test-output/bots/20261209-132922-stopgap-batch4` reproduces the numbers in
  2612091346-tier-1-rock-crusher's Results (24 of 24, 342.2 h to 346.5 h, median 11.7 h to 13.1 h).
- Seed 2's task log and snapshots at 10 h say what the Oil Well and the Smelters wait for, and
  seed 11's broken version (exploring for a stopgap with no bound) reads as a stall from the task
  log alone.

## Decisions

- Snapshots every 5 game minutes by default, with `run --snapshot-minutes <n>` for any other
  interval; the task log covers anything finer.
- `compare` stays read-only; rerunning worlds with extra bot seeds is left to a later change.

## Results

- Bot tests 93 and sim tests 536 pass; the solution builds.
- The 24-world batch at 30 h (`test-output/bots/20261209-143342-diagnostics`) matches
  `20261209-132922-stopgap-batch4` on every run: same outcome, game seconds, command digest, and
  command count.
- `compare` on the Rock Crusher changeset's two batches reproduces its Results: 23 Reached and 1
  Timeout to 24 Reached, 342.2 h to 346.5 h, blackout 18.0 h to 18.3 h, median 11.7 h to 13.1 h.
- Wall time over the batch: think 6,152.6 s (84%), sim 1,155.6 s (16%), snapshots 42.7 s (1%).
- At 5 minutes the snapshot files average 823 KB a run (1.96 MB at most, 19.3 MB a batch); the
  task logs average 314 KB (906 KB at most, 7.4 MB a batch).
- The new fields answer seed 2's open question at once. At 10 h the step is the Oil Well, short
  only of Iron (`[25, 1]`), while all 5 Smelters stand idle "Holding: 40 Copper" and the bot wants
  nothing at all: seed 2's `wants` is empty from about 4 h to 20 h (739 of the batch's 4,194
  snapshots have none). Nothing demands Iron, so no Smelter is turned to it. That is left to its
  own change.
