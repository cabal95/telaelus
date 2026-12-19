# Godot runs from PATH, and the test tools import the project first

- Status: Implemented
- Id: 2612191530-godot-from-path-and-auto-import
- Depends-on: none

## Summary

Godot is run by name from `PATH` (`godot`, and `godot_console` for its console build) unless the
optional, git-ignored `tools.json` overrides it. Before the first scenario launches, the
integration tests and the stress script run Godot's headless `--import` once, so models and other
assets added or changed since this machine last imported are converted before any scenario needs
them. Commands run by hand get a note to do the same.

## Motivation

**Tool paths.** Every machine had to copy `tools.template.json` to `tools.json` and fill in the
Godot path before the integration tests or the stress script would run; without it they stopped
with setup instructions. With Godot on `PATH` as `godot` and `godot_console`, the common setup
needs no file, and `tools.json` is only for a machine that wants a different executable.

**Importing.** Godot converts each imported asset (a `.glb` model, a texture, a sound, a font) into
a file under `src/Telaelus/.godot/imported/`. That folder is git-ignored and built per machine; only
the `.import` file beside each asset, which names the converted file, is committed. Opening the
editor imports anything new, but launching the game from the command line does not, and that is
how the integration tests, the stress script, scenario runs, and the live channel all start it.

So after a pull that adds a model, the `.import` file is there but the converted file it names is
not. `ModelLibrary.Instance` throws "Model ... is missing or could not be loaded", the scene never
finishes setting up, and scenarios fail on symptoms far from the cause (`ui.topBar.items[1]`
missing, `ui.open` null). This happened after `2612141509-roads-as-cells` added the road quarter
pieces: 26 of 49 scenarios failed until `--import` ran, and all 49 passed after.

A written rule ("import after a pull that changes assets") depends on someone noticing which files
a pull touched. Importing when nothing changed costs about 1.8 s (three runs here: 1.81, 1.79,
1.81 s, nearly all of it Godot starting), against about a minute for the integration tests, so the
tools can simply always do it.

## Design

**Finding Godot.** The Godot editor command is, in order: the `GODOT_EDITOR` environment variable
(integration tests only, as CI sets it), `godot.editor` in `tools.json` at the repo root if the
file exists and sets it, then `godot`. The console build is `godot.console` in `tools.json`, else
`godot_console`. A missing `tools.json` is normal, not an error; if the command is not on `PATH`,
starting it fails with the operating system's "not found". `tools.template.json` stays as an
example override, and its note says to keep only the entries a machine wants to change.

**Integration tests.** `ScenarioTests` takes a class fixture that runs, once per test run and before
the first scenario: `<godot> --headless --log-file <temp file> --path src/Telaelus --import`, with
the same Godot command the scenarios use (`Paths.GodotEditor()`). It waits up to 5 minutes, which
leaves room for a first import on a fresh clone. If Godot exits non-zero or times out, the fixture
throws with the exit code (or the timeout) and the end of the log file, so every scenario fails
with that message instead of its own confusing one. The log file is used because the Windows
editor build prints nothing when its output is redirected (`ci/export.py` reads the log for the
same reason). `ScenarioSchemaTests` does not launch Godot and takes no fixture.

**Stress script.** `stress_scenarios.py` finds Godot as above (`tools.json`, then `godot`), and runs
the same import once after parsing its arguments and before starting the pool, printing a line
that it is importing. On failure it exits with the exit code and the end of the log.

**Commands run by hand.** Windowed and headless scenario runs, the live control channel, and the
splash and demo-save renders start the game directly, as before. CLAUDE.md and the testing
blueprint say to run `<godot.editor> --headless --path src/Telaelus --import` first after a pull
that adds or changes assets, and that it is cheap enough to run every time. `<godot.editor>` in the
docs means `godot`, or `godot.editor` from `tools.json` when that is set.

**Unchanged.** CI sets `GODOT_EDITOR` to the editor `ci/export.py setup` downloads, and keeps its
explicit `export.py import` step before the tests, so the import's log stays its own step in the
workflow; the fixture's import then finds nothing to do. The bots and the sim tests do not use
Godot.

## Code changes

- `src/Telaelus.Integration.Tests/Paths.cs`: `GodotEditor()` returns `"godot"` when neither
  `GODOT_EDITOR` nor `tools.json` gives a command, instead of throwing.
- `src/Telaelus.Integration.Tests/ProjectImport.cs` (new): the class fixture. Its constructor
  starts the import process as above, waits, and throws `InvalidOperationException` on a non-zero
  exit or timeout with the log's last lines.
- `src/Telaelus.Integration.Tests/ScenarioTests.cs`: implements `IClassFixture<ProjectImport>`
  and takes the fixture in its constructor (it holds no state the tests read; taking it is what
  makes xUnit run it first).
- `src/Telaelus.Integration.Tests/tools/stress_scenarios.py`: `godot_path()` falls back to
  `"godot"` when `tools.json` is missing or does not set `godot.editor`; a new
  `import_project(godot)` is called in `main` before the run pool starts.
- `tools.template.json`: its `_README` describes the file as an optional override of the `PATH`
  defaults.
- `CLAUDE.md`: "Local tool paths" describes the `PATH` defaults and the override, and says to tell
  the user to put a tool on `PATH` or set it in `tools.json` when the default is not found;
  "Building and running" defines `<godot.editor>` that way and adds the note on importing before
  runs started by hand, next to the existing `--import` line.
- `README.md`: "Getting started" says to put Godot on `PATH` as `godot` and `godot_console`, with
  `tools.json` for a different executable.
- `docs/asset-pipeline.md`: the Tools table gives Godot as `godot` on `PATH`, or `godot.editor` in
  `tools.json`.

## Blueprint updates

`docs/blueprints/testing.md`:

- **Integration tests:** the Godot path bullet reads: the `GODOT_EDITOR` environment variable, else
  `godot.editor` in `tools.json` at the repo root (found by walking up to `Telaelus.slnx`), else
  `godot` from `PATH`. A new bullet says the run first imports the project headless (once, before
  any scenario, about 2 s when nothing changed, up to 5 minutes allowed), and that an import
  failure fails every scenario with the import's exit and log.
- **Stress runs:** Godot is `godot.editor` from `tools.json` if set, else `godot` on `PATH`, and the
  script imports the project once before its runs.
- **Running a scenario:** a bullet that a run started by hand does not import, so after a pull
  that adds or changes assets, run `<godot.editor> --headless --path src/Telaelus --import` first.

## Verification

- With no `tools.json` and Godot on `PATH`, `dotnet test src/Telaelus.Integration.Tests` passes
  (99 tests: 49 scenarios and the schema checks), and the stress script's `godot_path()` returns
  `godot`. The sim tests pass (554).
- Stale cache: delete the converted files of one model family under `.godot/imported/` (for
  example `road_quarter_*`), run the integration tests, and they all pass; without the import
  they fail as described above.
- Import failure: point `GODOT_EDITOR` at a command that exits non-zero and confirm every scenario
  fails with the import's message.
- Override: a `tools.json` whose `godot.editor` names the full executable path is used by both the
  tests and the stress script.
- `python src/Telaelus.Integration.Tests/tools/stress_scenarios.py boot --runs 2` prints the import
  line and runs.
