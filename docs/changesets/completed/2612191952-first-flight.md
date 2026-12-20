# First flight

- Status: Implemented
- Id: 2612191952-first-flight
- Depends-on: 2612191831-space-flight-decisions, 2612191836-dotnet-10

## Summary

Launching the ship now flies it. A launch takes the player from the planet into the home system:
- they fly the ship in 3D from a cockpit, with an outside view a key away
- the planet is a sphere to fly around, near an asteroid field
- they land back beside the Shipyard

A new session layer owns the home planet's sim and the home system's space sim, and steps only the
one the player is in. A save holds both and where the player is.

For now, New Game also asks where to start: on the planet as today, or already in space. Starting
in space is for testing the space work without playing up to a launch.

This is Part B, Milestone 1 in `docs/game-plan.md`.

## Motivation

The planet game ends at the launch today: `TryLaunchShip` takes the bill, counts a launch, and
shows a notification. First flight is the smallest slice that proves the three pieces phase 2
rests on:
- **the session layer** that owns more than one context
- **the handoff** between planet and space, both ways
- **a save** that holds a planet and a system

It turns the prototype's throwaway flight into game code on the decisions already made (flight
only, cockpit first, assist always on with a throttle, Box3D double precision, one world per
system).

## Design

### Scope

In:
- the session
- the home system's space sim with the ship, the home planet, and an asteroid field
- launch, flight, and landing
- the cockpit and outside views
- saves in space
- the start choice on New Game (temporary)
- tests

Out, each for a later changeset:
- **Catch-up.** The planet does not catch up after a flight: it stays fully paused while the
  player is in space. Catch-up on landing, behind a loading screen, comes with its cap (still
  open).
- **Fuel use in flight.** Fuel is spent at launch only.
- **Combat, hazards, and damage.** The ship has no health; collisions bounce.
- **Other planets, other systems, orbital building.**
- **Piloted landing.** Landing is a command in a landing zone, not flown down to the ground.

### The session (`Telaelus.Sim.Sessions`)

- **`Session`** owns:
  - the home planet's `Simulation`
  - the home system's `StarSystem` (below)
  - `Location`: `Planet` or `Space`
  - the play time
- **`Session.Step(dt)`** steps the context the player is in and nothing else. The other is paused
  (game-plan.md, "Unvisited planets pause"): the planet's time of day, buildings, and trucks stand
  still while the player flies, and the system stands still while the player is on the planet.
- **Commands:**
  - `TryLaunch()`: launches from the planet. It asks the planet to launch, makes the ship in the
    system above the planet (below), and sets `Location` to `Space`.
  - `CanLand` and `TryLand()`: lands from space. They need the ship in the landing zone (below).
    Landing removes the ship from the system, records a landed ship on the planet, puts the
    character beside the Shipyard, and sets `Location` to `Planet`.
  - Both raise a `SessionEvent` (`Launched`, `Landed`) that the presentation follows.
- **The seam.** `Sessions` is the only namespace that names both `Planets` and `Space`.
  `SeamTests` adds two rules: `Space` never names `Planets` or `Sessions`, and `Planets` never
  names `Space` or `Sessions`. `Sessions` is exempt from "shared code never names Planets", like
  `Saves`.
- **Starting in space.** `Session.NewInSpace(seed)` makes a new world exactly as a new game does
  (the planet with only its HQ), then puts the ship at the launch point with `Location` `Space`.
  - No launch is counted and nothing is taken from storage: `ShipsLaunched` stays 0, and no
    `ShipLaunched` is raised.
  - Landing then works as after any launch: the character stands beside the HQ (no Shipyard to
    stand by), and the planet counts the landed ship. Relaunching it needs a Shipyard and the fuel,
    like any landed ship.
- **One player, one ship.** Multiplayer is after phase 2. The session holds one player's location,
  in a shape that can become one per player.

### Launching and relaunching (the planet's side)

- **The first launch** takes the whole ship bill (`LaunchCost`, unchanged) as today. It counts a
  launch (`ShipsLaunched`) and raises `ShipLaunched`, so the bot goal `launch` and the
  notification are unchanged.
