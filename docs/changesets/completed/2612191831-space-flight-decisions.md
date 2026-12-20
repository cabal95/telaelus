# Space flight decisions from the prototype

- Status: Implemented
- Id: 2612191831-space-flight-decisions
- Depends-on: 2612191753-phase-2-direction

## Summary

This records what the throwaway flight prototype settled (branch `prototype/space-flight`,
`prototypes/FINDINGS.md` there) and updates `docs/game-plan.md` to match:
- space is flight only (no hybrid)
- the cockpit view is the default, with an outside view for landing and docking
- flight assist is always on
- Box3D's double-precision build is the space physics engine, one world per solar system
- the projects move to .NET 10 on Godot 4.7.2

No code changes. The move to .NET 10 is its own changeset, next.

## Motivation

The phase 2 direction left the flight style, the physics engine, and the .NET version to the
prototype. The prototype answered them with measurements and a flyable scene, and the user flew it
("quite smooth"). Recording the answers now keeps the First flight milestone's changesets from
reopening them.

## Design

### Flying

- **Flight only.** The player flies one ship at a time. The hybrid (commanding other ships while
  flying) is not part of phase 2; something like it may come many stages later, as its own
  decision.
- **Cockpit first.** Most flying is from a first-person cockpit view. An outside view of the whole
  ship is for situations that need it, such as landing and docking.
  - The camera mode is presentation only: the sim's intent, flight model, and physics are the same
    in both views.
  - Drawing relative to the ship puts the cockpit camera almost exactly at the origin, the best
    case for Godot's float transforms.
  - The cockpit needs a model and instruments (the HUD moves into it), a short near-clip distance,
    and a way to keep the cockpit from clipping into nearby objects. A switch between views, by the
    player or automatically near a dock or pad, comes with landing and docking.
- **Flight assist is always on.** There is no Newtonian (assist off) mode.
  - **Forward speed is a throttle.** The pilot sets a target forward speed, up to the ship's top
    speed, and the throttle stays where it was set: the ship thrusts or brakes to hold that
    speed. Neutral controls do not stop the ship.
  - **Sideways and vertical speed** thrust toward the speed the strafe controls ask for, and
    settle back to zero when they are released, so the ship flies straight along its nose.
  - **Turning** holds the asked turn rate, and stops when the controls are released.
  - This differs from the prototype in one way: there, forward was a held control like strafing,
    and releasing it braked the ship to a stop.
  - Ship types differ in their numbers (thrust, top speed, turn rates), not in the flight model.

### Physics: Box3D, decided

- **Box3D is decided** for space physics, through the `Box3D.LargeWorlds` NuGet package (Box3D
  built with double-precision positions). Measured:
  - 3,000 colliding convex rocks step in 1.3 ms on one thread (0.7 ms with 4 workers), against a
    33 ms tick.
  - A drifting body stays exact out to about 1e9 m (a million km) and within 1 mm at 1e11 m.
  - The single-precision build is unusable past about 10 km: at 1e6 m a slow body does not move
    at all.
  - Box3D loaded in a console app, the test host, the Godot editor, and an exported Windows
    arm64 build.
- **One Box3D world per solar system, with no floating origin in the sim.** Positions in the sim
  are doubles. The presentation draws everything relative to the player's ship, so Godot only
  holds small offsets.
- **World creation and destruction are serialized.** Box3D keeps worlds in a global table, so
  creating or destroying two worlds at once crashed the process; a lock fixes it. Stepping
  separate worlds on separate threads is safe, so several systems can still run in parallel.
- **A thin wrapper of our own.** The C API is used one-to-one: unsafe code, pointers to
  definition structs, and mesh data pinned for a shape's life. All of that stays inside a small
  space-physics layer in `Telaelus.Sim.Space`, and game rules never touch Box3D types.
- **Shapes and queries the prototype used:**
  - convex hulls built from points (rocks)
  - boxes (ships) and spheres
  - a static triangle mesh (a station; mesh shapes collide only when static)
  - forces, torques, impulses, and the closest ray cast (a gun)
- **Release exports must leave out Box3D's debug library** (`box3dd`, about 1 MB), which the
  package currently copies into both exports. This is fixed when the package is first added for
  real.

### .NET 10 on Godot 4.7.2, decided

- **Every project targets net10.0, on Godot 4.7.2.** No move to Godot 4.8. In the prototype:
  - build: 0 warnings, 0 errors
  - the sim tests passed on net10.0
  - Godot 4.7.2 ran the game from the editor
  - a Windows arm64 release export bundled .NET 10.0.16 and ran
- **The move is its own changeset.** It covers:
  - the `TargetFramework` in each project
  - two renames for C# 14, where `field` became a keyword inside property accessors
    (`Simulation.HarvestBlocked`, the deep-lode `Name` in `PlannerBot.Deep`)
  - the CI workflow's SDK list
  - the docs that say net8.0
- **Exported release builds refuse a scene path on the command line.** Any scene the game must
  open directly in a release build needs a switch of its own, as the prototype's
  `--space-flight` was.

### Intel Macs: an accepted gap

The package has no osx-x64 library, so a universal macOS export carries the .NET runtime for Intel
but no Box3D, and space would fail there. Not supporting Intel Macs is accepted for now. If it
ever matters, the way forward is a pull request adding an osx-x64 build upstream (the C#
package's build, or Box3D's).

### Still open

- **What happens when a ship is destroyed.** Still decided once combat exists.
- **The catch-up cap,** and whether the player sees what happened on a planet while away.

## Code changes

None.

## Blueprint updates

No blueprint changes. `docs/game-plan.md` changes:

- **"Part B: In-Space":**
  - The flight bullet becomes: flight only, a cockpit view for most flying and an outside view
    for landing and docking, flight assist always on with forward speed set by a throttle.
  - The hybrid is removed and noted as possible much later.
- **"Technical Stack", Decided:**
  - The toolchain line becomes ".NET 10" (Godot 4.7.2 runs and exports it).
  - A new item: space physics is Box3D (`Box3D.LargeWorlds`), with the measured reasons in short.
- **"Architecture Posture", Decided:** "Space physics stays in the sim" drops "proposed, pending
  the flight prototype" and gains:
  - one world per system, with double positions and no floating origin in the sim
  - drawing relative to the ship
  - serialized world creation
- **"Open Questions":**
  - "Flight or hybrid" is removed.
  - Nothing is added for Intel Macs: the gap is accepted.
- **"Technical Stack", Decided** also notes that macOS builds support Apple Silicon only while
  Box3D has no osx-x64 build.
- **"Part B: In-Space"** links this changeset beside the phase 2 direction, and the direction's
  link, stamped with the wrong time when it landed, points at its real file.
- **"Part B, Milestone 1: First flight":** the prototype it waited on is done. Its line about the
  prototype points to this changeset.

## Verification

- `docs/game-plan.md` reads consistently with the decisions above, and nothing in it still
  describes a hybrid, an open physics choice, or .NET 8.
- The .NET 10 changeset that follows is drafted against these decisions.
