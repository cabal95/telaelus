# Committed player tasks: a goal, an end, and a fallback

- Status: Implemented
- Id: 2612091716-committed-player-tasks
- Depends-on: 2612091447-bot-diagnostics

## Summary

The bot's player commits to a task with a goal ("Stone for the Oil Well") and keeps it until the
goal is met, something prevents it, it stops making progress, or an emergency takes over, instead
of choosing again from scratch every game second. A task that fails marks that way of meeting the
need as failed for a while, so the next choice falls through a fixed order of other ways. The
patches that each gave one kind of task some persistence go.

## Motivation

The bot thinks every game second, and each think starts by clearing the player's task and letting
every pass claim one by fixed priority. Nothing remembers why the player was doing what it did a
second ago. Persistence was then patched in, one kind of task at a time: harvest stickiness
(`_idleHarvest`), harvest trips (`Trip`, `HoldTrip`), the explore turn-taking
(`ShareWithExplore`), and the stopgap exploring's 10-minute progress bound. Each balance change
shifts the timing under them and needs another.

The diagnostics show the cost:

- Over the last batch the player's purpose changed 17,713 times in 345 game hours (51 an hour),
  and 11,228 of those were a switch and a switch back within 30 seconds (32 an hour).
- The stalls of the last changeset were all a task that kept going with nothing to show for it
  (seed 11 exploring for 30 minutes without a new cell) or a task that never got the player's time
  (an Oil Well waiting on 20 Stone a field in range could give).
- A person playing works the other way: they start harvesting because they need 20 Wood for
  something, and do not think about it again until they have it, the field runs out, or a
  blackout calls them away.

This is the first step toward the goal set for the bots: a balance change should need no new bot
code, and a run that fails to launch other than by timing out should mean something is badly
broken.

## Design

### Tasks

A task is what the player body does, with why and how it ends:

| Field | Meaning |
|---|---|
| Kind | Harvest (a field), Collect (a building's buffer), Explore (for a deposit), Wander (explore the frontier with nothing else to do). |
| Need | What it serves: a resource short for a step, a fuel for a burner, a full buffer, a deposit not found. |
| Goal | When it is done: the need used (Harvest: the step that wanted the resource placed or researched), a buffer emptied (Collect), a field of the deposit known (Explore for a deposit). |
| Progress | What it measures each think: the stock of the resource rising (Harvest), items collected (Collect), new cells explored (Explore), or distance closed while walking to the work. |
| Started | Game seconds, for its time limit. |

A trip is no longer its own thing: a Harvest of a far field is walked to and worked like any
other.

A Harvest takes the workable field of its resource nearest the player, not the HQ: what the player
harvests goes straight to the stockpile wherever it stands (`Harvest` adds it with no carrying), so
a player out at the frontier needing Stone works a Stone field near it instead of walking home.
Choosing a field for an extractor is unchanged (network reach first, nearest the HQ), since there
distance from the network is what counts.

A Harvest's goal is the need, not an amount gathered. Counting what the player picks up would end
the task with the step still short whenever something else eats the resource (Rock Crushers eating
Stone on seed 11). Ending when the stock first covers the need would leave a race: the bot places
in the think after it can afford it, a sim second later, and a consumer starting a cycle in that
second, or another command taking the think's one action, leaves it short again. So the player
keeps harvesting until the step's placement or research actually spends the stock; the extra is a
second or two of harvesting, kept in storage. No buffer amount is needed, at any think rate.

### How a task ends

Each think checks only the running task's end conditions, in this order:

1. **Emergency.** An emergency candidate exists (below) and the task is not one: the task is
   suspended and the emergency runs; the task resumes afterwards if it still has a reason.
2. **Done.** Its goal is met: for a Harvest, the step that wanted the resource is placed or
   researched, or the stock has covered the step's need for 30 seconds without being used (the
   step waits on something else, such as a spot, reach, or another resource, and the player is
   free for other work).
