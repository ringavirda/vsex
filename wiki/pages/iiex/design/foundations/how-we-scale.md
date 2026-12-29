---
public: true
mods: [iiex]
order: 3
---

# How we scale from the sources

A period furnace's figures cannot go into the game as they stand, because the furnace a player already knows is itself far from the period, as [Vanilla against reality](vanilla-against-reality.md) sets out. The mod takes its proportions from the period books and its scale from the base game. This page is the method, the worked figures, and the numbers left alone on either side.

## Reading the figures

A unit (u) means two things here, and each figure says which. A unit of mass is the item measure on [Scale and units](scale-and-units.md). A unit of make is a furnace's rate of output in u a game hour, and it is not a unit of mass. "Worked out" marks arithmetic on a book's figures, where the book does not state the result. "Proposed" marks a design the mod's code does not run yet.

## The rule

Each furnace's make, and its fuel for a given weight of iron, are its period ratio to one reference fire, multiplied onto the base game's bloomery. The period gives the ratios and vanilla gives the scale.

| | Anchor: the vanilla bloomery | Reference: Overman's blomary fire |
|---|---|---|
| **Make** | 600 u over 10 game hours, 60 u an hour | 16.6 kg of iron an hour |
| **Fuel** | 6 items for 600 u, 0.01 items a unit | 2.08 kg of charcoal a kg of iron |

The bloomery's column is read from the game's code. The sources and the arithmetic of the fire's column are on [Vanilla against reality](vanilla-against-reality.md). The blast furnace's make and fuel are built on the two columns in this section and the next.

The two columns give two factors, and air stays out of them: blast is kept in real litres a second and kilopascals, and the iron and fuel that a volume of air carries are the game's own factors.

- **Make factor:** 60 u an hour over the fire's rate is 3.608 u of iron for each period kg of iron, taken on the rate before it is rounded to 16.6. A period rate in kg an hour times 3.608 is a game make in u an hour. Against the unit of mass at 0.70 kg that is 2.53 times the period's iron, which is the gap the bloomery shows on make.
- **Fuel factor:** the bloomery's 0.01 items a unit stands for the fire's 2.08 kg a kg. A furnace that burns some fraction of the fire's fuel on the same weight of iron burns that fraction of 0.01.

## Worked examples

### Make

| Furnace and blast | Air | Make | Bloomeries of output |
|---|---|---|---|
| Blast furnace at its full need of air, charcoal | 472 L/s | 371 u an hour | 6.2 |
| Blast furnace at its full need of air, coke | 620 L/s | 395 u an hour | 6.6 |
| Blast furnace on a Watt blowing engine, coke | 979 L/s | 623 u an hour | 10.4 |

The charcoal rows rest on Overman's charcoal stack, 16-18 tonnes a week, Overman, p. 165, blown at 1000-2000 cubic feet a minute, Overman, p. 401. The coke rows rest on Truran's Dowlais furnace, 25 tons of air a ton of pig, Truran, p. 78. Against the period, the furnace at its need on charcoal is 17.3 tonnes a week, inside Overman's 16-18.

### Fuel

| Fuel | Period figure | Share of the fire's fuel | Items a unit |
|---|---|---|---|
| Charcoal | 180 bushels a ton of pig, Overman, p. 151, against the fire's 300 | 0.60 | 0.00600 |
| Coke | 45.3 cwt a ton of pig, Truran, p. 120, which is 2.265 kg a kg | 0.39 | 0.00388 |

Coke comes out at 0.39 because it is counted in items: 2.265 kg is 1.09 times the fire's 2.08 kg by weight, worked out, and a coke item counts 2.81 charcoal items. Both fuels burn less for a unit of iron than the bloomery does.

### Air for a kg of fuel

| Fuel | Air a kg of fuel | Fuel a kg of pig | From |
|---|---|---|---|
| Charcoal | 13.3 cubic metres | 1.246 kg | The stack's make and blast, Overman, p. 165, and Overman, p. 401, with 180 bushels a ton, Overman, p. 151, at the bushel of Overman, p. 117 |
| Coke | 9.0 cubic metres | 2.265 kg | 25 tons of air a ton of pig, Truran, p. 78, with 45.3 cwt a ton, Truran, p. 120 |

Both air figures are worked out, each by pairing a book's blast with its own make and fuel.

## Kept as the period has it

| Number | How it stands |
|---|---|
| **Air** | Real litres a second and kilopascals, as above |
| **Charcoal and coke pairs** | Each fuel keeps its own period pair of blast and make. On equal air charcoal is the faster fuel, and no figure is bent to equalise the two |
| **Fuel item mass** | Proposed: a period bulk density on the coal pile's measure, so a charcoal item is 10 kg and a coke item 28.1 kg. The mod's code still counts 5.0 and 14.06 kg, the same 2.81 to one |
| **Grates that heat no iron** | Proposed: boilers, kilns and coke ovens keep period figures, while every furnace that works iron burns by the fuel factor above |
| **Machines** | Drawn at their period size to whole voxels |
| **Stock forms and items** | Round game sizes, with the period figure as a check |

## Kept as vanilla has it

These numbers are the base game's and the mod leaves them alone. Each is set out on [Vanilla against reality](vanilla-against-reality.md), or on [Scale and units](scale-and-units.md) where it is a measure.

- 5 u a nugget in the bloomery.
- The bloomery's 6 fuel items and 10 game hours.
- The coal pile's bake of 12 game hours, which the mod's coke oven also runs.
- The vanilla helve hammer.
- The 100 u ingot, and the rod and plate smithing plans.
- The block rates of fired and refractory brick.

## When the ladder picks the number

The [rate of 2.5 u a voxel](scale-and-units.md) gives a candidate for a metal item's mass, and the final figure is the nearest one that divides through everything downstream. The drawn pig measures 156 voxels, which is 390 u by the rate, and ships as 75 u, the mass of 30 voxels, because 75 divides where 390 does not. A machined part rounds to the nearest 5 u.
