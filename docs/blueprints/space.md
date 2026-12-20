# Space Blueprint

## Overview

Space is the game's second context: a solar system the player flies through in a ship. A launch
from the planet puts the ship in the starter system, generated from the world's seed: Home (the
starter planet), up to five more planets, and asteroid fields. The player flies the ship in 3D
from a cockpit, crosses the system with the cruise drive, and lands back on Home. This blueprint
covers the session that owns the planet and the system, the system's generator, sim, and
physics, the ship, its flight model and cruise drive, space saves, and the space views.

## Current state

### The session (`Telaelus.Sim.Sessions`)

- **`Session`** (`src/Telaelus.Sim/Sessions/Session.cs`) owns the home planet's `Simulation`
  (`Planet`), the starter system's `StarSystem` (`System`, made from the world's seed), and
  `Location` (`Planet` or `Space`). It is disposable: disposing it destroys the system's physics
  world.
- **Made by:**
  - `Session.NewOnPlanet(seed)`: a new generated world, on the planet.
  - `Session.NewInSpace(seed)`: the same new world (the planet with only its HQ), then the ship at
    the launch point with `Location` `Space`. No launch is counted and nothing leaves storage:
    `ShipsLaunched` stays 0 and no `ShipLaunched` is raised. The planet counts as left at tick 0,
    so the first landing catches up on the whole flight. This is New Game's "In space"
    (presentation.md).
  - `Session.FromSave(SaveData, SessionSaveData?)`: a loaded game. An absent session section, or
    one in space with no ship, loads on the planet.
- **`Step(dt)`** steps the context the player is in and nothing else, and counts the tick in
  `Ticks`, the game's own time (`TicksPerSecond` 30, `TickSeconds`). The other context stands still
  (game-plan.md, "Unvisited planets pause"): the planet's time of day, buildings, and trucks do not
  move while the player flies, and the system does not move while the player is on the planet.
  While a catch-up is owed, `Step` does nothing.
- **Away time.** A launch records the tick the player left the planet (`PlanetLeftAt`; null on
  the planet). `AwayTicks` is `Ticks` less that.
- **Commands:**
  - `CanLaunch` and `TryLaunch()`: the planet's `TryLaunchShip` (buildings.md, "Ship launch")
    takes the next launch's cost; the session remembers the Shipyard it launched from
    (`LaunchShipyard`), puts the Scout at the launch point, and sets `Location` to `Space`.
  - `CanLand` and `TryLand()`: need the ship in the landing zone (below) and no catch-up owed.
    Landing removes the ship from the system and sets `Location` to `Planet`. The planet then owes
    the away time, up to the cap (`CatchUpTicks`); with nothing owed the landing finishes at once.
  - `CatchUp(progress)`: steps the planet for the ticks owed, with no player input, collecting its
    events and the stock before and after, then finishes the landing. Finishing calls the
    planet's `LandShip` with the Shipyard the ship launched from (player.md) and clears
    `PlanetLeftAt`. It runs on any one thread, and nothing else may touch the planet meanwhile.
    The optional progress callback hears 0 to 1. It returns an `AwayReport`, or null when nothing
    was owed.
  - Each raises `Happened` (`SessionEvent.Launched` or `Landed`), which the presentation follows. A
    landing with a catch-up raises `Landed` from `CatchUp`, on its thread.
- **The catch-up cap** (`CatchUpCap`) is 3 game days: 3 x `Simulation.DayLength` (600 s), 1800 s
  of game time, 54,000 ticks. Time away past it is lost, so a planet left for a long time does not
  drain its fields or fill every store. Three days on the largest base of a bot batch (89
  buildings, 10 trucks) took 1.3 s on the development laptop (arm64, Release), most of it the walk
  regions rebuilt once after loading that save; a 40-building base took 0.15 s.
- **`AwayReport`** (`AwayReport.cs`): `AwayTicks` and `CaughtUpTicks` (they differ when the cap cut
  the catch-up short), `StockBefore` and `StockAfter`, the planet's `Events` during the catch-up,
  and `StockChanges`: each resource that changed by a whole unit or more, rises first, each group
  largest first.
- **The seam.** `Sessions` is the only namespace that names both `Planets` and `Space`. `Planets`
  never names `Space` or `Sessions`, `Space` never names `Planets` or `Sessions`, and `Sessions`
  is exempt from "shared code never names planets" like `Saves` (simulation.md, testing.md).
- **One player, one ship.** The session holds one player's location; multiplayer comes after
  phase 2.

### The system (`Telaelus.Sim.Space`)

