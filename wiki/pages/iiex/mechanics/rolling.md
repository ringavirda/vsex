---
title: Rolling and the forming shop
covers: ["iiex:forming-*", "iiex:rollset-*", "iiex:shearblade-*", "iiex:die-*", "iiex:nailcutters", "iiex:stock-*", "iiex:caststock-*", "iiex:nailplate", "iiex:rivet", "iiex:millscale", "iiex:furnace-heatingcore-*", "iiex:furnace-heatinghearth-*", "iiex:storage-rack-*", "iiex:merchantbar", "iiex:merchantbarhalf", "iiex:platebar", "iiex:squarebar", "iiex:squarebarhalf", "iiex:smallsquare", "iiex:headingrod", "iiex:cast-shankladle", "iiex:shingleworkitem-*"]
order: 11
---

A bloom is just a lump of iron. In the rolling mill you make it long and thin, at the shear you cut it to length, and at the fastener machines you turn the pieces into nails, rivets and bolts. All of these machines run on your iron line shaft. Put a [hollow fire](/current/iiex/machines/hollowfire/) beside them to keep the iron hot.

For how to build and run the machines, see [the forming shop](/current/iiex/guide/formingshop/) and [the fastener benches](/current/iiex/guide/fastenerbenches/). For what drives them, see [[Shaft power and the flywheel]].

## Heat

Iron rolls best at 900 C or more. You can also roll it colder, but it gets harder the more it cools. At 20 C the mill needs ten times as much torque.

A piece cools all the time, in the rolls, on the deck and in your hands. Thin pieces cool faster than thick ones, but they also heat faster. Put the fire close to the mill, and heat a piece again before it gets cold.

Piles of bars are different, because the bars have to weld together. The mill refuses a pile under 900 C. If the pile cools below that in the rolls, it comes out as it went in.

You can cut iron on the shear at any heat, but a cold cut needs twice the force. A breast wheel can make it without a flywheel.

## Roll sets

You can't roll anything without a roll set. Each set makes something different from a bloom:

| Roll set | From a bloom | From a pile |
|---|---|---|
| grooved | square bar, then the small stock | welds a rod pile into an iron rod |
| flat | merchant bar | |
| wide flat | plate bar | welds a four-bar pile and rolls it into an iron plate |

The grooved set and the flat set have a groove for each step, so the piece always goes into the right one. The wide flat set has no grooves. You set the gap yourself with the screws, and the block info of the mill tells you which gap to set.

## Passes and load

A piece gets a little thinner with each pass. If the gap is much too small, the mill refuses the piece and the message tells you which gap to set. If the gap is wider than the piece, nothing would happen, so the mill refuses that as well.

The mill only takes torque while there's iron between the rolls. A normal pass on hot iron needs about 2.8 kN*m, which is more than half of what the breast wheel gives. Wide pieces, deep passes and cold iron need more. A [flywheel](/current/iiex/machines/flywheel/) on the line helps with a heavy pass. Look at the mill to see how much it's using.

If the mill needs more than the line can give, the piece gets stuck. The mill goes on by itself when the line picks up speed, but the piece cools while it waits and gets harder to roll. If it stays stuck, lift the top roll, take the piece out and heat it. A pass that didn't finish changes nothing.

## Cutting

If you roll a pile, you get a finished rod or plate. You cut everything else on the shear. A finished bar is cut into all its pieces with one stroke. A piece that you've rolled further gives one piece per stroke:

| Stock | The shear gives |
|---|---|
| merchant bar | 2 halves |
| square bar | 2 halves |
| square bar, rolled on | 4 small squares |
| small square | 2 small square halves |
| small square, rolled on | 4 heading rods |
| plate bar | 2 nail plates |
| two-bar pile, welded | 2 square bars |
| four-bar pile, welded | 4 square bars |

Once you've cut a piece off, finish cutting the rest. The mill doesn't take a piece that's partly cut.

## Nails, rivets and bolts

| Machine | Stock | It makes |
|---|---|---|
| nail machine | nail plate | 1 bundle of nails and strips |
| heading machine with the rivet die | heading rod | 4 rivets |
| heading machine with the bolt die | small square | 1 bundle of bolt blanks |
| bolt cutter | bolt blanks | 1 bundle of bolts and nuts |

The heading machine works by itself once you've loaded a piece. At the nail machine and the bolt cutter you have to hold right click for as long as they work. If the line stops, the machine stops halfway and goes on when the line turns again. The finished pieces drop into a bin on the machine. Take them out with an empty hand.

## What goes wrong

**The mill doesn't roll anything.** Fit a roll set. If the top roll is up, lower it.

**The mill refuses the piece.** The message names the set you need. If it says the piece is too wide, fit the wide flat set.

**The mill refuses the pile.** It's under 900 C. Heat it in the hollow fire.

**The piece gets stuck.** The iron is too cold or the line is too weak. Heat the piece, stop other machines on the line or add a flywheel.

**The bloom doesn't go in the forge.** A vanilla forge is too small for blooms, piles and bars. Use the hollow fire.

**The shear doesn't cut anything.** It has no blades, or it can't cut the piece at its current thickness. The message tells you which, and what it does take.
