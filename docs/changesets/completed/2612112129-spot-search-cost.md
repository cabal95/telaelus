# Spot search cost: stop dropping found spots, and search less to find them

- Status: Implemented
- Id: 2612112129-spot-search-cost
- Depends-on: 2612111510-server-gc

## Summary

The bot's spot search is the largest cost left in a think, and in seed 13 it is about half of the
whole run: Water Pump searches that take about 0.9 s each, three in four of them found and then
thrown away because the think had no action left. This change keeps a found spot until an action
can place it, makes `Placement.Search` do less work for the same answer, searches for pump spots
beside known water instead of across whole circles, and records every run's searches in its report.

## Motivation

Seeds 2 and 13 take about the same wall time (100 s and 107 s, run as a pair on two threads in
`20261211-152232-prof-pass`), for 22.8 and 9.6 game hours. Seed 13's thinking costs 3.3 times as
much per game hour:

| Pass, per game hour | Seed 2 | Seed 13 |
|---|---:|---:|
| CapacityNeed | 0.05 s | 3.08 s |
| StepNeed | 0.50 s | 2.91 s |
| UpkeepNeed | 0.60 s | 1.93 s |
| ApplyTask | 0.95 s | 0.72 s |
| All thinking | 2.83 s | 9.21 s |

A sampling profile of seed 13 alone (`dotnet-trace`, `dotnet-sampled-thread-time`) puts 75% of the
run in `Placement.Search` and 60% in `Simulation.CanPlace` under it. Most of it comes through
`BuildProvider`, from `CapacityNeed`'s `SwitchBackOn` (31%), `SaveFuel` (15%), and `GrowWood`
(12.5%). Sorting the candidates is 7%.

Throwaway counters (since removed) timed every spot search in seed 13 by building, purpose, and
outcome:

| Searches | Seconds | Building (purpose), outcome |
|---:|---:|---|
| 41 | 29.2 | Water Pump (supplies Water): found |
| 82 | 0.9 | Lumber Camp (more Wood): reaching out |
| 13 | 0.2 | Drill Rig (works Rare Earths): reaching out |
| about 140 | under 2 | every other kind |

Only 10 Water Pumps were built. A second count showed why: 31 of the 41 searches found a spot,
and `BuildNow` then returned at `!_context.CanAct` and dropped it. The next think searched again.
The same happened, less often, to Warehouses (14), Small Hubs (6), Burner Generators (6), Relays
(7), and Mines (15 across five deposits). Seed 13's actions run short because it switches
buildings off and on again constantly (1,124 and 1,123 times in 9.6 h).

A pump search is costly for three reasons:

- `SearchesFor` gives a pump the radii 40, 80, 120, and 160 around the HQ. Each one lists every
  anchor and facing in its circle (about 320,000 at 160, with four facings for a pump) and sorts
  them all before testing any.
- `Placement.Find` runs `Search` twice, first avoiding Sand and then allowing it, and `FindSpot`
  runs `Find` twice per radius, online and then offline. A radius that finds nothing is searched
  four times, and the next radius tests the inner circle again.
- Nearly every candidate on land fails, at `CanPlace`, until the circle reaches water.

Seed 2's profile is spread more evenly: placement search 27%, the explorer's path search
(`PlanWalk`, `FindPath`) 18%, `Crossing.Find` 9%, and 9% copying memory (`Buffer._Memmove` under
`Array.Copy`, likely the candidate list growing, not verified).

## Design

The change goes in two parts. The first leaves every game exactly as it was and only removes
work. The second changes what the bot does, slightly.

### Part 1: the same answers for less work

