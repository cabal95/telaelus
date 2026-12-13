# Re-pick a kept field half a minute after choosing it, whatever the clock reads

- Status: Implemented
- Id: 2612121756-bot-repick-fields-on-time
- Depends-on: 2612121627-bot-store-what-is-wanted

## Summary

The field the bot keeps for an extractor, when it lies beyond the network, is chosen again 30
seconds after it was chosen. Before, it was chosen again only on a think whose whole second was a
multiple of 30, which a run's clock can drift away from for good.

## Motivation

The 384-run batch at 9834b3b (`20261212-164421-bigrun`) stalls 40-3 at 12.3 h "no spot for Mine
(works Copper Ore)"; it reached at 14.8 h before. A replay with a dump of the bot's field state
shows why:

- From at least 10.0 h to the stall the bot keeps Copper field 13 at (-50,-4), 351 units out,
  beyond the network: reaching it takes an Outpost, 60 Steel, with no Steel. Four other Copper
  fields (624, 615, 715, 717) are in the network's reach the whole time.
- `FieldFor` keeps a field beyond the network until `(int)Time % 30 == 0`, when it chooses again
  (and `ChooseField` puts a field in reach first). The run's think times sit at a fraction past
  whole seconds 2 past a multiple of 5 (40002.6, 40307.6, ...), so that never comes true.
- With nothing extracting Copper Ore, every smelter sits on its Copper recipe waiting for ore, so
  nothing makes Steel, and the bot issues no command from 10:44 to the stall.

A fresh bot on the stalled save places a Copper Mine beside field 624 on its first think. The think
times drift because a think interval is cut short at a snapshot, so whether this bites depends on
the run; this is how a 5-second shift elsewhere turned a reached run into a stall.

## Design

The kept choice carries the time it was chosen. A kept field beyond the network is kept while
less than `RechooseSeconds` (30) have passed since then; after that `ChooseField` runs again and
the time is taken anew, so a field that has come in reach (or was in reach all along) is found
within half a minute.

**Unchanged.** How a field is chosen, the rest of the kept-field checks (workable, reachable on
foot, no-spot backoff, nothing working it), and fields in reach, which are kept as before.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: `_fieldChoice` holds the field and when it was
  chosen; `FieldFor` tests the time since then instead of the clock's whole seconds.
- Tests in `src/Telaelus.Bots.Tests`: on 40-3's stalled save (fixture), with the Outpost that puts
  four Copper fields in reach taken away and thinks at a drifted clock, the bot settles on a field
  beyond the network; with the Outpost back, a Copper Mine goes up beside a field in reach.

## Blueprint updates

- `docs/blueprints/bots.md`: a kept field beyond the network is chosen again 30 seconds after it
  was chosen.

## Verification

- Bot tests pass, the new one among them, and it fails without the change.
- 40-3 reaches launch; seeds 1 to 24, bot seeds 1 to 3 against `20261212-161407-store-inputs`;
  worlds 1 to 48, bot seeds 1 to 8 against `20261212-164421-bigrun`.

## Results

- 40-3 (stalled at 12.3 h in `20261212-164421-bigrun`) reaches launch in 12.9 h with this change alone.
- Seeds 1 to 24, bot seeds 1 to 3, this change alone (`20261212-174014-repick72`) against
  `20261212-161407-store-inputs`: all 72 reach; -0.03 h per run ± 0.07 h, so neutral; blackout
  35.3 h to 31.7 h.
- Worlds 1 to 48, bot seeds 1 to 8, with `2612121755-bot-switch-back-without-headroom`
  (`20261212-174310-bigrun-fixes`) against `20261212-164421-bigrun`: all 384 reach (382 and 2
  stalls before); -0.03 h per run ± 0.06 h; blackout 204.3 h to 204.1 h.
- The new test fails without the change: the bot keeps the field beyond the network.

## Decisions

- Dropped first idea: makers leave a recipe whose ore cannot arrive (a Steel Mill on Copper with
  no Copper Ore source switches to Steel). It treated the symptom; with the field re-picked, the
  Copper Mine goes up and the recipes need no change.
