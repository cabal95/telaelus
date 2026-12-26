# Project: Telaelus

A 2.5D on-planet resource/factory game (Part A) that feeds a space exploration and combat game
(Part B), built in Godot 4.7 with C#. See [docs/game-plan.md](docs/game-plan.md) for the full
design, milestone roadmap, and architecture decisions.

## Development process (spec-driven)

We develop spec-first; the process is described in [docs/development.md](docs/development.md).
There are two kinds of spec:

- **Blueprints** (start at [docs/blueprints/INDEX.md](docs/blueprints/INDEX.md)) are the living,
  present-tense description of how each area works right now, and are authoritative for "what is".
  Consult the relevant blueprint before changing an area, and keep it accurate.
- **Changesets** (see [docs/changesets/INDEX.md](docs/changesets/INDEX.md)) are the units of
  change: a change is drafted as a changeset and approved before code is written; after
  implementing, update the affected blueprint(s) and move the changeset to `completed/` with its
  stamped prefix. One changeset per commit.

## Local tool paths

Tools run by name from `PATH` by default: `godot` (the Godot editor) and `godot_console` (its
console build). An optional, git-ignored `tools.json` at the repo root (copied from
`tools.template.json`) overrides any of them per machine.

- If `tools.json` exists and sets a tool (`godot.editor`, `godot.console`), use that value.
  Otherwise use the default command name.
- If a default command is not found, do NOT guess paths or search the filesystem for the tool.
  Tell the user to put it on `PATH` or set it in `tools.json`, then wait for them before
  continuing.

## Building and running (Godot C#)

`<godot.editor>` below means `godot`, or `godot.editor` from `tools.json` when that is set.

`src/` holds one folder per C# project, plus `src/asset-factory` (asset source and generators, not
a C# project; see [docs/asset-pipeline.md](docs/asset-pipeline.md)). The Godot project root is `src/Telaelus` (that is where
`project.godot` and `Telaelus.csproj` live), so Godot commands take `--path src/Telaelus`. The
simulation is a separate class library in `src/Telaelus.Sim`, referenced by `Telaelus.csproj`.
`Telaelus.slnx` at the repo root lists every project; building and testing need .NET SDK 10.0 or
later (`dotnet test` runs the xunit.v3 test projects on the Microsoft Testing Platform, chosen in
`global.json`), and each project targets net10.0.

