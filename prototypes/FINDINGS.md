# Space flight prototype: findings

Throwaway work on branch `prototype/space-flight`, never merged. What it showed feeds the next
changeset. Measured on the laptop (Windows 11 on ARM, 12 logical cores), 2026-12-19.

## .NET 10 under Godot 4.7.2

- Every project retargets from net8.0 to net10.0 with no other project changes. C# 14 brings one
  breaking change we hit twice: `field` is a keyword inside property accessors, so a pattern
  variable named `field` in an expression-bodied property no longer compiles
  (`Simulation.HarvestBlocked`, `PlannerBot.Deep` `Name`). Renaming the variable fixes it.
- Build: 0 warnings, 0 errors. Sim tests: 561 passed on net10.0.
- Godot 4.7.2 hosts the net10.0 game: the editor-built assembly's runtime config names net10.0,
  Godot finds hostfxr and runs it, and the headless check prints nothing on stderr.
- **Exports work on 4.7.2.** With the 4.7.2 .NET export templates installed (checksum checked
  against Godot's SHA512-SUMS), a Windows arm64 release export bundles its own .NET 10.0.16
  runtime (`coreclr.dll`, `hostfxr.dll`, a net10.0 runtime config) and `box3d.dll`, and runs the
  flight scene at 119 fps. No move to Godot 4.8 is needed.
- Release builds refuse a scene path on the command line ("compiled without support for path
  overrides"), so the prototype adds a `--space-flight` switch to `AppRoot`.
- A macOS export (universal) packs `libbox3d.dylib` for arm64 only: the x86_64 half has the .NET
  runtime but no Box3D library, so space would fail on an Intel Mac. Either build Box3D for
  osx-x64 ourselves or ship the macOS build for Apple Silicon only. The Mac build was not run
  (no Mac here).
- Both exports also carry the debug native build (`box3dd`), about 1 MB, which a release export
  should leave out.

## Box3D

- **Loads everywhere tried:** a console app, the xunit test host, and inside Godot 4.7.2 (editor
  run, windowed), on win-arm64, through the `Box3D` and `Box3D.LargeWorlds` NuGet packages
  (0.1.0.20261216). The packages carry native binaries for win-x64, win-arm64, osx-arm64,
  linux-x64 and more, but **not osx-x64**: Intel Macs would need a build of our own, or a macOS
  export limited to Apple Silicon.
- **Speed (single precision, 30 Hz ticks, 4 substeps, zero gravity, convex rocks colliding in a
  closed box):**

  | Rocks | 1 worker | 4 workers |
  |---|---|---|
  | 100 | 0.04 ms | 0.07 ms |
  | 1,000 | 0.41 ms | 0.27 ms |
  | 3,000 | 1.31 ms | 0.70 ms |

  A tick's budget is 33 ms, so physics cost is not a concern at these counts. Workers help only
  from about 1,000 bodies.
- **Several worlds:** two 1,000-body worlds stepped on two threads take 0.78 ms a tick against
  0.83 ms one after the other (at this size the thread handoff costs about what it saves).
  **Creating and destroying worlds is not thread-safe:** Box3D keeps worlds in a global table,
  and two tests creating worlds at once crashed the process with an access violation. A lock
  round create and destroy fixed it; stepping separate worlds in parallel is fine. The session
  layer must serialize world creation.
- **Precision:** a body drifting at 0.5 m/s for 10 s, its worst error from the straight line:

  | Distance from origin | Single precision | Double (`LargeWorlds`) |
  |---|---|---|
  | 0 | 0.00001 m | 0.0000003 m |
  | 1e3 m | 0.001 m | 0.0000003 m |
  | 1e4 m | 0.02 m | |
  | 1e5 m | 0.31 m | 0.0000003 m |
  | 1e6 m (1,000 km) | 5 m (never moved) | |
  | 1e7 m | 5 m (never moved) | 0.0000003 m |
  | 1e9 m | | 0.000005 m |
  | 1e11 m (two thirds of Earth to Sun) | | 0.001 m |

  Single precision is unusable past about 10 km without a floating origin. The double build is
  exact to about a million km and still millimetre-good at 1e11 m. Two spheres collide normally
  1e9 m out. Box3D's author puts its cost at about 3%. **Use `Box3D.LargeWorlds` and keep a
  whole system in one world**, with no floating origin in the sim.
- **Shapes and queries used:** convex hulls from a point cloud (`b3CreateHull`), boxes, spheres, a
  static triangle mesh (a torus station; mesh shapes only collide on static bodies), the closest
  ray cast (the ship's gun), forces, torques and impulses.
- **The C# API** is the C API one-to-one: `unsafe`, pointers to definition structs, `b3Vec3`,
  `b3Pos`, `b3Quat`. Mesh data must stay pinned for the shape's life. A thin wrapper of our own
  keeps all of this out of game rules, as the phase 2 direction planned.

## The flyable scene

- `godot --path src/Telaelus res://scenes/prototype/SpaceFlight.tscn` flies a ship in a field of
  400 rocks with a torus station, 1e8 m out on two axes (141,000 km from the origin), at 60 fps
  with physics at 0.9 ms a tick (the debug native build).
- The sim (`Telaelus.Sim.Space.FlightSim`) is engine-free: Box3D in double precision, 30 Hz,
  positions as doubles. The view (`Telaelus.Prototype.SpaceFlightView`) draws every body relative
  to the ship, so Godot's float transforms only ever hold small offsets, and interpolates between
  ticks.
- Flight assist on: each axis thrusts toward the asked speed (120 m/s, 300 with boost) and brakes
  to a stop with no input; turning holds the asked rate. Off: thrust and torque are raw
  (Newtonian). The wingman follows on a spring-damper toward a slot behind the ship, or holds.
- **Still to judge, by flying it:** assist on versus off, the turn rates, the chase camera, and
  whether a following wingman feels like a fleet (flight versus hybrid).
