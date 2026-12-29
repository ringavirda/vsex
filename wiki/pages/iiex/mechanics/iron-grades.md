---
title: Iron and its grades
covers: ["iiex:pig*", "iiex:ingot-*", "iiex:metalbit-*", "iiex:blister*", "iiex:steelcrucible-*", "iiex:furnace-puddlinghearth-*", "iiex:furnace-puddlingfirebox-*", "iiex:furnace-puddlingroof-*", "iiex:furnace-puddlingtop-*", "iiex:furnace-cruciblecore-*", "iiex:furnace-cruciblehearth-*", "iiex:puddled-ironball", "iiex:puddlingfettle", "iiex:tapcinder", "iiex:tool-paddle", "iiex:tool-rabble", "iiex:stock-shingled*", "iiex:*-castiron", "iiex:*-cruciblesteel"]
order: 5
---

Iron is not one material here. Three grades exist, each made a different way, and only one of them is
vanilla iron. Everything starts as pig, and which grade a player ends up with is a choice of which
furnace to send the pig to.

| Grade | Melting point | Made in | Forgeable | What it is for |
|---|---|---|---|---|
| pig iron | 1150 C | [blast furnace](/current/iiex/machines/coldblastfurnace/) | no | the shared intermediate; nothing else |
| cast iron | 1200 C | [[Cupola furnace]] | no | cast parts, plates, machinery |
| wrought iron | vanilla iron | [[Puddling furnace]] | yes | vanilla iron, and rolled stock |

Metal is counted in units throughout. The rule is one voxel cubed is 2.5 units, so charge units,
mold capacities and melt yields are all the same currency.

## Pig iron

The [blast furnace](/current/iiex/machines/coldblastfurnace/) reduces ore burden and pools molten pig iron behind its iron tap. It recovers
8.5 units of iron and about 1.4 units of slag per unit of ore content in the burden it melts, held
at a 6 to 1 ratio. Tapped into a canal that ends at a Sand Casting Bed, the heat freezes into
carriable pigs; the same bed casts a slag heat into Slag Brick instead, so tapping slag needs no
second station. Cast pigs while the furnace has iron to spare and stockpile them: the
[[Cupola furnace]] remelts them for parts. A pattern that takes pig iron can also be poured straight
from the furnace, for a big plain piece.

| Item | Units |
|---|---|
| Pig Iron | 75 |
| Pig Iron Chunk | 25 |
| Pig Iron Bits | 5 |

A pig on an anvil does not forge. The helve hammer shatters it into chunks instead, which
is how a 75-unit pig becomes something that fits in a cupola pile or a smaller recipe. Pig is
high-carbon, hard and brittle, and it is useless for tools by design: if it could be forged the
[[Puddling furnace]] would have no reason to exist.

## Cast iron

The [[Cupola furnace]] remelts pig and scrap into cast iron. It takes pigs, chunks, bits, iron or steel
scrap and cast iron parts directly, layered with fuel, with no prepared burden of any kind, and gives 96 units of
cast iron and 3.2 units of slag for every 100 units charged. That is flat: a cupola remelts rather than reduces, so
there is no ore share to scale it by.

Cast iron is poured, never beaten. It casts into the heavier machine parts the tier is built from:
Casing Plate, Flywheel Spoke Casting, Cast Ladle Bowl. It substitutes for vanilla iron in build
recipes. Shafts, gear blanks, coupling boxes, pulleys and roller blanks take cast iron only; the
other iron patterns take pig iron as well. See [[Molten metal and casting]] for how the casting
stations work.

## Wrought iron

The [[Puddling furnace]] decarburises pig into wrought iron, which is vanilla iron. It never melts
iron at all: it works the bath at 1400 C, which sits between pig iron's 1150 and wrought iron's
1482, so pig melts down and the decarburised metal comes to nature and balls up instead of staying
liquid.

