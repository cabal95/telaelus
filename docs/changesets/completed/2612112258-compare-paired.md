# Compare judges a change over bot seeds

- Status: Implemented
- Id: 2612112258-compare-paired
- Depends-on: 2612112246-explorer-skips-lakes

## Summary

`compare` now reports what a bot change is judged by:

- the paired change in game time, with its standard error;
- each world's mean over its bot seeds;
- the runs whose outcome changed;
- how many runs played exactly as before;
- think time.

The bots blueprint now says a bot change is judged on 24 worlds with 3 bot seeds each.

## Motivation

The TODO said: judge a bot change on several bot seeds per world, since one bot seed of a world
swings by hours on unchanged code. `compare` printed a row per run and totals. With 72 runs, the
rows hide which way a change goes, and totals carry no sense of noise. The judging this session's
changesets used came from a scratch script. This puts that judging in the tool.

## Design

- **Paired change.** It covers the runs that reached the goal in both batches. It reports the mean
  of the run's hours minus the baseline's, with the standard error (the sample standard deviation
  over the square root of the count). It also counts the runs faster or slower by more than
  0.005 h. Runs with the same command digest in both batches count as played exactly as before.
- **By world.** This table appears only when some world was played with more than one bot seed.
  Each row shows the runs both batches hold, each batch's mean game time, the change, and how many
  runs missed the goal in each.
- **Outcomes changed.** One line per run whose outcome differs.
- **Think time** is a totals row when every report has `WallThinkSeconds`. Older reports without
  it, or without `CommandDigest`, still load.

## Code changes

- `src/Telaelus.Bots/Run/Compare.cs`: the new sections. `ComparedRun` gains think seconds and the
  command digest.
- `src/Telaelus.Bots.Tests/DiagnosticsTests.cs`: a test with two worlds of two bot seeds each.

## Blueprint updates

- `docs/blueprints/bots.md`: judging a bot change, and the Compare section.

## Verification

- Bot tests: all 115 pass. The new test checks the paired line (-1.33 h ± 1.86 h, 1 faster,
  1 slower, 1 of 4 identical), both world rows, the outcome change and think time.
- Run against the batches of 2612112246-explorer-skips-lakes, it gives the paired change the
  changeset reports.
