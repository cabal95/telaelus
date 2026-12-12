# The bot works motherlodes and worked-out fields

- Status: Implemented
- Id: 2612121306-bot-deep-sites
- Depends-on: 2612112318-think-when-idle

## Summary

The planner bot builds a Deep Mine or Deep Well beside a motherlode or a worked-out cell when it
must (no live field of the deposit is left to it) or when it pays (the site is already where the
network reaches and a live field would need an Outpost and a long wait). A known live field the
network reaches always comes first. A building on a motherlode works the yield most needed, and
switches at most once an hour of play. The pre-check counts a motherlode, and the worked-out cells
a field leaves, as unlimited supply once Deep Mining (or Deep Drilling) can be reached.

## Motivation

Today the bot skips motherlodes, never builds a Deep Mine or Deep Well, and demolishes an
extractor whose fields ran out. A player at Tier 3 does neither: a motherlode beside the base is an
endless source, and a worked-out field with a Deep Mine beside it keeps giving after the field is
gone. Measured on 2026-12-11, this is about play that looks like a player's more than about
finishing: over 24 worlds with 3 bot seeds each, only 9 extractors in all 72 runs ran out of
fields, and the pre-check over seeds 1 to 200 finds 2 worlds short (71 and 138, of Rare Earths),
neither with a Mineral Sands motherlode within reach. The user's answers to the four open
questions set the rules below.

## Design

**Deep levels and their sites (as the sim has them).** The Deep Mine (Mine level 3) and Deep Well
(Oil Well level 3) are Tier 3 and unlocked by Deep Mining and Deep Drilling (1500 s each; 60 Steel,
30 or 20 Concrete, 10 Electric Motors). With no live field of their family in range (radius 9 for
the Mine, 4 for the Well), one works a site its footprint touches or borders: a motherlode its
family works, else a worked-out cell of a deposit in its `DeepSites`. Rates: a motherlode's largest
share every 5 s and a smaller share in proportion (Laterite Bauxite 7.5 s, Mineral Sands Rare
Earths 25 s); a worked-out cell every 20 s (Mine) or 26.7 s (Well). For comparison, Iron Ore from a
live field takes 8 s with a Mine, 4.6 s with a Drill Rig, and 3.7 s with a Deep Mine. Any number of
deep buildings may border one site, each with its own output choice.

**What the bot knows.** `KnownWorld` also keeps the motherlodes in explored cells, listed under
each yield, and the worked-out cells (from the sim's public `WorkedOut` record, which the world
shows as a marker), listed under their deposit, both nearest the HQ first. A **deep site** of a
deposit is a known motherlode that yields it, or a known worked-out cell of it that its family's
deep level works.

**Need.** A deposit's remaining need is what the plan still has to gather of it, estimated from the
bill of materials: the deposit's building, research, and fuel share times the fraction of plan
steps not yet done, plus its goal share, less what is in storage; never less than what is wanted
now and not in storage. (Each step's own bill is not kept, so the fraction of steps stands in for
it.)

**Choosing a source** (in `PlaceExtractor`, and in Throughput when it adds another extractor of a
deposit), in order:

1. An unworked live field the network reaches (as today): it is worked first. A field already
   known and easily accessible beats any deep site.
2. While the deep level cannot be reached yet (below Tier 3), nothing changes: today's field
   beyond the network, exploring, and falling back.
