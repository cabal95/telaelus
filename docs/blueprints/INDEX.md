# Blueprints

A blueprint is a living description of the current state of one area of the project: how it works
and the decisions behind it, right now. Blueprints are present tense with no history, and they
change only through changesets. (The process is described in ../development.md.)

Read this index to find the right area, then open that blueprint for the detail.

## Areas

- **[simulation.md](simulation.md)** - The authoritative simulation framework: the fixed-timestep
  loop and clock, the intent-and-command input seam, the two-level grid (fine cells and map
  cells), and the multiplayer-ready architecture posture.
- **[world-generation.md](world-generation.md)** - Chunks, bounded and generated worlds, and the
  generator: planet weights, climate-driven biome regions, terrain patches, mountain ranges,
  rivers, deposits, the spawn, and determinism.
- **[terrain.md](terrain.md)** - The per-map-cell layers (terrain types and their rules, biomes,
  and mountain and river features with river flow and channels), the walk and build rules, the
  fixed test layout, and tile rendering with priority transitions.
- **[resources.md](resources.md)** - Resource types, the map-cell resource fields and their
  depletion stages, the global stockpile, hand-harvesting, and field rendering.
- **[buildings.md](buildings.md)** - Building types, footprints, and recipes, anchor and facing
  placement, extractor work areas, the production chain, the ship launch and relaunch, and the
  build UI.
- **[space.md](space.md)** - Which solar system it is and its name, where a player starts, the
  session that owns the planets and the system, the system's sim and bodies, Box3D physics, the ship
  and its flight-assist model, the landing zone, space saves, and the space views, cameras, HUD, and
  controls.
- **[research.md](research.md)** - Global research: projects, fees, prerequisites, progress in
  game time, research speed from Research Labs, Material Transfer's effect, and the research tree.
- **[saving.md](saving.md)** - Saving and loading: what a save holds, the versioned gzip JSON
  format, where saves go (named saves, two rotating autosaves, thumbnails), loading, and unsaved
  progress.
- **[input.md](input.md)** - The input actions: every key and mouse button as a named action
  with its context and default bindings, how code reads them, the labels text uses for keys, and
  the check that keeps keys out of the code.
- **[options.md](options.md)** - The Options screen and the player's settings: where it opens,
  its four sections, every setting with its default, range, and effect, and how the settings are
  kept and applied.
- **[chat.md](chat.md)** - The chat line and log, `/` commands and their names, the admin
  check, and the admin command list.
- **[player.md](player.md)** - The player's simulation state and movement, camera-relative input,
  and the on-screen character and follow camera.
- **[presentation.md](presentation.md)** - The presentation layer: the frame loop and view-sync
  pattern, the views, the asset and model pipeline, and the renderer.
- **[art-style.md](art-style.md)** - How every asset looks and is built: the low-poly flat-color
  look, the view assets are judged from, the shared palette, scale, ground levels and cell-model
  rules, variants, sources, and naming.
- **[ui-style.md](ui-style.md)** - How on-screen UI looks and behaves: the color and size
  tokens and shared theme, the UI scale, the three kinds of UI (modals, panels, and overlays) and
  their layers and
  input rules, and the shared buttons, cells, tooltips, and building pictures.
- **[testing.md](testing.md)** - The engine-free sim unit tests and the seam check, JSON
  scenarios (commands, snapshot, running, output), the headless integration tests, and the live
  control channel with pause and frame stepping.
- **[bots.md](bots.md)** - Engine-free balance tooling: goals, who makes what, and the bill of
  materials that works out from the definitions what a goal costs in buildings, research, items,
  and raw resources.
- **[builds.md](builds.md)** - Exported builds: the Windows and macOS presets, signing, the
  `ci/export.py` script, the GitHub Actions workflow and its artifacts, and running it locally.

## Adding a blueprint

Copy the template below to `docs/blueprints/<area>.md`, fill it in, and add a line for it under
Areas.

```markdown
# <Area> Blueprint

## Overview

What this area is and its role in the game.

## Current state

The authoritative description of how it works today: types, data, behavior, and key values.

## Related

Links to related blueprints.
```
