# Presentation Blueprint

## Overview

The presentation renders the simulation and routes input to it. It owns the Godot scene tree and
reads simulation state each frame; it holds no game logic. Keeping this seam is what makes the
planned multiplayer feasible.

## Current state

### Entry point and the frame loop

- **The app's stages.** The main scene (`src/Telaelus/scenes/App.tscn`) has a single root node running
  `AppRoot`, which owns the stages (`AppRoot.Stage`: Loading, Menu, Game). Godot's own boot splash
  (project settings) is the same splash image, full size, so the window shows the town from the
  first frame.
  - **Loading** (`LoadingScreen`, a `UiLayer`): the splash image (`assets/ui/splash.png`) covering
    the window, cropped and never stretched, over the panel-dark background; a dark band along the
    bottom 84 units with "Loading" (`TitleSize`) and a progress bar under it, centered. Meanwhile
    `AppRoot` loads every `.glb` under `assets/models/` once into `ModelLibrary`'s cache
    (`ModelLibrary.Preload`, 24 a frame) and creates the shared pictures, `ResourceIcons`,
    `BuildingPictures`, and `FieldPictures`, which draw on the picture stage. Progress is half the
    models loaded and half the three pictures ready (`LoadingProgress`); headless runs draw no
    pictures. At the end the menu replaces it.
  - **Menu** (`MainMenu`): the town scene (`scenes/Town.tscn`) instanced live, through its own
    camera, and over it a `UiLayer` covering the whole window that blurs and darkens a little what is
    behind it (`assets/ui/blur.gdshader`: the screen texture at mip 2.5, mixed 27.5% toward the panel
    tint). At the left, 48 units in: the title ("Telaelus", twice `TitleSize`) and at most five
    buttons, 44 units tall, left aligned, `BodySize` + 4, as one block centered in the height
    between the window's top and the version line (`MainMenu.VersionBand` 48), so it fits a window
    down to about 420 units tall: **Continue** (shown when there is a loadable save; it loads the
    newest), **New Game** (Enter does the same; it shows the start choice below), **Load Game**
    (disabled only when the list below has no row, which with the demo in the game never happens;
    it shows the save list (`SaveList` with `IncludeDemo`, as in the load dialog) under a "Load
    Game" title in place of the buttons, with Back; its first row is **Demo**, with `demo.png` and
    the note "A built town to look around", which loads the demo save (saving.md) and is never
    deleted), **Options** (shows the Options screen in place of the buttons, options.md), and
    **Quit**. Escape on the start choice, the list, or Options goes back to the buttons, and does
    nothing on the buttons. The panels are found by scenario UI commands through the menu's own
    `IUiControls` (`MainMenu.Controls`, `mainMenu/<Button>`, `mainMenu/start/<Button>`,
    `mainMenu/load/...`, and the Options screen's `options/...`), as a game's are through its
    `DialogHost`.
  - **The start choice** (so work on the ship never has to start from nothing on the planet): New
    Game shows, in place of the buttons as Load Game shows its list, a "New Game" title and **On the
    planet** (Enter picks it), **In space**, **Learn to Play** (a new game on the planet with the
    trainer running from its first step, without the question), and **Back**. Either starts a new
    game (`AppRoot.NewGame(seed, start:)` with a `GameStart`), at the default rule's start point for
    the server seed (space.md, `StartRules`); In space starts with the ship at the launch point over
    a new world with no base and one Outpost Kit in the hold (space.md, `Session.New`). The command
    line's `--start=space` (`AppRoot.ReadStart`) does the same for a new game started without a
    choice (a scenario's `newGame`, or the live channel). Learn to Play starts on the planet;
    Continue and Load Game (the demo too) start where the save is. The game's version sits in the
    bottom-left corner, `BodySize` in `TextDim` (`AppRoot.VersionLabel`): "v0.2.0" for a release,
    "v0.2.1-dev.5 (3b42f27)" for a development build. `AppRoot.GameVersion` ("0.2.1-dev.5") and
    `AppRoot.GameCommit` ("3b42f27") are read once from the game assembly's informational version,
    which the build stamps from the git tags (builds.md).
  - **Game:** New Game (`AppRoot.NewGame(seed)`) frees the menu, or a game already in play, and
    creates a `GameRoot` with a new world (`--seed=<n>`, else the scenario seed for a scenario run,
    else random; `AppRoot.ReadSeed`), handing it the shared pictures (`GameRoot.Initialize`), and
    raises `GameStarted`. Loading a save (`AppRoot.LoadGame`) shows the loading screen over the
    save's thumbnail for two frames and then creates the `GameRoot` from it (saving.md). Escape in a
    game opens the game menu (ui-style.md), whose Main Menu (`AppRoot.ReturnToMenu`) frees the game
    and shows the menu again.
- **The town scene** (`scenes/Town.tscn`, script `TownLife`): ground cells, a straight river with a
  Water Wheel on its east bank facing it, a road across it on a bridge, a handful of buildings, trees and ore, the character, a
  truck on a road loop (`TruckRoute`, a `Path3D`, with a `PathFollow3D`), a camera at the game's angle
  (orthographic, size 58), the sun, and an environment as the game's. Its starting layout was
  written by `src/asset-factory/tools/town_layout.py`; it is meant to be arranged by hand in the
  editor from there. While `TownLife.Alive` the truck drives the loop unhurried (4 units a second, a
  third of a truck's road speed) and the light follows a clock at the game's pace from mid-morning (`DayLight`); not
  alive, it holds midday with the truck at the loop's start.
- **The splash image:** `<godot.editor> --path src/Telaelus -- --render-splash` (windowed) renders the
  town, not alive, in a 1920 x 1080 viewport, waits six frames, saves `assets/ui/splash.png`, and
  quits (`SplashRenderer`). Re-run it after changing the town; the image is committed.
- **The demo save:** `<godot.editor> --path src/Telaelus -- --write-demo-save` (windowed) loads as
  usual, then opens the demo town as a game, lets it draw for 30 frames, writes
  `assets/saves/demo.save` and its thumbnail, and quits (`DemoSaveWriter`; saving.md).
- `GameRoot` (one per game) builds the world in code and owns the `Session` (the planets'
  `Simulation`s and the `StarSystem`; space.md) and the `SimClock`. `GameRoot.Sim` is
  the `Simulation` of the planet the player is on or was last on.
- Each `_Process(delta)`: read input (through the input actions, input.md) into `PlayerIntent` (camera-relative move, held `harvest`)
  or, in space, `ShipIntent` (space.md, "Controls"), advance the clock and step the session (which
  steps only the context the player is in), then sync the views of that context from read-only
  simulation state. `_UnhandledInput` handles the planet's actions (zoom, the panels, the
  overlays) and the flight actions in space.
- **Two contexts.** On the planet the planet's views and UI show; in space they are hidden, not
  synced, and not processed (no planet node reads the planet sim, which a landing's catch-up steps
  on another thread), and the space view and its HUD show instead (`SpaceView`, `FlightHud`;
  space.md) with the space environment swapped in. The planet's notifications are covered and held in space, so a
  launch's toast waits for the landing. A launch or a landing (`Session.Happened`) closes any open
  panel, cancels build mode, switches the context, and fades in from black over 0.6 s
  (`ScreenFade`). On landing the planet's nodes show again as they were left, and the camera goes
  to the character. The Shipyard's Launch button launches through the session
  (`BuildingDetail.LaunchShip`). In space L docks at a station's berth (switching to the outside
  view) and undocks when docked, else lands (`GameRoot.DockOrLand`); the station's panel
  (`StationPanel`) opens as the ship comes to rest docked and closes as it undocks (space.md,
  "Stations and docking").
- **Landing and the catch-up.** L (and the scenario command `land`) lands through `GameRoot.Land`.
  When the planet owes a catch-up (space.md), `GameRoot` runs `Session.CatchUp` on a background
  task (`CatchingUp`):
  - The screen holds black (`ScreenFade.Hold`), the mouse is freed, and the game takes no input:
    nothing steps, no dialog opens, nothing saves.
  - The planet's toast handler is detached, so the catch-up's events go only to its report.
  - After 0.2 s a `LoadingScreen` titled "Landing" shows over the last space frame, its bar
    following the catch-up.
  - When the task is done, on the main thread, the landing finishes as any landing does (the
    fade in from black).
  - If the catch-up was 1 minute of game time or more (`SummaryAfterTicks`), the summary opens
    once the fade is over.
  - Leaving the game waits for a running catch-up before the session is disposed.
- **"While you were away"** (`AwaySummary`, a modal that stands the game still; Close, Enter, or
  Escape closes it) shows what the catch-up changed, never how long the player was away:
  - Under "Stock", each resource's change as its icon, name, and "+340" (`Good`) or "-120"
    (`Short`), from `AwayReport.StockChanges`: at most 10 rows, then "and N more".
  - Under "What happened", the lines the notifications would have shown (`NotificationText.For`),
    each with its icon.
  - With neither: "Nothing changed while you were away." Toasts from before the launch, held in
    space, show as usual after it.
- `GameRoot` exposes the sim, session, space view, camera, build controller, and field views read-only for the testing
  code. `AppRoot` attaches a `ScenarioRunner` when the command line has `--scenario`, or a
  `ControlChannel` when it has `--control-port` (debug builds only, processed after the game each
  frame; see
  testing.md). Both run with `ProcessMode.Always` so they keep working while the scene tree is
  paused; every other game node pauses.

### Views

`GameRoot` creates and syncs these presentation nodes, each reading simulation state:

- `TerrainView` (the terrain in **render tiles** of 16 x 16 map cells: each frame it builds the
  missing tiles over the camera's view and the area within 48 units of the player, plus a one-tile
  margin, and frees tiles two tiles outside that range; in a generated world a tile is built only
  once every chunk it reads is generated, so drawing never generates. A tile is
  `TerrainTileView`: every cell's terrain placements grouped into one `MultiMeshInstance3D` per
  model, which Godot skips when the tile is off screen. The sim's `MapChanged` marks the view
  dirty, and every tile is rebuilt on the next frame; the sim's `CellsRevealed` rebuilds only the
  tiles holding the newly explored cells (and the tiles beside them whose fog border includes
  them); it processes while paused. A tile draws only its explored cells. In a world with fog,
  where a tile or its one-cell border has unexplored cells, it also gets a `FogOverlay`: a quad 0.2 above the ground
  over the whole tile, with a mask texture of one texel per map cell (plus the border) sampled
  with linear filtering through a small shader, in near-black (the UI's panel color). It is
  opaque over unexplored cells and fades out across the outer half of the explored cells beside
  them, for a soft edge; a solid plane of the same color 3 units below the ground covers the tile
  too, so where the blend thins around an unexplored cell's corner, darkness shows rather than the
  background. A fully explored tile has neither. `TileCount` and
  `ViewArea` report what is built and the ground area in range. Measured walking a generated
  world at the widest zoom: about 25 to 30 tiles built, about 330,000 triangles and 870 draw calls
  a frame (most draw calls are resource field models), terrain work under 0.2 ms a frame, and
  about 60 ms on the first frame, which builds every tile at once; tiles of 8 cells drew half the
  triangles with twice the tiles, and tiles of 32 cells drew twice the triangles and doubled the
  first frame),
  `ResourceFieldViews` (resource field models batched per render tile: for every terrain tile
  built, a `FieldTileView` draws the visible slots of the fields in that tile as one multimesh per
  model, casting shadows; a tile's batch is rebuilt when a field in it is added, removed, or
  changes stage, and freed with the terrain tile; it reports each field's visible model count, its
  stage while its tile is built; fields in unexplored cells are left out),
  `BuildingViews` (footprint-sized building boxes, created and freed as buildings appear and are
  removed, swapped when a building goes up a level; `GameRoot` passes only the buildings on
  explored cells; while a building or its upgrade builds, its `ConstructionView` stands in its
  place, see Construction scenes below), `TruckViews` (a truck model
  per truck, placed at its sim position each frame and turned smoothly toward its heading, with the
  carried resource's item model on its bed, at 0.7 scale, while loaded), `RoadViews` (rebuilt
  when `RoadVersion` changes: each road cell drawn as four quarter pieces from
  `assets/models/infrastructure/`, each picked from the cells beside its two outer edges and the
  one diagonal to it, with bridge cells counting as road (`QuarterPiece`: open when all three are
  paved, an inside corner's notch when only the diagonal is not, an edge's verge along the side
  that is not, a rounded outer corner when neither side is), turned in quarter turns, all drawn
  with one multimesh per piece, and pebbles on about a third of the cells at spots fixed by the
  cell; each bridge tile a deck along its span, its end tiles a ramp turned with its low end to
  the land, and every other tile a pier), `SiteViews` (a marker on
  each explored worked-out cell with no field or building on it, `worked_out_oil` for Crude Oil and
  `worked_out_pit` otherwise; and each explored motherlode as `motherlode_base` with twelve of its
  yields' field models round its ring, shared out by its shares, at 1.3 scale),
  `DisplayStandViews` (a `display_stand` at the middle of the front edge, 0.4 inside the footprint
  and turned with the building, on every building with a choice of output: a processor with more
  than one recipe, a Quarry, or a building on a motherlode; it carries the item model of what the
  building makes (`DisplayedOutput`: the running recipe's output, the waiting one's once a change
  is chosen, or the collector's output; nothing while switched off) at 0.7 scale, turning slowly;
  and on every Shipyard's pad the ship as storage holds its parts: `ship_engine` once there is an
  Engine, a `ship_hull_ring` per Hull Section up to four stacked on it, and `ship_nose` once there
  is a Control Module), `PodLiftoffs` (on a Cargo Launcher's `CargoLaunched` or
  `StationCoreLaunched`, a `cargo_pod` lifts off where the launcher's pod stands, on a short
  unshaded flame, rising 70 units as the square of the time over 3 s, then is gone; only a
  picture: the payload arrived at once), `PlayerView` (the character), `CameraRig` (the orthographic follow camera, with
  `ZoomTo` for a direct size; attached it follows the player, a drag detaches it, and
  `ReturnToPlayer` slides or jumps it back; see player.md),
  `BuildController` (build-mode selection and rotation, the footprint ghost, the extractor
  work-area disc and field highlights, and the place command; it ignores buildings and fields in
  unexplored cells under the pointer), and the screen UI (below).

### Screen UI

The kinds of UI (modals, panels, overlays), their look, layers, and input rules are in
ui-style.md. There is no text HUD; the screen holds:

- **The chat** (`ChatView`, chat.md), over the planet and space views alike: the log and, opened
  with Enter or `/`, the chat line with its completion list, in the bottom-right corner. While the line is open the world reads no polled keys
  (`worldInput`).

- **Top bar** (`TopBar`, always shown): the pinned resources (`ResourcePins`, saved with the game;
  at most 8, `ResourcePins.Max`, kept in table order; none at start: a new game pins what it
  discovered around the HQ, in table order, and each later first discovery pins itself while the
  bar has room (`AutoPin`, from the sim's `Discovered` events); Water can never be pinned,
  `ResourcePins.CanPin`, and a loaded save's pins drop it and keep at most 8), each as its icon and
  its amount alone (`TopBar.PinText`), in `Danger` when storage has no room for another unit and
  dim while it has no storage at all (`TopBar.PinColor`), with a tooltip of its name, amount, and
  limit ("Wood 45 / 100", `HudOverlay.StorageText`). Then the clock
  (the `icons/sun` icon while there is daylight, from first light to dark, else `icons/moon`, and the hour of a 24-hour day,
  "14:00"), then each capacity in `CapacityType` order (Power, Water), shown only once the
  network has any supply or demand of it (or, for Power, a Battery Bank): its icon (the
  `icons/power` bolt, or the Water item's icon) and demand over supply ("45 / 100", or
  "Blackout:" before the icon), in normal text, `Warning` in a brownout, or `Danger` in a blackout,
  with a name tooltip; and once there is a Battery Bank, what the banks hold (the Battery item's
  icon and "3200 / 9000", `Warning` while discharging). Pinning or unpinning rebuilds the pins. The
  ship launch is not on the bar: it is the Shipyard's panel's.
- **Hint overlay** (`HintOverlay`): below the top bar, the E key's action with the resource's
  icon and a progress bar toward the next unit: "[E] Harvest Wood" while a hand-harvestable field is
  the target, "[E] Collect Iron Ore (12)" (units of the first type in the output buffer, with "+1 more" for
  each further type: "[E] Collect Stone (5) +1 more") while a building is; while storage has no room for the
  resource, "Storage full" in `Warning` replaces the bar.
- **Notifications** (`Notifications`, look in ui-style.md): `GameRoot` collects the sim's
  `Happened` events and, once a frame, turns them into toasts (`NotificationText`): a resource
  discovered for the first time (brief, its icon, "Discovered: Coal", and what can work it, "A
  Mine or a Deep Mine can work it", or no detail when nothing extracts it); a research project
  complete (lasting, the project's icon, "Research complete: Material Transfer", its description),
  and for a tier's unlock project a second lasting toast after it (its icon, "Tier 2 buildings and
  research are now available", "[B] to build"); a
  capacity in blackout (lasting, its icon, "Blackout: Water", "Demand 2 over supply 0"); a ship
  launched (lasting, the Shipyard's picture, "Ship launched", "Ships launched: 2"); a station
  deployed (lasting, the Station Core's icon, "Station deployed", what to do with it); an
  outpost founded from a kit (lasting, the Outpost Kit's icon, "Outpost founded", its stock,
  space.md); cargo
  launched (brief, the Cargo Launcher's picture, "Cargo launched to the station", "Station: 63
  Cargo free"); buildings a
  load removed (lasting, their picture, "Water Wheels removed: 2", "They now stand beside a river,
  facing it. Their cost was refunded.", raised on the first step after the load). A frame's
  discoveries merge into one toast ("Discovered: Coal, Sulfur", the first one's icon, no detail). A new
  world and a load notify nothing. `GameRoot` sets `Notifications.Covered` while a modal is open,
  hiding the stack and holding its timers (ui-style.md), and `Notifications.Top`, where the stack
  starts: `Gap` under the minimap while it shows (`Minimap.Bottom`), else `Gap` under the top bar;
  when it changes the toasts slide to their new places.
- **Trainer** (`Trainer`): teaches the controls and the opening, one step at a time on the step
  card (ui-style.md). Each step is done by doing it and reads "Done" for a second before the next;
  a step already done when it comes up completes at once. The steps (`TrainerStep`: text, hint,
  when it is done, where the pointer ring goes) are one table, written for the keyboard and mouse
  as below, or with a controller in use in its own wording (steps 1 to 3, 9, and 10; input.md) and
  rewritten when the device changes; key names come from the actions' labels ("[X]" for harvest
  with a controller):
  1. "Right-click the ground to walk there." (the player has walked 4 units)
  2. "Drag with the right mouse button to look around." (the camera is detached 8 units from the
     player)
  3. "Scroll the mouse wheel to zoom in and out." (the zoom has gone both ways)
  4. "Press [Space] to bring the view back to you." (the camera follows again)
  5. "Find some trees, walk to them, and hold [E] to gather Wood." (hint "Walking uncovers the map.
     Gather 15 to build the Lumber Camp."; done when the Lumber Camp is affordable; the ring on the
     nearest explored Wood field)
  6. "Press [I] to see what you have." (the inventory is open)
  7. "Press [B] and choose the Lumber Camp." (build mode with it)
  8. "Press [R] to turn it." (its facing has changed)
  9. "Left-click near the trees to place it." (a Lumber Camp stands; the ring on the Wood)
  10. "Click the Lumber Camp to see what it is doing." (its panel is open; the ring on the camp)
  11. "Its Wood waits in the camp. Stand by it and hold [E] to collect it." (Wood collected from a
      Lumber Camp by hand; the ring on the camp)
  12. "Press [N] to show the network." (the network overlay shows)
  13. "Press [T] to see research, then [Esc] for the game menu." (the game menu opens after the
      research tree has been open)

  After the last it ends with a lasting toast, "Trainer complete". Its counters (distance walked,
  zoom directions, the facing, Wood collected, research seen) start with each step and are not
  saved. It is presentation only: it reads the sim, the camera, the build controller, the network
  overlay, and the open dialog.
- **Starting the trainer:** the first New Game on a machine asks "Learn to play?" (Start trainer /
  Skip) once the game opens (`GameRoot.AskTrainer`, set by `AppRoot` when no save is loading and
  the Gameplay setting "Ask about the trainer on a new game" is on (options.md); asking turns it
  off, and a player can turn it on again in Options). New Game's Learn to Play starts a new game
  with it on its first step (`AppRoot.NewGame(seed, trainer: true)`, `GameRoot.StartTrainer`),
  never asking, and turns the setting off too. Stopping it asks "Stop the trainer? Learn to Play on
  the main menu starts it again." Test runs (`--scenario=` or `--control-port=`) never ask.
- **Settings** (options.md): `UserSettings.Current` holds the player's settings, loaded once from
  `user://settings.cfg`; `UserSettings.Set` saves a change and raises `Changed`, which each part
  applies at once. `SettingsEffects` (started by `AppRoot`) applies the display (window mode, size,
  place), the render scale, vsync and the frame cap, the UI scale (`UiTheme.ScaleSetting`), and the
  shadows; `GameRoot` applies the flight stick, the controls line, the camera zoom, autosave, and
  pausing in the background (`GameRoot.Backgrounded`, set by `AppRoot` when the window loses focus,
  which stands the game still as the game menu does); `AppRoot` keeps the window's size and place
  when it closes. Test runs start from the defaults and never write the file; a headless run reads
  it and never writes it.
- **Minimap** (`Minimap`, look in ui-style.md): a disc in the top-right corner, under the top
  bar, showing the
  explored world around the camera's ground point (`CameraRig.GroundCenter`), turned to match the
  screen: the rotation comes from `CameraRig.Offset` (`CameraRig.ScreenTurn`), so the direction
  the camera looks along the ground points up and screen right is +x, -z. Its scale is 1, 2, or 4
  UI units per map cell (`Minimap.Scales`; 2 at start, 128 map cells across the disc).
  - Each explored map cell shows its field's deposit color (a motherlode on all four of its
    cells), else its feature's (mountain or river), else its terrain's (`MinimapColors`); a
    worked-out field shows its terrain. Unexplored cells, and chunks not yet generated, are dark.
    Over the cells: the main view's ground footprint (`CameraRig.GroundCorners`) as an outline,
    the HQ as a square, and the player as a dot. Buildings are not drawn.
  - Each generated chunk is one 64 x 64 image, a pixel per map cell, shown with nearest
    filtering. A chunk is painted when it first comes into the disc and repainted when cells in
    it are revealed (`CellsRevealed`), when a chunk is generated, or when its fields change (the
    minimap compares each chunk's fields once a second, so a worked-out field can take up to a
    second to show). A debug change to the map (`MapChanged`) drops every image.
  - It is clipped to the disc by geometry: each chunk is drawn as its quad cut to a 96-sided
    polygon of the disc (`Geometry2D.IntersectPolygons`, with UVs mapped back to the chunk), the
    view outline is cut the same way, and a marker outside the disc is not drawn. It does not use
    Godot's clip-children mask, which renders through an offscreen buffer that some GPUs garble in
    a window wider than 2048 pixels.
  - A left press on the disc moves the camera to the ground point under the pointer
    (`CameraRig.CenterOn`: detached, kept inside the explored bounds as a drag is) and, while the
    button is held, the camera follows the pointer; for the drag the map holds the center it had
    at the press, so the point under the pointer is the point the camera goes to. Space brings the
    camera back as usual. The wheel over the disc steps the scale (down zooms out) and never
    zooms the camera. A right click or Ctrl + left click on it does nothing (no walk). The disc
    takes the mouse inside its circle only; its square's corners belong to the world.
  - M shows or hides it (unless a modal is open); it is hidden under a modal and stays beside a
    panel. Whether it is shown and its scale are saved in the save's presentation part
    (`"minimap": { "shown", "scale" }`); a new game, or a save without the entry, shows it at 2.
- **Debug overlay** (`DebugOverlay`, F3, hidden at start): the world line for exploring (for
  example `seed 1234   Highlands / Rock   chunk (1, -2)   cell (87, -101)`) and the performance
  line (see Performance below), in the top-left corner below the top bar, behind everything else.
  In space the world line describes the system instead (`GameRoot.SpaceDebugLine`; space.md), and
  a third line shows what the AI costs (`GameRoot.AiDebugLine`, `DebugOverlay.AiLine`; timing is on
  while the overlay shows; "AI ships" and the space views in space.md).
- **Field detail panel** (`FieldDetail`, a panel): opened by clicking a resource field outside
  build mode (see resources.md). Its title is the resource's name ("Iron Ore"). Below it, a still
  180-unit picture of a full field of that deposit from `FieldPictures`, which draws one at
  startup per deposit (all five slots of a stand-in field with a fixed id and its biome's starting
  amount, placed by the map's own slot rules) and per tree family for Wood, so the picture shows
  the trees the field's biome grows; the biome only picks the picture. Then the status rows,
  refreshed every frame: Remaining ("212 / 250", the amount left and the starting amount, with a
  bar of the fraction left) and Worked by (the switched-on extractors working it now, as
  "2 Mines", or "nothing"). The UI shows no biome and no gather speeds. The panel closes itself
  when its field depletes. Its field keeps the hover outline while it is open.
- **Field panel** additions: a growing field shows a Growing row ("2:10 left") instead of
  Remaining and Worked by; a motherlode is titled by its kind ("Laterite motherlode") with a Yields
  row (each share and rate), Remaining "Endless", and Worked by its one building and what it is set
  to, or what would work it. A growing Forester field's trees stand at a third of full height when
  planted and rise to full (its batch rebuilds each tenth of its growth).
- **Inventory** (`InventoryPanel`, a panel titled "Inventory"): I opens and closes it. First the
  Cargo pool, "Cargo (40 / 150)" (in `Warning` when full); then an arrow picker (`inventory/tier`,
  ui-style.md) over "Resources" (the raw resources), then "Tier 1" to "Tier 4", a tier not yet
  unlocked hidden (its items cannot be made); then the chosen one's resources. The discovered come
  first, then the undiscovered, each group in name order (ignoring case); rows move as resources
  are discovered.
  The panel reopens on the last choice viewed ("Resources" the first time); the choice is not
  saved and starts again with a new game or a load. A discovered row is its icon, "Wood (45 / 100)" (the amount alone for
  a Cargo or unlimited resource, as "Iron (23)"; demand over supply for Water, as "Water
  (2 / 4)", colored by its state), including those at 0, in `Warning` when storage has no room for
  another unit, and a pin at the right, an icon toggle (ui-style.md) the size of the row's icon
  that pins or unpins it: the `pin` icon upright in `Accent` while on the top bar, tilted 45
  degrees in `TextDim` (`Text` on hover) while not, its tooltip "Unpin from the top bar" or "Pin to
  the top bar"; disabled and faded, with "The top bar holds 8: unpin one first", while 8 are pinned
  and it is not one. Water has no pin (it has its own top bar readout), and a row
  with no pin keeps its space empty so the rows line up. An undiscovered row is darkened: its icon
  tinted `Silhouette` and its name in `TextDim`, with no amount or pin, and a tooltip, "Not yet found" for a raw resource or "Not yet made" for an item. The
  body scrolls. Like every panel, opening it closes a building's detail panel and the other way
  round.
- **Research tree** (`ResearchTree`, a modal titled "Research"): T opens it; see research.md for
  its cards, link lines, and buttons. The Research Lab's detail panel adds a Research row and a
  "Research tree [T]" button.
- **Build menu** (`BuildMenu`, a modal titled "Buildings"): B opens it (leaving build
  mode; while scouting a planet with no base B takes up an Outpost Kit's ghost instead, space.md) and B, Escape, the Close button, or a click on the backdrop closes it. At its top a
  segmented tier picker (`buildMenu/tier`: "Tier 1" to "Tier 4"); a tier not yet unlocked
  (research.md) is dimmed (`TextDim`) but can still be chosen, its tooltip naming its research
  ("Unlocked by Steel Works research"). A locked tier chosen shows a line under the picker in
  `Warning`, "Locked: unlocked by Steel Works research" (`BuildMenu.LockedNote`), and all its
  buildings as locked cells. The menu opens on the tier last viewed, the highest unlocked the first time; the
  choice is not saved and starts again with a new game or a load. Below, a grid of 112-unit square
  cells, as many columns as fit, scrolling when taller than the panel allows: the chosen tier's
  buildings (never the HQ), each level of a leveled family its own cell in its level's tier
  ("Deep Mine" in Tier 2, `buildMenu/DeepMine`, a cell's id being its name without spaces), by
  name, and on Tier 1 the Road and Bridge cells sorted in among them
  (pictures drawn from `road_icon` and `bridge_deck` as UI icons, in color when a 2 x 2 road patch or
  one bridge tile is affordable on plain ground, grayscale when not; a hover names the tool and its price; clicking
  one closes the menu and selects that line tool, buildings.md). A building's cell shows its
  picture and name, in full color when affordable and in grayscale when not. A level whose tier is
  open but whose research is not done (a level 1 too, when research unlocks it, as Sand Collection
  does the Sand Collector) is a **locked** cell, after the others (by name): its picture
  grayscale and dimmed, its name in `TextDim` (every cell of a locked tier is one). Hovering a cell outlines it and shows its tooltip:
  its description (buildings.md) in `TextDim` broken into lines of about 44 characters
  (`TipLine.Wrapped`), then its cost, or for a locked cell what it needs ("Needs Dredging
  research", and "Dredging needs Sand Collection" while that project's own prerequisite is not
  done; `BuildMenu.LockLines`). Clicking a cell, affordable or not, closes the menu and selects the
  building at that level for placement (`BuildController.Select(type, level)`), so the player can
  position it while materials build up; clicking a locked cell does nothing. The cells refresh while the menu is open, so a cell turns from gray to color
  as the stock arrives.
- **Building detail panel** (`BuildingDetail`, a panel): opened by clicking a placed building
  outside build mode, and switched to another building by clicking it. It is built from the UI
  patterns (ui-style.md) and refreshes every frame. Top to bottom:
  1. **Title:** the building's name.
  2. **Top block:** a `TurntableView` showing the building turning about its center once every 18
     seconds in a 180-unit square (a live view of the picture stage, drawn only while visible),
     with the **status strip** as a column to its right that wraps into a further column past
     the picture's height. Its entries, in order, each only when it applies: the **on/off icon
     toggle** (`buildingDetail/toggle`, the power symbol, `Good` on and `TextDim` off, tooltip
     "On: click to turn off" or "Off: click to turn on"; clicking calls `SetBuildingEnabled`; not
     on a storage building or a network building, which cannot be switched off); **Network** (the
     hub mast, `Good` online or `Warning` offline; its tooltip says where a hub links, "Online:
     linked to the HQ" or "Online: linked to an Outpost", how a Relay or Outpost reaches home,
     "Online: linked to the HQ through 2 Relays", else "Online: connected to the network"; offline,
     the reason from `NetworkProblem`, such as "Offline: no free hub slot in reach", "Offline: no
     anchor in reach", or "Offline: its Outpost is not linked to the HQ"); **Hub slots** on the HQ
     and an Outpost (the `hub_slots` icon and "3/4", `Text` even when full, tooltip "Hubs: 3 of 4
     slots used"); **Drop-off** on a Depot (the `hq` or `outpost` picture of the anchor its trucks
     deliver to, no value, tooltip "Trucks deliver to the HQ" or "Trucks deliver to an Outpost";
     offline, the HQ picture dimmed, "No drop-off: offline"; hovering it outlines that anchor in
     the world, `StatusStrip.HoveredId`); one entry per capacity type the building draws
     or supplies (**Power** as the bolt, **Water** as its item icon): a consumer's
     draw as "-10", in `Text`, `Warning` in a brownout ("Draws 10 Power, running at 75%") or
     offline ("Draws 10 Power: offline, so it gets none"), `Danger` in a blackout ("Draws 10 Power:
     blackout"); a provider's supply as "+16" ("Supplies 16 Power", "Supplies 12 of 16 Power"
     when its own draws or the daylight slow it, a Solar Array), `Warning` "+0" offline
     ("Offline: supplies no Power"); dim while switched off or supplying nothing; a Battery Bank's
     **charge** (the battery icon and "53%"; tooltip "3200 / 9000, charging", or "discharging" in
     `Warning`, "full", "holding", then "; gives up to 50 at a time" from `StoreRate`); the **fuel burning** in a burner (the fuel's icon and "22 s";
     tooltip "Coal, 22 s left", and on a building that makes things the fuel's boost, "Coal, 22 s
     left, +30% speed"; no entry while nothing burns); **Speed** (the `speed` gauge icon, not on a
     storage building or hub, and only while its speed is not exactly 100%; buildings.md,
     Capacity): the change from the 100% base, "+100%" or "-100%", `Good` with no shortage and
     `Warning` while one applies (a brownout, a blackout, or being offline); its tooltip names each
     part in turn, then a shortage as the share it lets through and the total: "+75% from level 2
     building, +25% from Better Mining I", "..., x60% from Power brownout: +20%"; and an
     extractor's **truck** (the truck
     icon) while one is on its way ("On its way") or loading ("Loading"), or `Warning` "No truck
     can reach".
  3. **State line:** "Working" or "Idle: " and the reason in `BodySize`, in `Text` working,
     `TextDim` while idle by choice or in the normal course of things (switched off, "Queue
     empty", "Holding: 50 Iron", "No research running", "Night: supplies nothing"), and `Warning`
     for any other reason (a problem: no power, offline, storage full, waiting for inputs or fuel).
     Not on storage buildings or hubs.
  4. **Text rows** (`StatusRows`): Research (a Research Lab's running project, "Material Transfer,
     40%, speed 1x", or "No research running"), Site (a Deep Well or Deep Mine working the site
     beside it: "Worked-out Iron Ore", "Laterite motherlode"), Plot (a Forester: "Growing: 2:10 left", "Grown: 112 / 150 Wood",
     or "Replanting in 18 s"), In
     range (extractors: the fields in the work area counted by type, each followed by what those
     fields hold in all, as "Iron Ore 2 (500), Stone 1 (250)", or "none"), Working on (only for a
     building that works more than one type: each worked field's type, its share of the speed or
     "waiting" when it has no room, and its amount left, as "Iron Ore 50% (120 left), Stone waiting
     (212 left)"; the progress bar follows the working type nearest its next unit), Recipe (processors: "1 Iron Ore to 1 Iron, 16 s"; "1 Lithium, 10 s" with no
     inputs; an alternative input as all of them, "2 Iron + 1 Coal or Charcoal + 1 Limestone to 1
     Steel, 20 s"; "(next: Copper)" while a change waits for the running cycle; on a queueing
     processor only while it has an order or a cycle), Buffer (a collector's output buffer,
     each resource against its own limit, "Iron Ore 12 / 20, Copper Ore 3 / 20"; hidden once it holds nothing and every resource the collector may yield,
     from its fields in range or its output choices, goes straight to storage under Material
     Transfer: `Simulation.UsesBuffer`), and a network building's Reach (to one decimal place: an
     anchor's "covers 80, hubs within 180", a Relay's "covers 4.5, links 180", a hub's "covers 32").
  5. **Progress bar** toward the next unit or through the cycle, with no label: extractors,
     collectors, and processors (a queueing processor only while it has an order or a cycle).
  6. **Sections**, each under a section heading and only when it has something:
     - **Launch** (a Shipyard): a Launch ship button (`buildingDetail/launch`), enabled only while
       this Shipyard is switched on and online and the next launch's cost (`NextLaunchCost`;
       buildings.md) is in storage, launching through the session (`LaunchShip`, which flies the
       ship; space.md); under it why not ("Needs the whole bill in storage", or "Needs the fuel in
       storage" for a relaunch, "This Shipyard is offline", "This Shipyard is switched off");
       "Ships launched: n" once one has; then a row per cost entry with its icon, name, and
       "have / need", in `Short` until met. With a ship landed the button reads "Relaunch ship"
       and only the fuel rows show. While the ship stands on a Landing Pad on this planet, the
       button is off with "Your ship stands on a Landing Pad". It comes first, so it shows without
       scrolling. There is no key for it.
     - **Launch** (a Landing Pad): the same Launch ship button with no cost rows (a launch from a
       pad takes nothing), enabled while the ship stands on this pad; under it why not ("No ship
       on this pad", "Still being built").
     - **Cargo** (a Cargo Launcher; `BuildingDetailLauncher.cs`; buildings.md). With no station
       over the planet: a "Launch station core" button (`buildingDetail/launchCargo`) and under
       it why not ("Build a Station Core at a Shipyard first", "Needs 100 Rocket Fuel and 40
       Liquid Oxygen", "This Cargo Launcher is offline", "... is switched off"), then a row per
       need (Station Core, Rocket Fuel, Liquid Oxygen) with its icon and "have / need", in
       `Short` until met. With a station: "Manifest", a row per line (a resource dropdown,
       `buildingDetail/manifest/<i>`, listing "Empty" and every carriable resource the planet has
       discovered; and the amount between "-" and "+" steppers that repeat while held,
       `.../less` and `.../more`, "+" off when one more would pass 50 Cargo) and one "Empty" row
       to add a line to while there are fewer than four (a new line starts at 10, or what fits);
       "Loaded 20 / 37 Cargo (at most 50)"; the Launch button (`buildingDetail/launchCargo`)
       beside a Repeat checkbox (`buildingDetail/repeat`); what it waits for ("Choose what to
       launch", "Loading: 20 / 37 Cargo", "Station storage full", "Needs 100 Rocket Fuel"; dim
       when loading or empty, else `Short`); "Station: 63 Cargo free"; and the fuel rows.
     - **Hold** (the building the ship stands at: its Landing Pad, a Shipyard, or the HQ;
       `BuildingDetailHold.cs`, `HoldSection.cs`; space.md, "The hold"), shown while the player is
       on that planet. "Hold 12 / 25 Cargo", then a row per carriable resource aboard or in
       storage (the hold's order first, then the rest by tier): its icon and name, "50 here, 10
       aboard", and under it a quantity picker as the crafting queue's ("-", the amount, "+",
       repeating while held, starting at 10, from 1 up to the most that could move either way)
       with Load and Unload (off when they would move nothing); "Unload everything" under the rows
       empties what fits. Ids: `buildingDetail/hold/<Resource>/less`, `/more`, `/load`, `/unload`,
       and `buildingDetail/hold/unloadEverything`. Above the fill line are the ship's Fuel and Hull
       rows (`ShipService.cs`; space.md, "Fuel and hull"): "Fuel 100 / 300" with Refuel
       (`buildingDetail/hold/refuel`) over a dim note ("200 Fuel for 200 Rocket Fuel, 80 Liquid
       Oxygen", "Tank full", or "Needs Rocket Fuel and Liquid Oxygen"), and "Hull 10 / 100" with
       Repair (`buildingDetail/hold/repair`) over "1 Hull Plate for 25 hull", "Hull whole", or
       "Needs a Hull Plate"; each button off when it would do nothing. The station's panel has the
       same section (`station/hold/...`), trading with the station's storage (space.md).
     - **Production** (processors): a Recipe dropdown (`buildingDetail/recipe`) when the building
       has several recipes. A recipe behind research not yet complete here (research.md) shows as
       "Outpost Kit (locked)", disabled, with the tooltip "Needs research: Outpost Kits". On a queueing processor (buildings.md) it chooses what to queue,
       starting on the recipe the building runs; on the three that run without a queue it calls
       `SetRecipe`. Under it a dim line spells out the chosen recipe ("1 Iron Ore to 1 Iron, 16
       s"), each input storage holds less than a cycle's worth of in `Danger` (an input with
       alternatives only when every one is short). A queueing processor then has Mode, a
       segmented Queue / Hold (`buildingDetail/mode`): Hold calls `SetHold` with the picked recipe
       and `DefaultHoldTarget`, and Queue calls `ClearHold`. A recipe whose input has
       alternatives has a segmented input picker for the picked recipe (`buildingDetail/input`:
       Auto, then each; choosing calls `SetInputChoice` for that recipe) over a dim note ("Auto:
       uses Coal (Coal 58, Charcoal 4)", or "Uses only Charcoal"). In Queue mode come the order
       controls: a quantity in items between "-" and "+" step buttons (`buildingDetail/less`,
       `buildingDetail/more`; repeating while held), each step a cycle of the chosen recipe, from
       one cycle (where it starts, and again on a new recipe) to 99, then Craft at its label's
       width (`buildingDetail/craft`, calling `QueueCraft`; disabled when the queue is full and its
       last order is another recipe); and under a dim "Queue" label a row per order ("Iron x 5",
       the first "(crafting)" while its cycle runs), each with an X (`buildingDetail/queue/0` and
       on, calling `CancelCraft`), or "Queue empty". In Hold the Recipe dropdown picks the held
       recipe (a new one resets the target), and in place of the order controls and queue there
       is a "Hold at" row: "-", the target, "+" (`buildingDetail/holdLess`,
       `buildingDetail/holdMore`, step buttons stepping a cycle's output, from one cycle's output
       up to what storage could hold of it, its stock plus `RoomFor`, at most 9999), and a dim
       line "In storage: 32 / 50 Iron", the count in `Text` once it reaches the target.
     - **Output** (a collector without a field, such as the Quarry or a building on a
       motherlode): a dropdown of its `OutputChoices` with each rate ("Iron Ore, every 5 s";
       disabled with one choice; choosing calls `SetOutputChoice`), a dropdown because its labels
       are too long for cells.
     - **Fuel** (a building with a fuel slot): a segmented picker (`buildingDetail/fuel`) of Best,
       then each fuel the building takes, longest-burning first (Best / Coal / Charcoal / Wood, or
       Best / Fuel Rod), a dropdown instead when its cells do not fit the panel; choosing calls
       `SetFuelChoice`. Under it a dim note naming what it burns ("Best: burns Coal (40 s per
       unit)", with ", +30% speed" on a building that makes things; "Best: no fuel at hand";
       "Burns only Charcoal").
     - **Storage** (storage buildings): a Silo's "Holds" dropdown of the Bulk resources
       (`buildingDetail/siloResource`, calling `SetSiloResource`), and "Adds to storage": one line
       per resource the building adds to, with the amount ("Wood   +300"), and "Cargo pool" for
       the HQ and a Warehouse, headed "Offline: adds nothing until connected" while it is offline.
     - **Trucks** (a Depot): a row of truck icons, one per bay, each colored by its truck's state
       (`Text` driving, loading, or unloading; `TextDim` parked; `Warning` waiting for the pad, or
       for room in older saves) with the state in its tooltip ("Truck 2: To HQ: 20 Iron Ore", by
       `TruckText`: "Parked", "To Mine: Iron Ore", "Loading", "To HQ: 20 Iron Ore" (or "To Outpost:"), "Waiting for
       the pad", "Backing onto the pad", "Unloading", "Waiting: storage full (Iron Ore)" (older
       saves only), "Heading home" (also while pulling off the pad)); an empty bay is the icon
       faint ("Empty bay"). Then Buy truck and Sell truck side by side at their labels' widths:
       Buy truck (`buildingDetail/buyTruck`, disabled unless `CanBuyTruck`, tooltip "Costs 15
       Iron, 10 Wood") and Sell truck (`buildingDetail/sellTruck`, selling the next truck,
       `TruckToSell`; disabled with no trucks; tooltip "Gives back 8 Iron, 5 Wood", or "Gives
       nothing back (the truck the Depot came with)"). Under them a note: what is short ("15 Iron
       (have 3)" in `Short`), "Every bay is full" (dim), or else the cost (dim).
     - **Research** (a Research Lab): the Research tree [T] button (`buildingDetail/openResearch`),
       sized to its label, opening the research tree.
  7. **Upgrade** (a leveled building below its top level, `buildingDetail/upgrade`): "Upgrade to
     Deep Mine", sized to its label, above Destroy. Its tooltip is the next level's description,
     then its price (the difference in cost, short amounts marked) or, while that level is
     locked, what it needs (as a locked build menu cell). It is disabled while locked or short;
     pressing it upgrades the building in place (`Simulation.TryUpgrade`): its title and picture
     switch to the new level, it shows its construction (below) while the upgrade builds, and then
     its model and panel are the new level's.
  8. **Destroy** (not for the HQ), alone at the bottom, sized to its label and centered, whose
     tooltip shows its refund ("Refund: 13 Wood, 8 Stone", or "Refund: nothing") and which asks
     once: the first click changes it to "Confirm destroy" for 3 seconds, and a second click in
     that time destroys the building.

  **Under construction** (a new building, or an upgrade, building), the panel shows only the
  title (the level being built), the turntable (its model), the state line "Under construction",
  a progress bar toward done (`Building.BuildProgress`), and **Cancel** in Destroy's place; the
  status strip, rows, every section, and Upgrade are hidden, for storage buildings and hubs too.
  Cancel's tooltip shows its full refund ("Refund: 25 Wood, 15 Stone"), and one click cancels
  (`Simulation.TryCancelConstruction`), with no confirming: a cancelled new building closes the
  panel, and a cancelled upgrade shows the previous level again. When construction finishes the
  panel shows the built building. `BuildingDetail.ShownParts` lists the parts showing (for
  scenarios).

  Pickers choose their form (segmented cells or a dropdown) when the panel shows a building, by
  the panel's width then, so a picker never changes form under the player. The panel closes
  itself when its building is gone. While it is open, its building keeps the hover outline in
  the world.
- **Construction scenes** (`ConstructionView`, in the world): a building under construction
  shows, in place of its model, a scene placed at its footprint's min corner and laid out from the
  footprint (width along X, depth along Z), from the `construction/` pieces (art-style.md), each a
  multiple of 2 cells so any even footprint takes them:
  - a foundation tile on every 2 x 2 tile;
  - material piles on the tiles off the edge, nearest the middle first (the center-most tile when
    every tile touches the edge): logs and stone for scaffolding, steel and stone for the crane;
  - a post (scaffolding) or column (steel frame) on every 2-cell grid point of the edge, and a bay
    (scaffolding, with its plank walkway outward) or beam (frame) on every edge segment between
    them, per level, 1.6 tall;
  - with the crane (`BuildingDef.UsesCrane`), a tower on a footing at the min-corner tile (the
    frame's corner column and its two beams give way to it), `2 + ceil(long side / 4)` mast
    segments high, its cab, jib, and hook turning together: the jib (`ceil(reach / 2) + 1`
    segments) points toward the footprint's middle, the hook hangs over the middle, and it swings
    60 degrees either way on a 6 s period the whole time.

  The stage (`ConstructionView.StageFor`) steps with progress, without tweening: 1 below 25%
  (foundation and three piles), 2 to 50% (one level), 3 to 75% (two levels), 4 to done (three
  levels, one pile). The pieces are rebuilt only when the stage changes. When the building is
  built the scene goes and its model appears. The build ghost is unchanged.
- **Network view** (`NetworkView`, in the world): the coverage of every network building (the
  HQ's, an Outpost's, a hub's, a Relay's; an upgrading hub's old level, `CoverageOf`) as one flat
  translucent plane whose shader tints each point once (accent where any online one covers it,
  else gray where an offline one does), so overlapping coverage never darkens, and the links
  (`NetworkLinks`: each hub to its anchor, each Relay or Outpost to what reached it) as thin
  accent lines. It draws the whole network while the network overlay is on (N toggles it; off at
  start) or while a building is being placed, adding the ghost's own coverage (a green disc drawn
  over the plane): for a hub ghost, a thin ring at the hub reach of the anchor it would join
  (`WouldJoin`) and a line to it, or with no anchor to join, every online anchor's reach ring in
  `Warning`; for an anchor ghost its own reach ring; for a Relay or Outpost ghost, lines to what
  it would link. With neither, it draws only the network building the detail panel shows and its
  links, if it shows one. Separately, every switched-on offline building carries a small
  `Warning` ring floating 2.4 units above its center.
- **Placement tooltip:** while a building is selected (and no modal is open), a tooltip
  follows the pointer 28 units below and to the right of it, clear of the ghost: the building's
  name in the accent color, its cost (short amounts marked), fields in range for an extractor,
  "Online", or offline in `Warning`: for a hub "Joins the HQ: 3 of 4 hubs" (or "an Outpost") or
  "No free hub slot in reach" (where placing is refused), for a Relay or Outpost "Offline (no
  Relay in reach)", and "Offline: will not work" for anything else, for the spot
  (`WouldBeOnline`), for each
  capacity type the building draws or supplies, that and the network's figure with it added when
  the spot is online ("Draws 2 Water: Water 4 / 2", "Supplies 16 Water: Water 2 / 20", colored by the
  state that would give), for a building that stores Power "Stores 9000 Power, gives up to 50 at a
  time" (`StoreCapacity`, `StoreRate`), and the dim hint "R rotate   Esc cancel". Outside build mode the same tooltip names the truck nearest the
  pointer (within 28 pixels of its middle): "Truck" in the accent color over its state, or, with
  no truck there, an empty worked-out cell under the pointer ("Worked-out Crude Oil"). The ghost of
  a Forester snaps (`SnapAnchor`) to map cells. Field outlines and the hover outline fit a
  motherlode's 8 x 8. The ghost itself shows the facing (the model is
  turned). A pump's ghost (FacingWater) or a Water Wheel's (FacingRiver) turns itself at each spot
  to the first facing, clockwise from the player's, whose front faces its water (`FacesWater`, river
  channel only for the wheel), keeping the player's where none does; R steps to the next facing
  that faces its water there (no change where only one does), or turns as
  usual where none does (`GhostInfo.Facing`; `BuildController.Facing` stays the player's) and whether the spot is open and affordable (green or red).

### Asset and model pipeline

- Models are glTF assets (generated by the asset factory) under
  `src/Telaelus/assets/models/<area>/`, following art-style.md.
- `ModelLibrary` loads them: every model is required, and a missing file (or one that is not a
  `Node3D` scene) throws with its path, so a missing asset fails at startup rather than rendering a
  placeholder. It caches loaded scenes, picks a map cell's variant and 90-degree yaw from a hash of
  its coordinates, turns North-authored pieces to an edge or facing, and can switch off shadow
  casting for flat ground pieces.
- `NodeModels` holds the rules for a field slot's model: the model family (a Wood slot's tree
  family follows the field's biome, read from the sim when its tile's batch is built), its
  variant and yaw (deterministic per slot), its scale to the deposit's target height from the mesh's bounds, capped to the slot's
  footprint, and its seat on the ground, as one transform for a multimesh instance.
  `ModelLibrary.MeshBounds(path)` gives a model's mesh bounds.
- `TerrainTiles` lists each map cell's terrain placements (model path, position, yaw, and whether
  it casts shadows), with `MountainModels` and `RiverPieces` choosing and turning those models (see
  terrain.md). `ModelLibrary.Mesh(path)` gives a model's mesh for a multimesh.
- `BuildingModels` maps a building type to its model and turns it to a facing; placed buildings
  and the build ghost both use it (see buildings.md).
- `MountainModels` picks a mountain's model family from the terrain beneath it and its variant and
  90-degree yaw from its map cell, and places the model unscaled (see terrain.md).
- The character is `character.tscn`, a scene instancing the generated, animated
  `character.glb` (its `idle` and `run` clips set to loop in its import options), that
  `PlayerView` loads. It is the one exception to required models: absent the scene, the player
  falls back to a capsule.

### Performance

- `PerfMonitor` measures each frame against a 16.7 ms budget (60 fps). Godot's own process time
  includes the wait for the next display refresh, so it reads about 16.7 ms under vsync at any
  load and cannot show headroom. Instead the game times its own work: `PerfFrameStart` processes
  first each frame and `PerfMonitor` last, and the time between them is every node's update (the
  simulation steps included), the **scripts** time. Adding the renderer's CPU time for the viewport
  gives the frame's CPU **work** time. `GameRoot` times the sim steps (**sim**). The **GPU** time is
  Godot's viewport measurement. On the Mobile renderer (and Forward+) it is taken with GPU
  timestamps, so it never includes the wait for the display; under vsync it reads higher than
  uncapped (on this machine about 3 ms against 1 ms) because the GPU clocks down when it has time
  to spare, which is still the time the frame took. The **headline** is the larger of the CPU and
  GPU times: how much of the budget the frame used, whichever side is busier. (On the Compatibility
  renderer, should Godot fall back to it, the GPU time is coarse and can include waiting, so the
  headline is the CPU time and the GPU time shows only uncapped; there the CPU also waits on the
  GPU inside the render step, so the CPU time already covers most of the frame.) `Renderer` names
  the renderer and driver. The monitor also records the wall time between frames, fps, draw calls,
  and objects drawn, and keeps one second of samples for an average and the worst frame. In space,
  while AI timing is on (the overlay shown, or `--ai-timing`), it also takes the AI's share of the
  sim time (**ai**, `AiMs`: the AI's microseconds summed over the frame's steps).
- `--ai-timing` (a game argument after `--`) turns AI timing on for the whole run and writes a JSON
  line a second (`AiTimingLog`): the session tick, the ships awake and in all, each layer's
  average and worst microseconds per sim tick, and each tree's ticks and node visits. It goes to
  `test-output/ai-timing/<yyyyMMdd-HHmmss>.jsonl`, or `ai-timing.jsonl` in a scenario run's folder.
- The debug overlay's performance line reads, for example,
  `frame 3.1 / 16.7 ms (18%)   cpu 0.9 (scripts 0.6, sim 0.2, render 0.2)   gpu 3.0   worst 4.5   fps 60   draws 58   Mobile D3D12`.
  The frame figure is the average headline over the last second, green under 50% of the budget,
  yellow to 80%, red above; then the CPU time with its parts, the GPU time, the worst headline in
  that second (one-off spikes such as a chunk generating), fps, draw calls, and the renderer. F3
  shows and hides the debug overlay, which starts hidden.
- `--uncapped` (a game argument after `--`) turns off vsync and the frame cap, so frames run as fast
  as they can; the wall time between frames is then the true cost of a frame, GPU included. With
  `--fixed-fps 30`, the game still advances one 30 Hz tick per frame, so a scenario plays out the
  same at any frame rate.
- The budget is a fixed 60 fps target, not the display's refresh rate: on a 120 Hz display, frames
  stay smooth at the display's rate only below 8.3 ms.
- **Benchmark** (`perf-walk`, seed 2 at the widest zoom, about 30 seconds walking across grassland
  and forest; windowed, `--uncapped`, five runs each), before and after batching field models:

  | | Frame (ms, median of 5) | Draw calls (avg) | Objects (avg) |
  |---|---|---|---|
  | One node per field model | 6.9 (runs 6.4 to 7.0) | 1,012 | 1,547 |
  | Field models batched per tile | 6.6 (runs 6.4 to 8.3) | 583 | 1,117 |
  | With fog of war (three runs) | 4.5 (runs 4.2 to 4.9) | 347 | 356 |

  The rows above ran on Compatibility at 1280x720, where the frame figure was the CPU time (which
  then included waiting on the GPU). On the Mobile renderer, `perf-walk` (two runs each):

  | Window | Capped | Headline (ms) | CPU (ms) | GPU (ms) | Wall (ms) | Draw calls |
  |---|---|---|---|---|---|---|
  | 1280x720 | uncapped | 1.2 | 0.7 | 0.9 | 1.8 | 71 |
  | 1280x720 | 60 fps | 3.2 to 4.1 | 1.1 | 3.0 to 3.9 | 16.7 | 71 |
  | 2304x1536 (fullscreen) | uncapped | 1.9 | 0.8 | 1.7 | 2.4 | 105 |
  | 2304x1536 (fullscreen) | 60 fps | 5.9 | 1.0 | 5.7 | 16.8 | 105 |

  Fullscreen at 60 fps uses about 35% of the budget (Compatibility used about 52% to 58% of it
  fullscreen); capped, the GPU clocks down and takes longer per frame than uncapped. The worst
  frame, about 130 ms, is still the first one. Mobile draws the same scene in fewer, larger draw
  calls. Compatibility, Forward+, and the measurements that led to Mobile are in
  `docs/changesets/future/graphics-settings.md`.

  With fog of war, only the cells the walk has seen are drawn, so the same walk draws about 40%
  fewer calls and is about 2 ms faster; its worst frame (the first one, which builds every tile at
  once) fell from about 170 ms to about 130 ms, and revealing as the player walks adds no
  noticeable spikes. Batching cut draw calls by 42% and objects by 28%, but the frame time barely moved (within the
  run-to-run noise): on this machine (Windows on ARM, the Compatibility renderer through a D3D12
  translation layer) the renderer's CPU time has a base of about 3 ms even for an empty map, the
  remaining draw calls are mostly terrain multimeshes (several per tile, and casters again in each
  shadow cascade), and the GPU time is about the same as the frame. An idle empty map takes about
  3.7 ms a frame, an idle generated world at the widest zoom about 7.2 ms.

### Rendering

- The project uses Godot 4.7 with C# and the **Mobile** renderer, on Direct3D 12 on Windows (the
  `driver.windows` project setting; Godot's defaults elsewhere: Metal on macOS, Vulkan on Linux).
  Where neither is available Godot falls back to the Compatibility (OpenGL) renderer
  (`fallback_to_opengl3`), which shades differently. Mobile suits the integrated, tile-based GPUs
  of laptops; a player setting for Forward+ (for the space mode's features) is parked in
  `docs/changesets/future/graphics-settings.md`. The Godot project root is `src/Telaelus`;
  `Telaelus.csproj` references the `Telaelus.Sim` project (see simulation.md), whose `Telaelus.Sim.dll` is built
  beside `Game.dll` and loaded by the engine.
- Lighting (see art-style.md): one `DirectionalLight3D` (shadows on). Each frame
  `DayLight.Apply(light, timeOfDay, day)` sets its angle, color, energy, and shadow blur by the
  time of day and the planet's day cycle. Over the lit day (`along`, 0 at `Sunrise` to 1 at
  `Sunset`) the sun crosses the sky (`SunAngle`): its yaw sweeps evenly from +20 degrees at first
  light through -40 at midday to -100 at dark (60 either side), and its elevation rises from 20
  degrees to 50 at midday and back, by the sine of `along`. At midday it stands at the art style's
  angle (rotation -50, -40). It is white at midday and warm (1, 0.74, 0.52) when low, energy 1, by
  day; by night it is a blue moonlight (0.56, 0.64, 0.88) at energy 0.76, held still at the midday
  angle. Through dawn and dusk its angle, color, and energy blend between the moon's and the sun's
  by the daylight, so nothing jumps (the shadows swing faster through the twilights). The menu's
  town runs the same light on the starter planet's day.
- **Shadow range.** Under an orthographic camera Godot ignores the light's shadow max distance and
  spreads the four shadow splits from the camera's near plane to its far plane. So each frame
  `CameraRig.FitDepthToGround` sets the camera's far plane just past the ground under the view's
  far corners (plus 4 units for beds below the ground), for the game's camera and the menu town's
  (`TownLife`); the near plane stays at the camera. `DayLight` puts the splits at 0.4, 0.6, and 0.8
  of that range, since the ground starts 40 to 60 percent of the way out, and sets the shadow fade
  start to 1, since Godot's default fade (from 0.8) would fade the top of the view. With the far
  plane at thousands, the whole view fell in one coarse split, and thin shadows (a pole's) blinked
  on and off as the sun turned. The directional shadow map is 8192 (`directional_shadow/size`), so
  shadow edges step finely as the sun turns.
- **Shadow quality** (`ShadowQuality`, the Graphics section's Shadows setting, options.md): Full
  is the 8192 map above; Reduced is a 4096 map (`RenderingServer.DirectionalShadowAtlasSetSize`,
  keeping the 16-bit setting) with shadows that let a third of the sun through instead of a fifth
  (`DayLight.ReducedShadowOpacity` 0.67), so their coarser edges draw the eye less; Off turns the
  sun's shadows off. A change applies at once. The setting's default is the Qualcomm check below,
  saved on the first launch, so after that the choice is the player's. Qualcomm's D3D12 driver draws an 8192 (or 6144) shadow map as a checkerboard of lit
  and shadowed squares in some views (seed 1 at 7:30 with the HQ centered); Vulkan draws it
  correctly on the same GPU, so the fault is the driver's. When the driver is `d3d12` and the
  adapter's vendor or name contains "Qualcomm" or "Adreno" (Godot names the vendor "Unknown" under
  D3D12 there), the default is Reduced. The game's command line overrides the setting for a run:
  `--shadows=full`, `--shadows=reduced`, or `--shadows=off`. The debug overlay's renderer names
  what is not the default look, the render scale and the shadows (`SettingsEffects.RendererSuffix`:
  `Mobile D3D12, 75% FSR, reduced shadows`), as does a scenario report's `renderer`.
- **No mesh LOD** (`mesh_lod/lod_change/threshold_pixels` 0). Godot picks an imported mesh's
  simplified levels by how large it looks to each view, and the sun's shadow view is far larger
  than the camera's, so the shadow pass drew simplified models: zoomed out, the HQ's comms tower
  cast no shadow while its mast did. The models are low-poly, so drawing them whole costs little.
- **On the way out** `GameRoot._ExitTree` runs .NET's garbage collection and waits for pending
  finalizers, twice, so every leftover C# wrapper of a Godot object is finalized while the engine
  is whole. A wrapper finalized during Godot's own C# cleanup races it over the same object and
  crashes the process (0xC0000005 or 0xC000001D on quit). A `WorldEnvironment` with a clear-color background, ambient light off,
  and linear tone mapping; without one, the Mobile renderer would add ambient fill. Directional
  shadows use the Soft Low filter (`soft_shadow_filter_quality` 2) and the light a shadow blur of
  1.5 (`DayLight.ShadowBlur`), so shadow edges glide as the sun turns rather than stepping a texel
  at a time. A shadow blocks four fifths of the sun (`DayLight.ShadowOpacity` 0.8), so the ground
  and walls it covers still show, darker and in the sun's color; a face turned from the sun stays
  black (no ambient light). The
  first launch on a new machine compiles shaders once (one frame of about a second); Godot caches
  them.

### Testing code

- `src/Telaelus/Testing/` holds the scenario runner, the live control channel, the command executor,
  the command parser, the state snapshot, and shared path helpers (see testing.md). It is inert
  unless `--scenario` or `--control-port` is given.

## Related

- simulation.md (the authoritative state), player.md, options.md (the settings), terrain.md, resources.md, buildings.md.
