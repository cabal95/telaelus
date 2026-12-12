# The bot builds storage for what it wants, not only for what steps cost

- Status: Implemented
- Id: 2612121627-bot-store-what-is-wanted
- Depends-on: 2612121550-bot-pumps-across-the-network

## Summary

The Storage need also counts what the bot wants right now of a resource a standing building's
recipe takes (a Chemical Plant's Crude Oil), alongside the batches of the next steps and the goal.
Such a per-type resource wanted beyond its storage limit gets its class store (a Tank Farm for
Crude Oil), so an input whose HQ base is 0 can be delivered at all.

## Motivation

In the 384-run batch (`20261212-151006-bigrun`) and again in `20261212-154933-pumps-27-48`, world 27
bot seed 7 stalls (23.4 h, then 21.1 h) "waiting for 60 Plastic for Electronics". A replay with the
bot log (same command digest) shows why:

- Crude Oil is a Fluid with an HQ base of 0, so it needs a Tank Farm before any of it can be
  stored. 27-7 never builds one: its Oil Well (at Outpost #52 from 6.0 h) sits "Storage full: Crude
  Oil", the stock of Crude Oil stays 0, and the Chemical Plant waits for Crude Oil from 6.4 h on.
- The plan has two Tank Farm steps, but the bot picks its next step at random from the first three
  ready, and a step stays current while it is ready. At 7.0 h it picked the Electronics research
  step, whose fee needs 60 Plastic, and stayed on it for 14 hours; the Tank Farm step never came up.
  The other world 27 runs happened to pick a Tank Farm step at 1.8 to 4.5 h.
- The Storage need sizes stores only from the next steps' batches (costs and fees) and the goal.
  Crude Oil is only a recipe input, so it is never in a batch: wanting 20 Crude Oil against a limit
  of 0 is never seen.

A player whose Oil Well fills with nowhere to put the oil builds a Tank Farm.

## Design

**Wants of standing recipes' inputs count as batches.** `StorageNeed` adds each current want
(`_lastWants`, the amounts demanded last think) of a per-type resource that a built building's
recipe takes as input to the per-type amounts it hands `StorageManager.StoreNeeded`, keeping the
larger of the want and the batches' amount for each resource. Wants of anything else stay out: the
launch's 500 Rocket Fuel is wanted hours before anything uses it, and counting it built Tank Farms
early (see Results). A per-type resource wanted beyond its limit then
gets one more of its class store, built as any store is (`Build`, its research and cost demanded as
usual). Cargo resources are unchanged: the Cargo pool check already covers a want that cannot fit
(`CargoFull`).

**Unchanged.** Plan steps, their order, and the step that stays current; store sizing from batches;
where a store is placed.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.cs`: `StorageNeed` merges the per-type wants of standing
  recipes' inputs into the amounts passed to `StoreNeeded`.
- Tests in `src/Telaelus.Bots.Tests` (`StoreWantedTests`, with run 27-7's end state as the fixture
  `Fixtures/seed27-no-tank-farm.save`): with the Chemical Plant waiting for Crude Oil, the Oil Well
  full, and no Tank Farm, the bot places a Tank Farm ("stores Crude Oil").

## Blueprint updates

- `docs/blueprints/bots.md`: the Storage need counts current wants of standing recipes' inputs as well as the upcoming batches.

## Verification

- Bot tests pass, the new one among them, and it fails without the change.
- World 27 bot seeds 1 to 8 against `20261212-154933-pumps-27-48`: 27-7 reaches launch.
- Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`, against `20261212-154223-pumps`: paired change
  and stores built.

## Results

- Bot tests: 134 pass; the new one fails without the change.
- World 27, bot seeds 1 to 8 (`20261212-161230-store-27-inputs`): 27-7 reaches launch in 10.5 h
  (stalled at 21.1 h before); the other seven play exactly as in `20261212-154933-pumps-27-48`.
- Batch `20261212-161407-store-inputs` against `20261212-154223-pumps` (seeds 1 to 24, bot seeds 1
  to 3, `--max-hours 30`): all 72 runs play exactly as before (same commands). Think and sim time
  both rose about 75% with machine load.
- Tried first and narrowed: counting every want (`20261212-155934-store-wanted`). It also fixed
  27-7 (10.1 h) but built Tank Farms for the launch's Rocket Fuel early (63 searches, the first
  Tank Farm at 2.0 h on average instead of 3.0 h); paired change +0.22 h per run ± 0.15 h and Power
  blackout 35.3 h to 47.0 h.

## Decisions

- Fix the storage check rather than the step choice: a store for what is wanted helps whatever
  step is current, and the random choice among ready steps stays as it is.
