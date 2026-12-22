# Input Blueprint

## Overview

Every key and mouse button the game acts on is a named action in Godot's input map, defined in one
table in code (`InputActions`) with where it is read and its default bindings. Code reads actions,
never keys by name, and text that names a key builds the name from the action, so remapping and
controllers change one place. Pointing with the mouse (clicking, dragging, walking, turning the
ship) is pointer input and stays outside the table; a controller points with its own pointer,
which moves the mouse.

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
  any layout. Controller buttons and sticks are bound on any controller (device -1), by Godot's
  standard mapping, and named by the Xbox controller's names.
- Each stick action has the Gamepad settings' deadzone (`SetDeadzone`, options.md), set at launch
  and again when it changes.
- `Register` also takes the controller events off Godot's own `ui_` actions, which would otherwise
  move focus between controls and press the focused one; the controller points and clicks instead.
- One action is one meaning: a key that means two things in two places is two actions (E is
  `harvest` on the planet and `roll_right` in space), and a meaning used in two places is one
  action (`land`).

### Contexts

An action's context says where it is read. Two actions may share a binding only when their
contexts never overlap; `Register` throws at launch when two that overlap share one
(`InputActions.Conflicts`). Bindings are compared exactly: one key place, mouse button, controller
button, or way of one stick (up and left on one stick are two).

| Context | Read | Overlaps |
|---|---|---|
| `global` | everywhere | every context |
| `menus` | the main menu and modal dialogs | `global` |
| `planet` | on the planet, outside modals | `global`, `world` |
| `space` | in space, outside modals | `global`, `world` |
| `world` | on the planet and in space | `global`, `planet`, `space`, `pointer` |
| `pointer` | wherever the controller's pointer works: the main menu, modals, and the planet | `global`, `menus`, `planet`, `world` |

### The actions

| Action | Context | Default | Does |
|---|---|---|---|
| `menu` | global | Esc, Start, B | Back out of what is open; with nothing open, the game menu |
| `confirm` | menus | Enter, keypad Enter | New Game on the main menu, close the away summary |
| `chat` | world | Enter, keypad Enter | Open the chat line (chat.md) |
| `chat_command` | world | /, keypad / | Open it with `/` typed |
| `debug_overlay` | world | F3 | The debug overlay (not rebindable: a developer key) |
| `land` | world | L, Y | Land while scouting; land, dock, undock, or recover a pod in space |
| `harvest` | planet | E, X (held) | Harvest a field or collect from a building |
| `build_menu` | planet | B, RB | The build menu (again to close it) |
| `inventory` | planet | I, d-pad down | The inventory |
| `research` | planet | T, d-pad up | The research tree (again to close it) |
| `minimap` | planet | M, d-pad right | Show or hide the minimap |
| `network` | planet | N, d-pad left | The network overlay |
| `recenter` | planet | Space, R3 | Bring the view back to the player |
| `rotate` | planet | R, LB | Turn the building being placed |
| `walk_left`, `walk_right`, `walk_up`, `walk_down` | planet | right stick | Walk, relative to the view (player.md) |
| `walk_here` | planet | L3 | Walk to the ground under the pointer |
| `zoom_view` | planet | LT (held) | The right stick zooms instead of walking |
| `pan_view` | planet | RT (held) | The right stick pans the view instead of walking |
| `zoom_in`, `zoom_out` | planet | wheel up, wheel down | Zoom (times the Zoom speed and Invert zoom settings) |
| `throttle_up`, `throttle_down` | space | W, S; left stick up, down | Throttle, read as an axis |
| `pitch_up`, `pitch_down` | space | Up, Down; right stick up, down | Pitch, added to the mouse's |
| `yaw_left`, `yaw_right` | space | Left, Right; right stick left, right | Yaw, added to the mouse's |
| `roll_left`, `roll_right` | space | Q, E; left stick left, right | Roll |
| `fire` | space | left mouse button, RT | Fire the guns (while the mouse is captured for flying, or the controller is in use) |
| `cruise` | space | C, A | The cruise drive |
| `match_speed` | space | F, LT | Match the ship ahead |
| `view` | space | V, X | Cockpit or outside view |
| `ride_next` | space | Tab, LB | Ride along with the next ship |
| `pointer_left`, `pointer_right`, `pointer_up`, `pointer_down` | pointer | left stick | Move the controller's pointer |
| `pointer_click` | pointer | A | Click with the controller's pointer (held, a drag) |
| `scroll_left`, `scroll_right`, `scroll_up`, `scroll_down` | menus | right stick | Scroll what is under the pointer |

Esc is always among `menu`'s bindings, so a player can never be locked out of the menus.

### Reading actions

- An event is read with `InputActions.Pressed(event, id)` (a press, not an echo; a stick or
  trigger motion is a press only as it crosses halfway, `AxisPress`, which `InputActions.Track`
  notes for every motion event before anything reads it, since a trigger sends an event with every
  change of its travel); a held action
  with `Input.IsActionPressed(id)`; a pair as an axis with `InputActions.Axis(negative, positive)`
  (`Input.GetAxis`: -1, 0, or 1 for keys, a stick's travel past the deadzone for a stick).
- Each context's actions are read only there, as the code that reads them runs only there: the
  planet's in `GameRoot._UnhandledInput`, `GameRoot.GamepadWorld` (the right stick and the
  triggers, each frame), and `BuildController`, space's in `GameRoot.FlightInput`
  and `ReadShipIntent`, menus' in `MainMenu`, `DialogHost`, and a modal's `Dialog.OnKey`
  (a key or a controller button: `DialogHost` routes and swallows both, so B closes a dialog as
  Esc does and the d-pad closes the panel it opened). The world reads nothing while a modal or the chat line is open.
