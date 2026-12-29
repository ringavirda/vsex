---
title: Steam engines and sub-machines
covers: ["iiex:enginewatt-*", "iiex:enginempgenerator-*", "iiex:enginefluidpump-*"]
order: 9
---

An engine draws steam from a pipe network and drives exactly one sub-machine. One engine, one
sub-machine: a setup that wants both pumped water and turning axles needs two engines, and two
boilers to feed them.

## The Watt Beam Engine

A low-pressure beam engine, raised through right-click construction the same way a boiler is. The
whole build is 4 metal plates, 24 rods, 12 nails and strips and 36 fire bricks.

| Quantity | Value |
|---|---|
| runs at | 2.0 atm inlet steam and above |
| wears and breaks above | 4.0 atm |
| seconds over its band before it breaks | 60 |
| steam drawn while running | 30 L/s |
| power delivered | 0.3 |
| condensate out of its drain | 1 L/s |

The engine's inlet is always at the back, because the machine always faces one way. Its drain
dribbles hot condensate that can be piped back toward the boiler or left to spill.

Pushed past its band for too long, the cylinder bursts and the piston is damaged. Right-click it
with a wrench in hand to see the repair bill, then again with those materials in the hotbar to mend
it.

## Power

Power is a bare number, not watts or newton-metres. What it means is what it can carry, and the two
sub-machines convert it differently.

The **Engine Crank** turns vanilla axles. Its budget is

    budget = power * 0.875 * rated speed

with a rated speed of 1.0, so a Watt Beam Engine at full power holds the network at rated speed against a
load of up to 0.26. Heavier loads drag the speed down as budget divided by load; past double the
rated load, about 0.53, the engine overstresses and stops. For scale, a vanilla helve hammer's
resistance is about 0.175 and a waterwheel produces far more than any engine here. A steam engine is
deliberately worse than a waterwheel; what it buys is placement and power on demand.

The **Feed Pump** moves water from its intake line to its output line at 50 L/s per unit of power,
which is 15 L/s on a Watt Beam Engine, and pressurises the output to 0.75 of the engine's inlet steam
pressure. That is enough to lift water into a boiler, which is what closes the water loop.

## Fitting a sub-machine

Place the engine first and raise it through its stages, then set the sub-machine in the cell
directly beneath the beam's pumping rod. It snaps itself to the correct facing.

## Step by step

1. Raise a Watt Beam Engine near the boiler, with its back toward the steam run.
2. Pipe the boiler's steam outlet to the engine's inlet through a Piping (Pressure Valve) gated
   between 2 and 3 atm, since a Cornish Boiler chokes at 5 atm and the engine breaks at 4.
3. Give the pressure valve's output somewhere to go, or accept that it vents.
4. Set the sub-machine in the drive cell under the beam.
5. For a Feed Pump, pipe a Fluid Intake into its intake side and its output into the boiler. The
   water loop then feeds itself for as long as the coal lasts.
6. For an Engine Crank, run axles off it to whatever is being driven.

## What goes wrong

**The engine does not start.** Inlet pressure is below 2 atm. Build pressure before starting rather
than during.

**The engine broke with a valve fitted.** The gate was above 4 atm, or the valve was flipped and was
never holding anything back. The copper-trimmed ring is the input side.

**One engine will not run a pump and a generator.** It cannot. Fit one sub-machine; build a second
engine for the second job.

**The network stalls under load.** The load is past double the engine's rated figure. Shed machines
or add drive.

**The engine's input face cannot be found.** It is always the back face. The machine has one facing
and the inlet does not move.

## Planned

This section is planned and not yet in the game; until it lands, the rules above apply.

### Ports

Each port on the Watt will be a cast small nozzle, 76 mm, with a bolted flange, in place of the square steam box drawn
today. The steam inlet stays on the beam column's lower cell; the condensate leaves at the bottom edge of the engine's
side face, where a small pipe lying on the floor of the next cell meets it; the player leaves the pit's west wall open
for the nozzle. Inside the pit the condensate runs along the floor in two round cast elbows into the hot well. The pipe
routing of the shipped text is unchanged: steam in, condensate out.

