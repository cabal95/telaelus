# A tier 1 Rock Crusher, slow until researched

- Status: Implemented
- Id: 2612091346-tier-1-rock-crusher
- Depends-on: 2612091131-bot-network-reach

## Summary

The Rock Crusher becomes a tier 1 building, so a world whose nearest Sand is far away can still
make the Glass that tier 2 needs. It is a slow, costly fallback: 4 Stone to 1 Sand every 30 s
instead of 2 Stone every 10 s, and it costs Lumber in place of Steel. A new tier 2 research
project, Better Crushing, brings a cycle down to 20 s.

## Motivation

Tier 2 needs Glass, and Glass needs Sand. Steel Works, the research that unlocks tier 2, takes 40
Glass, which is 80 Sand. Today the Rock Crusher is the only way to make Sand, and it is a tier 2
building that costs 10 Steel, which needs Steel Works. So a world with no Sand nearby cannot reach
tier 2 until the player finds some.

Seed 2 shows the cost. Its nearest Sand is 253 map cells from spawn, the farthest of seeds 1 to 60
(the median is 87; 9 of 60 lie beyond 150). The bot explores from hour 1 to hour 18 before finding
it, then plays a normal game of about 12 hours, so it times out at 30 h and launches at 31.1 h
with a 40 h limit. We decided to keep worlds like it as outliers rather than promise nearer Sand
in world generation. A slow tier 1 source keeps them slow without making them nearly unwinnable.

Seed 2 has Stone to spare for it. At the start, 2 Stone fields holding 2,000 Stone lie inside the
HQ's coverage, and 6 fields holding 8,400 lie within hub reach. By hour 18 of a batch run the bot
had taken only about 600. At 4 Stone to 1 Sand, tier 2 needs 320 Stone for its 80 Sand.

## Design

### The Rock Crusher

| | Today | Proposed |
|---|---|---|
| Tier | 2 | 1 |
| Cost | 30 Iron, 10 Steel, 20 Stone | 30 Iron, 20 Stone, 20 Lumber |
| Power | 15 | 15 |
| Recipe | 2 Stone → 1 Sand, 10 s | 4 Stone → 1 Sand, 30 s |

- At 30 s a cycle, one crusher makes 2 Sand a minute from 8 Stone a minute. The 80 Sand for Steel
  Works takes 40 minutes and 320 Stone. One Mine on Stone (about 10 a minute) keeps it fed.
- The recipe stays 4 Stone to 1 Sand at every tier, so the crusher stays a fallback: today's 2
  Stone every 10 s goes. If 4 Stone proves too costly on seed 2, the next try is 2 Stone.
- A tier 1 Burner Generator supplies 35 Power, enough for the crusher's 15 alongside a Research
  Lab's 10.
- Its description stays "Crushes Stone into Sand; needs Power."

### Better Crushing

- A tier 2 speed project for the Rock Crusher family, like Better Mining: Rock Crushers work 50%
  faster, so a cycle takes 20 s.
- Fee: 40 Iron, 20 Steel, 20 Stone. Work: 600 s. No prerequisites. It takes a free cell in the
  tier 2 rows of the research grid.

### Saves

Only the tier, cost, and recipe time change, and the project is new, so saves keep their format.
A saved Rock Crusher loads as the same building and crushes at the new rate.

### Bots

- The bot already falls back from Sand to the Rock Crusher (`Fallback.MakeInstead`) once Sand has
  not been found for 20 minutes and the maker's tier is open. With the crusher at tier 1, that now
  happens in the first hour on most worlds.
- Making a deposit becomes a stopgap. Until a field of it lies where the network reaches (or a hub
  could reach from an anchor with a free slot), a player left with nothing else to do, not even a
  hand-harvest, keeps exploring for one.
  Once one does, the bot takes the deposit out of `Made` ("Sand back to fields"), re-plans, and
  extracts it again; its crushers stand idle. Without this, the bot crushed all its Sand for the
  rest of the run on 20 of 24 worlds, even with 26,000 Sand known (seed 10), and stopped
  exploring for Sand once it made it (seed 6 never found a field).
- The pre-check only lets a deposit switch to its maker when some of the deposit is in reach,
  because the maker's tier needed some of it first. That condition goes: a maker whose tier needs
  none of the deposit can always be switched to. For the Rock Crusher, no condition is left.

### Alternatives considered

