# System Identity

- Status: Implemented
- Id: 2612251213-system-identity
- Depends-on: none

## Summary

Every solar system is identified by the server seed and a 16-bit system id, and that pair always
gives the same planets, fields, patrols, and two-word name ("Amber Reach"). There is no home system
and no Home planet: every system is made by the same rules, and a new game starts the player on a
Temperate planet, or a Barren one where there is none, in a system picked for them. On one server,
two players can start in different systems. Nothing in the game travels between systems yet; the
survey tool lists them.

## Motivation

- Travel between systems needs a way to say which system: in a save, on a galaxy map, in chat, and
  between players. A small number and a name that convert to each other cover all of these.
- The game is meant to become multiplayer, with players starting in different systems and meeting
  once they have jump drives. "Home" cannot be a fact about a system then: one player's start is
  just another system to everyone else.
- The generator can only make the starter system, with Home as planet 0 and Field A beside it. A
  second system made with it would hold a second Home.
- Settling this before travel exists is cheap. After players have visited systems, a change moves
  planets they know.

## Design

### Scope

In:
- the system key (server seed and id), its content seed, and its name
- one generator path for every system, with Home removed
- where a new game starts: a start point any rule can fill in, and the first rule
- the system's id and the player's start planet in the save data
- listing systems in the survey tool, and the system's name on the F3 line

Out (later changesets):
- teams, and starting in a system a team knows
- the galaxy map, where systems sit in the galaxy, and the jump drive
- where a ship arrives in a system
- a session that holds or saves more than one system, or more than one player
- different stars, or systems that differ by danger or resources

### The key

`SystemKey(int ServerSeed, ushort Id)` names a system. The server seed is the random seed a new
game already has.

- **65,536 systems per server** (ids 0 to 65,535). At one minute in each, that is 45 days of play.
- **No id is special.**
- The save holds the id as a plain number, so a wider id later changes no save. Ids above 65,535
  would then take a third word, and every existing name would stay.

`SystemKey.ContentSeed` is the 32-bit seed that everything in the system is drawn from: a hash of
the server seed and the id. For one server seed the hash is one to one, so no two of a server's
systems share a content seed.

### The name

`SystemKey.Name` is two words, an adjective and a place ("Amber Reach", "Silent Harbor"), from two
lists of 256 words. That is exactly 65,536 names, one per id.

