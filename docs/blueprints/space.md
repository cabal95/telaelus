# Space Blueprint

## Overview

Space is the game's second context: a solar system the player flies through in a ship. A launch from
the planet puts the ship in the system the player started in, one of a server's 65,536, each
generated from the server seed and its id: a star, one to six planets, and asteroid fields. The
player flies the ship in 3D from a cockpit, crosses the system with the cruise drive, and lands on
any landable planet: back where they started, or on a new world, which the ship scouts until an
Outpost Kit from its hold founds a base there (an HQ and a Landing Pad, placed where the player
chooses). A planet's Cargo Launcher can put a station in orbit over it, send it cargo, and the ship
can dock there. This blueprint covers which system it is and where a player starts, the session that
owns the planets and the system, the system's generator, sim, and physics, the ship, its flight
model and cruise drive, outposts, stations and docking, space saves, and the space views.

## Current state

### The session (`Telaelus.Sim.Sessions`)

- **`Session`** (`src/Telaelus.Sim/Sessions/Session.cs`) owns a planet `Simulation` per planet the
  player has landed on (`Planets`, by the planet's index in the system: the start planet always;
  any other from its first landing), the `StarSystem` (`System`), and `Location` (`Planet` or
  `Space`). `Current` is the index of the planet the player is on, or was last on while in space;
  `Planet` is its sim. It is disposable: disposing it destroys the system's physics world.
- **`StartPlanet`** is the index of the planet the player started on, and `StartSim` its sim. It
  belongs to the player, not the system, and may be any landable planet. It always has room to land,
  and a wreck with nowhere else to go waits over it.
