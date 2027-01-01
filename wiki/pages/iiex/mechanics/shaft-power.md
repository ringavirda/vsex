---
title: Shaft power and the flywheel
covers: ["iiex:mpenergy-*", "iiex:pulley-*", "iiex:belt", "iiex:spurgear", "iiex:bevelgear", "iiex:gear-*", "iiex:largegear-*", "iiex:cast-flywheel-*"]
order: 10
---

A line of iron shafts carries the power of your breast wheel to the heavy machines. It has nothing to do with wooden axles and works in real units. The wheel gives torque, which is turning force, and every machine and every block of shaft takes some of it. If there's torque left over, the line speeds up. If there isn't enough, it slows down. Heavy things on the line take time to start and to stop. That's what a flywheel is for.

For how to build the line and turn it round a corner, see [the power line](/current/iiex/guide/powerline/), and for how to drive a second line from it, see [belts and gears](/current/iiex/guide/belts/).

## What turns the line

Only the [breast wheel](/current/iiex/machines/breastwheel/) can drive an iron line. A windmill or a wooden water wheel can't, because the wooden axle drive only works one way, from the iron shaft to the wooden axle.

With rapid water and the sluice fully open, the wheel gives at most 4.9 kN*m. It gives all of that up to 21 rpm. If the line turns faster, the torque drops: 3.3 kN*m at 32 rpm, and nothing at 43 rpm. So a line with little to do runs fast and a line with a lot to do runs slowly. If the machines together need more than 4.9 kN*m, the line slows down until it stops.

The line itself takes some of the torque for as long as it turns:

| On the line | Torque it takes |
|---|---|
| each block of shaft | 32.5 N*m |
| the disengaging coupling | 32.5 N*m on each side |
| the flywheel | 749 N*m |

Forty blocks of shaft take 1.3 kN*m, about a quarter of what the wheel gives. So keep the line short.

## The flywheel

A heavy pass of the rolling mill, like a pile of bars that you roll into plate, needs more than the wheel gives, but only for a few seconds. The [flywheel](/current/iiex/machines/flywheel/) makes up the difference. It's a heavy iron wheel. It speeds up while the machines rest, and gives that energy back when one of them starts to work.

| Speed of the line | Energy in the flywheel |
|---|---|
| 21 rpm | 26 kJ |
| 32 rpm | 58 kJ |
| 43 rpm | 103 kJ |

Look at the wheel to see its speed, how much energy it holds and how much it loses in its bearings. Let it come up to speed before a pass.

The flywheel doesn't make power. If your machines need more on average than the breast wheel gives, a flywheel only delays the moment when the line stops. A second one just makes the line slower to start.

The flywheel can take up to 177 rpm. Above that it builds up strain, as a shaft does with too much load, and at full strain it bursts into iron bits. A breast wheel on the same line never turns it that fast. A line that's geared up twice can.

## Shafts and their load

Look at a shaft to see how much torque it carries, how much it's rated for and how much strain it has. As long as the torque is under the rating, nothing happens. Over the rating, the shaft builds up strain. The further over it is, the faster that goes. At twice its rating, a part breaks in one game hour.

Strain never goes away. A shaft at 60% stays at 60% until you replace it. If you take a shaft or a gear off, it keeps its strain, and you can see it in the item's tooltip. It only stacks with parts that have the same strain. A wall box keeps the strain of its shaft. When two line gears have worked together, each keeps the strain they built up.

| Part | Rating | At 100% strain |
|---|---|---|
| shaft | 17 kN*m | breaks and splits the line |
| bevel gear on a branch | 4.1 kN*m | loses its teeth, and the branch stops |
| pair of L16 line gears | 13.1 kN*m | loses its teeth |
| L21 with L11 | 8.7 kN*m, at the shaft of the L11 | loses its teeth |