3. **Pays:** when the nearest live field lies beyond the network, a deep site the network reaches
   (as a field counts as reached today), when the deep estimate is no longer than the field
   estimate:
   - deep hours = research left (the project's time while it is not done) + need × the site's
     seconds per unit of this deposit / 3600;
   - field hours = `OutpostSetupHours` (0.5) + need × a live field's seconds per unit with the best
     unlocked extractor / k / 3600, where k is the known live fields of the deposit within an
     Outpost's coverage of the field the bot would reach for, at most 4 (one extractor each).

   So a small need is met from a site already at hand, while a large one (the user's example: an
   Outpost that brings 4 Iron Ore fields in reach while a lot of Iron is still needed) still goes
   to the Outpost. Costs are left out; time stands in for them.
4. **Must:** no live field of the deposit has been known for `FallbackSearchMinutes` (20) of
   exploring, or no frontier is left, and a deep site is known anywhere: the bot builds beside it
   (one the network reaches first, then the nearest), reaching the network out to it as it would
   for a field. This comes before falling back to another input, since it keeps the same plan.
5. Otherwise, as today.

The deep level's research is demanded like any locked building's ("Locked buildings are unlocked
first").

**Placing.** A deep building is placed through the bot's usual build (`BuildAt`) at its level 3
directly, on a spot whose footprint touches or borders the site's fine cells, online, and with no
live field of its family within its work radius (else it would work that field instead). The
search is centered on the site. A site with no such spot is left alone for `NoSpotSeconds`.

**Worked-out fields at home.** Before Upkeep demolishes an extractor whose fields ran out, when its
footprint borders a worked-out cell of a deposit the plan still needs, the deep level's tier is
reached, and no unworked live field of that deposit lies where the network reaches, the bot
upgrades it in place, a level at a time, up to the deep level (each upgrade price is less than a
new building). Otherwise it is demolished as today. This is simpler than running steps 3 and 4 for
the cell: the building already stands there, so there is no Outpost to weigh it against.

**Output.** Placed on a motherlode, the building yields the deposit it was built for. After that,
each think it is set to the yield with the largest remaining need (not Plenty), but switches at
most once per `DeepSwitchMinutes` (60) of play (game time, since a bot run has no wall clock),
counted from its last switch or from when it was placed. A worked-out cell has one yield.

**Hauling and upkeep.** A deep building is a collector like any extractor (trucks, Depots, hand
collection). It is never demolished for running out: a site never does.

**Pre-check.** Once the goal's bill reaches Tier 3 and the deep level's own bill of materials
(`building:Mine:3`, `building:Oil Well:3`) is covered by what is in reach, a motherlode in reach
counts as unlimited supply of each of its yields, and a deposit the deep
level works from worked-out cells counts as unlimited when at least one of its fields is in reach.

## Code changes

- `src/Telaelus.Bots/Bot/KnownWorld.cs`: motherlodes by yield and worked-out cells by deposit.
- `src/Telaelus.Bots/Bot/PlannerBot.Deep.cs` (new): deep sites, the remaining need, the two
  estimates (`DeepEstimate`), pays and must, the placement, the output choice and its hourly
  switch, and the upgrade in place.
- `src/Telaelus.Bots/Bot/PlannerBot.Demand.cs`: the source choice in `PlaceExtractor`, must before
  falling back in `Explore`, a deep building counted for its output in `WorkedDeposits`, an
  extractor upgraded when asked, `InNetworkReach` for a point.
- `src/Telaelus.Bots/Bot/PlannerBot.Upkeep.cs`: the output choice each think; upgrade in place
  before demolishing.
- `src/Telaelus.Bots/Bot/PlannerBot.cs` (Throughput): the same source choice.
- `src/Telaelus.Bots/Bot/BotSettings.cs`: `OutpostSetupHours`, `DeepSwitchMinutes`.
- `src/Telaelus.Bots/Run/PreCheck.cs`, `PreCheckReport.cs`: motherlodes and worked-out supply as
  unlimited (`PreCheckLine.Unlimited`), shown as `unlimited` in `check`.
- Tests in `src/Telaelus.Bots.Tests`: a worked-out field with no other field left gets a Deep Mine
  beside it; a reachable live field beats a motherlode in reach; a large need picks the Outpost
  with 4 fields and a small one the motherlode in reach; the output switches to the most needed
  yield, at most once an hour; a depleted Mine bordering its worked-out cell is upgraded, not
  demolished; the pre-check counts a motherlode once Deep Mining is reachable.
- `TODO.md`: the motherlode item goes.

## Blueprint updates

- `docs/blueprints/bots.md`: what the bot knows, the source choice, placing, upkeep, output, the
  pre-check.
- `docs/blueprints/buildings.md`: the stale line that a motherlode yields one resource at a time
  (any number of deep buildings may border it, each with its own output).

## Verification

- Bot tests pass, the new ones among them.
- Seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`, compared with the batch before: all reach
  launch, and the paired change in game time, the runs that built a deep building, and why each
  did (Pays or Must) are reported.
- `check --seeds 1-200`: which worlds the new pre-check passes that it failed, and that none it
  passed now fails.

## Results

- Bot tests: 127 pass, 6 new in `DeepSiteTests`.
- Batch `20261212-125341-deep` (seeds 1 to 24, bot seeds 1 to 3, `--max-hours 30`) against
  `20261212-122102-idle5-main`: 72 of 72 reach launch in both, paired change +0.00 h per run, and
  71 of 72 runs play exactly as before. No run built a deep building. In 18-3, at 9.3 h a Sulfur
  site paid, so the bot began Deep Mining; launch came 3 s later than before, with the research
  129 s of 1,500 along. These worlds rarely run fields dry within a run, as the motivation found,
  so the batch shows the rules do no harm; the tests show they act.
- Think, sim, and snapshot wall time all rose about 2.7 times against the baseline batch, the
  think share holding at 49%: the machine was busier, as with the baseline itself.
- `check --seeds 1-200`: 198 of 200 winnable, as before; 71 and 138 stay short of Rare Earths with
  no Mineral Sands motherlode in reach. No world that passed now fails.

## Decisions

- Deep buildings only when they must or when they pay, a known reachable live field first, and
  the most needed yield with at most one switch an hour (the user's answers).
- "Once an hour" is game time: a bot run has no wall clock, and an hour of play is what a player
  would feel.
- The trade between a site at hand and an Outpost is estimated in time, with one tunable setup
  cost for an Outpost; the batch shows whether 0.5 h is right.
