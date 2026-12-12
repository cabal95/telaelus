# The bot pumps water anywhere its network reaches, and upgrades pumps

- Status: Implemented
- Id: 2612121550-bot-pumps-across-the-network
- Depends-on: 2612121429-bot-reach-wood

## Summary

A Water Pump looks beside any explored water inside the network's reach (an Outpost's, a hub's),
not only beside water within 40 map cells of the HQ. And when Water is short and no spot inside
the network takes another pump, the bot upgrades a pump it has (Pumping Station, then Advanced
Pumping Station) before reaching the network out for water.

## Motivation

The 384-run batch (worlds 1 to 48, bot seeds 1 to 8, `20261212-151006-bigrun`) reached the goal in
378 runs. Five of the six stalls are world 48 (bot seeds 2, 3, 5, 7, 8), all ending on "no spot for
Water Pump (supplies Water)"; its three runs that reached took 13.2, 21.5, and 21.1 h.

- World 48 has plenty of water: a large lake starts about 57 map cells south of spawn, and small
  ponds dot the grass. A pump only looks beside water within `SpecialRadii[^1]` (160 world units,
  40 map cells) of the HQ (`SearchesFor`), so only the ponds near spawn count. Every world 48 run
  built 2 or 3 pumps there (8 to 12 Water) and then found no spot.
- In 48-2 an Outpost stands on that lake's shore, about 97 map cells from the HQ; Water is one
  figure across every network, so a pump there would supply the base, but its shore is never
  searched. At the end Water is 12 supplied against a peak of 12, the Chemical Plant is off, the
  Electronics Works waits for Plastic, and the Assembly Plant waits for Circuits.
- No run of the 384 ever built a Pumping Station. A Water shortfall always asks for
  `Makers.ProviderOf(Water)`, the level-1 Water Pump; a higher level comes only from a plan step,
  and no goal's plan has one. Upgrading three pumps to Pumping Stations (Powered Pumping research,
  900 s, 30 Steel, 20 Copper; then 30 Iron and 10 Steel a pump) would give 30 Water on the same
  three spots.
- World 27 bot seed 7 stalled waiting for Plastic too; whether Water held it back will show in the
  batch.

A player whose pumps fill the nearby ponds builds the next one on the lake their Outpost already
reaches, or upgrades the pumps they have.

## Design

**Where a pump looks.** The water cells a pump searches beside are the explored ones within 160
world units of the HQ, as now, plus every explored water cell inside the network's reach
(`InNetworkReach`: covered by an online anchor or hub, or by a hub an anchor with a free slot could
place). They stay ordered nearest the HQ first, so the base's own ponds still come first, and the
online spot is still taken before any offline one. Only cells within the 160 units may lead the
network to reach out for an offline spot, as now; water farther out is used only where the network
already reaches, so this does not send Outposts after lakes.

**Upgrading pumps.** When Water is short (a shortfall or a provider the plan's load needs) and the
search for a new pump finds no online spot, the bot asks instead for one level more of its
lowest-level pump (a Water Pump to a Pumping Station, then a Pumping Station to an Advanced
Pumping Station). That goes through the usual `Build` path: the unlocking research is demanded if
it is not done (Powered Pumping, Advanced Pumping), then the oldest pump of that level is
upgraded. Only when no level is left to unlock or the upgrade is blocked does the bot reach the
network out for water, as now. A Pumping Station draws 5 Power, which the Power need covers as for
any other building.

**Unchanged.** Water Wheels (rivers only, within 80 units), Sand searches, the order online before
offline, and where a reach-out may go.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: `SearchesFor` adds the explored water cells in
  network reach to a pump's beside searches, and limits offline spots to the cells within 160 units.
- `src/Telaelus.Bots/Bot/PlannerBot.Capacity.cs`: `BuildProvider` for Water asks for one level more
  of the lowest-level pump when no online spot takes a new one.
- Tests in `src/Telaelus.Bots.Tests` (`PumpTests`, with run 48-2's end state as the fixture
  `Fixtures/seed48-pumps-full.save`): a Water shortfall there places a pump beside the lake its
  Outpost covers, over 160 units from the HQ; on the empty map, with one pond and no room for a
  second pump, a shortfall researches Powered Pumping, and with it done upgrades the pump to a
  Pumping Station.

## Blueprint updates

- `docs/blueprints/bots.md`: where a pump looks, and upgrading pumps when no spot is left.

## Verification

- Bot tests pass, the new ones among them.
- Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`, compared with `20261212-141054-reach-wood`
  (paired change, Water blackout, pumps and Pumping Stations built).
- Worlds 27 and 48, bot seeds 1 to 8, compared with the same runs in `20261212-151006-bigrun`:
  the five world 48 stalls and 27-7.

## Results

- Bot tests: 133 pass; the three new ones fail without the change.
- Worlds 27 and 48, bot seeds 1 to 8 (`20261212-154933-pumps-27-48`), against the same runs in
  `20261212-151006-bigrun`: all 8 world 48 runs reach launch (5 stalled before), in 7.7 to 9.0 h
  instead of 13.2 to 24.1 h, each with 4 Water Pumps. None needed a Pumping Station: the covered
  shores were enough. 27-7 still stalls (21.1 h, was 23.4 h), but not on Water: its Chemical Plant
  waits for Crude Oil with Water at 8 supplied against 6 drawn, so it is left for its own look.
  27-3 and 27-5 are 0.8 and 0.9 h faster; the others are unchanged.
- Batch `20261212-154223-pumps` against `20261212-141054-reach-wood` (seeds 1 to 24, bot seeds 1 to
  3, `--max-hours 30`): 72 of 72 reach launch in both; paired change +0.05 h per run ± 0.13 h (31
  faster, 39 slower), so no measurable change; Power blackout 38.7 h to 35.3 h.

## Decisions

- Use water the network already reaches, but do not reach out for far water: an Outpost for a lake
  costs more than upgrading the pumps the bot has.
- Upgrade only when no online spot takes a new pump, so the cheap level-1 pump stays first while
  spots remain.
