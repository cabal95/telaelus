# A stall counts each wanted resource's own high

- Status: Implemented
- Id: 2612112239-stall-per-resource
- Depends-on: 2612112224-power-provider-fallback

## Summary

A bot run counts gathering as progress when what it wants in storage sets a new high. That high
was kept for the sum of every want. It is now kept for each wanted resource on its own, so one
input rising slowly is progress even while another want falls from its high.

## Motivation

A trial build of the next changeset (the explorer leaving lakes alone) ended world 2, bot seed 2,
as Stalled at 26.6 h, "waiting for 40 Steel Beam for Shipyard". The run was not stuck. Steel Beam
rose from 8 to 29 over its last two hours. But world 2 burns its Wood as it comes in, so Wood swung
between 0 and 55. The sum's high had been set on a Wood peak, and the slowly rising Steel Beam
never beat it. The base build had finished the same run at 27.7 h.

## Design

- `IBot.Gathered` returns each want with its stock, counted up to the amount wanted, instead of
  their sum.
- A high is kept per resource. Any one rising by more than `GatheredStep` (1) over its own
  high is progress. A plan step or a building clears the highs, as it cleared the sum.
- The stall rule moves out of the run loop into `StallWatch`, which takes the run's signals after
  each think (`RunSignals`: plan progress, explored cells, research, builds, gathered, last
  milestone) and says whether the run has stalled. The loop feeds it, and tests drive it with
  plain numbers, with no bot or sim.

## Code changes

- `src/Telaelus.Bots/Bot/IBot.cs`, `src/Telaelus.Bots/Bot/PlannerBot.cs`: `Gathered` per resource.
- `src/Telaelus.Bots/Run/StallWatch.cs` (new): the stall rule, with a high per resource.
- `src/Telaelus.Bots/Run/BotRun.cs`: feeds `StallWatch` instead of keeping the rule inline.
- `src/Telaelus.Bots.Tests/StallWatchTests.cs` (new): the rule's tests.

## Blueprint updates

- `docs/blueprints/bots.md`: the Stalled outcome.

## Verification

- `StallWatchTests`: nothing moving stalls after the stall time; Wood swinging below its first
  peak is not progress; Steel Beam rising while Wood (first at 100) swings is never a stall, a
  case the summed rule fails (stalled at 1 h); a plan step clears the highs; a milestone restarts
  the stall time; exploring, research, and building each count as moving.
- Bot tests: all pass.
- Seeds 1 to 24, bot seeds 1 to 3, against `20261211-220516-fuel1` (`20261211-223547-stall`):
  all 72 runs play exactly as before (same command digests), since the rule only decides when a
  run ends and none of them stalled. With the rule moved into `StallWatch`
  (`20261212-103033-stallwatch`), all 72 again match `20261211-223547-stall` in digest, outcome,
  and game time.
