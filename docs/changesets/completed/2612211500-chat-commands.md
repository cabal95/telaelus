# Chat and Admin Commands

- Status: Implemented
- Id: 2612211500-chat-commands
- Depends-on: 2612211417-guns-on-the-reticle

## Summary

A chat line for the game, opened with Enter (or `/`, which starts a command), with a short log
of messages at the bottom right of the play view. A line starting with `/` is a command: a first set of admin
commands for testing and for getting past a problem to look at the real thing, such as `/give
iron_ore 200`, `/give hull_plate 20`, `/give raw max`, `/spawn practice`, `/fuel max`, `/tp Field B`, and `/research
complete all`. The chat log and the command runner live in the sim, so multiplayer can carry
them later; every command asks whether the sender is an admin, which the local player always is
for now.

## Motivation

Testing a change in the game means getting to the state that shows it: resources for a
building, a target in space, a project researched, a ship refueled. Today that takes a scenario
file, or the live control port with `curl`, or playing up to it. The scenario commands already
do most of this, but not from inside a game being played. A chat line gives them a home in the
game, and later the same line carries player chat in multiplayer, with admin commands gated by
who sent them.

## Design

### 1. The chat line

- **Opening it:** Enter opens the chat line; `/` opens it with `/` already typed. Escape closes
  it without sending; Enter sends and closes. While it is open, typing goes to it, not to the
  game (no W flying the ship, no B opening the build menu); the game keeps running. Up and Down
  step through what was sent before (the last 50, this session).
- **The log:** the chat line and the latest lines above it sit in the bottom-right corner, in
  both the planet and space views, clear of the building detail and inventory windows on the
  left. The lines share one dark panel. Closed, it shows the last 8; once the newest is 10 s old
  the panel and its lines fade out together, and a new line brings all of it back, the older lines
  included. While the line is open the last 12 show without fading.
- **The minimap moves to the top right,** `Gap` under the top bar, so the chat has the corner on
  a planet. The notifications stack from `Gap` under the disc while it shows, and under the top
  bar as before while it is hidden. A plain message shows as "You: hello"; a command shows the line typed (dim)
  and its reply under it: the accent color when it worked, the short color when it did not.
- **Completion:** while a `/` command is typed, a list above the line shows the top 8 matches
  for the word being typed, in whatever place it is in the command: command names first, then
  each argument's choices (resources and groups for `/give`, points of interest for `/tp`,
  buildings for `/build`, projects for `/research`, words like `max` and `all`), with the
  command's usage under them ("/give <resource|group> <amount|max>"). Names that
  start with what is typed come first, then names that contain it. Tab takes the first match
  and pressing it again steps to the next.
- **Where it lives:** the presentation draws the chat (`ChatView`); the sim keeps the log
  (`ChatLog`: sender, game time, text, and kind: message, command, reply, or error). The log is
  not saved.

### 2. Commands

- **Parsing:** a command is `/name` and arguments split on spaces. Names and words are matched
  without regard to case.
  `/help` lists the commands; `/help give` shows one command's usage and examples. An unknown
  command, or arguments that do not fit, reply with the usage and change nothing.
- **Admins:** each command is marked admin or not (all of the first set are admin). The runner
  asks `IsAdmin(sender)` before running an admin command; for now the local player is always an
  admin. A refusal replies "Only an admin can use /give".
- **Where they run:** the runner (`ChatCommands`) is in the sim's session, so a command that
  changes the game's state is a sim action, like a player command, and multiplayer can send the
  line to the host later. Commands that need the view (riding along, the build pointer) reach it
  through an interface the presentation provides (`IChatView`).
- **Logged and counted:** every command run is written to the game's log, and the session counts
  the admin commands run in this game (`AdminCommandsUsed`, saved), so a save shaped by them says
  so (shown nowhere yet; there for bug reports and balance runs).
- **Names:** every name a command takes is the game's own name in lowercase with each run of
  whitespace swapped for `_`: resources ("iron_ore", "iron", "hull_plate", "steel_beam"),
  buildings ("cargo_launcher"), research projects, and points of interest ("ii", "field_b",
  "home_station"). Completion lists them in that form. An unknown name replies with the nearest
  names ("No resource iron_ingot. Did you mean iron or iron_ore?").

### 3. The first command set

Taken from the scenario commands an admin would use while playing; the input, UI, and test-only
ones (press, click, drag, expect, screenshot, wait, and the map editing ones) stay in scenarios.

**Resources**

- `/give <resource|group> <amount|max>`: any resource, raw, refined, or a factory item
  (`/give hull_plate 20`). On a planet into the base's storage, in space into the ship's hold,
  never past the storage limit: `max` fills to the room storage has for it, and an amount past
  the room gives what fits and says how much ("Gave 150 Iron Ore (storage full)"). Resources
  with unlimited storage take 1,000 for `max`. Groups: `raw` (deposits and terrain-sourced) and
  `all` (every resource with a limit of its own: the raw ones and the fluids and fuels such as
  Rocket Fuel, Hydrogen, and Fuel Rods). Neither group takes anything that shares the Cargo pool
  (Iron, Steel, Hull Plate, and the other made goods and items): they compete for one space, so
  "max of all of them" has no clear meaning. Those are given one at a time, where `max` fills
  the pool's free room with that one.
