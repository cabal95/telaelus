# Bugs / Quality of Life

* Roads seem to snap to a 2x2 grid. This makes it difficult for the player to layout a base structure unless he places the roads first.
* When building panel is open on collectors or other buildings with a range, the range should be shown.
* The Quarry offers Limestone only when it stands beside a Highlands mountain; beside any other mountain its output dropdown is stuck on Stone with no reason given. Either make the requirement clear (in the build ghost, the panel, or a tooltip on the disabled dropdown), or only allow the Quarry to be built beside a Highlands mountain.

# Features

* Buildings should gain some kind of indicator(s) to show when they are powered off, active, idle, in hold mode, etc. Not sure if we need to show active state. As long as all other states are shown they just need to be able to tell it is active or not. Even something like building lights being on/off might be helpful.
* Need a way to see what buildings are drawing power. Maybe 'U' (usage) key to open a left panel showing the buildings currently using infinite resources, how much, and a way to jump to the building.
* Buildings should have a way to configure when they run (24h or daylight). We don't want to use 12h because some planets will have a shorter day cycle. The question is should all buildings (with a few specific exceptions like HQ, Relays, etc) have this setting, or only buildings that consume power and water. This would make it easier to have expensive to run buildings take advantage of solar power during the day but then turn off at night.
* Geothermal power plants.

# Balancing

* Control Module fabrication should be moved from Assembly Plant to Shipyard.
* Shipyard should have a single recipe to construct a ship, 5 minute construction time.
* Single-biome deposits with no other source (Sand and Crude Oil in Desert, Rare Earths and Uranium Ore in Tundra, Crystals in Volcanic) need a second biome, a motherlode, or a made stand-in, so a planet without that biome (a desert planet with no Tundra) still works. Smaller fields make this sharper.

# Ponderings

* Not sure I love the smelter building tiers instead of being distinct buildings.
* Wondering if we should have a dedicated building to set "hold" levels across all buildings including order. Having this building on network would unlock the Hold feature in all buildings. Individual buildings would just have a Hold mode that runs off of the central hold list. A building (smelter) that can build multiple items crafts the highest priority item on the hold list that is craftable and below threshold. The current method of crafting requires spending all your time trying to figure out what buildings need to be managed, what buildings are crafting what, etc.
* Life Support Unit has a recipe (Assembly Plant) but nothing uses it yet. (Heat Shield and Sensor Array go into the Fission Reactor.)

# Bots

* Add logic to switch to solar power and battery arrays in late game. This should be gated behind a bots personality setting of some kind as well as how much coal is available within reach in fields. In other words, if the map has coal coming out the ears, a player probably wouldn't bother. If coal is scarce (e.g. we keep having to use charcoal/wood) then at least some solar power should be built.
* After smaller fields: plan the next field and extractor before a worked field runs out, so turnover leaves no gap and no hand harvesting.
* After smaller fields: keep Burner Generator fuel ahead of the burners: want the Coal (or Charcoal) the running generators will burn, so a worked-out Coal field brings a new one before they starve.
