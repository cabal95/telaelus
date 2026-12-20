# Phase 2 direction: space as flight, several planets, and capped catch-up

- Status: Implemented
- Id: 2612191753-phase-2-direction
- Depends-on: none

## Summary

This records the decisions that shape phase 2 (Part B, space) before any of it is built, and says
how `docs/game-plan.md` changes to hold them. It also proposes Box3D as the physics engine for space
flight, to be confirmed by a throwaway prototype, and plans that prototype. No code changes: this
changeset edits the game plan only.

## Motivation

- The game plan leaves Part B's genre open, and nearly everything in phase 2 hangs on it: the
  space sim's clock, its input, its presentation, its ship model, and what the factory must make.
- Several smaller choices (what launches, what a planet does while no one is on it, how many
  planets a player works) decide the shape of the session layer, the first phase 2 code. Building
  it before they are settled would mean guessing and redoing it.
- Writing the decisions down first keeps phase 2's changesets from reopening them one at a time.

## Design

### Decided

- **Space is flown, in full 3D.** The player flies a ship directly. A **hybrid** (fly your own
  ship while others follow simple orders) is the other candidate, and the prototype picks between
  them. Turn-based play and a top-down fleet RTS are ruled out: co-op has one player on a real-time
  planet while another is in space, and the flight styles serve "converge for a big battle" best.
- **Scale: solar systems and jumps.** Each solar system is an area flown in (planets, stations,
  asteroid fields), with one space sim per system. Players jump between systems on a galaxy map.
- **What you fight.** Space hazards come first (asteroids and the like), then AI hostiles soon
  after. PvP and boss fights are likely but not committed.
- **Several planets per player.** The home planet is the full base Part A builds today. Each
  planet after it starts from an **outpost kit**: a lighter start, like a landing pad or small
  outpost that extracts and launches, rather than a full base. Each planet is its own planet sim.
- **The handoff is both ships and parts.** The first ship launches whole from the home planet.
  Later ships and upgrades are built in orbit (a station or shipyard) from parts that planets
  launch: fuel, ammunition, hulls, modules.
- **Ships grow two ways.** A ship takes upgrades, and new ship types open up with distinct roles:
  - small, fast fighters with little firepower
  - slow, powerful frigates
  - combat ships with little cargo space
  - haulers and miners that work asteroids

  So the factory's late game makes many kinds of parts, not only fuel.
- **An unvisited planet pauses, then catches up when visited, up to a cap.** A planet with no
  player on it is not stepped. When a player lands, it is fast-forwarded for the time it was away,
  but for no more than a cap (for example 3 game days; the value is tuned later). The goal is a
  trickle of output while away without making a visit pointless, and without a planet draining
  its fields when a player returns weeks later.
  - **The catch-up runs off the game clock.** On a background task, it steps the planet sim as
    fast as it can while the landing waits on a loading screen.
  - **Cost.** A game day is 600 s (`Simulation.DayLength`), so 3 days is 30 minutes of sim time.
    Bot runs step a growing base through 10 game hours in about 11 to 13 s of sim time per world
    on the laptop, so 30 minutes is under a second. A larger base costs more, and it is measured
    when the session layer exists.
  - **What it needs.** The session's clock records when each planet was left. A planet steps with
    no player input, which the sim already allows.
- **Multiplayer arrives after phase 2.** Phase 2 ships single-player. The multiplayer-ready
  structure (authoritative sims, commands, one session) stays, and no networking is written.
- **The first phase 2 milestone is "first flight":** launch the ship, appear in the home system,
  fly it in 3D, and land back on the planet. This proves the session layer, the planet-to-space
  handoff, and a save that holds a planet and a system.

### Still open

- **What happens when a ship is destroyed.** Decided once combat exists.
- **Flight or hybrid:** whether a player flies one ship at a time or commands others while
  flying. The prototype informs this.
- **The catch-up cap,** and whether the player sees a summary of what happened while they were
  away.

### Physics: Box3D, to be confirmed