- `/take <resource|group> <amount|all>`: removes it from the same place, to test running short.

**The ship**

- `/fuel <amount|max>` and `/hull <amount|max>`: set the ship's fuel and hull (`setShip`).
- `/repair`: fuel and hull to full in one.
- `/wreck`: wreck the ship in space, to test the tow (`setShip wreck`).

**Moving around** (in space)

- `/tp <point> [distance]`: put the ship near a point of interest, at rest with its nose toward
  it (`moveShip near`; default 2 km off, or 6 km over a planet's field).
- `/tp over <planet> <altitude>`: over a planet at an altitude (`moveShip over`).
- `/face <point>`: turn the nose to a point (`aimShip`).

**Space AI**

- `/spawn practice [scale] [distance] [speed]`: the target practice Patrol (`targetPractice`;
  speed as a percent, `/spawn practice 1 600 30`).
- `/spawn fight [teams] [distance]`: an arena fight ahead (`spawnFight`; `2v2`, `1v1`).
- `/wake`: wake the nearest patrol (`wakePatrol`).
- `/kill`: destroy the nearest awake AI ship as a last hit would, leaving its salvage
  (`setPatrol 0`); `/kill all` every awake one.
- `/ride [id]`: ride along with the nearest AI ship, or one by id (`rideAlong`).

**The planet**

- `/build <building> [level]`: place a building, built and free, at the build pointer, facing as
  the build tool would (`placeBuilding`); fails as placement would.
- `/research complete <project|all>`: finish a project (fee counted as paid), or every one
  (`setResearchProgress`); `/research start <project>` starts one.
- `/time <0 to 1|dawn|noon|dusk|midnight>`: the time of day (`setTimeOfDay`).
- `/reveal`: clear the fog of war on the planet.
- `/kit`: deploy an outpost kit free while scouting (`deployKit free`).
- `/field <resource> [amount]`: a resource field on the map cell under the build pointer
  (`placeResource`; the biome's amount by default); `/field amount <n>` sets the remaining
  amount of the field under the pointer (`setResourceAmount`), and `/field remove` removes it.

**Time**

- `/speed <0.25 to 8>`: how fast the game runs, planet and space alike: the sim clock takes that
  many times the frame's time each frame (more fixed steps a frame, never longer ones, so the
  results match a normal run). Not saved: a load or a new game starts at 1. While it is not 1, a
  small "Speed ×4" shows at the top center, under the top bar. `/speed` alone sets 1.
- `/away <duration>`: count game time as passed away from the planets ("10m", "2h"), as
  `advanceSpaceTime clockOnly` does, to test what away time brings back.

**Help**

- `/help [command]`.

### 4. For tests

- A scenario command `chat` types a line and sends it, as the player would: `{ "chat":
  "/give iron_ore 200" }`.
- The snapshot's `chat` lists the log's latest lines (kind and text), and `chatOpen` whether the
  line is open.

## Code changes

- `Telaelus.Sim/Sessions/Chat/` (new): `ChatLog`, `ChatLine`, `ChatCommands` (parsing, the
  registry, `/help`, the admin check), `ChatNames` (resource, group, point, building, and
  project matching with suggestions), and one class per command family (`GiveCommands`,
  `ShipCommands`, `SpaceAiCommands`, `PlanetCommands`, `TimeCommands`), each calling the same sim
  methods the scenario commands call.
- `Session`: `Chat` (the log and runner), `IsAdmin`, `AdminCommandsUsed` (saved).
- `SimClock` (or where the frame feeds it): a speed factor on the time it takes per frame, for
  `/speed`, with a cap on steps per frame as today.
- `Simulation.DebugTools`: `TakeFromStockpile`, and `max` support through `RoomFor`.
- `Telaelus/Presentation/Ui/ChatView.cs` (new): the line, the log, history, the completion list,
  and Tab; it implements `IChatView` for the view-bound commands.
- `GameRoot`: Enter and `/` open the chat; game keys are held off while it is open.
- `CommandExecutor` and the schema: the `chat` command; `StateSnapshot`: `chat`, `chatOpen`.
- The scenario commands that admin commands copy keep working as they are; where both need the
  same logic it moves into the sim (for example the nearest-awake-ship lookup behind
  `setPatrol`).

## Blueprint updates

- A new blueprint, `chat.md`: the chat line and log, commands and their parsing, the admin
  check, and the command list (the authoritative list from now on).
- presentation.md: the chat's place in the view and its hold on input; the minimap at the top
  right, and the notifications starting under it.
- ui-style.md: the minimap's and the notifications' places.
- saving.md: `AdminCommandsUsed`.
- testing.md: the `chat` scenario command, the snapshot fields, the tests, and the scenario.
- blueprints/INDEX.md: the new blueprint.

## Open questions

None left; see "Decided in review".

## Decided in review

1. `/give` and `/take` go to the base's storage on a planet and the ship's hold in space, with no
   choice between them, and never past the storage limit.
2. The save counts the admin commands run (`AdminCommandsUsed`), with no display yet.
3. Enter and `/` open the chat line; Escape closes it.
4. `/field` and `/speed` join the first set; `/save`, `/load`, and `/god` stay out.
5. The game's own names only, every run of whitespace as `_` ("hull_plate"), with the
   completion list (top 8 matches for the word being typed, in any place in the command) and
   suggestions for a miss. The chat sits at the bottom right.
7. (After the first build) The log gets one panel behind all its lines, fading as a unit, in
   place of a backing per line: lines of different lengths made a ragged stack, and a faded line
   beside a shown one read as noise. A new line brings back the last 8, older ones included,
   so the panel keeps a steady size and the context around a reply shows.
8. (After the first build) The minimap moves to the top right with the notifications under it,
   freeing the bottom-right corner for the chat; "Speed ×4" moves to the top center.
6. No `refined` group: made goods share the Cargo pool, so a group of them has no clear `max`.
   `all` skips the Cargo pool for the same reason.

## Verification

- Sim tests (`ChatCommandsTests`): parsing (case, unknown commands, bad arguments
  replying with usage); `/give` of one resource, a factory item (`hull_plate`, `max` filling the Cargo pool's room),
  `raw` and `all` (taking nothing from the Cargo pool), `max` to the room, past the room, into the hold in space, and with a misspelled name suggesting;
  completion (the top 8 for a partial word in each place); `/take`; `/fuel`, `/hull`, `/repair`;
  `/research complete`; `/time`; `/field`; `/speed` stepping the clock that
  many times as fast with the same results; a non-admin refused; `AdminCommandsUsed` counted and saved.
- Scenario `chat` (new): Enter opens the line and W does not move the player while it is open;
  `/give iron_ore 200` fills storage and replies; `/give hull_plate 20`; `/give all max`; the completion list for
  `/give hu`; a bad command replies with its
  usage; in space `/spawn practice`, `/fuel 10` then `/repair`, `/tp Field B`; Escape closes the
  line; the log's panel fades, and a new line brings it back with the older lines.
- Scenario `minimap`: its clicks at the disc's new place; the notifications start under the top
  bar while it is hidden and under the disc while it shows (`ui.toastsTop`).
- All three test projects pass; the headless check is clean.

## Implementation notes

- **Admins:** `Session.IsAdmin` is true for the local player (`ChatCommands.Player`, "You") and
  no one else, rather than for every sender, so the refusal has a real path and a test; nothing
  changes in single-player.
- **`/tp`** puts the ship past a planet's surface or a point's arrival sphere by the distance
  (1,000 m by default), on the side it came from, rather than a fixed 2 km from the center: a
  field's center is inside its rocks, and its arrival sphere is the edge the cruise drive uses.
- **`/ride [id]`** takes the AI ship's id (the snapshot's), as `rideAlong` takes it plus one.
- **`/spawn fight`** numbers its fights from arena seed 1, a new fight each time.
- **No quoted arguments:** with every name written with `_`, nothing needs them.
- **Suggestions** list only names that share the first two letters of a miss or are one edit
  from it, nearest first; without that, `/giv` also offered `kit` and `tp`.
- **Moved into the sim:** `StarSystem.MoveShipNear`, `FaceShip`, and `NearestAwakeAiShip`, which
  `moveShip near`, `aimShip`, and `setPatrol` used inline; they build the rotation with
  `CruiseDrive.LookRotation`, since the sim may not use Godot's `Basis` (`SeamTests`).
- **The log fades by the frames' time,** not the wall clock: a scenario's fixed frames run faster
  than real time, so the 10 s fade is measured in game frames.
- **Placement:** in the first screenshots the minimap covered the chat on a planet and the log
  ran over the bright cockpit console in space. The chat sits 44 units above the bottom in space,
  clear of the controls line, and its panel keeps it readable over the console.
- **The stack's top** is `Notifications.Top`, set by `GameRoot` each frame from whether the
  minimap shows (`Minimap.Bottom`), and shown in the snapshot as `ui.toastsTop`.
- **The scenario command** also takes `{ "type": "..." }`, typing into the chat line without
  sending, so a scenario can check the completion list.
- **`/speed`** lives in `SimClock.Speed`; the backlog cap grows with it, so 8x at 30 frames a
  second runs 8 steps a frame. `GameRoot` makes a new clock for each game, so it starts at 1.
- Tests: sim 803 (18 new in `ChatCommandsTests`), bots 158, integration 135 (the new `chat`
  scenario), all passing; headless check clean.