**Search counters in the report.** `Placement.Find` counts every search it runs, by building,
purpose, and outcome (found online, found offline, none), with its wall time. Counting there
covers every caller, not only `FindSpot`: the network's hub, Outpost, and Relay searches in
`ExtendNetwork` and the Relay route, and the Water Wheel's river check. Each caller passes a short
purpose label: `FindSpot` passes the `why` given to `BuildAt` (such as "supplies Water"), and the
others name themselves (such as "reaches the network out" or "river check"). The counts go to a
`SearchLog` the caller hands in (the bot's own, so parallel runs never share one). `RunReport`
gains `SpotSearches`, rows of building, purpose, outcome, count, and seconds, sorted by seconds.
`summary.md` adds a line with the batch's three costliest rows. Each count costs two clock reads
and a dictionary update, under a microsecond against searches of 0.05 ms to 1 s. A report gains
about 30 to 50 rows (2 to 4 KB). Like the other wall times, the seconds vary run to run and stay
out of the digest. `PlannerBot.SpotSearches` (the count the tests use) stays.

**One pass for both Sand rules.** `Placement.Find` tests each candidate once and tracks two
results as it goes: the nearest spots off Sand and the nearest spots on any ground, each with its
own 10% window and `MaxTies` limit. It returns the off-Sand pick if there is one, else the other,
drawing from the Ties stream once, as now. The candidates, their order, and the draw are the same,
so the answer is the same.

**Skip what a smaller radius already tested.** When `FindSpot` moves on to a wider radius, every
candidate within the previous radius has already failed, online and offline, this think. `Search`
takes a minimum distance and skips those candidates, so a pump searches the disc out to 40, then
the band from 40 to 80, then 80 to 120, then 120 to 160, instead of four discs from the center.
Same answer.

**Order candidates by ring, not by sorting all of them.** Candidates go into buckets by whole
distance (one bucket per fine cell of radius), and each bucket is sorted only when the search
reaches it, by the same key as now (distance, then x, z, facing). A search that finds its spot
near the center never sorts the rest. The list is sized up front. Same order, so same answer.

Part 1 is checked by its digest: every run's command digest and game time must match the batch
before it exactly.

### Part 2: keep a found spot, and look for pumps beside water

**Keep a found spot until it can be placed.** When `BuildNow` finds a spot but the think has no
action left, it keeps the spot (`_heldSpots`, by building key and field id, or -1 when there is
no field). The next time `FindSpot` is asked for the same key and field, it checks the held spot
with `Placement.Fits` (online when asked), a single test, and returns it without searching. The
spot goes when it no longer fits, when it is placed, or after 60 game seconds (`HeldSpotSeconds`).
A held spot is the one the search would have found when it was held; a fresh search might have
picked a different spot among ties, or a nearer one if something opened up meanwhile.

The other way to do this is to check `CanAct` before searching at all. That is simpler, but a
search that finds nothing also sends the player exploring (`ExploreForSpot`), which costs no
action, and skipping the search would delay that. Holding the spot keeps that behavior.

**Hold the network's spots too.** The network's own searches (a Small Hub that reaches out, an
Outpost that anchors far out, a Relay that links an Outpost, and a Relay on the land route) are
asked with a fixed spot request, so a held spot by building key does not cover them. Their found
spot is kept by building type, purpose, and the search's center (`_networkSpots`), and handed back
while it still fits and less than 60 s have passed. These searches repeat every think while their
build waits on its cost; in the Part 1 batch, Outposts anchoring far out ran 69,034 searches and
Small Hubs reaching out 24,513.

**Pump spots beside known water.** `KnownWorld` keeps the explored map cells that hold water
(ShallowWater, DeepWater, or a river channel cell), nearest the HQ first, the way it keeps Sand.
A building that must face water (`Placement.FacingWater`) searches a small radius (2 map cells, as
for Sand) beside the nearest of them within 160 units of the HQ (the widest pump radius), up to 12
cells, skipping cells within 3 map cells of one already tried (the Sand searches and the water
searches share `BesideSearches`). It looks for an online spot beside every one of those cells
before reaching the network out to the nearest offline one, as the circles find an online spot
anywhere in them before reaching out. A water cell with no spot beside it at all is skipped for
good; one the network could not reach is tried again after 600 s. With no known water within 160, the pump
falls back to today's radii. This changes which pump spot is chosen: the nearest water to the HQ
first, rather than the nearest spot in a circle. Those are usually the same.

### What does not change

The 1-second cadence, the actions per think, and every decision about what to build. Skipped and
held searches draw fewer numbers from the Ties stream, so after Part 2 some runs will play
slightly differently from the batch before.

### Left for later

- Seed 13's power switching: 1,124 switch-offs and 1,123 switch-ons in 9.6 h, with 1.6 h of
  blackout. It spends the actions that the dropped searches were waiting for. It is a gameplay
  bug, not a cost, and needs its own changeset.
- Fuel for Burner Generators: runs that let it run out go to blackout for hours, and that, not
  placement, is what moves game time between runs of the same world.
- The explorer stuck behind a ring of Mud and water (seed 11, bot seed 1, in Part 2's first
  build; the run before escaped it just in time).
- The explorer's path search (seed 2: 18%) and `Crossing.Find` (9%).
- The memory copying in seed 2, if the next profile still shows it after the list is sized up
  front.

## Code changes

- `src/Telaelus.Bots/Bot/Placement.cs`: one pass for both Sand rules, a minimum distance,
  candidates bucketed by ring, and the counters (`Find` takes a `SearchLog` and a purpose).
- `src/Telaelus.Bots/Bot/SearchLog.cs` (new): the counts by building, purpose, and outcome.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`, `PlannerBot.Capacity.cs`: every `Placement.Find`
  call passes the bot's `SearchLog` and a purpose; `FindSpot` passes the previous radius as the
  minimum and reads `_heldSpots`; `BuildNow` writes it; the network's searches go through
  `FindNetworkSpot` and `_networkSpots`; `SearchesFor` uses water searches for pumps
  (`BesideSearches`, shared with Sand); `HeldSpotSeconds`.
- `src/Telaelus.Bots/Bot/KnownWorld.cs`: the explored water cells.
- `src/Telaelus.Bots/Run/RunReport.cs`, `Run/BotRun.cs`, `Run/Summary.cs`: `SpotSearches` and the
  summary line.
- `src/Telaelus.Bots.Tests`: tests below.

## Blueprint updates

- `docs/blueprints/bots.md`: the placement search (one pass, rings, minimum distance, counted in
  `Placement.Find`); held spots
  beside the reach-out memo; pump searches beside known water; `KnownWorld`'s water cells; the
  search rows in the report and summary.

## Verification

- Test: `Placement.Find` returns the same spot as the current two-pass search for a set of
  centers, radii, and building types on a fixture world (the current search kept in the test as
  the reference).
- Test: on a stocked fresh seed 13 world, a spot found with no action left is not searched for
  again the next think, and is placed once an action is left.
- Test: on the seed 2 fixture, a Relay spot on the land route found in a think with no action is
  not searched for again the next think.
- Test: the known water cells are the explored water cells, nearest the HQ first.
- The held-spot and network tests fail with holding switched off.
- Part 1 batch: seeds 1 to 24 to launch, `--max-hours 30`, compared against a batch at the commit
  before; every run's game time and command digest identical. Seeds 1 to 16 timed twice by hand
  against two runs of the same before the change, as for server GC.
- Part 2: seeds 1 to 24 with bot seeds 1 to 3 (72 runs) against the same at the commit before,
  all reaching launch, mean game time unchanged within its error, and the worlds that moved
  explained. One bot seed per world proved too noisy (below).
- Bot tests pass.

## Decisions

- Both parts land in one changeset. Part 2 as first built stalled one run and slowed seeds 2, 13,
  and 19; it was fixed here rather than landing Part 1 alone.
- Part 2 is judged on three bot seeds per world. A single bot seed per world could not tell the
  change from the Ties stream drawing differently: worlds 2, 13, and 19 swing by hours between bot
  seeds on unchanged code (world 14 from 8.1 h to 17.3 h).
- The Water Wheel stays outside the water search for now (its river check is the costliest search
  left). Its model is to become a 6x6 side wheel that faces water, which would bring it under the
  same search.
- Fuel and power management and the explorer's way around a Mud ring are left to their own
  changesets (below).

## Results

**Part 1.** Seeds 1 to 24 to launch (`20261211-154717-part1` against
`20261211-143241-post-push`): every run's command digest, command count, and game time identical.
The equivalence tests pass.

**Part 2, first build.** Seeds 1 to 24 to launch: 23 reached and seed 11 stalled at 4.9 h, its
explorer stuck behind a ring of Mud and water. Seeds 2 (+3.0 h), 13 (+2.0 h), and 19 (+1.9 h)
were slower. Built with only held spots or only the water searches, seed 11 reached launch both
times, so its stall was not caused by either.

The slow runs line up with blackout, not with the extra Foresters first suspected: over 72 runs
the change in blackout and the change in game time correlate at 0.73. In each slow run the
Burner Generators run out of fuel and power goes to blackout; the runs before the change have the
same blackouts at other times. Two things in the water search did differ from the circles and
were fixed: it reached out to the nearest water cell with only an offline spot before looking
for an online spot beside the others, and it used water as far off as the player had seen,
beyond the circles' 160.

**Part 2, final.** Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30` (`20261211-163349-multi-v4`
against `20261211-160637-multi-head`):

| | Before | After |
|---|---:|---:|
| Reached | 72 | 72 |
| Total game time | 898.6 h | 911.0 h |
| Median game time | 11.06 h | 11.19 h |
| Paired change in game time | | +0.17 h ± 0.19 (36 faster, 36 slower) |
| Total blackout | 41.7 h | 69.1 h |
| Paired change in blackout | | +0.38 h ± 0.18 (median 0.00) |
| Think wall time, all runs | 9,172 s | 1,757 s |

- Game time is unchanged within its error. World 13 is the one that stays slower on average
  (+3.3 h over its three runs).
- Blackout rose in 20 runs and fell in 16; a few runs on worlds 2, 13, 18, and 19 account for
  most of the rise (2-2 went from 1.8 h to 9.0 h).
- Think time fell about 5×. Both batches were started from the Claude app alongside other work,
  so the wall times are rough.
- Costliest searches left, over the 72 runs: the Water Wheel's river check finding none (2,119 in
  106.9 s), Outposts anchoring far out (6,870 in 17.2 s, from 69,034 in 174.8 s over 24 runs
  before), and Lumber Camps finding none (3,462 in 15.2 s). Water Pump searches are off the list.
- Bot tests: all 108 pass. The build has no warnings.
