# Options Screen

- Status: Implemented
- Id: 2612211540-options-screen
- Depends-on: 2612211500-chat-commands

## Summary

An Options screen, opened from the main menu and the game menu, that holds the player's own
settings in four sections: Display, Graphics, Controls, and Gameplay. It gives a home to the
settings earlier changesets put off (the flight mouse settings, which today live only in
`user://settings.cfg`, and most of the parked graphics settings), and adds a few that any game of
this kind is expected to have: a UI scale, an autosave interval, and pausing when the window is in
the background. Every change applies at once and is saved as it is made.

Adding Options to the main menu would make seven buttons, more than fit on a 720-pixel-tall
window, so the main menu is reorganized as well: five buttons at most, centered in the window's
height, with Learn to Play moving into New Game's choice and the demo into the Load Game list.

## Motivation

Three changesets promised this screen and settled for less until it exists:

- **Loading and Menu** planned an Options button on the main menu ("Options is planned before
  Quit"), and left the menu's options commands for scenarios until the screen exists.
- **Flight Input** made the mouse mode and the stick's numbers settings "shown under a Flight
  heading" on "the future Options screen; until then the settings file" (its OQ2 and OQ5). Today
  trying Direct against Stick, or a different stick travel, means quitting, editing a file, and
  starting a game again.
- **Graphics Settings** (`future/graphics-settings.md`) is parked partly because "the game has no
  settings panel yet: that may be a changeset of its own first". **Qualcomm D3D12 Shadows** chose
  "no player setting: the planned graphics settings can take this over (a shadow quality
  choice)", leaving `--shadows=` on the command line as the only way to change it.

## What the changesets deferred, and what is added

| Setting | Source | In this changeset |
|---|---|---|
| Mouse mode (Stick or Direct) | Flight Input OQ2, OQ5 | Yes |
| Stick travel, centering zone, centering time, curve | Flight Input section 5 | Yes |
| Direct sensitivity, invert pitch (shown as "Invert Y-axis") | Flight Input section 5 | Yes |
| An Options button on the main menu | Loading and Menu | Yes, and on the game menu |
| Display mode (windowed, borderless, exclusive fullscreen) | Graphics Settings | Yes |
| Window size while windowed | Graphics Settings | Yes |
| Render scale with upscaling | Graphics Settings | Yes |
| Vsync, frame cap | Graphics Settings | Yes |
| Shadow quality (full or reduced), replacing the Qualcomm check's fixed choice | Qualcomm D3D12 Shadows, Graphics Settings OQ | Yes |
| Renderer (Forward+ or Mobile, on restart) | Graphics Settings | No: stays parked (see "Not in this changeset") |
| UI scale | added | Yes |
| Autosave interval | added | Yes |
| Pause when the window is in the background | added | Yes |
| Show the controls line in space | added | Yes |

## Design

### 0. The main menu

**Today.** The title and buttons start 30% of the way down the window, whatever its height,
and every button has a row of its own: Continue (with a save), New Game, Learn to Play, Load
Game, Demo, and Quit. At 1280x600 the last button runs into the version line in the corner
(screenshot, 2026-12-21). With a save, Continue makes six buttons, and Options would make seven:
the stack is then 420 units of buttons under a 70-unit title, which overflows a 720-unit window
from the 30% line. A window shorter than 720 pixels gets no smaller UI (the UI scale is never
under 1), so a laptop window with a taskbar is the first to break.

**The new menu:**

- **Five buttons at most:** Continue (with a loadable save), New Game, Load Game, Options, Quit.
- **New Game's choice** gains Learn to Play: On the planet, In space, Learn to Play (on the
  planet, with the trainer from its first step, as the button does today), and Back.
- **The demo moves into the Load Game list** as its first row, "Demo", with its picture
  (`demo.png`) and the note "A built town to look around", above the player's saves, and never
  deleted from there. Load Game is enabled whenever the list has a row, so with the demo in the
  game it always is.
- **Centered in the height:** the title and buttons are one block, centered between the top of
  the window and the version line, at the same 48 units from the left; never closer than
  `Padding` to the top or to the version line. With five buttons the block is about 360 units
  tall, which fits a window down to about 420 units. New Game's choice and the Load Game list are
  placed the same way (the list keeps filling the height it has).
