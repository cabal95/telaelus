# Truck Unreachable Retry

- Status: Implemented
- Id: 2612042305-truck-unreachable-retry
- Depends-on: 2612042135-bot-run-performance

## Summary

A truck that found no path to a collector searches for it again only once more ground has been
explored and 5 game seconds have passed, instead of every time the player reveals ground.
Building, roads, and a field running out still let it search at once.

## Motivation

- The unreachable set (collector, truck pairs whose path search failed) cleared on every newly
  explored map cell. The player reveals ground each time they enter a new map cell, about 1.5
  times a second while walking into the fog, so every idle truck with a load waiting at a cut-off
  or far collector searched again, to the 60,000-cell limit, each time.
- On world 24 (2612042135-bot-run-performance's slowest world) all 584 such searches came in one
  12-minute burst at 21:45 to 21:57 game time: the bot explored without a break while four idle
  trucks each retried one collector 146 times, 316 searches in the busiest minute. They were 14%
  of all the cells that run searched. A player who stops exploring to tend their buildings rarely
  meets this; a bot that never stops meets it every time, and when a player does meet it, it is
  several of the slowest searches there are every second.
- Replaying that log against a delay per pair: 2 s leaves 200 searches (2.9 times fewer), 5 s
  leaves 104 (5.6 times), 60 s leaves 28 (21 times), 5 minutes leaves 12 (49 times).

## Design

- Each unreachable entry keeps when its search failed, on the trucks' own clock (seconds stepped
  since the world was made or loaded, so runs stay deterministic), and the explored count then. A
  truck skips a collector while nothing has been explored since its entry, or while the entry is
  younger than `UnreachableRetrySeconds` (5); otherwise the collector is a candidate again, a
  failed search refreshes the entry, and a search that finds a path removes it.
- Exploring no longer clears the set; it only makes entries 5 s old or more eligible again. The
  whole set still clears at once when a building is placed or removed and when roads or bridges
  change, and now also when a used-up field is removed, since its cells become walkable.
- `NoTruckCanReach(collector)` keeps its meaning (every truck's last search found no path).
- Saves keep the pairs only, as today: a loaded entry is searched again once, after a delay.
- 5 s is a delay nobody would see: a truck's trip takes far longer, and a way opened by exploring
  is found within seconds.

## Code changes

- `src/Telaelus.Sim/SimulationTrucks.cs`: the unreachable set becomes a map from (collector, truck)
  to the clock time its search failed and the explored count then; `UnreachableRetrySeconds`, the trucks' clock (advanced in
  `StepTrucks`), `MarkUnreachable`, and `RecentlyUnreachable` used by `TryDispatch`; a found path
  removes the entry.
- `src/Telaelus.Sim/SimulationFog.cs`: a newly explored map cell no longer clears the set.
- `src/Telaelus.Sim/Simulation.cs`: removing a field clears the set.
- `src/Telaelus.Sim/SimulationSave.cs`: saves the pairs; loading restarts the clock, each entry
  failed at 0 with no explored count, so it is searched again once after the delay.
- `src/Telaelus.Sim.Tests/TruckTests.cs`: a collector reachable only through fog is tried again
  only after the delay once the fog lifts; a cut-off collector stays unreachable while nothing is
  explored; placing a building lets it be searched at once.

## Blueprint updates

- `docs/blueprints/buildings.md` (trucks): the retry delay and what clears the set.
- `docs/blueprints/saving.md`: entries are saved without when they failed.
- `docs/blueprints/testing.md`: the truck tests above.
- `docs/blueprints/bots.md`: `NoTruckCanReach` is as of each truck's last search.

## Verification

- `dotnet test src/Telaelus.Sim.Tests`, `dotnet test src/Telaelus.Bots.Tests`, and
  `dotnet test src/Telaelus.Integration.Tests` pass.
- The full run, side by side with the build before this change (6 threads each, at the same time):
  24 of 24 Reached, median launch close to the baseline's, core-seconds recorded.

## Results

Measured side by side (both builds running at once, 6 threads each, so both see the same machine
conditions; batch-to-batch wall times on this machine vary by 20% or more for identical runs):

- A first version retried every 5 seconds whether or not anything was explored. Runs identical to
  the baseline were unchanged (0.99x) and world 24 was 16% faster (225 s to 193 s), but three
  worlds took a different course and got far slower (world 7 from 36 s to 135 s): a far collector
  cost a limit-length search every 5 seconds all game long, where the old set never retried it
  until something changed. Retrying only once more ground is explored fixed that.
- The corrected rule, side by side with the build before it: 24 of 24 Reached, median launch
  9:37 against 9:43, core-seconds 2,720 against 2,652 (0.98x), and 0.99x on the 20 runs identical
  to the baseline's. Worlds 2 and 24 (the slowest, identical runs) were 9% faster.
- The batch timing is too noisy to show more: two baseline batches differed by 15% in total, and
  one identical world 12 run took 212 s in one process and 307 s in the other while both ran at
  the same moment. The change removes the repeated searches it targets (584 to about 100 on world
  24, by replaying the log); its effect on a whole batch is within that noise.

**Deviations.**
- The retry needs more ground explored as well as the delay (the first version above).
- Verification compares side by side with the build before, not against 316 s from an earlier
  batch, since batch wall times on this machine are not repeatable enough.
