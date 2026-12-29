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

Parts are poured from the cupola: cast pigs at the blast furnace, stockpile them and remelt them here when you want a part. The cupola melts pig iron, scrap, spoiled iron castings and cast iron parts back into cast iron, and it is small enough to stand right beside your flasks.

:::before
- The cupola diagram, and a vice bench to make the hearth and the top.
- Hoops or bands, a hammer and a crowbar. The chimney takes thin hoops, with brick and mortar, or small bands.
- A tub blast machine, with its pipe to both air ports of the hearth. The cupola runs on one, and with a second it melts faster.
- A canal and flasks for the iron. The slag leaves by the same tap, after the iron.
- A charging box, a rabbling bar, fire clay and a torch.
- Pig iron, scrap or cast iron parts, and coke or charcoal.

The hearth goes down with its iron tap toward you. The air ports are to the left and the right. Stand where you want the canal to begin.
:::

:::build
The cupola is a hearth, two courses of brick that you lay yourself, and a top. Finish the hearth first. It is common brick of one kind, and its two courses round the bore are bare as built. Hold a trowel, carry refractory brick and mortar, and right click a brick of each course: one click lines the course, for 6 bricks and 1 mortar.

Then lay two courses of brick on the hearth, eight blocks each, and leave the middle open. The brick in the middle of each side is refractory of any tier, or a brick of any colour lined with the trowel at the same price; the corners may be any brick. The cupola does not form while one of the five courses to line is bare: the hearth's two, these two and the lowest brick course of the top.

Each laid course needs a hoop or a band. Take it in your main hand and a hammer in the off hand, and right click a brick: one iron rings the whole course. Now set the top on the second course: aim at the middle brick of the side you want to charge from, and the door comes to that side. Or turn the held top with a right click to the side you want; then any brick of the course will take it. The top stands three blocks wide up to the head of its chimney, so keep that space clear. Once it is built, line its lowest brick course too, with the trowel on a brick beside the door, for 6 refractory bricks and 1 mortar.

The hearth's three courses and the top's first two take a hoop or a band the same way, each course on its own, and the furnace forms only when all nine courses wear their iron. The top's last two courses are the chimney: they take a thin hoop or a small band, the lower course first. A thin hoop also takes brick of the top's kind and mortar from your inventory, for the taper: 2 bricks and 1 mortar on the lower course, 7 and 1 on the upper. A small band costs only itself. One cupola wears hoops or bands, not both. Hold right click with a crowbar to take an iron off. It comes back with any brick and mortar it took, and the upper chimney course comes off before the lower.

The cap is an optional sheet-iron roof over the chimney, which arrests sparks. Once the upper chimney course has its iron, take it in your main hand and a hammer in the off hand, and right click the head of the chimney. The cell over the head has to be free. Hold right click with a crowbar on the head to take the cap off; the upper course keeps its iron until it is off.

To carry the smoke out over a roof, raise the finished chimney by up to six courses: with a hammer in the off hand, right click its head with a thin hoop on a hooped chimney or a small band on a banded one, and each course takes that iron, 4 or 3 bricks of the top's kind and 1 mortar. The three by three over the chimney has to be free, and with a cap on the cell above that too; the crowbar on the head takes the cap off first, then a course at a time, and gives it all back.

Hold sneak and sprint and right click the hearth to see what is still missing.
:::

:::run
1. **Make ready below.** Start the canal under the spout of the iron tap. Start the blower.
2. **Fill a charging box.** Hold the box in your main hand and the stock in the off hand, and right click anywhere but a charging door, which only takes a full box. A full box is 12 coke or charcoal, or 750 units of metal, which is ten pigs. Pigs, chunks and bits can share a box. Fuel goes alone.
3. **Lay the bed.** Lift the shutter with an empty hand, then right click the door with a full box of fuel. Keep the shutter up until the door is empty: nothing falls into the shaft while it is down.

   > Door
   >
   > :msg[iiex:tunneldoor-due-coke]