- **`StarSystem`** (`StarSystem.cs`) is one solar system's sim. It owns one physics world, every
  body in it, and the ship while the ship is in space. `SystemGenerator.Layout(seed)` makes its
  contents (a `SystemLayout`), so the same world always has the same system.
- **The star** sits at the origin (`StarPosition`). It has no body; the views light the scene from
  it. There is one kind of star.
- **Planets** (`PlanetBody`: index, name, kind, center, radius, and whether it is Home), in orbit
  order, each a static sphere in the physics. They do not orbit.
  - **Home** is always planet 0: the Temperate starter planet, radius 200 km (`PlanetRadius`),
    1e8 m from the star along +X (`PlanetCenter`), so every flight is at a distance where double
    precision matters. It is the only planet a ship can land on.
  - **0 to 5 rolled planets** (so 1 to 6 in all; any may be unlandable, and a system with no
    landable rolled planet is valid). Orbits spread between 1e9 and 3e10 m (`InnerOrbit`,
    `OuterOrbit`), even in the logarithm with jitter inside the middle 60% of each slot, so each
    is at least 25% farther out than the one before. Each sits at a random angle in the star's
    plane (XZ), tilted out of it by up to 5°. Named by Roman numeral in orbit order (Home is I, so
    the first rolled planet is "II").
  - **Kinds** (`PlanetKind`, rolled with equal odds):

    | Kind | Landable | Radius | Seen from space |
    |---|---|---|---|
    | Temperate | yes | 120 to 300 km | green |
    | Barren | yes | 120 to 300 km | grey-brown |
    | Ice | yes | 120 to 300 km | pale blue-white |
    | Gas giant | no | 800 to 2,000 km | tan or teal bands |
    | Molten | no | 100 to 250 km | near black, glowing orange |

    "Landable" is for landing elsewhere than Home, which does not exist yet; a kind is only a name
    and a look until then.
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
  then every planet, then every field. A cruising ship drops out when it enters one's arrival
  sphere:
  - a planet's reaches 30 km above its surface (`PlanetArrivalAltitude`; above the landing zone)
  - a field's is 25 km about its center (`FieldArrivalRadius`)
  - the star's is 1e7 m (`StarArrivalRadius`)

  Field A's sphere lies inside Home's; every other pair is apart. `Label` names a rolled planet
  with its kind ("III, Ice").
- **The launch point** (`LaunchPoint`) is 20 km above Home's surface (`LaunchAltitude`),
  straight out from its center along +Y, outside the landing zone. The ship starts there level
  (`LaunchRotation`, the identity), at rest, throttle 0.
- **Altitude** is the height above the nearest planet's surface (`NearestPlanet`, `Altitude`).
  **The landing zone** is Home's alone: altitude 10 km or less over Home (`LandingAltitude`), at
  any speed, not cruising (`InLandingZone`).
- **The surface is solid.** Box3D's continuous collision does not hold a fast ship against a
  planet-sized sphere, so after each physics step the sim keeps the hull above the nearest planet's
  surface itself (`KeepAboveSurface`): if any of the hull's eight corners is below it, the ship moves
  straight out until none is and loses its inward velocity. A ship flown into the planet stops on
  the surface; it does not bounce.
- **`Step(dt)`:** take a cruise press (below); while cruising, move the ship by the drive instead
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
  | Forward acceleration (`ForwardAccel`) | 60 m/s² (0 to top speed in about 8 s) |
  | Side and vertical acceleration (`SideAccel`) | 36 m/s² |
  | Strafe speed (`StrafeSpeed`) | 100 m/s |
  | Turn rate, pitch and yaw (`TurnRate`) | 1.6 rad/s |
  | Roll rate (`RollRate`) | 2.4 rad/s |
  | Angular acceleration (`AngularAccel`) | 6 rad/s² |
  | Hull (`HalfExtents`) | a 6 x 3 x 10 m box, density 80 |
  | Pilot's eye (`EyePoint`) | (0, 0.6, -2.5) from the hull's center |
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
- **No fuel, health, or damage** in flight: fuel is spent at launch only, the cruise drive burns
  none, and collisions with rocks are physics alone.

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
- **Speed:** each tick, the distance to the nearest arrival sphere (of those the ship is outside)
  over 4 s (`SpeedSeconds`), at least 2,000 m/s and at most 3e9 m/s (`MinSpeed`, `MaxSpeed`). The
  ship speeds up as it leaves everything behind and slows as it nears anything. A tick never moves
  the ship past the edge of a sphere: it can move at most a quarter of the gap. Trips from Home
  measured 2.2 to 2.9 minutes. Leaving Home sideways from the launch point is slow at first
  (about 30 s near 2,000 m/s): the ship is inside Home's sphere and close to Field A's.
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

