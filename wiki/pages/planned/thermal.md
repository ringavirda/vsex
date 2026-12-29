---
public: true
planned: thermal
order: 20
summary: "Every block has a temperature, and a building warms up and cools down over hours, as a real one does."
---

# Thermal mechanics

**Status** Planned. Nothing is built yet: what the mod does is settled in its main lines, and how the heat is worked
out, block by block, is still being designed. The figures on this page are the current working numbers and may
change.

**Where it comes** After Iron Industry (iiex) and the early-game mod, beside the [water mechanics](water.md) mod, and
before Industrial Homestead and siex. It requires iiex. No other mod of the family requires it.

In the game today a room has no temperature of its own. Whether a space counts as a room is worked out when something
asks, from its walls and openings, and a fire warms a player only by being near. This mod counts heat the way the
water mod counts water: every block has a temperature, heat moves from warm blocks to cold ones through walls and air,
and a building warms up and cools down over hours, as a real one does.

## Heat in the game today

| What the game does | What follows |
|---|---|
| A room is found by a search that gives up past about 14 blocks on a side | a hall, a barn or a workshop of any size is outdoors |
| A room holds no heat; being inside gives a body +1 and no wind | a stone house is as warm the moment the fire is lit as after a day |
| A fire warms a body that is near it, more slowly with distance inside a room | a room is warm only beside its fire |
| A wall's material counts only as warm or cool, and a chiseled block as a wall only when at least half full | a plank wall and a stone wall differ little |
| A greenhouse adds a fixed +5 C to crops | no greenhouse is heated, and none cools |
| Every other temperature is the climate at that spot | a furnace warms nothing around it |
| A fire, once lit, burns any fuel and leaves nothing | coal lights from a torch, and no ash is left to clear |

## Temperature, block by block

Every block has a temperature. A block that is close to its climate's temperature is simply the climate; only blocks
that something has warmed or cooled are worked out, so a world of cold blocks costs nothing.

* **Solid blocks** pass heat by conduction, at the rate of their real material, and store it by their weight and
  the heat their material holds. A stone wall is slow to warm and slow to cool.
* **Air** passes heat by moving. Inside an enclosed space the air mixes, warm air rising first. Outdoors, air
  loses its heat to the climate, faster in wind.
* **Each face** of a wall block trades heat with what it meets: the air of a room, the open air outside, or the
  next solid block. A wall between two rooms passes heat from the warmer to the colder.
* **Below ground** the earth settles at the year's average temperature for its climate, so a cellar dug into soil is
  cool in summer and free of frost in winter, with no special rule for cellars.

### Enclosed spaces

The mod finds enclosed spaces with a detector of its own, up to 16,000 blocks by default, a server setting. A space
larger than that is outdoors. The space decides which air mixes, and counts its openings: an open door or window
trades the room's air with the air outside. The game's own uses of rooms, cellars for food, greenhouses for crops
and a body's warmth indoors, read the mod's spaces instead.

### Outdoors

The field works outdoors as well. A furnace, a boiler, an engine or a heater standing in the open warms the air and
ground around it, falling off with distance. It melts snow and ice near it and keeps pipes near it from freezing. A
blast furnace standing outdoors holds a warm area of about 8 blocks around it.

### What a player feels

A player feels the temperature of the air they stand in, and, as now, the warmth of being near a fire. The radiant
warmth of a fire is the game's nearness warmth, so standing by the fire in a warm room counts both, without the fire
counting twice.

## Walls and insulation

A wall passes heat by the real conductivity of what it is made of. Every wall block is a metre thick, and at that
thickness the real numbers come out as they would in a building a metre thick: a metre of pine planks passes about a
sixteenth of the heat a metre of granite does. A plank wall is a far warmer wall than a stone one.

Slabs, chiseled blocks, glass panes, doors and trapdoors count by how much of the block they fill and by their real
thickness: a slab is half its material and half air, a chiseled block is its voxels by material, a glass pane is a
few millimetres of glass and a door a few centimetres of plank.

The mod adds a few period ways to keep heat in:

* **Linings**, laid on any face of a wall: felt, sawdust board, slag wool and lime plaster. Each adds its own
  resistance to that face. 5 cm of felt on a metre of granite cuts its heat loss to under a third.
* **Thin panels**, a quarter block or a slab thick: a timber panel filled with sawdust, a quarter block of brick.
  At that thickness the period builds behave as their numbers say.
* **Double windows and shutters**, as linings on an opening.

Lagging on pipes stays where it is, with the pipes.