- Build without the editor: `dotnet build Telaelus.slnx -c Debug`
- After adding a C# script or asset under `src/Telaelus`, run `<godot.editor> --headless --path
  src/Telaelus --import` (a headless project scan and import that quits in seconds) and commit the
  `.uid` files it creates with the script, so they do not appear later when the editor opens.
- Launching the game from the command line does not import; only the editor and the import
  command do. The integration tests and the stress script import first on their own. Before a run
  you start by hand (a scenario, the live channel, the splash or demo-save render) after a pull
  that adds or changes assets, run `<godot.editor> --headless --path src/Telaelus --import` (about
  2 s when nothing changed, so running it every time is fine).
- Asset factory tools (generator, `.glb` exporter, preview renderer) run in a private Python
  environment: `python src/asset-factory/setup_env.py` once per machine, then
  `src/asset-factory/.venv/Scripts/python src/asset-factory/tools/<tool>.py`. See
  [docs/asset-pipeline.md](docs/asset-pipeline.md). Every new or updated model ships with its
  kept preview in `src/asset-factory/previews/` (its own sheet, plus its family overview such as
  `items.png`), committed with the model; see "Kept previews" there.
- Run the sim unit tests: `dotnet test src/Telaelus.Sim.Tests` (engine-free; must pass before a
  changeset is stamped Implemented). Pick tests with `--filter-class` or `--filter-method` (for
  example `--filter-class "*TruckBalanceTests"`); see [docs/blueprints/testing.md](docs/blueprints/testing.md).
- Run the integration tests: `dotnet test src/Telaelus.Integration.Tests` (each JSON scenario in
  `src/Telaelus.Integration.Tests/Scenarios/` runs headless as its own test; must pass when a change
  touches presentation or input)
- Run one scenario windowed with screenshots: `<godot.editor> --path src/Telaelus --fixed-fps 30
  --resolution 1280x720 -- --scenario=<file> [--output=<dir>]` (relative paths resolve against
  the repo root; output defaults to `test-output/runs/<timestamp>-<name>/`; read the PNGs and
  `report.json` there). Add `--headless` for a state-only run. See
  [docs/blueprints/testing.md](docs/blueprints/testing.md) for the command list.
  Windowed runs (and the live control channel) always open a Godot window for a second or two and
  take focus. We found no way to hide it: `--headless` cannot render screenshots, `--no-window`,
  `--minimized` and off-screen `--position` are ignored or clamped, a hidden process launch still
  takes keyboard focus briefly, and the `no_focus` window setting leaves the window visible. Use
  `--headless` (state only) when you do not need pixels.
- Drive a running game live: start it in the background with `<godot.editor> --path src/Telaelus
  --fixed-fps 30 --resolution 1280x720 -- --control-port=7777 [--start-paused]`, poll
  `curl -s localhost:7777/status` until it answers, send scenario commands with
  `curl -s localhost:7777/commands -d '[{"press":"Key4"},{"wait":2},{"screenshot":"ghost"}]'`
  (open the returned screenshot paths to see the frame; use `pause` and `step` to go frame by
  frame), and finish with `curl -s -X POST localhost:7777/quit`.
- Open the editor: `<godot.editor> --editor --path src/Telaelus`
- Run the game: `<godot.editor> --path src/Telaelus` (it opens on the loading screen, then the main menu)
- Re-render the splash image after changing `src/Telaelus/scenes/Town.tscn`: `<godot.editor> --path
  src/Telaelus -- --render-splash` (windowed; writes `src/Telaelus/assets/ui/splash.png`)
- Render the planet look sheet after changing the planet maps, shaders, or palettes: `<godot.editor>
  --path src/Telaelus -- --render-planets` (windowed; writes `test-output/planets/<timestamp>.png`;
  keep a copy as `src/asset-factory/previews/planets/looks.png`)
- Rewrite the demo save after changing `src/Telaelus.Sim/Planets/Generation/DemoTown.cs`: `<godot.editor> --path
  src/Telaelus --resolution 1280x720 -- --write-demo-save` (windowed; writes
  `src/Telaelus/assets/saves/demo.save` and `demo.png`)
- Survey a world's fields around its spawn (biome mix and field counts per chunk; `--find` lists
  every field of a resource): `dotnet run --project src/Telaelus.Survey -- --save "Save 1"
  [--radius 2] [--find Quartz]` (or `--seed <n>`); `-- --rivers [--seeds 1-8] [--radius 5]`
  measures river lengths, joins, and ends instead. See
  [docs/blueprints/world-generation.md](docs/blueprints/world-generation.md).
- List a server seed's solar systems (id, name, planets, fields), or print one with each landable
  planet's world seed: `dotnet run --project src/Telaelus.Survey -- --seed <n> --systems [--ids
  0-19]` or `-- --seed <n> --system <id or name>`. Here `--seed` is the server seed a new game
  shows; the other survey modes and the bots take a planet's world seed.
- Draw a world's map around its spawn as a PNG (terrain, chunk lines, the spawn, and the fields of
  the deposits listed): `dotnet run --project src/Telaelus.Survey -- --seed <n> --map [--radius 2]
  [--fields "Crude Oil,Sand"] [--out <file.png>]` (`--radius 0` is the spawn chunk only; default
  output `test-output/maps/<timestamp>-seed<n>.png`). `--planet Ice` or `Barren` with `--seed` makes
  that kind of world. With `--save <name or path>` instead of
  `--seed`, the save's fog, buildings, and player are drawn too; add `--trail
  <run dir>/runs/<world>-<bot>.snapshots.jsonl` for a bot run's path.
- Work out what a goal costs from the definitions alone (buildings, research, items, and raw
  resources; default goal `launch`): `dotnet run --project src/Telaelus.Bots -- bom [--goal
  tier:2] [--prefer Charcoal] [--json]`. Run its tests with `dotnet test src/Telaelus.Bots.Tests`
  (engine-free; must pass before a changeset touching `src/Telaelus.Bots` is stamped). See
  [docs/blueprints/bots.md](docs/blueprints/bots.md).
- Check whether generated worlds can meet a goal from the fields in the bot's reach, without
  playing them (seconds; use it when tuning field frequency or amounts): `dotnet run --project
  src/Telaelus.Bots -- check [--seeds 1-24] [--goal launch] [--planet Ice]`. See "Pre-check" in
  [docs/blueprints/bots.md](docs/blueprints/bots.md).
- Play generated worlds headless with the planner bot and measure the playthroughs: `dotnet run
  --project src/Telaelus.Bots -c Release -- run [--seeds 1-24] [--bot-seeds 1] [--goal launch]
  [--label <name>] [--planet Ice] [--force]` (reports, each run's end state as a `.save`, and
  `summary.md` in `test-output/bots/<yyyyMMdd-HHmmss>-<label>/`; a world the pre-check finds
  unwinnable ends at once unless `--force`). See "Bot runs" in
  [docs/blueprints/bots.md](docs/blueprints/bots.md).
- Compare two bot batches (a row per run, totals, and milestones that moved): `dotnet run --project
  src/Telaelus.Bots -- compare <baseline dir> <run dir>`. Each run also writes a task log
  (`runs/<world>-<bot>.tasks.jsonl`, why the player does what it does) beside its snapshots.
- Measure a save's exploration the same way a bot run reports it (explored cells, farthest from the
  HQ, fields known per deposit): `dotnet run --project src/Telaelus.Bots -- explored --save "Save 1"`.
- Measure what the space AI costs after changing a behavior tree or the pilot (engine-free, each
  layer's microseconds per tick and the node visits): `dotnet run --project src/Telaelus.Bots -c
  Release -- ai-bench [--ships 30] [--seconds 120] [--armed] [--baseline <earlier .json>]` (writes
  `test-output/ai-bench/<timestamp>.json`; exit code 1 when a layer got more than 20% slower). In
  the game, F3 in space shows an AI line, and `--ai-timing` (after `--`) logs it a second to
  `test-output/ai-timing/`. See "The `ai-bench` command" in
  [docs/blueprints/bots.md](docs/blueprints/bots.md).
- Measure whether AI dogfights behave (wins, flips, dithering, stalemates, hit rates over many
  seeded fights, engine-free): `dotnet run --project src/Telaelus.Bots -c Release -- ai-arena
  [--teams 2v2] [--fights 200] [--seed 1] [--scout] [--set <name>=<value>] [--plain] [--trails] [--checks]
  [--baseline <earlier summary.json>] [--label <name>]` (writes `summary.md`, `summary.json`,
  `fights.jsonl`, and with `--trails` a PNG per fight to `test-output/arena/<timestamp>-<label>/`;
  `--set help` lists the AI numbers). Watch one fight in the game with the scenario command
  `spawnFight`. See "AI arena" in [docs/blueprints/bots.md](docs/blueprints/bots.md).
- Headless runtime check: `<godot.editor> --headless --path src/Telaelus --quit-after 20` (stderr
  should be empty on success)
- Export builds: `python ci/export.py setup` once (downloads the Godot editor and templates into
  `.ci-cache/`), then `python ci/export.py export [--platform windows|macos|all]` (zips in
  `dist/`). The GitHub workflow runs the same script; run it in Docker with `act push -j test`
  or `act workflow_dispatch -j export` (the repo's `.actrc` sets the image). See
  [docs/blueprints/builds.md](docs/blueprints/builds.md) and `ci/README.md`.

Avoid the headless editor `--build-solutions --quit` flow; it can hang after building. Prefer
`dotnet build` for compile checks.

## Architecture (keep this seam intact)

The simulation (`src/Telaelus.Sim`, its own project) is authoritative and free of Godot nodes,
advanced on a fixed-timestep clock. The presentation (`src/Telaelus/Presentation`) reads sim state and
mirrors it onto nodes. The project reference runs one way (the game references the sim), so the
compiler stops the sim from depending on presentation code. Keep game logic in the sim and rendering/input in the presentation. This separation is
what makes the planned co-op multiplayer feasible. See the "Architecture Posture" section of
[docs/game-plan.md](docs/game-plan.md).

Inside the sim, each folder is one namespace (enforced by IDE0130), and code any context can use
(the root, `Resources`) never names `Telaelus.Sim.Planets` (enforced by `SeamTests`). Planet code
goes under `Planets/`; see "Code layout" in
[docs/blueprints/simulation.md](docs/blueprints/simulation.md).

## Code style

Follow [docs/code-style.md](docs/code-style.md): Allman braces and braces on every control-flow
body (both enforced via analyzers in `.editorconfig`), and always-multi-line object initializers
(a hand-followed convention the editor cannot enforce).