- **Left outside the table:** pointer input (a click on a building, a panel, the minimap, or a
  build site; the right click or Ctrl and left click that walks or drags the map; the mouse's turn
  in flight; the wheel over the minimap), and the chat line's text editing keys (`ChatView`:
  Escape, Tab, Up, Down while typing).

### The device in use

- `InputDevice.Current` is `KeyboardMouse` or `Gamepad`: the device of the last meaningful input.
  A key or mouse button pressed, or the mouse moving more than 4 pixels, is the keyboard and mouse;
  a controller button pressed, or a stick or trigger past the deadzone, is the controller. It
  switches freely, mid-game, and raises `Changed`. It starts as the keyboard and mouse.
- Events the controller's pointer makes carry `InputDevice.PointerDevice` and never count, nor does
  the mouse motion its warp causes (`Warped`).

### The controller's pointer

`GamepadPointer`, the root window's last child (so it sees every input event first; it also feeds
`InputDevice`), lets a controller point and click wherever the game uses the mouse to point.

- **Where it works** (`Active`): the main menu, any dialog, and the planet; not in flight, where the
  sticks will fly the ship. It is the player's (`Shown`) while it works and the controller is the
  device in use.
- **Moving:** the left stick moves the real mouse pointer (`Viewport.WarpMouse`, and a mouse motion
  event through `Input`), at up to 900 units a second at a full push on a 720-unit-high window
  (scaled with the height, times the Pointer speed setting), by the push squared so a small push
  moves it finely. It stays inside the window. Its position is wherever the mouse last moved, by
  the mouse or the stick, so it never jumps.
- **Clicking:** `pointer_click` (A) is the left mouse button at the pointer, down and up with the
  button, so holding A and moving drags (a slider, a road line). Handled before anything else sees
  the button.
- **Scrolling:** in the main menu and modal dialogs (`Scrolls`), the right stick turns the wheel
  under the pointer: up to 12 ticks a second at a full push, up and down and sideways.
- Its mouse events go through `Input`, so hover, tooltips, the build ghost, clicks, drags, and
  sliders work through the code that handles the mouse; they carry `PointerDevice`, so the mouse
  bindings (`fire`, `zoom_in`, `zoom_out`) never match them.

### Labels

- `InputActions.Label(id)` is how the action's first binding for the device in use reads (its
  first binding of any device when it has none for this one): on a controller "A", "RB", "Start",
  "View", "L3", "D-pad up", "Left stick", "LT"; on the keyboard and mouse the key printed at that place
  on the player's keyboard (`DisplayServer.KeyboardGetKeycodeFromPhysical`, so "Z" where a French
  keyboard has it), "Esc", "Enter", "/", "Click", "Right click", "Wheel up". Test runs and
  headless runs name the US key, so text there never depends on the machine.
  `Bracketed(id)` is "[T]", as prompts show a key; `Labels(id)` lists every binding.
- The flight HUD and the hint overlay rebuild their text each frame, and the trainer rewrites its
  steps when the device changes, so they follow the device in use; the rest is built when it
  shows. The trainer's mouse steps have controller wording ("Push the right stick to walk.",
  "Hold [RT] and push the right stick to look around.", "Hold [LT] and push the right stick up and
  down to zoom in and out.", "Point near the trees and press [A] to place it."). Every
  on-screen text that names a key builds it from these: the trainer's steps, the hint
  overlay ("[E] Harvest"), the flight HUD's controls line and its land, dock, recover, and match
  prompts ("L: Land on III", "F: match Patrol"), the ride-along controls line, the station
  panel's Undock tooltip, the scouting HUD's deploy line, the tier notification ("[B] to build"),
  and the building panel's Research tree button.

### Checks

- `InputSourceTests` (integration test project, no Godot): no presentation file but
  `InputActions.cs` and `ChatView.cs` names a key (`Key.X`) or asks for one directly
  (`PhysicalKeycode`, `IsPhysicalKeyPressed`, `IsKeyPressed`).
- The snapshot's `actions` lists every action's context and binding labels, `device` the device in
  use, and `pointer` whether the pointer is the player's and where it is; the `input` scenario
  checks the table and that a key reaches its action, and `gamepad-menus` the device, the pointer,
  clicking, backing out, dragging, and scrolling on the main menu, `gamepad-planet` walking,
  panning, zooming, harvesting, the panels, building, and the trainer's wording, and
  `gamepad-flight` the throttle, the turn and its curve, the view, matching, firing, the cruise
  drive, and rumble (the snapshot's `rumble`: the `count` of pulses and the `last`). The scenario commands `pad`,
  `padDown`, `padUp`, and `padStick` press a controller's buttons and push its sticks
  (testing.md).

### Still to come

Key and button remapping in Options, button glyphs (and PlayStation names), focus navigation with
the d-pad, and an on-screen keyboard for typing with a controller.

## Related

- presentation.md: the frame loop that reads intents.
- space.md: what the flight actions do.
- ui-style.md: key names in text.
- options.md: the settings the zoom and flight actions are scaled by.
- testing.md: the `actions` snapshot field, the `input` scenario, and `InputSourceTests`.
