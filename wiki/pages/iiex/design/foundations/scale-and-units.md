---
public: true
mods: [iiex]
order: 1
---

# Scale and units

Most players never need to know how big a block is or how much iron an ingot holds. The mod does, because a machine drawn at a period size and a furnace rated from a period book only make sense on a stated scale. This page sets out that scale: what a block, a voxel and a unit are in the world's terms, how metal is measured from a drawn shape, and how game time relates to real time.

## Reading the figures

Metal is counted in units (u), and 100 u is one vanilla ingot. A voxel is the smallest cube a shape is drawn in, and a volume is given in cubic voxels. "Worked out" marks arithmetic on the figures given here, where the source does not state the result. "Proposed" marks a design not yet in the game.

## Block, voxel and unit

| Measure | On the game's grid | In the world |
|---|---|---|
| **Block** | 16 voxels an edge, 4096 cubic voxels | 1 m an edge |
| **Voxel** | 1/16 of a block edge | 6.25 cm an edge, worked out |
| **Unit** | 0.4 of a cubic voxel, by the rule below | 98 cm^3, 0.70 kg of iron, worked out |
| **Ingot** | 100 u | - |
| **Player** | - | 1.85 m tall, eyes at 1.7 m, the game's own figures |

The mod reads a block as a metre, and a machine is drawn at the period size of its duty on that reading. A part's edges in the shape file are voxel edges, so multiplying an element's three sides gives its volume directly. A vanilla ingot is drawn 3 x 2 x 7 voxels, which is about 19 cm wide, 12.5 cm high and 44 cm long, worked out: a far bigger bar than it looks in the hand. A unit is 0.4 of a 244 cm^3 cubic voxel, so 98 cm^3, and at cast iron's ordinary density of about 7.2 g/cm^3 that is 0.70 kg, worked out. The [Vanilla against reality](vanilla-against-reality.md) page reckons its masses with that figure.

## The rule: 2.5 u per voxel

One cubic voxel of drawn metal is 2.5 u. The rule belongs to the design page Density rule, and it is where the mod's metal masses come from: a part's solid volume is measured, multiplied by 2.5, and rounded to a value that divides cleanly through the forms it is cut into. It takes no account of the metal, so cast iron and wrought iron of the same volume are the same number of units. It is applied by hand when a part is designed, and no mass is generated from a shape.

The number is measured off the base game's own items.

| Vanilla item | Drawn size in voxels | Cubic voxels | Mass | u per cubic voxel |
|---|---|---|---|---|
| **Ingot** | 3 x 2 x 7 | 42 | 100 u | 2.381 |
| **Rod** | 10 x 2 x 2 | 40 | 100 u | 2.500 |
| **Plate** | 9 x 1 x 9 | 81 | 200 u | 2.469 |

The three items average 2.450 u a cubic voxel, so vanilla holds very nearly one density without ever stating it. The masses are vanilla's too. The tool molds take 100, 200 or 900 u, on the ingot's scale. The rod's smithing plan is 40 voxels, inside one ingot's 42, so it costs one ingot; the plate's plan is 81, past 42, so it costs two.

The mod rounds the mean up to 2.5 for two reasons beyond its staying inside the range of those three items. A rod drawn at vanilla's own size comes out at exactly 100 u, so a rolled rod and a smithed one are the same amount of iron. And 2.5 divides: a pig of 30 cubic voxels breaks into chunks of 10 and bits of 2, which are 75, 25 and 5 u, where 2.450 would leave fractions at every step.

### The smithing grid

The anvil keeps vanilla's own measure. An ingot lays 42 voxels on the grid for its 100 u, so a voxel of smithing work is 100/42 = 2.38 u, a little under the rule's 2.5. Proposed: a bar is drawn at 20 cubic voxels, which is 50 u by the rule, and lays 21 voxels on the anvil, which is 50 u by the grid, so a bar is exactly half an ingot on either measure.

### Brick

Brick follows the base game's block recipes, not the metal rule.

| Vanilla recipe | Blocks made | Cubic voxels a brick, worked out |
|---|---|---|
| **8 burned bricks and a mortar** | 4 fired clay brick blocks | 2048 |
| **8 fired refractory bricks and a mortar** | 2 refractory brick blocks | 1024 |

A refractory block takes twice the brick of a fired one. Proposed: a machine's masonry costs brick at these rates for the volume of brick its drawing shows, so a wall costs what the same volume costs laid as vanilla blocks.

## Time

The default day lasts 48 real minutes. The game's time speed of 60 alone would give 24, and its calendar speed multiplier of 0.5 doubles that. Every real time on this page is at the default day.

| Game time | Real time, worked out | Where it appears |
|---|---|---|
| **1 game minute** | 2 seconds | - |
| **15 game minutes** | 30 seconds | The grace a disrupted furnace gets before going out, where it has one |
| **1 game hour** | 2 minutes | The hour furnace rates are stated in |
| **1.67 game hours** | 3.3 minutes | Proposed: one 2-unit course of a furnace's fuel bed burning away |
| **10 game hours** | 20 minutes | A vanilla bloomery's heat |
| **12 game hours** | 24 minutes | A vanilla coal pile's bake into coke, and the coke oven's |
| **1 game day** | 48 minutes | 24 game hours |

The units of a fuel bed in this table count pieces of fuel and are not units of metal. One game hour is two real minutes, so a figure in game hours doubles to real minutes.

A long process, such as a bake, a smelt, a soak or cooling, counts calendar time as vanilla's ovens do, so sleeping or `/time add` moves it along. Real time is kept only where game time is unreasonable, and the page of each such case says so. A machine coupled to a network keeps real ticks and fast-forwards the game time its ticks did not cover. A machine tool is the exception: it credits game time tick by tick while its chunk is loaded and fast-forwards nothing.

### The machine second

A game hour is 120 machine seconds, the tick-by-tick clock a running machine counts in. A game hour runs a period hour's work, 3600 seconds of it, on the air one machine second carries. A furnace then burns 30 times a period second's fuel in each machine second, since 3600 / 120 = 30, while its air stays at the real figure. How that factor is used is on the Foundations page about scaling from the sources.

## Other units

| Quantity | Unit | Notes |
|---|---|---|
| **Fluid and gas volume** | litres (L) | Used everywhere for fluids |
| **Flow** | L/s | Steam and water |
| **Water to steam** | 1 : 16 | 1 L of water boils to 16 L of steam |
| **Temperature** | C | - |
| **Pressure** | atm | Absolute, with 1 atm the open air. Proposed: gauge, with 0 the open air, on the physical pipe model |

These are the units the mod's design pages use. A pressure on a page is absolute unless that page says it belongs to the proposed pipe model.
