# Space Blueprint

## Overview

Space is the game's second context: a solar system the player flies through in a ship. A launch
from the planet puts the ship in the starter system, generated from the world's seed: Home (the
starter planet), up to five more planets, and asteroid fields. The player flies the ship in 3D
from a cockpit, crosses the system with the cruise drive, and lands on any landable planet: back
on Home, or on a new world, which the ship scouts until an Outpost Kit from its hold founds a base
there (an HQ and a Landing Pad, placed where the player chooses). A planet's
Cargo Launcher can put a station in orbit over it, send it cargo, and the ship can dock there.
This blueprint covers the session that owns the planets and the system, the system's generator,
sim, and physics, the ship, its flight model and cruise drive, outposts, stations and docking,
space saves, and the space views.

## Current state

### The session (`Telaelus.Sim.Sessions`)

- **`Session`** (`src/Telaelus.Sim/Sessions/Session.cs`) owns a planet `Simulation` per planet the
  player has landed on (`Planets`, by the planet's index in the system: Home, 0, always; any other
  from its first landing), the starter system's `StarSystem` (`System`, made from the world's
  seed), and `Location` (`Planet` or `Space`). `Current` is the index of the planet the player is
  on, or was last on while in space; `Planet` is its sim and `Home` is Home's. It is disposable:
  disposing it destroys the system's physics world.