The horizontal engine's ports are round too. Its steam inlet is a cast small nozzle on the north face of the cell
above the column's foot, which feeds a stop valve over the cylinder worked by a hand lever. Its exhaust is a cast
main riser out of the top of the same cell, so the exhaust can be piped to a condenser or vented.

### Iron in place of masonry

The Watt carries no masonry. Its cast bedplate is the engine's sole, at grade, bolted down to the floor the player lays.
The cylinder stands over the condenser on two cast beams, carried on cast legs down to the bedplate and, at one corner,
to a small sole of its own. Cast sole plates go only under the gallows sills and the air pump, and the condenser and the
hot well stand on cast rings and skirts on the bedplate. The pit round the bedplate, its floor and its walls are the
player's to build. The frame block pays no brick. The engine's feed pump and its blower cylinder carry no masonry
either: the pump's barrel rests on a cast bed ring at grade, and the blower stands on cast sole plates and a bed ring,
each over a well the player lines.

A cylinder is bored at the boring machine alone, with no bench route, so the first Watt waits for that machine, and the
feed pump and the steam hammer wait with it.

### The Watt's condenser set

The steam condenser of the shipped game, a single block, retires. The Watt carries its own condenser in the pit: a
cast vessel under the cylinder, joined to the air pump's barrel, with the eduction pipe, the injection cock and the
blow valve on its east side, and a cast hot well beside it.

The injection cock is the control. Its handle and divided plate sit on the bottom cover, and right-clicking the
handle with an empty hand opens the cock, sneak right-clicking shuts it. It has five marks, 0 (shut) to 4. A shut
cock gives no power and no condensate; notches 1 to 4 scale both by the notch over 4. The blow valve is drawn on the
condenser's east side and has no control of its own.

::shape{file="engines/watt/wiki/machine-pipe-megablock-engine-watt-with-pump.json" views="iso" anim="combo" title="The Watt engine with its condenser set in the pit and the pump under the beam (in progress)"}

### Sub-machines under the beam

The pump and the blowing engine will stand a quarter turn round from today's, as the sun-and-planet gear already
does, so the pump's delivery and the blowing engine's blast main point the way the beam points, away from the engine,
and their frames stand across the beam. Each connects its pipe on the same face as today.

::shape{file="engines/watt/wiki/machine-pipe-megablock-engine-watt-with-blower.json" views="iso" anim="combo" title="The blowing engine under the Watt's beam (in progress)"}

::shape{file="engines/watt/wiki/machine-pipe-megablock-engine-watt-with-planetary.json" views="iso" anim="combo" title="The sun-and-planet gear under the Watt's beam, turning the axle (in progress)"}

### Engines on one line

Two horizontal engines on one line couple through at least one shaft placed between them: each coupling box meets the
shaft, never the other engine's box, pedestal or governor drive. Placement refuses an engine beside another engine's
drive face, where their coupling boxes and crank parts would interlock.

### Counter dial and lid

Every engine will carry a stroke counter, read on its own block, since a pipe shows only words for its flow. The
Watt's counter also serves its feed pump and its blowing engine, which carry none of their own. On the
Watt it is a locked oak box screwed to the top of the beam, rocking with it. Its lid opens on a right-click and
shuts again, for anyone the land claim lets use blocks there, whether the engine runs or stands. Open, the lid
leaves its opening clear to reach and read; shut, it covers the dials.

Under the lid a brass plate carries eight dials, each with a needle. The counter counts each half stroke of the
piston. The first needle ticks 18 degrees a half stroke and goes round once in ten strokes; each next needle turns a
tenth as fast, so how far the high needles stand shows how long the engine has run. While the lid is open the
engine's block info gives the count, the strokes a minute and the steam the strokes take, in L/s. Shut, it gives
none. For the Watt that is its full stroke, 258.8 L. The horizontal engine's counter has four dials under a locked
lid on its west girder and reads the same.