3. **Prevented.** It cannot go on: the field is gone or unreachable, storage for the resource is
   full, the buffer is empty, the deposit is now known (Explore), or its need is gone (the step it
   served is done).
4. **No progress.** Its progress measure has not moved for its window: 2 minutes for Harvest and
   Collect (walking counts while the distance to the work shrinks), 10 minutes for Explore. A
   Harvest whose stock does not rise because consumers eat it as fast as the player gathers ends
   here: hand-harvesting cannot win that race, and the passes that build extractors or switch off
   consumers take over.
5. **Time limit.** 30 minutes for any task, so a slow task yields once in a while and the choice
   is made again with fresh state.

A task that ends Done or by Time limit simply frees the player. One that ends Prevented or by No
progress marks its way of meeting the need (the need and the task kind, and the field for a
Harvest) as failed for 10 minutes.

### Choosing a task

Only a free player chooses. The passes that claim tasks today (`CollectFuelByHand`,
`CollectByHand`, `DemandDeposit`, `HandHarvest`, `Explore`, `IdlePlayer`, `ExploreForStopgaps`)
become proposers: each think they add candidates (kind, need, goal) instead of setting the task,
and they skip any way marked failed. The free player takes the first candidate by the same fixed
priorities as today (collect 5, early harvest 4, explore 3, far harvest 2, idle harvest 1, then
explore for a stopgap), so the order of preference does not change; what changes is that it is
kept.

Within one need the failed marks give a fixed order of fallbacks: Explore when no field is known,
Harvest of the nearest field, Harvest of the next field, and so on. A need whose every way has
failed is left until a mark runs out, and the passes that build extractors or fall back to another
input (unchanged) work on it meanwhile.

### Wandering when there is nothing to do

A player with no candidate at all goes exploring for its own sake, as a person does while the base
runs itself and research ticks away. Over the last batch the player stood idle 110.0 of 346.5 game
hours (32%), in 158 stretches of over 10 minutes (79.5 h in all), the longest 92 minutes (seed 20
at 13.2 h); at tier 2 with every step automatic and nothing yet needing Rare Earths, no pass
proposes anything.

- **Wander** takes the explorer's next frontier cell from the HQ within the explore radius, the
  same frontier an Explore for a deposit walks.
- **Goal:** 1,500 new explored cells (about 10 to 15 game minutes at the rates the batch shows),
  then the player chooses again and, still with nothing to do, starts another.
- **It yields only to work that matters.** Unlike every other task, a Wander ends as soon as a
  pass proposes an emergency, a Collect, a Harvest for a step that waits on it, or an Explore for a
  deposit (`ended: work`), since it serves no need. The idle harvest ("short, nothing else to do")
  is filler, not a need, and ranks with Wander: the player chooses between them only when a Wander
  ends, never in the middle of one, so a resource running a little short never calls it home.
- **Commands never call it back.** Placing, upgrading, research, switching buildings, and buying
  trucks are commands the sim takes wherever the player is (`TryPlaceBuilding` has no player
  check), so they go on while the player wanders. An Explore for a deposit takes over from where
  the player stands, so it never walks the player home either.
- **No progress** for 10 minutes (no frontier left in reach) ends it and marks Wander failed for
  10 minutes, so a world explored out leaves the player idle rather than walking in place.

Fields found while wandering are found before they are needed, so a later Explore for a deposit
(Rare Earths, Crude Oil) may never be needed at all.

### Emergencies

Only two kinds can take a busy player: collecting fuel by hand for a burner while power is short,
and collecting a full buffer that has stopped a building no truck can reach. Both are what
`CollectPriority` covers today.

### What goes

- `_idleHarvest` stickiness, `Trip`, `HoldTrip`, `TripDistance`, `TripBatch`, `TripSeconds`: a
  committed Harvest keeps its field.
- `ShareWithExplore` and `_exploreWanted`: a deposit not found is Explored when the player is
  free, and a harvest that holds the player ends by its goal or time limit.
- The stopgap exploring's progress bound (`_lastExplored`, `_exploredChangedAt`,
  `StopgapExploreSeconds`): an Explore ends by No progress.

