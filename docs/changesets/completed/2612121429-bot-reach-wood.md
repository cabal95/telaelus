# The bot reaches for Wood while it saves Wood

- Status: Implemented
- Id: 2612121429-bot-reach-wood
- Depends-on: 2612121338-bot-back-to-coal

## Summary

While the bot saves a fuel (Wood), it asks for one more extractor of it on every think, alongside
switching the next consumer off, rather than only once every consumer is off. The ask goes through
`PlaceExtractor` as today, so a field beyond the network reaches out to it as any extractor does:
a hub, an expansion, Outposts research, an Outpost and its Relays. Saving still ends with one more
extractor standing, or with the stock back above half its storage.

## Motivation

Measured on run 13-2 of batch `20261212-133541-coal-keepup`, the worst for blackout (8.8 h in
the deep batch), replayed once with the bot's log:

- Lumber Camps cut the forests near the base by 2.4 h (each lasts about an hour), and the network's
  4 hub slots were all taken by 3.2 h. From 3.6 h to 10.4 h the bot placed no Lumber Camp but those
  beside its two Foresters, while the end map shows large forests 40 to 70 map cells out.
- Saving Wood asks for another Lumber Camp only when `SwitchOffConsumerOf` finds no consumer left
  on. With some 20 Wood consumers switched off one a think, and saving ending as soon as the stock
  is back above half its storage (150), that point is reached briefly or not at all. Between 6.5 h
  and 10 h the bot switched its Burner Generators off and back on 96 times each, and its Smelters
  about 80.
- Outposts, which reaching a far forest needs, was researched from 6.5 h; the first Outpost, at
  10.0 h, went south-east for a Drill Rig. The first Lumber Camp beyond the old network stood at
  10.4 h.

A player whose fires eat the Wood faster than it comes goes for more Wood at once, and keeps at
it, rather than only after everything is off.

## Design

**The change.** In `SaveFuel`, while a fuel is being saved, each think both switches the next
consumer off (as today) and asks for one more extractor of it (`AddExtractorFor`), instead of the
second only when no consumer is left on. The ask is the same `PlaceExtractor` the plan uses: the
nearest unworked live field, an extractor on it when the network reaches it, otherwise the network
reaching out (hub, expansion research, Outposts research, Outpost, Relays), and the field fallback
and Foresters as today.

**Unchanged.** Saving starts and ends as today. Its end on "one more extractor" counts extractors
placed, and the network places an extractor only where it is online, so an extractor still waiting
on its Outpost does not end it. Fuel saving still switches generators off first.

**Left for later.** The flipping of consumers on and off each time the stock crosses half its
storage is not changed here; the batch will show whether it drops once Wood comes in. The
throughput rule that adds an extractor only when every standing one works (which Lumber Camps on a
Forester's growing plot rarely do) is not changed either.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs`: `SaveFuel` asks for an extractor each think while
  saving.
- Tests in `src/Telaelus.Bots.Tests` (`ReachWoodTests`): while saving Wood with consumers still on,
  the bot places a Lumber Camp on the same think it switches a consumer off, and Burner Generators
  stay on. The empty map's HQ covers the whole map, so the test cannot put the field beyond the
  network; it shows the ask happens while consumers are on, which the old rule never did.

## Blueprint updates

- `docs/blueprints/bots.md`: fuel saving asks for an extractor every think while it lasts.

## Verification

- Bot tests pass, the new one among them.
- Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`, compared with `20261212-133541-coal-keepup`:
  the paired change in game time, total blackout, Lumber Camps placed, when Outposts is researched
  in the worst blackout runs (13-2, the world 2 runs, 18-1), and the switch on/off counts.

## Results

- Bot tests: 130 pass; the new test fails with the old rule.
- Batch `20261212-141054-reach-wood` against `20261212-133541-coal-keepup` (seeds 1 to 24, bot
  seeds 1 to 3, `--max-hours 30`): 72 of 72 reach launch in both. Power blackout 49.2 h to 38.7 h
  (21% less); total game time 798.8 h to 785.7 h; paired change -0.18 h per run ± 0.14 h, 39
  faster and 32 slower, so no measurable change in speed.
  - The 11 runs with over 1 h of blackout before: -0.67 h ± 0.69 h each; the other 61: -0.09 h ±
    0.12 h (median -0.18 h).
  - Every run plays differently, and single runs swing both ways: 18-1 -3.8 h, 2-1 -3.4 h, 13-2
    -2.8 h (blackout 4.4 h to 2.0 h, Outposts at 6.2 h instead of 7.1 h); 18-2 +4.9 h (a new Coal
    to Charcoal switch at 7.0 h, then Steel waits) and 2-2 +3.8 h (its switch back to Coal at
    18.5 h instead of 14.8 h). Only 21 of 72 runs land within 0.3 h of before. The slow runs are
    left for their own investigation.
- Tried and dropped: seeking every think only while no other deposit waits for the network to
  reach it (`20261212-141924-reach-wood-yield`), on the guess that Wood took the network's reach
  from Coal. It was worse on both counts (blackout 43.4 h, paired change -0.06 h ± 0.14 h against
  keep-up) and made 18-2 worse (+6.7 h), so that guess does not explain the slow runs.
- Nine runs of worlds 2, 13, and 18 replayed after dropping it play exactly as in the first batch
  (same command digests).

## Decisions

- Ask through `PlaceExtractor`, so reaching a far forest uses the network's own reach-out, with no
  Wood-only path.
