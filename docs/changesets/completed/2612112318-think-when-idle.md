# Think when the player's walk ends

- Status: Implemented
- Id: 2612112318-think-when-idle
- Depends-on: 2612112258-compare-paired

## Summary

The planner bot now thinks every 5 game seconds instead of every second. It also thinks as soon as
the player's walk ends, so the player never stands idle waiting for the next think. It plays as
well as before for about a quarter less think time. The TODO's other idea, a chain of walk targets
into the fog per think, was not built: the early think removes the idle time it was meant to fill.

## Motivation

The TODO said a slower cadence only pays if each think gives the player enough work to last until
the next. At 5 s the player finished one short walk and stood idle until the next think, so
exploring slowed and launches were lost. It proposed two fixes: queue a chain of walk targets per
think, or think early whenever the player goes idle. The user asked for both, each kept only if
testing shows a benefit. A chain that made the bot slower, or worse at walking, was to be skipped
with the reason noted in the TODO. On review the reason is kept here instead (Design), and
the TODO item is removed.

## Design

- `BotSettings.ThinkWhenIdle` (default on). `BotRun` steps the sim 1/30 s at a time. When the
  player was walking at the think and the walk ends inside the interval, the interval stops at
  that step and the bot thinks.
- **Time charged per think.** `BotContext.Elapsed` is the game seconds since the previous think,
  and a full interval before the first. It replaces `ThinkSeconds` wherever a think adds to a
  time-weighted count: seconds waited on a resource, exploring, blocked storage, Plenty,
  switched-off load, the recorder's idle reasons, and the blocker's seconds. The decay of waited
  seconds is now `0.999` per second (`Math.Pow(0.999, Elapsed)`). At a fixed 1 s cadence, every
  count is exactly as before.
- **Actions.** A think that comes early gets `max(1, round(ActionsPerThink × Elapsed /
  ThinkSeconds))` actions. So the bot acts no more often per game hour than at 1 s: the early
  think buys reaction, not extra actions.
- **Snapshots.** A snapshot that falls inside an interval is taken at the step that reaches its
  mark, with no think, so snapshots stay exactly `--snapshot-minutes` apart.
- **Defaults.** `ThinkSeconds` 5 and `ActionsPerThink` 5 in `BotSettings`, and
  `run --think-seconds` defaults to 5. A slower cadence was measured as no better (below).
- **No chain of walk targets.** With the early think, most thinks are already walk ends. Going from
  5 s to 10 s cut think time by only 2.4% (1,115 s to 1,088 s), so a chain would save little of
  the remaining think time, and each frontier cell would still need its own path search. A chain
  also commits the player to targets picked before the last walk showed what lay ahead. That is
  less like a player looking around, and it meets the user's condition for skipping it.

## Code changes

- `src/Telaelus.Bots/Bot/BotSettings.cs`: `ThinkWhenIdle`, and the new defaults.
- `src/Telaelus.Bots/Bot/IBot.cs`: `BotContext.Elapsed`.
- `src/Telaelus.Bots/Run/BotRun.cs`: the early think, elapsed time, the action budget, and
  snapshots on their marks.
- `src/Telaelus.Bots/Bot/PlannerBot.cs`, `PlannerBot.Capacity.cs`, `PlannerBot.Tasks.cs`: counts
  charge `Elapsed`.
- `src/Telaelus.Bots/Run/Runner.cs`, `src/Telaelus.Bots/Program.cs`: the default cadence and its
  usage line.
- `src/Telaelus.Bots.Tests/BotRunTests.cs`: the save's play time is compared to 6 decimal places,
  since it sums the sim's 1/30 s steps.

## Blueprint updates

- `docs/blueprints/bots.md`: the run loop.

## Results

Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`. Every batch is compared with the same code at
1 s, which plays all 72 runs exactly as 2612112246-explorer-skips-lakes did (same command digests,
`20261211-230024-c1`):

| Cadence | Outcomes | Game time per run | Blackout per run | Think time |
|---|---|---|---|---|
| 1 s | 71 Reached, 1 Timeout | (baseline) | (baseline) | 1,537 s |
| 5 s | 71 Reached, 1 Timeout | +0.39 h ± 0.14 | +0.06 h ± 0.12 | 1,005 s |
| 5 s, early think | 72 Reached | -0.16 h ± 0.20 | +0.03 h ± 0.17 | 1,115 s |
| 10 s, early think | 71 Reached, 1 Timeout | +0.12 h ± 0.16 | +0.27 h ± 0.16 | 1,088 s |

- The new default (`20261211-231528-idle5`) plays all 72 runs exactly as the "5 s, early think"
  trial. The batch's wall time fell with it: think 1,126 s and sim 1,291 s, against 1,537 s and
  1,603 s at 1 s.
- World 2 bot seed 2, which timed out at 1 s, reached launch at 19.8 h.
- Bot tests: all 115 pass.
- On review, rebased onto the stall rule's move into `StallWatch`, the default batch
  (`20261212-122102-idle5-main`) plays all 72 runs exactly as `20261211-231528-idle5` (same
  command digests, outcomes, and game time).
