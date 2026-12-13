# Power and Water balancing

- Status: Implemented
- Id: 2612122135-balance-power-water-draws
- Depends-on: 2612121927-balance-extractors-wheel-roads

## Summary

New Power and Water draws and supplies. The old values are below, with a column for each new
value; a blank in **New** keeps the old value.

## Motivation

Playing a build from some commits ago, the game felt too power hungry. With about 6 Burner
Generators, 2 Solar Arrays, and 8 Water Wheels (at the time about 210 + 120 at midday + 40, near 400
Power), buildings still had to be switched off and on by hand all the time to keep things running.
The heavy makers are what eat it: an Electric Smelter alone took 60, the Electrolyzer 50.

Most of the cut lands on those heavy draws. One example mid-game base has four Electric Smelters,
two Refineries, a Chemical Plant, an Electrolyzer, a Fabricator, an Electronics Works, two Drill
Rigs, and a Research Lab. It drew 445 and now draws 265, 40% less. Across one of each powered
building and level the total falls from 675 to 490.

Solar and batteries are set to pair one to one. Over a 600 s day with 14 light hours and 1.5-hour
twilights, daylight averages about 52%, so a Solar Array at 50 averages about 26 Power. A Battery
Bank holding 9,000 carries a steady 26 through about 250 s of dark and the dim ends of the
twilights (about 7,000 Power-seconds), with room to spare. Its midday surplus of about 24 refills
it within its 50 rate.

Water moves the other way where it makes a building a siting choice. The nuclear chain (Fission
Reactor 30, Enrichment Plant 10) needs about three Advanced Pumping Stations facing water, and the
Electrolyzer (6) needs more than one level 1 pump. The Concrete Mixer and Brine Well drop to 1,
and the Forester to 4, one Water Pump's worth.

Later TODO items build on this: choosing when a building runs (all day or daylight only), so costly
buildings can run on solar by day, and bot logic for solar and batteries where Coal is scarce.

## Design

### Power draws

Sorted by current draw. An upgrade level is its own row.

| Building | Upgrade of | Tier | Power | New |
|---|---|---:|---:|---|
| Lumber Mill | Lumber Camp, level 2 | 2 | 5 | |
| Pumping Station | Water Pump, level 2 | 2 | 5 | |
| Sand Collector | Sand Collector, level 1 | 2 | 5 | |
| Research Lab | | 1 | 10 | |
| Concrete Mixer | | 2 | 10 | 5 |
| Drill Rig | Mine, level 2 | 2 | 10 | |
| Oil Rig | Oil Well, level 2 | 2 | 10 | |
| Quarry | | 2 | 10 | |
| Sand Sifter | Sand Collector, level 2 | 2 | 10 | |
| Advanced Lumber Mill | Lumber Camp, level 3 | 3 | 10 | |
| Advanced Pumping Station | Water Pump, level 3 | 3 | 10 | |
| Rock Crusher | | 1 | 15 | 5 |
| Brine Well | | 2 | 15 | |
| Deep Well | Oil Well, level 3 | 3 | 15 | |
| Sand Dredge | Sand Collector, level 3 | 3 | 15 | |
| Fuel Plant | | 2 | 20 | 10 |
| Steel Mill | Smelter, level 2 | 2 | 20 | 15 |
| Electronics Works | | 3 | 20 | 15 |
| Chemical Plant | | 2 | 25 | 15 |
| Refinery | | 2 | 25 | 20 |
| Deep Mine | Mine, level 3 | 3 | 30 | 20 |
| Fabricator | | 3 | 30 | 20 |
| Tile Kiln | Kiln, level 3 | 3 | 30 | 20 |
| Semiconductor Fab | | 3 | 40 | 25 |
| Assembly Plant | | 4 | 40 | 30 |
| Electrolyzer | | 2 | 50 | 25 |
| Shipyard | | 4 | 50 | 45 |
| Electric Smelter | Smelter, level 3 | 2 | 60 | 30 |
| Enrichment Plant | | 4 | 80 | 60 |

### Power supplies

| Building | Tier | Power | Notes | New |
|---|---:|---:|---|---|
| Water Wheel | 1 | 10 | on a river bank; no fuel | |
| Burner Generator | 1 | 35 | burns Coal, Charcoal, or Wood | |
| Solar Array | 3 | 60 | times the daylight: 60 at midday, none at night | 50 |
| Battery Bank (output) | 3 | 50 | most it gives out at once (`StoreRate`) | |
| Battery Bank (stored) | 3 | 6,000 | Power-seconds it holds (`StoreCapacity`) | 9,000 |
| Fission Reactor | 4 | 400 | burns Fuel Rods; draws 8 Water | |

### Water draws

Sorted by current draw.

| Building | Tier | Water | New |
|---|---:|---:|---|
| Concrete Mixer | 2 | 2 | 1 |
| Brine Well | 2 | 2 | 1 |
| Chemical Plant | 2 | 2 | |
| Refinery | 2 | 2 | |
| Electronics Works | 3 | 2 | |
| Enrichment Plant | 4 | 2 | 10 |
| Electrolyzer | 2 | 4 | 6 |
| Semiconductor Fab | 3 | 4 | |
| Forester | 2 | 5 | 4 |
| Fission Reactor | 4 | 8 | 30 |

### Water supplies

| Building | Upgrade of | Tier | Water | Notes | New |
|---|---|---:|---:|---|---|
| Water Pump | Water Pump, level 1 | 1 | 4 | faces water; draws no Power | |
| Pumping Station | Water Pump, level 2 | 2 | 10 | draws 5 Power | |
| Advanced Pumping Station | Water Pump, level 3 | 3 | 16 | draws 10 Power | |