4. **Charge metal.** Tip in one box at a time, always the one the door asks for. When it asks for none, wait until the shaft has melted down.

   > Door
   >
   > :msg[iiex:tunneldoor-due-metal]
   >
   > :msg[iiex:tunneldoor-due-none]

   **Pieces go in by hand.** With the shutter up, right click the door with pig, chunk, bit, scrap, a cast iron part, coke or charcoal in your hand. One goes in at each click, lit or not. A cast iron part is a casting of pig or cast iron, one worked at the vice bench or on a machine tool, or a cast column, beam, bracket, grate stair or bolted pulley; any other assembly of several pieces is none, and the charging box takes no part. A part gives its casting's metal less what was cut off it, and the wrought bolts of a grate stair or a bolted pulley are lost. As with all metal charged, a little is lost in the melt: by default 100 units give 96 units of cast iron. Every 750 units of metal by hand count as one metal box, and every 12 coke or charcoal as one coke box. An empty door takes any piece, however large; a loaded door takes one only when it has room and metal does not meet fuel.
5. **Light it.** Right click the iron tap with the rabbling bar to break the clay plug out. Start the blower first: with no air at the tuyeres the torch is refused. Then hold right click on the open tap with a lit torch, sneaking or not, for about three seconds, until the cupola catches; a firestarter does not light it.

   > Open tap, before
   >
   > :msg[bf-info-ready]

   > Open tap, after
   >
   > :msg[bf-state-firing]
6. **Let the iron gather.** Right click the open tap with 4 fire clay to stop it. Look at the hearth to see how much iron stands in it and how much it can hold.

   > Hearth
   >
   > :msg[bf-state-melting]
7. **Tap it.** Open the iron tap with the rabbling bar when there is enough to fill your flask in one run. Stop it with fire clay when you are done.
8. **Mind the slag.** The slag floats on the iron and runs from the iron tap after the last of it. Stop the tap before it, or let it run into a ladle, a canal or onto the floor. Slag left in the hearth takes room until it is let out.

   > Hearth
   >
   > :msg[cupola-info-slagrunning]
9. **Stop.** Charge no more metal, drain the hearth and stop the blower. The cupola cools and goes out by itself. Iron that you leave in the hearth sets there.

   > Hearth
   >
   > :msg[bf-state-banked]
:::

:::wrong
### Before it burns

- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[bf-info-toline]{0=1 1=5} Line the bare courses round the bore with the trowel.
- :msg[bf-info-incomplete] A course of the hearth, of the laid brick or of the top has no hoop or band, a course is bare, a block is missing, or a part is not finished.
- :msg[game:ingameerror-iiex-tunneldoor-shut] The door takes a box or a piece only while the shutter is up.
- :msg[game:ingameerror-iiex-tunneldoor-boxpart] Fill the box to 12 fuel or 750 units of metal.
- :msg[game:ingameerror-iiex-tunneldoor-noroom] Wait until the door has dripped down.
- :msg[game:ingameerror-iiex-tunneldoor-wronggrade] The door holds another load, fuel or metal. Let it drip down first.
- :msg[game:ingameerror-iiex-chargingbox-castpart] Drop the part in by hand.
- :msg[game:ingameerror-iiex-tapnocoke] The bed is too thin. Charge more fuel.
- :msg[cupola-info-metalattuyeres] Metal went in before the fuel. Dig it out, then begin again with a box of fuel.

### While it burns

- :msg[tap-err-nocanal] The tap is open, but the iron has nowhere to go. Start a canal under the spout, set a dry ladle there, or stand a [ladle support](/current/iiex/stations/ladlesupport/) under it.
- :msg[bf-info-airstarved] Too little air comes in. Turn the blower faster.
- :msg[bf-state-banked] No air comes in at all. Start the blower and check its pipe.
- :msg[cupola-info-nometal] The bed burns and melts nothing.
- :msg[cupola-info-beddeep] You laid too much fuel. Wait until it has burned down.
- :msg[cupola-info-tuyeresnear] The hearth is nearly full. Draw the iron off at the iron tap.

### When it has gone out

- :msg[bf-info-floodedtuyeres] Drain the hearth, then light the cupola again at an open tap.
- :msg[bf-info-outcokegone] Charge fuel until it lies in front of the tuyeres, then light it again.
- :msg[bf-info-outbanked] It stood too long without air. Start the blower and light it again.
:::
