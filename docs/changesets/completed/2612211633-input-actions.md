# Input Actions

- Status: Implemented
- Id: 2612211633-input-actions
- Depends-on: 2612211613-key-cleanup

## Summary

Every key the game acts on becomes a named action in Godot's input map, defined in one table in
code with its default binding, and every piece of on-screen text that names a key asks the
action for its binding instead. Nothing a player does changes: the same keys do the same things,
and the same text shows. What changes is that a key is no longer written into the code that uses
it, so later changesets can let the player remap keys in Options and add a controller beside the
keyboard and mouse.

It is the first of the changesets that bring controller play to the whole game (see "What comes
after").

## Motivation

- **Controller play for the whole game** is the goal. A controller's buttons and sticks reach
  the game as Godot input events like keys do, but today the game asks for keys by name in about
  40 places (`Key.E`, `Key.T`, `Key.Space` in `GameRoot`, `BuildController`, `BuildMenu`,
  `ResearchTree`, `DialogHost`, `MainMenu`, `GameRootChat`, `AwaySummary`). A controller would
  have to be added beside each of them, and again for every later input.
- **Remapping** (Options Screen left it out: "the game reads keys directly in several places;
  rebinding needs them moved onto Godot's input map first") needs the same thing: one place where
  "research" is bound to T, so changing that place changes the game.
- **The text names keys:** the trainer ("Press [T] to see research"), the harvest hints ("[E]
  Harvest"), the flight HUD ("L: Land on Home", "F: match Patrol", the controls line), the
  station panel, the scouting HUD, and a notification name keys in about 25 strings. A remapped
  key or a controller button would leave them wrong.

## Design

### 1. The input map is the foundation

Godot's input map holds named actions, each with any number of events that trigger it (a key, a
mouse button, a controller button or stick direction). `Input.IsActionPressed`,
`IsActionJustPressed`, `GetAxis`, and an event's `IsAction` read an action whatever triggered
it. The map is not fixed: `InputMap.ActionEraseEvents` and `ActionAddEvent` change an action's
bindings while the game runs, and everything reading the action follows at once. Godot does not
keep such changes, so remapping keeps them itself (in `user://settings.cfg`, a later changeset).

The actions are defined in code, not in `project.godot`'s `[input]` section:

- `InputActions` (presentation) is one table: each action's id, its label for Options ("Throttle
  up"), its context (below), its default bindings, and whether the player may rebind it.
- At launch, before anything reads input, `InputActions.Register()` adds each action to the input
  map with its defaults (and, once remapping exists, puts the player's bindings over them).
- So the defaults live in one reviewed file, a test can read them, and nothing in
  `project.godot` can drift from the table.

Keys are bound by their physical place (`PhysicalKeycode`), as the game reads them today, so WASD
keeps its shape on an AZERTY keyboard. The label shown for a key is the key printed at that place
on the player's keyboard (`DisplayServer.KeyboardGetKeycodeFromPhysical`), so text says "Z" where
a French keyboard has Z.

### 2. The actions

Each action is one meaning. Where the same key means different things on the planet and in
space, they are two actions in two contexts, so remapping one leaves the other alone. Where it
means the same thing in both (Land), it is one action.

**Anywhere** (context `global`)

| Action | Default | Does |
|---|---|---|
| `menu` | Esc | Back out of what is open; with nothing open, the game menu |
| `chat` | Enter, keypad Enter | Open the chat line |
| `chat_command` | / , keypad / | Open the chat line with `/` typed |
| `debug_overlay` | F3 | The debug overlay |

**On the planet** (context `planet`)

| Action | Default | Does |
|---|---|---|
| `harvest` | E (held) | Harvest or collect where the player stands |
| `build_menu` | B | The build menu |
| `inventory` | I | The inventory |
| `research` | T | The research tree |
| `minimap` | M | Show or hide the minimap |
| `network` | N | The network overlay |
| `recenter` | Space | Bring the view back to the player |
| `rotate` | R | Turn the building being placed |
| `zoom_in`, `zoom_out` | wheel up, wheel down | Zoom the camera (times Zoom speed and Invert zoom) |

**In space** (context `space`)

| Action | Default | Does |
|---|---|---|
| `throttle_up`, `throttle_down` | W, S | Throttle (an axis) |
| `pitch_up`, `pitch_down` | Up, Down | Pitch, added to the mouse's (an axis) |
| `yaw_left`, `yaw_right` | Left, Right | Yaw, added to the mouse's (an axis) |
| `roll_left`, `roll_right` | Q, E | Roll (an axis) |
| `fire` | left mouse button | Fire the guns |
| `cruise` | C | The cruise drive |
| `match_speed` | F | Match the ship ahead |
| `view` | V | Cockpit or outside view |
| `ride_next` | Tab | Ride along with the next ship |

**Both** (context `planet` and `space`)

| Action | Default | Does |
|---|---|---|
| `land` | L | Land while scouting, land or dock in space, undock, recover a pod |

The pairs read as axes go through `Input.GetAxis(negative, positive)`, which for keys gives -1,
0, or 1 as today and for a stick later gives the stick's travel past its deadzone. `fire` is an
action bound to a mouse button, so a trigger can be added to it later.

**Left as they are**, not actions:

- **Mouse pointing:** the left click on a building, a panel, the minimap, or a build site; the
  right click (or Ctrl and left) that walks or drags the map; the mouse's turn in flight. These
  are pointer input, not buttons with meanings; a controller reaches them through the planet's
  controller design (see "What comes after").
- **Text editing keys** in the chat line and the save name field (Escape, Tab, Up, Down, Enter
  while typing): they belong to the text box.
- **Esc** is always `menu` as well as whatever `menu` is bound to, so a player can never remap
  themselves out of the menus.

### 3. Reading actions

- Every `PhysicalKeycode == Key.X` and `Input.IsPhysicalKeyPressed(Key.X)` becomes
  `@event.IsActionPressed(InputActions.X)` or `Input.IsActionPressed(InputActions.X)`, with the
  ids as constants (`InputActions.Research`), never as strings at the use.
- A context's actions are read only in that context, as each key is today (the planet code reads
  `harvest` only on the planet, the flight code `roll_right` only in space), so E harvesting and E
  rolling stay apart.
- The world still reads nothing while a modal or the chat line is open (`worldInput`).
- Scenario input is unchanged: `press` and `hold` inject key events through `Input`, which sets
  action state as a real key does, so every scenario keeps passing as written.

### 4. Text that names keys

`InputActions.Label(action)` returns how the action's first binding reads ("T", "Esc", "Space",
"Left mouse"). Each string that names a key builds it from the label:

| Where | Today | Built as |
|---|---|---|
| `Trainer` (10 steps) | "Press [T] to see research, then [Esc] for the game menu." | `[{Label(research)}]`, `[{Label(menu)}]` |
| `HintOverlay` | "[E] Harvest", "[E] Collect" | `[{Label(harvest)}]` |
| `FlightHud` | "L: Land on Home", "L: Undock", "F: match Patrol", the controls line | from `land`, `match_speed`, and the space actions |
| `StationPanel` | "Back out of the berth (L)" | `({Label(land)})` |
| `ScoutingHud` | "B: needs an Outpost Kit in the hold" | from `build_menu` |
| `NotificationText` | "[B] to build" | from `build_menu` |
| `BuildingDetail` | "Research tree [T]" | from `research` |

With the default bindings every string reads exactly as it does today, so the scenarios that
check these texts pass unchanged. When a controller is in use, the same call will return its
button's name or glyph (a later changeset), so the text follows whichever device the player last
touched.

## What comes after (the road to controller play)

Not in this changeset; listed so the design above is judged against where it leads. Each is its
own changeset, roughly in this order:

1. **Key remapping in Options:** a Keys section listing the rebindable actions by context, a
   click to capture the next key or mouse button, conflicts within a context flagged, Reset
   section, and the player's bindings kept in an `input` section of `settings.cfg` (only those
   that differ from the defaults, so a new default reaches players who never changed it).