A broken shaft stays where it is and says Sheared. Break it out and put in a new one. You get cast iron bits instead of the shaft, and you get back any pulley or gear that was on it. If the shaft in a cast wall box breaks, you don't get the box back. You get its wall block, its casting, a plain bearing and the bits.

The bevel gear is the weakest part of a line, because the wheel alone can give more than it's rated for. Keep the rolling mill on the straight line and put light machines on the branch.

## Supports

A shaft needs something to rest on. If there's a solid block beside, under or over it, the shaft builds its own support there. That doesn't work on a side of the block where a shaft, pipe or port goes through. The plain sides of a wall box or a passthrough are fine.

You can have at most four shafts hanging free between two supports, and at most two past the last one. A flywheel, a wall box, a coupling, a bevel gear or a machine at the end of a shaft also counts as a support. The shaft inside a pulley doesn't get a support of its own.

If you take away the last thing that holds up a stretch of shaft, that stretch falls and drops as items.

## Corners, belts and gears

| Joint | Speeds | What limits it |
|---|---|---|
| bevel gears | the same on both lines | 4.1 kN*m on the branch |
| belt | the same, half or double | slips past its grip |
| two L16 line gears | the same, the second line turned the other way | 13.1 kN*m |
| L21 with L11 | nearly double or half, the second line turned the other way | 8.7 kN*m |

A pair of line gears loses 2% of the torque that goes through it. Bevel gears lose nothing.

A belt joins two parallel lines. The pulleys have to face each other, at most 8 blocks apart from shaft to shaft. How much the belt can carry depends on the two pulleys. This is called its grip:

| Driving pulley | Driven pulley | Speed of the second line | Grip on the driving shaft | Torque the second line gets |
|---|---|---|---|---|
| size 1 | size 1 | the same | 390 N*m | 390 N*m |
| size 1 | size 2 | half | 390 N*m | 780 N*m |
| size 2 | size 1 | double | 780 N*m | 390 N*m |
| size 2 | size 2 | the same | 1,300 N*m | 1,300 N*m |

If you load a belt past its grip, it slips. It then only carries 80% of its grip, the second line slows down, and you see smoke at the pulley. A belt only wears while it slips. If it slips all the time, it wears out in about a day and snaps, and then it's gone. Look at the pulley to see the load, the grip and the wear. Belts are good for benches and machine tools. The shear makes a belt slip on most cuts. So join the shear, the rolling mill and the belly helve with shafts or gears.

If you take a belt off, it keeps its wear. It also comes off, as an item, if you put a block in its way or remove either pulley.

## Stopping a part of the line

A disengaging coupling lets you disconnect part of the line. Right click it with an empty hand to disconnect, and again to connect. If you put it between the wheel and the flywheel, you can stop the machines while the wheel keeps turning. The line doesn't stop at once. It slows down as the machines and the bearings use up what the flywheel holds.

When it's connected, the coupling only drives one way. If the line behind it turns faster than the wheel, the coupling lets it run ahead. If you have two wheels on one line, give each of them its own coupling.

## What goes wrong

**A machine doesn't work.** Its shaft isn't turning, or it's too slow. Check the wheel first, then the coupling. Then follow the shafts and look for one that says Sheared.

**The line doesn't start.** There's too much on it for the wheel. Open the sluice, stop some machines or disconnect part of the line with a coupling. A second flywheel doesn't help.

**The whole line stands still and its shafts say Jammed.** Your shafts, belts or gears form a ring that can't turn, because its two sides would have to turn at different speeds or in different directions. Take one piece out of the ring, and the rest turns again.

**A shaft or gear keeps breaking.** Its load is over its rating. Look at the parts beside it to see how much torque they carry. Move the heavy machine closer to the wheel, or off the branch.

**The belt slips.** Fit size 2 pulleys on both shafts, or take a machine off the second line.

**You can't put a gear on.** The shaft needs a support, right there or on the block beside it. At a corner, first put on the gear of the shaft that runs through. The new shaft also has to reach the corner from its side before you put on its gear.
