# A needed building switched off for capacity comes back when its draw fits

- Status: Implemented
- Id: 2612121755-bot-switch-back-without-headroom
- Depends-on: 2612121627-bot-store-what-is-wanted

## Summary

A building the bot switched off in a shortfall (shed) comes back on once it is needed and its draw
fits the free supply. The headroom the bot keeps free (`HeadroomFraction`, 10%) applies to placing
new consumers, not to switching a shed one back on.

## Motivation

The 384-run batch at 9834b3b (`20261212-164421-bigrun`) stalls in two runs that reached before.
In 26-2 (stalled at 13.6 h "waiting for 20 Steel for Tile Firing"; it reached at 15.4 h before),
a replay with the bot log (same command digest) shows a deadlock:

- At 11:56 the bot sheds Drill Rig #85 (Iron Ore, 10 Power) in a Power shortfall; at 11:58 Mine
  #56, its other Iron Ore source, runs out. Every smelter then waits for Iron Ore.
- Iron Ore is wanted, so `SwitchBackOn` finds the Drill Rig needed, but its 10 Power does not fit
  with headroom: supply 385, draw 350, so 25 would stay free against the 38.5 asked. It asks for a
  provider instead: a Burner Generator, 40 Iron, with 35 in stock. Iron needs Iron Ore, which needs
  that Drill Rig.
- Without headroom it fits (35 free against 10), and nothing else stops it.

## Design

`SwitchBackOn` tests a shed building's draws against the free supply with no headroom (supply less
draw at least the building's draw). When a draw does not fit even so, it builds the provider as
now. `CapacityFits` keeps the headroom everywhere else (placing a consumer, an upgrade's extra
draw). A shed building is switched off only in a Blackout or a Brownout, so switching it back with
the supply that is free does not undo the shed: the shortfall it was shed for has gone.

**Unchanged.** Which buildings are shed and when, what counts as needed, and the headroom kept
when placing.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Capacity.cs`: `CapacityFits` takes whether to keep the
  headroom; `SwitchBackOn` asks without it.
- Tests in `src/Telaelus.Bots.Tests`: a shed, needed extractor whose draw fits the free supply but
  not the headroom is switched back on, with no Iron for a generator.

## Blueprint updates

- `docs/blueprints/bots.md`: shed buildings come back when their draw fits the free supply.

## Verification

- Bot tests pass, the new one among them, and it fails without the change.
- 26-2 reaches launch; seeds 1 to 24, bot seeds 1 to 3 against `20261212-161407-store-inputs`;
  worlds 1 to 48, bot seeds 1 to 8 against `20261212-164421-bigrun`.

## Results

- 26-2 (stalled at 13.6 h in `20261212-164421-bigrun`) reaches launch in 15.7 h with this change alone.
- Seeds 1 to 24, bot seeds 1 to 3, this change alone (`20261212-173715-switch72`) against
  `20261212-161407-store-inputs`: all 72 reach; -0.01 h per run ± 0.08 h, so neutral; blackout
  35.3 h to 38.5 h.
- Worlds 1 to 48, bot seeds 1 to 8, with `2612121756-bot-repick-fields-on-time`
  (`20261212-174310-bigrun-fixes`) against `20261212-164421-bigrun`: all 384 reach (382 and 2
  stalls before); -0.03 h per run ± 0.06 h; blackout 204.3 h to 204.1 h.
- The new test fails without the change: the Drill Rig stays off.

## Decisions

- Drop the headroom only for switching back: a new consumer still leaves room, as before.
