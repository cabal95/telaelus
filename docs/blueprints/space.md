# Space Blueprint

## Overview

Space is the game's second context: a solar system the player flies through in a ship. A launch
from the planet puts the ship in the home system, where the player flies it in 3D from a cockpit
and lands it back on the planet. This blueprint covers the session that owns the planet and the
system, the system's sim and its physics, the ship and its flight model, space saves, and the
space views.

## Current state

### The session (`Telaelus.Sim.Sessions`)

- **`Session`** (`src/Telaelus.Sim/Sessions/Session.cs`) owns the home planet's `Simulation`
  (`Planet`), the home system's `StarSystem` (`System`, made from the world's seed), and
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

### The home system (`Telaelus.Sim.Space`)

- **`StarSystem`** (`StarSystem.cs`) is one solar system's sim. It owns one physics world, every
  body in it, and the ship while the ship is in space. `SystemGenerator` makes its contents from
  the seed, so the same world always has the same system.
- **The bodies:**
  - **The star** at the system origin (`StarPosition`). It has no body; the views light the scene
    from it.
  - **The home planet,** a static sphere of radius 200 km (`PlanetRadius`) whose center
    (`PlanetCenter`) is 100,000 km (1e8 m) from the star along +X, so every flight is at a distance
    where double precision matters.
  - **An asteroid field** of 300 rocks, each a convex hull (a jittered icosahedron) 4 to 80 m
    across, in a box 6 km long and 2 km by 2 km (`FieldSize`) whose center is 30 km ahead of the
    launch point (`FieldDistance`; ahead is the ship's nose at launch, -Z). Rocks under 20 m are
    dynamic (density 30) and drift when hit; the rest are static. `SystemGenerator.Rocks(seed)`
    draws them from `System.Random(seed)`.
- **The launch point** (`LaunchPoint`) is 20 km above the planet's surface (`LaunchAltitude`),
  straight out from its center along +Y, outside the landing zone. The ship starts there level
  (`LaunchRotation`, the identity), at rest, throttle 0.
- **Altitude** is the distance from the planet's center minus its radius. **The landing zone** is
  altitude 10 km or less (`LandingAltitude`), at any speed (`InLandingZone`).
- **The surface is solid.** Box3D's continuous collision does not hold a fast ship against a
  200 km sphere, so after each physics step the sim keeps the hull above the surface itself
  (`KeepAboveSurface`): if any of the hull's eight corners is below the surface, the ship moves
  straight out until none is and loses its inward velocity. A ship flown into the planet stops on
  the surface; it does not bounce.
- **`Step(dt)`:** apply the flight model's forces (below), step the physics world with 4
  sub-steps, read the ship back (keep it above the surface, then clamp its speed to top speed),
  then read the dynamic rocks back. The ship's and rocks' previous poses are kept for the views'
  interpolation. `Ticks` counts the steps.
- **Debug setup:** `MoveShip(position, rotation, velocity)` puts the ship anywhere, keeping its
  throttle (the scenario command `moveShip`; testing.md).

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
- **No fuel, health, or damage** in flight: fuel is spent at launch only, and collisions with rocks
  are physics alone.

### Saves

- **`SaveFile.Session`** (`SessionSaveData`, absent in older saves) holds `Location`, the Shipyard
  the ship launched from (`LaunchShipyard`), the session's `Ticks` and `PlanetLeftAt` (absent in
  older saves: 0 and none, so an older save in space lands with no catch-up), and `Space`, the
  system's state (`SpaceSaveData`):
  - its seed
  - the ship (`ShipSaveData`) when in space: its type and throttle, with its pose, velocity, and
    angular velocity as a `BodySaveData`
  - each dynamic rock's pose, velocity, and angular velocity by index (`BodySaveData`; positions as
    doubles)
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
  - the planet as a sphere in its ground color with a lit rim, at its true offset
  - the star as a bright disc with the scene's directional light from it (energy 0.6), drawn along its
    direction at a fixed sky distance (800 km), inside the far plane, as the backdrop stars are
  - each rock, its mesh built from the sim's hull points
  - 1500 backdrop stars
  - 1500 dust motes in a 400 m cube that wraps around the ship, so motion reads at any speed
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
  the debug overlay's do, to read over the planet or the sun) shows along the bottom: speed,
  the throttle as a bar with its target marked, altitude above the surface (in km, or m under
  1 km), a reticle at the center, the controls line, and "L: Land" while in the landing zone.
- **`ScreenFade`** (`ScreenFade.cs`) fades from black over 0.6 s on a launch or a landing.
- **Controls** (read by `GameRoot`):
  - W/S: throttle up and down (held); X: throttle to zero
  - A/D: strafe left and right; Space/C: up and down
  - the mouse (or the arrow keys): pitch and yaw; Q/E: roll
  - V: view; L: land; F3: the debug overlay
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