- **Disabled buttons** keep the same text inset as the others (today a disabled button's label
  sits 12 units further left, as Load Game shows with no saves): the theme's disabled style gets
  the same content margins.
- **The game menu** (Resume, Save Game, Load Game, Options, Main Menu, Quit) is a modal sized to
  its buttons and centered, so six fit; its screenshot at 1280x600 is checked too.

### 1. Opening it

- **Main menu:** an **Options** button before Quit. It shows the Options screen in place of the
  buttons, as Load Game shows its list, with Back.
- **Game menu:** an **Options** button after Load Game. It opens the Options screen as a modal
  (id `options`, title "Options") that stands the game still, as the save and load dialogs do;
  Escape or Back returns to the game menu.
- Both show the same screen (`OptionsScreen`): a segmented picker across the top with the four
  sections (Display, Graphics, Controls, Gameplay), and under it that section's rows. Each row is
  a label at the left and its control at the right, with a dim one-line note under the label
  where the setting needs one. A **Reset section** button at the bottom sets the shown section's
  settings back to their defaults.
- The section shown last is shown again the next time it opens (in this run of the game).

### 2. Controls for settings

The UI already has a segmented picker (which turns into a dropdown when it does not fit), a
dropdown, and an on/off toggle. Two are new, added to ui-style.md as patterns:

- **Slider row** (`SettingSlider`): a `HSlider` 200 units wide with the value at its right in
  `Text` (`300 px`, `0.15`, `1.5 s`, `x1.6`, `75%`), stepping by the setting's step. The wheel
  over it does nothing (it would change values by accident while scrolling the screen).
- **Checkbox row** (`SettingCheck`): for a plain yes/no setting that is not an action on a thing
  (the icon toggle is for those). A 20-unit box, `Accent` check mark when on.

### 3. The settings

Every change applies at once and is saved to `user://settings.cfg` as it is made, so there is no
Apply button. A missing value takes its default, and a number out of its range is clamped, as the
flight section does today.

**Display** (section `display`)

| Setting | Control | Default | Choices or range |
|---|---|---|---|
| Display mode | segmented | Windowed | Windowed, Borderless fullscreen, Fullscreen (exclusive) |
| Window size | dropdown, shown while windowed | the size the window has | 1280x720, 1600x900, 1920x1080, 2560x1440, and the screen's own size, any larger than the screen left out |
| UI scale | dropdown | Auto | Auto (today's rule: the window's height over 720, from 1x to 2x), 100%, 125%, 150%, 175%, 200% |

- Fullscreen never changes the monitor's resolution (Godot does not), so there is no "keep these
  settings?" countdown.
- The window's size and place are kept across launches while windowed, as they are not today.
- UI scale applies to every `UiLayer` (`UiTheme.ScaleFor` takes the setting).

**Graphics** (section `graphics`)

| Setting | Control | Default | Choices or range |
|---|---|---|---|
| Render scale | slider | 100% | 50% to 100%, step 5% |
| Upscaler | segmented, shown below 100% | FSR | Bilinear, FSR |
| Vsync | checkbox | on | |
| Frame cap | dropdown | Off | Off, 30, 60, 120, 144, 240 |
| Shadows | segmented | Full, or Reduced where the Qualcomm D3D12 check finds the fault | Full, Reduced, Off |

- Render scale draws the 3D world smaller and upscales it (`Viewport.Scaling3DScale` and
  `Scaling3DMode`, planet and space alike); the UI stays at full resolution.
- Shadows: Full is today's 8192 map; Reduced is today's Qualcomm setting (4096, a third of the sun
  through); Off turns the sun's shadows off. The first launch takes the Qualcomm check's answer as
  its default and saves it, so after that the setting is the player's. `--shadows=` on the
  command line still overrides it for that run.
- The debug overlay's renderer line and a scenario report's `renderer` name the render scale
  when it is not 100% (`Mobile D3D12, 75% FSR, reduced shadows`), so a measurement says what it
  measured.

**Controls** (section `flight`, as today, plus `camera`)

Under a **Flight** heading, Flight Input's settings, with the ranges they have today:

| Setting | Control | Default | Range |
|---|---|---|---|
| Mouse mode | segmented | Stick | Stick, Direct |
| Stick travel | slider, Stick only | 300 px | 100 to 1,000, step 25 |
| Centering zone | slider, Stick only | 0.15 | 0 to 0.4, step 0.01 |
| Centering time | slider, Stick only | 1.5 s | 0.25 to 5, step 0.25 |
| Stick curve | slider, Stick only | x1.6 | 1 to 3, step 0.1 |
| Direct sensitivity | slider, Direct only | x1 | 0.25 to 4, step 0.05 |
| Invert Y-axis | checkbox | off | |

- "Invert Y-axis" is the name players know from other games; it sets the file's `invertPitch`
  as today (mouse up pitches the nose up, in both modes).
- The rows for the other mode are hidden, not disabled, so the section stays short.
- They apply at once, in flight too: today they are read as a game starts. M still switches the
  mode in flight and saves it; the Options screen shows the mode M left.

Under a **Camera** heading (section `camera`), for the planet's camera:

| Setting | Control | Default | Range |
|---|---|---|---|
| Zoom speed | slider | x1 | 0.5 to 2, step 0.1 (scales the wheel's zoom step) |
| Invert zoom | checkbox | off | |

**Gameplay** (section `gameplay`)

| Setting | Control | Default | Choices |
|---|---|---|---|
| Autosave | dropdown | Every 5 minutes | Off, every 2, 5, 10, or 15 minutes |
| Pause in the background | checkbox | on | |
| Controls line in space | checkbox | on | |
| Ask about the trainer on a new game | checkbox | on until it has asked once | |

- Autosave counts game minutes of play, as today (`GameRoot.AutosaveSeconds` becomes the
  setting); Off writes no autosaves, and the save dialog's "unsaved progress" warnings still
  stand.
- Pause in the background: while the window does not have focus the game stands still as it
  does under the game menu, and starts again when the focus comes back. Test runs never pause
  this way (a windowed scenario run loses focus as soon as it opens).
- Controls line in space: the line of keys at the bottom of the flight HUD ("W/S throttle  X
  stop ..."); off hides it, for players who know the keys.
- Ask about the trainer: today's `trainer.asked` flag, shown the other way round, so a player
  can have the question again without deleting the file.

### 4. The settings in code

`UserSettings` becomes the one model for all of it: a `Settings` record with one record per
section (`DisplaySettings`, `GraphicsSettings`, `FlightSettings` as today, `CameraSettings`,
`GameplaySettings`), each with its defaults, its ranges (`Clamped()`), and its read and write
against its `ConfigFile` section. `UserSettings.Current` is loaded once at launch; `Set(settings)`
saves it and raises `Changed`, and each part of the game that uses a section applies it from
there (`AppRoot` the display and graphics, `GameRoot` flight, camera, and gameplay). Test runs
keep starting from the defaults and writing nothing; the Options screen still works in them, its
changes held in memory for that run.

## Not in this changeset

- **Renderer choice** (Forward+ or Mobile): stays in `future/graphics-settings.md`. Forward+ needs
  its own lighting pass first, and nothing in the game needs it yet. That file is updated to say
  which of its settings this changeset took.
- **Key rebinding:** the game reads keys directly in several places (`GameRoot`,
  `BuildController`, the flight controls); rebinding needs them moved onto Godot's input map
  first, which is a changeset of its own.
- **Sound:** the game has no sound yet. A Sound section comes with the first sound.
- **Gamepad:** its own changeset (Flight Input OQ6).
- **Language:** one language for now.

## Tests and docs

- Scenario command `option` (`{ "option": { "section": "flight", "key": "mouseMode", "value":
  "direct" } }`), setting one setting as the screen would; snapshot `options` (every setting by
  section, as saved) and `ui.open` `options` while the modal shows.
- Scenario `menu.json`: the buttons are New Game, Load Game, Options, and Quit (no saves in a
  test run, the demo in the game); New Game's choice lists Learn to Play; the Load Game list's
  first row is Demo, and loading it works as the Demo button does today; screenshots at 1280x720
  and 1280x600 with the block inside the window and clear of the version line. The scenarios that
  press Learn to Play or Demo from the menu move to the new places.
- Scenario `options.json`: the main menu's Options button shows the screen and Back returns; the
  game menu's opens the modal, which stands the game still; the sections switch; a click on the
  Mouse mode picker changes `options.flight.mouseMode`, and the Stick-only rows hide; Reset
  section restores the defaults; UI scale 150% changes `ui` sizes; render scale 50% shows in
  `renderer`; autosave Off writes no autosave in 6 game minutes; a screenshot of each section.
- Sim tests: none (all of it is presentation). Engine-free tests of the settings model's ranges
  and the config round trip go in the integration test project's helpers, or the scenario.
- Blueprints: presentation.md's main menu (the five buttons, the start choice, the demo row,
  the centering); saving.md (the demo in the Load Game list); a new `options.md` (the screen, every setting, its default, range, and what it
  does; the authoritative list), presentation.md (the menus' Options buttons; settings applied by
  `AppRoot` and `GameRoot`; the shadow quality now a setting), space.md ("The settings" pointing at
  options.md), ui-style.md (the slider and checkbox rows), saving.md (autosave from the setting),
  testing.md, blueprints/INDEX.md; `future/graphics-settings.md` trimmed to what is still parked.

## Open questions

None left; see "Decided in review".

## Decided in review

1. Display and Graphics stay two sections.
2. The camera settings (zoom speed, invert zoom) stay in.
3. Pause in the background is on by default.
4. Shadows offers Off as well as Full and Reduced.
5. Exclusive fullscreen is offered beside Windowed and Borderless.
6. The flight setting is shown as "Invert Y-axis", the name players know; the file keeps
   `invertPitch`.
7. The Auto UI scale stays at 1 or more; a window under 720 pixels gets the centered menu, not
   smaller text.
8. The main menu's reorganization is part of this changeset, not one of its own.

## Implementation notes

- **Shared UI registry:** the main menu has no `DialogHost`, so `IUiControls` (register, find,
  screen center, hover) is implemented by `DialogHost` and by the menu's `MenuControls`;
  `SegmentedPicker` and the scenario UI commands take it, so `clickUi` and `selectUi` work on the
  menu's panels and the Options screen alike.
- **The row controls** are built in `OptionsScreen` (`Slider`, `Check`, `Picker`, `Dropdown`)
  rather than as the `SettingSlider` and `SettingCheck` classes named above; ui-style.md
  describes them as "Setting rows". A slider saves when a drag ends or the mouse is released, not
  on every step, so a drag writes the file once. The checkbox uses Godot's own check icons.
- **Escape on a modal:** `Dialog.OnEscape` lets a dialog say what Escape does instead of closing;
  the Options modal goes back to the game menu with it. On the main menu, Escape on the start
  choice, the load list, or Options goes back to the buttons.
- **Shadows Off** is `--shadows=off` on the command line too.
- **The trainer flag:** an older file's `trainer.asked` is read as Ask about the trainer off when
  `gameplay.askTrainer` is missing, so a player who was asked is not asked again.
- **The window's place** is kept with its size (`display.windowX`, `windowY`), and used at launch
  only when it is on some screen.
- **Headless runs never write the file:** a headless check has no GPU to choose the first
  launch's shadows from, and wrote a "full" default into a machine that needs "reduced" before
  this was caught. Test runs neither read nor write it, as before.
- **The demo's picture** is read as an image (`AppRoot.DemoThumbnail`), since `demo.png` is not
  imported as a texture (its import is marked invalid), which left the demo row and the demo's
  loading screen without it.
- **The menu's block** settles over its first frames (centering waits for the layout), so the
  `demo` scenario waits two frames before its first click.
- **Tests:** the `option` command, the snapshot's `options`, `ui.options`, `ui.scale`,
  `ui.renderer`, `ui.menu.showing`, `ui.menu.options`, `ui.menu.fits`, and
  `space.gauges.controlsLine`; the new `options` scenario (with the autosave check at `/speed 8`);
  `menu`, `demo`, `save-load`, `trainer`, and `fuel-and-hull` updated for the new buttons and
  field. Screenshots at 1280x720, 1280x600, and 1024x480 show the menu and the game menu fitting.
