---
stages:
  furnace-coldblasthearth:
    - First course
    - Second course
    - First tuyere
    - Second tuyere
    - First nozzle plate
    - Second nozzle plate
    - Back stone
    - Slag tap, brick
    - Slag tap, plate
    - Front stone
    - Front stone, plate
    - Iron tap, brick
    - Iron tap, plate
  furnace-coldblasttop:
    - First ring of brick
    - Second ring of brick
    - Chimney
    - Shutter and chain
numbers:
  - label: Melts at
    value: BfIronMeltingPoint
    unit: C
  - label: Air for full heat on charcoal
    value: BfBlastNeedCharcoal
    unit: L/s
  - label: Air for full heat on coke
    value: BfBlastNeedCoke
    unit: L/s
  - label: Air from one tub blast machine
    value: TwinTubBlowerOutputPerSecond
    unit: L/s
  - label: Fire clay to stop a tap
    value: TapPlugClayCost
  - label: Without air, the fire is out below
    value: BankOutTemp
    unit: C
---

Pig iron comes from the blast furnace. It burns charcoal or coke with blown air, melts ore into liquid iron, and keeps at it for as long as you charge it. It takes burden and fuel only: scrap and pigs go to the cupola.

:::before
- The blast furnace diagram, and a vice bench to make the hearth and the top.
- One tub blast machine that turns, with pipe enough to reach both sides of the furnace.
- Two tuyeres, two pipe passthroughs and 12 bands and 3 small bands: one band for each of the ten courses and the two lower courses of the top, and a small band for each of the three above them.
- A canal and a casting bed or flasks for the iron, and a dried shank ladle for the slag if you want to keep it off the floor.
- A charging box, a rabbling bar, fire clay and a torch.
- Burden, and charcoal or coke. For ore enough to make it, see [Ore seams](/current/iiex/mechanics/ore-seams/).

The hearth covers seven blocks by five, and the walls make the furnace seven by seven. As you first hold it, the iron tap is toward you and the slag tap on the far side. The tuyeres are to your left and your right, so the pipe comes in there. See [Turning a machine in your hand](/current/iiex/guide/building/). Keep the ground at both taps clear.
:::

:::build
The furnace is a hearth, ten courses of wall that you lay yourself, and a top. Finish the hearth first, then hold sneak and sprint and right click it: every block that is still missing shows in its place.

- **Courses 1 to 3** stand along the two long sides of the hearth. In the third, a pipe passthrough goes in the middle of each side, in line with the tuyere.
- **Courses 4 to 6** close over the hearth, seven blocks square, round a shaft of three by three.
- **Courses 7 to 10** are five blocks square, and the shaft narrows to one block at the ninth.

The bricks round the shaft, from the fourth course to the ninth, are refractory brick of any tier, or common brick that you line: hold a trowel, carry refractory brick and mortar, and right click a brick of a laid course. One click lines the course, for 18 bricks and 2 mortar, or 6 and 1 on the ninth. The hearth's two courses of brick round the bore are bare as built and are lined the same way: 17 refractory bricks and 2 mortar for the lower one with the floor under the bore, 21 and 2 for the upper. The rest can be any brick the outline takes.

Band each course when it is whole. Hold a band in your main hand and a hammer in the off hand, and right click a brick: one band goes round the whole course. On the first three courses the same band takes in the hearth and both side walls.

Set the top over the shaft: aim at the refractory brick beside the opening, on the side you want to charge from, and the door comes to that side. Or turn the held top with a right click to the side you want; then any brick round the opening will take it. It stands ten blocks up, so build a stair to the ledge in front of it.

The top is raised in four stages: two courses of common brick round the shaft, a stepped chimney two blocks high with a corbelled head, then the shutter on its chain. It takes one kind of common brick, your choice, and is drawn in it. When it is finished, band its five courses from the ledge as you did the walls: a band on each of the two lower, a small band on each of the three above. The furnace does not form before.

The whole works round the furnace, with its water wheel, blower, canals and beds, is on the page of [the blast furnace plant](/current/iiex/Blast-furnace-plant/).
:::

:::run
1. **Make ready below.** Start the canal under the spout of the iron tap. Start the blower.
2. **Lay the bed.** Lift the shutter with an empty hand and right click the door with a full box of fuel. Go on with fuel until the door asks for burden. Leave the shutter up: nothing falls into the shaft while it is down.

   > Door
   >
   > :msg[iiex:tunneldoor-due-fuel]
