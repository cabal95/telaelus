# Bot Makes Room for What It Needs

- Status: Implemented
- Id: 2612261048-bot-make-room
- Depends-on: 2612261013-barren-without-grassland

## Summary

A bot that needs a switched-off building back, with no Water or Power free for it, switches off an
idle machine to make room. A building that has to wait no longer holds up the others behind it.

## Motivation

Barren World 8 is the one game of 72 that does not launch. It reaches Tier 4, then waits 16 hours
for 20 Steel Beams with the Steel for them in storage.

In a Power blackout at hour 8 the bot switched off idle machines, as it should. Power came back, and
some of them were switched on again until all 20 Water was in use. Then nothing moved:

- **The Chemical Plant is needed and cannot come back.** It draws 2 Water and none is free.
- **More Water needs the Concrete Mixer.** No spot is left for another pump, so the bot goes for a
  Pumping Station. That costs 20 Concrete, and the Concrete Mixer is off too, for want of 1 Water.
- **An idle machine holds the Water.** The Electrolyzer draws 6. Its Hydrogen store is full, and it
  makes nothing for the last 14 hours. The bot switches idle machines off only in a shortfall, and
  20 of 20 is not one.
- **The Fabricator waits in line behind them.** It makes the Steel Beams and needs only Power, of
  which 95 is free. The bot looks at the switched-off buildings in order and stops at the first one
  that does not fit.

## Design

When the bot switches buildings back on (`SwitchBackOn`):

1. It goes through every switched-off building it needs, and switches on the first that fits. One
   that does not fit is passed over.
2. When none fits, it takes the first one passed over and the capacity that one lacks. If an idle
   machine draws that capacity and nothing needs what it makes, the bot switches it off. The choice
   is the same as in a shortfall (`ShedCandidate`).
3. With no such machine, it builds more supply, as today.

A machine switched off to make room comes back the way any other does: once it is needed and it
fits. It does not count toward `ShedLimit`, which is there to notice shortfalls that keep coming
back.

Both parts are needed. With only the first, World 8 gets its Steel Beams and then stalls on
Circuits, which need the Chemical Plant's Plastic.

### How it plays

24 worlds each with a 30-hour limit. The final code played all 72 games exactly as the trial copy
did:

| | Launched before | Launched after | Median before | Median after |
|---|---|---|---|---|
| Barren | 23 | 24 | 13.1 h | 12.6 h |
| Ice | 24 | 24 | 17.9 h | 18.4 h |
| Temperate | 24 | 24 | 12.7 h | 12.8 h |

World 8 launches at 11.8 hours. Over the worlds that launched both times, Barren is 0.2 h faster a
run, and Ice and Temperate are the same within the noise. Half of all games (36 of 72) play exactly
as before.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Capacity.cs`: `SwitchBackOn`.

No simulation or save changes.

## Blueprint updates

- `bots.md`: Capacity, how switched-off buildings come back.

## Verification

- **Unit tests, bots** (`SwitchBackTests`), each failing without its part of the fix:
  - With a needed building that lacks Water and a needed one that only draws Power behind it, the
    second comes back on.
  - With too little Water free and idle machines drawing the rest, one of them is switched off and
    the needed building comes back on.
- **World 8** launches.
- **Batches** on the final code: Barren, Ice, and Temperate all launch 24 of 24, and any game that
  does not has its cause written here.
- `dotnet test` passes for the bots project. The sim and the game do not change.
