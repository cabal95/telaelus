# Winnable Ice Worlds

- Status: Implemented
- Id: 2612251500-winnable-ice
- Depends-on: 2612251323-two-level-extractors

## Summary

Every Ice world holds a **Tar Pit**: an endless motherlode of Crude Oil and a little Sulfur, the two
things a first launch needs that no Ice world has today. One is always within reach of the start,
and others form by chance. With that, a new game may start on Ice. The bots also learn to build
beside a motherlode, which a mistake has kept them from doing on any planet.

## Motivation

- **An Ice world cannot be won.** The first launch needs 860 Crude Oil and 8 Sulfur, and no biome in
  the Ice mix holds either. The bots' resource check passes on 48 of 48 Temperate worlds and 0 of 48
  Ice worlds.
- **One endless source suits Ice better than scattered oil fields.** It is hard to find without
  exploring, and once found it never runs out, though it is slow. Oil fields in the Tundra (this
  changeset's first draft) would make Ice play like Temperate.
- **The Deep Well no longer needs oil to reach.** It is Tier 2 now, and its research and cost take
  none, so a pit alone is enough.

## Design

### The Tar Pit

| | Tar Pit | Salt Dome, to compare |
|---|---|---|
| Yields | Crude Oil 75%, Sulfur 25% | the same |
| One Crude Oil | every 10 s | every 5 s |
| One Sulfur | every 30 s | every 15 s |
| Worked by | Deep Well | Deep Well |
| Forms in | Tundra, on Ice worlds only | Desert |

- The 860 oil for a launch takes one Deep Well about 2.4 hours, or four around the pit 36 minutes.
- **Ice only.** Temperate and Barren worlds have some Tundra too. Pits there would take the place of
  about half their Mineral Sands, for little gain.
- It looks like the other motherlodes: the ring of dark boulders, set with its yields' own rocks. It
  needs no new model.

### One is always in reach

- **Where:** 60 to 150 map cells from the spawn, on open Tundra. The player sees about 6 cells
  around them, so finding it is a real search.
- **On foot:** the player can walk to it from the spawn without a bridge.
- **How it is picked:** the chunks in that range are tried in an order hashed from the seed. The
  first with a spot that fits holds the pit, in place of any motherlode it would have had. If none
  fits, the range widens by 64 cells and is tried again.
- **Small islands:** about 1 start in 200 is on an island or in a walled-in pocket with no such
  ground. Its pit lies nearer, from 24 cells out, on whatever ground there is.
- **Others form by chance.** A motherlode that lands in Tundra on an Ice world is a Tar Pit half the
  time and Mineral Sands the other half.

Checked on 3,000 Ice worlds: every one has its pit, the typical one 121 cells from the spawn and
none beyond 150. 15 of them needed the small-island rule. Choosing it takes about 0.05 s when a
world is made, and 0.4 s at worst.

### Starting on Ice

- `PlanetKinds.CanStart` includes Ice. The start planet is the innermost Temperate one, else the
  innermost Barren or Ice one, else another system is picked.
- Over 3,000 systems, that changes which planet a new game starts on:

  | Start planet | Today | With Ice |
  |---|---|---|
  | Temperate | 67% | 57% |
  | Barren | 33% | 22% |
  | Ice | none | 21% |

- About one new game in five starts on the slowest kind of world. This was put to the user, who
  chose to include it.

### How it plays

Bot games on 24 worlds with 3 bots each and a 30-hour limit:

| | Launched | Mean launch | Median | Slowest |
|---|---|---|---|---|
| Ice | 69 of 72 | 17.5 h | 17.2 h | 27.9 h |
| Temperate, before and after | 72 of 72 | 13.0 h | 11.8 h | 24.7 h |

- Ice is a slower start by about 4.5 hours, but it can be won.
- The three that did not launch are all of World 15's, stopped by a bug that is not about Ice
  (below).
- 71 of the 72 Temperate games played exactly as before. No bot there used a motherlode, though it
  now could.

### The bots

- **They could not build beside any motherlode.** A bot leaves a clear ring around each building,
  with no field in it. A deep building has to touch its motherlode, which counts as a field, so no
  spot ever passed. In the 144 Temperate games played for the last changeset, no bot built at one.
  The ring now ignores the motherlode the building is for.
- **The resource check** counted a Deep Well as out of reach on worlds with no Sand fields. It now
  allows for Sand made from Stone, as it does elsewhere.
- **A second yield from the same pit.** In one trial game the bot had a Deep Well on its only pit,
  needed Sulfur, and kept looking for room for a second well instead of switching the first. It
  now switches a well it has when no other fits.
- **A Deep Well giving Sulfur was left off.** In a power shortage the bot switches off collectors it
  does not need, and switches them on again when it does. It judged a Deep Well by the Oil Well's
  list of deposits, which is Crude Oil alone, so one set to Sulfur never counted as needed. Four of
  the first 72 Ice games stopped this way, waiting for 4 Sulfur. It now goes by what the building
  yields, and all four launch.

**World 15's stall is not about Ice, and is left to a changeset of its own.** `MapRoute.Find` steps
from corner to corner between two map cells even where a river running diagonally between them bars
the way. The bot then walks back and forth at the river, never gets where it is exploring to, and
stops at 5 to 7 hours, before it needs any oil. The same bad steps happen on Temperate worlds (6 and
9), where they have not stopped a game. In a scratch copy that takes such a step only past an open
side cell, World 15 launches for all three bots, at 22.5, 23.3, and 31.7 hours.

### Saves

`SaveFormat.Version` goes from 5 to 6, and older saves stop loading. With Ice as a start, some
systems get a different start planet, which moves the asteroid field near it. Without that, the
version can stay: an Ice world already visited would only lack its sure pit if that ground had been
explored.

### Out of scope

- Volcanic ground on Ice, which the first draft added for its Sulfur. The pit covers that.
- Any stall that is not about Ice worlds, such as a bug the bots already had. It gets a changeset of
  its own (World 15, above).

## Code changes

- `MotherlodeDefs.cs`: `MotherlodeType.TarPit` and its definition. `BaseSeconds` becomes a value of
  each kind (10 for the Tar Pit, 5 for the rest).
- `PlanetDef.cs`: a planet can name a motherlode kind of its own (`OwnMotherlode`), which forms
  there by chance and which every world of it holds one of. Ice names the Tar Pit.
- `WorldGenerator.cs`: which kinds can form asks the planet as well as the biome. The sure
  motherlode (`WorldGeneratorSureMotherlode.cs`) is chosen with the spawn, and `Generate` places it.
- `SystemLayout.cs`: `CanStart` takes in Ice.
- `SaveFormat.cs`: `Version` 6. The demo save is written again, and the bots' test saves have their
  version raised.
- **Bots:** `Placement` (the ring), `PlannerBot.Deep.cs` (switching a standing well),
  `PlannerBot.Capacity.cs` (what a deep building is needed for), and `PreCheck.cs` (made Sand).
  `check` and `run` take `--planet <Starter|Barren|Ice>`, default `Starter`, and a report records
  it.
- **Survey:** `--planet` too, so an Ice world can be drawn and its pit found.
- **Left over from the last changeset:** the comment on `MotherlodeDef` and a line in `bots.md`
  still call the deep levels level 3.

## Blueprint updates

- `resources.md`: the Tar Pit in the motherlode table, and seconds per kind.
- `world-generation.md`: a planet's own motherlodes, the sure pit and how it is picked, and the line
  that calls an Ice world the reverse of a Barren one.
- `space.md`: Ice as a start planet.
- `bots.md`: the clear ring beside a site, switching yields, what a deep building is needed for,
  made Sand in the check, and `--planet`.
- `buildings.md`: the Deep Well works Tar Pits. `game-plan.md`: the Tar Pit among the motherlodes.
- `saving.md`: the version. `testing.md`: the new tests.
- `CLAUDE.md`: `--planet`.

## Verification

- **Unit tests, sim:**
  - Two starts on small islands have their pit nearer.
  - On 48 Ice worlds, the sure pit is on Tundra, at least 60 cells out, and can be walked to from
    the spawn. World 1, whose pit was cut off in the trial, is one of them.
  - The same seed gives the same pit, whatever order the chunks are generated in.
  - Temperate and Barren worlds never hold a Tar Pit. A hash of their chunks for a few seeds,
    recorded before the change, is the same after it.
  - A Deep Well beside a pit yields oil every 10 s and Sulfur every 30 s.
- **Unit tests, bots:**
  - A bot builds a Deep Well beside a pit, and a Deep Mine beside a Laterite.
  - With one well on the only pit and no room for another, it switches to Sulfur when that is
    needed.
  - A well giving the Sulfur wanted is switched back on after a power cut.
  - The launch check passes on every kind of planet a game can start on, now with Ice.
- **Bots on Ice:** `check` passes on 48 of 48 worlds. In a batch of 24 worlds with 3 bots each and a
  30-hour limit, every game launches or has its cause found and written here:
  - None stops for want of oil or Sulfur, or for any other cause that is about Ice worlds. Those are
    fixed before this is stamped.
  - A game stopped by an unrelated bug may stay, with that bug left to its own changeset.
  - A game that runs out of time is played again with a longer limit, to tell slow from stuck.
- **Bots on Temperate:** the ring fix lets bots use motherlodes there for the first time. The same
  72 games as last time all still launch, and the mean is no more than 0.5 h later.
- **By eye:** a Tar Pit in the snow with a Deep Well beside it, its panel, and its place on the
  minimap, windowed.
- `dotnet test` passes for the sim, bots, and integration projects.