A heat is four pigs, two on each of two rows. The bed is fettled with Puddling Fettle in one click, then charged,
both through the main door, the hearth's big door. The pigs melt down into a bath in about 12 game minutes of held heat, and then the work is
manual: the bath boils, and a Rabbling Bar through the small working door, or the open main door, keeps it worked, about eight strokes, until
the iron comes to nature. A bath left to settle burns its iron to the cinder. Then each Rabbling Bar stroke gathers one
Puddled Ball out of the bath and a Puddler's Paddle draws one off the bed through the main door, with a 3-second
cooldown shared between all strokes.

| Quantity | Value |
|---|---|
| pigs per hearth | 4, two a row |
| metal in one heat | 300 units |
| Puddled Ball | 50 units |
| balls per heat | 6 |
| cinder run off a heat | 75 units |
| Tap Cinder from the cinder | 1 per 75 units set |
| balls per Shingled Bloom | 1 |

The spent fettling and any iron lost in the boil run off as cinder from the hearth's tap into a shank ladle, and the
ladle gives a Tap Cinder for every 75 units it holds, so short heats pooled in one ladle give a cinder for each 75 held,
not one a heat. A Tap Cinder grid-crafts back into exactly the four fettlings the next heat's bed wants, so a running
furnace never needs ore for its bed again.

Poured out of the ladle, the cinder stays cinder: in a canal, a mold, a sand bed or a puddle on the floor it sets to Tap
Cinder at the same rate, each counted by itself. It and blast furnace slag refuse each other.

Balls go under the helve to be shingled. One makes a Shingled Bloom, which is rolling stock; see
[[Rolling and the forming shop]].

## Numbered grades

Wrought iron also carries a number. No. 1 is plain vanilla iron: a bar rolled from one bloom, with no mark on the
stack, so it stacks with every vanilla iron item. No. 2 and No. 3 are made by welding piles.

| Grade | Made from | Durability | Mining speed and attack power |
|---|---|---|---|
| No. 1 | a bloom, or a bar rolled from one bloom | x1.00 | x1.00 |
| No. 2 | a pile of No. 1 pieces, welded | x1.15 | x1.05 |
| No. 3 | a pile of No. 2 pieces, welded | x1.30 | x1.10 |

Four merchant bars, or four square bars, laid in the crafting grid join cold into a four-bar pile, which takes the
lowest grade among its bars. The first pass at the [[Rolling Mill]] that welds the pile makes it one grade higher.
A pile of merchant bar rolls on the grooved set and the [[Shearing Machine]] cuts it into four No. 2 square bars; a
pile of those welds again to No. 3, whether rolled to square bar on the grooved set or across the wide set to a vanilla
iron plate. See [[Rolling and the forming shop]] for the routes.

A piece keeps its grade through rolling, shearing and the anvil to the head smithed from it, and the crafting grid
gives a tool, weapon or armour piece the lowest grade among its parts; the stick or the leather does not count.
Machine parts, fasteners, castings and anything melted down carry no grade. An iron pickaxe of 1000 uses lasts 1150
as No. 2 and 1300 as No. 3. Armour gains durability only.

An item's description names a No. 2 or No. 3 piece ("No. 2 iron") on a line of its own; its name does not change.
Graded and plain pieces differ in their stack and do not join in an inventory, on the ground or on the forge's floor.
Building bills take pieces by item and accept either. The Grade effects option of Expanded Lib turns the scaling off:
items then keep their grade and its line, and scale nothing.

## Slag

Slag is tapped alongside the iron and it is not waste. It casts into Slag Brick on the bed and builds as Slag Bricks, Slag Brick Slab and Slag
Brick Stairs. Ground, it becomes Powdered Slag.

## What goes wrong

**A pig will not forge.** It is not meant to. Put it on the anvil to break it into chunks,
or remelt it.

**A cupola is being charged with burden.** Ore burden in a cupola burns, counts toward the fire and
converts to nothing, and it pins the furnace in the Firing state. Charge metal, not burden.

**Tap cinder is piling up.** One heat's cinder is next heat's fettle. A heat's 75 units of cinder give one
Tap Cinder, which grid-crafts into the four fettlings of the next heat, so the loop closes rather than accumulating.
