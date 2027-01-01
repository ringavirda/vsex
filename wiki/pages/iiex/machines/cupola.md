---
stages:
  furnace-cupolahearth:
    - Floor
    - Lower walls
    - Iron tap, brick
    - Iron tap, plate
    - Upper walls
    - Brick round the tuyeres
    - First tuyere
    - Second tuyere
    - Sand bottom
  furnace-cupolatop:
    - First ring of brick
    - Second ring of brick
    - Stack, lower half
    - Stack, upper half
    - Shutter, chain and lever
numbers:
  - label: Melts at
    value: CupolaCastIronMeltingPoint
    unit: C
  - label: Cast iron from 100 units of metal
    value: CupolaCastIronPerMeltCycle
    unit: units
  - label: Air it can use for each of its 4 blocks of charge
    value: CupolaBlastNeedPerCell
    unit: L/s
  - label: Air from one tub blast machine
    value: TwinTubBlowerOutputPerSecond
    unit: L/s
---

You pour most of your parts from the cupola. It melts pig iron, scrap, spoiled castings and old cast iron parts back into cast iron. Cast pigs at the blast furnace, store them, and melt them here when you need a part. The cupola is small enough to stand right beside your flasks.

:::before
- The cupola diagram, and a vice bench to make the hearth and the top
- Hoops or bands, a hammer and a crowbar. The chimney takes thin hoops, with some brick and mortar, or small bands
- A tub blast machine, with its pipe to both air ports of the hearth. One is enough for the cupola, but it melts faster with two
- A canal and flasks for the iron. The slag comes out of the same tap, after the iron
- A charging box, a rabbling bar, fire clay and a torch
- Pig iron, scrap or cast iron parts, and coke or charcoal

When you place the hearth, its iron tap is on your side and the air ports are on the left and the right. So stand where you want the canal to begin.
:::

:::build
The cupola is made of a hearth, two courses of brick that you lay yourself, and a top. A course is one layer of brick. The hollow down the middle is called the bore.

To see what's still missing, hold sneak and sprint and right click the hearth.

### The hearth

Finish the hearth first, in common brick of one kind. Its two courses round the bore are still bare then, so line them. Hold a trowel, carry refractory brick and mortar, and right click a brick of each course. One click lines the whole course and uses 6 bricks and 1 mortar.

### Two courses of your own

Lay two courses of brick on the hearth, eight blocks each, and leave the middle open. The corners can be any brick. The brick in the middle of each side can be refractory brick of any tier, or a brick of any color that you line with the trowel. The lining costs the same as in the hearth.

Each of these courses needs a hoop or a band. Hold it in your main hand and a hammer in your off hand, then right click a brick. One hoop or band goes round the whole course.

### The top

Set the top on the second course. Aim at the middle brick of the side you want to charge from, and the door faces that side. You can also turn the top in your hand with right click first, and then set it on any brick of the course. It's three blocks wide all the way up to the head of its chimney, so keep that space clear.

Once you've built it up, line its lowest brick course too. Use the trowel on a brick beside the door. It uses 6 refractory bricks and 1 mortar.

### Iron on every course

The cupola only forms when all nine courses have a hoop or a band and all five courses round the bore are lined: two in the hearth, the two you laid, and the lowest brick course of the top.

The hearth's three courses and the top's first two take a hoop or a band in the same way as the ones you laid.

The top's last two courses are the chimney. They take a thin hoop or a small band. Start with the lower one. The chimney gets narrower there, so a thin hoop also uses brick of the top's kind and mortar from your inventory: 2 bricks and 1 mortar on the lower course, 7 and 1 on the upper. A small band uses nothing else.

Use either hoops or bands on one cupola, not both. To take one off, hold right click on the course with a crowbar. You get back everything you used. On the chimney, the upper course comes off first.

### A cap, if you like

The cap is a sheet-iron roof over the chimney that catches sparks. The cupola works without it. Once the upper chimney course has its iron, hold the cap in your main hand and a hammer in your off hand, then right click the head of the chimney. The block over the head has to be free.

To take the cap off, hold right click on the head with a crowbar. You can't take the iron off the upper course until the cap is off.

### A taller chimney, if you like

You can add up to six courses to get the smoke out over a roof. Hold a hammer in your off hand and right click the head of the finished chimney, with a thin hoop if the chimney is hooped or a small band if it's banded. Each course also uses 1 mortar and bricks of the top's kind: 4 with hoops, 3 with bands.

The space of three by three blocks over the chimney has to be free. If the cap is on, the block above that has to be free too.

To take the courses off, hold right click on the head with a crowbar. The cap comes off first, then one course at a time, and you get everything back.
:::

:::run
1. **Get the ground ready.** Start the canal under the spout of the iron tap. Start the blower.
2. **Fill a charging box.** Hold the box in your main hand and the fuel or metal in your off hand, then right click anywhere but a charging door. A full box is 12 coke or charcoal, or 750 units of metal, which is ten pigs. You can mix pigs, chunks and bits in one box, but fuel needs a box of its own. The door only takes full boxes.
3. **Lay the bed.** The bed is the first layer of fuel. Lift the shutter with an empty hand, then right click the door with a full box of fuel. Leave the shutter up until the door is empty, because nothing falls into the furnace while it's down.

   > Door
   >
   > :msg[iiex:tunneldoor-due-coke]
