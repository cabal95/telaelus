# The bot switches back to Coal once a Coal field is in reach

- Status: Implemented
- Id: 2612121338-bot-back-to-coal
- Depends-on: 2612121306-bot-deep-sites

## Summary

When the bot fell back from a deposit to another option (Coal to Charcoal, for Steel's carbon and
for fires), it drops that preference again once an unworked field of the deposit lies where the
network reaches, as a stopgap already does ("Sand back to fields"). The makers of the dropped
option are switched off, so they stop eating its inputs.

## Motivation

Measured on batch `20261212-125341-deep` (seeds 1 to 24, bot seeds 1 to 3):

- 52 of 72 runs switch Coal to Charcoal, about 0.5 h in, after 20 minutes without Coal. Those runs
  average 1.06 h of power blackout; the other 20 average 0.32 h.
- Charcoal costs 3 Wood. In 13-2 (47% of its time in blackout) three Charcoal Kilns take 1,200 to
  2,700 Wood an hour, more than the burners, and saving Wood switches 9 of its 10 generators off.
- 17 of the 52 switched before Coal had even been discovered, and 25 later had a Coal field within
  network range (most 1.5 to 7.7 h after the switch). The switch is never undone today, so those
  runs burn Wood for carbon to the end.

A player who settled for Charcoal while no Coal was at hand goes back to Coal once a Coal field is
in reach.

## Design

**What is undone.** Each fallback the bot takes (`TryFallback` through `Fallback.Instead`) is kept as
the pair it switched: the blocked deposit and the option preferred instead (Coal, Charcoal). Only a
blocked resource that is a deposit is undone; a made one has no field to wait for.

**When.** Each think in Upkeep (beside `EndStopgaps`), for each kept pair, in the order taken: when
an unworked live field of the blocked deposit lies where the network reaches, or a hub could from
an anchor with a free slot (the test `EndStopgaps` uses), the bot:

1. takes the option out of its preferences (`InputPreferences.Without`) and forgets the pair;
2. clears the deposit's wait beyond the network (`_beyondSince`), so the 20 minutes start again;
3. records a milestone, "Charcoal back to Coal", detail "a field is in reach";
4. re-plans.

One pair per think, like `EndStopgaps`.

**The makers of the dropped option.** Makers of the option that the new plan no longer makes it in
(the Charcoal Kilns, when nothing still chooses Charcoal) are switched off, one per think, once the
deposit keeps up (an extractor of it working, and the plan not waiting on it for over a minute), so
a hold they keep cannot refill what the burners take and eat Wood for it. Until then what they make
still serves. They are left standing: if the
bot falls back to the same option again, they are switched back on before any new one is built.

**Falling back again.** Nothing else changes. If the Coal fields in reach run out, the 20 minutes
beyond the network start again and the bot may fall back once more, to an option the network
reaches now (as today).

## Code changes

- `src/Telaelus.Bots/Planning/InputPreferences.cs`: `Without(resource)`.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: keep the pairs `TryFallback` takes; `EndFallbacks`
  beside `EndStopgaps`; switch the dropped option's makers off, and back on when it is preferred
  again.
- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs`: call it each think.
- Tests in `src/Telaelus.Bots.Tests`: with Charcoal preferred after a Coal fallback, a Coal field
  coming into reach drops the preference, records the milestone, and switches the Charcoal Kiln
  off; with the Coal field beyond the network nothing changes; `Without` keeps the other
  preferences.

## Blueprint updates

- `docs/blueprints/bots.md`, "Falling back": the switch back once a field of the blocked deposit is
  in reach, and the dropped option's makers switched off.

## Verification

- Bot tests pass, the new ones among them.
- Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`, compared with `20261212-125341-deep`: the
  paired change in game time, total blackout, how many runs switch back and when, and any run that
  flips more than once.
- `TODO.md`: the blackout item is updated with the result (the Wood reach fix stays a later
  changeset).

## Results

- Bot tests: 129 pass, 2 new in `BackToCoalTests`; the switch-back test fails with `EndFallbacks`
  left out.
- First try, the kilns switched off at once (`20261212-133151-coal`) against
  `20261212-125341-deep`: paired change -0.19 h per run ± 0.09 h, 24 faster and 7 slower,
  blackout 61.5 h to 50.2 h. 11-3 lost 1.49 h: Wood was plentiful there, but one Coal field could
  not keep up once the kilns were off, so Steel waited.
- As built, the kilns off once Coal keeps up (`20261212-133541-coal-keepup`) against
  `20261212-125341-deep`: paired change -0.22 h per run ± 0.09 h, 25 faster and 6 slower, total
  game time 814.2 h to 798.8 h, blackout 61.5 h to 49.2 h. 31 runs switch back (3.7 to 14.8 h in);
  none falls back to Charcoal a second time. World 13, the worst for blackout, is 2.2 h faster on
  average. The slower six lose 0.1 to 0.7 h (17-3 the most), with 11-3 down to 0.42 h.

## Decisions

- Undo only a fallback from a deposit, when its field is in reach, matching the stopgap rule.
- Switch the dropped option's makers off rather than demolish them, so a second fallback costs
  nothing, and only once the deposit keeps up, so the switch back never starves what it fed.
