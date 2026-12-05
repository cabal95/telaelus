# Bot Bridge Judgement

- Status: Implemented
- Id: 2612051557-bot-bridge-judgement
- Depends-on: 2612051458-traced-rivers

## Summary

The planner bot lays a bridge only when the walk round really is missing or long, as the sim's own
path search over explored ground judges it, and it stops laying bridge after bridge toward the
same frontier it still cannot reach. Bridges stay for rivers and water that actually cut the
player off; ponds the player can walk round are walked round.

## Motivation

- The 24-world batch for traced rivers (`test-output/bots/20261205-145255-rivers5`) built a median
  of 7 bridges a run, 52 on world 2 (158 tiles, about 1,900 Wood), and slowed the slowest worlds by
  up to 4.8 hours.
- Logging every bridge on worlds 2, 10 and 12 (118 bridges) found:
  - 102 cross shallow water and 16 cross rivers; all but one were asked for by exploring.
  - 79 land in the player's own walk region, and 68 of those were judged cut off only because the
    bot's walk-round search never reached the far landing. That search floods map cells from the
    player's map cell, passing only cells whose center is walkable, so trees, rocks, and fields
    stop it; 36 times it covered under 2,000 cells (once 63), and everything beyond it counted as
    cut off. Twice this laid 7 or 8 bridges within a minute over one marsh.
  - 78 aim within 12 map cells of an earlier bridge's target. Exploring gives up frontier cells
    that are often unexplored lake; a bridge near one clears the given-up cells round it, they
    fail again, and each asks for another bridge (world 2 laid about 9 toward map cell (205, 40)).
- The far landing is never in the target's walk region for an exploring target (an unexplored
  cell has none), so the region preference does nothing there; it still helps fields and
  buildings, whose cells are explored.

## Design

### Cut off, by the sim's path search

- A span whose far landing lies in another walk region is cut off, as today.
- A span whose far landing lies in the player's own region is cut off when the sim's path search
  (`FindPathTo`, which passes only explored, walkable cells, the same test the player's walk uses)
  from the near landing finds no path to the far landing, or one longer than the straight span plus
  `DetourMargin` (30 map cells, 120 fine cells). The path's length is the sum of its steps.
- The map-cell flood from the player (`WalkedFrom`, `CutOff`) goes.
- Path searches are the cost, so `Find` gathers every otherwise valid span with its score first,
  then checks them best first and stops at the first one cut off, after at most
  `MaxDetourChecks` (8) searches; with none cut off it finds no crossing (and looks again once the
  explored count grows, as today).

### One bridge per frontier

- The bot keeps the target of every bridge it laid for exploring. A frontier cell given up within
  `BridgedRadius` (24 map cells) of one of those targets asks for no crossing and stays given up:
  the bridge there did not reach it, and another beside it rarely will.
- Crossings asked for by an unreachable field or building are not limited this way: their target
  is explored and known, and the cut-off test above already refuses a bridge that does not help.
- The retry after a bridge (given-up frontier within 48 map cells of its landing) is unchanged.

### Unchanged

- What makes a span valid (`BridgeProblem`), the search near the player and the target, the score,
  the cost and demand path, and the report counts.

## Code changes

- `src/Telaelus.Bots/Bot/Crossing.cs`: candidate spans gathered and scored, then checked best first
  with `FindPathTo`; `WalkedFrom` and `CutOff` removed; `MaxDetourChecks`.
- `src/Telaelus.Bots/Bot/PlannerBot.Crossing.cs`: the bridged targets kept, and given-up frontier
  near one asking for no crossing; `BridgedRadius`.

## Blueprint updates

- `docs/blueprints/bots.md`: Crossings rewritten for the path search test, the checks best first,
  and one bridge per frontier.

## Verification

- `dotnet test src/Telaelus.Bots.Tests` (80 pass), with new cases in `CrossingTests`:
  - `NoCrossingIsFound_WhenTheWayRoundPassesCellsWithBlockedCenters`: water at z 6 from x 0 to 11,
    and a Small Hub on the center fine cell of each map cell in the gap (x 12 to 15). The player
    can walk past, but no map cell there has a walkable center. `Crossing.Find` toward the Iron
    Ore beyond finds no crossing. It fails on the previous code, which found one.
  - `ACrossingIsFoundOverWaterThatWallsTheMap`: with the water reaching the map edge, it finds one.
  - A whole bot run past the hubs was tried first and dropped: on so small a map the bot's walks
    succeed and it never asks for a crossing, so it passed on the old code too.
  - The existing cases still hold: water that walls the map is bridged; water with a way round is
    walked round.
- `dotnet test src/Telaelus.Sim.Tests` passes (no sim change).
- Batch, 24 worlds, `--max-hours 30` (`test-output/bots/20261205-155300-bridge-judgement`), against
  the traced rivers batch (`20261205-145255-rivers5`):

  | | Traced rivers | This change |
  |---|---|---|
  | Reached | 24 | 24 |
  | Bridges per run: median, most | 7, 52 | 2.5, 17 |
  | Bridge tiles, all runs | 877 | 382 |
  | Launch: median, mean, slowest | 10.1 h, 12.5 h, 29.1 h | 10.4 h, 12.2 h, 25.5 h |

  The median target (3 or fewer) is met. World 2 builds 17, over the target of 15. Launch times
  are mixed: the mean and the slowest improve (world 24 from 29.1 h to 25.5 h, world 12 from
  22.6 h to 21.1 h), the median is 0.3 h later, and worlds 22 (+2.1 h) and 23 (+1.8 h) are slower.
  Small changes in when the bot lays a bridge move a whole playthrough, so single worlds swing
  either way.
- Bridge logging rerun on worlds 2 and 12 (30 bridges, against 82 before): 23 land in another walk
  region (water truly between) and 7 in the player's own region with walks round of 167 to 441
  path cells. None repeats an earlier target. World 2's 17 are lakes with walled-off shores and
  islands that exploring visits, which this rule means to allow.
