# Input Blueprint

## Overview

Every key and mouse button the game acts on is a named action in Godot's input map, defined in one
table in code (`InputActions`) with where it is read and its default bindings. Code reads actions,
never keys by name, and text that names a key builds the name from the action, so remapping and
controllers (both still to come) change one place. Pointing with the mouse (clicking, dragging,
walking, turning the ship) is pointer input and stays outside the table.

## Current state

### The table (`InputActions`, presentation)

- Each `InputAction` has an id (the input map's action name, as a constant such as
  `InputActions.Research`), a label for Options ("Research"), a context, whether a player may
  rebind it, and its default bindings.
- `InputActions.Register()` runs first in `AppRoot._Ready`, before anything reads input: it puts
  every action into Godot's input map with its bindings (deadzone 0.2, which only sticks will
  feel), replacing any of the same name. The actions are not in `project.godot`, so nothing there
  can drift from the table.
- Keys are bound by their place on the keyboard (`PhysicalKeycode`), so WASD keeps its shape on
  any layout.
- One action is one meaning: a key that means two things in two places is two actions (E is
  `harvest` on the planet and `roll_right` in space), and a meaning used in two places is one
  action (`land`).

### Contexts

An action's context says where it is read. Two actions may share a binding only when their
contexts never overlap; `Register` throws at launch when two that overlap share one
(`InputActions.Conflicts`).

| Context | Read | Overlaps |
|---|---|---|
| `global` | everywhere | every context |
| `menus` | the main menu and modal dialogs | `global` |
| `planet` | on the planet, outside modals | `global`, `world` |
| `space` | in space, outside modals | `global`, `world` |
| `world` | on the planet and in space | `global`, `planet`, `space` |

### The actions

| Action | Context | Default | Does |
|---|---|---|---|
| `menu` | global | Esc | Back out of what is open; with nothing open, the game menu |
| `confirm` | menus | Enter, keypad Enter | New Game on the main menu, close the away summary |
| `chat` | world | Enter, keypad Enter | Open the chat line (chat.md) |
| `chat_command` | world | /, keypad / | Open it with `/` typed |
| `debug_overlay` | world | F3 | The debug overlay (not rebindable: a developer key) |
| `land` | world | L | Land while scouting; land, dock, undock, or recover a pod in space |
| `harvest` | planet | E (held) | Harvest a field or collect from a building |
| `build_menu` | planet | B | The build menu (again to close it) |
| `inventory` | planet | I | The inventory |
| `research` | planet | T | The research tree (again to close it) |
| `minimap` | planet | M | Show or hide the minimap |
| `network` | planet | N | The network overlay |
| `recenter` | planet | Space | Bring the view back to the player |
| `rotate` | planet | R | Turn the building being placed |
| `zoom_in`, `zoom_out` | planet | wheel up, wheel down | Zoom (times the Zoom speed and Invert zoom settings) |
| `throttle_up`, `throttle_down` | space | W, S | Throttle, read as an axis |
| `pitch_up`, `pitch_down` | space | Up, Down | Pitch, added to the mouse's |
| `yaw_left`, `yaw_right` | space | Left, Right | Yaw, added to the mouse's |
| `roll_left`, `roll_right` | space | Q, E | Roll |
| `fire` | space | left mouse button | Fire the guns (while the mouse is captured for flying) |
| `cruise` | space | C | The cruise drive |
| `match_speed` | space | F | Match the ship ahead |
| `view` | space | V | Cockpit or outside view |
| `ride_next` | space | Tab | Ride along with the next ship |

Esc is always among `menu`'s bindings, so a player can never be locked out of the menus.

### Reading actions

- An event is read with `InputActions.Pressed(event, id)` (a press, not an echo); a held action
  with `Input.IsActionPressed(id)`; a pair as an axis with `InputActions.Axis(negative, positive)`
  (`Input.GetAxis`: -1, 0, or 1 for keys, a stick's travel past the deadzone for a stick).
- Each context's actions are read only there, as the code that reads them runs only there: the
  planet's in `GameRoot._UnhandledInput` and `BuildController`, space's in `GameRoot.FlightInput`
  and `ReadShipIntent`, menus' in `MainMenu`, `DialogHost`, and a modal's `Dialog.OnKey`
  (`InputEventKey`). The world reads nothing while a modal or the chat line is open.
- **Left outside the table:** pointer input (a click on a building, a panel, the minimap, or a
  build site; the right click or Ctrl and left click that walks or drags the map; the mouse's turn
  in flight; the wheel over the minimap), and the chat line's text editing keys (`ChatView`:
  Escape, Tab, Up, Down while typing).

### Labels

- `InputActions.Label(id)` is how the action's first binding reads: the key printed at that place
  on the player's keyboard (`DisplayServer.KeyboardGetKeycodeFromPhysical`, so "Z" where a French
  keyboard has it), "Esc", "Enter", "/", "Click", "Right click", "Wheel up". Test runs and
  headless runs name the US key, so text there never depends on the machine.
  `Bracketed(id)` is "[T]", as prompts show a key; `Labels(id)` lists every binding.
- Every on-screen text that names a key builds it from these: the trainer's steps, the hint
  overlay ("[E] Harvest"), the flight HUD's controls line and its land, dock, recover, and match
  prompts ("L: Land on III", "F: match Patrol"), the ride-along controls line, the station
  panel's Undock tooltip, the scouting HUD's deploy line, the tier notification ("[B] to build"),
  and the building panel's Research tree button.

### Checks

- `InputSourceTests` (integration test project, no Godot): no presentation file but
  `InputActions.cs` and `ChatView.cs` names a key (`Key.X`) or asks for one directly
  (`PhysicalKeycode`, `IsPhysicalKeyPressed`, `IsKeyPressed`).
- The snapshot's `actions` lists every action's context and binding labels; the `input` scenario
  checks them and that a key reaches its action.

### Still to come

Key remapping in Options (a player's bindings kept in `settings.cfg` over the defaults), gamepad
bindings for flight, the planet, and the UI, and labels and glyphs that follow the device last
used. See "What comes after" in `changesets/completed/2612211633-input-actions.md`.

## Related

- presentation.md: the frame loop that reads intents.
- space.md: what the flight actions do.
- ui-style.md: key names in text.
- options.md: the settings the zoom and flight actions are scaled by.
- testing.md: the `actions` snapshot field, the `input` scenario, and `InputSourceTests`.