2. **Gamepad flight:** controller defaults for the space actions (the left stick for pitch and yaw,
   triggers for throttle and fire, bumpers for roll, face buttons for cruise, match, land,
   view), the stick through `FlightStick.Shape`'s curve, a deadzone, rumble on hits and the cruise
   drive, a Gamepad heading in Options, and a scenario command that holds a stick.
3. **Gamepad on the planet:** walking and the camera on the sticks, harvesting and the planet's
   actions on buttons, and placing buildings with a controller. Walking by stick is a new player
   intent (a direction rather than a clicked destination), so it touches the sim's intent seam.
4. **Gamepad in the UI:** the menus, dialogs, build menu, research tree, and building panels
   driven without a mouse: either a stick-driven pointer that clicks like a mouse, or focus moved
   between controls with the d-pad (today buttons take no focus on purpose). To decide in that
   changeset; a pointer is far less work, focus is the better feel.
5. **Prompts per device:** the labels and glyphs follow the last device used (keyboard and mouse,
   Xbox, PlayStation), and controller remapping joins the Keys section.

## Not in this changeset

- Any change to what a key does, or any new key.
- Remapping, controller bindings, and glyphs (above).

## Tests and docs

- **Integration tests:** every scenario passes unchanged. That is the main check, since the
  change is meant to be invisible; the scenarios press keys across the planet, space, menus,
  chat, and the trainer.