3. **Charge in rounds.** One box of fuel, then burden: five boxes on coke, three on charcoal. The door counts for you and names the box that is due. It does not refuse a box out of turn, but more burden makes the furnace colder and more fuel makes it hotter. Let the shutter down when the door is empty: the furnace loses heat through an open one.

   > Door
   >
   > :msg[iiex:tunneldoor-due-burden]
4. **Light it.** Right click the iron tap with the rabbling bar to break the clay plug out. Then hold right click on the open tap with a lit torch, sneaking or not, for about three seconds, until the furnace catches; a firestarter does not light it. The blower has to run first. With one tub blast machine at full speed the first iron comes about nine minutes after lighting on charcoal and eleven on coke; more air brings it sooner.

   > Open tap, before
   >
   > :msg[bf-info-ready]

   > Open tap, after
   >
   > :msg[bf-state-firing]
5. **Stop the tap.** Right click it with fire clay, so that the iron gathers. The first burden needs time to heat before any iron comes.

   > Hearth
   >
   > :msg[bf-state-melting]
6. **Keep it fed.** Go on charging while it runs. The door also tells how long the fuel in the shaft will last.
7. **Tap the iron.** Look at the hearth to see how much iron stands in it. Open the iron tap with the rabbling bar when there is enough for your moulds, and stop it with fire clay before the iron has run out: slag comes after it.
8. **Tap the slag.** When the slag tap asks, open it with the bar. The slag runs to the floor, or into a dried shank ladle that you set under the spout first.

   > Slag tap
   >
   > :msg[bf-info-slagready]
9. **Stop.** Charge no more, drain the hearth and then stop the blower. Iron that you leave in the hearth sets there.

   > Hearth
   >
   > :msg[bf-state-banked]

A furnace without air is banked: it cools slowly and keeps its charge. Start the blower again before the fire is out, and it goes on by itself.
:::

:::wrong
### Before it burns

- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[bf-info-incomplete] A block is missing or wrong. Show the outline to find it.
- :msg[bf-info-unbanded]{0=2 1=3} Band each of the first three courses.
- :msg[bf-info-topunbanded]{0=3 1=5} Band the five courses of the top.
- :msg[bf-info-toline]{0=1 1=8} Line the bare courses round the bore with the trowel.
- :msg[game:placefailure-iiex-bandnohammer] Hold the band in the main hand and the hammer in the off hand.
- :msg[game:ingameerror-iiex-tunneldoor-shut] The door takes a box only while the shutter is up.
- :msg[game:ingameerror-iiex-tunneldoor-boxpart] A full box is 12 items.
- :msg[game:ingameerror-iiex-tunneldoor-boxroom] Wait until the last box has dropped into the shaft.
- :msg[game:ingameerror-iiex-tunneldoor-blastfurnace-refuses] Scrap and pig iron go to the cupola.
- :msg[game:ingameerror-iiex-tapnocoke] The bed is too thin. Charge more fuel.
- :msg[bf-info-burdenattuyeres] Burden went in before the bed was laid. Hold left click with the shovel to dig, then begin again with fuel.
- :msg[game:ingameerror-iiex-tapnoblast] Start the blower, and check that its pipe reaches the tuyeres.

### While it burns

- :msg[tap-err-nocanal] The iron tap is open, but the iron has nowhere to go. Start a canal under the spout, set a dry ladle there, or stand a [ladle support](/current/iiex/stations/ladlesupport/) under it.
- :msg[bf-info-airstarved] Too little air comes in. Turn the blower faster and look for a leak.
- :msg[bf-state-banked] No air comes in at all. Start the blower and check its pipe.
- :msg[bf-info-noburden] Only fuel is left at the bottom of the shaft. Charge burden.
- :msg[bf-info-chargeheating] The charge is cold after a stop. Leave the blast on and wait; the line clears by itself.
- :msg[bf-info-hungall] The burden is too cold to melt. Charge more fuel to a round, and give more air. Burden with no lime may not come free: dig it out and lay lime on it.
- :msg[bf-info-ironatnotch] The hearth is too full. Draw the iron off at the iron tap, then stop the slag tap.

### When it has gone out

- :msg[bf-info-floodedtuyeres] Drain the hearth, then light the furnace again at an open tap.
- :msg[bf-info-outcokegone] Charge fuel until it lies in front of the tuyeres, then light it again.
- :msg[bf-info-outbanked] It stood too long without air. The charge is still in the shaft: start the blower and light it again.
:::