### Barometer gauge

The vacuum in the condenser reads on a barometer gauge: a glass tube standing in a small iron bason of mercury, its
top piped to the condenser through a brass cock, with a board and brass scale behind it marked in inches of mercury.
The column stands at 30 inches for a perfect vacuum; a working engine reads about 28. Shut, the cock freezes the
column at its last reading, so it holds while the engine runs and sinks only after the engine stops; opened, the
column follows the vacuum again. The cock starts open on a new engine.

The gauge stands on a cast stand in the pit's north-west corner. It is an optional fitting, hidden until fitted with its
glass, mercury and pipe. The mercury comes from the retort furnace, so the engine itself never waits on it. Until the
condenser has a full vacuum model, the column follows the injection cock's notch: at notch 4 it reads 28 inches.

### The jet condenser

The jet condenser is the steam condenser of the engines that have no condenser of their own, the horizontal engine
first. It is a 3x3x3 vessel that mixes the exhaust with cold injection water and pulls a vacuum, worth about a
fifth to a quarter more work from the same steam. The horizontal engine runs without it at its base efficiency.

It uses cold water at 25 to 30 times the steam's mass and dumps it warm, the largest water use in the mod, and the
warm hot well it collects in feeds a boiler only through a pump. One condenser is rated for about one boiler's
steam, about two Watt engines.

It has four ports. Steam in, injection water in and warm water out take the cast main. The fourth, a cast small
nozzle, brings live steam to the air pump. That pump works from its own steam head on a cast great lever, started
and stopped with a handwheel on a stop valve. Both mains bend down onto a flat cast cover bolted to the vessel. The
vessel and the hot well stand on one cast-iron bedplate, and the hot well is a single casting. The barometer gauge
stands on the north flat beside the injection cock, its column 0.76 m at a perfect vacuum.

::shape{file="condensers/jet-condenser/machine-pipe-megablock-condenser-sketch-proposed.json" views="iso" anim="cycle" title="The jet condenser with its air pump set and hot well"}

### The feed-pump module

An engine can take a small plunger pump that feeds its own boiler while it runs, at about 1 % of the engine's power.
It takes no sub-machine slot, so one engine does its work and feeds its boiler too; a dedicated pump stays the
other way to feed. Its parts are drawn only when the module is fitted.

On the Watt the pump hangs from the beam beside the air-pump rod and draws from the engine's own hot well or from a
cistern pipe. The water goes round: boiler, cylinder, condenser, hot well, boiler, with make-up water covering the
losses. The horizontal engine has no hot well, so its module draws from a cistern pipe through a suction port on the
top face of the second cell, and delivers through a port on the top face of the third.

::shape{file="engine/horizontal-proposed.json" views="iso" anim="cycle" title="The horizontal engine with its feed-pump module and stroke counter"}

### McNaughting

A built Watt can be refitted as a compound. A high-pressure cylinder is fitted under the beam between the gudgeon and
the connecting rod; it takes the boiler's steam and exhausts into the original cylinder, which works on as the
low-pressure one. The refit also replaces the oak gallows, spring beams and beam with cast-iron columns, entablature,
spring beams and beam, so the refitted frame keeps no timber. It comes in construction stages on the standing engine and
keeps its state, and the plain Watt keeps its oak frame and its own band.

The refitted engine takes steam at the Cornish boiler's pressure, 4 atm on normal plate. It engages at 2 atm and
breaks above 6 atm, gives 0.6 power on 30 L/s of steam, twice the plain engine's power on the same steam, and keeps
the sun-and-planet gearing at 35 rpm. The 0.6 is an estimate and may move.

The Cornish engine then becomes the deep-well engine. It works a pump at the bottom of a bored well through pump
rods, the only engine that reaches water deeper than a surface pump can lift, and it arrives with the aquifers.
