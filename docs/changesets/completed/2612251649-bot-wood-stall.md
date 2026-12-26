# Bot Wood Stalls

- Status: Implemented
- Id: 2612251649-bot-wood-stall
- Depends-on: 2612251613-bot-route-corners

## Summary

Two bot bugs that stall a game once the forests near the base are cut out: burners left set to a
fuel that has run out, with unused Wood in storage, and a player who goes on harvesting Wood nobody
needs in place of what the bot is short of.

## Motivation

Three of 144 Ice games stall this way: World 4 bot 1, World 11 bot 1, and World 15 bot 5. The bugs
are not about Ice, but Ice worlds have fewer forests, so they show there.

- **Burners stuck on an empty fuel** (World 11 bot 1). The bot sets burners to another fuel to spare
  one it is short of, here to Coal to spare Wood. It sets them back to Best once the fuel they burn
  is *below* what is held for it. With no Coal wanted that is 0, and a stock of 0 is never below 0.
  So the generator, both Smelters, and the Glassworks waited for Coal in a blackout, with 113 Wood
  in storage, for good.
- **Harvesting what nobody needs** (World 4 bot 1). While no Lumber Camp is online, the bot proposes
  harvesting Wood by hand, whatever is in storage. That outranks harvesting what is short. The
  player kept topping up 99 Wood of 100, and harvested no Stone, which the bot had 2 of and needed
  20.
- **Both together** make the "storage full" loop: each harvest ends at once for want of room, and the
  next forest is tried.

World 15 bot 5 has ten generators living on Wood cut by hand. It switches them off to save fuel and
on again, over and over. With the second fix its game takes another course and launches.

## Design

- **A spared burner goes back to Best when its fuel has run out** (less than 1 unit in storage), as
  well as when the fuel is below what is held for it.
- **Harvesting by hand for want of an extractor stops when there is enough.** It is proposed only
  while something waits on the resource, or while less than half its storage is full. Half is where
  the bot already stops saving a fuel (`RecoveredFraction`), so a reserve for burners still builds
  up. Past that, the player is free for what is short.

### How it plays

With a 30-hour limit:

| | Before | After |
|---|---|---|
| Ice, 24 worlds with 6 bots each | 140 of 144 launch, mean 17.6 h | 144 of 144 launch, mean 17.7 h |
| Harvests ended by full storage, all Ice games | 117,857 | 3 |
| Temperate, 24 worlds with 3 bots each | 72 of 72 launch, mean 13.1 h | 72 of 72 launch, mean 13.0 h |

- The Ice row was played on a trial copy with the same rules. The final code replayed bots 1 to 3 of
  every world, Ice and Temperate, and played all 144 games exactly the same.
- Launch times are the same within the noise.
- World 16 bot 2, which needed 40.5 hours, now launches inside 30 too.
- Both fixes are needed. With only the first, World 11 bot 1 launches and the other two still stall.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs`: `SpareWantedFuel`, when a moved burner goes back.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: `ProposeHarvestUntilOnline`, when it proposes.

No simulation or save changes.

## Blueprint updates

- `bots.md`: when a moved burner goes back to Best, and when a deposit with no online extractor is
  harvested by hand.

## Verification

- **Unit tests, bots,** each failing without its fix:
  - Burners moved onto Coal go back to Best when the Coal runs out.
  - With no Lumber Camp online, plenty of Wood, and Stone short, the player harvests Stone.
- **The three stalled games** launch.
- **Batches** on the final code, with a 30-hour limit: all 72 Temperate games launch, with the mean
  no more than 0.5 h later, and any Ice game that does not launch has its cause written here.
- `dotnet test` passes for the bots project. The sim and the game do not change.
