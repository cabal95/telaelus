# Gamepad Play

- Status: Implemented
- Id: 2612211710-gamepad-play
- Depends-on: 2612211633-input-actions

## Summary

The whole game playable with a controller, beside the keyboard and mouse: the menus and dialogs,
walking, building, and running the planet, and flying in space. A controller drives a pointer
wherever the game uses the mouse to point (so every panel, card, slider, and building works
without being rebuilt for a controller), walks the player with the left stick, and flies the ship
with both sticks and the triggers. One rule holds everywhere: the right stick aims (the pointer,
or the ship's nose) and the left stick moves (the player, the ship's throttle, or a list).
Prompts name the controller's buttons while it is the device in use, rumble marks hits and the
cruise drive, and Options gains a Gamepad heading.

Typing (the chat line, a save's name) still needs a keyboard; there is no on-screen keyboard.

## Motivation

- Controller play for the whole game is the goal Input Actions prepared for: every key the game
  acts on is now an action, so a controller binding is a line in a table.
- The game is pointer-heavy (clicking buildings and fields, placing buildings, the build menu's
  cards, the research tree, sliders, save rows). Rebuilding each for focus navigation would touch
  every panel; a controller-driven pointer works with all of them as they are.
- Godot sees the development controller (an Xbox controller over XInput) with its standard
  mapping, so buttons and sticks arrive with their standard names.

## Design

### 1. The device in use

- `InputDevice.Current` is `KeyboardMouse` or `Gamepad`: the device of the last meaningful input
  (a key, a click, the mouse moving more than a few pixels; a button, or a stick past its
  deadzone). It switches back and forth freely, mid-game.
- While it is `Gamepad`: the pointer (below) shows when the game needs one, and prompts name the
  controller's buttons. While it is `KeyboardMouse`, everything is as today.

### 2. The pointer

The controller moves the real mouse pointer (`Input.WarpMouse`), and its click button sends real
mouse button events at it (`Input.ParseInputEvent`), so hover, tooltips, the building ghost,
clicks, drags, and sliders all work through the code that handles the mouse today.

- **Moving it:** the right stick moves the pointer, in menus, modals, and on the planet alike, at
  up to `PointerSpeed` (900 UI units a second at full deflection, through a curve so small pushes
  move it finely).
- **Clicking:** `pointer_click` (A) is a left click at the pointer: press and release as the
  button goes down and up, so holding A and moving drags (a slider, a road line).
  `pointer_secondary` is a right click, for the few places it means something.
- **Scrolling:** the left stick in menus and modals scrolls what is under the pointer (wheel
  events, up and down, and sideways where a panel scrolls sideways), so long lists and the
  research tree scroll. On the planet the left stick walks instead.
- **In flight** the mouse is captured and no pointer shows; the sticks fly the ship. A modal over
  flight (the game menu) shows the pointer as on the planet.
- Not shown on the keyboard and mouse; never moves the pointer the mouse just put somewhere.

### 3. Walking

- The left stick walks the player in the direction it points, relative to the camera, at the
  player's speed (the stick's travel does not slow it: walking has one speed).
- It works through the existing walk command: while the stick is held, `Simulation.WalkTo` is
  sent a point 1.5 cells ahead in the stick's direction, again whenever the direction turns more
  than 10° or the player nears that point. The walk's own pathing keeps the player on walkable,
  explored ground and round buildings, as a click does. No sim change.
  (Revised in play-testing: the stick steers the player directly through `PlayerIntent.Move`, a
  sim change; see `2612211703-gamepad-planet`.)
- While scouting (the player is the ship over the planet), the same stick flies the ship.
- `walk_here` (L3) walks to the ground under the pointer, as a right click does.

### 4. Zooming and panning

Each trigger, held, turns the left stick from walking to the view; letting go turns it back. The
player stops while either is held, and the pointer stays on the right stick throughout, so it can
rest on what the player wants to click while the view moves under it.

- **LT held: zoom.** The left stick up zooms in and down zooms out, at a rate by the stick's
  travel (a full push crosses the whole zoom range in about 1.5 seconds), times the Zoom speed
  and Invert zoom settings as the wheel is. Left and right do nothing.
- **RT held: pan.** The left stick pans the view in the direction it points, relative to the
  camera, at up to 30 units a second by its travel. Panning detaches the view from the player as a
  right drag does, and `recenter` (R3) brings it back.
- With both held, the one held first keeps the stick until it is let go.
- Nothing pans when the pointer reaches a screen edge.

### 5. Bindings

Controller bindings are added to the actions' defaults, beside the keys (Xbox names; the same
places on any controller with a standard mapping). New actions are marked *new*.