### Saves

- **`SaveFile.Session`** (`SessionSaveData`, absent in older saves) holds `Location`, the Shipyard
  the ship launched from (`LaunchShipyard`), the session's `Ticks` and `PlanetLeftAt` (absent in
  older saves: 0 and none, so an older save in space lands with no catch-up), and `Space`, the
  system's state (`SpaceSaveData`):
  - its seed
  - the ship (`ShipSaveData`) when in space: its type and throttle, with its pose, velocity, and
    angular velocity as a `BodySaveData` (cruising, its velocity is saved as zero: the drive's
    motion is not physics)
  - the cruise drive while charging or cruising (`CruiseSaveData`: state, charge left, heading,
    locked point by index or -1, and the spheres not yet left); absent when off
  - each dynamic rock's pose, velocity, and angular velocity by index, Field A's first
    (`BodySaveData`; positions as doubles)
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
  - every planet as a sphere with a lit rim in its kind's look (a shared unit sphere, scaled). A
    planet whose limb is within the far plane is drawn at its true offset; a farther one is drawn
    along its direction at 720 km, scaled by the same factor as its distance so it covers the
    same angle (at least about 2 pixels), in front of the backdrop stars. Scaling by the
    distance, the drawn sphere can never reach the camera, however near the planet. (Sized by
    the tangent of its angle instead, it outgrew its distance past 45° and the planet vanished
    on approach.)
  - the star as a bright disc with the scene's directional light from it (energy 0.6), drawn along its
    direction at a fixed sky distance (800 km), inside the far plane, as the backdrop stars are
  - each rock within the far plane, its mesh built from the sim's hull points (a far field shows
    only by its marker)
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
    model (`ships/scout`). It is for looking around now, and for docking and piloted landing later.
  - Both have a 75° field of view and a 1,000 km far plane.
- **`FlightHud`** (`FlightHud.cs`, an overlay, ui-style.md; its labels carry a dark outline, as
  the debug overlay's do, to read over the planet or the sun) shows:
  - along the bottom: speed (m/s, then km/s, then "1.2M km/s"), the throttle as a bar with its
    target marked, altitude above the nearest planet (named when not Home), the controls line,
    "L: Land" while in the landing zone, and the cruise line: "C: Cruise", "C: Cruise to II" when
    a point would lock, "Too close to Home to cruise", "Cruise: charging, to II", or "Cruise
    8,343 km/s to II   C: Drop out"
  - a reticle at the center, with the charge as a small bar above it
  - **markers:** a dot on every point of interest with its label and distance below (to a
    planet's surface, else to the center): meters under 10 km, km with separators under a
    million km, then "1.4M km". One off screen or behind is pinned to the edge on the line toward
    it, dimmed. The locked point, or the one that would lock (`Aimed`), shows in the accent
    color. A band along the bottom (215 UI units) is kept clear of markers, labels there go above
    their dot, and labels placed top-down move down past any they would overlap.
- **`ScreenFade`** (`ScreenFade.cs`) fades from black over 0.6 s on a launch or a landing.
- **Controls** (read by `GameRoot`):
  - W/S: throttle up and down (held); X: throttle to zero
  - A/D: strafe left and right; Space/Ctrl: up and down
  - the mouse (or the arrow keys): pitch and yaw; Q/E: roll
  - C: the cruise drive (engage, cancel the charge, drop out); J is kept for a jump drive
  - V: view; L: land; F3: the debug overlay, whose world line in space reads, for example,
    `seed 1   3 planets, 2 fields   nearest II (Gas giant) 30 km   cruise off`
  - Escape: the game menu

  The mouse is captured in flight while no dialog is open; a dialog (the game menu) frees it.
- **Models** (asset factory, `src/asset-factory/tools/ship_gen.py`; art-style.md): the Scout
  (about 5.7 x 2.8 x 10 m) and its cockpit (a seat frame, canopy struts, and a console), both
  centered on the ship's origin.

## Related

- [simulation.md](simulation.md): the code layout, the loop, and the seam rules.
- [buildings.md](buildings.md): the Shipyard, the launch and relaunch costs.
- [saving.md](saving.md): the save file around the session section.
- [presentation.md](presentation.md): `GameRoot`, the two contexts, and the start choice.
- [testing.md](testing.md): the space tests and scenarios.
