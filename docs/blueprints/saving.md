# Saving and Loading

## Overview

A game can be saved and loaded. The sim writes its whole state to a versioned save and reads one
back, so a loaded game continues exactly as the saved one would have. Saves live in the player's
data folder as named saves plus two rotating autosaves. The main menu offers Continue and Load
Game (whose list starts with the demo); in a game, Escape opens the game menu (Resume, Save Game,
Load Game, Options, Main Menu, Quit).

## Current state

### What a save holds

- **The sim's whole state** (`Simulation.Save()` to a `SaveData`, `Simulation.Load(SaveData)`, and
  `Simulation.FromSave(SaveData)` for a new sim; `src/Telaelus.Sim/Planets/SaveData.cs` and
  `SimulationSave.cs`):
  - the world settings (kind, seed, planet, fog) and every generated chunk in full (its terrain,
    biome, feature, river flow, and explored layers as byte arrays), plus where the fog was last
    revealed from;
  - every field (id, type, map cell, motherlode, initial and current amount, the building working
    it, growing and time left) and the worked-out cells;
  - every building (id, type, level, what it has cost in all (`Paid`), anchor, facing, footprint width, enabled, the seconds left to build it or its upgrade (`BuildLeft`, 0 when built) and the level an upgrade under construction goes back to (`UpgradingFrom`), recipe and the waiting change, crafting
    queue (each order's recipe and items left; absent in older saves, an empty queue), hold
    (recipe and target; absent in older saves, Queue mode), input
    choices by recipe (an older save's by input alone belong to its recipe), fuel
    and output choices, Silo resource, output buffer (an older save's input buffer and fuel slot
    go to storage on load), the fuel burning and time
    left, cycle progress and the inputs it took, its worked fields and their progress (an older save's
    one current field loads as its type's worked field, with the building's progress), site, and plot, feeding state,
    and charge, and a Cargo Launcher's manifest, payload, and repeat setting (`Manifest`,
    `Payload`, `RepeatLaunch`; absent in older saves and when empty)). A Burner Generator saved before it grew to 4 x 4 (a width other than its own, or
    none) grows around its old center (its anchor one cell back on each axis) when every cell of
    the 4 x 4 can be built on; otherwise it is removed and its whole cost goes to storage (past a
    limit if need be), told to the player on the first step after the load;
  - every truck (id, Depot, bay, state, position, heading, cargo, target, timer, and its path with
    the point it is heading for), and the collectors trucks found unreachable (without when: a
    loaded entry waits a full retry delay);
  - the stockpile, discovered resources, ships launched and landed (`ShipsLanded`; 0 when absent),
    whether the planet is being scouted (`Scouting`, space.md; false when absent, so a planet in an
    older save keeps its base and one never landed on is scouted on its first landing), the time of day,
    research (active project, progress, paid fees, completed), road cells (`RoadCells`; an older
    save's 2 x 2 `RoadTiles` load as their four cells) and bridges, the player's
    position, the id counters, and the last capacity readings.
- **Amounts keep their order** (dictionaries are saved in insertion order), so a loaded game steps
  in the same order and continues identically.
- **Rebuilt on load:** who is online, the occupied-cell set, the explored count, and the network;
  the roads and the map raise their change events so every view redraws.
- **Not saved:** the player's held actions (harvesting, collecting by hand), which stop on load.
- **Chunks are saved in full,** not regenerated from the seed, so a save survives changes to the
  world generator.
- **The session's part** (`SaveFile.Session`, a `SessionSaveData`; a save without one loads on the
  planet): where the player is and which planet they are on or last were, where the ship launched
  from (the planet, and its Shipyard or Landing Pad), the session's ticks and when the player left
  each planet (for the catch-up on landing), the planet they started on, every other planet they
  have landed on (each its own sim's state, as the save's `Sim` holds the start planet's), what the
  ship's hold holds and the upgrades fitted to it, how many admin commands have run in the game
  (`AdminCommandsUsed`, chat.md; 0 in older saves), and the system's state (the server seed and its
  id, the ship in space, the dynamic rocks, every station and its storage, the station the ship is
  docked at, the ship's fuel and hull, every cargo pod with its goods, Fuel, and expiry, the system
  clock, and each patrol: on rails, or awake with each AI ship's body and blackboard, and every
  ship's hull and respawn time; bolts in flight are not saved). A loaded system continues from the
  same poses, but not bit-for-bit as the unsaved one would, since the physics contact cache is not
  saved. space.md has the detail.
- **The presentation's part:** the pinned resources, the camera's zoom, and the trainer's step
  (0-based, or null with the trainer off; a loaded save resumes it), as a JSON object beside the
  sim's.

### The format

- `SaveFormat` (`src/Telaelus.Sim/Saves/SaveFormat.cs`) writes a `SaveFile` as gzip-compressed JSON
  (`System.Text.Json`, enums by name): a `SaveHeader` (the save version, the game's version
  (`AppRoot.GameVersion`, the build's version from the git tags), the save time, play time in game
  seconds, the server seed, ships launched, and buildings), the sim's `SaveData` (the start planet),
  the session's `SessionSaveData`, and the presentation's object.
- **Versioned:** the header's `SaveVersion` is the save's version; a file without one is version 0
  (every save from before save versions, which had a `FormatVersion` instead, now ignored).
  `SaveFormat.Version` is 5 (two-level resource buildings), and the game and the demo writer write
  it. The version is read before anything else in the file, so a save naming something since removed
  is `Older` and not `Damaged`. A save
  that cannot be read is a `SaveFormatException` with a `Kind` (`SaveProblem`) and the reason shown:
  `Damaged`, "The save is damaged"; `Newer`, "Saved by a newer version"; `Older`, "Saved by an older
  version". Such a save is listed but cannot be loaded.
- **No migrations:** a change to the saved state that older saves cannot be read into raises
  `SaveFormat.Version`, and the older saves become `Older`; a change that only adds a field with a
  safe default (absent in older saves) keeps the version. A building whose placement rule changed
  is checked on load instead: a Water Wheel that no longer stands facing a river is removed with
  its whole cost refunded (buildings.md), and every other building loads as it was.
- **Outdated saves:** opening the load list (`SaveList.Open`, on the main menu's Load Game and the
  Load Game dialog) with any `Older` saves (`SaveEntry.Outdated`) asks in the list's confirmation
  row, "2 saves are from an older version and cannot be loaded. Delete them?": Delete removes them
  and their thumbnails (autosaves too), Keep dismisses it until the list is next opened. Continue
  loads the newest loadable save, so it never picks one.

### Where saves go

- `SaveStore` (presentation) keeps saves in `user://saves/` (Godot's per-user data folder,
  named after the project: `%APPDATA%\Godot\app_userdata\Telaelus\` on Windows;
  `SaveStore.Folder`): `<name>.save` and a `<name>.png` thumbnail beside it (320 x 180, the game as
  drawn; none headless).
- Writing goes to a temporary file that is then moved over the old one, so a crash mid-save never
  ruins the previous save.
- **Named saves:** the save dialog suggests the first free "Save n"; saving over an existing name
  asks first.
- **Autosaves:** every 5 game minutes of play by default (the Gameplay section's Autosave
  setting: Off, or every 2, 5, 10, or 15 minutes, options.md; `GameRoot.AutosaveSeconds`) into the older of
  `autosave-1` and `autosave-2`. Play time stops while the game menu or a save or load dialog is
  open, so autosaves never land then.
- `SaveStore.List()` lists every save newest first, with its header, or the reason it cannot be
  loaded.

### Loading

- `AppRoot.LoadGame(name)` reads the save (returning the problem when it cannot), frees the menu or
  the game in play, and shows the loading screen with the save's thumbnail behind the band for
  `AppRoot.LoadFrames` (2) frames, then creates a `GameRoot` from the save: the sim from
  `Simulation.FromSave`, the views built over it, the pins and zoom applied, and the play time
  carried on.
- A failed load shows its reason: on the main menu's save list, or on the game menu's status line.
- No unlocked-building list is saved: the unlocked tier comes from the research (research.md). An
  older save's list is ignored, so it loads at the tier its research gives; buildings it has above
  that tier keep working, but no more can be placed.

### The demo save

- **What it is:** a working mining town shipped inside the game (`AppRoot.DemoSavePath`,
  `res://assets/saves/demo.save`, with `demo.png` as its thumbnail), written at the current save
  version. It is the first row of the main menu's Load Game list, "Demo", with `demo.png` (read
  as an image, `AppRoot.DemoThumbnail`) and the note "A built town to look around"; Load on it
  loads it (`AppRoot.LoadDemo`) the way the list loads a save, and Delete is disabled for it. Saving it makes a named save, so the demo
  never changes. The export presets include `assets/saves/*.save`, since Godot leaves out files it
  does not import.
- **The town** (`DemoTown`, in the sim): on generated world `DemoTown.Seed`, the world's fields
  within 18 map cells of the spawn are cleared and the town's own placed, then its buildings are
  bought and placed as a player would (each cost put in the stockpile first), waiting out their
  construction (and its Deep Mine's) before its orders and trucks. It first researches
  Steel Works, Cement, and Deep Mining (their fees paid the same way, the work done at once), and its Mine
  on the Iron Ore is upgraded to a Deep Mine in place, its price paid the same way. It has:
  - a Deep Mine (a level 2 Mine) and three Mines on Iron Ore, the Deep Mine powered by a Burner
    Generator;
  - Mines on Copper Ore and Coal, and a Lumber Camp;
  - five Smelters (four on Iron, one on Copper) and a Charcoal Kiln (a level 1 Kiln);
  - a Depot with its four trucks, a Stockyard and three Warehouses, a Research Lab on Material
    Transfer, one Small Hub (the HQ's coverage reaches nearly all of it), and a road along the
    spawn's row.

  A Stone field is left for gathering by hand.
  The builder explores the ground by walking the player over it first.
- **Balanced to keep running:** each hauled resource is used about as fast as it is mined, so the
  trucks never wait on full storage. Material Transfer finishes about 15 minutes after loading; the
  Smelters' Iron and Copper fill storage at about 35 minutes.
- **Made by running** `DemoTown.Create()` (built, then run `DemoTown.RunSeconds`, 300 game seconds,
  from a time of day that ends near midday). `--write-demo-save` (presentation.md) opens that as a
  game with the town's resources pinned and the camera at its widest, and saves it. Re-run it
  when the town should change; a newer save format migrates it like any save.

### Unsaved progress

- `GameRoot.PlayTime` counts game seconds played (it stops while the game stands still);
  `HasUnsavedProgress` is true when more than a second has passed since the last save or load (a
  new game starts at none). Main Menu, Quit, and loading another save ask first when there is
  unsaved progress ("Unsaved progress will be lost.").

## Related

- simulation.md (the sim the save captures), presentation.md (the app's stages, the main menu),
  ui-style.md (the game menu and the save and load dialogs), testing.md (`SaveTests`, the
  `saveGame`, `loadGame`, and `loadDemo` commands, the `save-load` and `demo` scenarios,
  `DemoTownTests`).
