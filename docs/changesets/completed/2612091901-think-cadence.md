# Think cost: stop repeating the search while the network reaches out

- Status: Implemented
- Id: 2612091901-think-cadence
- Depends-on: 2612091809-relay-route-step

## Summary

The bot thinks every game second, and thinking is 77% of a batch's wall time. We planned to look at
the cadence once we knew which passes cost the time. Measured, the cost is not the cadence. It is
one search repeated every think: looking for a spot for an extractor whose field lies beyond the
network, only to find again that the network has to reach out first. This change remembers that
result until the network changes, keeps the 1-second cadence, and records think time per pass in
every run report.

## Motivation

The measurements come from throwaway timers and a sampling trace (`dotnet-trace`), all removed
afterwards. The runs were seeds 1, 2, 6, and 24 to launch, with the code at da58e06.

Think time by pass, as a share of each run's think time:

| Pass | Seed 1 | Seed 2 | Seed 6 | Seed 24 |
|---|---:|---:|---:|---:|
| StepNeed | 50% | 22% | 58% | 63% |
| UpkeepNeed | 39% | 47% | 3% | 2% |
| ApplyTask | 6% | 13% | 20% | 23% |
| ThroughputNeed | 2% | 9% | 16% | 8% |
| The other 11 | 3% | 9% | 3% | 4% |

Under StepNeed, 99% of the time is `Placement.Search`, reached through `PlaceExtractor` and
`FindSpot`, with `Simulation.CanPlace` 65% of it. Under UpkeepNeed, half is `SaveFuel`, which
reaches the same search through `AddExtractorFor`. ApplyTask is the explorer's path search
(`Explorer.Next`, then `Simulation.FindPath`).

Counting each spot search by building, purpose, and outcome over seeds 1 and 2 shows they are
nearly all failures that recur:

| Searches | Seconds | Building (purpose), outcome |
|---:|---:|---|
| 16,354 | 76.5 | Lumber Camp (more Wood), none: reaching out |
| 3,709 | 32.3 | Drill Rig (works Rare Earths), none: reaching out |
| 1,368 | 8.9 | Mine (more Stone), none: reaching out |
| 1,145 | 7.9 | Mine (works Stone), none: reaching out |
| 1,235 | 4.0 | Mine (works Copper Ore), none: reaching out |

These two runs spent 185 s thinking in all, and more than 130 s of it went to these five rows.
"Reaching out" means the search found a spot only off the network, and `ExtendNetwork` took that
think's step toward it. That step is often a wait: for the hub's cost, for a research project, or
for a Relay's stock. No hub or Relay was under construction in any of these. The next think starts
from nothing, runs the same wide search, finds the same offline spot, and waits again. This goes on
every game second for as long as the wait lasts.

The searches that end "placed" are cheap in total (about 1 s each kind per run). Cutting the
cadence to every 5 seconds would cut these repeats about fivefold, but it would also slow every
reaction (power shortfalls, emergencies, the end of a task) and shift every run's outcome. Removing
the repeats costs no reactions.

## Design

### Remember a reach-out until the network changes

The bot keeps a map from extractor and field, `(BuildingKey, field id)`, to the offline spot its
last search found while reaching out, with the network's state at that time.

- **Network state.** Two counts, worked out once a think (`NetworkState`): online anchors, hubs,
  and Relays, and hubs and Relays under construction. Any change to them means a search could now
  find an online spot it could not find before. Explored cells were dropped from the state at
  implementation: they change every think while the player explores, which would have cleared the
  memo whenever it was needed most. A field the bot knows lies on explored ground already, and new
  ground does not widen the network's coverage. The 120-second retry catches anything else.
- **Reuse.** When `FindSpot` is asked for that extractor beside that field and the remembered state
  still matches, it skips the search. It hands the remembered offline spot straight to
  `ExtendNetwork`, as the search would have, keeps `_reachingOut` set, and sets the same blocker.
- **Forget.** The entry goes when the network state changes, when the spot can no longer be placed
  at all (`CanPlace` refuses it, a single test), or after 120 game seconds (`ReachOutRetrySeconds`)
  as a safety net.

The memo for one think (`_searchedThisThink`) stays. It stops several passes asking for the same
field from searching again within one think. The new memo carries that across thinks.

### Think time per pass in the report

`PlannerBot` times each of its 15 passes with a `Stopwatch` (start and stop around each call, a few
hundred nanoseconds a think). `RunReport` gains `WallPassSeconds`, a sorted map of pass name to
seconds. `summary.md` adds a line under the wall time with the batch's top five passes and their
shares, so a regression in one pass shows in any batch. Like the other wall times, these numbers
vary run to run and are not compared in `compare`.

