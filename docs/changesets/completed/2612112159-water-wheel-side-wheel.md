# Water Wheel as a side wheel beside a river

- Status: Implemented
- Id: 2612112159-water-wheel-side-wheel
- Depends-on: 2612112129-spot-search-cost

## Summary

The Water Wheel becomes a mill house on the bank with a side wheel turning in the river in front
of it. It places like a Water Pump (the standard rule, facing the water), but only flowing water
counts: its front edge must face river channel. It no longer wraps a Straight river map cell. A
Water Wheel in a save that no longer fits the new rule is removed on load and its cost refunded in
full.

## Motivation

The wheel across a Straight river cell had a rule of its own: a wrapped 6 x 6 footprint, a snapped
ghost, a river strip down its middle, and only Straight river cells. Few cells allow it, the
player has to learn a second water rule, and the bot needed its own costly search (the river check
is the costliest spot search left: 2,119 searches finding none in 106.9 s over 72 runs). A side
wheel on the bank reads as a mill at a glance and follows the pump's rule, which the player and
the bot already know.

## Design

**Placement.** `Placement.AcrossStraightRiver` is replaced by `Placement.FacingRiver`: the
standard rule (explored, free, buildable, not paved, not a unit's) plus at least one fine cell just
past the front edge being river channel (`FacesWater(..., riverOnly: true)`). Lakes and other
still water (ShallowWater, DeepWater terrain) do not count. Any facing works, as for a pump. The
Water Wheel is no longer wrapped: `SnapAnchor` returns an anchor for the Forester only, and
`CanPlaceAcrossRiver` goes. Footprint (6 x 6), cost, and supply (5 Power) stay.

**Old saves.** On load, every Water Wheel whose footprint is not all buildable ground or whose
front does not face river channel is removed, and everything it was paid (`Paid`, in full, not the
half a destroy gives back) goes to the stockpile. The player did not choose to remove it, so they
lose nothing. A load that removed any raises one `BuildingsRemoved` event after it (with the count),
shown as a toast: "Water Wheels removed: N" with "They now stand beside a river, facing it. Their
cost was refunded." The save version does not change: other buildings load as before.

**Model.** `water_wheel` is redrawn at 6 x 6, front to -Z as every building: a stone mill house
with a roof in the wheel's accent color toward the back, a gear box at its front wall, and an axle
out across the front edge to a wooden side wheel whose lower half hangs past the front edge into
the river, plus a power pole and crates. Its kept preview and the splash town are updated: the town
moves the wheel from across the river to its east bank, facing it, and the splash is re-rendered.

**Ghost.** The wheel's ghost turns itself to face the river the way a pump's turns to face water
(`BuildController` treats FacingRiver as it treats FacingWater, asking `FacesWater` with the
river-only option), and R steps only among the facings that face river channel there.

**Tooltip.** "Makes Power with no fuel; build it facing a river."

**Bots.** `KnownWorld` keeps the explored river channel cells (nearest the HQ first) beside its
water cells. The Water Wheel searches beside them (the same `BesideSearches` the pumps use) within
the river check's 80 of the HQ, and the river check asks the same searches instead of a full
80-radius circle. The bot still builds a Water Wheel for power whenever an explored river in reach
takes one, as a player would. With the bank rule, a bank just off the network is common, and the
first batch searched for it about 58,000 times while the network reached out (every think found
the same spot). The reach-out memo (`_reachOuts`), which kept an extractor's offline spot while the
network stands as it did, now covers a search with no field as well (keyed -1), so it covers the
wheel and every other building searched around the HQ.

## Code changes

- `src/Telaelus.Sim/CapacityType.cs`, `BuildingDefs.cs`, `Simulation.cs`,
  `SimulationRenewables.cs`: the rule, the tooltip, `FacesWater`'s river-only option, removing the
  wrapped rule.
- `src/Telaelus.Sim/SimulationSave.cs`, `SimEvent.cs`: removing and refunding old wheels on load,
  and the event.
- `src/Telaelus/Presentation/Ui/NotificationText.cs`: the toast.
- `src/Telaelus/Presentation/BuildController.cs`: the ghost turns to face a river.
- `src/Telaelus.Integration.Tests/Scenarios/pump-facing.json`: the wheel's ghost on a river bank
  and beside a pond.
- `src/asset-factory/tools/building_gen.py`, `town_layout.py`: the model and the town; the
  exported `.glb`, kept preview, `Town.tscn`, and `splash.png`.
- `src/Telaelus.Bots/Bot/KnownWorld.cs`, `PlannerBot.Demand.cs`, `PlannerBot.Capacity.cs`,
  `Placement.cs`: river cells, the wheel's searches (all four facings, as for pumps), and the
  reach-out memo for searches with no field.

## Blueprint updates

- `docs/blueprints/buildings.md`: the placement rules list, the Capacity table row, the Water
  Wheel's placement paragraph, the tooltip table, and the model description.
- `docs/blueprints/bots.md`: the wheel's search and the river check.
- `docs/blueprints/presentation.md`, `testing.md`, `saving.md`: the town, the toast, the tests, and
  the load check.

## Verification

- Sim test: a Water Wheel fits on the bank facing river channel in any facing, not facing a lake,
  not facing dry land, and not straddling the river; placed, it supplies 5 Power.
- Sim test: a save holding a wheel across the river loads without it, with its cost back in full
  in the stockpile and one `BuildingsRemoved` event after the first step; a wheel that fits the new
  rule loads unchanged.
- Bot tests pass; a batch of 24 worlds with 3 bot seeds compared with the commit before: all reach
  launch, game time unchanged or better, Water Wheels built.
- Integration scenario `pump-facing`: beside a pond the wheel's ghost cannot be placed; on a
  river's west bank it turns East, R leaves it there, and a click places it facing East.
- Integration tests pass; a windowed look at the model in place on a river bank, and the splash
  re-rendered with the town's wheel on its bank.

## Decisions

- The wheel faces rivers only, not still water (the user's call): a wheel needs a current, and it
  keeps the wheel distinct from the pumps.
- Old wheels are removed and refunded in full on load rather than kept standing (the user's call).
  The save version stays 3, so no other save is refused.
- The splash town's wheel is moved by editing `Town.tscn` and the matching line of
  `town_layout.py`, not by rerunning the script, which would overwrite the scene's hand
  arrangement.

## Results

- Sim tests: all 538 pass, among them the three new Water Wheel tests. Bot tests: all 108 pass.
- Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30` (`20261211-215429-wheel2` against
  `20261211-163349-multi-v4`): all 72 reach launch both times. 57 runs play exactly as before.
  Paired game time +0.03 h ± 0.13 (7 faster, 8 slower), blackout -0.11 h ± 0.06, total think
  time 1,769 s against 1,757 s. The Water Wheel's searches are off the costliest list (the river
  check was 2,119 searches in 106.9 s). World 6 bot seed 3 is the one run much slower (17.1 h to
  24.8 h): its Smelters sit out of fuel for 8 h with Coal in stock, the fuel problem the next
  changeset takes up, after play diverged.
- Without the memo for searches with no field (`20261211-214857-wheel`), the wheel's bank was
  searched for 58,000 times and think time rose to 2,016 s.
- Integration tests: all 97 pass. The first windowed look found the wheel's ghost kept the
  player's facing on a bank (the presentation turned only FacingWater ghosts); with the ghost fix,
  `pump-facing` passes, and it fails without the fix at the step that expects the ghost to face
  East.
