# Smaller fields

- Status: Implemented
- Id: 2612131100-smaller-fields
- Depends-on: 2612130928-transfer-tiers-2-and-3

## Summary

Every deposit field holds about a third of what it does now, rounded to 50, except Wood: Forest
trees hold 250 and other trees 150. The starter fields hold 350. A base works through several
fields of each common resource in a playthrough instead of one or two.

## Motivation

From the TODO, and from play: Wood, Stone, Iron Ore, and Copper Ore felt like freebies. One field
lasted most of the game, so nothing pushed the player outward, and the network, Outposts, and
trucks had little to do. Smaller fields make each field a short-lived claim: the player keeps
exploring and keeps placing extractors on new ground.

The TODO proposed a quarter. A quarter and a half were played with the bot first, then a third
(below). A quarter slows every playthrough by about half, mostly because the bot replaces
worked-out extractors late and its Burner Generators starve when Coal fields run out. A half shows
the same problems at a size the bot copes with. This changeset takes a third, between the two, and
the follow-ups below make the bot better at turnover.

## Design

| Biome | Field amounts now | New |
|---|---|---|
| Grassland | Wood 1000, Stone 1000, Iron Ore 1000, Limestone 1000 | Wood 150, Stone 350, Iron Ore 350, Limestone 350 |
| Forest | Wood 2000 | Wood 250 |
| Highlands | Iron Ore 1600, Copper Ore 1200, Coal 1600, Stone 1600, Bauxite 1600, Limestone 1600, Quartz 1600 | Iron Ore 550, Copper Ore 400, Coal 550, Stone 550, Bauxite 550, Limestone 550, Quartz 550 |
| Desert | Sand 1000, Copper Ore 1000, Crude Oil 2000, Bauxite 1000, Titanium Ore 1000 | Sand 350, Copper Ore 350, Crude Oil 700, Bauxite 350, Titanium Ore 350 |
| Swamp | Wood 1000, Sulfur 1000 | Wood 150, Sulfur 350 |
| Tundra | Iron Ore 1000, Quartz 1000, Titanium Ore 1000, Rare Earths 600, Uranium Ore 600 | Iron Ore 350, Quartz 350, Titanium Ore 350, Rare Earths 200, Uranium Ore 200 |
| Volcanic | Iron Ore 1600, Stone 1600, Sulfur 1600, Crystals 400 | Iron Ore 550, Stone 550, Sulfur 550, Crystals 150 |

- `BiomeDef.DefaultFieldAmount` (a type a biome does not list) goes from 1000 to 350.
- `WorldGenerator.StarterFieldAmount` (Wood, Wood, Stone beside the spawn) goes from 1000 to 350,
  whatever the biome, so a starter tree holds more than a Grassland tree.
- **Tree height** (`NodeModels.WoodHeight`) follows the new Wood amounts: 2.5 units at 150 or
  less, rising to 3.5 at 250 or more (it was 1000 and 2000), so Forest trees still stand taller.
- Wood follows the TODO's numbers, not the half: a tree is cut in 4 s and a Forester regrows a
  150 field, so a Wood field is now a stand of trees, and Wood comes from many fields at once.
- **Unchanged.** Field density and where fields go; motherlodes, which never deplete; the
  Forester's 150; the bounded test map's placed fields, which keep their explicit amounts where a
  test gives one.

## Trials

Both against `20261213-091203-bigrun-transfer-tiers` (all 384 reach, median 9.7 h), worlds 1 to
48, bot seeds 1 to 8, Wood at 250 and 150 in both. The pre-check passes all 48 worlds at either
size: the tightest resource in reach is still over 60 times what a launch needs, so the cost is
time, not running out.

| | Baseline | Half | Third (this changeset) | Quarter |
|---|---|---|---|---|
| Outcomes | 384 reached | 382 reached, 2 stalled | 380 reached, 4 stalled | 382 reached, 2 stalled |
| Change per run | | +1.84 h ± 0.07 (26 faster, 355 slower) | +3.30 h ± 0.08 (3 faster, 377 slower) | +4.80 h ± 0.10 (2 faster, 380 slower) |
| Median | 9.7 h | 11.5 h | 12.9 h | 14.4 h |
| Total blackout | 60.1 h | 202.6 h | 230.6 h | 291.2 h |
| Power supply fell, per run | 6.8 | 23.1 | 24.7 | 27.3 |
| Player hand harvesting, median | 1.6 h | 2.7 h | 4.2 h | 5.7 h |
| Waiting for Iron Ore (building-hours) | 2,246 | 4,573 | 6,296 | 7,311 |
| "No fields in range" (building-hours) | 130 | 818 | 1,021 | 1,284 |

Runs: `20261213-095333-bigrun-fields-half`, `20261213-104057-bigrun-fields-third`,
`20261213-093423-bigrun-fields-quarter`. The half and the third ran Wood at 250 and 150, as the
quarter did.

What the runs show:

- **The common resources cost the time, not the exotic ones.** Iron Ore waits rise the most, then
  Limestone, Copper, Stone, and Coal. Rare Earths, Crude Oil, Crystals, and Titanium Ore change
  little: a launch needs only a few hundred of each, which one or two fields still cover. Cutting
  only the common fields would not spare the bot much.
