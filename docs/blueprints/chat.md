# Chat Blueprint

## Overview

The chat is a line the player types into during play, with a short log over the play view. A line
that starts with `/` is a command; the first commands are admin commands for testing and for
getting past a problem to look at the real thing (resources, the ship, space AI, the planet, and
time). The log and the command runner live in the sim's session, so multiplayer can carry them
later; each admin command asks whether its sender is an admin.

## Current state

### The chat line and log (`ChatView`, `GameRootChat.cs`)

- **Opening it:** Enter opens the chat line; `/` (or the keypad's `/`) opens it with `/` typed.
  Neither opens it while a modal is up or the game stands still (the game menu, the save
  dialogs). Escape closes it without sending and without opening the game menu; Enter sends the
  line and closes it. Up and Down step through the lines sent this session (the last 50).
- **While it is open** typing goes to it: key events stop at the text box, and the keys the game
  polls (W, S, A, D, Space, Ctrl, E) are read as not held (`worldInput`), so the ship keeps its
  throttle. The game keeps running.
- **The log:** the latest lines on one dark panel (`PanelBox`, as the completion list), the
  chat's full width, `SmallSize`: a message as "You: hello" (text color), a command as typed
  (dim), its reply in the accent color, or why it did nothing in the short color. Lines have no
  backing of their own. Closed, the panel shows the last 8 lines, and once the newest is 10 s old
  the panel and its lines fade out together over 1 s (by the frames' time, so a scenario's fixed
  frames fade it too); a new line brings it all back, the older lines included, and starts the
  10 s again. Open, the last 12 show without fading. With no lines yet the panel is hidden. Every command, reply, and error is also printed to the game's log
  (`[chat] You Reply: ...`).
- **Where it sits:** 440 units wide in the bottom-right corner, 16 units from the right edge:
  on a planet 16 above the bottom, clear of the building detail and inventory windows on the left
  and of the minimap at the top right; in space 44 above the bottom, clear of the controls line
  (`Place`).
- **Completion:** while a command is typed, a panel above the line lists the top 8 choices for
  the word being typed (`ChatCommands.Complete`), in whatever place it is in the command: command
  names first, then each argument's choices; names that start with what is typed come before
  names that contain it. Under them, the command's usage. Tab replaces the word with the first
  choice, and pressed again with the next (shown in brackets).
- **Speed:** while the game runs at another speed than 1, "Speed x4" shows at the top center,
  `Gap` below the top bar (`ShowSpeed`, warning color).

### Commands (`Sessions/Chat`)

- **The log** (`ChatLog`): the session's latest 100 lines (`ChatLine`: a rising sequence number,
  the game time, the sender, the kind: `Message`, `Command`, `Reply`, or `Error`, and the text).
  Not saved.
- **The runner** (`ChatCommands`, the session's `Chat`): `Send(sender, text)` adds a plain line as
  a message; a line starting with `/` is split on spaces, the first word naming the command
  (without regard to case). An unknown command replies with the nearest names and "/help lists
  them". An admin command from a sender who is not an admin (`Session.IsAdmin`: the local player,
  `ChatCommands.Player`, is; no one else is yet) is refused ("Only an admin can use /give").
  Otherwise the command runs against the session (`ChatContext`) and its reply joins the log; a
  command that cannot do what was asked throws `ChatError` (or the sim's own refusal), and that
  message joins the log as an error, with nothing changed. Each admin command that runs counts
  in `Session.AdminCommandsUsed`, which is saved (saving.md).
- **The view's part** (`IChatHost`, implemented by `GameRoot`, `ChatCommands.Host`): the fine
  cell under the build pointer, where the build tool would place a building there, riding along,
  and the game's speed (`SimClock.Speed`). A command that needs it with none (the sim's tests)
  replies "This command needs the game's view."
