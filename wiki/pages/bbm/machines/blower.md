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

Three air cylinders stand over one crank in a brick bed. An iron shaft turns it through a pinion and a great toothed wheel, and it blows a blast main. It needs no fuel and no hand on it: while its shaft turns, it blows.

:::before
- The mods Iron Industry Expanded and Expanded Library.
- The [drawing table](/current/iiex/stations/designtable/) and the [vice bench](/current/iiex/stations/workbench/). Its [diagrams](/current/bbm/parts/diagram/) are under the trade :msg[diagramtrade-blowing], and its [patterns](/current/bbm/parts/pattern/) are cut from them.
- Sand casting with [long](/current/iiex/stations/longflask/), [floor and pit flasks](/current/iiex/stations/floorflask/), and a [core box](/current/bbm/parts/core/) for the barrel.
- A [lathe](/current/iiex/machines/lathe/), a [shaper](/current/iiex/machines/shaper/) and a [drill press](/current/iiex/machines/drillingpress/) for the parts that are cut before they are fitted. The barrel is bored by hand at the vice bench.
- Burned bricks and mortar for the bed and the walls.
- A trowel, a wrench and a hammer for the stages.
- An iron shaft that turns, and pipe to the furnace.

The finished machine is six blocks long, three wide and five high. The shaft comes in low at one end, where a small brick pier juts out at one side. The air leaves at the top of the other end.
:::

:::build
Draw the machine's [diagram](/current/bbm/parts/diagram/) and craft the bed from it at the [vice bench](/current/iiex/stations/workbench/) with 6 burned bricks and 2 mortar; the diagram is kept. Place the bed on level ground with the whole of its room clear, and pay the stages on the spot. All the brick is of one colour, so choose it at the bed.

::pic{name=blower-game-01.webp alt="The whole machine shown see-through where the bed is about to be placed"}

The machine blows only when the last stage is built. The shaft couples once the machine's own drive shaft is laid.

::pic{name=blower-game-02.webp alt="The machine half built: bed, crank, frames and gear wheels"}

::pic{name=blower-game-03.webp alt="The deck and the three pistons on, before the barrels"}
:::

:::run
1. **Join the shaft.** Run an iron shaft into the end face of the brick pier, at ground level.

   ::pic{name=blower-game-04.webp alt="An iron shaft coupled to the end of the brick pier"}
2. **Join the pipe.** Join it to the end face of the top end block that stands over the middle of the bed.

   ::pic{name=blower-game-05.webp alt="The pipe joined to the end face of the top end block"}
3. **Set the speed.** The air follows the shaft: at half the speed you get half the air, and a faster shaft gives more than full speed. Look at the machine: it shows the air it blows and its share of full speed. It brings a charcoal furnace to full heat at about :value[BlowerSpeedForCharcoal]{as=percent} of full speed. On coke its highest pressure, :value[BlowerCeilingKPa] kPa, holds the furnace to about :value[BlowerAirOnCoke] L/s of the :value[BfBlastNeedCoke] L/s it needs for full heat.
4. **Lead the air.** Run the pipe to every air port of the furnace. Cap every end that leads nowhere.

   ::pic{name=blower-game-06.webp alt="The machine blows a lit blast furnace, its pipe led to both air ports"}
5. **Mind the load.** The higher the pressure in the pipe, the more the shaft must give. If the furnace stays short of air, turn the shaft faster and look for a leak. On coke, turning faster adds nothing once the pipe is at the machine's highest pressure.

   ::pic{name=blower-game-07.webp alt="The pipe at the machine, its pressure in the block info"}

   ::pic{name=blower-game-08.webp alt="The shaft at the machine, its torque in the block info"}
6. **Stop.** Stop the shaft or uncouple it. A furnace that is still lit then stands without air and cools.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[exlib:pipe-info-leaking] An end of the pipe is open. Join it or cap it.
- :msg[exlib:pipe-info-empty] No air reaches this pipe. Look for a gap between it and the machine, and check that the last stage is built and the shaft turns.
:::