- **A landed ship relaunches for its fuel.** The planet counts ships parked on it (`ShipsLanded`,
  saved; absent in older saves, 0).
  - With a ship landed, `TryLaunchShip` takes `RelaunchCost` (500 Rocket Fuel and 200 Liquid
    Oxygen, the fuel part of the bill) and parks one fewer ship.
  - Without one, it takes the whole bill.
  - The Shipyard's panel names the cost it will take: "Launch ship" or "Relaunch ship", with the
    bill or the fuel.
- **Saves from before this change.** A save with launches but no landed ship (the old win) has no
  ship to relaunch, so its next launch takes the whole bill.
- **Where the character goes.** On landing, the character stands on the nearest walkable cell
  beside the Shipyard the ship launched from (`IsBeside`), or the HQ if that Shipyard is gone.
  Held actions stop, as on a load.

### The home system (`Telaelus.Sim.Space`)

- **`StarSystem`** is one solar system's sim. It owns one physics world, every body in it, and the
  ship while the ship is in space. Its contents are generated from the world seed, so the same
  world always has the same system.
- **The bodies:**
  - **The star**, at the system origin. It lights the scene and has no body: it is out of reach in
    First flight.
  - **The home planet**, a static sphere 100,000 km from the star, so every flight happens at a
    distance where double precision matters, as the prototype measured. Its radius is 200 km, a small moon's size
    (Earth's Moon is about 1,737 km): once around it near the surface is about 1,300 km, some 45
    minutes at top speed. The surface is solid: the ship cannot fly into the planet.
  - **An asteroid field** of 300 convex-hull rocks (the prototype's icosahedron hulls, 4 to 80 m),
    in a band 6 km long and 2 km thick whose near edge is 30 km ahead of the launch point (about a
    minute at top speed). Rocks under 20 m are dynamic and drift when hit; the rest are static.
- **The launch point.** The ship appears 20 km above the planet's surface, outside the landing
  zone, over the planet's spawn (a fixed point on the sphere for First flight), nose to the
  horizon, at rest, throttle 0.
- **The landing zone** is the shell from the surface out to 10 km above it: the ship can land
  whenever its altitude is 10 km or less, at any speed. Hitting the surface bounces the ship off it,
  as with rocks.
- **Physics stays behind `SpacePhysics`,** the only file that names Box3D types. It is a narrow
  surface:
  - world create and destroy, under a process-wide lock
  - static sphere, box, and convex-hull bodies; dynamic boxes and hulls
  - forces, torques, poses, and velocities
  - one step
  - the closest ray cast, unused in First flight but kept with the layer
- **One worker thread per world,** stepped on the game's thread. Sub-steps: 4.
- **The ship is a bullet body** (Box3D's continuous collision): at top speed it moves almost 17 m a
  tick, more than its own length, and would otherwise pass through small rocks.
- **Positions are `SpacePos`** (three doubles). Box3D's double-precision build holds them, so the
  sim has no floating origin.

### The ship and the flight model

- **`Ship`** holds its pose (position and rotation), velocity, angular velocity, and throttle.
  `ShipDef` holds its numbers. First flight has one type, the Scout, with the prototype's tuning:
  - top speed 500 m/s
  - forward acceleration 60 m/s² (0 to top speed in about 8 s), side and vertical 36 m/s²
  - turn rate 1.6 rad/s (pitch and yaw), roll 2.4 rad/s
  - angular acceleration 6 rad/s²
  - a 6 x 3 x 10 m box hull
- **`ShipIntent`** (set each tick by the presentation, like `PlayerIntent`):
  - `ThrottleChange` (-1 to 1, held)
  - `ThrottleZero` (a press)
  - `Strafe` (x and y, -1 to 1)
  - `Turn` (pitch, yaw, roll, -1 to 1)
- **Flight assist, always on:**
  - **The throttle** is a target forward speed from 0 to top speed. Held throttle up or down moves
    it over the whole range in 2 s; it stays where it was left. The ship thrusts or brakes along
    its nose, up to its forward acceleration, to hold that speed.
  - **Strafing** asks for a sideways and vertical speed up to 100 m/s. Released, it
    asks for zero, so the ship settles to flying straight along its nose.
  - **Turning** asks for a turn rate on each axis. Released, it asks for zero, so turning stops.
  - Velocity off the nose (after a turn or a bump) is braked by the same sideways thrust, so the
    ship's path follows its nose.

### Saves

- **The planet's data is unchanged in shape.** `SaveFile.Sim` is still the home planet, with
  `ShipsLanded` added. That only adds a field with a safe default, so `SaveFormat.Version` stays 3
  and every save loads.
- **`SaveFile.Session`** (a `SessionSaveData`, absent in older saves) holds:
  - `Location`
  - the system's state: its seed; the ship's pose, velocity, angular velocity, and throttle, when
    in space; each dynamic rock's pose and velocity, by index
- **Absent means on the planet, with no ship in space.** Bodies are regenerated from the seed on
  load, then the saved poses applied.
- **Continuation.** A loaded system continues from the same poses and velocities, but not
  bit-for-bit as the unsaved one would. Box3D's contact cache is not saved, so a body touching
  another on the save tick may settle slightly differently. The planet still continues exactly.
- **Saving in space works** like on the planet (the game menu, autosaves). The thumbnail is the
  current view.
- **The header** adds nothing; the save list's details ("Ships launched") are unchanged.

### Presentation

- **`GameRoot` owns the `Session`** where it owned the `Simulation`. It steps the session on the
  clock, and shows the planet's views or the space views by `Location`. Its `Sim` stays the home
  planet's `Simulation` for the testing code.
  - **In space:** the planet's views and the planet UI (the stockpile bar, the build bar, building
    panels) are hidden and not synced.
  - **On landing:** they show again as they were, since the planet did not move.
- **The space views** (`Presentation/Space/`) draw every body relative to the ship, as the
  prototype did, so Godot only holds small offsets. They interpolate between ticks. They show:
  - the planet as a sphere in its ground color with a lit edge
  - the star as a bright disc with the scene's light from it
  - the rocks
  - a star backdrop
  - dust that wraps around the ship, spaced so it still reads as motion at 500 m/s
- **Two views,** switched with **V**:
  - **Cockpit** (the default): the camera at the pilot's seat, near clip 0.05 m, with the cockpit
    model drawn in its own pass so it never clips into a rock.
  - **Outside:** a chase camera behind and above the whole ship. It is for looking around now, and
    for docking and piloted landing later.
- **The HUD** (an overlay; ui-style.md): speed, the throttle as a bar with its target marked,
  altitude above the planet's surface, and, in the landing zone (10 km or less), "L: Land". In the cockpit view it sits on
  the console's screens area; in the outside view, along the bottom.
- **Controls:**
  - W/S: throttle up and down (held)
  - X: throttle to zero
  - A/D: strafe left and right
  - Space/C: up and down
  - the mouse: pitch and yaw
  - Q/E: roll
  - V: view
  - L: land

  The mouse is captured in flight. Escape opens the game menu and frees it, and closing the menu
  captures it again.
- **The start choice (temporary).** On the main menu, New Game shows a choice in place of the
  buttons, as Load Game shows its list: a "New Game" title, then **On the planet** (the default;
  Enter picks it), **In space**, and **Back**. Each starts a new game with a new seed, through
  `AppRoot.NewGame(seed, start)`.
  - Learn to Play still starts on the planet without asking. Continue, Load Game, and Demo are
    unchanged.
  - The command line takes `--start=space` (with `--seed=<n>`, or a scenario's seed), so scenarios
    and the live channel can begin in space.
  - The choice goes once space is reached through play alone. Removing it is its own changeset.
- **Launch and landing transitions.**
  - **Launch:** a short fade to black, then the space view in the cockpit.
  - **Landing:** a fade, then the planet with the camera on the character.
  
  With no catch-up, neither needs a loading screen yet.
- **Models** (asset factory, with kept previews): the Scout's outside model and its cockpit (a
  seat frame, canopy struts, and a console), low-poly and flat-colored per art-style.md. Rock
  models are built in code from the sim's hull points, as in the prototype.

### Builds

- **Release exports leave out Box3D's debug library** (`box3dd`): the sim project removes it from
  Release output.
- **The macOS preset exports Apple Silicon only** (`binary_format/architecture="arm64"` in place
  of universal), since Box3D has no osx-x64 build. The Intel gap is accepted (game-plan.md).

## Code changes

- `src/Telaelus.Sim/Telaelus.Sim.csproj`:
  - adds `Box3D.LargeWorlds` and `AllowUnsafeBlocks`
  - a Release target removes `box3dd.*` from the output
- `src/Telaelus.Sim/Space/`: `StarSystem`, `SpacePhysics`, `SpacePos`, `Ship`, `ShipDef`,
  `ShipIntent`, `SystemGenerator` (planet, rocks), `SpaceSaveData`.
- `src/Telaelus.Sim/Sessions/`: `Session`, `Location`, `SessionEvent`, `SessionSaveData`.
- `src/Telaelus.Sim/Planets/`: `ShipsLanded`, `RelaunchCost`, `TryLaunchShip`'s cost choice, a
  `ShipLanded(shipyardId)` command that parks the ship and places the character, and the save
  field.
- `src/Telaelus.Sim/Saves/SaveFormat.cs`: `SaveFile.Session`.
- `src/Telaelus/Presentation/`:
  - `GameRoot` on a `Session`
  - `Space/` (the view, the cameras, the HUD, flight input)
  - the Shipyard's Launch/Relaunch button
  - fades
  - the start choice on the main menu, and `--start=space`
- `src/asset-factory/`: the Scout and its cockpit, with previews.
- `src/Telaelus/export_presets.cfg`: the macOS architecture.
- **Tests:**
  - `src/Telaelus.Sim.Tests/`: session, flight, physics, and save tests; `SeamTests` rules
  - `src/Telaelus.Integration.Tests/Scenarios/`: a first-flight scenario
- **Removed:** the prototype's files never land on `main` (they stay on `prototype/space-flight`).

## Blueprint updates

- **New `space.md`** (and a line in the blueprints INDEX):
  - the star system and its bodies
  - the ship, its numbers, and the flight model
  - the physics layer and its rules (one world per system, double positions, the world lock, mesh
    shapes static only)
  - the landing zone
  - space saves
  - the space views, cameras, HUD, and controls
- **`simulation.md`:**
  - Code layout rows for `Space` and `Sessions`, and the seam rules
  - "Ownership and the loop": `GameRoot` owns a `Session` that steps one context
  - "Input": `ShipIntent` and the session's commands
- **`buildings.md`, "Ship launch":** no longer only the win. It covers the relaunch cost, landed
  ships, and the Shipyard's panel.
- **`saving.md`:** `ShipsLanded` and the session section, including the continuation note.
- **`presentation.md`:** the game's two contexts, the fades, the New Game start choice and
  `--start=space`, and a pointer to `space.md` for the space views.
- **`player.md`:** where the character stands after a landing.
- **`testing.md`:** the new seam rules, test classes, and the scenario.
- **`builds.md`:** macOS Apple Silicon only, and the debug native left out.
- **`art-style.md`:** ships and cockpits, if their rules differ from buildings'.
- **`docs/game-plan.md`:** Part B, Milestone 1 is marked done.

## Verification

- **Unit tests (engine-free):**
  - **Flight.** Throttle set and released holds its speed. Strafe released settles to zero
    sideways speed. Turn released stops turning. Speed never passes top speed.
  - **Physics.** The ship bounces off the planet and does not pass through it. Collisions with a
    rock move small rocks. Two systems created in parallel do not crash. A body 1e8 m out drifts
    with no visible error.
  - **Session.**
    - A launch takes the bill and puts the ship at the launch point.
    - Only the current context steps.
    - Landing outside the zone fails; inside, it parks the ship and places the character beside the
      Shipyard.
    - A relaunch takes only the fuel.
    - A game started in space has a planet with only its HQ, no launch counted, and the ship at the
      launch point. Landing it puts the character beside the HQ.
  - **Saves.** A save in space loads in space with the same ship state. A version 3 save from before
    the change loads on the planet. The seam rules hold.
- **Bot runs** on seeds 1 to 8 play exactly as before (the planet sim's launch path is unchanged up
  to the first launch).
- **Integration scenario.** It launches from a debug-placed Shipyard, flies forward, and takes
  screenshots in both views. Then it moves the ship into the landing zone with a debug command,
  lands, and screenshots the planet.
- **A second scenario** starts with `--start=space`, flies, and lands beside the HQ.
- **By hand:** New Game's choice both ways; launch, fly to the field and around the planet, save and load in space, land, and
  relaunch.
- **Export.** A Windows arm64 release export without `box3dd` flies.

### Results

- Build: 0 warnings, 0 errors. Tests: Sim 580, Bots 144, Integration 103, all passed. (One Bots
  timing test, `ARunReport_TimesItsThinks_ItsSim_AndItsSnapshots`, failed once in the full run and
  passed on its own; it measures wall time and touches nothing here.)
- Bot batches, seeds 1 to 8, against the .NET 10 batch: 8 of 8 runs played exactly as before (2
  Reached, 6 Timeout, 78.2 h of game time in both).
- Headless check: empty stderr.
- Windowed scenarios: `first-flight`, `space-start`, and `first-ship` pass, with screenshots of the
  cockpit, the outside view, the landing zone, the planet after landing beside the Shipyard and
  beside the HQ, and the Relaunch ship panel.
- Export: a Windows arm64 export carries `box3d.dll` and no `box3dd`. Release exports ignore
  scenarios, so the same preset exported as debug ran `first-flight` and passed (launch, flight,
  landing).
- Not checked here: the macOS export (no Mac; CI exports it on a release tag or a manual run), and
  the by-hand play (New Game's choice both ways, flying to the field and around the planet, saving
  and loading in space, relaunching).

## Implementation notes

Where the code differs from the design above:

- **The surface stops the ship; it does not bounce.** Box3D's continuous collision let a ship at
  top speed 17 m into the 200 km sphere, so after each step the sim holds the hull above the
  surface itself (`KeepAboveSurface`): it moves the ship out and removes its inward velocity.
  Rocks are physics alone, as designed.
- **The cockpit has no pass of its own.** It sits inside the hull's collision box, so no rock can
  reach the camera's near plane, and the extra pass was not needed.
- **The HUD sits along the bottom in both views** (over the console in the cockpit).
- **Box3D's debug native** is dropped by a `Directory.Build.targets` at the repo root, for every
  configuration and project, not by a Release target in the sim's project: no build loads it.
- **The physics world** uses Box3D's defaults (no task system), so it steps on the game's thread
  with no worker of its own. `SpacePhysics` offers a static sphere, a dynamic box, and static or
  dynamic hulls; a static box was not needed.
- **The planet's landing command** is `Simulation.LandShip(shipyardId)`.
- **Play time stays in `GameRoot`,** which already saved it in the header; the session does not
  hold it.
- **Notifications in space.** The planet's toasts are covered and held while the player flies, so
  the launch's "Ship launched" waits for the landing. A launch closes the Shipyard's panel.
- **Scenarios.** Commands `launch`, `land`, and `moveShip`, `newGame`'s `start`, and the snapshot's
  `space` and `shipsLanded` were added. `first-ship` now flies, lands, and checks the relaunch
  panel; `notifications` lands before its toast checks. `space-start` moves the ship into the zone
  rather than flying there.
- **Playtest fixes:**
  - **Turns carry the motion.** As designed, a turn left the old velocity to the side thrust,
    which cannot redirect it as fast as the ship turns: a 45° turn at 250 m/s took the forward
    speed below zero, and it built back over seconds. Assist now turns the velocity with the nose
    each tick (`Fly`), so a turn keeps the speed. `SpaceFlightTests` checks a turn past a right
    angle.
  - **Softer light.** The sun at energy 1.4 over a weak ambient swung the cockpit and the hull
    between near white and near black as the ship turned, hiding the HUD's text. The sun is now
    0.6 over a strong, nearly neutral ambient (0.8), and the HUD's labels carry a dark outline.
- **The far plane** is 1,000 km, with the star drawn at 800 km: at 3,000 km Godot's light culler
  reported errors every frame.