### Two passes, timed on the same four seeds

The change goes in two passes, each timed on seeds 1, 2, 6, and 24 to launch (`--max-hours 30`),
so every step has numbers to compare against the one before:

1. **Baseline.** The four seeds at da58e06, before any change, with the per-pass timers
   added first so the baseline has the same breakdown.
2. **Pass 1.** The reach-out memo, at the 1-second cadence. This pass must show the speedup in
   think time, and the pass breakdown must show the repeated searches gone.
3. **Pass 2.** The same four seeds at a 5-second and then a 15-second cadence, on top of pass 1.
   `run` gains `--think-seconds <s>` (default 1) to set `BotSettings.ThinkSeconds`.
   `ActionsPerThink` scales with the cadence (`max(1, round(ThinkSeconds))`), so the bot can act
   as often per game hour as it does at 1 second. Otherwise a slower cadence would also throttle
   building and confuse the comparison.

For each run, the table records outcome, game hours, think wall seconds, and total wall seconds. If
a slower cadence is clearly better (much less wall time, no worse outcomes or game hours), the
cadence is tuned between the measured values and the best one becomes the default. Otherwise the
default stays 1 second and `--think-seconds` remains for experiments.

Once the cadence is settled, a full batch of seeds 1 to 24 confirms that every seed still reaches
launch.

### What does not change

Pass 1 keeps one think a game second, and no pass changes its decisions. A remembered search
returns what the search found when the network was last in the same state.

There is one known difference. `Placement.Search` breaks ties with the bot's random tie stream
(`BotStream.Ties`), so skipped searches draw fewer numbers from it, and later tie-breaks can fall
differently. Runs stay deterministic per seed, but individual runs may move a little against the
baseline. The batch shows how much.

### Left for later

- `ApplyTask`, the explorer's path search, is 6% to 23% of think time. Its own memo, a frontier
  path kept until the player strays from it, is a separate change if the next batch shows it
  leading.
- The search itself (`CanPlace` and the ring checks per candidate) could be made cheaper. With the
  repeats gone, the remaining searches are the useful ones, so this waits for the new numbers.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: the reach-out memo, read and written in `FindSpot`
  and `PlaceExtractor`; the network state; `ReachOutRetrySeconds`.
- `src/Telaelus.Bots/Bot/PlannerBot.cs`: compute the network state once a think, and time the
  passes.
- `src/Telaelus.Bots/Run/RunReport.cs`, `Run/BotRun.cs`, `Run/Summary.cs`: `WallPassSeconds` and
  the summary line.
- `src/Telaelus.Bots.Tests`: tests for the memo.
- Pass 2: `src/Telaelus.Bots/Program.cs` and `Run/Runner.cs` gain `--think-seconds`, and
  `ActionsPerThink` scales with it; `BotSettings.ThinkSeconds` changes only if a slower cadence wins.

## Blueprint updates

- `docs/blueprints/bots.md`: the reach-out memo beside the one-think memo; the per-pass wall times
  in the report and summary; the measurements behind keeping the 1-second cadence.

## Verification

- Test: on the seed 2 fixture save (its far Outposts reaching out), `PlannerBot.SpotSearches`
  counts the searches over 30 thinks after the first; with the memo off it is one a think.
- Test: a remembered reach-out is searched again the think after the network changes (a Relay
  placed online), so it still finds an online spot the change opens.
- Timings: the baseline, pass 1, and the 5- and 15-second cadences on seeds 1, 2, 6, and 24, in a
  table in Results.
- Batch, after the cadence is settled: seeds 1 to 24 to launch, `--max-hours 30`, compared against
  `20261209-175630-relay-route`. Expected: think wall time down by half or more (the five rows
  above alone are about 70% of think time on seeds 1 and 2), all 24 reached, and total game time
  within a few percent. The per-seed changes are reported, with an explanation for any that moves
  by more than an hour.
- Bot tests pass.

## Decisions

- Two passes, timed on seeds 1, 2, 6, and 24 each time: the memo at 1 second first, then 5-second
  and 15-second cadences, with the cadence tuned further only if slower is clearly better (decided
  at review).
- The per-pass wall times go in every report (agreed at review).
- A full 24-seed batch runs only once the cadence is settled (decided at review).

## Results

### Timings on seeds 1, 2, 6, and 24

Each batch ran the four seeds to launch together (4 threads), so the wall times per run include
contention and compare only within this table.

