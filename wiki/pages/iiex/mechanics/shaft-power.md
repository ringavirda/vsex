---
title: Shaft power and the flywheel
covers: ["iiex:mpenergy-*", "iiex:pulley-*", "iiex:belt", "iiex:spurgear", "iiex:bevelgear", "iiex:gear-*", "iiex:largegear-*", "iiex:cast-flywheel-*"]
order: 10
---

A line of iron shafts carries the power of a breast wheel to the heavy machines. It is a network of its own,
separate from wooden axles, and it works in real units: the wheel gives a torque, every machine and every length of
shaft takes some of it, and the line speeds up or slows down by what is left. Heavy things on the line take time to
start and time to stop, and that is what a flywheel is for.

How to build the line is in [the power line](/current/iiex/guide/powerline/) and how to turn and split it is in
[belts and gears](/current/iiex/guide/belts/).

## What turns the line

The [breast wheel](/current/iiex/machines/breastwheel/) is the only thing that drives an iron line. A windmill or a
wooden water wheel cannot: the axle drive works one way, from the iron shaft to a wooden axle.

With rapid water and the sluice full open, the wheel gives at most 4.9 kN*m. It gives all of that up to 21 rpm. Above
that the torque falls as the speed rises, to 3.3 kN*m at 32 rpm and nothing at 43 rpm. So a line with
little to do runs fast and a loaded one runs slow. When the machines ask for more than 4.9 kN*m together, the line loses
speed until it stops.

The line itself takes some of the torque all the time it turns:

| On the line | Torque it takes |
|---|---|
| each block of shaft | 32.5 N*m |
| the disengaging coupling | 32.5 N*m on each side |
| the flywheel | 749 N*m |

Forty blocks of shaft take 1.3 kN*m, about a quarter of what the wheel gives. Keep the line short.

## The flywheel

A pass of the rolling mill asks for more than the wheel gives, for a few seconds. The
[flywheel](/current/iiex/machines/flywheel/) covers the difference. It is a heavy iron wheel that gains speed while
the machines rest and gives the energy back when one of them bites.

| Speed of the line | Energy in the flywheel |
|---|---|
| 21 rpm | 26 kJ |
| 32 rpm | 58 kJ |
| 43 rpm | 103 kJ |

Look at the wheel to read its speed, the energy it holds and what its bearings lose. Let it come up to speed before a
pass. It makes no power: if the machines on average ask for more than the wheel gives, a flywheel only puts off the
stop, and a second one makes the line slower to start.

The rim holds up to 177 rpm. Past that it gathers strain as an overloaded shaft does, and at full strain it bursts into
iron bits. A breast wheel on the same line never reaches that speed; a flywheel on a line geared up twice can.

## Shafts and their load

Look at a shaft to see the torque it carries, its rating and its strain. Under the rating nothing happens. Over
it the strain grows, faster the further over it is: a part at twice its rating breaks in one in-game hour.
Strain never goes down, so a shaft at 60% stays at 60% until you replace it. A shaft or gear taken off or broken out
keeps its strain: it says so in the hand, has it again when you fit it, and stacks only with parts strained as much. A
wall box keeps the strain of its shaft. Two line gears that ran meshed each take the strain their mesh gathered.

A shaft that has broken gives back its metal as cast-iron bits and no shaft. A cast wall box with a broken shaft gives
back no box: you get its wall block, its casting, a plain bearing and the bits.

| Part | Rating | At 100% strain |
|---|---|---|
| shaft | 17 kN*m | breaks and splits the line |
| bevel gear on a branch | 4.1 kN*m | loses its teeth, and the branch stops |
| pair of L16 line gears | 13.1 kN*m | loses its teeth |
| L21 with L11 | 8.7 kN*m, at the shaft of the L11 | loses its teeth |

A broken shaft stays in place and reads Sheared. Break it out and set a new one: it gives back cast-iron bits in place
of a shaft, and any pulley or gear on it comes back. The bevel gear is the weak place of
a line, since the wheel alone can give more than a branch is rated for. Keep the rolling mill on the straight line and
put light machines on the branch.

## Supports

A shaft with a solid block beside, under or over it draws its own support there, unless a shaft, pipe or port passes
through that face of the block; the plain faces of a wall box or passthrough serve. At most four shafts hang free between
two supports and at most two past the last one. A flywheel, a wall box, a coupling, a bevel gear or a machine
at the end of a shaft carries it as well. The shaft inside a pulley has no support of its own.

When you take away the last thing that holds a stretch, the part without support falls and drops as items.

## Corners, belts and gears

| Joint | Speeds | What limits it |
|---|---|---|
| bevel gears | the same on both lines | 4.1 kN*m on the branch |
| belt | the same, half or double | slips past its grip |
| two L16 line gears | the same, the second line turned the other way | 13.1 kN*m |
| L21 with L11 | nearly double or half, the second line turned the other way | 8.7 kN*m |

A pair of line gears loses 2% of the torque that goes through it. Bevel gears lose none.

A belt joins two parallel lines whose pulleys face each other, at most 8 blocks apart from shaft to shaft. What it
carries depends on the two pulleys:

| Driving pulley | Driven pulley | Speed of the second line | Grip on the driving shaft | Torque the second line gets |
|---|---|---|---|---|
| size 1 | size 1 | the same | 390 N*m | 390 N*m |
| size 1 | size 2 | half | 390 N*m | 780 N*m |
| size 2 | size 1 | double | 780 N*m | 390 N*m |
| size 2 | size 2 | the same | 1,300 N*m | 1,300 N*m |

Past its grip a belt slips. It then carries 80% of the grip, the second line slows down, and smoke comes off the pulley.
Slipping wears the belt, and holding does not. A belt that slips without a break is worn out within a day or so and
snaps, and a snapped belt is gone. Look at the pulley to see the load, the grip and the wear. A belt suits benches,
machine tools and the shear. The rolling mill and the belly helve need shafts or gears.

A belt taken off keeps its wear. It also comes off, as an item, when a block is put in its way or when either pulley
goes.

## Stopping a part of the line

A disengaging coupling parts the line with a right-click of an empty hand and joins it with another. Set
between the wheel and the flywheel, it stops the machines and leaves the wheel turning. The line does not stop at
once: it runs down as the machines and the bearings use up what the flywheel holds.

Joined, the coupling drives one way. If the line behind it runs faster than the wheel, it lets the line run ahead. Two
wheels on one line each need a coupling of their own.

## What goes wrong

**A machine will not work.** Its shaft stands still or is too slow. Look at the wheel first, then at the coupling, then
along the shafts for one that is sheared.

**The line will not start.** The wheel cannot turn everything that hangs on it. Open the sluice, stop machines or part
the line with a coupling. A second flywheel does not help.

**The whole line stands and its shafts read Jammed.** Shafts, belts or gears close a ring that cannot turn, because
two ways round it ask for different speeds or senses. Take one piece out of the ring and the rest turns again.

**A shaft or gear breaks again and again.** The load on it is over its rating. Look at the parts beside it for the
torque they carry, and move the heavy machine nearer the wheel or off the branch.

**The belt slips.** Fit size 2 pulleys on both shafts, or take a machine off the second line.

**A gear will not go on.** The shaft needs a support, there or on the block beside it. On a corner, the gear of the
through shaft goes on first, and the new shaft must already reach in from its side.