Space flight needs rigid bodies in 3D: thrust and torque, collisions with asteroids and stations,
and ray and shape casts for weapons and sensors. The sim stays authoritative and free of Godot
nodes, so this runs inside the space sim, not in Godot's physics. The proposal is
[Box3D](https://github.com/erincatto/box3d), Erin Catto's 3D successor to Box2D.

What fits:

- **In real use.** Box3D grew out of Erin Catto's work on The Legend of California, a large
  land-based PvP and PvE survival game that uses it, and Facepunch uses it in s&box. Alpha label
  aside, a major game is shipping on it and driving its fixes.
- **License and platforms.** MIT, portable C17, 64-bit desktop (SSE2, AVX2, Neon). Prebuilt
  natives exist for win-x64, win-arm64, osx-arm64 and linux-x64, which covers our export
  targets.
- **Features.** Spheres, capsules, convex hulls, triangle meshes, and compounds; joints;
  continuous collision for fast movement and rotation; ray casts, shape casts, overlap queries,
  and sensors; hooks for multithreading.
- **One world per system.** A Box3D world fits one space sim per system, and worlds are
  independent, so several systems can step at once, as planet sims already do.
- **Gravity.** The world's gravity is set to zero, and any pull (a planet's, a black hole's) is
  our own force, applied per body.
- **Large worlds.** A double-precision build exists ("large worlds", for areas past 100 km, about
  3% slower). It is a separate native build, not a runtime switch.
- **Determinism.** Cross-platform determinism and replay are claimed. Our networking model does
  not need them, but bot runs and tests that compare exact replays (as `compare` does for planets)
  would.

Risks:

- **Alpha.** Box3D is at 0.1, released June 2026, and its author calls it alpha. Expect API
  changes before 1.0.
- **Third-party C# bindings, neither by Erin Catto:**
  - `Box3D` and `Box3D.LargeWorlds` (by Happypig375): regenerated daily from upstream, a 1:1 C
    API over pointers, and targeting .NET 10 only.
  - `Box3D.NET` (a separate project, 0.5.x): an idiomatic, allocation-free wrapper targeting .NET
    8, with a smaller user base.

  Our projects target net8.0. Moving them to net10.0 is acceptable, which opens the `Box3D`
  package that follows upstream daily; `Box3D.NET` and a thin P/Invoke layer of our own stay as
  fallbacks.
- **.NET 10 under Godot 4.7.** Godot's packages for 4.7 target .NET 8 as a minimum, and Godot
  lets a project target a newer framework. Reports say net10.0 builds and runs, but nothing
  official confirms exports. The prototype tries net10.0 on 4.7 first. If the editor or an export
  fails, moving to Godot 4.8 is acceptable, and the user is told before the move so the Godot
  binaries on `PATH` can be updated to match.
- **Native libraries in Godot exports.** The native binary must load in the editor and in
  exported builds on Windows and macOS.

Mitigation: the space sim reaches physics through a narrow interface of its own (create a body,
apply force and torque, step, read poses, cast rays), so the engine can be swapped without
touching game rules. If Box3D does not fit, the fallbacks are BepuPhysics v2 (pure C#, no native
binaries) and Jolt (native, mature, through a C# binding). The prototype compares at least one of
them if Box3D falls short.

### The flight prototype (throwaway)

A throwaway prototype answers the questions this changeset leaves open. It sits outside the
changeset process, on its own branch that is never merged, and its findings come back as the
next changeset.

- **Flight feel.** One ship flown in 3D: thrust, rotation, and whether flight assist (damping
  toward a commanded velocity) feels better than pure Newtonian flight. A second ship follows
  simple orders, to try the hybrid.
- **Physics fit:**
  - The game, sim, and test projects on net10.0, building and running under Godot 4.7, editor and
    export (or the case for 4.8).
  - Box3D's native library loads in the editor and in an exported build on Windows and macOS
    arm64.
  - The physics is driven from an engine-free sim class on our 30 Hz tick, with Godot nodes only
    mirroring poses.
  - Collisions with convex-hull asteroids and a triangle-mesh station.
  - The cost per step with 100 to 1,000 bodies.
  - Two worlds stepping on separate threads.
- **Scale.** Precision across a system-sized area: single precision with a floating origin
  versus the double build, and whether far-away bodies (planets on fixed orbits) should stay out
  of the physics world entirely.
- **Rendering at scale.** Godot's float positions at system distances: the camera stays at the
  origin and the scene is drawn relative to it.

## Code changes

None. The prototype lives on its own branch and is not part of this changeset.

## Blueprint updates

No blueprint changes; nothing about the running game changes. `docs/game-plan.md` changes:

- **"Part B: In-Space"** is rewritten from "the style is still open" to the decisions above:
  - flown in 3D (flight or hybrid, by prototype)
  - systems and jumps
  - hazards first, then AI hostiles
  - several planets, with outpost kits
  - ships and parts launched
  - upgradable ships and role-based ship types
- **"Architecture Posture", Decided** gains two items:
  - Unvisited planets pause and catch up, up to a cap, off the game clock, behind a loading
    screen.
  - Space physics runs inside the engine-free space sim, behind a narrow interface, with Box3D
    proposed pending the prototype.
- **"Open Questions":** "Space game genre" is replaced by the three questions still open above.
- **"Milestones":** a first Part B milestone, "First flight", is added after Milestone 4: launch,
  fly in the home system, land back. "Later milestones" is updated so the space game is no longer
  listed as unplanned.

## Verification

- `docs/game-plan.md` reads consistently with the decisions above, and nothing else in it
  contradicts them (the co-op fantasy, "one shared session").
- The prototype's findings (physics fit and flight style) are recorded in the next changeset
  before any phase 2 code is written.
