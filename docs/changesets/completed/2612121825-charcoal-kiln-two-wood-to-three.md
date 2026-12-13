# The Charcoal Kiln turns 2 Wood into 3 Charcoal

- Status: Implemented
- Id: 2612121825-charcoal-kiln-two-wood-to-three
- Depends-on: 2612121756-bot-repick-fields-on-time

## Summary

The Charcoal Kiln's recipe (and the Cement and Tile Kiln levels, which keep it) takes 2 Wood and
makes 3 Charcoal a cycle, where it took 3 Wood for 1. The cycle stays 15 s.

## Motivation

From the TODO's Balancing list. At 3 Wood to 1, Charcoal is barely worth making: 3 Wood burn for
30 s as fuel, the 1 Charcoal made from them for 30 s, so the kiln only buys the 15% speed of
Charcoal over Wood. At 2 Wood to 3, the same Wood burns 4.5 times as long as Charcoal (2 Wood
burn 20 s, 3 Charcoal 90 s), so converting is clearly worth the kiln.

## Design

`Recipes.Charcoal` makes 3 Charcoal from 2 Wood in 15 s (`MakeMany`). A kiln now makes 0.2
Charcoal a second, three times as much as before, and takes 0.13 Wood a second, a third less.
Orders and hold targets count units, so an order of up to 3 is one cycle and a hold's default
target is 3.

**Unchanged.** The cycle time, the kiln's cost, Charcoal's burn time and speed, and how the bot
chooses between Coal, Charcoal, and Wood.

## Code changes

- `src/Telaelus.Sim/Recipes.cs`: the Charcoal recipe.
- Sim tests that counted 1 Charcoal a cycle (`CraftingQueueTests`, `HoldTests`,
  `RenewablesTests`) and the bill-of-materials Wood check in `src/Telaelus.Bots.Tests`.

## Blueprint updates

- `docs/blueprints/buildings.md`: the Charcoal recipe in the Kiln's text and the "At a glance" table.
- `docs/blueprints/resources.md`: Charcoal comes 2 Wood to 3.
- `docs/blueprints/testing.md`: the held kiln's status.

## Verification

- Sim and bot tests pass.
- Worlds 1 to 48, bot seeds 1 to 8 against `20261212-174310-bigrun-fixes`: no new stalls, and the
  paired mean per run.

## Results

- Sim tests (538) and bot tests (136) pass.
- Worlds 1 to 48, bot seeds 1 to 8 (`20261212-181419-bigrun-kiln`) against
  `20261212-174310-bigrun-fixes`: all 384 reach, as before; -0.52 h per run ± 0.06 h (211 faster,
  73 slower); median 9.8 h to 9.3 h; total blackout 204.1 h to 63.7 h.

## Decisions

- Keep the 15 s cycle: the TODO names the amounts only, and a faster kiln is part of what makes
  Charcoal worth making.