- **Shuffled, not hashed.** The server seed shuffles the ids (a four-round Feistel network on the
  id's two bytes), and the result's high and low bytes pick the adjective and the place. A shuffle
  never sends two ids to one name, so **names are unique on a server**. Picking words by a plain
  hash would repeat many of them.
- **It runs backwards.** `SystemKey.TryFind(serverSeed, name, out key)` gives the system for a name,
  ignoring case, so a player can type or share one.
- **The same id has another name on another server,** apart from rare chance matches.
- **A name is never an identity.** Saves and code hold the id. Replacing a word renames the 256
  systems that use it and changes nothing else. Words are replaced in place; the lists are never
  reordered or resized.
- **The words:** adjectives of color, light, temperature, age, and mood; nouns for places
  (Reach, Harbor, Hollow, Crossing). Each is 3 to 10 letters, plain ASCII, one word, and unique in
  its list. No word is a planet kind, a resource, or "Home", and none is a real person or place.

A trial of the shuffle and the hash over all 65,536 ids for seven server seeds found no repeated
name or content seed, and every name led back to its id. About 0.8% of neighboring ids share a word,
as chance would give.

### What a system holds

`SystemGenerator.Layout(key)` makes every system by the same rules:

- **The star** at the origin, as today.
- **1 to 6 planets,** of any kind with equal odds, with today's sizes, tilt, and looks. A system
  with no landable planet is valid.
- **Orbits from 1e8 to 3e10 m** from the star. Rolled planets start at 1e9 m today, and only Home
  sits at 1e8 m, where the star shows as a disc 1.7° across. Widening the range lets planets still
  sit that near. Each orbit is at least 45% farther out than the one before.
- **Names** are Roman numerals in orbit order, from "I", shown with the kind ("I, Temperate"). From
  outside the system a planet takes the system's name ("Amber Reach III"); the galaxy map will be
  the first place that does.
- **The default start planet** (`SystemLayout.DefaultStartPlanet`) is the innermost Temperate
  planet; with none, the innermost other landable planet a game can be won from, which today means
  Barren; with none of those, null. It is a fact of the system, the same whether or not anyone
  starts there.
- **Ice is not a default start.** An Ice world has no Crude Oil or Sulfur (no biome of its mix holds
  them), and the first launch needs both, so a player who began on one could never leave. The bots'
  pre-check for the launch goal passes on 48 of 48 Temperate worlds, 48 of 48 Barren, and 0 of 48
  Ice. `PlanetKinds.CanStart(kind)` holds this. The draft `winnable-ice` would fix Ice worlds, and
  can then lift the exception.
- **2 to 4 asteroid fields** (today's total), "Field A" on. When there is a default start planet,
  Field A is its near field: 30 km ahead of the planet's launch point, as Home's is today, so a
  first flight still has somewhere to go within sight. Every other field is placed at random, clear
  of every other arrival sphere.
- **A patrol per field** of 1 to 3 ships. A near field's is a single ship, as Field A's is today.

### Starting a game

Choosing where a player starts and starting them there are separate steps, so a later rule changes
only the first.

**The choice** is a `StartPoint(SystemKey System, int Planet, GameStart Start)`: any system, any
landable planet in it, and whether the player begins on the planet or in space over it. It is plain
data and says nothing about how it was chosen.

**Starting there** is `Session.New(StartPoint)`, the only way a new game begins. It uses the point
as given. On the planet, the player has an HQ. In space, the ship is at the planet's launch point
with one Outpost Kit, as today. It never picks a system, and never assumes the planet is the one the
rule below would pick.

**The rule for now** is `StartRules.Default(serverSeed, player, start)`, for a player number counted
from 0. A single-player game is always player 0.

- The server seed shuffles the ids once more, by a different constant than the names use. Going
  through that order, only systems with a default start planet count, and player n gets the nth, on
  that planet.
- So each player number has a different start system, the pick looks random, and **one seed always
  gives the same start**, which keeps shared seeds and tests repeatable.
- By the odds, 76% of systems (some 49,900) have a default start planet, so most picks look at one
  or two layouts. About two starts in three are Temperate and one in three Barren.
- Players start in unrelated systems. How far apart that is waits for the galaxy map.

**A later rule** needs only another way to make a `StartPoint`. A player who joins a team before
first loading in could get a system the team knows, in space, over a planet the team chose. The one
place that calls `StartRules.Default` (`AppRoot.NewGame`) would call that instead; the session, the
saves, and the views stay as they are. Teams, and what a planet that already has someone's base
means for a newcomer, are not designed here.

For any start planet:

- **The planet's world** comes from `PlanetSeed(key, index)`, a hash for every planet. Every
  generated world already has the starter fields around its spawn, so Temperate and Barren planets
  both begin with Wood and Stone in reach. In a trial of 12 worlds each, the bots launched within 10
  hours on 3 Temperate and 3 Barren worlds, at a median of 9.3 and 9.2 hours; the rest ran out of
  time.
- **The planet's day** follows its size, as every other planet's does: 360 to 900 s where Home's
  was always 600 s. A longer day has longer nights, so Solar power needs more storage there.

### Where the player started

`Session.StartPlanet` (a planet index, from the `StartPoint`) takes the place of "Home is planet 0".
It belongs to the player, not the system, and may be any landable planet. These rules move to it
unchanged:

- The start planet always has room to land, with or without a free Landing Pad.
- A wreck with nowhere else to go waits at the start planet's launch point.
- The save's `Sim` holds the start planet's sim, and `Session.Planets` the others.

### What the player sees

- Every planet reads the same way: "I, Temperate" on its marker, "L: Land on I", "Altitude 12 km
  (I)", "I Station", "Towed to I." Nothing says "Home".
- F3 in space starts with the system's name, server seed, and id: `Amber Reach (3:41207)`.

### Random numbers

Everything a system holds is drawn from `SystemRandom`, a `System.Random` subclass over the
SplitMix64 stream the AI ships use (`AiRandom`). .NET does not promise that `System.Random` gives
the same numbers in a later version, and this stream is our own. Being a subclass, it works with the
existing code for looks, rocks, and patrols.

Each use (layout, each look, each field's rocks, each patrol) has a stream of its own, seeded by the
content seed in the high 32 bits and the use's constant in the low 32, so adding a draw to one
changes no other. The rules that kept Home's and Field A's old draws go.

### Saves

- **Existing saves stop loading.** Every system changes, so `SaveFormat.Version` goes from 3 to 4,
  and the game refuses older saves as it does today ("Saved by an older version"). The demo save is
  written again.
- **What "always the same" covers:** the same build always gives the same system for a key. Changing
  the generator's rules can change every system, and saves refer to rocks, stations, and cruise
  locks by index. Tests pin a hash of the layouts, and a change that breaks a pin on purpose also
  raises `SaveFormat.Version`.

## Code changes

New in `src/Telaelus.Sim/Space`:

- `SystemKey.cs`: `readonly record struct SystemKey(int ServerSeed, ushort Id)` with `ContentSeed`,
  `Name`, and `TryFind`.
- `IdShuffle.cs`: the shuffle and its reverse, with a constant per use.
- `SystemNames.cs`: the two word lists, and names from and back to ids.
- `StartSystems.cs`: `Pick(serverSeed, player)`, the shuffled order of systems players start in. It
  sits here, not in `StartRules`, so that a `StarSystem` can be made from a server seed alone (the
  bots' arena and the tests).
- `SystemRandom.cs`: the `Random` subclass. It overrides every integer, single, double, and byte
  draw, so none falls through to .NET's own numbers.

New in `src/Telaelus.Sim/Sessions`:

- `StartPoint.cs`: the `StartPoint` record, and the `GameStart` enum, moved from the presentation.
- `StartRules.cs`: `Default(serverSeed, player, start)`, over `StartSystems.Pick`.

Changed in the sim:

- `SystemGenerator`: `Layout`, `Rocks`, and `Patrol` take a `SystemKey`. The Home and Field A
  special cases go, with `PlanetCenter`, `PlanetDistance`, `LaunchPoint`, `FieldCenter`, and the
  unused `Rocks(int seed)`. `LaunchPointOver(planet)` stays, and `NearFieldCenter(planet)` joins it.
  `PlanetRadius` becomes `ReferenceRadius`, the 200 km that a 600 s day is scaled from.
- `SystemLayout` and `PlanetBody`: `DefaultStartPlanet` and `PlanetKinds.CanStart` are added,
  `PlanetBody.Home` goes, and `Label` gives every planet its kind.
- `StarSystem`: made from a `SystemKey`, with `Key` in place of `Seed`. `Home` goes.
  `NearestPlanet` falls back to planet 0 without a ship, and `PlaceShipAtLaunch` must be given its
  planet.
- `Patrol`: an AI ship's own seed comes from the content seed.
- `Session`:
  - `New(StartPoint)` replaces `NewOnPlanet` and `NewInSpace`, and makes the start planet's sim with
    `PlanetSeed` and `PlanetDefOf`. It throws for a planet that is not in the system or cannot be
    landed on.
  - `StartPlanet` and `StartSim` replace `Home` and every test for index 0, in `SessionFuel` too.
  - `Session(Simulation)`, for a sim made elsewhere (test maps, scenarios, the demo town), puts that
    sim at the default rule's start for its world's seed, and keeps the sim's own world.
- `SpaceSaveData` holds `ServerSeed` and `SystemId` in place of `Seed`. `SessionSaveData` gains
  `StartPlanet`. The save header's `Seed` is the server seed. Fallbacks for fields absent from
  saves older than version 4 go where this change touches them.

Changed elsewhere:

- `AppRoot.NewGame` makes the `StartPoint`, and `GameRoot` takes it in place of a seed and
  `StartInSpace`.
- `SpaceView` (a planet node's own seed), `GameRoot` (the F3 line, the save header), and `FlightHud`
  (the landing and altitude lines).
- `CommandExecutor.MoveShip`: with no planet named, the start planet. The `newGame` scenario command
  and the command line keep `seed`, now the server seed.
- `Telaelus.Survey`: `--seed <n> --systems [--ids 0-19]` prints one line per system: its id, name,
  planets by kind (the default start planet marked), and field count. `--seed <n> --system <id or
  name>` prints one system in full, with each landable planet's world seed.
- The survey's other modes and the bots keep `--seed` as a planet's world seed. It no longer equals
  the seed of the game that planet is in; `--system` and F3 on the planet both show it.
- Tests and scenarios that name Home, or rely on what a certain seed holds, move to the new names
  and to seeds picked again. 16 scenarios and the scenario schema name Home or Field A, and 70
  scenarios start a new game, whose ground changes with its planet's seed. This is likely the
  largest part of the work.
- `AppRoot.ScenarioSeed` goes from 1 to 10551, a server seed whose start system has what the
  scenarios need: a Temperate planet I, a gas giant II, a Barren III, and clear flight paths.
- The bots' test saves (`Fixtures/*.save`) are restamped as version 4. Nothing else in them changes.
- The arena tests run 40 fights each, since other fields change every seeded fight and the smaller
  samples failed by chance. A 200-fight arena before and after showed the AI unchanged: wins 47.5%
  to 52.5% against 48% to 52% in 1v1, and stalemates 2.0% against 2.5% in 2v2.

## Blueprint updates

- `space.md`: the system key, content seed, and names; one set of generation rules; the start planet
  and near field; `StartPoint` and the default rule; `Session.StartPlanet`; the random streams and
  the pin rule in place of "Draws stay stable"; Home removed throughout.
- `saving.md`: the server seed, system id, and start planet in the save, and the pin rule.
- `world-generation.md`: `PlanetDefs.Starter` as every Temperate planet's, and the survey tool's
  system listing.
- `presentation.md`, `testing.md`, `bots.md`: starts, scenario commands, and test lists without
  Home, and what `--seed` means in each tool.
- `CLAUDE.md`: the survey tool's new command.
- `docs/game-plan.md`: the two places that say the starter system always has Home, and a line that
  players may start in different systems.

## Verification

Unit tests (`src/Telaelus.Sim.Tests`):

- **Names:** for several server seeds, negative ones included, all 65,536 names are distinct and
  each leads back to its id. A few keys have their literal names pinned. An unknown name finds
  nothing. The word lists meet the rules above.
- **Content seeds:** distinct over all ids for one server seed.
- **Systems:** over many keys, 1 to 6 planets and 2 to 4 fields, names from "I", orbits in order and
  spaced as above, every kind seen, some systems with no landable planet, and no arrival spheres
  overlapping but a near field's inside its planet's. The default start planet is the innermost
  Temperate one, else the innermost Barren one, else none (a system whose only landable planets are
  Ice included), with Field A at its near place, above the surface. A hash of layouts, rocks, looks,
  and patrols is pinned in place of today's pins.
- **Starts:** the first 1,000 players on a server get 1,000 different systems, each with a
  default start planet; a seed gives the same start every time, and a few are pinned.
- **`SystemRandom`:** its first draws of each kind are pinned as literals.
- **Sessions:** a new game is on its system's default start planet with its base and starter fields.
  With a start point the default rule would not give (an Ice planet, not planet 0, in a system with
  a Temperate one), starting on it and in space over it, landing with no free pad, a tow with
  nowhere else to go, and a save and load all still work. A version 3 save is refused.
- **Winnable starts:** in `Telaelus.Bots.Tests`, the launch pre-check passes on a few worlds of
  every kind `CanStart` allows.
- **Cruise:** the test that keeps every clear trip under 5 minutes passes with the wider orbits.

Then:

- `dotnet test src/Telaelus.Integration.Tests` and `dotnet test src/Telaelus.Bots.Tests` pass.
- The demo save is written again and loads.
- Read 100 names for two server seeds from the survey tool, and replace words that read badly.
- Play the first launch on three seeds, windowed: the near field in sight, the star's size, and the
  planet's name in every HUD line.

## Settled at review

- **Finding your own base.** "Home" on the HUD also told the player which planet their base is on.
  With it gone, nothing on a marker does. That is accepted for now; a base mark on the markers is
  parked in `future/base-marks.md`.
- **The style of the names.** The word lists were written during implementation. The survey tool's
  `--systems` prints them for review, since the rules above fix everything except taste.