- **Made by:**
  - `Session.New(StartPoint)`: a new game at a start point (below), used as given. It throws for a
    planet the system does not have or that cannot be landed on.
    - **On the planet:** a new generated world with the HQ.
    - **In space:** the same world (seed, spawn, and terrain) with no base: it is made for scouting
      (`WorldSettings.Scouting`, no HQ), as any planet not yet settled. The ship is at the planet's
      launch point with `Location` `Space` and one Outpost Kit in the hold (below), to settle that
      planet or another; settling another first leaves the start planet unclaimed until a kit is
      carried back. No launch is counted: `ShipsLaunched` stays 0 and no `ShipLaunched` is raised.
      The start planet counts as left at tick 0, so the first landing there catches up on the whole
      flight. This is New Game's "In space" (presentation.md).
  - `new Session(Simulation)`: a session over a planet sim made elsewhere (a test map, the demo
    town), which stands in for the planet the default rule starts on with its world's seed as the
    server seed.
  - `Session.FromSave(SaveData, SessionSaveData?)`: a loaded game (the start planet's sim from the
    save's own section, every other planet's from the session's). An absent session section, or one
    in space with no ship, loads on the planet.
- **Where a player starts** is chosen apart from starting them there. A `StartPoint` (`System`, a
  `SystemKey`; `Planet`, any landable planet's index; `Start`, a `GameStart`, `Planet` or `Space`)
  is plain data that says nothing about how it was chosen. `StartRules.Default(serverSeed, player,
  start)` is the only rule so far: player n (from 0; a single-player game is player 0) gets a system
  of their own (`StartSystems`, below), on its default start planet. One seed always gives the same
  start. `AppRoot.NewGame` is the one place that calls it; another rule (a player joining a team in
  a system it knows) is another way to make a `StartPoint`, and changes nothing else.
- **`Step(dt)`** steps the context the player is in and nothing else, and counts the tick in
  `Ticks`, the game's own time (`TicksPerSecond` 30, `TickSeconds`). Everything else stands still
  (game-plan.md, "Unvisited planets pause"): no planet's time of day, buildings, or trucks move
  while the player flies or stands on another planet, and the system does not move while the
  player is on a planet. While a catch-up is owed, `Step` does nothing.
- **Away time.** The session keeps the tick each planet was left at, for every planet the player
  is not standing on. `PlanetLeftAt` is `Planet`'s (null while on it) and `AwayTicks` is `Ticks`
  less that. `AdvanceClock(seconds)` (debug, scenarios; in space only) adds to `Ticks` without
  stepping anything, so away time grows while nothing in space moves.
- **Research is per planet.** Each planet's sim keeps its own research (research.md): a new
  outpost starts with nothing researched, and a project completed on one planet unlocks nothing
  on another.
- **Commands:**
  - `CanLaunch` and `TryLaunch()` (no catch-up owed): while scouting (below), the ship leaves for
    nothing (no launch counted, no pad or Shipyard remembered, no fuel burned); else from the
    Landing Pad the ship stands on, if it stands on one (`Simulation.TryLaunchFromPad`), burning 10
    of the tank's Fuel (`PadLaunchFuel`; refused under 10, `CannotLaunchFromPad` "Needs 10 Fuel"),
    else from the planet's Shipyard (`TryLaunchShip`, buildings.md, "Ship launch", which takes the
    next launch's cost), which fills the tank (below, "Fuel and hull"). The session
    remembers where it launched from (`LaunchPlanet`, and `LaunchShipyard` or `LaunchPad`), puts
    the Scout at the launch point over the planet the player was on, records the tick it left
    that planet, and sets `Location` to `Space`.
  - `LandingPlanet`: the planet whose landing zone the ship is in (below). `CannotLand`: why the
    player cannot land there, or null: a planet with a base needs a free Landing Pad ("No free
    landing pad on III"); the start planet always has room, and so does a planet with no base (never
    landed on, or scouted).
  - `CanLand` and `TryLand()`: need the ship in a landing zone, room there, and no catch-up owed.
    Landing removes the ship from the system, sets `Location` to `Planet` and `Current` to that
    planet.
    - **A planet never landed on** is generated for scouting (its world from `PlanetSeed(key,
      index)` and `PlanetDefOf(planet)`, below, with `WorldSettings.Scouting`: no HQ), and the
      player scouts it from over its spawn (below). Nothing is owed; the landing finishes at once.
    - **A planet visited before** (with a base, or scouted) owes its own time away, up to the cap
      (`CatchUpTicks`); with nothing owed the landing finishes at once.
  - `CatchUp(progress)`: steps the planet for the ticks owed, with no player input, collecting its
    events and the stock before and after, then finishes the landing. It runs on any one thread,
    and nothing else may touch the planet meanwhile. The optional progress callback hears 0 to 1.
    It returns an `AwayReport`, or null when nothing was owed.
  - **Finishing a landing** on a planet being scouted brings the ship down over the spawn again
    (`ArriveScouting`: every landing there comes down at the spawn, which holds up with several
    players). On any other planet it puts the ship down: at the Shipyard it launched from, when it
    launched from one on this planet (the planet's `LandShip`, player.md); else on a free Landing
    Pad, the one it launched from if that is on this planet and free, else the one nearest the HQ
    (`LandShipOnPad`); else (the start planet with no free pad) beside the HQ, ready to relaunch
    from a Shipyard for its fuel (`LandShip(null)`). It clears the planet's away tick.
  - Each raises `Happened` (`SessionEvent.Launched` or `Landed`), which the presentation follows. A
    landing with a catch-up raises `Landed` from `CatchUp`, on its thread.
- **The catch-up cap** (`CatchUpCap`) is 1800 s of game time (3 x
  `Simulation.DayLength`), 54,000 ticks, on every planet. Time away past it is lost, so a planet
  left for a long time does not drain its fields or fill every store. Three days on the largest
  base of a bot batch (89 buildings, 10 trucks) took 1.3 s on the development laptop (arm64,
  Release), most of it the walk regions rebuilt once after loading that save; a 40-building base
  took 0.15 s.
- **`AwayReport`** (`AwayReport.cs`): `AwayTicks` and `CaughtUpTicks` (they differ when the cap cut
  the catch-up short), `StockBefore` and `StockAfter`, the planet's `Events` during the catch-up,
  and `StockChanges`: each resource that changed by a whole unit or more, rises first, each group
  largest first.
- **A planet's world.** `PlanetSeed(key, index)` is a hash of the system's content seed and the
  planet's index. `PlanetDefOf(planet)` is the planet's kind's biome mix (Temperate's, Barren's, or
  Ice's; world-generation.md) with a day as long as its size gives: `DaySeconds(radius)` is 600 s
  scaled by the radius over 200 km (`SystemGenerator.ReferenceRadius`), so the landable planets'
  days run from 360 s (120 km) to 900 s (300 km). The start planet's world is made the same way.
- **Scouting** (`Simulation.Scouting`, in `SimulationScouting.cs`; `Session.Scouting` while the
  player is on such a planet with no catch-up owed): a planet landed on with no base yet. The
  player is the ship, hovering over the ground:
  - it flies straight where it is sent (`WalkTo`, player.md), over any terrain (water, lava,
    mountains, fields, river channels) and into the fog, at `ScoutSpeed` (12 units a second,
    twice walking, with no terrain or road speeds), stopping at the edge of a bounded map;
  - it sees `ScoutSightFactor` (1.5) times as far as the player on foot (`Sight`, 36 units), so
    the fog clears around it as it flies;
  - nothing is built (`TryPlaceBuilding` refuses), harvested, or collected (no interaction
    target), and there is nothing to research;
  - leaving (L, `TryLaunch` above) keeps everything explored: the planet's sim is kept and saved
    like any visited planet's, and its time catches up on the next landing (only its time of
    day moves).
- **The Outpost Kit** (`ResourceType.OutpostKit`, resources.md) is made at the Assembly Plant once
  the Outpost Kits project is complete on that planet (research.md) and carried in the hold like
  any Cargo resource (20 Cargo a kit). While scouting with one aboard (`HasOutpostKit`), the
  player deploys it (`Session.DeployOutpostKit(x, z, facing)`, `CanDeployOutpostKit`), which
  takes one from the hold and calls the planet's `DeployOutpostKit`:
  - the HQ stands at the anchor and a Landing Pad beside it, both built at once: the pad
    `KitPadGap` (3) cells off one side of the HQ, centered on it (`KitPadAnchor`; facing South
    it is east of the HQ, and the pair turns together). Both footprints must pass `CanPlace`
    (explored, buildable, clear). The pad's place is fixed; moving buildings comes later.
  - the kit's starting stock (`KitStock`, paid for in its recipe) goes into storage: 50 Wood and
    50 Stone (half the HQ's base storage of each) and 35 Iron;
  - the ship lands on the pad (`LandShipOnPad`) with the player beside it, scouting ends, and the
    planet is an outpost (`IsOutpost`); `OutpostFounded` is raised (the HQ's id). The session
    remembers the pad as where the ship stands.
  - `KitSpotNear(point, facing)` finds the HQ anchor nearest a point where a kit fits (rings out
    from the HQ centered on it), for tests, scenarios, and the debug `deployKit`.
- **Landing Pads** (buildings.md) hold one ship each: `ShipPad` (the pad the ship stands on here),
  `HasShipOn(pad)`, and `FreePad(preferred)` (a built pad with no ship: the one named if it still
  is one, else the nearest the HQ). While the ship stands on a pad, a Shipyard on that planet does
  not launch (`CanLaunchShip` is false): the ship launches from its pad. No building can be removed
  by the player yet, so a pad is never taken from under the ship.
- **Stations.** Each planet's sim is linked to its station in orbit through a `StationLink` (an
  `IStationLink`, buildings.md, "Cargo Launcher"), set as the session takes the sim: the start
  planet's at the start, another planet's at its first landing, every one on load. It answers
  whether the planet has a station (`System.StationOf(index)`) and its free room, deploys one
  (`System.AddStation(body)`) on a core launch, and adds a payload to its storage. A launch during a
  catch-up goes through the same link on the catch-up's thread, while the system stands still.
- **The seam.** `Sessions` is the only namespace that names both `Planets` and `Space`. `Planets`
  never names `Space` or `Sessions`, `Space` never names `Planets` or `Sessions`, and `Sessions`
  is exempt from "shared code never names planets" like `Saves` (simulation.md, testing.md).
- **One player, one ship.** The session holds one player's location; multiplayer comes after
  phase 2. A pad holding one ship is how a planet will limit ships then.

### Which system (`SystemKey`)

- **`SystemKey(ServerSeed, Id)`** names a system: the server seed (a new game's random seed) and a
  16-bit id, so a server has 65,536 systems (`SystemKey.Count`). The pair always gives the same
  system and the same name. No id is special.
- **`ContentSeed`** is the 32-bit seed everything in the system is drawn from, a hash of the server
  seed and the id. For one server seed the hash is one to one, so no two of its systems share one.
- **`Name`** is two words, an adjective and a place ("Amber Reach"), from the two lists of 256 in
  `SystemNames`, one name per id. `IdShuffle` (a four-round Feistel network on the id's two bytes,
  keyed by the server seed) shuffles the id, and the result's bytes pick the words, so names are
  unique on a server and `SystemKey.TryFind(serverSeed, name, out key)` leads back from one,
  ignoring case. A name is for showing and typing; saves and code hold the id. A word is replaced in
  place, which renames the 256 systems that use it; the lists are never reordered or resized. Each
  word is 3 to 10 letters, in one list only, and never a resource, a planet kind, or "Home".
- **`StartSystems.Pick(serverSeed, player)`** is the system a player starts in by default: the ids
  shuffled by another constant, counting only systems with a default start planet (about three in
  four), and player n gets the nth.
- **Random numbers** come from `SystemRandom`, a `System.Random` over our own SplitMix64 stream
  (`AiRandom`), since .NET does not promise its own sequence between versions. Each use
  (`SystemStream`: the layout, each planet's look, each field's rocks, each field's patrol) has its
  own stream, so a draw added to one changes no other.
- **Always the same, for a build.** Saves name planets, fields, and rocks by index, so moving any of
  them breaks saves. Tests check 50 systems against a recorded sample and pin some literal names,
  content seeds, start systems, and draws; a change that breaks the sample on purpose also raises
  `SaveFormat.Version` (saving.md). Between processors and operating systems the last digits of a
  position or rotation may differ (.NET does not promise its sines and powers to the last bit), so
  the sample is compared within a tolerance.

### The system (`Telaelus.Sim.Space`)

- **`StarSystem`** (`StarSystem.cs`) is one solar system's sim. It owns one physics world, every
  body in it, and the ship while the ship is in space. `SystemGenerator.Layout(key)` makes its
  contents (a `SystemLayout`), every system by the same rules.
- **The star** sits at the origin (`StarPosition`). It has a radius (`StarRadius`, 1,500 km, the
  same for every system) that only sizes its drawing: nothing collides with it. The views light
  the scene from it. There is one kind of star.
- **Planets** (`PlanetBody`: index, name, kind, center, and radius), in orbit order, each a static
  sphere in the physics. They do not orbit.
  - **1 to 6** (`MinPlanets`, `MaxPlanets`), of any kind; a system with no landable planet is valid.
    Orbits spread between 1e8 and 3e10 m (`InnerOrbit`, `OuterOrbit`), even in the logarithm with
    jitter inside the middle 60% of each slot, so each is at least 45% farther out than the one
    before. Even the nearest is at a distance where double precision matters. Each sits at a random
    angle in the star's plane (XZ), tilted out of it by up to 5°. Named by Roman numeral in orbit
    order, from "I".
  - **The default start planet** (`SystemLayout.DefaultStartPlanet`) is the innermost Temperate
    planet, else the innermost other one a game can start on (`PlanetKinds.CanStart`: any landable
    one, Barren or Ice), else null. It is a fact of the system, whether or not anyone starts there.
    Of the systems with one, about 57% start on Temperate, 22% on Barren, and 21% on Ice, whose
    Crude Oil and Sulfur come from its Tar Pit (world-generation.md).
  - **Kinds** (`PlanetKind`, rolled with equal odds):

    | Kind | Landable | Radius | Seen from space |
    |---|---|---|---|
    | Temperate | yes | 120 to 300 km | oceans and continents, polar caps, patchy clouds, blue air |
    | Barren | yes | 120 to 300 km | dusty rock, craters and ridges, a faint haze |
    | Ice | yes | 120 to 300 km | ice sheets with cracks and frozen seas, thin clouds, pale cyan air |
    | Gas giant | no | 800 to 2,000 km | turbulent bands and storm ovals; rings on about two in five |
    | Molten | no | 100 to 250 km | dark crust with glowing lava, ash haze, orange air |

- **A planet's look** (`PlanetLook`, on each `PlanetBody`) is rolled by the generator from a
  stream of its own; it is not saved. It holds numbers the presentation turns into the
  planet: which of its kind's three base maps (`Variant`), the map's turn about the pole and the
  pole's lean (up to about 26°, toward any side), which of its kind's four palettes and a hue and
  lightness nudge within it, the kind's own level (Temperate's sea, from 45% to 75% of the
  surface; Ice's open frozen sea; Barren's craters; Molten's lava; a Gas giant's band contrast),
  for kinds with weather (Temperate, Ice, Molten) which of three cloud maps, its cover (Temperate
  30% to 55%, Ice 10% to 30%, Molten 15% to 30%) and its turn, and for a Gas giant its band count
  (6 to 14) and its rings (about two in five, from 1.3 to 1.7 radii out to 0.5 to 1.4 radii
  farther, in its equator). Two planets of one kind in a
  system share both map and palette about one time in twelve, and even then turn, lean, and
  shade apart.
- **Asteroid fields** (`AsteroidField`: index, name, center, orientation), each 300 rocks, each a
  convex hull (a jittered icosahedron) 4 to 80 m across, in a box 6 km long and 2 km by 2 km
  (`FieldSize`). Rocks under 20 m are dynamic (density 30) and drift when hit; the rest are
  static.
  - **2 to 4** (`MinFields`, `MaxFields`), "Field A" on, each at a random orbit radius in the
    planets' range and a random angle and orientation, placed only where its arrival sphere clears
    every other point's (100 tries).
  - **The near field** (`AsteroidField.Near`): in a system with a default start planet, Field A is
    30 km ahead of that planet's launch point instead (`FieldDistance`, `NearFieldCenter`; ahead is
    the ship's nose at launch, -Z), its box along the launch heading, so a first flight has
    somewhere to go within sight.
  - Every field's rocks are in the physics all the time: 1,200 rocks (about 730 dynamic) cost 0.2
    to 0.6 ms a tick.
- **Points of interest** (`PointOfInterest`: index, name, kind, center, arrival radius): the star,
  then every planet, then every field (the layout's), then every station in the order deployed
  (`PointKind.Station`, `StationOf` its planet), then every cargo pod (`PointKind.Pod`, below).
  `StarSystem.Points` is made again (`RebuildPoints`) when a station is deployed or a pod is left
  or recovered; stations come before pods, so a station's index never changes. A cruising
  ship drops out when it enters one's arrival sphere:
  - a planet's reaches 30 km above its surface (`PlanetArrivalAltitude`; above the landing zone)
  - a field's is 25 km about its center (`FieldArrivalRadius`), a station's 25 km
    (`Station.ArrivalRadius`), and a pod's 2 km (`PodArrivalRadius`)
  - the star's is 1e7 m (`StarArrivalRadius`)

  A near field's sphere lies inside its planet's; every other pair is apart. `Label` names a planet
  with its kind ("III, Ice").
- **A planet's launch point** (`LaunchPointOver(planet)`) is 20 km above its surface
  (`LaunchAltitude`), straight out from its center along +Y, outside the landing zone. The ship
  starts there level (`LaunchRotation`, the identity), at rest, throttle 0.
- **Altitude** is the height above the nearest planet's surface (`NearestPlanet`, `Altitude`).
  **The landing zone** is over every landable planet (Temperate, Barren, Ice; not a gas giant or
  a molten world): altitude 10 km or less over the nearest planet when it is landable
  (`LandingAltitude`), at any speed, not cruising (`LandingPlanet`, `InLandingZone`).
- **The surface is solid.** Box3D's continuous collision does not hold a fast ship against a
  planet-sized sphere, so after each physics step the sim keeps the hull above the nearest planet's
  surface itself (`KeepAboveSurface`): if any of the hull's eight corners is below it, the ship moves
  straight out until none is and loses its inward velocity. A ship flown into the planet stops on
  the surface; it does not bounce.
- **`Step(dt)`:** while docking, docked, or undocking (below), move the ship along its ease or
  hold it in the berth, step the physics, read the rocks back, and count the tick, with no flight
  model or cruise drive. Otherwise: take a cruise press (below); while cruising, move the ship by the drive instead
  of the flight model; otherwise apply the flight model's forces; step the physics world with 4
  sub-steps; read the ship back unless cruising (keep it above the surface, then clamp its speed
  to top speed); then read the dynamic rocks back. The ship's and rocks' previous poses are kept for the views'
  interpolation. `Ticks` counts the steps.
- **Debug setup:** `MoveShip(position, rotation, velocity)` puts the ship anywhere, keeping its
  throttle and turning the cruise drive off (the scenario commands `moveShip` and `aimShip`;
  testing.md). It makes a new `Ship`, so a held reference goes stale.

### Physics (`SpacePhysics`)

- **Box3D.LargeWorlds** (the double-precision build of Box3D) is the physics engine.
  `SpacePhysics` (`SpacePhysics.cs`) is the only file that names Box3D types; the rest of the sim
  holds bodies by int handle. Its surface:
  - create and destroy a world, under a process-wide lock (Box3D's world creation is not
    thread-safe), so several systems can exist at once
  - a static sphere (`AddStaticSphere`), a dynamic box (`AddDynamicBox`, optionally a bullet), and
    a static or dynamic convex hull (`AddHull`; -1 when the points make no hull); `Remove`
  - poses, velocities, angular velocities, mass, forces, and torques
  - one step (`Step(dt, subSteps)`) and the closest ray cast (`CastRay`, unused so far)
  - hit events: a dynamic box can report its hits (`hitEvents`, Box3D's `enableHitEvents`), and
    `HitsOn(body)` lists the step's hits on it, each the other body and the approach speed
- **The world** uses Box3D's defaults (no task system, so it steps on the calling thread) with
  `maximumLinearSpeed` raised to 2000 m/s, and no gravity. Bodies never sleep.
- **Positions are `SpacePos`** (three doubles, `SpacePos.cs`); the difference of two is a
  `Vector3`. Box3D holds double positions, so the sim has no floating origin; a body 1e8 m out
  drifts with no visible error.
- **The ship is a bullet body** (continuous collision): at top speed it moves almost 17 m a tick,
  more than its length, and would otherwise pass through small rocks.

### The ship and the flight model

- **`Ship`** (`Ship.cs`) holds its pose (`Position`, `Rotation`, and the previous tick's),
  `Velocity`, `Spin` (angular velocity), and `Throttle`; `ForwardSpeed` is the velocity along its
  nose (`Forward`, -Z).
- **`ShipDef`** holds a type's numbers. The player flies the Scout (`ShipDef.Scout`); AI ships
  fly the Patrol (AI ships, below):

  | Number | Scout |
  |---|---|
  | Top speed (`TopSpeed`) | 250 m/s |
  | Time to top speed from rest (`TopSpeedSeconds`) | 8 1/3 s |
  | Forward acceleration (`ForwardAccel`, the top speed over that time) | 30 m/s² |
  | Hold (`HoldCapacity`) | 25 Cargo |
  | Side and vertical acceleration (`SideAccel`) | 36 m/s² |
  | Strafe speed (`StrafeSpeed`) | 50 m/s |
  | Turn rate, pitch and yaw (`TurnRate`) | 1.6 rad/s |
  | Roll rate (`RollRate`) | 2.4 rad/s |
  | Angular acceleration (`AngularAccel`) | 6 rad/s² |
  | Hull (`HalfExtents`) | a 16 x 4.5 x 16 m box (wingtip to wingtip, and nose to tail), density 80 |
  | Pilot's eye (`EyePoint`) | (0, 0.9, -4) from the hull's center |

  Ships are sized to fight (Ship Scale): about as long as they are wide, so the wingspan makes a
  target, and slow enough to follow. The hull box is the hit area and the physics body, so a bolt
  between a swept wing and the nose still hits. Its mass grows with the box; thrust is set as
  acceleration, so a heavier ship flies the same.

  A type states its top speed and its own time to reach it (a hauler slow, a fighter quick); its
  forward acceleration has no number of its own. The top speed also sets the cruise drive's speed
  (below). `ShipDef.With(upgrades)` is a type with upgrades fitted (Upgrades, below); the ship
  flies its session's (`Session.ShipDef`), and `StarSystem.Refit(def)` changes it in space at
  once.
  | Throttle sweep (`ThrottleSweepSeconds`) | 2 s over the whole range |

- **`ShipIntent`** is set each tick by the presentation, like `PlayerIntent`: `ThrottleChange`
  (-1 to 1, held), `Strafe` (x and y, -1 to 1; the AI pilots' only, since the player has no
  strafe keys), and `Turn` (pitch, yaw, roll, -1 to 1).
- **Flight assist is always on:**
  - **The throttle** is a target forward speed from 0 to top speed. Held throttle up or down moves
    it over the whole range in 2 s and stops at 0 and at the top; it stays where it was left. A
    match speed (`MatchSpeed`, the F key) moves it toward that speed at the same rate while no
    throttle change is held.
  - **Turns carry the motion.** Each tick the ship's velocity turns by however much the ship
    turned the tick before, so a turn keeps the speed and the path follows the nose. (Without it
    the old motion carries on: the side thrust cannot redirect it as fast as the ship turns, and
    a 45° turn at 250 m/s took the forward speed below zero.)
  - Each tick the ship then asks for a velocity in its own frame: the strafe times the strafe speed
    sideways and vertically, and the throttle along its nose. It thrusts toward that velocity on
    each axis, up to its acceleration on that axis. Released, strafing asks for zero, so the ship
    settles to flying straight along its nose, and velocity off the nose (after a bump) is braked
    the same way.
  - **Turning** asks for a turn rate on each axis (the turn times the turn or roll rate). Pitch and
    yaw are clamped together to a length of 1, and so is their change (to the angular
    acceleration), so a diagonal turn is no faster than a straight one. The ship torques toward
    it, the change capped by the angular acceleration and scaled by the hull's inertia. Released,
    it asks for zero, so turning stops.
- **Fuel and hull** limit the flight model (below): thrust burns fuel, and an empty tank leaves a
  tenth of it. Only the player's ship burns fuel.
- **`Fly(ship, intent, dt)`** flies any ship, the player's or an AI's, by the rules above.

### Fuel and hull (`StarSystemCondition.cs`, `SessionFuel.cs`)

- **One fuel gauge.** Fuel aboard is plain Fuel; 1 Fuel is made from 1 Rocket Fuel and 0.4 Liquid
  Oxygen (`Session.OxygenPerFuel`). The Scout's tank holds 300 (`ShipDef.FuelCapacity`) and its
  hull 100 points (`ShipDef.Hull`). The system keeps both (`StarSystem.Fuel`, `Hull`, starting
  full), so they last through landings, docking, and handoffs; `SetCondition(fuel, hull)` sets
  either, clamped to the ship's limits.
- **Burning:**
  - Thrust costs 1 Fuel per 125 m/s of velocity added or braked (`SpeedPerFuel`): each tick burns
    the thrust's acceleration times the tick over 125 (`BurnThrust`), so rest to top speed costs 2.
    Turning burns none.
  - Cruising burns 0.15 Fuel a second (`CruiseFuelPerSecond`); the charge burns none. Running dry
    while cruising drops the ship out.
  - An empty tank (`TankEmpty`) leaves 10% thrust (`EmptyThrust`): the throttle is held to a
    tenth of the top speed (`ThrottleLimit`) and every acceleration is a tenth; the cruise drive
    will not charge (the HUD reads "No fuel to cruise"). Turning works as ever.
- **Damage.** After each physics step the ship's hits are read (`ApplyHits`). A hit costs
  (approach speed - 10) x 0.04 x its share (`Damage`, `HarmlessSpeed`, `DamagePerSpeed`), so
  anything under 10 m/s is free and a 60 m/s hit on a station costs 2. The share is 1 for a
  static body (a station, a rock of 20 m and over) and the rock's mass over the rock's and the
  ship's for a dynamic rock. Planets cost nothing (the ship is held above them, not hit).
  `LastDamage` and `LastDamageTick` are the latest hit's, for the presentation.
- **Refuelling and repairs** are the player's, never automatic, wherever the ship can trade
  goods (`AtShipService`: on the planet where it stands, `HoldOnPlanet`, or docked), from that
  planet's storage or the station's:
  - `Refuel()` fills as far as there is room, Rocket Fuel, and Liquid Oxygen, in whole Fuel
    (`RefuelAmount`); the oxygen is rounded up to whole units (`OxygenFor`). It returns the Fuel
    added.
  - `Repair()` takes 1 Hull Plate for up to 25 hull (`HullPerPlate`, `RepairAmount`), one plate a
    press, even for a scratch; `CanRepair` needs a plate and missing hull.
- **A wreck.** A hit that takes the hull to 0 wrecks the ship (`Wrecked`). On its next step the
  session tows it (`TowWreck`):
  - the hold goes into a cargo pod where it was wrecked (none for an empty hold);
  - the ship keeps at least 30 Fuel (`WreckFuel`), its hull is set to 10 (`WreckHull`), and its
    upgrades are kept;
  - it goes to the nearest of the stations and the planets that take it (`TakesTow`: the start
    planet, or a planet with a base and a free Landing Pad or a Shipyard; never one being scouted),
    by distance from the wreck. At a station it is docked at once (`TowTo`); on a planet it lands as
    a landing does, catching up what it owes; with neither, it waits at rest at the start planet's
    launch point;
  - `WreckNotice` holds "Scout wrecked: towed to I Station." with, when a pod was left, "Its
    cargo floats where it was wrecked (Lost cargo).", and `SessionEvent.Wrecked` is raised.
- **Cargo pods** (`CargoPod`, `StarSystemPods.cs`): a name ("Lost cargo", then "Lost cargo 2" and
  on; a destroyed ship's are "Salvage", "Salvage 2", `NextPodName(prefix)`), a position, its goods,
  its `Fuel` (0 for lost cargo), and when it expires (`ExpiresAt`, system seconds; none for lost
  cargo, which never expires). Each is a point of interest with a 2 km arrival sphere and no
  physics body. `RecoverablePod` is the pod within 50 m (`RecoverRange`) while the ship is
  undocked, not cruising, and under the docking speed; `TryRecover(hold)` moves what the hold has
  room for, in whole units, and the pod's Fuel into the tank as far as it has room, returns what
  moved (`PodRecovery`: goods and Fuel), and removes an emptied pod. `ExpirePods` (each step, and
  while docking) removes a pod past its time, whatever is left in it.

### The cruise drive (`CruiseDrive`)

- **Engaging:** a press of C (`ShipIntent.Cruise`) starts a 3 s charge (`ChargeSeconds`) unless
  something blocks it (`CruiseBlocker`): within 10 km of any planet's surface, or inside a field's
  arrival sphere. The ship flies as usual while charging; C again cancels. If something blocks it
  when the charge ends, the drive turns off.
- **The heading is fixed.** When the charge ends, the ship's nose is the heading. Cruising, the
  flight model is off: turns, strafes, and the throttle are ignored. The ship leaves the physics:
  its body is held still and the sim moves it each tick (`CruiseDrive.Step`), colliding with
  nothing. The arrival spheres the ship is inside when the charge ends are remembered (`Inside`)
  and do not stop it until it has left them.
- **Locking:** the point of interest nearest the nose within 3° (`LockAngle`), of those the ship
  is outside, is locked. The heading then follows it each tick, turning the ship with it, and the
  drive arrives at it. (A 1e10 m trip aimed only by eye would miss a planet by thousands of km.)
  With nothing within 3°, the heading never changes.
- **Speed:** the drive's numbers are stated for a ship of 250 m/s top speed (`ReferenceSpeed`, the
  stock Scout's), and a ship cruises at its top speed over 250 times them (`SpeedScale`,
  `SpeedFor`). Each tick, for the stock Scout: the distance to the nearest arrival sphere (of those
  the ship is outside) over 6 s (`SpeedSeconds`), at least 1,350 m/s and at most 2e9 m/s
  (`MinSpeed`, `MaxSpeed`); with Thrusters 2 (375 m/s), over 4 s, between 2,025 m/s and 3e9 m/s. The
  ship speeds up as it leaves everything behind and slows as it nears anything. A tick never moves
  the ship past the edge of a sphere. A trip takes 1.5 times as long for the stock Scout as with
  Thrusters 2: trips from the start planet stay under 5 minutes stock. Leaving a planet sideways
  from the launch point is slow at first (about 45 s near 1,350 m/s): the ship is inside the
  planet's sphere and close to a near field's.
- **Dropping out:**
  - C again, any time.
  - Entering any arrival sphere from outside, at its surface (a locked target or any other on the
    way; the ray-sphere entry is worked out in doubles).
  - A heading into a planet from inside its arrival sphere stops 1 km above its surface
    (`SurfaceClearance`), so a cruise never passes through a planet.
  - The ship returns to the physics at the throttle's speed along its nose, with no spin.
- **The approach pitch.** Nearing a locked planet, once it covers 12° of angular radius
  (`PitchFrom`), the nose pitches up off the heading toward the ship's top, with no roll, easing
  (smoothstep) to the planet's angular radius at the arrival sphere (`ApproachPitch`). The nose
  then lies on the planet's limb: the horizon runs across the middle of the view and the planet
  fills its lower half. The ship still travels along the heading. (The sim builds the rotation
  from quaternions, `LookRotation`; it uses no `Basis`.)
- **State** (`State`: Off, Charging, Cruising), `ChargeLeft`, `Heading`, `Locked`, `Speed`.
  Removing or moving the ship turns the drive off.
- **Fuel:** cruising burns 0.15 Fuel a second, and the drive will not engage on an empty tank
  (above, "Fuel and hull").

### Stations and docking (`Station`, `StarSystemStations.cs`)

- **One per planet,** any planet, kept by its planet's index, with or without a base on it
  (`AddStation(planet)` returns the one there is). Today only a Cargo Launcher's core launch
  deploys one (buildings.md). It is named for its planet ("I Station", "III Station").
- **Where:** 8 km along +X from its planet's launch point (`Station.Offset`, `CenterOver`), at the
  same height, so a ship launched there sees it off the right wing. It does not orbit or turn.
- **Its body:** a static sphere of 22 m (`BodyRadius`) in the physics, so the ship bumps the drum.
  The berth, at the end of the docking arm, is 63 m along -X from the center (`BerthOffset`), so a
  docked Scout's nose is 1.5 m short of the arm's collar; a
  docked ship rests there nose toward the drum (`BerthRotation`, facing +X). The approach point is
  200 m along -X (`ApproachOffset`).
- **Storage:** 100 Cargo (`Capacity`), one pool by hold weight (resources.md), kept in the order
  first delivered (`Storage`, `Used`, `Free`, `Amount`, `Add`, `Take`, `HasAll`). The docked
  ship's hold trades with it, and fitting an upgrade takes its bill from it (below).
- **Power:** the core's Solar Cells supply 50 (`PowerSupply`) and the core always draws 15
  (`CoreDraw`, `PowerDrawn`); nothing else draws it yet, and it has no day and night.
- **Docking** (`Dock`: `None`, `Docking`, `Docked`, `Undocking`; `DockedAt`):
  - `DockableStation`: the nearest station whose berth is within 300 m (`DockRange`) of the ship,
    while the ship is slower than 20 m/s (`DockSpeed`), the cruise drive is off, and it is not
    already docking.
  - `TryDock()` stops the ship (throttle 0, at rest) and eases it into the berth over 4 s
    (`DockSeconds`, smoothstep): along the arm through the approach point, or straight in when it
    starts nearer the berth than that, turning to the berth's rotation the whole way
    (`DockingPose`). Then it is `Docked`, held in the berth, with no input.
  - `TryUndock()` (docked only) eases it 100 m (`UndockDistance`) straight back out along the arm
    over 3 s (`UndockSeconds`, `UndockPoint`), then hands back the controls at rest, throttle 0.
  - Removing the ship (a landing) ends any docking.

### The hold (`CargoHold`, `SessionHold.cs`)

- **The ship's cargo hold:** amounts in the order first loaded (`Items`), up to `Capacity` Cargo
  by hold weight (`ResourceDefs.HoldWeight`, resources.md: a Cargo resource its Cargo weight, a
  Bulk, Fluid, or Secure resource 0.5; Water cannot go aboard), with `Used`, `Free`, `Amount`,
  `RoomFor` (whole units), `Add`, and `Take`. The Scout's holds 25 Cargo; Cargo Racks raise it. It
  weighs nothing in the flight model.
- **The session keeps it** (`Session.Hold`), so it goes wherever the ship goes: in space, standing
  on a planet, docked, and through every launch and landing.
- **Where goods move,** in whole units, each only what the other side has and has room for (the
  hold is never a way past a storage limit):
  - **On a planet** (`LoadHold`, `UnloadHold`), while the player is on the planet the ship stands
    on and no catch-up is owed (`HoldOnPlanet`). The planet's `ShipStandsAt` is where it stands:
    the Landing Pad it is on, else (a ship landed at a Shipyard or beside the HQ) the first built
    Shipyard, else the HQ. The planet moves the goods (`TakeFromStorage`, `PutInStorage`,
    `WholeStored`) and never names the hold.
  - **At a station** (`LoadFromStation`, `UnloadToStation`), while docked there
    (`DockedStation`).
  - `UnloadEverything` empties the hold into whichever is there, what fits, in the hold's order.
  - Nowhere else: not in flight, not at a pad the ship is not on, not from a planet the player is
    not on.

### Upgrades (`ShipUpgrades`, `ShipUpgrade`)

- **Fitted only while docked,** from the docked station's storage, at once and with nothing but
  the bill (`Session.CanFit`, `TryFit`): fitting takes the bill and raises the level by one. Levels
  go in order and are never removed. There is one ship, so the session keeps them
  (`Session.Upgrades`); the hold's capacity and the ship's numbers change at once (`Refit`).
- **Each upgrade's levels** (`ShipUpgrades.LevelsOf`; numbers are placeholders):

  | Upgrade | Level | Gives | Bill (from the station) |
  |---|---|---|---|
  | Cargo Racks | 1 | Hold 50 Cargo | 6 Aluminum Frame, 4 Steel Beam (30 Cargo) |
  | Cargo Racks | 2 | Hold 75 Cargo | 6 Aluminum Frame, 4 Composite Panel, 2 Machine Parts (28 Cargo) |
  | Thrusters | 1 | Top speed x 1.25 (312.5 m/s, 37.5 m/s²) | 2 Thruster Assembly, 4 Machine Parts (20 Cargo) |
  | Thrusters | 2 | Top speed x 1.5 (375 m/s, 45 m/s²) | 2 Thruster Assembly, 1 Fuel Tank, 2 Electric Motor (30 Cargo) |

  Thrusters keep the time to top speed, so the acceleration rises with the top speed, and they
  speed up the cruise drive too. Each bill fits one Cargo Launcher payload.

### AI ships (`Telaelus.Sim.Space.Ai`, `Patrol.cs`, `StarSystemPatrols.cs`)

Patrols of AI ships fly loops round the asteroid fields. An AI ship flies by the player's own
flight model; the AI only decides what intent to give it. It works in four layers, each talking
only to the one below:

| Layer | Its question | Code |
|---|---|---|
| Senses | What do I know? | `AiSenses`: the target, whether it is in sensor range, the grudge, and the fight situation (`Look`) |
| Brain | What should I do now? | the behavior tree (`BehaviorTree.cs`, `PatrolTree.cs`), which sets a goal |
| Pilot | How do I do it? | `AiPilot`: turns the goal into a `ShipIntent` each tick |
| Body | Move | `StarSystem.Fly`, the same as the player's |

#### Patrols and their ships

- **One patrol per asteroid field**, generated from the system's key (`SystemGenerator.Patrol`, a
  stream per field): 1 to 3 ships of `ShipDef.Patrol`, except a near field's, which is always one
  (the first patrol a player who starts there meets). `StarSystem.Patrols` lists them by field, then
  any spawned; `AiShips` lists every ship by id (patrol by patrol, leader first).
- **`PatrolRoute`**: a Catmull-Rom loop through 6 waypoints on an ellipse round the field, outside
  its rock box (the box's half size plus a 1500 m margin, each waypoint scaled 0.95 to 1.1 and up
  to 400 m above or below the field's plane), flown at 100 m/s (`PatrolSpeed`) in the field's
  frame (`Up`). The loop is sampled 8 times a leg into a polyline; `Phase` is where along it the
  leader was at time 0. `Station(slot, time)` is a ship's place on it: the leader at `(time x
  speed + phase) mod length`, wingmates 80 m to its left and right and 100 m behind it in the
  route's frame, with the route's velocity and a rotation along it, top to `Up`.
- **`AiShip`**: its id, patrol, slot (0 the leader), type, its `Ship` while awake (null on rails),
  its blackboard, its intent, how many times it was hit (`Collisions`), its `Hull` (the type's
  hull when new), and when a destroyed ship respawns (`RespawnAt`; `Destroyed` while set).
- **The Patrol ship** (`ShipDef.Patrol`): top speed 200 m/s in 8 s, side acceleration 30 m/s²,
  strafe 40 m/s, turn rate 1.4 rad/s, roll 2 rad/s, angular acceleration 5 rad/s², a 23 x 6 x
  23 m box of density 80 (its swept wing reaches the box's sides), hull 60, no hold and no fuel;
  its eye (riding along's reference) at (0, 1.2, -5.75). It is armed (`ShipDef.Armed`, as is the
  Scout): a forward laser (below). AI ships never cruise and burn no fuel.
- **The clock.** `StarSystem.Time` is the system's clock in seconds. The session sets it to its own
  ticks times the tick before each step, so it is the game's time and runs on while the player is
  on a planet; a system on its own (tests, the bench) counts it up. Rails, grudges, and fights
  read it.

#### Rails, waking, and sleeping

- **On rails** a patrol has no bodies and costs nothing: its ships are wherever `Station` says at
  the current time, so after away time it is simply further round its loop.
- **Waking:** while the player flies free (not cruising, not docking), a patrol on rails whose
  leader's place is within 20 km (`WakeRange`) of the ship wakes: each ship gets a body (a dynamic
  box with hit events) at its place, moving at the route's velocity, its brain in FollowRoute.
- **Sleeping:** an awake patrol with no grudge whose ships are all more than 30 km (`SleepRange`)
  from the player goes back on rails. It may jump a little; nobody is near enough to see.
- **Landing** (`RemoveShip`), **starting to dock**, and **loading docked** (`SetDocked`) put every
  patrol back on rails. `PlaceShip` and `MoveShip` (launching, loading, debug moves) do not.
- **Each step** (`StepPatrols`, before the physics): wake and sleep, then for each awake ship look
  and tick its tree every 3rd tick (`PatrolTree.TickTicks`, ten times a second, spread by `(tick +
  id) mod 3`), then its pilot every tick, then `Fly` with its intent. After the physics
  (`AfterPatrols`) each ship's body is read back and its hits counted.

#### Teams (`Team`) and the AI's settings (`AiSettings`)

- **Every ship has a team:** the player's is `Team.Player`, every patrol's `Team.Patrols`
  (`Patrol.Team`, `AiShip.Team`), and an arena makes new ones (`Team.Arena(n)`, "Arena 1" and on;
  bots.md, "AI arena"). `TeamOf(target)` is the team a target id names. Teams are not saved:
  spawned patrols are not.
- **A grudge may name any ship** (a target id: the player's, or an AI ship's id plus one). A bolt
  from a ship of the struck ship's own team is no attack, so patrols in play never start fights
  with each other, whatever their crossfire hits.
- **Hostility** (`SetHostile(a, b)`, `Hostile`; the arena's): each tree tick, before it looks, a
  ship whose team has enemies keeps its grudge on its target while that ship lives, else turns it
  on the nearest living enemy ship (a new fight, its first look free), and renews it
  (`KeepHostile`), so a fight lasts while there is an enemy. With no hostile teams nothing changes.
  Not saved.
- **`AiSettings`**: the numbers a ship fights by, each named for tools (`AiSettings.All`,
  `With(name, value)`): the aim error, fire cone, and aim time; the combat speed; the pursuit
  standoff and pass offset; the jink's strength and time; the commit time; the flee hull share;
  lead pursuit's nose angle; the most a goal turns the velocity; and the dogfight's numbers: the
  turn speed, the pull's length, the least range, the gun range, the break's length, the wingmates'
  separation, and the progress window and the nose angle it counts (`turnSpeed`, `pullSeconds`,
  `minRange`, `gunRange`, `breakSeconds`, `separation`, `stuckSeconds`, `stuckNose`); and the
  pilot's effort: the share of the turn rate it asks for, the hard break's length and cooldown,
  and the extension's length (`turnEffort`, `hardBreakSeconds`, `hardBreakCooldown`,
  `extendSeconds`). Two more exist for the arena's stand-in for a player (`AiSettings.Pursuer`):
  how late the target's velocity change is seen (`reaction`, 0) and whether aiming feeds the
  lead's turn forward (`feedForward`, 1).
- **Personality:** each ship flies its own numbers, `AiSettings.Default` (the constants named
  below) with the aim error, standoff, commit time, jink strength and time, break time, turn
  speed, progress window, least range, turn effort, and extension each moved by up to 15% either way
  (`WithPersonality`, `PersonalityBand`), drawn once from a stream of the ship's own seed
  (`PersonalityStream`, kept apart from the blackboard's random, so drawing it moves nothing
  else). So two pilots never fight tick for tick alike, and a seed always gives the same pilot.
  `AiShip.Settings` is not saved: it comes from the seed. The arena may change a setting on one
  team, and its `--plain` turns personality off (bots.md).

#### The senses: range and grudge

- **Sensor range** is 4 km (`AiSenses.SensorRange`). The target is the player's ship (or, for
  ships the arena sets up, another AI ship) only while it flies free: not cruising and not docking.
- **A grudge** (`Provoke(ai, attacker)`): a hit by the player's body above the harmless speed (10
  m/s), or any laser bolt from a ship outside its own patrol, gives the ship struck, and its
  wingmates within sensor range of it, a grudge against the shooter for 60 s from now
  (`GrudgeSeconds`). A new grudge makes its first look free (the situation can change at once).
  Every hit counts in `Collisions`; the player's hull damage from an AI body uses the mass share,
  as from a rock. A bump at docking speed is no attack.
- **Collision damage:** an AI ship's hits cost its hull as the Scout's do (`AfterPatrols`): the
  impact past the harmless speed times the other body's share of the two masses (the player's
  ship, another AI ship, or a dynamic rock; a static body counts whole), and planets nothing.
- **`Look`** (each tree tick) measures the fight geometry against the target and updates the
  situation (below).

#### The brain: a behavior tree

The tree library (`BehaviorTree.cs`) is generic, names no ship, and allocates nothing per tick.
Each node returns **Success**, **Failure**, or **Running**:

- a **Selector** (`?`) tries its children in order and stops at the first that does not fail;
- a **Sequence** (`->`) runs its children in order and stops at the first that does not succeed;
- a **Condition** checks the agent and succeeds or fails at once;
- an **Act** sets the pilot's goal and returns Running;
- decorators: **Invert** (`!`, named "!" and its child's name) and **Cooldown** (fails for a time
  after its child succeeds, the last time kept on the agent).

The tree is ticked from its root every tree tick, so a higher branch whose condition becomes true
takes over at once. Each tick counts its node visits and records the path of names it ran
(`Blackboard.Branch`): the root left off, and an action left off when it repeats its parent's
name. The patrol's tree (`PatrolTree.Tree`, "Patrol"):

```
? Patrol
|- -> Grudge
|    |- HasGrudge                      a grudge against the target, not yet run out
|    |- TargetInSensorRange            4 km
|    '- ? Respond
|         |- -> Flee
|         |    |- ? CantFight
|         |    |    |- ! Armed         no guns: nothing to fight with
|         |    |    '- HullLow         below 30% hull (`FleeHullShare`)
|         |    '- Flee                 full throttle away
|         '- ? Fight
|              |- -> Defend
|              |    |- Defensive       the target's nose is on me
|              |    '- Evade           break turns and straight extensions, a hard break under a gun
|              |- -> Turn
|              |    |- Turning         a turning fight I am not winning
|              |    '- BreakCircle     tighten, pull out of the plane, or pass head on
|              |- -> Attack
|              |    |- Offensive       I am behind the target
|              |    '- Pursue          lag pursuit to its tail
|              '- SetUp                neutral: pass, then turn onto its tail
|- -> Return
|    |- OffRoute                       more than 1 km from its place on the loop
|    '- Follow
'- FollowRoute                         station keeping on its place on the loop
```

The branches it reports: "Grudge/Respond/Flee", "Grudge/Respond/Fight/Defend/Evade",
"Grudge/Respond/Fight/Turn/BreakCircle", "Grudge/Respond/Fight/Attack/Pursue",
"Grudge/Respond/Fight/SetUp", "Return", and "FollowRoute". The Patrol is armed, so in play a grudge
means Fight until its hull is below 30%, then Flee; an unarmed ship (the sim tests' `Duel.Unarmed`)
always flees. A grudge that runs out, or a target out of range, ends the Grudge branch, and the ship
returns to its place. Each wingmate fights on its own; they share a grudge but no plan. The
**blackboard** (`Blackboard`, saved) holds the target (`NoTarget` -1, `PlayerTarget` 0, an AI ship's
id plus one), the grudge's end, the situation and when it began, the ship's own random (`AiRandom`,
SplitMix64 seeded from the system's content seed and the ship's id), the goal, the current jink and
its end, the kept break direction, and the branch; and for the dogfight the progress window (its
start, looks, and looks with the nose on, and whether the ship is stuck), the pull's end and side,
the current break (its start, its number, its direction, and the threat's nose as it began), the
last goal, the last nose (for snap shots), and the target's tracked velocity and acceleration and
the last aim (the lead's turn).

#### Who is behind whom: the fight geometry (`FightGeometry`)

Space has no up, so each test is an angle between two 3D directions, a cone, not a wedge:

- **Its nose on me:** the target's nose against the line from it to me.
- **My nose on it:** my nose against the line to the target.
- **Off its tail:** the line from the target to me against straight behind it.

| Situation | Entered when | Held while |
|---|---|---|
| **Defensive** | within 2 km, its nose within 30° of me, my nose past 60° off it | within 2.5 km, its nose within 45°, my nose past 45° |
| **Offensive** | my nose within 60° of it, within 90° of its tail | my nose within 80°, within 100° of its tail, and Defensive's entry not met |
| **Neutral** | anything else: head on, crossing, or far | |

Defensive is checked first, so a dive from above or a climb from below with its nose on me is as
defensive as a run from behind. A situation, once changed, holds at least 2 s (`CommitSeconds`)
before it may change again, so a ship near a boundary does not flip between branches.

**Turning** (`AiSenses.Look`): two ships in a shared circle (a lufbery) both read Offensive, and
neither gains, since a turn rate does not depend on speed. So while a ship is Offensive or
Neutral within 1.5 km (`TurningRange`) it judges its progress over a window of 4 s
(`stuckSeconds`): progress is its nose within 10° of the target (`stuckNose`) on at least a
quarter of its looks. A window with none makes it **Turning** (held as Offensive by the
geometry's thresholds); a second in a row starts a pull out of the plane (below), and the next
window begins after the pull. Leaving that range or that geometry clears it. Entering Turning
draws the pull's side (up or down out of the plane) from the ship's random.

#### The pilot (`AiPilot`)

Each tick the pilot turns the goal into a desired velocity, then into an intent. With no target
in reach the goal is Follow, whatever the tree last said. `StepPatrols` runs in two passes: every
awake ship looks, ticks its tree, and its pilot and gunner decide; then every ship fires and flies.
So no ship sees another already moved this tick (with one pass, the first side always moved first
and won far less than half its fights).

- **Follow** (station keeping): its place's velocity plus a closing speed toward the place that
  can still brake to a stop on it (`sqrt(2 x 0.6 x accel x distance)`, and at most 0.8 times the
  distance a second), within the top speed. Roll keeps the top toward the route's up.
- **Pursue** (Attack): station keeping on a point 400 m behind the target's tail at its velocity,
  so it aims behind the target while closing (lag pursuit) and does not overshoot. Armed, within 3
  km, and with the target within 60° of the nose (`LeadPursuitNose`), it flies the gunner's lead
  direction moved by its aim error instead (lead pursuit), at its station speed or the combat
  speed if faster, so it can shoot. Inside 250 m (`minRange`) it asks for no more speed than the
  target's, so it drifts back to where the target's crossing rate is within its turn rate.
- **BreakCircle** (Turning): head on (the target's nose within 60° of me) it flies the lead to
  shoot while farther than 500 m (`MergeDistance`), then passes as SetUp does. Otherwise, during a
  pull (3 s, `pullSeconds`) it climbs out of the circle's plane on its drawn side at the top speed,
  trading distance for angle; else it tightens: the lead (moved by its aim error) at the
  pursuit's speed while the nose is within 6° of it (`TightenNoseOn`), slowing toward the 45 m/s
  turn speed (`turnSpeed`) as the nose falls further off (a circle's radius is speed over turn
  rate, so the slower ship's nose comes round). Tightening is the one time a fight flies below the
  combat speed. Weapons stay free.
- **Evade** (Defend): break turns at the top speed across the threat's line of sight, each lasting
  2 s (`breakSeconds`) and followed by an extension of 2 s (`extendSeconds`, `Extending`): the
  velocity as the break ended held at the top speed, weaving by the jink at most 8°
  (`ExtendWeave`, saved as `ExtendHeading`). The break's swing carries the path about 12° on in
  the extension's first second, then it holds. The extension is the pursuer's window: the ship
  flies nearly straight and the nose settles on it. The first break goes the way square to the
  line nearest the current velocity (`FightGeometry.BreakDirection`; flying along the line, less
  than a fifth of the speed across it, a seeded direction square to it, turned away from any rock
  or planet ahead). Each next one reverses the last if the threat's nose has followed (is no
  farther off me than as the break began), so it overshoots; one whose nose did not follow is
  held, so the ship does not cross back over it. A break's direction weaves: turned round the
  line by the jink times 1.2 (`EvadeWeave`) and mixed with half the jink along the line. It
  jinks.
- **The hard break** (`HardBreak`), while evading: with the threat's nose within 10° of the ship
  (`HardBreakNose`) inside its gun range (1.2 km), the pilot turns at the full rate for up to
  1.5 s (`hardBreakSeconds`), then cannot break hard again for 4 s (`hardBreakCooldown`). A hard
  break during an extension starts a new break at once.
- **SetUp** (Neutral): while in front of the target, pass it 300 m to the side already held
  (square to its path, above and below included; seeded when dead ahead), so a ship slightly
  above passes above; once past, turn onto its tail as Pursue does.
- **Flee:** full throttle straight away from the threat, jinking while the threat's nose is within
  30° of it.
- **Jinks:** a seeded strafe of up to 0.3 on both axes (`JinkStrength`), changed every second.
- **Wingmates keep apart** (`KeepApart`): in a fight, wingmates of one patrol within 150 m
  (`separation`) push the desired velocity away from each other.
- **Arcs, never flips** (`Arc`): above the combat speed (75 m/s) the desired velocity is held
  within 60° of the current one, so a goal behind is reached by a turning circle, not by pointing
  the nose back and braking. In a fight the speed asked for is at least the combat speed (the turn
  speed while tightening).
- **Avoidance** (`Avoid`), under every goal: one ray, 2 s of travel along the desired path from
  just past the hull, that on hitting a rock or planet bends the path away from its center, harder
  the nearer it is. It also bends round another AI ship within 40 m of the path
  (`ShipClearance`); for the ship's own target it looks only 0.5 s ahead and 15 m wide, so it can
  still close and shoot but does not ram. A ship that bends its path, or whose current path (3 s
  of its velocity, `PathBlocked`) meets a rock or planet while the path it asks for is more than
  15° off it, turns at the full rate.
- **The pilot's effort** (`turnEffort`, 0.4): in a fight the pilot asks for at most this share of
  the ship's turn rate (a Patrol about 32°/s, not 80°/s), so a player behind can follow its turns.
  The ship is unchanged; only what the pilot asks for is limited. The full rate is kept for a hard
  break, for tightening a turning fight (Turning), and for turning off a path into a rock. Out of
  a fight (following its route, fleeing) it uses the full rate.
- **The controller** (`Control`): the nose turns toward the desired direction at the rate it can
  still stop from (the least of the rate allowed, `sqrt(accel x angle)`, and 3 times the angle),
  pitch and yaw together, so it settles without overshooting. Aiming (Pursue and tightening), the lead's
  own turn rate is fed forward (`AimRate`, the last aim crossed with this one over the tick) and
  the gain is 6, so the nose holds a moving lead within about 1° instead of trailing it. Roll holds the route's up while
  following and is steady in a fight. The throttle is driven through `ThrottleChange` toward the
  desired speed along the nose, less while the nose is far off. Strafe trims the rest, plus any
  jink.

#### Timing: what the AI costs (`AiStats`)

- **Node visits** are always counted: each tree tick's visits, deterministic, so the sim tests
  hold the patrol tree to a budget.
- **Time** is measured only while `AiStats.Timing` is on: a `Stopwatch` round each layer (senses,
  tree, pilot, the pilot's rays apart, and the gunner) of each awake ship. Nothing in the sim reads it, so
  turning it on changes nothing the sim does. `LastSecond` is the last 30 ticks' window
  (`AiWindow`: the ships awake and total, each layer's average and worst microseconds per tick,
  and each tree's ticks and node visits); `LastTickMicros` is the last tick's total; `Totals`
  sums since `ResetTotals`.
- The overlay, `--ai-timing`, the scenario report's `aiMsAvg`, and the `ai-bench` command
  (bots.md) read them. The working budget: 30 awake Patrol ships within 0.5 ms a sim tick in
  Release.

#### Setup for tests, the bench, and the arena

`SpawnPatrol(def, count, at, rotation, velocity, routeSpeed)` makes an awake patrol (field -1, not
saved) whose loop is a 1500 m circle through the spawn point along the leader's nose, flown at
`routeSpeed` (0 keeps its place at the spawn point). `MoveAiShip` puts an awake ship at a pose and
velocity. `WakeNearestPatrol` (the scenario's `wakePatrol`) wakes the patrol nearest the player.

#### Target practice (`TargetPractice`, debug)

A debug target for judging size, speed, and aim, not part of normal play.
`SpawnPracticeTarget(scale, distance, speedShare)` (the scenario's `targetPractice`) puts a
one-ship Patrol `distance` ahead of the player's ship on its heading, facing that way, at its
speed (null when the player is not in space). Its type (`TargetPractice.Def`) is a Patrol with
its hull box and its drawn model scaled by `scale` (`ShipDef.ModelScale`, 1 for every other ship)
and a 300 hull. `AiShip.Practice` marks it (not saved): `StepPatrols` skips its senses, tree, and
gunner and flies its box instead (`TargetPractice.Fly`): straight along its heading for
`LegSeconds` (10 s), then a 90° yaw round the up it was spawned with (`Leg` counts the legs),
and on round, at `SpeedShare` of its top speed, through `AiPilot.Control` and bent round rocks by
`AiPilot.Avoid`. It never fires, and a hit's grudge changes nothing. `SetPracticeSpeed(share)`
sets every practice target's share (the `/practice` chat command, chat.md). Destroyed, it goes as any spawned
ship does.

### Lasers and combat (`Laser`, `StarSystemLasers.cs`, `Ai/AiGunner.cs`)

- **The laser** (`Laser`), the Scout's and the Patrol's alike: bolts at 2,000 m/s relative to the
  ship (`BoltSpeed`; the shooter's velocity plus the bolt's aim times it), 4 a second
  (`ShotInterval` 0.25 s), alive 1.5 s (`BoltSeconds`, so a 3 km range), 3 hull a hit (`Damage`).
  It needs no ammunition, fuel, or power. `Fire` needs `Def.Armed` and keeps each shooter's next
  shot time.
- **Wingtip guns.** Bolts leave a gun on each wingtip in turn, left first (`Ship.NextGun`;
  `Bolt.Side` -1 or 1), so each side fires twice a second and the middle of the view stays clear.
  The right gun is at the type's `GunPoint` (the Scout's (7.4, -0.375, 2.7), the Patrol's (10.9,
  0, 6.4): a little in from the hull's side, level with the wing, 1 m (`MuzzleGap`) ahead of the
  tip's leading edge), the left its mirror (`Muzzle`). Each bolt is aimed to cross the line of
  the nose at the **convergence** distance (`Convergence`): the shooter's target's distance (the
  player's `GunTarget`, an AI ship's target), or 600 m with none (`DefaultConvergence`), never
  nearer than 50 m (`NearestConvergence`) or past the range. An AI ship's guns cross the line of
  its nose there. **The player's guns aim down the reticle's line** instead (`GunAim`): the
  intent carries the view's line of sight in the ship's frame (`ShipIntent.AimFrom`, `AimAlong`:
  the cockpit eye looking ahead, or the chase camera with its lag; none riding along), and each
  bolt crosses that line where it is the convergence distance ahead of the ship, so a shot with
  the reticle on the lead marker meets the target from either wing, in either view. A gun swings
  at most 10° from the nose (`Laser.GunSwing`); past that it holds the limit toward the reticle.
  With no aim line the player's guns cross the nose line like an AI ship's.
- **The player's target** (`GunTarget(focus)`): the AI ship the intent's `Focus` names (the one F
  matches, `ShipIntent.Focus`) while it is within laser range, else the awake AI ship nearest the
  nose within 30° of it (`TargetCone`) and within range; none otherwise. The guns converge on it
  and the HUD draws its lead.
- **The player fires** while `ShipIntent.Fire` is set (the left mouse button), flying free: not
  cruising, not docking (`FirePlayer`, each step before `Fly`).
- **Bolts** (`Bolt`: id, owner as a target id, position and the last one, velocity, expiry) have no
  physics body. Each step (`StepBolts`, after the physics) moves each bolt and finds the first
  thing on its segment: a ray cast (`CastRay`) for rocks and planets, which stop it, and for ships
  a sweep of the segment through each hull's box in that ship's moving frame (`Swept`, a slab
  test), so a crossing ship is not missed between ticks. A bolt never strikes its shooter. `Bolts`
  lists those in flight; landing on nothing, a bolt is gone at its expiry. Bolts are not saved.
- **A strike** (`Strike`): on the player's ship, 3 hull (`DamagePlayer`; it shakes the view and can
  wreck the Scout as a collision does); on an AI ship, a grudge (above) and 3 hull (`DamageAi`).
- **The gunner** (`AiGunner`, every tick after the pilot, timed as its own layer): weapons are free
  while the pilot's goal is Pursue, Evade, SetUp, or BreakCircle and the target is within 1.2 km
  (`gunRange`; past it the aim error alone misses a Patrol's hull, and the laser's own 3 km reach
  is the player's). It solves the intercept (`Intercept`: the least positive `t` with `|D + V t| =
  s t`, D the offset, V the target's velocity relative to the shooter, s the bolt speed), bends it
  by the target's tracked acceleration (half `a t²`, iterated once; `Track` smooths the change in
  the target's velocity each tick, reset on a new target), turns the lead direction by the aim
  error (up to 5°, `AimErrorDegrees`; the ships' size sets it: at 0.75° nearly every shot hit a
  23 m Patrol, and 5° keeps a fight's pace where it was before Ship Scale, drawn from the ship's blackboard random every 0.5 s,
  `AimErrorSeconds`; `Blackboard.AimError`, `AimUntil`; the pilot flies the same erroneous lead,
  so the error is in the bolts), and sets `Fire` when the nose passed within 3° of it
  (`FireConeDegrees`) since the last tick: a snap shot counts a nose that swept through the aim
  between two ticks (`SweepAngle`).
- **Destroyed** (`Destroy`): at 0 hull an AI ship's body is removed, its grudge forgiven, and it
  respawns 600 s of system time later (`RespawnSeconds`, `RespawnAt`). Its blackboard random rolls
  salvage in whole units: 0 to 4 Steel, 0 to 2 Circuit, 0 to 10 Fuel. Anything rolled goes into a
  "Salvage" pod where it broke apart, expiring 600 s later (`SalvageSeconds`); nothing rolled, no
  pod. `SetAiHull(ai, hull)` (debug) sets a ship's hull, 0 destroying it.
- **Respawn** (`Respawn`, first in `StepPatrols`): a ship past its `RespawnAt` is whole again; in an
  awake patrol it gets a body at its place on the loop, in a patrol on rails it simply rides its
  place. A patrol with every ship destroyed does not wake.
- **Effects** (`Effects`, `SpaceEffect`: a sequence number, a kind of Shot, Hit, or Destroyed, a
  position, the owner, the ship struck as a target id, and a destroyed ship's type name): the last
  256 (`EffectsKept`), for the presentation's flashes; nothing in the sim reads them, and they are
  not saved.

### Saves

- **`SaveFile.Session`** (`SessionSaveData`) holds `Location`, the planet the player started on (`StartPlanet`, whose sim is
  the save's own `Sim`), where the ship launched from (`LaunchPlanet`, `LaunchShipyard`,
  `LaunchPad`), the session's `Ticks`, the tick the player left the start planet (`PlanetLeftAt`,
  while not on it), the planet the player is on or last was (`Current`), every other planet
  (`Planets`: each `PlanetSaveData` holds its index, its sim's `SaveData`, and the tick the player
  left it; absent when there is none), the ship's `Hold` (type and amount, in order) and `Upgrades`
  (each fitted upgrade's level; both absent when empty), and `Space`, the system's state
  (`SpaceSaveData`):
  - its key (`ServerSeed` and `SystemId`), from which its layout is made again
  - the ship (`ShipSaveData`) when in space: its type and throttle, with its pose, velocity, and
    angular velocity as a `BodySaveData` (cruising, its velocity is saved as zero: the drive's
    motion is not physics)
  - the cruise drive while charging or cruising (`CruiseSaveData`: state, charge left, heading,
    locked point by index or -1, and the spheres not yet left); absent when off
  - each dynamic rock's pose, velocity, and angular velocity by index, field by field
    (`BodySaveData`; positions as doubles)
  - each station (`Stations`, `StationSaveData`: its planet and its storage as
    `CargoSaveData` type and amount), and the planet whose station the ship is docked at
    (`DockedAt`); a save made while easing in or out loads docked. Both absent in older saves (no
    stations)
  - the ship's `Fuel` and `Hull` (absent in older saves: a full tank and a whole hull), and each
    cargo pod (`Pods`, `PodSaveData`: name, position as doubles, goods, `Fuel`, and `ExpiresAt`;
    absent: none, and an older pod has no Fuel and never expires)
  - the system clock (`Clock`, seconds; absent in older saves: the session's ticks give it), and
    each generated patrol (`Patrols`, `PatrolSaveData`: its index, whether awake, and each ship
    while awake as `AiShipSaveData`, a `BodySaveData` with its throttle and its blackboard: target,
    grudge end, situation and since, random state, goal, jink and its end, break direction,
    branch, the gunner's `AimError` and `AimUntil`, and the dogfight's `NoseWindowStart`,
    `NoseLooks`, `NoseOn`, `Stuck`, `PullUntil`, `PullSign`, `BreakStarted`, `BreakTurn`,
    `BreakNose`, `EvadeDirection`, `LastGoal`, and `LastForward`, absent in older saves: none),
    and from Dogfight Tuning the hard break's end and readiness, the extension's heading, the
    gunner's track (`TrackedTarget`, `TargetVelocity`, `TargetAccel`), the last aim, and the
    body's rotation a tick before (`PreviousRotation`, which the flight assist turns the velocity
    by), so a loaded fight flies on exactly as the unsaved one (absent in older saves: no hard
    break, no extension, and the track starts afresh). Every ship, awake or not, also keeps its
    `Hull` (absent when whole) and `RespawnAt` (while destroyed); a destroyed ship loads with no
    body. The route is not saved (it comes from the seed), nor the tree (it ticks from the root,
    so the blackboard is all it needs). Absent: every patrol on rails. Spawned patrols are not
    saved.
- **On load** the bodies are regenerated from the seed, then the saved poses and velocities
  applied. An absent section means on the planet with no ship in space.
- **Continuation.** A loaded system continues from the same poses and velocities but not
  bit-for-bit as the unsaved one would: Box3D's contact cache is not saved, so a body touching
  another on the save tick may settle slightly differently. The planet still continues exactly.
- Saving in space works as on the planet (the game menu and autosaves); the thumbnail is the
  current view. saving.md has the file format.

### The space views (`Presentation/Space/`)

- **`SpaceView`** (`SpaceView.cs`) draws the system relative to the ship (a floating anchor): each
  frame every body is placed at its offset from the ship's interpolated position, so Godot only
  holds small numbers. Poses interpolate between ticks by the clock's `Alpha`. It shows:
  - every planet as a `PlanetVisual` (below), a unit sphere and its parts, scaled. A
    planet whose limb is within the far plane is drawn at its true offset; a farther one is drawn
    along its direction at 720 km, scaled by the same factor as its distance so it covers the
    same angle (at least about 2 pixels), in front of the backdrop stars. Scaling by the
    distance, the drawn sphere can never reach the camera, however near the planet. (Sized by
    the tangent of its angle instead, it outgrew its distance past 45° and the planet vanished
    on approach.)
  - the star as a bright disc with a soft halo, with the scene's directional light from it (energy
    0.6), drawn along its direction at a fixed sky distance (800 km), inside the far plane, as the
    backdrop stars are. The disc is scaled each frame to the angle the star's radius covers from the
    ship (`PlaceSun`), so it grows on approach: about 14 pixels across from the innermost orbit (720
    lines), about 140 on arriving at the star, more closer in. It covers at least 0.23° of radius (a
    few pixels from the outer planets) and at most about 64°. The halo is a camera-facing additive
    glow, seven times the disc's radius, fading from warm to nothing.
  - each rock within the far plane, its mesh built from the sim's hull points (a far field shows
    only by its marker)
  - each station within the far plane, its model (`ships/station`) at its offset, made the first
    time it shows, so one deployed while the player is in space appears
  - each awake AI ship, its type's model (`ships/patrol`) at its pose interpolated between the
    last two ticks like the player's, scaled by its type's `ModelScale`, made as it wakes and freed
    as it sleeps (`AiShipsShown`)
  - **Seeing ships:** every ship model carries steady running lights (glowing palette colors): red
    on the left wingtip, green on the right, white at the tail, so a ship's heading reads at a
    glance at any range it is drawn. AI ships are drawn with a rim light (`AddRim`, the
    `ship_rim.gdshader` overlay on each of the model's meshes): an additive cool white glow,
    faint face on (0.05) and strong on faces turned edge on to the camera, so a hull keeps its
    outline against black space and a planet. The player's own ship has none.
  - **lasers** (`LaserView`, presentation only): each bolt a glowing 20 x 0.9 m streak between its
    last two positions along its velocity, cyan for a Scout's and red for a Patrol's (two
    MultiMeshes, `BoltsShown`); from the effects not yet seen, a muzzle flash riding the
    gun that fired (its place in the shooter's frame, 0.07 s), a spark where a bolt lands (0.3 s), and for a destroyed ship a flash
    (0.6 s) and 7 dark pieces that drift and tumble away, fading over their last half (3 s)
  - 1500 backdrop stars
  - 1500 dust motes in a 400 m cube that wraps around the ship, so motion reads at any speed
  - **the cruise look,** by the streak strength (0 at 2,000 m/s, 1 at 1e8 m/s, on a log scale; at
    least 0.15 while cruising): the motes stretch into streaks up to 40 m long along the heading,
    lightening toward blue, and rush past at a speed that reads (they move with the heading, not
    the true speed); the backdrop stars within about 40° of the heading tint blue and those
    behind red (they do not move); a white flash (0.2 s) on engaging and on dropping out, after
    which the streaks shrink back to dust over 0.5 s; and while charging the cockpit shakes,
    more toward the end. The real view stays: planets and markers draw as always, so the target
    grows as the ship nears it.
  - its own `Environment`, which `GameRoot` swaps in: a near-black background and a strong,
    nearly neutral ambient fill (0.62, 0.64, 0.70 at energy 0.8), so a surface turned from the sun
    keeps over half the light of one facing it. The ship and cockpit turn through the sun all the
    time; a hard light swung them between near white and near black. There are no shadows.
- **Two views,** switched with **V** (`Outside`):
  - **Cockpit** (the default): the camera at the pilot's eye (near plane 0.05 m), with the cockpit
    model (`ships/scout_cockpit`) as its child. The cockpit sits inside the hull, so rocks never
    reach it and it needs no pass of its own.
  - **Outside:** a chase camera behind and above the ship (near plane 0.5 m), 4.5 m up and 22 m
    back for each 10 m of the ship's length (`ChaseOffset`: 7.2 m and 35.2 m for the Scout),
    showing the Scout's model (`ships/scout`). It is for looking around, for docking (L at a berth switches to it), and for
    piloted landing later.
  - Both have a 75° field of view and a 1,000 km far plane.
- **Riding along** (`SpaceView.Ride`, `RideAlong.cs`): the scene can be drawn round an AI ship
  instead of the player's. While riding, the anchor is the ridden ship (drawn between ticks), the
  camera is the outside chase camera on its rotation, and the player's ship is drawn as a model
  at its own place; the cockpit is hidden and hit shakes are off. It is presentation only: the
  sim never knows a ship is ridden, so a ride changes nothing in a fight. A change of ship glides
  the camera there over 0.5 s (`GlideSeconds`, smoothstepped) instead of cutting.
  - **Tab** steps through the awake AI ships within sensor range (4 km) of the player's ship,
    nearest first, then back to the player's own (`RideAlong.Step`). The scenario commands are
    `spawnFight`'s `ride` and `rideAlong` (testing.md).
  - **While riding** the player's ship gets an empty intent (`GameRoot.ReadShipIntent` without
    world input): its throttle holds and it coasts. Only Tab and F3 work; the mouse is ignored. A
    ride needs the ship flying free, so cruising, charging, docking, or leaving space ends it.
    A ride is not saved.
  - **When the ridden ship is destroyed** the ride moves on to the ship whose bolt destroyed it
    (the Destroyed effect's owner), if it still flies; else to the nearest whole AI ship within
    4 km of the wreck; else back to the player's ship (`RideAlong.After`).
  - **The ride panel** (`FlightHud`, top center): "Riding along: Patrol (Arena 1), hull 42 / 60",
    then the situation and branch ("Turning: Grudge/Respond/Fight/Turn/BreakCircle"), then its
    target ("target Patrol (Arena 2), 640 m", or "your ship", or "no target") and speed. The
    player's own readouts (reticle, speed, altitude, hold, Land and cruise lines, gauges) are
    hidden, and the controls line reads "Tab next ship (then your own)   F3 debug   Esc menu".
    Ship markers are taken round the ridden ship (within 4 km of it), and the ridden ship has
    none.
- **`PlanetVisual`** (`Presentation/Space/PlanetVisual.cs`) draws a planet from its look, in a
  frame turned and leaned by it:
  - **the surface** (`assets/space/planets/planet.gdshader`, unshaded: it lights itself from the
    direction toward the star, `SetSun`, which `SpaceView` sets each frame per planet). It colors
    the kind's base map with the palette (`PlanetPalettes`: four per kind, seven colors each,
    nudged by the look) by kind: Temperate's seas, wet and dry lowland, highland, peaks, and polar
    caps by height and latitude; Ice's ice, frozen seas, and blue cracks; Barren's plains,
    highlands, color patches, and crater floors and rims; Molten's crust, cooling edges, and lava
    that glows on the night side too; a Gas giant's bands (each band's color picked from the
    palette, its edges bent by turbulence) and storms. The day fades through a soft terminator to
    a dim night (6% light, so the shape still reads), open water glints, and the kind's air hazes
    toward the limb on the day side. Fine noise fades in as the camera nears the surface, so it
    does not blur in the landing zone. Clouds are composited in the same shader (a sphere just
    above the surface would flicker in depth at these distances), with a faint shadow looked up a
    little toward the sun. The equirectangular lookup takes its mip level from whichever of two
    longitudes is continuous at the pixel, so the date line shows no seam.
  - **the atmosphere**, a shell 1.025 times the planet's radius (`planet_atmosphere.gdshader`,
    added over what is behind it), glowing most at its edge and on the day side, in the kind's
    air color.
  - **rings**, for a ringed Gas giant: a square in its equator cut to an annulus
    (`planet_rings.gdshader`), banded with a gap, and dark where the planet stands between them
    and the star.
- **The planet maps** (`assets/space/planets/`, from the asset factory's `planet_gen.py`): three
  2048 x 1024 equirectangular maps per kind and three cloud maps, painted from 3D noise on the
  sphere (no seam), holding data rather than colors (height, masks, and shaping noise; height,
  lava, and clouds equalized so a level of 0.6 covers 60% of the surface). They import
  VRAM-compressed with mipmaps, about 2.8 MB each on the GPU. The first frames in space
  compile the shaders and upload the maps (a few frames of extra CPU time, once);
  after that a view of two planets measured 0.8 ms GPU and 0.1 ms renderer CPU a frame.
- **The look sheet:** `<godot.editor> --path src/Telaelus -- --render-planets [--output=<file>]`
  (windowed) draws every kind's three maps with three rolls each (a row per kind, one ringed giant
  in each three), lit from the upper left, in a 2304 x 1280 image at
  `test-output/planets/<timestamp>.png`, then quits (`PlanetSheet`). The kept copy is
  `src/asset-factory/previews/planets/looks.png`.
- **`FlightHud`** (`FlightHud.cs`, an overlay, ui-style.md; its labels carry a dark outline, as
  the debug overlay's do, to read over the planet or the sun) shows:
  - along the bottom: speed (m/s, then km/s, then "1.2M km/s"), the throttle as a bar with its
    target marked, altitude above the nearest planet with its name ("Altitude 12 km (I)") and the
    hold's fill under it ("Hold 12 / 25"), the controls line ("W/S throttle   F match speed   Mouse
    turn Click fire   Q/E roll   C cruise   V view   Tab ride along   Esc menu", shown while the
    Gameplay setting is on), while in a landing zone "L: Land on III", or in the short color why not
    ("No free landing pad on III"); at a station's berth the same line reads "L: Dock at I Station",
    then "Docking at I Station", "L: Undock" while docked, and "Undocking"; beside a cargo pod "L:
    Recover cargo"; and the cruise line ("No fuel to cruise", dim, on an empty tank): "C: Cruise",
    "C: Cruise to II" when a point would lock, "Too close to I to cruise", "Cruise: charging, to
    II", or "Cruise 8,343 km/s to II   C: Drop out"
  - a reticle at the exact center, a crosshair drawn from rectangles (four arms 6 units long
    and 2 thick round a 4-unit gap), marking the line the guns aim down (`SpaceView.AimLine`),
    with the charge as a small bar above it, and a hit marker (an accent
    "×" of four arms, centered on it) for 0.25 s when one of the player's bolts lands on a ship (`HitMarkerShown`);
    below the stick's ring (30 units under it, `MatchAt`), clear of a ship near the reticle, the
    match line: "F: match Patrol" (accent) while an AI ship is ahead within reach, "Matching
    Patrol" while F holds (`MatchText`)
  - **the lead marker** (`PlaceLead`, `LeadAt`): for the player's target (`Target`, the sim's
    `GunTarget` with the ship F matches as its focus), a 14-unit accent ring where to put the
    reticle so a bolt fired now meets the target if it flies on as it is: the intercept of its
    velocity relative to the player's at the bolt's speed (`AiGunner.Intercept`, with no turn,
    which a player could not follow), and a faint accent line from the target to it while they
    are apart. It is help, not a guarantee: a turning target leaves it, and no bolt is bent toward
    it. Hidden with no target, riding along, or with the lead off screen.
  - in Stick mode (Controls, below), the stick's cue round the reticle (`StickCue`,
    `StickCueShown`): a dim ring at full deflection (0.18 of the screen's height, about 130
    pixels at 720 lines), a fainter ring for the centering zone, and the pointer at the stick's
    place: outside the zone an accent chevron pointing away from the center with a faint line
    from the center to it, inside it a dim dot. The ring is on screen axes, so the pointer is
    where the nose is going. Not drawn in Direct mode or while riding along.
  - in the outside view, at the bottom left, the Fuel and Hull gauges ("Fuel 214 / 300" over a
    bar; the bar in the warning color under 20% fuel or 25% hull; in the cockpit the console's
    screens show them, below); and on an empty tank "No fuel: 10% thrust" in the short color
    under the reticle
  - a message line above the reticle for some seconds (`ShowMessage`): what L recovered
    ("Recovered: Iron 10, Glass 10", "Recovered: Steel 3, Fuel 8", or "Hold full: nothing recovered"), and a wreck's notice when
    the tow leaves the ship in space
  - **markers:** a dot on every point of interest with its label and distance below (to a
    planet's surface, else to the center): meters under 10 km, km with separators under a
    million km, then "1.4M km". One off screen or behind is pinned to the edge on the line toward
    it, dimmed. The markers are made again whenever the points change (a station deployed, a pod
    left or recovered). The locked point, or the one that would lock (`Aimed`), shows in the accent
    color. A band along the bottom (215 UI units) is kept clear of markers, labels there go above
    their dot, and labels placed top-down move down past any they would overlap. A salvage pod's
    label adds its time left after the distance ("1.2 km  4:32"), in the warning color in its last
    minute. **In a fight** (an armed AI ship within 3 km, not riding along) a point's marker within
    150 units of the reticle fades to a quarter (`FadedMarkers`), so the target shows; ship
    markers and the lead marker never fade.
  - **ship markers** (`ShipMarkers`, `ShipMarks`): four corner marks round each awake AI ship
    within sensor range (4 km) of the player's, spanning its hull box's outline on screen (its
    eight corners projected) with a 4-unit margin, at least 20 units across, so the ship shows
    between them; "Patrol" and its distance to the right of the marks (below them where the right
    would leave the screen), never over the ship; dim while neutral, in the danger color while it
    holds a grudge against the player, an arena team's color in an arena fight. Off screen,
    20-unit marks pinned to the edge like the other markers; made as a ship comes into range and
    freed as it leaves.
- **`ScreenFade`** (`ScreenFade.cs`) fades from black over 0.6 s on a launch, a landing, or a
  wreck's tow.
- **The cockpit gauges** (`CockpitGauges.cs`, children of the cockpit model): the console's left
  screen is the Fuel gauge and its right screen the Hull gauge, each "FUEL" or "HULL" (dim), the
  number ("214 / 300"), and a bar over the screen's glowing band filling from the left (a dark
  track behind it), in the HUD's colors. They lie on the console's sloped face, placed from the
  face ship_gen.py builds, so they move with the pilot's view.
- **Hits shake the camera** (`SpaceView`): a hit that costs hull (a collision or a bolt) shakes the view for 0.4 s, by
  0.08 plus 0.04 per point lost (at most 0.6), three times as much in the outside view.
- **Cargo pods** are drawn with the cargo pod model (`ships/cargo_pod`) at their positions, and
  go as they are recovered or expire; an expiring pod's model fades out over its last second.
- **Firing** (`GameRoot.ReadShipIntent`): the left mouse button, held while the mouse is captured
  for flying, sets `ShipIntent.Fire`; the controls line reads "Click fire". The scenario's `fire`
  command holds it for some seconds (`FireTicks`).
- **A wreck** (`GameRoot`, on `SessionEvent.Wrecked`) closes the panels, cancels any placement,
  and fades in. Once nothing is catching up or handing off, its notice shows: on the flight HUD's
  message line when the ship was left in space, else as a lasting toast "Scout wrecked" ("Towed
  to I. Its cargo floats where it was wrecked (Lost cargo).") on the planet it landed on. A
  tow that lands owes its catch-up as a landing does, and `GameRoot` starts it.
- **Landing on another planet** hands the session to a new game. Every planet view (terrain,
  buildings, panels, the minimap) is built for one planet's sim, so when a landing finishes on a
  planet other than the game's (`Session.Planet` is not `GameRoot`'s sim), `GameRoot` holds the
  screen black, stops stepping and drawing, and `AppRoot.ContinueSession` replaces it with a new
  `GameRoot` over the same live session (`GameRoot.Continue`), as loading a save does but with no
  file: the pins, zoom, minimap, trainer step, and play time carry over, and the away summary of
  a catch-up, if any, opens once the planet fades in (never for a planet being scouted, where
  nothing worked). The new game pins whatever the planet holds while the top bar has room. The game handing over neither disposes the
  session nor steps it again; it counts as catching up (`CatchingUp`) until it is gone, so a
  scenario waits for the new game.
- **The ship on a pad.** While the ship stands on a Landing Pad, the Scout model stands on its
  deck (`DisplayStandViews`, at 0.34375 scale, so the 16 m Scout is about 5.5 units long, nose
  to the pad's front).
- **Scouting** (on a planet being scouted, `GameRoot`):
  - **The ship is the player:** `PlayerView` shows the Scout (at the pad's 0.34375 scale) in place of
    the character, hovering `HoverHeight` (4 units) over the ground with a slow bob, nose to its
    heading; the camera follows it as it follows the character. A right click (or Ctrl + left)
    sends it flying, as walking (player.md).
  - **`ScoutingHud`** (`Ui/ScoutingHud.cs`, an overlay) centered near the bottom: "Scouting III"
    in the title size and accent, over "L: Leave orbit" and "B: Deploy Outpost Kit" (with no kit
    aboard, "B: needs an Outpost Kit in the hold", dim).
  - **L** leaves for orbit (`Session.TryLaunch`). **B** deploys a kit instead of opening the build
    menu (nothing with none aboard): the build controller's kit ghost (`BuildController.Kit`,
    `SelectKit`) is the HQ's ghost with the Landing Pad's ghost beside it where `KitPadAnchor`
    puts it, both in the valid or invalid tint as `Session.CanDeployOutpostKit` answers; R turns
    the pair, Escape cancels, and a left click deploys it (`Session.DeployOutpostKit`). Its tooltip
    reads "Outpost Kit", "HQ and Landing Pad, with 50 Wood, 50 Stone, 35 Iron", "Uses 1 Outpost
    Kit from the hold", and where it does not fit "Both need clear, explored ground" (warning).
    **T** (research) does nothing.
  - Deploying raises the "Outpost founded" toast (lasting, the kit's icon): "The HQ and its Landing
    Pad stand, stocked with 50 Wood, 50 Stone, and 35 Iron. Your ship is on the pad."
- **Controls** (read by `GameRoot` through the input actions; the keys below are their defaults,
  input.md):
  - W/S: throttle up and down (held); S held takes it to zero
  - F: match speed (`SpeedMatch`): the throttle holds at the speed of the awake AI ship nearest
    the reticle (within 30° of the nose) within 2 km, so a player closing from behind stops
    gaining at the distance they choose. F again, W, S, or C lets go, as does the ship being
    destroyed or more than 4 km off, or the ship leaving free flight (`GameRoot.Matching`).
  - the mouse (or the arrow keys): pitch and yaw, screen down pitching down; Q/E: roll. The
    arrow keys add their full deflection to the mouse's, clamped to 1. How the mouse turns
    (`FlightStick`, `GameRoot.Stick`) is a setting (`mouseMode`, below), set in Options:
    - **Stick** (the default): a virtual stick. Mouse motion moves a point in the unit disc
      (`StickTravel`, 300 pixels of motion, for full deflection) that stays where it is left, so
      the pointer's offset is a held turn: a trackpad holds a turn with one stroke and a lifted
      finger. The turn is the offset through the curve, the same direction with a length of the
      offset's length to the power `StickCurve` (1.6; `FlightStick.Shape`): 5% of the turn rate
      at 0.15 out, 11% at a quarter, 33% at half, full at the edge. There is no deadzone.
      Inside the **centering zone** (`StickCenterZone`, 0.15 of the radius) the point drifts
      back to the center at the zone's radius per `StickCenterSeconds` (1.5 s), each frame,
      whether or not the mouse moves, so a nudge there turns the nose a little (about 2.5° from
      the zone's edge) and ends by itself, and a stroke back into the zone stops a turn. Outside
      the zone it does not drift.
    - **Direct:** mouse motion since the last tick is the turn, 0.02 of full deflection a pixel
      (`FlightStick.MouseTurn`, times `directSensitivity`); no motion, no turn.
    - The stick is put at the center at once whenever the player's turns do not reach the ship:
      a dialog open, riding along, cruising, docking or docked, or out of space. A charge still
      aims, so it does not center the stick.
    - **The settings** (`UserSettings.Current.Flight`, the Controls section's Flight heading of
      the Options screen, and the `flight` section of `user://settings.cfg`; options.md):
      `mouseMode` (`stick` or `direct`), `stickTravel` (100 to 1,000), `stickCenterZone` (0 to
      0.4), `stickCenterSeconds` (0.25 to 5), `stickCurve` (1 to 3), `directSensitivity` (0.25 to
      4), and `invertPitch` (shown as "Invert Y-axis"). A change applies at once, in flight too
      (`FlightStick.Apply`, which centers the stick when the mode changes).
      The Gameplay section's "Controls line in space" shows or hides the line of keys.
  - C: the cruise drive (engage, cancel the charge, drop out); J is kept for a jump drive
  - V: view; L: land, or at a station's berth dock (and undock when docked), or beside a cargo
    pod recover it; F3: the debug overlay, whose world line in space reads, for example,
    `seed 1   3 planets, 2 fields   nearest II (Gas giant) 30 km   cruise off`, and an AI line
    (timing is on while the overlay shows): the ships awake of all, then the last second's
    average per sim tick of the tree (with its node visits per tree tick), the pilot, and its rays,
    and the worst tick, `AI 3 awake / 7   tree 0.02 ms (9 nodes)   pilot 0.05 ms   rays 0.03 ms   max 0.31 ms`
  - Escape: the game menu
  - **With a controller** (the same actions' controller bindings; input.md): the left stick's up
    and down is the throttle (by its travel: a half push sweeps it at half the rate, and it stays
    where it is left) and its left and right is roll; the right stick pitches and yaws, read as one
    push past the Gamepad deadzone through the stick curve (`StickCurve`, the same `FlightStick.Shape`
    as the mouse's virtual stick), times Flight sensitivity, with Invert Y-axis (flight) its own
    (`GameRoot.PitchYaw`), added to the mouse's turn as the arrow keys are; RT fires (held, with
    the controller in use; the mouse is not captured for it); LT matches speed; A the cruise drive;
    X the view; Y land and dock; LB ride along; Start or B the game menu. The controls line names
    them: "Left stick throttle and roll   Right stick turn   RT fire   LT match speed   A cruise
    X view   LB ride along   Start menu", and the prompts follow ("LT: match Patrol", "Y: Land").
  - **Rumble** (`Rumble`, with the controller in use and the Gamepad Vibration setting on): a hit
    on the player's ship (weak 0.3 to 0.8, strong up to 0.8, 0.15 to 0.3 s, by the share of a
    quarter of the hull lost at once; `GameRoot.FlightRumble`), the ship destroyed (0.6 and 1 for
    0.8 s, with the wreck notice), and the cruise drive engaging (0.4 and 0.2 for 0.3 s). Nothing
    on the planet.

  The mouse is captured in flight while no dialog is open; a dialog (the game menu) frees it.
- **The station's panel** (`Ui/StationPanel.cs`, a panel dialog) opens as the ship comes to rest
  docked, and on loading a game saved docked: the station's name as its title, "Storage 37 / 100
  Cargo", "Power 15 / 50", what it holds (an icon, the name, and the whole amount; highest tier
  first, then largest), the Hold section (presentation.md, "The Hold section", with its Fuel and
  Hull rows) trading with the station's storage, the Upgrades section, and Undock. The Upgrades section shows each upgrade's
  level ("Thrusters: level 1 of 2"), what its next level gives ("Next: Top speed 375 m/s", or
  "Fully fitted"), its bill against the storage ("Fuel Tank 0 / 1", short lines in the warning
  color), and Fit, on while the bill is there. Closing it leaves the ship docked; it closes as the
  ship undocks.
- **Models** (asset factory, `src/asset-factory/tools/ship_gen.py`; art-style.md): the Scout
  (about 5.7 x 2.8 x 10 m) and its cockpit (a seat frame, canopy struts, and a console), both
  centered on the ship's origin, and the station (a white drum of radius 20 m with blue bands,
  lit windows, and beacons on its domed ends; two solar wings out along Z, 144 m across; and a
  docking arm along -X ending in an open berth with side rails lined with guide lights, a cradle,
  and a collar where the ship's nose meets it), centered on the drum; the cargo pod (a 4 x 3
  x 4 m dark crate with yellow bands, a metal frame, and an orange beacon on a mast); and the
  Patrol (about 3.9 x 1.9 x 7.8 m, an angular dark hull with red bands, a slit canopy, canted fins,
  and one engine, so it reads as not-the-Scout at a glance).

## Related

- [simulation.md](simulation.md): the code layout, the loop, and the seam rules.
- [buildings.md](buildings.md): the Shipyard, the launch and relaunch costs, the Landing Pad, the
  Cargo Launcher.
- [world-generation.md](world-generation.md): the planet defs (biome mixes, day length).
- [saving.md](saving.md): the save file around the session section.
- [presentation.md](presentation.md): `GameRoot`, the two contexts, and the start choice.
- [testing.md](testing.md): the space tests and scenarios.