- **Field turnover.** A run uses about 3,900 Iron Ore, 4,000 Stone, and 1,400 Limestone; at a
  quarter that is 10 to 16 Iron Ore fields where it was 2 to 4. The bot builds a new extractor only
  once the old field is worked out, so each turnover leaves a gap ("No fields in range"), and the
  player fills it by hand.
- **Coal and power.** Supply falling (a Burner Generator out of fuel, as its Coal field runs out)
  triples or quadruples; Coal gathered drops from 4,300 to 2,700 per run at a quarter as the bot
  turns to Wood and Charcoal, and Wood gathered rises from 8,300 to 11,200. Each starvation is a
  blackout until fuel arrives.
- **The stalls are bot failures, not empty worlds.** Third: 7-6 and 41-2 "no spot for Mine (works
  Sulfur)", 34-4 "no spot for Mine (works Limestone)", 32-7 "no spot for Deep Well" on a Salt Dome;
  the slowest runs that reached (32-6, 38-1 +9.7 h) are on the same worlds. Half: 34-2 and 34-8,
  "no spot for Mine (works Limestone)", with 96 Limestone fields known; in 34-2 the player was hand harvesting Coal 875
  cells from the HQ after a power collapse. Quarter: 1-6, its Crude Oil fields worked out and no
  spot found for a Deep Well on a Salt Dome; 27-8, hand harvesting Iron Ore and Coal for hours while
  waiting on an Oil Well.
- At a quarter, three runs gathered Crystals and one Uranium Ore, none at the baseline: the bot's
  plan moved toward the Fission Reactor as Coal grew scarce.

## Single-biome deposits

Some deposits come from one biome only, counting motherlodes: Sand and Crude Oil (Desert), Rare
Earths and Uranium Ore (Tundra), and Crystals (Volcanic). Coal is Highlands-only as a field but
also comes from the Coal Measures motherlode (Highlands, Forest) and has Charcoal as a stand-in.
Smaller fields make a world short on one of these biomes harder, and a planned "desert planet"
with no Tundra would have no Rare Earths at all. That is left for later: a second biome for each,
a motherlode, or a made stand-in.

## Follow-up tuning

In order; each is its own changeset, judged by the big run.

1. **Bot: replace an extractor before its field runs out.** When the field an extractor works
   falls under a threshold (a few minutes of its rate), plan the next field and its extractor, so
   turnover has no gap. Expected to take most of the "No fields in range" and hand harvesting time.
2. **Bot: keep generator fuel ahead of the burners.** Treat the Coal (or Charcoal) the running
   Burner Generators will burn over the next stretch as wanted, so a worked-out Coal field brings a
   new one before the generators starve; and watch supply falling as its own shortfall.
3. **Bot: the stalls.** Seven of the eight stalls across the trials are "no spot for" an extractor
   on a deposit with fields known. A wanted deposit with fields known but none placeable within
   reach should reach out (a hub, an Outpost) rather than stall, and a power collapse should not
   send the player hundreds of cells away to hand harvest. This one may be worth doing first, since
   it is the only one that ends runs.
4. **Then a quarter** for the common deposits (Stone, Iron Ore, Copper Ore, Coal, Limestone, Sand),
   if the play feel calls for it, leaving the exotic ones at a third. A rerun after 1 to 3 shows
   whether the bot then copes.
5. Possibly a smaller field **density** in exchange for amounts, or larger Highlands fields, if
   turnover proves busywork rather than play.

## Code changes

- `src/Telaelus.Sim/BiomeDefs.cs`: the amounts and `DefaultFieldAmount`.
- `src/Telaelus.Sim/WorldGenerator.cs`: `StarterFieldAmount`.
- `src/Telaelus/Presentation/NodeModels.cs`: `WoodHeight`.
- Sim tests with the new amounts: `FieldTests` (the bounded test map's totals, which still hold a
  launch: 1,600 Iron Ore and 1,400 Crude Oil against about 150 and 600), `HarvestTests`,
  `ResourceTests`, `TerrainModelTests`, `ExtractorTests` (two), and `DebugTests` (a field placed at
  1000, so 520 left is still stage 3). `WorldGenTests` checks a starter field against
  `StarterFieldAmount` and every other field against its biome's amount (the two were both 1000).
- Integration scenarios: `field-detail.json`, `harvest-input.json`, `building-detail.json` (the
  new amounts), and `field-stage-views.json` (its field placed at 1000).
- The demo town places its own 2000 fields and is unchanged.

## Blueprint updates

- `docs/blueprints/resources.md`: the default and starter amounts, the bounded test map's
  totals, and tree heights.
- `docs/blueprints/world-generation.md`: the amounts paragraph and the starter amount.
- `docs/blueprints/testing.md`: tests whose amounts change.
- `TODO.md`: the field item comes off; the single-biome deposits go on under Balancing and the bot
  follow-ups (1 to 3) under Bots.

## Verification

- Sim, bot, and integration tests pass.
- Worlds 1 to 48, bot seeds 1 to 8 against `20261213-091203-bigrun-transfer-tiers` (the third
  trial in the table above).

### Results

- The third trial above is this changeset's run: `20261213-104057-bigrun-fields-third`, 380 of 384
  reach, +3.30 h per run ± 0.08 h, median 9.7 h to 12.9 h; the four stalls are "no spot for" an
  extractor (follow-up 3).
- Sim (539), bot (138), and integration (97) tests pass.