The bot's building commands, research, power, storage, and fallbacks between inputs are unchanged
and still run every think. How often those run is the next step (see Decisions).

### Diagnostics

The task log gains a line when a task ends, with `ended` (`done`, `prevented: <why>`, `no
progress`, `time limit`, `emergency`), and the snapshot gains `failed`: each way marked failed and
the game seconds left on its mark.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.cs`: `PlayerTask` gains need, goal, progress, and start;
  `WanderTask`, chosen only with no candidate and ended by any but the idle harvest; a player
  Harvest's field chosen nearest the player (a player-relative choice beside `FieldFor`, which
  extractors keep using); a
  task runs until an end condition; `Claim` becomes `Propose`, collected into candidates the free
  player chooses from; the failed marks; the end checks; `IdlePlayer`, `HoldTrip`, `ApplyTask`
  reworked; trip state removed.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`, `PlannerBot.Capacity.cs`,
  `PlannerBot.Hauling.cs`: the claim sites propose; `ShareWithExplore` and the stopgap progress
  bound removed.
- `src/Telaelus.Bots/Run/BotRun.cs`, `Run/Snapshots.cs`: the task log's end lines and the
  snapshot's `failed`.

## Blueprint updates

- `docs/blueprints/bots.md`: the player's tasks (kinds, goals, end conditions, emergencies, failed
  marks, choosing) replace the per-think claim description; the task log's `ended` and the
  snapshot's `failed`.

## Verification

- Bot tests for Wander: a player with no candidate starts a Wander and ends it at 1,500 new
  cells; a Harvest for a waiting step ends a Wander at once, an idle harvest does not, and a
  building placed meanwhile does not; a Harvest proposed far from the HQ takes the field nearest
  the player; a map with no frontier left in reach ends it
  No progress and leaves the player idle for the mark.
- Bot tests, one per end condition: a Harvest keeps going until its step is placed, not when the
  stock first covers it, and a consumer taking some in between does not leave the step short; a
  Harvest whose stock covers a step that cannot be placed ends Done after 30 seconds; a Harvest
  against a consumer eating faster than the player gathers ends No progress; a field
  worked out ends it Prevented and the next Harvest takes the next field; an Explore with no new
  cells for 10 minutes ends No progress and is not chosen again for 10 minutes; a fuel collect
  during a power shortfall suspends a Harvest, which resumes after; a task ends at 30 minutes.
- The existing bot tests pass, including the far-Sand trip test (`SandBeyondTheHomeReachIsFetchedByHand_WithoutTurningBackForNearerWants`)
  and the stopgap test.
- The 24-world batch at 30 h, set against `20261209-143342-diagnostics` with `compare`: every
  world launches; idle time well down from 32%; think wall time reported beside the last batch's
  (6,152.6 s); total and median game time no worse than the noise seen between repeat runs
  (about 2 h a world); purpose changes per game hour and switch-backs within 30 seconds well
  down from 51 and 32.
- Integration tests are not touched (bots only).

## Decisions

- Windows and marks to start: 2 minutes without progress for Harvest and Collect, 10 for Explore
  and Wander, 30 for any task, a 30-second grace once a Harvest's stock covers its need, a
  10-minute failed mark, and 1,500 cells for a Wander; tuned only if the batch shows a reason.
- Seed 2's empty wants is looked at on its own, not here.
- A player with nothing to do wanders the frontier (added at review). Only work that needs the
  player and matters ends a Wander; the idle harvest and commands do not. A player Harvest takes
  the field nearest the player (both added at review).
- Thinking stays every game second here. The plan layer (building, upgrades, research, power,
  storage, input fallbacks) still runs in full each second, since it acts through commands and not
  the player; the player layer checks the running task's end conditions, the candidates that could
  interrupt it, and chooses only when the player is free. Think wall time is reported against
  `20261209-143342-diagnostics` with no target. How often the plan layer runs is a separate
  changeset right after this one, starting with a profile that splits think time by pass.

