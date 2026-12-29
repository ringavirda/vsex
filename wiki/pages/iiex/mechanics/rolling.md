---
title: Rolling and the forming shop
covers: ["iiex:forming-*", "iiex:rollset-*", "iiex:shearblade-*", "iiex:die-*", "iiex:nailcutters", "iiex:stock-*", "iiex:caststock-*", "iiex:nailplate", "iiex:rivet", "iiex:millscale", "iiex:furnace-heatingcore-*", "iiex:furnace-heatinghearth-*", "iiex:storage-rack-*", "iiex:merchantbar", "iiex:merchantbarhalf", "iiex:platebar", "iiex:squarebar", "iiex:squarebarhalf", "iiex:smallsquare", "iiex:headingrod", "iiex:cast-shankladle", "iiex:shingleworkitem-*"]
order: 11
---

A bloom from the belly helve is a lump. The rolling mill makes it long and thin, the shear cuts it to length, and the
fastener machines make nails, rivets and bolts of the pieces. All of them turn on the iron line, and beside them stands a
[hollow fire](/current/iiex/machines/hollowfire/) to keep the iron hot.

How to build the shop and run each machine is in [the forming shop](/current/iiex/guide/formingshop/) and
[the fastener benches](/current/iiex/guide/fastenerbenches/). What drives them is in [[Shaft power and the flywheel]].

## Heat

Iron rolls best at 900 C or more. The mill also takes it colder, but cold iron is harder: at 20 C it asks ten times the
torque, and in between the load climbs as the piece cools.

A piece cools all the time, in the rolls, on the deck and in your hands. Thin pieces cool faster than thick ones, and
they heat faster too. Put the fire close to the mill and heat a piece again before it is cold.

A pile of bars is different. It has to weld, and under 900 C the mill refuses it. One that cools below that in the
rolls comes out as it went in, unwelded.

The shear cuts iron at any heat. A cold cut takes twice the force.

## Roll sets

The mill rolls nothing without a roll set, and each set makes its own goods from a bloom:

| Roll set | From a bloom | From a pile |
|---|---|---|
| grooved | square bar, then the small stock | welds a rod pile into an iron rod |
| flat | merchant bar | |
| wide flat | plate bar | welds a four-bar pile and rolls it into an iron plate |

The grooved and the flat set have a groove for each step, so the piece always takes the next one. The wide flat set has none.
You set its gap yourself with the screws, and the block info of the mill gives the gap to set.

## Passes and load

A piece gets thinner step by step. The rolls take hold only of a small bite, so a gap that is much too small is refused,
and the message names the gap to set. A gap wider than the piece does nothing and is refused as well.

The mill takes torque only while iron is between the rolls. A common pass on hot iron asks for about 2.8 kN*m, more than half
of what the breast wheel gives. Wide pieces, deep passes and cold iron ask for more. A
[flywheel](/current/iiex/machines/flywheel/) on the line covers a heavy pass; look at the mill to read what the stand draws.

If the load is more than the line gives, the piece jams. The mill goes on by itself when the line gains speed, but the
piece cools while it waits and gets harder. When it does not come free, lift the top roll, take the piece back and heat
it. A pass that did not finish changes nothing.

## Cutting

From a pile the mill makes a finished rod or plate. Everything else is cut on the shear. A finished bar gives all its pieces
at one stroke, a rolled work item one piece to a stroke:

| Stock | The shear gives |
|---|---|
| merchant bar | 2 halves |
| square bar | 2 halves |
| square bar, rolled on | 4 small squares |
| small square | 2 shaft keys |
| small square, rolled on | 4 heading rods |
| plate bar | 2 nail plates |
| two-bar pile, welded | 2 square bars |
| four-bar pile, welded | 4 square bars |

Finish a piece once you have cut from it: the mill does not take a piece with a part cut off.

## Nails, rivets and bolts

| Machine | Stock | It makes |
|---|---|---|
| nail machine | nail plate | 1 bundle of nails and strips |
| heading machine with the rivet die | heading rod | 4 rivets |
| heading machine with the bolt die | small square | 1 bundle of bolt blanks |
| bolt cutter | bolt blanks | 1 bundle of bolts and nuts |

A machine works while you hold right-click on it. If the line stops, the piece waits in the press. The goods drop into a bin on
the machine; take them out with an empty hand.

## What goes wrong

**The mill rolls nothing.** Fit a roll set, and lower the top roll if it is raised.

**The rolls will not take the piece.** The message names the set it needs. If it says the piece is too wide, fit the wide
flat set.

**The pile is refused.** It is under 900 C. Heat it in the hollow fire.

**The piece jams.** The iron is too cold or the line too weak. Heat it, stop other machines on the line or add a flywheel.

**The forge does not take the bloom.** A vanilla forge is too small for blooms, piles and bars. The hollow fire heats them.

**The shear cuts nothing.** It has no blades, or it makes nothing of that piece at its thickness. The message says which
and names what it takes.
