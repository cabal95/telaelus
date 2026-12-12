# Bugs / Quality of Life


# Features

* Buildings should gain some kind of indicator(s) to show when they are powered off, active, idle, in hold mode, etc. Not sure if we need to show active state. As long as all other states are shown they just need to be able to tell it is active or not. Even something like building lights being on/off might be helpful.
* Need a way to see what buildings are drawing power. Maybe 'U' (usage) key to open a left panel showing the buildings currently using infinite resources, how much, and a way to jump to the building.

# Balancing

* Charcoal Kiln should probably take 2 wood and output 3 charcoal, instead of 3-to-1. That gives more reason to bother converting to charcoal.
* Need to find a way to move the material transfer research up to tiers 2 and 3.
* Lumber Camp speed should be reduced by 50%.
* Mine speed should be reduced by 50%.
* During brownout, lets just subtract 25% from speed instead of multiply by scale.
* Electric smelter, maybe drop to power draw of 40 from 60.
* Road should cost 2 stone total per placement instead of 4. Cost 3 stone on sand/snow/mud.
* Water Wheel should supply 10 power.
* Battery Banks drain too fast: one stores 6,000 power-seconds and gives out at most 50, so it empties in 120 seconds at full drain. Raise the capacity or lower the rate.
* Control Module fabrication should be moved from Assembly Plant to Shipyard.
* Shipyard should have a single recipe to construct a ship, 5 minute construction time.
* Fields should have fewer resources. Lets try 1/4 of what we have now per field. For wood, lets go with forest trees at 250 and other trees at 150. Tune with the bots rather than by playing: `check --seeds 1-24` first (fast, shows worlds the cut makes unwinnable), then a batch run to compare launch times.

# Ponderings

* Not sure I love the smelter building tiers instead of being distinct buildings.
* Wondering if we should have a dedicated building to set "hold" levels across all buildings including order. Having this building on network would unlock the Hold feature in all buildings. Individual buildings would just have a Hold mode that runs off of the central hold list. A building (smelter) that can build multiple items crafts the highest priority item on the hold list that is craftable and below threshold. The current method of crafting requires spending all your time trying to figure out what buildings need to be managed, what buildings are crafting what, etc.
* Life Support Unit has a recipe (Assembly Plant) but nothing uses it yet. (Heat Shield and Sensor Array go into the Fission Reactor.)

# Bots

* Bot think time, after the spot search changes (2612112129-spot-search-cost). Check the `Think by pass` and `Costliest searches` lines in the next batch's `summary.md` before picking one of these:
  * Memo the explorer's path search (`ApplyTask`, through `Explorer.Next` and `Simulation.FindPath`): keep a frontier path until the player strays from it. Seed 2's profile had it at 18%, and `Crossing.Find` at 9%.
* Power blackouts from fuel saving (worlds 2, 13, 18, 19): saving Wood switches every Wood burner off, generators first, until a new Lumber Camp stands or Wood is back to half its storage. Three softer rules were tried in 2612112224-power-provider-fallback and all stalled more runs than they saved blackout. In 2612112246-explorer-skips-lakes, world 2 bot seed 2 reached Tier 4 at 20.7 h and then waited 7.7 h for 40 Steel Beam for the Shipyard (Steel near 0, Wood burned), timing out at 30 h. The real fix is likely more Wood sooner (more Lumber Camps or Foresters before the burners outgrow them), not gentler saving. Seed 13 also switches buildings off and on about 1,100 times each in 9.6 h.
* Judge a bot change on several bot seeds per world (`--bot-seeds 1-3`): one bot seed per world swings by hours on unchanged code.
* A slower think cadence only pays if each think gives the player enough work to last until the next. Today the player finishes one short walk and stands idle, so at 5 s and 15 s exploring slowed and launches were lost. Either queue a chain of walk targets into the fog per think, replanning when blocked, or think early whenever the player goes idle. Worth doing only if bot speed matters again.
* Teach the planner bot to work motherlodes and build Deep Mines and Deep Wells. Today it skips motherlodes and never builds either, so worked-out fields and motherlodes are no supply to it, and the run pre-check counts only plain fields. When the bot learns these, the pre-check should count them too, as unlimited supply of their yields.