- **Made by:**
  - `Session.NewOnPlanet(seed)`: a new generated world, on the planet.
  - `Session.NewInSpace(seed)`: the same new world (seed, spawn, and terrain) with no base on Home:
    it is made for scouting (`WorldSettings.Scouting`, no HQ), as any planet not yet settled. The
    ship is at the launch point with `Location` `Space` and one Outpost Kit in the hold (below), to
    settle Home or another planet; settling another first leaves Home unclaimed until a kit is
    carried back. No launch is counted:
    `ShipsLaunched` stays 0 and no `ShipLaunched` is raised. Home counts as left at tick 0, so the
    first landing there catches up on the whole flight. This is New Game's "In space"
    (presentation.md).
  - `Session.FromSave(SaveData, SessionSaveData?)`: a loaded game (Home's sim from the save's own
    section, every other planet's from the session's). An absent session section, or one in
    space with no ship, loads on the planet.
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
    landing pad on III"); Home always has room, and so does a planet with no base (never landed
    on, or scouted).
  - `CanLand` and `TryLand()`: need the ship in a landing zone, room there, and no catch-up owed.
    Landing removes the ship from the system, sets `Location` to `Planet` and `Current` to that
    planet.
    - **A planet never landed on** is generated for scouting (its world from `PlanetSeed(seed,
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
    players). On any other planet it puts the ship down: at the Shipyard it launched from, when it launched
    from one on this planet (the planet's `LandShip`, player.md); else on a free Landing Pad, the
    one it launched from if that is on this planet and free, else the one nearest the HQ
    (`LandShipOnPad`); else (Home with no free pad) beside the HQ, ready to relaunch from a
    Shipyard for its fuel (`LandShip(null)`). It clears the planet's away tick.
  - Each raises `Happened` (`SessionEvent.Launched` or `Landed`), which the presentation follows. A
    landing with a catch-up raises `Landed` from `CatchUp`, on its thread.
- **The catch-up cap** (`CatchUpCap`) is 1800 s of game time (3 of Home's days, 3 x
  `Simulation.DayLength`), 54,000 ticks, on every planet. Time away past it is lost, so a planet
  left for a long time does not drain its fields or fill every store. Three days on the largest
  base of a bot batch (89 buildings, 10 trucks) took 1.3 s on the development laptop (arm64,
  Release), most of it the walk regions rebuilt once after loading that save; a 40-building base
  took 0.15 s.
- **`AwayReport`** (`AwayReport.cs`): `AwayTicks` and `CaughtUpTicks` (they differ when the cap cut
  the catch-up short), `StockBefore` and `StockAfter`, the planet's `Events` during the catch-up,
  and `StockChanges`: each resource that changed by a whole unit or more, rises first, each group
  largest first.
- **A planet's world.** `PlanetSeed(seed, index)` is Home's world seed for Home and a hash of the
  seed and the index for every other planet. `PlanetDefOf(planet)` is the planet's kind's biome
  mix (Temperate the starter planet's, Barren, Ice; world-generation.md) with a day as long as its
  size gives: `DaySeconds(radius)` is Home's 600 s scaled by the radius over Home's 200 km, so the
  landable planets' days run from 360 s (120 km) to 900 s (300 km). Home keeps the starter
  planet's def exactly.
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
  `IStationLink`, buildings.md, "Cargo Launcher"), set as the session takes the sim: Home's at
  the start, another planet's at its first landing, every one on load. It answers whether the
  planet has a station (`System.StationOf(index)`) and its free room, deploys one
  (`System.AddStation(body)`) on a core launch, and adds a payload to its storage. A launch during
  a catch-up goes through the same link on the catch-up's thread, while the system stands still.
- **The seam.** `Sessions` is the only namespace that names both `Planets` and `Space`. `Planets`
  never names `Space` or `Sessions`, `Space` never names `Planets` or `Sessions`, and `Sessions`
  is exempt from "shared code never names planets" like `Saves` (simulation.md, testing.md).
- **One player, one ship.** The session holds one player's location; multiplayer comes after
  phase 2. A pad holding one ship is how a planet will limit ships then.

### The system (`Telaelus.Sim.Space`)

- **`StarSystem`** (`StarSystem.cs`) is one solar system's sim. It owns one physics world, every
  body in it, and the ship while the ship is in space. `SystemGenerator.Layout(seed)` makes its
  contents (a `SystemLayout`), so the same world always has the same system.
- **The star** sits at the origin (`StarPosition`). It has a radius (`StarRadius`, 1,500 km, the
  same for every system) that only sizes its drawing: nothing collides with it. The views light
  the scene from it. There is one kind of star.
- **Planets** (`PlanetBody`: index, name, kind, center, radius, and whether it is Home), in orbit
  order, each a static sphere in the physics. They do not orbit.
  - **Home** is always planet 0: the Temperate starter planet, radius 200 km (`PlanetRadius`),
    1e8 m from the star along +X (`PlanetCenter`), so every flight is at a distance where double
    precision matters.
  - **0 to 5 rolled planets** (so 1 to 6 in all; any may be unlandable, and a system with no
    landable rolled planet is valid). Orbits spread between 1e9 and 3e10 m (`InnerOrbit`,
    `OuterOrbit`), even in the logarithm with jitter inside the middle 60% of each slot, so each
    is at least 25% farther out than the one before. Each sits at a random angle in the star's
    plane (XZ), tilted out of it by up to 5°. Named by Roman numeral in orbit order (Home is I, so
    the first rolled planet is "II").
  - **Kinds** (`PlanetKind`, rolled with equal odds):

    | Kind | Landable | Radius | Seen from space |
    |---|---|---|---|
    | Temperate | yes | 120 to 300 km | oceans and continents, polar caps, patchy clouds, blue air |
    | Barren | yes | 120 to 300 km | dusty rock, craters and ridges, a faint haze |
    | Ice | yes | 120 to 300 km | ice sheets with cracks and frozen seas, thin clouds, pale cyan air |
    | Gas giant | no | 800 to 2,000 km | turbulent bands and storm ovals; rings on about two in five |
    | Molten | no | 100 to 250 km | dark crust with glowing lava, ash haze, orange air |

- **A planet's look** (`PlanetLook`, on each `PlanetBody`) is rolled by the generator from a
  stream of its own (the seed mixed with the planet's index), so rolling it changed no planet,
  field, or rock any seed had; it is not saved. It holds numbers the presentation turns into the
  planet: which of its kind's three base maps (`Variant`), the map's turn about the pole and the
  pole's lean (up to about 26°, toward any side), which of its kind's four palettes and a hue and
  lightness nudge within it, the kind's own level (Temperate's sea, from 45% to 75% of the
  surface; Ice's open frozen sea; Barren's craters; Molten's lava; a Gas giant's band contrast),
  for kinds with weather (Temperate, Ice, Molten) which of three cloud maps, its cover (Temperate
  30% to 55%, Ice 10% to 30%, Molten 15% to 30%) and its turn, and for a Gas giant its band count
  (6 to 14) and its rings (about two in five, from 1.3 to 1.7 radii out to 0.5 to 1.4 radii
  farther, in its equator). Home is rolled like any Temperate world. Two planets of one kind in a
  system share both map and palette about one time in twelve, and even then turn, lean, and
  shade apart.
- **Asteroid fields** (`AsteroidField`: index, name, center, orientation), each 300 rocks, each a
  convex hull (a jittered icosahedron) 4 to 80 m across, in a box 6 km long and 2 km by 2 km
  (`FieldSize`). Rocks under 20 m are dynamic (density 30) and drift when hit; the rest are
  static.
  - **Field A,** the home field, is 30 km ahead of the launch point (`FieldDistance`; ahead is the
    ship's nose at launch, -Z), its box along the launch heading.
  - **1 to 3 more** ("Field B" on), each at a random orbit radius in the planets' range and a
    random angle and orientation, placed only where its arrival sphere clears every other
    point's (100 tries).
  - Every field's rocks are in the physics all the time: 1,200 rocks (about 730 dynamic) cost 0.2
    to 0.6 ms a tick.
- **Draws stay stable.** Home, the launch point, Field A, and Field A's rocks come from
  `System.Random(seed)` exactly as they did before the rest of the system existed (a test pins
  their values), and every rock's index stays the same (Field A's are first), so saves made
  before still load with their rocks in place. Everything else is drawn from generators seeded by
  mixing the seed with a constant (`Mix`, the same on every platform).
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

  Field A's sphere lies inside Home's; every other pair is apart. `Label` names a rolled planet
  with its kind ("III, Ice").
- **The launch point** (`LaunchPoint`) is 20 km above Home's surface (`LaunchAltitude`),
  straight out from its center along +Y, outside the landing zone. Every planet has one the same
  way (`LaunchPointOver(planet)`), where a launch from it starts. The ship starts there level
  (`LaunchRotation`, the identity), at rest, throttle 0.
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
- **`ShipDef`** holds a type's numbers. There is one type, the Scout (`ShipDef.Scout`):

  | Number | Scout |
  |---|---|
  | Top speed (`TopSpeed`) | 500 m/s |
  | Time to top speed from rest (`TopSpeedSeconds`) | 8 1/3 s |
  | Forward acceleration (`ForwardAccel`, the top speed over that time) | 60 m/s² |
  | Hold (`HoldCapacity`) | 25 Cargo |
  | Side and vertical acceleration (`SideAccel`) | 36 m/s² |
  | Strafe speed (`StrafeSpeed`) | 100 m/s |
  | Turn rate, pitch and yaw (`TurnRate`) | 1.6 rad/s |
  | Roll rate (`RollRate`) | 2.4 rad/s |
  | Angular acceleration (`AngularAccel`) | 6 rad/s² |
  | Hull (`HalfExtents`) | a 6 x 3 x 10 m box, density 80 |
  | Pilot's eye (`EyePoint`) | (0, 0.6, -2.5) from the hull's center |

  A type states its top speed and its own time to reach it (a hauler slow, a fighter quick); its
  forward acceleration has no number of its own. The top speed also sets the cruise drive's speed
  (below). `ShipDef.With(upgrades)` is a type with upgrades fitted (Upgrades, below); the ship
  flies its session's (`Session.ShipDef`), and `StarSystem.Refit(def)` changes it in space at
  once.
  | Throttle sweep (`ThrottleSweepSeconds`) | 2 s over the whole range |

- **`ShipIntent`** is set each tick by the presentation, like `PlayerIntent`: `ThrottleChange`
  (-1 to 1, held), `ThrottleZero` (a press), `Strafe` (x and y, -1 to 1), and `Turn` (pitch, yaw,
  roll, -1 to 1).
- **Flight assist is always on:**
  - **The throttle** is a target forward speed from 0 to top speed. Held throttle up or down moves
    it over the whole range in 2 s; it stays where it was left. `ThrottleZero` sets it to 0.
  - **Turns carry the motion.** Each tick the ship's velocity turns by however much the ship
    turned the tick before, so a turn keeps the speed and the path follows the nose. (Without it
    the old motion carries on: the side thrust cannot redirect it as fast as the ship turns, and
    a 45° turn at 250 m/s took the forward speed below zero.)
  - Each tick the ship then asks for a velocity in its own frame: the strafe times the strafe speed
    sideways and vertically, and the throttle along its nose. It thrusts toward that velocity on
    each axis, up to its acceleration on that axis. Released, strafing asks for zero, so the ship
    settles to flying straight along its nose, and velocity off the nose (after a bump) is braked
    the same way.
  - **Turning** asks for a turn rate on each axis (the turn times the turn or roll rate). The ship
    torques toward it, the change capped by the angular acceleration and scaled by the hull's
    inertia. Released, it asks for zero, so turning stops.
- **Fuel and hull** limit the flight model (below): thrust burns fuel, and an empty tank leaves a
  tenth of it.

### Fuel and hull (`StarSystemCondition.cs`, `SessionFuel.cs`)

- **One fuel gauge.** Fuel aboard is plain Fuel; 1 Fuel is made from 1 Rocket Fuel and 0.4 Liquid
  Oxygen (`Session.OxygenPerFuel`). The Scout's tank holds 300 (`ShipDef.FuelCapacity`) and its
  hull 100 points (`ShipDef.Hull`). The system keeps both (`StarSystem.Fuel`, `Hull`, starting
  full), so they last through landings, docking, and handoffs; `SetCondition(fuel, hull)` sets
  either, clamped to the ship's limits.
- **Burning:**
  - Thrust costs 1 Fuel per 250 m/s of velocity added or braked (`SpeedPerFuel`): each tick burns
    the thrust's acceleration times the tick over 250 (`BurnThrust`), so rest to top speed costs 2.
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
  - it goes to the nearest of the stations and the planets that take it (`TakesTow`: Home, or a
    planet with a base and a free Landing Pad or a Shipyard; never one being scouted), by distance
    from the wreck. At a station it is docked at once (`TowTo`); on a planet it lands as a landing
    does, catching up what it owes; with neither, it waits at rest at Home's launch point;
  - `WreckNotice` holds "Scout wrecked: towed to Home Station." with, when a pod was left, "Its
    cargo floats where it was wrecked (Lost cargo).", and `SessionEvent.Wrecked` is raised.
- **Cargo pods** (`CargoPod`, `StarSystemPods.cs`): a name ("Lost cargo", then "Lost cargo 2" and
  on, `NextPodName`), a position, and its goods. Each is a point of interest with a 2 km arrival
  sphere and no physics body. `RecoverablePod` is the pod within 50 m (`RecoverRange`) while the
  ship is undocked, not cruising, and under the docking speed; `TryRecover(hold)` moves what the
  hold has room for, in whole units, and removes an emptied pod.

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
- **Speed:** the drive's numbers are stated for a ship of 500 m/s top speed (`ReferenceSpeed`),
  and a ship cruises at its top speed over 500 times them (`SpeedScale`, `SpeedFor`). Each tick,
  for the stock Scout: the distance to the nearest arrival sphere (of those the ship is outside)
  over 6 s (`SpeedSeconds`), at least 1,350 m/s and at most 2e9 m/s (`MinSpeed`, `MaxSpeed`); with
  Thrusters 2 (750 m/s), over 4 s, between 2,025 m/s and 3e9 m/s. The ship speeds up as it leaves
  everything behind and slows as it nears anything. A tick never moves the ship past the edge of a
  sphere. A trip takes 1.5 times as long for the stock Scout as with Thrusters 2: trips from Home
  about 3.3 to 4.4 minutes stock, 2.2 to 2.9 with Thrusters 2. Leaving Home sideways from the
  launch point is slow at first (about 45 s near 1,350 m/s): the ship is inside Home's sphere and
  close to Field A's.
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
  deploys one (buildings.md). It is named for its planet ("Home Station", "III Station").
- **Where:** 8 km along +X from its planet's launch point (`Station.Offset`, `CenterOver`), at the
  same height, so a ship launched there sees it off the right wing. It does not orbit or turn.
- **Its body:** a static sphere of 22 m (`BodyRadius`) in the physics, so the ship bumps the drum.
  The berth, at the end of the docking arm, is 60 m along -X from the center (`BerthOffset`); a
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
  | Thrusters | 1 | Top speed x 1.25 (625 m/s, 75 m/s²) | 2 Thruster Assembly, 4 Machine Parts (20 Cargo) |
  | Thrusters | 2 | Top speed x 1.5 (750 m/s, 90 m/s²) | 2 Thruster Assembly, 1 Fuel Tank, 2 Electric Motor (30 Cargo) |

  Thrusters keep the time to top speed, so the acceleration rises with the top speed, and they
  speed up the cruise drive too. Each bill fits one Cargo Launcher payload.

### Saves

- **`SaveFile.Session`** (`SessionSaveData`, absent in older saves) holds `Location`, where the
  ship launched from (`LaunchPlanet`, `LaunchShipyard`, `LaunchPad`), the session's `Ticks`, the
  tick the player left Home (`PlanetLeftAt`, while not on Home; absent in older saves: 0 and
  none, so an older save in space lands with no catch-up), the planet the player is on or last
  was (`Current`), every planet but Home (`Planets`: each `PlanetSaveData` holds its index, its
  sim's `SaveData`, and the tick the player left it; absent in older saves: Home alone; Home's sim
  is the save's own `Sim`), the ship's `Hold` (type and amount, in order) and `Upgrades` (each
  fitted upgrade's level; both absent in older saves: an empty hold and none), and `Space`, the
  system's state (`SpaceSaveData`):
  - its seed
  - the ship (`ShipSaveData`) when in space: its type and throttle, with its pose, velocity, and
    angular velocity as a `BodySaveData` (cruising, its velocity is saved as zero: the drive's
    motion is not physics)
  - the cruise drive while charging or cruising (`CruiseSaveData`: state, charge left, heading,
    locked point by index or -1, and the spheres not yet left); absent when off
  - each dynamic rock's pose, velocity, and angular velocity by index, Field A's first
    (`BodySaveData`; positions as doubles)
  - each station (`Stations`, `StationSaveData`: its planet and its storage as
    `CargoSaveData` type and amount), and the planet whose station the ship is docked at
    (`DockedAt`); a save made while easing in or out loads docked. Both absent in older saves (no
    stations)
  - the ship's `Fuel` and `Hull` (absent in older saves: a full tank and a whole hull), and each
    cargo pod (`Pods`, `PodSaveData`: name, position as doubles, and goods; absent: none)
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
    backdrop stars are. The disc is scaled each frame to the angle the star's radius covers from
    the ship (`PlaceSun`), so it grows on approach: about 14 pixels across from Home (720 lines),
    about 140 on arriving at the star, more closer in. It covers at least 0.23° of radius (a few
    pixels from the outer planets) and at most about 64°. The halo is a camera-facing additive
    glow, seven times the disc's radius, fading from warm to nothing.
  - each rock within the far plane, its mesh built from the sim's hull points (a far field shows
    only by its marker)
  - each station within the far plane, its model (`ships/station`) at its offset, made the first
    time it shows, so one deployed while the player is in space appears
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
  - **Outside:** a chase camera behind and above the ship (near plane 0.5 m), showing the Scout's
    model (`ships/scout`). It is for looking around, for docking (L at a berth switches to it), and for
    piloted landing later.
  - Both have a 75° field of view and a 1,000 km far plane.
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
  after that a view of II and Home measured 0.8 ms GPU and 0.1 ms renderer CPU a frame.
- **The look sheet:** `<godot.editor> --path src/Telaelus -- --render-planets [--output=<file>]`
  (windowed) draws every kind's three maps with three rolls each (a row per kind, one ringed giant
  in each three), lit from the upper left, in a 2304 x 1280 image at
  `test-output/planets/<timestamp>.png`, then quits (`PlanetSheet`). The kept copy is
  `src/asset-factory/previews/planets/looks.png`.
- **`FlightHud`** (`FlightHud.cs`, an overlay, ui-style.md; its labels carry a dark outline, as
  the debug overlay's do, to read over the planet or the sun) shows:
  - along the bottom: speed (m/s, then km/s, then "1.2M km/s"), the throttle as a bar with its
    target marked, altitude above the nearest planet (named when not Home) with the hold's fill
    under it ("Hold 12 / 25"), the controls line,
    while in a landing zone "L: Land" (Home), "L: Land on III", or in the short color why not
    ("No free landing pad on III"); at a station's berth the same line reads "L: Dock at Home
    Station", then "Docking at Home Station", "L: Undock" while docked, and "Undocking"; beside a
    cargo pod "L: Recover cargo"; and the
    cruise line ("No fuel to cruise", dim, on an empty tank): "C: Cruise", "C: Cruise to II" when
    a point would lock, "Too close to Home to cruise", "Cruise: charging, to II", or "Cruise
    8,343 km/s to II   C: Drop out"
  - a reticle at the center, with the charge as a small bar above it
  - in the outside view, at the bottom left, the Fuel and Hull gauges ("Fuel 214 / 300" over a
    bar; the bar in the warning color under 20% fuel or 25% hull; in the cockpit the console's
    screens show them, below); and on an empty tank "No fuel: 10% thrust" in the short color
    under the reticle
  - a message line above the reticle for some seconds (`ShowMessage`): what L recovered
    ("Recovered: Iron 10, Glass 10", or "Hold full: nothing recovered"), and a wreck's notice when
    the tow leaves the ship in space
  - **markers:** a dot on every point of interest with its label and distance below (to a
    planet's surface, else to the center): meters under 10 km, km with separators under a
    million km, then "1.4M km". One off screen or behind is pinned to the edge on the line toward
    it, dimmed. The markers are made again whenever the points change (a station deployed, a pod
    left or recovered). The locked point, or the one that would lock (`Aimed`), shows in the accent
    color. A band along the bottom (215 UI units) is kept clear of markers, labels there go above
    their dot, and labels placed top-down move down past any they would overlap.
- **`ScreenFade`** (`ScreenFade.cs`) fades from black over 0.6 s on a launch, a landing, or a
  wreck's tow.
- **The cockpit gauges** (`CockpitGauges.cs`, children of the cockpit model): the console's left
  screen is the Fuel gauge and its right screen the Hull gauge, each "FUEL" or "HULL" (dim), the
  number ("214 / 300"), and a bar over the screen's glowing band filling from the left (a dark
  track behind it), in the HUD's colors. They lie on the console's sloped face, placed from the
  face ship_gen.py builds, so they move with the pilot's view.
- **Hits shake the camera** (`SpaceView`): a hit that costs hull shakes the view for 0.4 s, by
  0.08 plus 0.04 per point lost (at most 0.6), three times as much in the outside view.
- **Cargo pods** are drawn with the cargo pod model (`ships/cargo_pod`) at their positions, and
  go as they are recovered.
- **A wreck** (`GameRoot`, on `SessionEvent.Wrecked`) closes the panels, cancels any placement,
  and fades in. Once nothing is catching up or handing off, its notice shows: on the flight HUD's
  message line when the ship was left in space, else as a lasting toast "Scout wrecked" ("Towed
  to Home. Its cargo floats where it was wrecked (Lost cargo).") on the planet it landed on. A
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
  deck (`DisplayStandViews`, at 0.55 scale, nose to the pad's front).
- **Scouting** (on a planet being scouted, `GameRoot`):
  - **The ship is the player:** `PlayerView` shows the Scout (at the pad's 0.55 scale) in place of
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
- **Controls** (read by `GameRoot`):
  - W/S: throttle up and down (held); X: throttle to zero
  - A/D: strafe left and right; Space/Ctrl: up and down
  - the mouse (or the arrow keys): pitch and yaw; Q/E: roll
  - C: the cruise drive (engage, cancel the charge, drop out); J is kept for a jump drive
  - V: view; L: land, or at a station's berth dock (and undock when docked), or beside a cargo
    pod recover it; F3: the debug overlay, whose world line in space reads, for example,
    `seed 1   3 planets, 2 fields   nearest II (Gas giant) 30 km   cruise off`
  - Escape: the game menu

  The mouse is captured in flight while no dialog is open; a dialog (the game menu) frees it.
- **The station's panel** (`Ui/StationPanel.cs`, a panel dialog) opens as the ship comes to rest
  docked, and on loading a game saved docked: the station's name as its title, "Storage 37 / 100
  Cargo", "Power 15 / 50", what it holds (an icon, the name, and the whole amount; highest tier
  first, then largest), the Hold section (presentation.md, "The Hold section", with its Fuel and
  Hull rows) trading with the station's storage, the Upgrades section, and Undock. The Upgrades section shows each upgrade's
  level ("Thrusters: level 1 of 2"), what its next level gives ("Next: Top speed 750 m/s", or
  "Fully fitted"), its bill against the storage ("Fuel Tank 0 / 1", short lines in the warning
  color), and Fit, on while the bill is there. Closing it leaves the ship docked; it closes as the
  ship undocks.
- **Models** (asset factory, `src/asset-factory/tools/ship_gen.py`; art-style.md): the Scout
  (about 5.7 x 2.8 x 10 m) and its cockpit (a seat frame, canopy struts, and a console), both
  centered on the ship's origin, and the station (a white drum of radius 20 m with blue bands,
  lit windows, and beacons on its domed ends; two solar wings out along Z, 144 m across; and a
  docking arm along -X ending in an open berth with side rails lined with guide lights, a cradle,
  and a collar where the ship's nose meets it), centered on the drum; and the cargo pod (a 4 x 3
  x 4 m dark crate with yellow bands, a metal frame, and an orange beacon on a mast).

## Related

- [simulation.md](simulation.md): the code layout, the loop, and the seam rules.
- [buildings.md](buildings.md): the Shipyard, the launch and relaunch costs, the Landing Pad, the
  Cargo Launcher.
- [world-generation.md](world-generation.md): the planet defs (biome mixes, day length).
- [saving.md](saving.md): the save file around the session section.
- [presentation.md](presentation.md): `GameRoot`, the two contexts, and the start choice.
- [testing.md](testing.md): the space tests and scenarios.
