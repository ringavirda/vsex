---
title: Cupola furnace
order: 3
---

## What it does

The cupola remelts pig and scrap into cast iron. It is the same machine as the
[blast furnace](/current/iiex/machines/coldblastfurnace/) running different data: the raceway, the columns, the melt and the
extinguish rules are all inherited unchanged. What differs is what it eats and what it makes, and that it has an iron
tap alone.

It takes Pig Iron, Pig Iron Chunk, Pig Iron Bits, iron or steel scrap and cast iron parts directly, layered with fuel,
with no prepared burden of any kind, and it melts them at 1200 C, which is well inside what a plain
charge reaches on cold blast. Remelting scrap is an iron-age job; reducing ore is not.

## Building it

The furnace is two parts, each crafted at the grid on the cupola's diagram and then built up on the block, stage by
stage, with two laid courses of hooped or banded brick between them: the hearth and the top.

1. Place the Cupola Hearth, made from 2 iron plates and a hammer on the cupola's diagram, and raise it in ten stages:
   the plates, the first and second courses, the iron tap's brick and its plate, the third course, the brick round the
   tuyeres, the two tuyeres and the rammed sand bottom. It is built of common brick of one kind, 50 bricks and 8 mortar.
   Each tuyere is a riveted straight pipe or a cast tuyere, as paid. The hearth carries the tap and both tuyeres, so
   none can be set on the wrong side. Its two courses round the bore are bare as built: right-click a brick of each with
   a trowel to line them, for 6 refractory bricks and 1 mortar a course.
2. Sneak plus sprint plus right-click the hearth for the build outline and the shopping list.
3. Lay the two courses above the hearth, leaving the shaft hollow, with refractory or trowel-lined brick in the middle
   of each side, and ring each with an iron hoop or band by hand. One iron rings the whole course. A course left
   bare, here, in the hearth or in the top, keeps the cupola from forming.
4. Place the Cupola Top on the top of the laid brick from the charging floor, on the cupola's top diagram, and raise it:
   the course with the [[Tunnel Door]]'s frame, four courses of common brick of one kind, 48 bricks and 8 mortar,
   and the door's gear. Its lowest brick course is bare as built: right-click a brick of it beside the door with a
   trowel to line it, for 6 refractory bricks and 1 mortar.
5. The nine courses, the three of the hearth, the two laid ones and the four of the top, each take an iron by a click,
   with a hammer in the off hand, and the cupola forms only when all nine have theirs. The lower seven take a hoop or a
   band. The upper two, the chimney, take a thin hoop or a small band, the lower one first. A thin hoop also costs brick
   of the top's kind and mortar from the inventory, 2 and 1 on the lower course and 7 and 1 on the upper. One furnace
   wears hoops or bands, not both.
6. A crowbar takes a course's iron off and gives back what was paid for it. The upper chimney course comes off before
   the lower one.

It is a smaller build than the blast furnace. The hearth stands as you turned it in your hand, and the layout turns with it. See
[Turning a machine in your hand](/current/iiex/guide/building/).

## The charge

A cupola pile counts metal units rather than items. One block of pile takes 3000 units of metal on
top of its fuel, and a whole pig is 75 units, a chunk 25 and a bit 5, so one block of pile is 40
pigs, 120 chunks or 600 bits against about half its height in fuel.

Charge a bed of coke through the charging door, then metal. The board at the door and the door's block info name the
box due: a coke box while the bed is under 4 items of coke, a metal box otherwise. The board names no box while the
metal on the bed is more than the bed can melt, and while a called fuel box stands over metal until it has come down
into the bed; the block info says to let the shaft run down, or that the coke has to come down first. No box is
refused. Coke standing above the lowest 3000 units of the column burns off at twelve times the bed's rate and melts
nothing, and the block info says the bed is too deep while it does.

A coke box tipped against the board over cold metal on a low bed, or metal kept in past what the bed can melt, can
burn the bed out under unmelted metal. The furnace then goes out and cannot be relit; the shaft is dug out from the top
with a shovel, a band a dig, and the bed is lost.

A cupola is slower than a blast furnace and the pacing is geometry rather than a constant: the
same carbon rate is stretched over a far denser pile. Two cupolas
roughly keep pace with one blast furnace, drifting with how hard each is blown.

## The first run

1. Put a canal start or a ladle under the iron tap's spout.
2. Charge a bed of coke, then metal as the board calls it.
3. Start the blower. The cupola asks for 259.4 L/s for each chargeable cell, 1038 L/s on its four, at 3.447 kPa, and
   runs cooler the less air it is given.
4. With the blower running, break the tap's plug out with the rabbling bar, then hold a lit torch to the open tap, with a plain or a sneak right click, for about three seconds; a firestarter does not light it.
5. Cast iron runs out of the tap, and the slag after the last of it.

## What goes wrong

**It says Firing and renders nothing.** Ore burden was charged into it. Burden in a cupola burns,
counts toward the fire and converts to nothing, and pins the furnace in the Firing state. Dig it out
and charge metal.

**The pile looks like fuel all the way up.** Pig and scrap draw as fuel in the shaft wall until
their own art lands. The block info is the accurate read.

**The iron is close to the tuyeres.** The hearth holds 8 960 u of iron and slag together, about
8 670 of it iron. With less than 640 u to spare the hearth and the charging board say so, and a pool that
reaches the tuyeres puts the cupola out. Tap before that.

**It goes out faster than expected.** A shaft burns until its carbon is gone and there is no fuel
clock. A pile that is mostly metal and thin on fuel runs a short campaign.