| Batch | Seed 1 | Seed 2 | Seed 6 | Seed 24 | Think | Batch wall |
|---|---|---|---|---|---:|---:|
| Baseline (`cadence-baseline`) | 10.6 h | 26.0 h | 18.5 h | 23.9 h | 449.8 s | 182.6 s |
| Pass 1, memo at 1 s (`cadence-pass1`) | 10.3 h | 22.8 h | 18.4 h | 23.9 h | 159.2 s | 87.7 s |
| 5 s cadence (`cadence-5s`) | 10.0 h | Timeout | 19.6 h | 27.5 h | 122.9 s | 75.6 s |
| 15 s cadence (`cadence-15s`) | 11.3 h | Timeout | Timeout | Timeout | 79.8 s | 61.5 s |

- **Pass 1** cut think time by 65%. Per run: seed 1 went from 109.7 to 23.6 s, seed 2 from 151.7 to
  45.0 s, seed 6 from 92.6 to 41.9 s, and seed 24 from 95.8 to 48.6 s. By pass, StepNeed fell from
  198 to 50 s and UpkeepNeed from 120 to 16 s. ApplyTask (67 to 59 s) is now the largest pass on
  three of the four seeds.
- **Slower cadences** saved only 14% (5 s) and 30% (15 s) of the batch's wall time over pass 1,
  because the sim's own steps are now a large share. They lost launches: at 5 s seed 2 timed out
  and seed 24 took 3.6 h longer, and at 15 s three of the four timed out. Exploring slowed with the
  cadence (explored cells per exploring hour, seed 24: 13,205 at 1 s, 11,443 at 5 s, 6,291 at
  15 s). The likely cause, not verified, is that the player finishes each short walk the explorer
  gives it and stands until the next think.
- **Decision:** the cadence stays 1 second. `--think-seconds` stays for experiments, with actions
  scaled to it.

### Findings: what a slower cadence would need

A slower cadence lost on exploring-bound seeds because, most likely (not verified), the player sits
idle between thinks. Each think gives the player one short walk: to the explored cell beside the
next frontier cell, or one leg of a route. At walking speed that takes a second or two, and the
player then stands until the next think. Explored cells per exploring hour fell with the cadence on
every seed, by about 15% at 5 s and about half at 15 s.

For a cadence above 1 second to pay, each think would have to hand the player enough work to fill
the time until the next one. For exploring, that means planning a chain of walks rather than a
single one. If one walk takes about 1.2 s, a think at 5 s should queue at least four walk targets
into the fog, assuming the ground between them can be crossed. It then stops early, and replans,
as soon as something blocks the route (a mountain, a river, lava). The same idea applies wherever
the player waits on the next think: a hand harvest that fills up, or a task that ends early. The
alternative is to think early whenever the player goes idle. Either is worth pursuing only if bot
speed matters again. At 1 second the think cost is now small enough that neither is needed.

### Full batch at 1 second

`20261209-185044-think-memo`, seeds 1 to 24 to launch, against `20261209-175630-relay-route`:

- 24 reached (as before), 295.4 h in all (was 303.5 h), median 11.0 h (was 11.7 h), blackout
  12.8 h (was 17.6 h).
- Think time 1,805 s (was 3,978 s, down 55%), now 61% of wall time (was 77%). By pass: StepNeed
  49%, ApplyTask 19%, UpkeepNeed 15%.
- Six runs moved by more than an hour. Each splits from the baseline early, on a different spot
  or timing once the tie stream draws differently, and then plays a different game:
  - Seed 2 was 3.2 h sooner: its first Bridge came at 1.4 h instead of 2.1 h, and it found Crude
    Oil at 18.0 h instead of 20.9 h.
  - Seed 13 was 3.2 h sooner: an earlier Bridge and Powered Mining, and blackout down from 4.1 h
    to 1.6 h.
  - Seed 19 was 3.2 h sooner: blackout down from 2.2 h to 0.1 h.
  - Seed 18 was 1.0 h sooner.
  - Seed 5 was 1.0 h later: its Small Hub came at 0.8 h instead of 4.3 h, but Steel came later.
  - Seed 12 was 1.5 h later: it found Rare Earths at 14.7 h instead of 13.2 h.
  None shows a new blocker.
- The 101 bot tests pass, and the suite runs in 56 s (was 2 min 55 s).
- Tests `AReachOut_IsNotSearchedAgain_WhileTheNetworkStands` (10 searches in 30 thinks, against
  30 with the memo off) and `AReachOut_IsSearchedAgain_OnceTheNetworkChanges`.
