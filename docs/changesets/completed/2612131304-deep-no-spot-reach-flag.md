# A deep site's own reach-out

- Status: Implemented
- Id: 2612131304-deep-no-spot-reach-flag
- Depends-on: 2612131241-spare-wanted-fuel

## Summary

A deep site with no spot is left alone for a while unless its own spot search is reaching the
network out to it. The bot read that from a flag that another build earlier in the same think
could have set, so a site with no spot could be retried every think forever. Now the deep build
reads only its own search.

## Motivation

From the TODO: no spot for a Deep Well beside world 32's Salt Dome motherlode (bot runs 32-7 in
the smaller-fields run, then 32-5 in the spare-fuel run). In 32-5 the stall begins at 11.9 h and
lasts to the 30 h cap: "no spot for Deep Well (works Crude Oil from the Salt Dome motherlode
(pays))", with nothing else wanted and the player wandering.

`BuildDeep` marks a site that found no spot (`_deepNoSpotUntil`, `NoSpotSeconds`) so the next
think tries the next site, unless `_reachingOut` is set: then the network is on its way out to
the site, and the site keeps its turn. `_reachingOut` is set by any spot search that finds an
offline spot, and only `PlaceExtractor` clears it, after its deep-site branch. In 32-5 every Coal
field lies beyond the network, so each think a Mine for Coal reaches out first and leaves the flag
set. The Salt Dome's search then finds no spot the network can reach, the flag still reads true,
the site is never marked, and the Salt Dome is chosen again every think. The worked-out Crude Oil
site the bot would take next is never tried.

A fresh bot from the stalled save does not stall: its first think happens to reach the Deep Well
before the Mine for Coal, so the flag is clear, the Salt Dome is marked, and the next think places
a Deep Well on the worked-out Crude Oil.

## Design

`BuildDeep` keeps the flag as it found it, clears it, builds, reads what its own build set, then
puts the earlier value back (the pattern `PlannerBot.Capacity` already uses around the Water Wheel
and providers). A site is left alone for `NoSpotSeconds` when its build is blocked and its own
search is not reaching out.

## Trials

- 32-5 replayed: reaches in 13.8 h (14.8 h in the smaller-fields run, stalled in the spare-fuel
  run). 32-7 replayed: 14.7 h, as in the spare-fuel run.
- From the old code's save of 32-5 at 11.5 h: without the change, an hour of "no spot for Deep
  Well" and none placed; with it, a Deep Well on the worked-out Crude Oil at 11:51.

Worlds 1 to 48, bot seeds 1 to 8 (`20261213-124835-bigrun-deep-no-spot` against
`20261213-121229-bigrun-spare-fuel`): all 384 reach. 382 runs
play exactly as before. The two that change are 32-5 (stalled at 26.5 h, now reached in 13.8 h)
and 46-2, which reaches its Shipyard and the launch somewhat earlier. Median 13.2 h either way.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Deep.cs`: `BuildDeep` saves, clears, reads, and restores
  `_reachingOut` around its build.
- `src/Telaelus.Bots.Tests/DeepWellStallTests.cs` with the fixture
  `Fixtures/seed32-deep-well-stall.save` (32-5 at 11.5 h, old code): a Deep Well goes on the
  worked-out Crude Oil within the hour. It fails without the change.

## Blueprint updates

- `docs/blueprints/bots.md`, deep sites, "Placing": a site with no spot is left alone for
  `NoSpotSeconds` unless its own search is reaching out to it.
- `TODO.md`: the Deep Well item comes off.

## Verification

- Bot tests pass (sim and integration are untouched).
- Worlds 1 to 48, bot seeds 1 to 8 against `20261213-121229-bigrun-spare-fuel`.

### Results

- The big run in Trials is this changeset's run: `20261213-124835-bigrun-deep-no-spot`, 384 of
  384 reach, 382 play as before, median 13.2 h.
- Bot tests (141) pass; the new one fails without the change.
