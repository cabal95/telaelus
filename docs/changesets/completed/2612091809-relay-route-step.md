# Relays step along the land route, not past it

- Status: Implemented
- Id: 2612091809-relay-route-step
- Depends-on: 2612091746-save-replay

## Summary

When a straight line from the network to an offline Outpost is blocked, the bot works out a land
route around the blockage and then sets the next Relay on that route. Today it aims the Relay 20
map cells past the network's reach, then searches along the straight line toward that point, so the
route is found but not followed. The Relay will now go on the route itself, at the farthest route
cell the network still links to.

## Motivation

Seed 2 found Crude Oil at 20.9 h and then spent the last 8.2 h failing "no spot for a Relay toward
an Outpost" 425 times. Its four Outposts in the northwest desert pocket stayed offline, so no oil
was pumped and the run timed out.

Probing the run's end save (`runs/2-1.save` from the save-replay batch):

- The network ends at Outpost #59, north of the HQ (225 units out, linked by Relay #60). The four
  offline Outposts lie 975 to 1,177 units out to the northwest, beyond the central lake.
- The straight line from #59 toward any of them runs into mud and shallow water. In the 30-unit
  search around the point 170 units along that line, 2,825 spots are explored and none can hold a
  Relay (`CanPlace` refuses them all).
- The fallback route exists. `MapRoute.Find` over explored, buildable cells reaches every one of
  the four Outposts from the network's covered edge (197 to 279 map cells long).
- The fallback then misuses that route. `RouteWaypoint` returns the cell `RelayRouteLead` (20) cells
  along it. The route starts at the covered edge (179.5 units from a linker), so that cell is about
  80 units beyond the reach, some 265 units from #59. `StepRelay` then aims 170 units along the
  straight line toward it, into the same mud. It fails exactly as the direct step did.
- At the route's first cell, 85 of the spots within 10 units can hold a Relay that would be
  online.

The route works. The step just doesn't stand on it.

## Design

### The step stands on the route

`ReachByOutpost` keeps its order: a direct `StepRelay` toward the Outpost first, then the route.
For the route:

- `RouteWaypoint` becomes `RouteStep`. It works out the route as now (cached per 8-cell block,
  redone when the Relays and anchors change), but computes the covered cells at the Relay's search
  reach, `LinkRadius - 10` (170 units), instead of the full link (179.5). The route then starts on
  ground where a Relay would still link, with the same margin the direct step keeps.
- The step is the farthest route cell within that reach of an online Relay or anchor. That is the
  route's first cell, or further along once a Relay stands partway. `RelayRouteLead` goes.
- `PlaceOnRoute` searches 10 units around that cell (`RelayRouteSearch`) for an online Relay spot,
  with `Clear` keeping the Outpost's footprint free as now. It does not apply the direct step's
  "nearer the target than the linker" test. A route bending around a lake can move away from the
  Outpost in a straight line while it moves along the route. Each Relay still makes progress: it
  extends the covered cells, so the next route starts further along.

Each built Relay extends the network about 170 units along the route. The route is worked out again
when the Relay count changes, so the chain follows the land around the lake to the Outpost.

### What does not change

Hubs, Network Expansions, and Outpost placement are untouched, as is the direct step. So is the
600-second `_noSpotUntil` wait after a real failure. Once the step succeeds, seed 2 never reaches
it.

### Not in this change: hops over narrow water

A Relay links up to 180 units away, so a chain can cross a river, mud, or a strait narrower than
that, while the route needs contiguous buildable land. You asked whether the walkable route should
be a fallback. The route already uses the walking search (`MapRoute.Find`, the same breadth-first
search the player's walk uses), just over buildable cells instead of walkable ones. A walkable
route would cross shallow water and fields where a Relay cannot stand, so it would find a way the
Relays cannot follow. The fallback that fits Relays is a hop route: a search over buildable cells
where one step may jump any gap up to the link. Seed 2 does not need it, since its land route
exists. It is left for when a world shows a target with no land route (open question 1).

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`:
  - `RouteWaypoint` becomes `RouteStep`, with covered cells at the search reach and the step at the
    farthest route cell in reach.
  - A new `PlaceOnRoute` places the Relay near the step.
  - `ReachByOutpost` calls them in place of `StepRelay(waypoint)`.
  - `RelayRouteLead` is removed and `RelayRouteSearch` added.
- `src/Telaelus.Bots.Tests/RelayRouteTests.cs` (new), plus a test fixture save.

## Blueprint updates

- `docs/blueprints/bots.md`: how the network reaches an Outpost: the route, the step on it, and
  why there is no straight-line test there.

## Verification

- Test, in two parts:
  - The fixture is seed 2's end save, copied into the tests as `Fixtures/seed2-oil-stranded.save`
    (224 KB).
  - The test loads the save, plays the planner bot on it for 2 game hours, and asserts:
    - at least one of the four northwest Outposts comes online
    - every Relay added stands within 10 units of a cell on a route worked out when it was placed
    - "no spot for a Relay toward an Outpost" is never the blocker
  - This checks that a bot picks up a loaded game. If it cannot, the test builds the same shape
    with the sim's debug tools instead: a mud band across the straight line, and land around it.
- Batch: seeds 1 to 24, goal `launch`, `--max-hours 30`, compared against
  `20261209-165745-committed-tasks-2`. Seed 2 should bring oil online and reach launch or get much
  further. The other 23 should move little, since they rarely route Relays. Their outcomes and
  total time are reported either way.
- Map: seed 2's new end save drawn with `--map --save --trail`, showing the Relay chain around the
  lake and the pocket's Outposts online.
- Bot tests pass.

## Decisions

- The hop route over narrow water is left for a world that needs it (agreed at review).
- The test fixture is seed 2's end save, committed into the tests (agreed at review).

## Results

- Test: from the fixture, two game hours of the bot bring at least one far Outpost online, and no
  snapshot's blocker is the stranded Relay. Against the old step the same test fails ("no far
  Outpost online; blocker working on Oil Well"). The check that each new Relay stands near a
  route cell was left out: a test cannot see the routes from outside the bot, and the Outpost
  coming online is the outcome that matters.
- Batch `20261209-175630-relay-route`, seeds 1 to 24 to launch, against
  `20261209-165745-committed-tasks-2`: 24 reached (was 23 and a Timeout), 303.5 h in all (was
  309.1 h), median 11.7 h either way. Seed 2 now reaches launch at 26.0 h: Oil Well at 21.4 h,
  Tier 3 at 23.2 h, Tier 4 at 24.5 h. Seed 9 is 1.6 h sooner (15.6 to 14.0 h), its Oil Well an
  hour earlier. The other 22 runs are unchanged to the tenth of an hour.
- Seed 2's map (`--map --save --trail` on the new save): a chain of Relays runs north from the
  HQ, then west along the north of the lake to an online Outpost at the desert pocket. No snapshot
  in that run is blocked on a Relay.
- The 99 bot tests pass.
