# Bot network reach: Foresters with room, hub upgrades, and Outposts that move

- Status: Implemented
- Id: 2612091131-bot-network-reach
- Depends-on: 2612082140-bot-run-snapshots

## Summary

Three planner bot rules about the network's reach, found from the blackouts on seeds 18 and 20 of
the `20261208-204949-overbuild-fix-batch`:

- A Forester goes only where a Lumber Camp could also stand and reach its plot, and its camp goes
  up right after it. A Forester left with no camp and no room for one is demolished.
- With every hub slot near a target taken, the bot upgrades a hub whose next level would cover the
  target, and it researches a Network Expansion only when the fee can come from fields the
  network reaches now; otherwise it goes for Outposts.
- An Outpost whose buildings are all gone, and that has served nothing for 5 minutes since, is
  demolished, and so are the Relays out to it, so the next deposit beyond the network gets an
  Outpost beside it instead.

## Motivation

In that batch seed 20 launched at 19.8 h after 5.4 h of blackout, most of it between hours 5 and
11. Its home forests were cut out by hour 5, and the one Forester it built stood packed in among other buildings. The plot grew to 150 Wood and was
never cut, because no Lumber Camp fit within reach of it. Wood stayed under what fuel saving
needed, so every Burner Generator stayed switched off.

Seed 18 launched at 18.2 h after 4.6 h of blackout. Its HQ's 4 hub slots were full, with 30
forests (about 50,000 Wood) just past what the hubs covered. The bot's only next step was Network
Expansion I, which costs 10 Electric Motors. Those need Rare Earths, which it had not found and
which lie about 180 cells out. So it researched nothing from hour 5 to hour 14.5 while the Wood at
home ran out, and never upgraded a hub or tried Outposts.

The Outpost rule came from the same question: an Outpost whose fields are worked out holds a
network nothing uses. Taking it down lets the bot anchor where the resources are now. Neither
seed's run triggers it (every Outpost kept serving), so focused tests cover it.

## Design

### Foresters

- `GrowWood` places a Forester only on a spot where a Lumber Camp could stand and reach the plot
  (the map cell the Forester's footprint wraps). The check uses the camp search's own rules
  (`Placement.Fits`: explored ground, `CanPlace`, and the one-cell clear ring), with the camp
  clear of the Forester and its ring.
- Once a Forester stands, its Lumber Camp is placed before any other Forester, while the plot is
  still growing, so later buildings do not take the room. Since a growing plot is not yet a field
  in range, the camp's spot is checked only for reach.
- A built Forester with no camp beside it, whose plot the camp search has given up on for good, is
  demolished in upkeep. Its spot is never used for a Forester again, so Wood demand builds a new
  one where a camp fits.

### Reaching a target with every slot taken

`ExtendNetwork` reaches out to a target beyond the network. When every anchor in reach has its
slots full, it now:

1. Upgrades the hub nearest the target whose next level (unlocked by tier) would cover it: a
   Medium Hub covers 44 cells and a Large Hub 56, against a Small Hub's 32.
2. Otherwise researches the next Network Expansion, but only when each fee item is in storage or
   can be sourced from fields the network reaches now.
3. Otherwise researches Outposts and places an Outpost and Relays, as before.

### Outposts and Relays

- An online Outpost serves something when a building other than a Relay is on its network, a
  building is under construction within its hub reach plus a Small Hub's coverage, or a field of a
  wanted deposit lies within that reach plus the deposit's extractor work radius. A deposit is
  wanted when the bot demanded it this think or the last, when its nearest field is beyond the
  network, or when it is the fuel being saved.
- Only an Outpost that has had a building on its network can go idle: a new one waits for what it
  was placed for, however long that takes to afford. Once it has had one, it is demolished after
  serving nothing for 5 minutes, one a think.
- Then each built Relay that no online Outpost is reached through is demolished, one a think, and
  none while an Outpost still waits offline for its Relays.
- Sand Collectors and Quarries need no such rule: they collect from Sand terrain and mountainsides,
  which never run out.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: `GrowWood` places the camp for a bare Forester;
  `RoomToCutPlot` accepts Forester spots; `Uncuttable`; `UpgradeHubToward` and `FeeInReach` in
  `ExtendNetwork`; `PlaceRequest.Upgrade` names the building an upgrade applies to.
- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs`: `DemolishUncutForesters`, `DemolishIdleOutposts`,
  `OutpostServes`, `DemolishDeadRelays`.

## Blueprint updates

- `docs/blueprints/bots.md`: the Forester placement and demolition rules, the Outpost and Relay
  demolition rule, and the hub upgrade and fee check in network extension.

## Verification

- New bot tests in `src/Telaelus.Bots.Tests/OutpostUpkeepTests.cs`: an Outpost whose last building
  went comes down with its Relay 5 minutes later and not before; a new Outpost with nothing yet
  stays; an Outpost with a building on its network stays.
- Seeds 18 and 20 rerun, then the full 24-seed batch against `20261208-204949-overbuild-fix-batch`.
- The bot tests (86) and sim tests (534) pass.

## Results

Seeds 18 and 20, one fix at a time (30 h limit):

| Run | Seed 18 | Seed 20 |
|---|---|---|
| Before (HEAD, `baseline-head`) | 18.2 h, 4.6 h blackout | 19.8 h, 5.4 h blackout |
| Forester room (`forester-room2`) | 20.1 h, 6.8 h blackout | 15.5 h, 1.6 h blackout |
| Plus hub reach (`hub-reach`) | 20.0 h, 3.7 h blackout | 15.5 h, 1.6 h blackout |
| All three (`all-three`) | 20.0 h, 3.7 h blackout | 15.5 h, 1.6 h blackout |

- Seed 18 now researches Outposts at 9.8 h instead of 15.5 h, through the fee check alone; no hub
  stood within reach of a target forest to upgrade. Its launch time holds, since its slowest step
  is the Electric Motors waiting on Rare Earths. Most of its remaining blackout falls between hours
  8 and 11, while Outposts is researched after the home Wood is gone.
- A first Forester fix without a matching room check built and demolished Foresters 1,018 times on
  seed 20; checking with the camp search's own rules and never reusing a demolished Forester's spot
  fixed it.
- Seed 18 launches 1.8 h later than before despite less blackout. With Outposts researched early,
  its player hand-harvests Wood from hour 9 to 12 instead of exploring, so it finds Rare Earths at
  17.8 h instead of 14.5 h. Before, the Network Expansion demand had it exploring for Rare Earths
  all that time. Which of the player's jobs comes first is left for a later change.
- The first version of the Outpost rule let any Outpost go idle. On seed 7 it tore down a new
  Outpost twice, 5 minutes after its Relay went up and before its extractor could come, and cost
  1.4 h. Only an Outpost that has had a building can now go idle, and seed 7 is back to 10.7 h.
- Full batch (24 worlds, 30 h, `20261209-101733-reach-fixes-batch` against the HEAD baseline
  `20261209-093920-baseline-head`, run from a worktree): 23 reached and 1 timeout in both. Total
  game time fell from 346.0 h to 342.2 h and total blackout from 19.8 h to 18.0 h; the median
  launch held at 11.3 h. Only five worlds changed: seed 20 4.3 h sooner; seed 1 1.2 h sooner but
  with 3.9 h of blackout instead of 1.8 h; seed 18 1.8 h later; seed 2 still timed out, with 2.8 h
  of blackout instead of 1.8 h; seed 14 changed by under 0.1 h. The other 19 matched exactly.