- **Names** (`ChatNames`): every name a command takes is the game's own name in lowercase with
  each run of whitespace (or a comma) as one `_`: resources ("iron_ore", "iron", "hull_plate"),
  buildings ("cargo_launcher"), research projects ("material_transfer"), and points of interest
  ("ii", "field_b", "home_station"). A miss replies with up to three names that share its first
  two letters or are one edit from it, nearest first ("No resource iron_ingot. Did you mean
  iron_ore or iron?").
- **Arguments** (`ChatArgs`): numbers are 0 or more; `max` (or `all` for `/take`) where a
  command takes it; durations as "90", "90s", "10m", or "2h". A missing or bad argument replies
  with the usage.

### The commands

Every command but `/help` is an admin command.

| Command | What it does |
|---|---|
| `/give <resource\|raw\|all> <amount\|max>` | Resources into the base's storage on a planet, or the ship's hold in space, never past the room there: `max` fills it, more than the room gives what fits ("Gave 10 Iron Ore (storage full)."). Storage with no limit takes 1,000 for `max`. `raw` is every deposit and terrain-sourced resource; `all` every resource with a limit of its own (the raw ones and the fluids and fuels). Neither takes what shares the Cargo pool (Iron, Steel, Hull Plate, and the other made goods): those go one at a time, `max` filling the pool's room with that one. |
| `/take <resource\|raw\|all> <amount\|all>` | Takes them out of the same place. |
| `/fuel <amount\|max>`, `/hull <amount\|max>` | Sets the ship's fuel or hull (within their limits). |
| `/repair` | Fuel and hull to full. |
| `/wreck` | Wrecks the ship in space, to test the tow. |
| `/tp <point> [distance]` | In space, puts the ship at rest outside a point of interest (past a planet's surface or a point's arrival sphere by the distance, 1,000 m by default), on the side it came from, nose toward it. |
| `/tp over <planet> <altitude>` | Over a planet at an altitude, level and at rest. |
| `/face <point>` | Turns the nose to a point of interest, at rest. |
| `/spawn practice [scale] [distance] [speed %]` | The target practice Patrol (space.md), by default x1, 1,000 m ahead, at 50%. |
| `/practice <speed %>` | Sets every practice target's speed to that share of its top speed, 0 to 100: "Target speed 30% (120 m/s)"; with none, "No practice targets." A bare `/practice` replies with its usage. |
| `/spawn fight [teams] [distance]` | An arena fight (bots.md) of those teams (1v1 by default) 2,000 m ahead, each a new fight of arena seed 1. |
| `/wake` | Wakes the patrol nearest the ship. |
| `/kill [all]` | Destroys the awake AI ship nearest the ship as a last hit would, leaving its salvage; `all` every awake one. |
| `/ride [id]` | Rides along with the nearest AI ship, or the one with that id. |
| `/build <building> [level]` | On a planet, places a building at the build pointer, built and free, facing as the build tool would; refused where placement would refuse it. |
| `/field <resource> [amount]` | A field of a deposit on the map cell under the build pointer (the biome's amount by default). |
| `/field amount <n>`, `/field remove` | Sets the amount left in the field under the pointer, or removes it. |
| `/research complete <project\|all>` | Completes a project (its fee counted as paid), or every one. |
| `/research start <project>` | Starts a project as the research tree would. |
| `/time <0 to 1\|dawn\|noon\|dusk\|midnight>` | The planet's time of day (dawn 0.2, noon 0.5, dusk 0.8, midnight 0). |
| `/reveal` | Clears the planet's fog of war. |
| `/kit` | While scouting, deploys an outpost kit, free, at the nearest spot to the player facing north. |
| `/speed [0.25 to 8]` | Runs the game that many times as fast, planet and space alike; alone, 1. Not saved: a new game or a load starts at 1. |
| `/away <duration>` | In space, counts that much game time as passed away from the planets without stepping anything. |
| `/help [command]` | Lists the commands, or shows one's usage and help. |

## Related

- space.md: the ship, the target practice Patrol, AI ships, and riding along.
- saving.md: `AdminCommandsUsed`.
- simulation.md: `SimClock.Speed`.
- testing.md: the `chat` scenario command, the snapshot's `chat`, `ChatCommandsTests`, and the
  `chat` scenario.