4. **Charge metal.** Tip in one box at a time, and always the kind that the door's block info names. If it says none is due, wait until the metal in the furnace has melted down.

   > Door
   >
   > :msg[iiex:tunneldoor-due-metal]
   >
   > :msg[iiex:tunneldoor-due-none]

   **You can also charge by hand.** With the shutter up, right click the door with a pig, a chunk, an iron or steel bit, a piece of scrap, a cast iron part, coke or charcoal. One piece goes in per click, whether the cupola is lit or not. The door counts every 750 units of metal as one metal box, and every 12 coke or charcoal as one fuel box. An empty door takes any piece, however large. After that, a piece only goes in if there's room and you don't mix metal with fuel.

   **What counts as a cast iron part.** Any casting of pig iron or cast iron counts, including ones you've worked at the vice bench or on a machine tool. So do cast columns, beams, brackets, grating stairs and bolted pulleys. Other things put together from several pieces don't. Parts only go in by hand, not in a charging box.

   **What you get back.** You get the metal of the casting, less what you cut off it. The wrought iron bolts of a grating stair or a bolted pulley are lost. A little of all metal is lost in the melt. By default, 100 units give 96 units of cast iron.
5. **Light it.** Right click the iron tap with the rabbling bar to break the clay plug out. Make sure the blower is running, because the torch won't light the furnace without air. Then hold right click on the open tap with a lit torch, sneaking or not, for about three seconds, until the cupola catches. A firestarter won't light it.

   > Open tap, before
   >
   > :msg[bf-info-ready]

   > Open tap, after
   >
   > :msg[bf-state-firing]
6. **Let the iron collect.** Right click the open tap with 4 fire clay to close it. Look at the hearth to see how much iron is in it and how much it can hold.

   > Hearth
   >
   > :msg[bf-state-melting]
7. **Tap it.** When there's enough to fill your flask in one go, open the iron tap with the rabbling bar. Close it with fire clay when you're done.
8. **Watch the slag.** Slag is the waste from the melt. It floats on the iron and runs out of the iron tap after the last of the iron. Close the tap before that, or let the slag run into a ladle, a canal or onto the floor. Slag you leave in the hearth takes up room until you let it out.

   > Hearth
   >
   > :msg[cupola-info-slagrunning]
9. **Stop.** Stop charging metal, drain the hearth and stop the blower. The cupola cools and goes out by itself. Iron you leave in the hearth sets there.

   > Hearth
   >
   > :msg[bf-state-banked]
:::

:::wrong
### Before it burns

- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[bf-info-toline]{0=1 1=5} Some courses round the bore are still bare. Line them with the trowel.
- :msg[bf-info-incomplete] A course has no hoop or band, a course still needs lining, a block is missing, or the hearth or the top isn't finished.
- :msg[game:ingameerror-iiex-tunneldoor-shut] Lift the shutter. The door only takes a box or a piece while it's up.
- :msg[game:ingameerror-iiex-tunneldoor-boxpart] Fill the box to 12 fuel or 750 units of metal.
- :msg[game:ingameerror-iiex-tunneldoor-noroom] Wait until some of the load has dropped into the furnace.
- :msg[game:ingameerror-iiex-tunneldoor-wronggrade] The door still holds the other kind of load, and you can't mix fuel and metal. Wait until it has dropped into the furnace.
- :msg[game:ingameerror-iiex-chargingbox-castpart] Put the part in by hand.
- :msg[game:ingameerror-iiex-tapnocoke] There isn't enough fuel at the bottom. Charge more.
- :msg[cupola-info-metalattuyeres] The metal went in before the fuel. Dig it out, then start again with a box of fuel.

### While it burns

- :msg[tap-err-nocanal] The tap is open, but the iron has nowhere to go. Start a canal under the spout, put a dry ladle there, or build a [ladle support](/current/iiex/stations/ladlesupport/) under it.
- :msg[bf-info-airstarved] The furnace isn't getting enough air. Turn the blower faster.
- :msg[bf-state-banked] Banked means the furnace is lit but gets no air at all. Start the blower and check its pipe.
- :msg[cupola-info-nometal] Only fuel is burning, and there's no metal to melt. Charge metal.
- :msg[cupola-info-beddeep] There's too much fuel at the bottom. Wait until it has burned down.
- :msg[cupola-info-tuyeresnear] The hearth is nearly full. Let iron out at the iron tap.

### When it has gone out

- :msg[bf-info-floodedtuyeres] Drain the hearth, then light the cupola again at an open tap.
- :msg[bf-info-outcokegone] Charge fuel until it reaches the tuyeres, then light it again.
- :msg[bf-info-outbanked] It was without air for too long. Start the blower and light it again.
:::