**Menus and modals** (`menus`, and the pointer's actions while the pointer shows)

| Action | Controller |
|---|---|
| `pointer_move` *new* | right stick |
| `pointer_click` *new* | A |
| `scroll_up`, `scroll_down`, `scroll_left`, `scroll_right` *new* | left stick |
| `menu` (back) | B, Start |
| `confirm` | none (A clicks whatever the pointer is on) |

**On the planet**

| Action | Controller |
|---|---|
| `walk_*` *new* (four directions) | left stick |
| `pointer_move` | right stick |
| `pointer_click` | A |
| `harvest` | X (held) |
| `land` (while scouting) | Y |
| `build_menu` | RB |
| `rotate` | LB |
| `zoom_view` *new* (held; the left stick zooms) | LT |
| `pan_view` *new* (held; the left stick pans) | RT |
| `research`, `inventory` | d-pad up, d-pad down |
| `network`, `minimap` | d-pad left, d-pad right |
| `recenter` | R3 |
| `walk_here` *new* | L3 |
| `menu` | Start, B (as Esc: back out of what is open, else the game menu) |

**In space**

| Action | Controller |
|---|---|
| `pitch_up`, `pitch_down`, `yaw_left`, `yaw_right` | right stick |
| `throttle_up`, `throttle_down` | left stick up and down |
| `roll_left`, `roll_right` | left stick left and right |
| `fire` | RT |
| `match_speed` | LT |
| `cruise` | A |
| `view` | X |
| `land` | Y |
| `ride_next` | LB |
| `menu` | Start, B |

- The right stick's pitch and yaw go through the flight stick's curve (`FlightStick.Shape`) as
  one 2D vector, past the Gamepad deadzone, and add to the mouse's turn as the arrow keys do. A
  held stick is a held turn, as the virtual stick is.
- The throttle is a target speed (space.md): the left stick moves it up or down at its sweep rate
  times the stick's travel, and it stays where it is left. A half push changes it at half the rate.
- The conflict check (input.md) covers the controller bindings the same way: two actions read in
  the same place never share a button.

### 6. Prompts

- `InputActions.Label(id)` names the action's controller binding while `InputDevice.Current` is
  `Gamepad` ("A", "RB", "LT", "D-pad up", "Left stick", "R3", "Start"), else its key as today. So
  every prompt built from labels follows the device: "[X] Harvest", "Y: Land on III",
  "LT: match Patrol", the controls lines.
- **Text written for the mouse** gets a controller form: the trainer's first steps ("Right-click
  the ground to walk there" becomes "Walk with the left stick", "Drag with the right mouse button
  to look around" becomes "Hold RT and use the left stick to look around", "Scroll the mouse wheel
  to zoom" becomes "Hold LT and push the left stick up and down to zoom"), "Click fire", and "Mouse turn" in the flight
  controls line. Each such text is chosen by the device as it shows.

### 7. Rumble

Short and light, off with a setting: a hit on the player's ship (stronger as the hull takes
more), the ship destroyed (one long pulse), and the cruise drive engaging. Nothing on the planet.

### 8. Options: a Gamepad heading

Under Controls, after Camera, in a new `gamepad` settings section:

| Setting | Key | Control | Default | Range |
|---|---|---|---|---|
| Stick deadzone | `deadzone` | slider | 0.15 | 0.05 to 0.4, step 0.01 |
| Pointer speed | `pointerSpeed` | slider | x1 | 0.5 to 2, step 0.1 |
| Flight sensitivity | `flightSensitivity` | slider | x1 | 0.5 to 2, step 0.1 (scales the right stick's turn) |
| Invert Y-axis (flight) | `invertFlight` | checkbox | off | |
| Vibration | `vibration` | checkbox | on | |

The keyboard's Invert Y-axis stays the mouse's; a controller has its own, as most games do.

## Not in this changeset

- An on-screen keyboard (chat, save names), and remapping controller buttons (the Key remapping
  changeset will cover keys and buttons together).
- Button glyphs (pictures of the buttons); prompts name them in text.
- Moving between buttons with the d-pad (focus navigation); the pointer serves for now.
- Two players, or more than one controller.

## Tests and docs

- **Scenario commands:** `pad` `{ button, frames? }` (press, or hold for that many frames) and
  `padStick` `{ stick: "left" | "right", x, y, frames }` (hold a stick there), injecting joypad
  events through `Input` as a controller would. Neither needs a controller connected.
- **Snapshot:** `device` (`keyboardMouse` or `gamepad`), `pointer` (`shown` and its `position`),
  the `actions` field listing controller labels too.
- **Scenarios:**
  - `gamepad-menus`: a button press makes the device `gamepad`; the pointer moved over New Game and
    A starting a game; B backing out of New Game's choice; the Options slider dragged with A held;
    the left stick scrolling the Load Game list; the mouse moving bringing back the keyboard
    prompts.
  - `gamepad-planet`: the left stick walking the player in each camera direction and round a
    building; X harvesting a field; RB opening the build menu, the pointer and A choosing a
    building, LB turning it, A placing it; RT and the left stick panning the view (the
    player standing still) and R3 bringing it back; LT and the left stick zooming; the d-pad panels; "[X] Harvest" while the controller is
    in use.
  - `gamepad-flight`: the left stick raising the throttle and leaving it there; the right stick
    turning the ship through the curve; RT firing; A engaging the cruise drive; LT matching a
    practice target; Y landing; the controls line naming the buttons.
- **Integration and sim:** every existing scenario passes unchanged (the keyboard and mouse are
  untouched). Sim tests: none (no sim change).
- **Blueprints:** input.md (the device, the controller bindings, the pointer, labels by device),
  player.md (walking by stick), space.md (flying with a controller, rumble), options.md (the
  Gamepad heading), presentation.md and ui-style.md (the pointer, prompts by device),
  testing.md (`pad`, `padStick`, the snapshot fields, the scenarios).

## Open questions

None left; see "Decided in review".

## Decided in review

1. Implemented as three changesets from this one plan, each committed when its scenario passes:
   (a) the device, the pointer, menus, prompts, and the Gamepad settings; (b) the planet; (c)
   flight and rumble.
2. The button layout (section 5) is taken as drafted, to adjust after play-testing.
3. Xbox names for every controller for now; PlayStation names come with glyphs later.
4. Stick walking has one speed. (Later: the stick steers directly, sliding along what blocks it, rather than re-aiming a walk;
   decided in play-testing.)
5. The right stick is the pointer everywhere (menus, modals, and the planet), never the left: the
   right stick aims and the left stick moves, so the pointer never changes sticks with the context.
   In menus the left stick scrolls.
   (Revised in play-testing, below: the sticks swapped, so the left stick is the pointer everywhere.)
6. Zoom and pan are triggers held with the left stick (section 4), not zoom on the triggers and
   panning at the screen edge: the player chooses the change and holds it, the pointer stays free
   while the view moves, and the right stick never stops being the pointer.

## Parts

1. 2612211658-gamepad-pointer: the device, the pointer, menus, labels by device, and the Gamepad settings.
2. 2612211703-gamepad-planet: walking, zoom and pan, the planet's buttons, and the trainer's controller text.
3. 2612211710-gamepad-play (this file): flight and rumble.

## Implementation notes

Parts 1 and 2 have their own notes (`2612211658-gamepad-pointer`, `2612211703-gamepad-planet`).
Part 3, flight and rumble:

- **The flight actions get controller bindings** (sticks, triggers, A, X, LB) beside their keys;
  no new actions. The right stick is read as one push (`Input.GetVector` over the pitch and yaw
  actions, past the deadzone) through `FlightStick.Shape` with the flight stick's curve, times
  Flight sensitivity, with Invert Y-axis (flight) (`GameRoot.PitchYaw`). With the keyboard and
  mouse in use, the arrow keys read as before, so neither setting touches them.
- **Trigger presses:** a trigger sends a motion event with every change of its travel, and Godot
  counts each one past the deadzone as a press, so LT would have toggled speed matching over and
  over. `InputActions.Track`, called first for every event by the pointer node, notes the event
  that takes an axis past halfway; `Pressed` counts only that one.
- **Fire** reads RT while the controller is in use; the mouse's left button still needs the mouse
  captured.
- **Rumble** (`Rumble.Pulse`) vibrates every connected controller, only while the controller is the
  device in use and Vibration is on; the hit pulse comes from the hull dropping between flight
  frames (`GameRoot.FlightRumble`), the destroyed pulse with the wreck notice. The snapshot's
  `rumble` counts them.
- **The controls line** has a controller form, built from the labels each frame.
- Not in the scenario: landing with Y (its label is checked through the actions) and riding along
  with LB; both are the actions' existing code with one more binding.
- **Scenario** `gamepad-flight`; `input` expects the flight actions' controller labels; the
  schema's `option` takes the `gamepad` section.
- Not yet checked with a real controller by hand: every part injects controller events through
  `Input` in scenarios.

## Revised in play-testing

- The left stick steers the player directly instead of re-aiming a walk (see
  `2612211703-gamepad-planet`).
- **The sticks swapped wherever the pointer works:** the left stick is the pointer (menus, modals,
  and the planet), and the right stick walks (zooming or panning with a trigger held) and scrolls
  menus. The pointer still never changes sticks with the context. Flight keeps its sticks (the left
  throttles and rolls, the right turns), so the left stick moves the pointer on the ground and the
  throttle in space. L3 (walk to the pointer) is now the pointer stick's own click; R3 (recenter)
  is the walking stick's.