Working figures for one room, 5x5x3 inside, with granite walls a metre thick: a 10 kW fire holds it about 48 C above
the air outside, and takes some 59 hours to settle there. The room's air alone warms a degree in about 9 seconds;
the walls, which hold some five hundred times as much heat as the air, are what take the hours.

## Fire and fuel

With the mod installed every fire burns by one rule: the mod's own fireboxes, the game's firepit, forge, coal pile and
kilns, and iiex's furnaces and boilers. Without the mod every fire burns as the game's does now.

A fire is a bed of fuel with a temperature. Each fuel catches at its own temperature: wood at about 300 C, charcoal
at about 350 C, bituminous coal at about 450 C, anthracite higher. A burning bed heats what is laid on it, a cold
charge takes heat to warm and dry, and the bed burns on the air that reaches it, from below through the grate or over
the top on an open hearth. From that, the old way of lighting a fire follows with no rule of its own: kindling lights
wood, burning wood brings the bed hot enough for coal, and coal piled on a small or cold fire smothers it. A torch
lights kindling, not coal. A forge or a furnace under a blast lights coal readily.

The game's firepit is built and lit as it is now, and still takes coal, which catches once the wood under it is hot.

Coal burns as a bed and wants a grate, an ash pit and a firebrick firebox. Wood burns mostly as flame and burns on a
grate or on a solid hearth. A range built for coal burns wood as well; a stove with a solid hearth burns coal poorly.

How well a stove heats is not a number set on it. The heat its passages do not take goes up the chimney, and
block-info shows the stove's figure as it burns.

### Ash

A fire leaves its fuel's ash: about 1% of the wood it burns as wood ash, and about 10% of the coal as coal cinder.
Ash fills an ash pit, and a full pit, or cinder fused on the grate, starves the fire. The poker shakes the grate
clear. Proposed uses: wood ash boiled down to potash and spread on fields; coal cinder in brick clay, in black ash
mortar and on icy paths, and sifted for its unburnt coal.

## Smoke and flues

Flues built in masonry are a network of their own, block by block, separate from iron pipes. A flue block is a
masonry block with a channel in it, so a flue runs inside a wall and the wall is warmed by it. Hot gas rises by its
own draught, gives its heat to the brick as it passes, and leaves at the top of the chimney. A cold flue draws poorly
until it warms up.

A fire whose flue is shut or blocked sends its smoke and gas into the room, and burns on until the room's air runs
short and it chokes itself out. A sealed 5x5x3 room puts out a wood fire after about 5 kg of wood, less whatever its
openings let in.

Where the Real Smoke mod is installed, the smoke is Real Smoke's: fires and leaking flues hand their smoke to it, and
what leaves a chimney is its smoke above the chimney. Where it is not, the mod counts smoke in each enclosed space,
cleared by the flues and the openings.

Soot building up in flues is not part of the mod.

## Four ways to heat

| Way | What it is | How it heats |
|---|---|---|
| Fireplace and stove | an open fireplace and chimney; a cast-iron stove and stovepipe from iiex's foundry | quickly and mostly by radiation; most of an open fire's heat goes up the chimney; an iron stove holds little and its room cools soon after it goes out |
| Masonry stove | a cast-iron firebox and brick flue passes, with heated walls, floors and benches | fired once or twice a day; the brick stores the heat and gives it back over 12 to 24 hours |
| Steam and hot water | a boiler, iron pipes and radiators | many rooms or buildings from one fire, each by its valve; stores little and freezes when the fire is out |
| Cellar warm-air furnace | a furnace under the house and ducts to the rooms | by the warm air the ducts carry |

### Fireplace and hood

An open fireplace is a hearth whose throat opens into a flue. It warms mostly by radiation, and it draws far more air
than it burns, so most of its heat goes up the chimney and the room's air goes with it, replaced by cold air from the
openings. The usual figure is 10 to 20% of the heat reaching the room. A shallow hearth with splayed sides and a
narrow throat, the build Count Rumford published in 1796, does better.

A hood is a flue block that takes the smoke of whatever burns under it. The game's firepit under a hood is the old
farmhouse's smoke hood.

### The masonry stove

The masonry stove is the period's heat store: a firebox of cast-iron parts, from which the player lays brick flue
passes up and down through a wall to a chimney above the stove. Walls of passes between rooms warm every room they
face, so one stove at the middle of a house heats the house.