- **Snapshot:** `input` (each action's id, context, and the labels of its bindings), so a scenario
  can check the defaults and, later, a remap.
- **A new check:** an engine-free test over the table that no two actions in one context share a
  default binding (`global` counted in every context), and that every action has a label.
- **A guard against regressions:** the test project's seam-style check, or an analyzer, that no
  presentation file outside `InputActions` names `Key.` for a binding (text editing allowed by name).
- **Blueprints:** a new `input.md` (the actions, their contexts, defaults, and labels, and what
  stays pointer input), presentation.md (the controls now read through actions), space.md
  ("Controls" naming the actions), ui-style.md (key names in text come from the labels),
  testing.md (the `input` snapshot field and the check), blueprints/INDEX.md.

## Open questions

None left; see "Decided in review".

## Decided in review

1. One action per meaning, not per key: a key that means two things is two actions, and Land is
   one action on the planet and in space.
2. F3 is an action (`debug_overlay`) but stays off the remapping list, since it is a developer key.
3. Esc always triggers `menu`, whatever else `menu` is bound to, so remapping can never lock a
   player out of the menus.
4. The guard against reading keys directly is a test over the source, in the seam check's style;
   an analyzer only if the test proves too blunt.

## Implementation notes

- **A `menus` context:** Enter both opens the chat line and confirms on the main menu and the away
  summary, so the draft's one Enter action became two: `chat` (`world`, read only outside modals)
  and `confirm` (`menus`). Contexts are `global`, `menus`, `planet`, `space`, and `world` (planet
  and space); `chat`, `chat_command`, `debug_overlay`, and `land` are `world`, since none of them
  does anything on the main menu.
- **Conflicts are checked at launch,** not in an engine-free test: the table uses Godot's input
  event types, which a test without the engine cannot build. `Register` throws when two actions
  whose contexts overlap share a binding, so any run, the headless check included, fails at once.
- **The snapshot field is `actions`,** not `input`, which already holds the keys a scenario is
  holding.
- **Labels:** the left mouse button reads "Click", so the flight controls line keeps "Click fire".
  Test and headless runs name the US key, so scenario text never depends on the machine's layout.
- **`Dialog.OnKey`** takes the `InputEventKey`, so a modal reads its own toggles (B for the build
  menu, T for research, Enter for the away summary) through their actions.
- **Esc in build mode** is the `menu` action there too: it leaves build mode (or a road line) and
  stops; outside build mode it opens the game menu as before.
- **The regression guard** is `InputSourceTests` in the integration test project, which reads the
  presentation sources without launching Godot.
- **Scenarios** pass unchanged: `press` and `hold` inject key events through `Input`, which sets
  action state as a real key does. The new `input` scenario checks the table through the snapshot.