### The bot when no pump fits

With the Electrolyzer at 6 Water, world 48 (room for two Water Pumps, 8 Water) no longer fits the
Refinery's 2 beside the Electrolyzer and Concrete Mixer (7). The pump upgrade waits on Powered
Pumping, whose fee takes Steel, and the bot took an upgrade only when its research could start now
(2612121927's fix for 33-4), so it explored for water until the map ran out (48-3 and 48-8
stalled). Now, when a new pump's search finds no spot at all and the network is not reaching out to
one, the bot works toward the next pump level anyway: the level's research, with its fee and
prerequisites (here Steelmaking for the Steel). Reaching out still comes first, so 33-4, where a
new pump could be reached, is unchanged.

**Unchanged.** Every row with a blank **New**: the Water Wheel, the Burner Generator, the Battery
Bank's 50 rate, the Fission Reactor's 400 Power, and the pumps' Water. Costs, tiers, recipes, and
how capacity, brownouts, and blackouts work.

## Code changes

- `src/Telaelus.Sim/BuildingDefs.cs`: the draws and supplies in the tables, and the Battery Bank's
  `StoreCapacity`.
- `src/Telaelus/Presentation`: the "Stores 9000 Power" and "3200 / 9000" examples in doc comments.
- Sim tests rebuilt on the new numbers so each still makes the shortage it is about: the brownout
  block takes six Refineries (140 against 105), the shortage-speed and powered-pump tests five,
  two Electric Smelters stand in for one past a bank's rate, the reactor tests stand on eight Water
  Pumps round a 2 x 2 pond (32 Water) with an Electrolyzer for the Water brownout (36 against 32,
  300 Power), and the two end-to-end runs use Pumping Stations and fewer Burner Generators.
- Bot tests the same way: three Steel Mills (45 against 35) where two were, five where four were, a
  third beside the Lumber Mill; the switch-back test's four Rock Crushers (45, then 25 with three
  gone, as before); the pond test's three Foresters with one shed allowed (each Forester now
  matches one pump, so shedding would otherwise end the shortfall).
- New `ASolarArray_AndABatteryBank_CarryASteady25PowerThroughAFullDay` in `PowerStoreTests`.
- `src/Telaelus.Bots/Bot/PlannerBot.Capacity.cs`: `BuildProvider` builds the next pump level
  (pursuing its research) when a Water Pump is blocked with no reach-out.
- New `With_no_spot_for_a_pump_and_no_Steel_the_bot_works_toward_Powered_Pumping` in the bots'
  `PumpTests` (the pond map with no Steel; the bot starts Steelmaking). It fails without the fix.
- Integration scenarios: `power-consumers` (the array's 50; eight pumps for the reactor),
  `power` (a Chemical Plant into the brownout, an Electrolyzer into the blackout), `renewables`
  (the Forester's 4), and `showcase` (two more Advanced Pumping Stations, 57 buildings).

## Blueprint updates

- `docs/blueprints/buildings.md`: the "At a glance" table, the per-family tables, and the Solar
  Array, Battery Bank, and Fission Reactor text.
- `docs/blueprints/testing.md`: the tests that changed and the new one.
- `docs/blueprints/presentation.md`: the battery readout and tooltip examples.
- `docs/blueprints/bots.md`: working toward the next pump level when no pump fits.
- `TODO.md`: the Electric Smelter and Battery Bank balancing items come off.

## Verification

- Sim, bot, and integration tests pass, the new solar and battery test among them.
- The launch goal never builds the Solar Array, Battery Bank, Fission Reactor, Enrichment Plant, or
  Brine Well, so the bot run checks only the other draws; the sim tests cover those.
- Worlds 1 to 48, bot seeds 1 to 8 against `20261212-191434-bigrun-balance4-pumpfix`.

### Results

- The new values alone (`20261212-202416-bigrun-power-water`): 382 reach and 48-3 and 48-8 stall
  ("no spot for Water Pump"); -0.45 h per run ± 0.05 h over the 382; total blackout 117.1 h to
  58.1 h. Think time rose (6,165 s to 8,388 s) from the two stalled runs exploring for 20 hours.
- Replaying world 48, bot seeds 3 and 8, without and with the bot fix: both stall without it, both
  reach with it (48-3 researches Steelmaking at 2.6 h, Powered Pumping at 3.1 h, builds the Refinery
  at 3.2 h, and launches at 8.7 h).
- With the bot fix (`20261212-212303-bigrun-power-water-pumpfix`): all 384 reach; -0.47 h per run ±
  0.05 h (258 faster, 123 slower); median 10.2 h to 9.6 h; total game time 4294.8 h to 4115.1 h;
  total blackout 117.1 h to 58.3 h; think time 6,165 s to 6,098 s. Against the run without the fix,
  374 of 384 play exactly the same. 48-3 and 48-8 take 0.2 h and 0.4 h longer than before this
  changeset. Biggest slowdowns: 40-6 +2.5 h, 29-6 +2.0 h, 9-5 +1.9 h; biggest gains: 40-2 -5.0 h,
  2-3 -4.1 h, 18-5 -3.8 h.
- The new solar and battery test fails at the old 6,000 capacity (a blackout before dawn); the bot
  pump test fails without the fix.
- Sim (539), bot (138), and integration (97) tests pass.
- The README's showcase picture (`docs/images/showcase.png`, copied by hand from a windowed
  `showcase` run) predates the two added pumps and was not re-rendered.
