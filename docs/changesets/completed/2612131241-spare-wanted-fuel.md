# Spare a wanted fuel

- Status: Implemented
- Id: 2612131241-spare-wanted-fuel
- Depends-on: 2612131100-smaller-fields

## Summary

While the plan wants more of a fuel deposit (Coal, Wood) than it holds and no extractor of it
works, the bot moves burners on Best off it, one a think, onto another fuel they can burn with
stock to spare. Coal harvested by hand then goes into Steel instead of the fires. A moved burner
goes back to Best once its new fuel runs low or an extractor of the spared fuel works.

## Motivation

From the TODO: "no spot for" stalls, seven of eight stalls in the smaller-fields trials, and all
four in its run (`20261213-104057-bigrun-fields-third`: 7-6 and 41-2 on Sulfur, 34-4 on
Limestone, 32-7 on a Deep Well). The TODO guessed that the reach-out (a hub, an Outpost) gives up.
It does not. In 34-4 `ExtendNetwork` places an Outpost toward the next Limestone field every think,
and the Outpost waits on its fee: 60 Steel, 60 Iron, 80 Stone, 40 Glass.

The fee is the stall. Every Coal, Limestone, and Iron Ore field in reach is worked out, so Steel
comes only from what the player harvests by hand hundreds of cells away. Coal's own way back
needs Steel too: its deep site's Deep Mine costs 60 Steel. And the Coal that does come in goes into
the burners. Nine Burner Generators and the Smelters, Glassworks, and Cement Kilns on Best burn Coal
as soon as it lands, while 289 Wood sits in storage. In an hour of play from the stalled save, Steel
went from 1 to 10. 7-6 and 41-2 end the same way (Steel 1 and 14, Coal out of reach, burners on
Coal), and 32-7 is short of the Iron for its Deep Well.

## Design

A new upkeep step after saving fuel, **sparing a wanted fuel**:

- A fuel deposit is **unsupplied** while what is wanted of it this think is above its stock and no
  extractor of it is working.
- Each think, the first burner that is switched on, built, can burn an unsupplied fuel, and is on
  Best (providers first, then by id) is set to the other fuel it can burn with the most in storage,
  if that fuel holds at least 50 over what is held for it. What is held for a fuel is its
  extractor's cost of it (a Lumber Camp's 10 Wood) or what is wanted of it, capped at its storage,
  whichever is more (the same floor fuel saving uses).
- A moved burner goes back to Best, one a think, once the fuel it burns falls below what is held for
  it, or once an extractor of the fuel it spares works. One that no longer burns fuel (a Steel Mill
  upgraded to an Electric Smelter) is forgotten.

Saving fuel is unchanged: it still only saves a fuel whose own extractor costs it (Wood), by
switching consumers off. Sparing never switches anything off, so the power stays on.

## Trials

Each stall replayed alone (deterministic), 30 h cap:

| Run | Before | Sparing |
|---|---|---|
| 34-4 | stalled ("no spot for Mine (works Limestone)") | reached, 15.5 h |
| 7-6 | stalled ("no spot for Mine (works Sulfur)") | reached, 15.9 h |
| 41-2 | stalled ("no spot for Mine (works Sulfur)") | reached, 14.4 h |
| 32-7 | stalled ("no spot for Deep Well") | reached, 14.7 h |

Two other ideas were tried and dropped:

- **Moving burners as part of saving fuel** (Coal saved like Wood). A Mine costs no Coal, so the
  save never ended, and it kept Wood from being saved: power went to Blackout in the fixture.
- **Reaching ahead**: placing the next extractor (and so the Outpost) when the fields in reach hold
  less than the plan still needs, capped at 300. With sparing it adds nothing (16.1, 15.9, 15.9,
  15.8 h on the four stalls, slower than sparing alone), and without sparing 34-4 and 7-6 still
  stall.

Worlds 1 to 48, bot seeds 1 to 8 (`20261213-121229-bigrun-spare-fuel` against
`20261213-104057-bigrun-fields-third`): 383 of 384 reach, up from 380. The four old stalls reach
(14.4 to 15.9 h). One new stall: 32-5, "no spot for Deep Well (works Crude Oil from the Salt Dome
motherlode (pays))". It is the deep-site spot that 32-7 stalled on before, not fuel: nothing is
wanted, Iron Ore is in reach, and the player has nothing else to do. Over the 379 runs that reach in
both, +0.16 h per run ± 0.07 h (148 faster, 204 slower), median 12.9 h to 13.2 h; about 135 burn
commands a run. Wood burns where Coal did, so some runs make their Steel a little later.

The first prototype also flipped burners back to Best whenever the want of Coal dipped below its
stock: 7,000 burn commands a run. Ending only on a working extractor or a low fuel brings it to 50
to 270.

## Follow-up

- No spot for a Deep Well beside world 32's Salt Dome motherlode (32-7 before, 32-5 now): the bot
  idles with nothing wanted instead of trying another spot or the live field beyond the network.
  Goes on the TODO under Bots in place of the "no spot for" item.

## Code changes

- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs`: `SpareWantedFuel` (called from `UpkeepNeed` after
  `SaveFuel`), `Unsupplied`, `Worked`, `HeldFuel`, `SpareFuelMargin`, `_sparing`.
- `src/Telaelus.Bots.Tests/LimestoneStallTests.cs` with the fixture
  `Fixtures/seed34-limestone-stall.save` (34-4's end state): the burners move onto Wood one a think
  from the second think, and a moved burner goes back to Best once Wood is down to 5. Both fail
  without the change.

## Blueprint updates

- `docs/blueprints/bots.md`: sparing a wanted fuel, in upkeep beside saving fuel, and "fuel choices
  stay on Best" qualified.
- `docs/blueprints/testing.md` is unchanged: it does not list the bot's tests one by one.
- `TODO.md`: the "no spot for" item gives way to the Deep Well follow-up.

## Verification

- Bot tests pass (sim and integration are untouched).
- Worlds 1 to 48, bot seeds 1 to 8 against `20261213-104057-bigrun-fields-third`.

### Results

- The big run in Trials is this changeset's run: `20261213-121229-bigrun-spare-fuel`, 383 of 384
  reach (from 380), +0.16 h per run ± 0.07 h, median 12.9 h to 13.2 h; the one stall is the Deep
  Well follow-up.
- Bot tests (140) pass; the two new ones fail without the change.
