---
public: true
mods: [iiex]
order: 1
---

# Scale and units

You can play the whole mod without knowing how big a block is or how much iron there is in an ingot. We had to know both before the first machine was drawn, because a water wheel taken from an old book needs a size in blocks, and a casting needs a weight. This page is about the scale we settled on, and why most of it is the base game's own.

Where a figure here isn't in the game's files, it is plain arithmetic on the ones that are.

## A block is a metre

We read a block as a metre. The base game nearly says so itself: the player's eyes are 1.7 blocks above the ground, which is right for a grown person if a block is a metre. Items and machines are drawn on a grid of 16 steps to a block, and one such step, a voxel, is then 6.25 cm.

That one decision fixes the size of every machine in the mod. They are drawn at the size the real ones had, to the nearest voxel, and that's why so many of them are built in place from parts instead of being carried home as one block. The breast wheel is five blocks across because a small iron wheel really was about five metres, and you have to look up at it.

## The metal in a part

The game counts metal in units and an ingot is 100 of them, but it never says how much metal a unit is. We measured it from the base game's own items, by counting the voxels they are drawn with:

| Vanilla item | Size in voxels | Volume in voxels | Metal in units | Units in a voxel |
|---|---|---|---|---|
| **Ingot** | 3 x 2 x 7 | 42 | 100 | 2.38 |
| **Rod** | 10 x 2 x 2 | 40 | 100 | 2.50 |
| **Plate** | 9 x 1 x 9 | 81 | 200 | 2.47 |

The three come out so close to each other that the base game has, in effect, one density for metal without ever naming it. We rounded it to **2.5 units a voxel** and use it for the parts we draw. A rod then has exactly the 100 units it has in vanilla, and a cast part costs you as much iron as you can see in it. When the castings of a wheel empty your ladle, it's because the wheel is that big. Cast iron and wrought iron are counted alike, so a part costs the same units whichever of the two it is made of.

Some items get a rounder number instead. The pig, the rough bar that a blast furnace is tapped into, has 156 voxels in its drawing, which would be 390 units. It counts as 75, because a pig has to break up without leaving odd scraps, and 75 units are exactly three chunks of 25.

## What a unit weighs

A voxel is 6.25 cm on each side, so a unit of metal is about 98 cubic centimetres, or 0.7 kg of iron. An ingot is then about 70 kg. Nobody could carry a stack of those, but it follows from the size the base game draws its ingot at. It only matters when you compare the game with an old book, which is what the page [Vanilla against reality](vanilla-against-reality.md) does.

## Game time and real time

A game day lasts 48 real minutes unless the server changes it, so a game hour is two real minutes. Furnace rates on these pages are given for a game hour.

| In the game | On your clock | What takes that long |
|---|---|---|
| **1 hour** | 2 minutes | the hour that furnace rates are given for |
| **10 hours** | 20 minutes | one heat of a vanilla bloomery |
| **12 hours** | 24 minutes | a vanilla coal pile turning into coke |
| **18 hours** | 36 minutes | a vanilla charcoal pit |
| **1 day** | 48 minutes | |

This leaves a question about the blast. A blast furnace burns the air it is blown, and the pipe shows that air in litres a second, as a real blast main would have carried it. If the furnace burned it by your clock, an hour's work would take an hour of your evening. So the flow you read stays real, and the furnace does the work of a real hour in each game hour, thirty times faster than you see the air go by.

## The units you see

| What | How it is shown | What it means |
|---|---|---|
| **Metal** | units | 100 units are one ingot |
| **Air in a pipe** | L/s | litres a second |
| **Pressure in a pipe** | atm | measured from the air outside, so 0 is no pressure and 1 atm is one atmosphere more than outside |
| **Heat** | C | degrees Celsius |

Pressure is counted from the open air because that is what the gauge on a real boiler or blast main showed. It also makes the numbers easy to judge: a blast furnace on charcoal with one tub blast machine shows about 0.018 atm, and a riveted pipe bursts at 2.5 atm, so your blast pipe is nowhere near its limit.

## Steam

Steam isn't in the mod yet, and in this version pipes only carry air. When it comes, it will behave as real steam does: a litre of water boils into about 1,700 litres of steam at the pressure of the open air. A boiler will then need little water for a great deal of steam, and steam that is cooled back into water will leave almost nothing behind but empty space. That emptiness is what [Watt's engine](../explained/machines/watt-engine.md) worked by, so an engine in the game can only be true to it if the steam is.
