# Options Blueprint

## Overview

The Options screen holds the player's own settings in four sections: Display, Graphics, Controls,
and Gameplay. It opens from the main menu and from the game menu. Every change applies at once and
is saved to `user://settings.cfg` as it is made, so there is no Apply button. This blueprint is the
authoritative list of the settings, their defaults, their ranges, and what each one does.

## Current state

### Opening it

- **Main menu:** Options (before Quit) shows the screen in place of the buttons, as Load Game
  shows its list, under an "Options" title. Back or Escape returns to the buttons
  (presentation.md).
- **Game menu:** Options (after Load Game) opens it as a modal (`OptionsDialog`, title "Options",
  id `options`) that stands the game still, as the save and load dialogs do. It has no Close
  button; Back or Escape returns to the game menu (`Dialog.OnEscape`, ui-style.md).
- Both show the same `OptionsScreen`: a segmented picker of the four sections across the top
  (`options/section`), under it the shown section's rows in a scroll container, and at the bottom
  **Back** (`options/Back`) and **Reset section** (`options/Reset`, which sets the shown section's
  settings back to their defaults; Display keeps the window's place). The section shown last is
  shown again the next time it opens, in this run of the game.
- Each row is a label at the left with a dim note under it where the setting needs one, and its
  control at the right (the setting rows in ui-style.md). Every row is registered at
  `options/<key>`, a picker's cells at `options/<key>/<label>`, and a slider also at
  `options/<key>/slider`, for the scenario UI commands. Rows that do not apply are hidden, not
  disabled, so a section stays short.

### The settings

A missing value takes its default and a number out of its range is clamped (`Settings.Clamped`).
Each setting's file key is the one the scenario command `option` and the snapshot's `options` use
(`SettingKey.All`).

**Display** (file section `display`)

| Setting | Key | Control | Default | Choices or range |
|---|---|---|---|---|
| Display mode | `mode` | segmented | Windowed | Windowed, Borderless, Fullscreen (exclusive) |
| Window size | `windowSize` | dropdown, shown while windowed | the window's size | 1280x720, 1600x900, 1920x1080, 2560x1440 (`SettingsEffects.WindowSizes`), those larger than the screen left out, plus the screen's own size and the current size when not in the list |
| UI scale | `uiScale` | dropdown | Auto (0) | Auto, 100%, 125%, 150%, 175%, 200% |

- Borderless is Godot's borderless fullscreen; Fullscreen is exclusive fullscreen, with the least
  lag and slower to switch away from. Neither changes the monitor's resolution.
- While windowed, the window's size and place (`windowX`, `windowY`) are kept when the game
  closes and used at the next launch when that place is on a screen; a size is clamped to the
  screen's usable area and centered when chosen.
- Auto is the window's height over 720, from 1x to 2x (ui-style.md "Scale"); a set scale applies to
  every UI layer at once (`UiTheme.ScaleSetting`).

**Graphics** (file section `graphics`)

| Setting | Key | Control | Default | Choices or range |
|---|---|---|---|---|
| Render scale | `renderScale` | slider | 100% | 50% to 100%, step 5% |
| Upscaler | `upscaler` | segmented, shown below 100% | FSR | Bilinear, FSR |
| Vsync | `vsync` | checkbox | on | |
| Frame cap | `frameCap` | dropdown | Off (0) | Off, 30, 60, 120, 144, 240 fps |
| Shadows | `shadows` | segmented | Full, or Reduced where the Qualcomm D3D12 check finds the fault | Full, Reduced, Off |

- Render scale draws the 3D world smaller and upscales it (`Viewport.Scaling3DScale`, with
  `Scaling3DMode` FSR or Bilinear), planet and space alike; the UI stays at full resolution.
- `--uncapped` on the command line skips vsync and the frame cap for that run, for measuring.
- Shadows are described in presentation.md "Rendering". The first launch saves the Qualcomm
  check's answer as the setting, so after that it is the player's; `--shadows=full`,
  `--shadows=reduced`, or `--shadows=off` overrides it for one run.
- The debug overlay's renderer line and a scenario report's `renderer` name the render scale and
  the shadows when they are not the defaults: `Mobile D3D12, 75% FSR, reduced shadows`.

**Controls** (file sections `flight` and `camera`), under two headings:

Flight (space.md, the flight controls, says what each does):

| Setting | Key | Control | Default | Range |
|---|---|---|---|---|
| Mouse mode | `mouseMode` | segmented | Stick | Stick, Direct |
| Stick travel | `stickTravel` | slider, Stick only | 300 px | 100 to 1,000, step 25 |
| Centering zone | `stickCenterZone` | slider, Stick only | 0.15 | 0 to 0.4, step 0.01 |
| Centering time | `stickCenterSeconds` | slider, Stick only | 1.5 s | 0.25 to 5, step 0.25 |
| Stick curve | `stickCurve` | slider, Stick only | x1.6 | 1 to 3, step 0.1 |
| Sensitivity | `directSensitivity` | slider, Direct only | x1 | 0.25 to 4, step 0.05 |
| Invert Y-axis | `invertPitch` | checkbox | off | |

- They apply at once, in flight too (`FlightStick.Apply`). Options is the only place the mouse
  mode is set.

Camera (the planet's camera):

| Setting | Key | Control | Default | Range |
|---|---|---|---|---|
| Zoom speed | `zoomSpeed` | slider | x1 | 0.5 to 2, step 0.1 (scales the wheel's zoom step) |
| Invert zoom | `invertZoom` | checkbox | off | |

Gamepad (a controller; file section `gamepad`; input.md):

| Setting | Key | Control | Default | Range |
|---|---|---|---|---|
| Stick deadzone | `deadzone` | slider | 0.15 | 0.05 to 0.4, step 0.01 |
| Pointer speed | `pointerSpeed` | slider | x1 | 0.5 to 2, step 0.1 |
| Flight sensitivity | `flightSensitivity` | slider | x1 | 0.5 to 2, step 0.1 (scales the right stick's turn) |
| Invert Y-axis (flight) | `invertFlight` | checkbox | off | |
| Vibration | `vibration` | checkbox | on | |

- The deadzone is every stick action's in Godot's input map (`InputActions.SetDeadzone`), applied
  at once. The keyboard's Invert Y-axis stays the mouse's; the controller has its own.
- Flight sensitivity, Invert Y-axis (flight), and Vibration are read by controller flight and
  rumble, which land with the last part of Gamepad Play (input.md, "Still to come").

**Gameplay** (file section `gameplay`)

| Setting | Key | Control | Default | Choices |
|---|---|---|---|---|
| Autosave | `autosaveMinutes` | dropdown | every 5 minutes | Off (0), every 2, 5, 10, or 15 minutes |
| Pause in the background | `pauseInBackground` | checkbox | on | |
| Controls line in space | `controlsLine` | checkbox | on | |
| Ask about the trainer | `askTrainer` | checkbox | on until New Game has asked once | |

- Autosave counts game minutes of play (saving.md); Off writes none.
- Pause in the background: while the window does not have focus the game stands still as it does
  under the game menu (`GameRoot.Backgrounded`), and runs again when the focus comes back.
  Test runs never pause this way.
- Controls line in space: the line of keys along the bottom of the flight HUD.
- Ask about the trainer: New Game asks "Learn to play?" while it is on, and asking or Learn to
  Play turns it off (presentation.md). An older file's `trainer.asked` is read as this setting off.

### In code

- `Settings` (`Presentation/Settings.cs`): a record with one record per section
  (`DisplaySettings`, `GraphicsSettings`, `FlightSettings`, `CameraSettings`, `GamepadSettings`,
  `GameplaySettings`),
  each with its defaults and `Clamped()`; `Reset(section, defaults)` for Reset section.
  `SettingKey` names each setting by section and key, with its read and write as a `Variant`.
- `UserSettings`: `Current` (loaded once), `Defaults`, `Set(settings)` (clamps, saves, and raises
  `Changed` with the settings before the change; nothing when equal), and `Update(change)`. Test
  runs (`--scenario=`, `--control-port=`) start from the defaults and never read or write the
  file; a headless run reads it and never writes it.
- `SettingsEffects` applies the display, render scale, frames, UI scale, shadows, and the stick
  deadzone, each only
  when it changed; `GameRoot` applies the flight stick, the controls line, the zoom, the autosave
  interval, and the background pause; `AppRoot` remembers the window when the game closes.
- The menu has no `DialogHost`, so `MainMenu.Controls` (`MenuControls`) implements the same
  `IUiControls` registry, used by `SegmentedPicker` and the scenario UI commands.

### Not here yet

- The renderer choice (Forward+ or Mobile) stays parked in `changesets/future/graphics-settings.md`.
- Key and button rebinding (the keys are on Godot's input map now, input.md); sound and language
  come with their own changesets.

## Related

- presentation.md: the main menu, the game menu, settings applied, and shadow quality.
- ui-style.md: the setting rows (slider and checkbox), the UI scale, and the Options modal.
- space.md: flight input and what the flight settings do.
- saving.md: autosaves.
- testing.md: the `option` command, the snapshot's `options` and `ui.options`, and the `options`
  scenario.