- **Levels: a new slow level 1 under today's Rock Crusher.** This reads best in game (a tier 1
  machine that upgrades), but a saved Rock Crusher is level 1 today. Shifting it to level 2 changes
  what saves mean, and saving allows no migrations, so every old save, the demo save included,
  would stop loading.
- **Move the Rock Crusher to tier 1 at 2 Stone to 1 Sand.** Kept as the fallback if 4 Stone proves
  too costly.
- **Move the Rock Crusher to tier 1 unchanged.** This is simplest, but it makes 5 Sand a minute
  from the start, which makes Sand Pits and Sand fields matter much less on every world.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: the Rock Crusher's tier and cost.
- `src/Telaelus.Sim/Recipes.cs`: the Sand recipe's time.
- `src/Telaelus.Sim/ResearchDefs.cs` and `ResearchProject`: Better Crushing.
- `src/Telaelus.Bots/Run/PreCheck.cs`: the make-instead condition, keyed on whether the maker's tier
  needs the deposit (and only for a deposit something makes).
- `src/Telaelus.Bots/Planning/InputPreferences.cs`: `Extracting`, the reverse of `Making`.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`, `PlannerBot.Upkeep.cs`, `PlannerBot.cs`: the
  stopgap (`_stopgaps`, `EndStopgaps`, `ExploreForStopgaps`).
- Tests: `SandTests` and `ProcessSpeedTests` (sim), `StopgapTests` (bots), and the `renewables` and
  `build-menu` scenarios.

## Blueprint updates

- `docs/blueprints/buildings.md`: the Rock Crusher's tier, cost, and recipe in the tables and the
  processor note; the tier list.
- `docs/blueprints/research.md`: Better Crushing.
- `docs/blueprints/bots.md`: the pre-check's make-instead rule; making a deposit as a stopgap.
- `docs/blueprints/testing.md`: the Rock Crusher's recipe in `SandTests`, and the `renewables` and
  `build-menu` scenarios. The tier test exception for the Rock Crusher's Sand stays, since Sand is
  a raw resource.

## Verification

- Sim tests: `TierTests` (the crusher placeable at tier 1, costing nothing above tier 1); the
  recipe's time with and without Better Crushing; Better Crushing in the speed project tests.
- Integration tests: the Rock Crusher scenario, whose timing changes with the recipe.
- Bot tests, and `check --seeds 1-24` for any change in the pre-check's verdicts.
- The 24-world batch at 30 h against a fresh baseline. Seed 2 should launch well inside 30 h; the
  other worlds should not get slower.

## Decisions

- Cost 30 Iron, 20 Stone, 20 Lumber; recipe 4 Stone to 1 Sand every 30 s, tried on seed 2 first
  (2 Stone if that proves too costly).
- Better Crushing brings a cycle to 20 s; its fee (40 Iron, 20 Steel, 20 Stone) and work (600 s)
  as proposed.

## Results

- Sim tests 536, bot tests 87, and integration tests 97 pass. `check --seeds 1-24` finds all 24
  worlds winnable.
- The 24-world batch at 30 h (`test-output/bots/20261209-132922-stopgap-batch4`) against the
  committed code (`20261209-101733-reach-fixes-batch`): 24 of 24 launch (was 23, seed 2 timing
  out). Total game time 342.2 h to 346.5 h; blackout 18.0 h to 18.3 h; median 11.7 h to 13.1 h.
- Seed 2 launches at 28.1 h. Its Sand is crushed from 0.6 h and tier 2 comes at 1.8 h (was 20 h);
  its wait is now its only Crude Oil, in the same far desert, found at 18.9 h.
- The crusher alone (no stopgap) launched seed 2 at 24.3 h but slowed most other worlds (median
  13.2 h), since the bot crushed all its Sand for the rest of the run. With the stopgap, 18 worlds
  go back to Sand fields, and the other seeds move by -2.1 h to +3.3 h. Repeat runs with small
  changes moved single worlds by about 2 h, so most of that spread is within noise.
- Three intermediate versions showed the player exploring when it had other work: exploring for
  Sand before the demand pass (7 timeouts), exploring near the HQ without uncovering cells (seed 11
  stalled), and exploring on after Sand was found (seed 2 waited 7 h on its Oil Well). The stopgap
  explores only when the player has nothing else to do, while no field of the deposit is known,
  and stops after 10 minutes without a new cell. A single gate for every explore claim is left to
  its own changeset.