* **Two fireboxes.** A kitchen range with a two-ring hob, an oven and a grate, which cooks and warms a heated wall
  beside it; and a larger heating firebox with no hob, for a stove where inner walls cross. The range is charged
  through its hob rings, and an open ring is an opening into the fire. The heating firebox has a charge door.
* **The ash pit.** Under each grate, with a door that sets the air the fire burns on. The fire is turned down at the
  ash-pit door.
* **Two dampers.** The main damper at the chimney keeps the heat in once the fire is out. The summer damper sends
  the smoke straight to the chimney, so cooking in summer does not heat the house. Shutting the main damper while
  the coals still burn blue is how a fire chokes the room.
* **Two kinds of flue block.** A thin panel carries the first passes, where the gas is hottest: it heats up fast and
  its face is the stove's hot wall, and glazed tile can line it. A full block is a plain channel on to the chimney,
  storing more and staying mild on its face.
* **No fixed length.** The gas cools as it goes. A stove with too much flue for its fire brings the gas to the
  chimney too cold to draw, and it smokes.

The hob and the oven cook as the game's firepit with a pot and the game's clay oven do.

### Steam and hot water

Three systems, from the period's heating books:

* **Low-pressure steam.** Radiators on a steam line, the water from them running back to the boiler. The steam is
  held at a very low pressure and the boiler stands well below the radiators, so they drain when the steam is off.
* **Gravity hot water.** A boiler below and radiators above, with an open header tank at the top of the circuit.
  The water circulates on its own, warm water rising and cooled water falling back. A circuit is a flow pipe and
  a return pipe, and each radiator bridges the two.
* **A back boiler** behind the kitchen range's firebox, feeding a small circuit and a tank.

The heat comes from a radiator or from bare pipe:

* **The cast-iron sectional radiator**, cast in iiex's foundry and built up from sections, with a valve.
* **Any pipe left bare**, which gives off its heat. Lagging stops it.

And the boiler can be:

* **iiex's Cornish boiler**, stepped down through the existing pressure valve to a low-pressure line.
* **An engine's waste steam**, from an engine that exhausts to the air, run through a heating line.
* **A saddle boiler**, a small iron saddle over a fire of its own, for gravity hot water in a cellar or a
  glasshouse.

Water freezes. A pipe, radiator or boiler that freezes while full of water cracks and has to be replaced. Drain cocks
empty a circuit for the winter, and an empty circuit does not crack; lagging and a fire kept alight hold off the
freeze. iiex's water lines laid outdoors crack the same way.

## The cold side

Proposed, and less worked out than the heating: cold is the same field run the other way. Ice cut in winter and kept in an ice house cools a store without a machine.
Absorption refrigeration on ammonia, the period's cooling machine, is planned for when the lighting and chemistry
mod supplies the ammonia. A cooled sealed room is the game's cellar held colder than any season gives it, the
slowest food spoilage there is; crops under glass can be cooled as well as warmed.

## What reads it

With the mod installed these read the temperature of the block they are in, in place of the climate:

* a player's body temperature;
* food spoilage, cellars included;
* crops, beehives and fruit trees;
* ice on water, so a hot block keeps the water beside it open;
* pipes and intakes that can freeze;
* iiex's furnaces and blowers, which read their surroundings' temperature.

## With and without it

The mod is optional. Every block of the family that reads a temperature reads the climate without the mod, as it
does now, and the field's temperature with it. Without the mod every fire burns as the game's does.

## Not settled yet

* Whether the game's own small-room test for cellars stays beside the mod's spaces.
* How many temperatures a thick stone block holds through its thickness, and how a part-filled block conducts.
* How fast air mixes in a room, how warm air rises, and how much passes an open door.
* The heat each of the game's own fires gives, and the heat a furnace, boiler or engine loses, in kilowatts.
* Whether the game's snow cover and lake ice can be moved onto the field.
* How much heat a steam line loses on its way, with the mod and without it.
* What a server pays for a workshop full of furnaces, or a village in winter.
* Other heat and temperature mods, and how the mod sits beside them.
* Sun on a wall, rain on it, snow lying on a roof.
* The warm-air furnace's ducts, the stove's footprint, how much fuel each firebox takes, and the thin panel's
  thickness.
* How a radiator between flow and return sets its flow, and how a frozen circuit shows.
* How close the Real Smoke compatibility can go.
* Whether a hot stove face burns a player who touches it, and what the gas from a choked fire does to a player.
* Each fuel's numbers under the burning rule, which of the game's fire blocks are changed, and how.
* The ash items, their recipes, and which mod owns them.
