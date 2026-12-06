# Planet Daylight

- Status: Implemented
- Id: 2612051800-planet-daylight
- Depends-on: none

## Summary

Make the hours of daylight a rule of the planet (`PlanetDef`), the first of the per-planet rules
that later planet types will set, and give the starter planet 14 hours of light, twilights
included: first light at 5:00, full sun from 6:30 to 17:30, dark at 19:00.

## Motivation

From `TODO.md`, Bugs / Quality of Life: "Solar array shouldn't start powering up until 6am. Sunrise
shows at 3:30am, which isn't right."

Today the day is a fixed curve in `Simulation.DaylightAt`: light from 0.15 (3:36) to 0.85 (20:24),
16.8 hours, full from 6:00 to 18:00. The top bar switches to the sun icon at 3:36 and Solar Arrays
start giving power then.

Planet types are planned (game-plan.md, and the balance bots exist to compare them). Each will set
rules such as the hours of daylight and how dry it is. So the fix should not just move the
constants: the day's shape should come from the planet, and the starter planet sets this one.

## Design

### The day cycle, a planet rule

- A new record, `DayCycle(float LightHours, float TwilightHours)`, on `PlanetDef` as `Day`.
  - `LightHours`: hours from first light to dark, twilights included.
  - `TwilightHours`: how long each of dawn and dusk lasts, the light rising or falling linearly.
  - The light is centered on midday (12:00). An off-center day is not needed yet.
- From those, it gives:
  - `DaylightAt(timeOfDay)`, 0 to 1, the curve `Simulation.DaylightAt` has today: 0 in the dark,
    rising through dawn, 1 in full sun, falling through dusk.
  - `Sunrise` and `Sunset`, the times of first light and dark (0 to 1), for the presentation's sun
    height.
- **The starter planet:** `new DayCycle(14, 1.5)`.

  | | Today | Starter planet |
  |---|---|---|
  | First light | 3:36 | 5:00 |
  | Full sun | 6:00 to 18:00 | 6:30 to 17:30 |
  | Dark | 20:24 | 19:00 |
  | Light, twilights included | 16.8 h | 14 h |
  | Dark | 7.2 h (3 min) | 10 h (4 min 10 s) |
  | Solar Array, average over a day | 36 Power | 31 Power |

  Twilight at 1.5 hours is my pick: long enough to see the light warm and fade (37.5 s of a
  600 s day), short enough that 11 of the 14 hours are full sun. It is one number to tune.
- `DayLength` (600 s) stays a constant of the sim, not a planet rule, until a planet needs a
  different one.

### Where the sim and presentation read it

- `Simulation.Planet`: the world's planet, or `PlanetDefs.Starter` for the bounded test maps
  (which have none), so every world has a day.
- `Simulation.Daylight` reads `Planet.Day.DaylightAt(TimeOfDay)`. The Solar Array, its "Night:
  supplies nothing" status, the detail panel's rate, and the top bar's sun and moon icon all read
  `Daylight` already, so they follow: the sun icon and solar power start at 5:00.
- `DayLight.Apply` (the world light) takes the day cycle: its daylight blend from `DaylightAt`,
  and the sun's height (how warm the light is) over `Sunrise` to `Sunset` instead of the fixed
  0.15 to 0.85. The menu's town (`TownLife`) uses the starter planet's.
- Saves are unchanged: the planet is already saved by name, and the starter is the only one.
- Times set elsewhere still fall where they should: a new game starts at 7:12 (full sun), the
  demo save at 22:48 (dark).

## Code changes

- `src/Telaelus.Sim/PlanetDef.cs`: `DayCycle` (with `DaylightAt`, `Sunrise`, `Sunset`); `Day` on
  `PlanetDef`; `PlanetDefs.Starter` gets `new DayCycle(14, 1.5)`.
- `src/Telaelus.Sim/Simulation.cs`: `Planet`; `Daylight` reads the planet; the static
  `DaylightAt` goes (callers move to `DayCycle.DaylightAt`).
- `src/Telaelus/Presentation/DayLight.cs`: `Apply(light, timeOfDay, day)`.
- `src/Telaelus/Presentation/GameRoot.cs`, `TownLife.cs`: pass the day cycle.
- `src/Telaelus.Sim.Tests/PowerStoreTests.cs`: the daylight cases at the new times; the Solar
  Array's half output at 18:15 (0.7604) instead of 0.8; new cases for `DayCycle` (14 hours of
  light, twilights of 1.5, centered on midday; a different cycle gives a different curve).

## Blueprint updates

- `docs/blueprints/simulation.md`: the time of day section: daylight from the planet's day cycle,
  the starter's times, and the minutes of a 600 s day.
- `docs/blueprints/world-generation.md`: **Planet** lists the day cycle with the biome weights,
  and says planets carry the world's rules.
- `docs/blueprints/buildings.md`: the Solar Array's average, about 31 over a day.
- `docs/blueprints/presentation.md`: the top bar's sun from first light; `DayLight` reading the
  planet's day cycle.

## Verification

- `dotnet test src/Telaelus.Sim.Tests` passes (490), with `PowerStoreTests` covering:
  - The starter planet's day: 0 at 0:00, 4:48, 5:00, 19:00, 19:15; 0.5 at 5:45 and 18:15; 1 at
    6:30, 12:00, 17:30.
  - A 10-hour `DayCycle` with 2-hour twilights: `Sunrise` 7:00, `Sunset` 17:00, the curve between,
    and a time past 1 wrapping.
  - The Solar Array: 60 at noon, 30 at 18:15, 0 at 4:48, 0 and "Night: supplies nothing" at 19:15.
- `dotnet test src/Telaelus.Integration.Tests` passes (93).
- A windowed look with a Solar Array's detail panel open:

  | Time | Daylight | Top bar | Array |
  |---|---|---|---|
  | 4:48 | 0 | moon | +0, "Idle: Night: supplies nothing" |
  | 5:45 | 0.50 | sun | +30.1, Working |
  | 12:00 | 1 | sun | +60 |
  | 18:15 | 0.50 | sun | +29.9 |
  | 19:15 | 0 | moon | +0, "Idle: Night: supplies nothing" |

  The light is moonlit blue at 4:48 and 19:15, warm and dimmer at 5:45 and 18:15, white at noon.