## Implementation notes

Where the build departs from the design above, found while running seed 7 to tier 2:

- **Harvest progress is the field giving to the player**, not the stock rising. On seed 7 the
  Smelters ate Copper Ore as it landed, so a stock measure ended every Copper harvest No progress
  while the harvest was the only thing feeding them. A harvest a consumer outpaces is now bounded
  by the 30-minute limit instead.
- **A stopgap Explore is filler.** It gives way to anything above an idle harvest, as a Wander
  does (`ended: work`). Held like other tasks, it kept the player out for 30 minutes while
  bootstrap Coal harvests waited.
- **An Explore ends Done when no pass proposes the same Explore** (deposit and priority). Matched on
  the deposit alone, an Explore for Sand lived on as the stopgap Explore after Sand fell back to
  the Rock Crusher.
- **An Explore that finds no frontier ends `prevented: no frontier`**, and its mark tells the
  step the deposit is not to be found (blocker and fallback), as the explorer returning nothing did.
- **A field searched for an extractor spot in one think is not searched again that think.**
  Several passes demand the same deposit, and while the network reaches out for a field every one
  of them repeated the full spot search (up to 4 a think); that search was 90% of think time on
  seed 7. This is a speed fix only, outside the player.

- **The idle harvest is filler too**, as Decisions says, and gives way to work like a Wander and a
  stopgap Explore. Held for its 30 minutes, it kept seed 20's player on Wood while each short
  Coal harvest that Steel needed waited behind it; the Smelters starved, the Outpost toward Rare
  Earths waited on Steel for 2.8 h, and the run stalled.

## Results

Batch `20261209-165745-committed-tasks-2` (24 worlds, 30 h) against `20261209-143342-diagnostics`:

| | Baseline | This change |
|---|---|---|
| Outcomes | 24 Reached | 23 Reached, 1 Timeout (seed 2) |
| Total game time | 346.5 h | 309.1 h |
| Median | 13.1 h | 11.7 h |
| Idle | 110.0 h (32%), 158 stretches over 10 min, longest 92 min | 1.6 h (1%), none over 10 min |
| Purpose changes | 17,713 (51.1 an hour) | 5,060 (16.4 an hour) |
| Switch-backs within 30 s | 12,186 (35.2 an hour) | 2,067 (6.7 an hour) |
| Think wall time | 6,152.6 s | 4,114.4 s |
| Sim wall time | 1,155.6 s | 936.8 s |

Switch-backs here count an A, B, A purpose sequence whose B lasted 30 s or less, the same way for
both batches. Seed 20 reached at 11.3 h (15.5 h before); seed 12 at 15.4 h (22.5 h); 7 worlds
took longer, the most seed 19 (+2.1 h) and seeds 2 and 13 (+1.9 h).

**Seed 2** timed out at 30 h; the baseline reached at 28.1 h. It is a far-deposit outlier, not a
bot fault: its nearest Crude Oil lies about 247 map cells from spawn, and both batches found it
only after about 170,000 explored cells (68,100 s in the baseline, 75,600 s here). Until then the
Oil Well step explores rather than pricing the building, so the bot waits ("waiting for 25 Iron
for Oil Well") with no wants. This is the empty-wants lead set aside in Decisions; as with its
Sand (253 cells out), the world is kept as an outlier.

An earlier batch, `20261209-161717-committed-tasks`, ran before the idle harvest gave way to work:
22 reached, seed 20 stalled and seed 2 timed out, total 304.9 h, median 11.5 h.

Bot tests: 96 pass (3 new in `TaskTests`: a Harvest takes the field nearest the player; an
Explore with no frontier ends prevented and marks its way; on seed 13 to tier 2 every end has a
known reason, each Wander done covers 1,500 cells, a Wander never yields to filler, and each
emergency hands the player to a Collect and the stopped Harvest comes back). Not written as their
own tests: the 30 s covered grace, a worked-out field leading to the next, and the 30-minute
limit, which the batch exercises but no test pins.
