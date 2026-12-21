# Guns on the Reticle

- Status: Implemented
- Id: 2612211417-guns-on-the-reticle
- Depends-on: 2612211159-combat-hud

## Summary

The player's wingtip guns aim down the reticle's line of sight instead of the ship's nose line,
so a bolt fired with the reticle on the lead marker hits, in the cockpit and the outside view
alike. The reticle stays at the screen's center, and becomes a crosshair whose center is exact.

## Motivation

In play, the player has to aim a few pixels above the lead marker to hit, even straight behind
a target. The guns converge on the line of the ship's nose (Combat HUD), but the reticle is a "+"
label at the screen's center, which is not on that line:

- **The glyph sits high.** The "+" renders with its center about 4 UI units above the screen's
  center (measured on a 1280×720 frame).
- **The eye is not on the nose line.** In the cockpit the eye is 0.9 m above it (the Scout's
  `EyePoint`), about 1 unit low at 400 m. In the outside view the camera is 7.2 m above and 35 m
  behind the ship, so the guns meet about 8 units below the center at 400 m, and it turns after
  the ship with a lag, so in a turn the guns point somewhere else again.

A Patrol 400 m away is about 7 units tall, so 5 units (cockpit) to 12 units (outside) of error is
a miss. The lead marker itself is right: it is the point in space the bolts must reach.

Moving the reticle to where the guns meet was weighed and set aside: it would shift with the
target's distance and wander in a turn. Bending bolts in flight to meet the reticle was set aside
too: the bend would show (bolts cover 600 m in 0.3 s), and the hit test would have to follow it.
Angling the guns gives the same result with straight bolts, and the angle needed is under 1°.

## Design

### 1. The aim line

The player's intent carries the reticle's line of sight in the ship's frame
(`ShipIntent.AimFrom`, a point, and `AimAlong`, a direction): where the camera is on the ship and
which way its center looks. In the cockpit that is the eye point looking straight ahead; in the
outside view it is the chase camera, lag and all. Like the mouse stick, it is input from the
player's view, so the sim stays free of the camera, and in co-op each player's client sends its
own. With none (riding along, AI ships, tests that set no aim), the aim line is the nose line, as
today.

### 2. Guns that aim down it

Each bolt is aimed from its wingtip gun at the point on the aim line at the convergence distance
(the target's distance, or 600 m with none, clamped as today) and flies straight. At the target's
distance a bolt fired with the reticle on the lead marker meets the target from either wing. The
guns swing at most 10° from the nose (`Laser.GunSwing`); past that (the outside camera lagging
through a hard turn) the aim is held at the limit, toward the reticle. The convergence distance
and the player's target (`GunTarget`, measured from the nose) are unchanged.

### 3. The reticle

The reticle stays at the screen's center, so it never moves with the target or the view, and in
the cockpit it still shows where the ship is going (its line runs 0.9 m above the nose line and
parallel to it). It becomes a crosshair drawn from rectangles: four arms 2 units thick and 6 long
round a 4-unit gap, its center exactly the screen's center. The hit marker (the accent "×") is
centered on the same point. The stick's cue, the charge bar, and the match line keep their places.

### 4. AI ships

Unchanged: they send no aim line, so their guns converge on their nose line, where their aim
already is.

## Code changes

- `Ship.cs`: `ShipIntent.AimFrom` (`Vector3?`) and `AimAlong` (`Vector3?`), in the ship's frame.
- `Laser.cs`: `GunSwing` 10°.
- `StarSystemLasers.Fire`: takes an optional aim line; the meeting point is
  `AimFrom + AimAlong * converge` (else `(0, 0, -converge)`), and the aim from the gun is held
  within `GunSwing` of the nose. `FirePlayer` passes the intent's aim line.
- `SpaceView`: `AimLine`, the camera's place and center direction in the player's ship frame (from
  the drawn pose the camera follows); null riding along.
- `GameRoot`: sets `Intent.AimFrom` and `AimAlong` from `SpaceView.AimLine` each tick.
- `FlightHud`: the reticle as a crosshair `Control` centered exactly; the hit marker centered on it.
- `StateSnapshot`: `space.aimLine` (the intent's aim line, or null).

## Blueprint updates

- space.md, "The laser": the player's guns aim down the reticle's line (the aim line, the 10°
  swing, AI ships on their nose line). The HUD: the reticle as a crosshair at the exact center.
- testing.md: the new tests, `space.aimLine`, and the scenario below.

## Open questions

1. Is 10° the right swing limit? It covers the outside camera's lag in all but the hardest turns;
   at the limit the bolts go short of the reticle, which reads as "turn harder", not as a bug.
2. In the outside view, should the guns follow the camera's lag (proposed: yes, so what is under
   the reticle is what is hit), or should they aim from the ship's current pose ahead of the
   camera? Following the lag is the only way the reticle stays true while turning.

## Decided in review

1. 10° as the swing limit, tried in play and kept.
2. The guns follow the outside camera's lag, so what is under the reticle is what is hit.

## Verification

- Sim tests (`CombatHudTests`):
  - with an aim line 7.2 m above and 35 m behind the ship, looking ahead, each gun's bolt crosses
    that line at the convergence distance (600 m, and a target's distance);
  - an aim line 20° off the nose: the bolts leave at 10° from it;
  - with no aim line, the bolts cross the nose line as today (the existing tests stand).
- Scenario `guns-on-the-reticle` (new), a practice Patrol 400 m dead ahead and still:
  - `space.aimLine` matches the view: the eye point in the cockpit, the chase camera outside;
  - in the cockpit, firing 2 s takes hull off it;
  - in the outside view, the same target sits about 8 units below the reticle and firing 2 s
    misses it (its hull unchanged), since the bolts now go where the reticle looks.
- Existing scenarios and tests pass in all three test projects; headless check clean.

## Implementation notes

- `StarSystem.GunAim(gun, converge, aimFrom, aimAlong)` (public, static) is the whole rule: the
  meeting point is where the aim line is `converge` m ahead of the ship along the nose (an aim
  line not looking ahead falls back to the nose line), and the aim is slerped back to 10° when
  it is past that. It works per gun from its muzzle, so more guns or guns that move need no change
  to it.
- `SpaceView.AimLine` is taken from the camera as drawn (the interpolated pose), and `GameRoot`
  puts it in each tick's intent; the sim uses the latest one.
- The reticle and the hit marker are crosses of four `ColorRect` arms (`FlightHud.MakeCross`);
  the hit marker is the same cross turned 45°.
- `lasers.json` now fires from the cockpit and presses V after the kill: from the outside view
  its patrol, dead on the nose, sits below the reticle and the bolts pass over it, as designed.
- In `guns-on-the-reticle`, a 2 s burst from the cockpit lands all 8 bolts (300 to 276 hull);
  the same burst from the outside view lands none.
- Tests: sim 785, integration 133, all passing; headless check clean.
