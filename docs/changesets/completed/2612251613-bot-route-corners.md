# Bot Routes Around Corners

- Status: Implemented
- Id: 2612251613-bot-route-corners
- Depends-on: 2612251500-winnable-ice

## Summary

A bot's walking routes no longer pass between two map cells that touch only at a corner when both
cells beside that corner are blocked, such as by a river running diagonally. The player cannot walk
there, so the bot paced at the bank until its game stalled.

## Motivation

- **Ice World 15 stalls for every bot**, at 5 to 7 game hours, long before it needs any oil. These
  are the only 3 of 72 Ice games that do not launch.
- **It is not about Ice.** The same bad steps turn up on Temperate worlds 6 and 9, where they have
  not stopped a game.
- **The cause:** `MapRoute.Find` looks at all 8 neighbours of a map cell and asks only whether the
  neighbour can be walked. The game's own path search never cuts a corner. The bot plans a short way
  over the river, the walk goes the long way round or stops, and the next route leads back again.

## Design

A route the player walks takes a diagonal step only when at least one of the two cells beside it can
be walked. One is enough: the player goes through that cell. This matches the game's walk regions,
which join cells by their edges only.

- **The first step counts too.** A route is reached at a cell beside the player. When that cell is
  diagonal to the player's, it now needs the same open side cell.
- **The last step does not.** The target is often fog, a field, or a building. The player stops in
  the cell before it and never steps onto it, so a target seen past a corner can still be walked to.
- **Hub chains do not.** The same search lays Relays toward an Outpost over buildable cells. Relays
  link by distance, so a corner is no obstacle, and those routes stay as they are.

### How it plays

With a 30-hour limit:

| | Before | After |
|---|---|---|
| Ice, 24 worlds with 6 bots each | 137 of 144 launch, mean 17.5 h | 140 of 144 launch, mean 17.6 h |
| Ice World 15 alone | 0 of 6 | 5 of 6 |
| Temperate, 24 worlds with 3 bots each | 72 of 72 launch, mean 13.0 h | 72 of 72 launch, mean 13.1 h |

- Every game plays out differently, since bots walk all the time, but launch times are the same within
  the noise (0.11 h later on Temperate, give or take 0.17 h).
- **Four Ice games still do not launch**, and none is stopped by a route:
  - World 16 bot 2 is only slow. With a longer limit it launches at 40.5 hours.
  - World 4 bot 1, World 11 bot 1, and World 15 bot 5 stall over Wood or fuel (below). The first two
    launched before, since every game now plays out differently.

### Out of scope

- **The Wood stall.** With no forest left in the network's reach, a bot keeps going out to harvest
  Wood when its storage is already full, in place of what it is short of, or sits in a blackout with
  unused Wood in storage. The bugs are older: before this change World 11 bot 1 made 742 such
  harvests in three hours and still launched. They get a changeset of their own.

## Code changes

- `src/Telaelus.Bots/Bot/MapRoute.cs`: `Find` takes whether its route is walked, and applies the
  rule above when it is. `FromPlayer` asks for that, and applies the same rule to the player's own
  cell. Its callers (`Explorer`, and long walks in `PlannerBot`) do not change.

No simulation or save changes.

## Blueprint updates

- `bots.md`: the walking route's corner rule where exploring is described, and that a hub chain may
  pass corners.

## Verification

- **Unit tests** (`MapRouteTests`), each on a small map with a diagonal line of water:
  - With a gap farther along the water, the route goes through the gap. This fails without the fix.
  - With no gap, there is no walking route, including when the player stands right at the corner.
  - With one side cell open, the diagonal step is still taken.
  - A target past a closed corner is still reached from the cell diagonal to it.
  - A route over buildable cells still passes the corner.
- **Ice World 15** launches for bots 1 to 3.
- **Batches** of 24 worlds with 3 bots each and a 30-hour limit, on the final code: all 72 Temperate
  games launch, with the mean no more than 0.5 h later. Any Ice game that does not launch has its
  cause found and written here, and none is stopped by a route.
- `dotnet test` passes for the bots project. The sim and the game do not change.
