# A generator when no wheel fits, and upgrade steps priced as upgrades

- Status: Implemented
- Id: 2612112224-power-provider-fallback
- Depends-on: 2612112159-water-wheel-side-wheel

## Summary

When the bot wants more power and an explored river bank would take a Water Wheel, it now builds a
Burner Generator instead whenever no wheel can be placed and the network is not reaching out to
one. Before, it waited on the wheel for as long as the river check said a bank existed, and in one
run no power came for 8 hours. A plan step reached by upgrading (the Electric Smelter, a Smelter
level 3) now counts its upgrade price, not the whole building's cost, in its waiting line and in
the batches storage plans for.

## Motivation

This started as the TODO item "Burner Generators run out of fuel and power goes to blackout for
hours". World 6 with bot seed 3 took 24.8 h against 17.1 h before the Water Wheel change. It
stood still for 8 hours at "waiting for 40 Iron for Electric Smelter", with Iron Ore and Coal in
stock and every Smelter idle at "Holding: 20 Iron".

Two things were wrong, and neither was fuel:

- **The stall.** The Electric Smelter is an upgrade whose price (Steel 50, Copper 20) was in
  stock. It waited on power headroom (its 40 Power did not fit). `BuildProvider` chose the Water
  Wheel because the river check found a bank, but the wheel's own search found no spot it could
  place ("no spot for Water Wheel" at 13 h), so no provider was ever built. A player who cannot
  put a wheel on the river builds a generator.
- **The message.** The waiting line came from `BatchOf`, which used the building's full cost
  (40 Iron) for an upgrade, so the run reported an Iron shortage that did not exist. Storage
  planning used the same batch.

## Design

- `BuildProvider`: when the river check says a bank takes a wheel, the bot tries the wheel first.
  Placed, or the network reaching out to its bank (`_reachingOut`, measured for this build alone),
  it waits as before. Blocked with no reach-out, it forgets the river until the next check (60 s)
  and goes on to the type's provider (the Burner Generator), under the same rule as before that no
  new burner goes up beside a starved one.
- `UpgradeFrom(key, request)`: the building a higher level upgrades (the request's, else the
  oldest one level below), shared by `BuildNow` and `BatchOf`. `BatchOf` returns the upgrade price
  for a step reached by upgrading.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Capacity.cs`: the fallback in `BuildProvider`.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: `UpgradeFrom`.
- `src/Telaelus.Bots/Bot/PlannerBot.cs`: `BatchOf` prices upgrades.

## Blueprint updates

- `docs/blueprints/bots.md`: the provider choice, and the waiting line for an upgrade step.

## Verification

- Bot tests pass.
- Seeds 1 to 24, bot seeds 1 to 3, against the commit before: all reach launch, game time not
  worse, world 6 bot seed 3 back near its earlier time.
- No unit test: making the fallback fire on a small built world needs a bank the river check finds
  but the wheel search cannot use without the network reaching out, which depends on how
  `ExtendNetwork` treats the hub's cost. The batch shows it on a real world instead.

## Decisions

- The fuel blackouts themselves are left as they are. Three changes to fuel saving were tried and
  all three were worse:
  - Switching providers off last when saving a fuel (furnaces and kilns first): blackout 60.8 h to
    52.7 h, but game time +0.17 h ± 0.14 per run, and one stall (`20261211-220954-fuel2`).
  - Saving a fuel only while its stock is not rising, and ending once it covers what it was saved
    for rather than half its storage: 11 stalls and 2 timeouts, most at "working on Lumber Camp",
    game time +1.06 h ± 0.35 per run (`20261211-221439-fuelA`).
  - Both together: 16 stalls, +0.73 h ± 0.22 per run (`20261211-221937-fuelB`).
  Saving Wood hard is what lets a Wood-starved base afford its next Lumber Camp, and the blackouts
  it causes cost less than the stalls without it. Steering generators onto Charcoal instead of
  Wood saves nothing: a Charcoal unit burns 30 s and takes 3 Wood, which burn 10 s each.

## Results

Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30` (`20261211-220516-fuel1` against
`20261211-215429-wheel2`):

- All 72 reach launch both times. 66 runs play exactly as before.
- Total game time 903.6 h against 912.9 h; paired -0.13 h ± 0.10 per run (4 faster, 1 slower).
- World 6 bot seed 3: 24.8 h to 17.1 h. World 1: -0.4 h on average.
- Blackout unchanged (60.8 h against 61.0 h). Think time 1,696 s against 1,769 s.
- Bot tests: all 108 pass.
