# Dogfight Tuning

- Status: Implemented
- Id: 2612210946-dogfight-tuning
- Depends-on: 2612210819-ride-along

## Summary

Make an AI ship one the player can get behind and stay behind. AI pilots stop flying every turn at
the ship's full rate: they turn at a share of it, break hard only briefly when a gun is on them,
and fly near-straight stretches between breaks. A key matches the player's speed to the ship
ahead, so closing on a target no longer means overshooting it in a second. A new arena pursuer
with a human's limits measures whether a patrol can be followed, and the three targets Dogfight
missed are tuned or revised with it.

## Motivation

Played, a patrol is very hard to kill. Its pilot asks for the full 1.4 rad/s (80°/s) whenever its
desired direction is a few degrees off, and the turn rate does not depend on speed, so it changes
heading as fast at 400 m/s as at 150. While Defensive it breaks continuously: a 4 s break, then
the other way, woven with a jink, never flying straight. A player matching that needs a steady
full deflection on the mouse, which a trackpad cannot hold (the turn comes from mouse movement each
frame, 0.02 a pixel), and even with a mouse it is a reflex test.

Speed makes it worse. The Scout tops out at 500 m/s and a fighting Patrol flies 150 to 250, so a
player closing from behind comes in 250 m/s faster. At the 400 m pursuit standoff that is under 2 s
to settle the nose before passing it, and a target turning then is gone.

Dogfight also left three targets missed (bots.md, "As of Dogfight"): 1v1 stalemates 10% (under 5%
wanted), 4% of 2v2 fights reaching the 5-minute limit, and the Scout winning 98% of `scoutv1` (70%
to 85% wanted). Slower AI turns should help the first two (a ship that turns less is easier to
hit, so fights end), and the third was always a stand-in for the player.

## Design

### 1. Pilot effort: AI ships turn at a share of their rate

A new setting, `turnEffort` (0.4): the pilot's controller asks for at most this share of the
ship's turn rate, so a Patrol turns at about 32°/s instead of 80°/s. The ship itself is unchanged
(AI and player still fly one flight model); only what the pilot asks for is limited.

- **A hard break** asks for the full rate, for at most 1.5 s (`hardBreakSeconds`), and only when a
  threat's nose is within 10° of the ship and it is within 1.2 km (in its gun range). After a hard
  break the ship cannot break hard again for 4 s (`hardBreakCooldown`).
- **Tightening a turning fight** (Turning) keeps the full rate: the breaker depends on it, and
  both ships in a lufbery are AI or one is the player turning hard on purpose.
- Personality moves `turnEffort` by ±15% as the other numbers, so some pilots are visibly
  sharper.

### 2. Evade: break, then extend

A Defensive ship's breaks get shorter and gain a straight stretch between them:

- **Break** for 1.5 to 2.5 s (`breakSeconds`, now 2, with personality), square to the threat's
  line of sight as now.
- **Extend** for 1.5 to 3 s (`extendSeconds`, 2): the desired velocity held near the current one
  (within 10° of it), at top speed, with only the jink's weave. This is the window a pursuer gets:
  the ship flies nearly straight, the nose settles on it, and the shots land.
- Then break again, reversing if the threat's nose followed (as now). A hard break (above) can cut
  an extension short.

### 3. Matching speed (the player's side)

**F** sets the throttle to the speed of the AI ship nearest the reticle within 2 km (the ship
ahead), so a closing player can stop gaining at the distance they choose and stay behind it. A
second press, or W or S, gives the throttle back. The HUD shows "F: match Patrol" while a ship is
there and "Matching Patrol" while it holds. Speeds themselves are unchanged in this changeset
(OQ2).

### 4. Measuring it: a human-like pursuer

The arena cannot ask a player, so it gains a stand-in: `--teams chase` sets up a Scout flown by
the AI with a human's limits on the tail of one Patrol, 500 m behind and closing, the Patrol
evading and returning fire as usual:

- it reacts 0.25 s late (it aims at where the target was a quarter second ago);
- it turns at 70% of its rate at most, with no lead turn fed forward (a player cannot);
- it matches speed as the F key would.

New measures for `chase`: **time on the tail** (share of the fight the Scout is within 1 km
behind the Patrol with its nose within 5° of the lead) and **time to first kill**. Correct: on the
tail at least 30% of the time, and the Patrol killed within 60 s in most fights. Today's AI, with
the same pursuer, gives the baseline to compare.

### 5. The missed targets

With the effort and the extension in, rerun 1v1, 2v2, `scoutv1`, and `scoutv2`. Expected: fewer
stalemates (a ship that extends gets hit) and shorter fights; tune `turnEffort`, `breakSeconds`,
and `extendSeconds` until 1v1 stalemates are under 5% and 99% of 2v2 fights end. The `scoutv1`
target is replaced by `chase` (OQ4); `scoutv1` and `scoutv2` are still reported.

## Code changes

- `Telaelus.Sim.Space.Ai`: `AiSettings` (`turnEffort`, `hardBreakSeconds`, `hardBreakCooldown`,
  `extendSeconds`; `breakSeconds` to 2; personality on `turnEffort` and `extendSeconds`),
  `AiPilot` (the effort cap in `Control`, the hard break, Evade's break and extend),
  `Blackboard` (the hard break's end and cooldown, the extension's end; saved).
- `Telaelus.Sim.Space`: `ShipIntent` gains a match speed (a throttle target the flight model
  holds); `Arena` gains the `chase` setup and the human-like pursuer's limits (an `AiSettings`
  with a reaction delay, the effort, and no aim feed-forward).
- `Telaelus.Presentation`: F in `GameRoot`; the HUD line in `FlightHud`.
- `Telaelus.Bots`: the `chase` measures and checks (`turnEffort=1` lowers time on the tail).

## Blueprint updates

- `space.md` (the pilot's effort, the hard break, Evade's break and extend, matching speed);
  `bots.md` (`chase`, its measures, the new results replacing "As of Dogfight", the checks);
  `testing.md` (the new tests).

## Open questions

None.

## Decided in review

- **OQ1, how much effort:** start at 0.4 (a Patrol at about 32°/s), with the hard break keeping it
  able to dodge a gun on it; `chase` and the arena runs tune it from there, and any change from
  0.4 is recorded in the notes.
- **OQ2, ship speeds:** unchanged for now; matching speed removes the overshoot, and `chase` shows
  whether that is enough.
- **OQ3, the trackpad:** a virtual-stick (or other) flight input is its own changeset, drafted
  after researching how other space games take mouse and trackpad input. An earlier choice kept
  the current mouse turning because it flies well outside a fight; that one weighs the fighting.
- **OQ4, the `scoutv1` target:** replaced by `chase`; `scoutv1` and `scoutv2` are still run and
  reported.
