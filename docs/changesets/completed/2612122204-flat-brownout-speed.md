# A brownout runs at three quarters speed

- Status: Implemented
- Id: 2612122204-flat-brownout-speed
- Depends-on: 2612122135-balance-power-water-draws

## Summary

A capacity type in a brownout runs at a flat 0.75 speed, however far demand is over supply, in place
of 1 less twice the overload (0.8 at 10% over, 0.5 at 25%).

## Motivation

From the TODO: during a brownout, take a fixed share off speed instead of scaling it by how deep
the overload is. A brownout then reads as one plain state (things run at 75%), and a base just over
its supply is not punished more than one at the edge of it is helped.

## Design

- `BrownoutSpeed` (0.75), a constant beside `BrownoutLimit`. The type's speed is 1 when Normal,
  `BrownoutSpeed` in a Brownout, and 0 in a Blackout. The states and the 25% limit are unchanged.
- The speed still multiplies a building's whole speed, `(1 + level + research + fuel) x shortage`,
  so every building loses the same share: a plain building runs at 75%, a Drill Rig with Better
  Mining I at 150% (from 200%).
- A provider that draws capacity still supplies times its speed: a Pumping Station in a power
  brownout supplies 7.5 Water. The Fission Reactor in a Water brownout supplies 300 Power.

Compared with today, a brownout is harsher just over supply (0.75 against 0.8 at 10% over, the two
equal at 12.5%) and milder deeper in (0.75 against 0.5 at 25%).

**Unchanged.** The Normal, Brownout, and Blackout states and where they begin; the order capacity
types are worked out in; Battery Banks covering a shortage before the state is set; the bot's
shedding and provider rules.

## Code changes

- `src/Telaelus.Sim/SimulationCapacity.cs`: `BrownoutSpeed` and the Brownout speed.
- Tests and scenarios that check a brownout's speed.

## Blueprint updates

- `docs/blueprints/buildings.md`: the speed rule and its examples.
- `docs/blueprints/testing.md`: the tests that check a brownout's speed.
- `TODO.md`: the brownout item comes off.

## Verification

- Sim, bot, and integration tests pass.
- Worlds 1 to 48, bot seeds 1 to 8 against `20261212-212303-bigrun-power-water-pumpfix`.

### Results

- `20261212-215152-bigrun-flat-brownout`: all 384 reach, as before; +0.01 h per run ± 0.01 h (81
  faster, 94 slower; 174 of 384 play exactly as before); median 9.6 h to 9.7 h; total blackout
  58.3 h to 58.9 h. The bot keeps headroom and sheds idle load, so it is seldom in a brownout long;
  the largest moves (19-6 +2.3 h, 24-4 +2.2 h, 12-4 -1.2 h) are runs whose choices drifted.
- Sim (539), bot (138), and integration (97) tests pass.
