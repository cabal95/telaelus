# Material Transfer at tier 2, Advanced Material Transfer at tier 3

- Status: Implemented
- Id: 2612130928-transfer-tiers-2-and-3
- Depends-on: 2612122204-flat-brownout-speed

## Summary

Material Transfer moves from tier 1 to tier 2 and Advanced Material Transfer from tier 2 to tier
3, each with a fee in its new tier's materials. Tier 1 hauls every raw resource by hand or by
truck, and tier 2 does the same for Crude Oil, Bauxite, Limestone, Quartz, and Sulfur.

## Motivation

From the TODO: the network carrying raw resources comes too early. With Material Transfer in tier
1, Depots and trucks matter for only the first hour or two, and the logistics part of the game
(trucks, Depots, roads, bridges) barely gets used before the network takes it over. A tier later,
trucks are the way raw resources move for most of the early game, and each transfer project reads
as a reward for reaching its tier.

## Design

| Project | Tier | Work | Fee | Prerequisites | Place | Transfers |
|---|---|---|---|---|---|---|
| Material Transfer | 2 (was 1) | 1200 s | 40 Steel, 20 Copper (was 40 Iron, 20 Copper) | none | column 0, row 0 | Wood, Stone, Iron Ore, Copper Ore, Coal |
| Advanced Material Transfer | 3 (was 2) | 1800 s | 60 Steel, 20 Plastic, 20 Aluminum (was 60 Steel, 20 Glass) | Material Transfer | column 0, row 0 | Crude Oil, Bauxite, Limestone, Quartz, Sulfur |

- The work stays the same. The fees use what the new tier's other projects use: tier 2 fees are
  paid in Steel, and Advanced takes Plastic and Aluminum, which a base reaching tier 3 has already
  made for Electronics. It avoids Electric Motors, which would wait on Rare Earths.
- Tier 1 has no project in row 0. The row stays, so the transfer line keeps its place across the
  tree's sections.
- The effects are unchanged. Once complete, a project carries its resources from online
  collectors into storage, and settles every collector's buffer.
- **The bot is unchanged.** It already hauls whatever the network does not carry: by hand before
  a Depot, then by truck. It still starts Material Transfer first when it can, which is now as
  soon as tier 2 opens.

**Trial.** A 48x8 batch with only the tiers moved (old fees) against
`20261212-215152-bigrun-flat-brownout`: all 384 reach launch, 0.20 h per run faster ± 0.05 h (235
faster, 146 slower). Tier 2 median 2.0 h to 1.9 h, tier 3 6.7 h to 6.3 h. Material Transfer
median 1.6 h to 2.4 h, Advanced 3.9 h to 7.0 h. Trucks bought 1,148 to 1,165. Collectors waiting
for pickup 4,252 to 10,686 building-hours. The worst run (26-2, +5.6 h) reached tier 2 at about 8
h and hauled by hand and with three trucks until then, short of Copper Ore.

**Unchanged.** What each project carries; the rare raw resources (Titanium Ore, Rare Earths,
Uranium Ore, Crystals) carried by neither; trucks, Depots, and the bot's hauling rules.

## Code changes

- `src/Telaelus.Sim/ResearchDefs.cs`: both projects' tiers and fees.
- Sim tests that research Material Transfer as the tier 1 project (`ResearchTests`, `TierTests`,
  `SaveTests`, `EventTests`) unlock tier 2 first or use another project.
- Integration scenarios that start Material Transfer at tier 1 (`research.json`,
  `notifications.json`), and any that check the research tree's tier 1: `research.json` starts
  with every tier 1 project complete; `notifications.json` finishes Better Mining I for its
  research toast; `showcase.json` completes Material Transfer without starting it.
- The demo save is rewritten: the demo town researches Steel Works before it starts Material
  Transfer, and now pays its fee in Steel.

## Blueprint updates

- `docs/blueprints/research.md`: the project table, the overview, and the tree.
- `docs/blueprints/testing.md`: tests and scenarios that change.
- `docs/blueprints/saving.md`: the demo's Material Transfer, if its timing moves.
- `docs/game-plan.md`: Material Transfer described as tier 2 research.
- `TODO.md`: the transfer item comes off.

## Verification

- Sim, bot, and integration tests pass.
- Worlds 1 to 48, bot seeds 1 to 8 against `20261212-215152-bigrun-flat-brownout`.

### Results

- `20261213-091203-bigrun-transfer-tiers`: all 384 reach, as before; -0.19 h per run ± 0.05 h
  (231 faster, 149 slower); median 9.7 h either way; total game time 4119.1 h to 4047.4 h. Medians:
  tier 2 2.0 h to 1.9 h, tier 3 6.7 h to 6.4 h, Material Transfer 1.6 h to 3.1 h (2.4 h in the
  trial with the Iron fee), Advanced 3.9 h to 7.2 h. Trucks bought 1,148 to 1,174; collectors
  waiting for pickup 4,252 to 14,651 building-hours. The slowest (24-2 +3.3 h, 14-7 +2.7 h) and
  fastest (47-8 -3.6 h, 34-8 -3.5 h) are of the usual spread; the trial's worst, 26-2, is 1.0 h
  faster.
- Sim (539), bot (138), and integration (97) tests pass.