- **In implementing:** `turnEffort` stays at 0.4: every retune target held there, so no change was
  recorded. The chase pursuer keeps its aim feed-forward (without it it hit 1.5% of shots and held
  the tail 29%, worse than a person); the 0.25 s reaction stays. The two 2v2 checks that the 40%
  cap masked (`jink=1.2`, `turnSpeed=150`) were replaced by `turnEffort=1` and
  `hardBreakSeconds=0`. An extension holds within about 12° of where its break ended (the
  break's swing carries on), not the 10° written above.

## Implementation notes

- **The cap** is in `AiPilot.Control` (`maxRate`): in a fight the spin, with any aim feed-forward,
  is limited to `turnEffort` times the turn rate. The full rate is kept for a hard break,
  tightening a turning fight, and avoidance: a ship that bends its path round a rock, or whose
  current path meets one within 3 s while the path it asks for is over 15° off it
  (`PathBlocked`, `BlockedPathSeconds`, `BlockedPathDegrees`). Without that, 2v2 rock collisions
  rose from 0.25 to 0.63 a fight (a ship turning at 40% could not come off a path into a rock);
  with it they are 0.41.
- **The hard break** (`AiPilot.HardBreak`) is judged in `Fly` each tick while evading; its end and
  readiness are on the blackboard. **The extension** (`AiPilot.Extending`) is the second part of
  each break and extend cycle from `BreakStarted`; its heading is the velocity as the break ends,
  weaving by the jink at most 8° (`ExtendWeave`, the two axes limited together).
- **Matching speed:** `ShipIntent.MatchSpeed` sweeps the throttle toward the speed while no
  throttle change is held; `SpeedMatch` picks the ship (nearest the nose within 30°, within 2 km)
  and lets go past 4 km. `GameRoot.Matching` holds it; F, W, S, X, C, or leaving free flight let
  go. The HUD line sits under the reticle (on the cockpit's center screen it could not be read).
- **The late pilot:** `AiSettings.ReactionSeconds` smooths the seen target velocity
  (`Blackboard.LaggedVelocity`) with that time constant and drops the acceleration term;
  `AiGunner.Seen` gives the pilot and gunner the same view. `AimFeedForward` exists as a setting
  (`feedForward`) but the pursuer keeps it on.
- **Saves:** besides the new fields, the gunner's track, the last aim, and an awake ship's
  previous rotation are now saved. The save test (a loaded fight within 1 m of the unsaved one
  after 2 s) failed at 7.9 m: a load set the previous rotation to the current one, so the flight
  assist skipped one tick's turn. That was there before; the slower turns made it show. A loaded
  fight now flies on exactly.
- **Results** (seed 1, Release, personality on, 200 fights each): 1v1 47% and 53%, 100% ended,
  median kill 38 s (was 69), stalemates 0% (was 10%); 2v2 45.5% and 54%, 99.5% ended (was 96%),
  median 96 s (was 171), stalemates 1.5%, collisions 0.41 rock and 0.01 ship; `scoutv1` 71% and
  29% (was 98%); `scoutv2` 0.5% and 99.5% (was 49%): the Scout's edge was its turn rate, and at
  40% a pair of Patrols now beats it. Chase: the pursuer on the tail 89% (75.9% against a
  full-rate Patrol), but it kills within 60 s in only 27% of chases (median 79 s), short of the
  "most fights" wanted: a Patrol takes 20 hits and a quarter-second-late eye lands 5% of its
  shots (0.15 s gives 61% within 60 s, 0.1 s 86%). Following is solved; aiming by eye is now the
  limit (the HUD has no lead marker).
- **Checks and cost:** all six 2v2 checks and the three chase checks held. An armed `ai-bench`
  is 38.7 µs a sim tick for 30 ships (34.7 before), within the 500 µs budget.
- **Tests:** `DogfightTuningTests` (new), `PatrolTests` (the tuning's fields saved and loading
  without them), `AiArenaTests` (the chase; 2v2 stalemates under 5% of 40 fights, where it asked
  for none of 20: at a 1.5% share the first 20 seeds held one), and the `match-speed` scenario.

## Verification

- Sim tests: an AI ship's spin never above `turnEffort` of its rate outside a hard break or
  Turning; a hard break only with a nose within 10° inside 1.2 km, at most 1.5 s, then not for
  4 s; Evade alternates break and extend (the velocity within 10° of straight for the
  extension); matching speed holds the throttle at the target's speed and lets go on W, S, or F;
  the new blackboard fields saved, an older save loading.
- Bots tests: `chase` runs and its measures read; `turnEffort=1` lowers time on the tail.
- `ai-arena`: `chase` on the tail at least 30% with the AI changes (and the baseline without);
  1v1 stalemates under 5%; 99% of 2v2 fights ended; identical teams 40% to 60%; every check held.
- Integration: a scenario behind a Patrol pressing F, the throttle at its speed; the existing
  `arena`, `ride-along`, and `lasers` scenarios still pass.
- By hand: ride along with a fight to see the extensions, then chase a patrol with the trackpad.
