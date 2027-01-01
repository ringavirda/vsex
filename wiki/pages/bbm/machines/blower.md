---
stages:
  blower:
    - Walls
    - Sole plates
    - Bearings
    - Drive shaft
    - Crank
    - Frames
    - Gear wheels
    - Guides
    - Connecting rods and crossheads
    - Deck
    - Pistons
    - Barrels
    - Valve covers
    - Air chest
numbers:
  - label: Air at full speed, 30 turns a minute
    value: BlowerAirAtFullSpeed
    unit: L/s
  - label: Most it raises the pressure in the pipe
    value: BlowerCeilingKPa
    unit: kPa
  - label: Torque the shaft gives at that pressure
    value: BlowerTorqueAtCeilingNm
    unit: N*m
  - label: The blast furnace, full heat on charcoal
    value: BfBlastNeedCharcoal
    unit: L/s
  - label: The blast furnace, full heat on coke
    value: BfBlastNeedCoke
    unit: L/s
---

Your furnaces need air for as long as they burn, and with the Bagge Blowing Machine your line shaft can give it to them. The machine has three air cylinders over one crank in a brick bed. An iron shaft turns the crank through a pinion and a great toothed wheel, and the cylinders blow the air into the pipe to your furnace. You don't need any fuel for it, and you don't have to stand by and work it, because it blows for as long as its shaft turns.

:::before
- The mods Iron Industry Expanded and Expanded Library, because this machine is built with their benches and parts.
- The [drawing table](/current/iiex/stations/designtable/) and the [vice bench](/current/iiex/stations/workbench/). At the table you'll find the machine's [diagrams](/current/bbm/parts/diagram/) under the trade :msg[diagramtrade-blowing], and you cut its [patterns](/current/bbm/parts/pattern/) from them at the bench.
- Sand casting with [long](/current/iiex/stations/longflask/), [floor and pit flasks](/current/iiex/stations/floorflask/), and a [core box](/current/bbm/parts/core/) for the barrel.
- A [lathe](/current/iiex/machines/lathe/), a [shaper](/current/iiex/machines/shaper/) and a [drill press](/current/iiex/machines/drillingpress/), because some of the parts have to be cut before you can fit them. You bore the barrel by hand at the vice bench.
- Burned bricks and mortar for the bed and the walls.
- A trowel, a wrench and a hammer for the stages.
- An iron shaft that turns, and pipe to the furnace.

It's a big machine, so choose a place for it before you start. When it's finished, it's six blocks long, three wide and five high. You need to bring the shaft in low at one end, where a small brick pier juts out at one side, and the pipe to the top of the other end, where the air comes out. If that doesn't suit the place you have, you can mirror the machine before you place it, and the two ends change over.
:::

:::build
The whole machine stands on a brick bed, so that's the first thing you need. Draw the machine's [frame diagram](/current/bbm/parts/diagram/) and craft the bed from it at the [vice bench](/current/iiex/stations/workbench/) with 6 burned bricks and 2 mortar. You get to keep the diagram. The bricks you use here decide the colour of the whole machine, because the walls take the same kind, so make sure you have enough of them.

Place the bed on level ground where there's room for the whole machine. While you hold it, you see the machine as it will stand, and right click turns it. If the brick pier for the shaft still isn't on the side you need, sprint and right click mirrors the machine, so the shaft and the pipe swap ends. When it stands the way you want, sneak and right click to place it. After that you can build it up on the spot, one stage at a time.

::pic{name=blower-game-01.webp alt="The whole machine shown see-through where the bed is about to be placed"}

You can join the line shaft as soon as the machine's own drive shaft is in, but don't expect any air yet, because the machine only blows once you've built the last stage.

::pic{name=blower-game-02.webp alt="The machine half built: bed, crank, frames and gear wheels"}

::pic{name=blower-game-03.webp alt="The deck and the three pistons on, before the barrels"}
:::

:::run
1. **Join the shaft.** To drive the machine, run an iron shaft into the end face of the brick pier, at ground level.

   ::pic{name=blower-game-04.webp alt="An iron shaft coupled to the end of the brick pier"}
2. **Join the pipe.** The air comes out at the other end of the machine. Look for the top end block that stands over the middle of the bed, and join the pipe to its end face.

   ::pic{name=blower-game-05.webp alt="The pipe joined to the end face of the top end block"}
3. **Lead the air.** Run the pipe to every air port of the furnace. If an end of it leads nowhere, cap it, or the air escapes there.

   ::pic{name=blower-game-06.webp alt="The machine blows a lit blast furnace, its pipe led to both air ports"}
4. **Set the speed.** How much air you get depends on how fast the shaft turns. At half the speed you get half the air, and if you turn the shaft faster than full speed, you get more. To see where you are, look at the machine: it shows the air it blows, its share of full speed and the pressure in its pipe. If you see **Idle: no axle turning** there, the shaft isn't turning, or it isn't joined to the end of the brick pier. **Blocked: nothing takes the air from the pipe** means the pipe is at the machine's highest pressure and nothing uses the air, so open the valve to the furnace, or check that the pipe reaches its air ports. For a furnace on charcoal, aim for about :value[BlowerSpeedForCharcoal]{as=percent} of full speed, which brings it to full heat. On coke you can't get quite that far, because the machine's highest pressure, :value[BlowerCeilingKPa] kPa, holds the furnace to about :value[BlowerAirOnCoke] L/s of the :value[BfBlastNeedCoke] L/s it needs for full heat.
5. **Mind the load.** The higher the pressure in the pipe, the harder the machine is to turn, so make sure your line can give that much. If the furnace stays short of air, turn the shaft faster and look for a leak. On coke, check the pressure in the pipe first: once it's at the machine's highest, turning faster adds nothing.

   ::pic{name=blower-game-07.webp alt="The pipe at the machine, its pressure in the block info"}

   ::pic{name=blower-game-08.webp alt="The shaft at the machine, its torque in the block info"}
6. **Stop.** To stop the machine, stop the shaft or uncouple it. Think of the furnace before you do, because if it's still lit, it's left without air and cools.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal are standing where the machine would go. Step aside and try again.
- :msg[exlib:pipe-info-leaking] An end of the pipe is open and the air escapes there. Join it to something or cap it.
- :msg[exlib:pipe-info-empty] No air reaches this pipe. Look for a gap between it and the machine. If there's none, check that you've built the last stage and that the shaft turns.
:::
