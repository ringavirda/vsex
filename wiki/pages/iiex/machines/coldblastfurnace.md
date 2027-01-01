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

The blast furnace makes pig iron. It burns charcoal or coke with blown air, melts ore into liquid iron, and keeps going for as long as you charge it. It only takes burden and fuel. Scrap and pigs go in the cupola.

:::before
- The blast furnace diagram, and a vice bench to make the hearth and the top
- One tub blast machine that turns, with enough pipe to reach both sides of the furnace
- Two tuyeres and two pipe passthroughs
- 12 bands and 3 small bands. Each of the ten courses of wall and the two lower courses of the top takes a band, and each of the three courses above them takes a small band
- A canal, and a casting bed or flasks for the iron. If you want to keep the slag off the floor, also a dried shank ladle
- A charging box, a rabbling bar, fire clay and a torch
- Burden, and charcoal or coke. [Ore seams](/current/iiex/mechanics/ore-seams/) shows where to find enough ore

The hearth covers seven blocks by five, and the walls make the furnace seven by seven. When you first hold it, the iron tap is on your side and the slag tap on the far side. The tuyeres, which let the air in, are on your left and your right, so the pipe comes in there. See [Turning a machine in your hand](/current/iiex/guide/building/). Keep the ground at both taps clear.
:::

:::build
The furnace is made of a hearth, ten courses of wall that you lay yourself, and a top. A course is one layer of brick. Finish the hearth first, then hold sneak and sprint and right click it. Every block that's still missing shows in its place.

- **Courses 1 to 3** stand along the two long sides of the hearth. In the third, put a pipe passthrough in the middle of each side, in line with the tuyere.
- **Courses 4 to 6** close over the hearth. They're seven blocks square, round a hollow of three by three.
- **Courses 7 to 10** are five blocks square, and the hollow narrows to one block at the ninth.

### Line the walls

The hollow is called the bore, and the bricks round it have to stand up to the heat. From the fourth course to the ninth, use refractory brick of any tier, or common brick that you line. The rest can be any brick that the outline accepts.

To line a course, hold a trowel, carry refractory brick and mortar, and right click a brick of the finished course. One click lines the whole course and uses 18 bricks and 2 mortar, or 6 and 1 on the ninth.

You always have to line the hearth's own two courses round the bore. The lower one, together with the floor under the bore, uses 17 refractory bricks and 2 mortar. The upper one uses 21 and 2.

### Band the walls

Put a band on each course when it's finished. Hold the band in your main hand and a hammer in your off hand, then right click a brick. One band goes round the whole course. On the first three courses, the same band goes round the hearth and both side walls.

### Set the top

Aim at the brick right beside the opening, on the side you want to charge from, and the door faces that side. You can also turn the top in your hand with right click first, and then set it on any brick round the opening. It stands ten blocks up, so build a stair to the ledge in front of it.

You build the top in four stages: two courses of common brick round the bore, a chimney three blocks high, and the shutter on its chain. All of it has to be one kind of common brick, and you choose which.

When it's finished, stand on the ledge and band its five courses in the same way as the walls. The two lower ones take a band each, and the three above them take a small band each. The furnace won't work until you've done that.
:::

:::run
1. **Get the ground ready.** Start the canal under the spout of the iron tap. Start the blower.
2. **Lay the bed.** The bed is the first layer of fuel. Lift the shutter with an empty hand and right click the door with a full box of fuel. The block info of the door shows how many boxes the bed still needs. Keep adding fuel until the bed is finished. Leave the shutter up, because nothing falls into the furnace while it's down.

   > Door
   >
   > :msg[iiex:tunneldoor-due-fuel]
3. **Charge in rounds.** When the bed is finished, start the first round. Every round starts with one box of fuel, then come five boxes of burden if you burn coke, or three if you burn charcoal. The door counts for you, and its block info names the box that's due.

   The door also takes a box out of turn. More burden makes the furnace colder, and more fuel makes it hotter. Let the shutter down when the door is empty, because the furnace loses heat through an open door.

   > Door
   >
   > :msg[iiex:tunneldoor-due-burden]
4. **Light it.** Make sure the blower is running. Right click the iron tap with the rabbling bar to break the clay plug out. Then hold right click on the open tap with a lit torch, sneaking or not, for about three seconds, until the furnace catches. A firestarter won't light it.

   With one tub blast machine at full speed, the first iron comes about nine minutes after lighting on charcoal and eleven on coke. If you give it more air, it comes sooner.

   > Open tap, before
   >
   > :msg[bf-info-ready]

   > Open tap, after
   >
   > :msg[bf-state-firing]
5. **Close the tap.** Right click it with fire clay, so the iron can collect. The first burden has to heat up before you get any iron.

   > Hearth
   >
   > :msg[bf-state-melting]
6. **Keep it fed.** Go on charging while it runs. The door's block info also tells you how long the fuel in the furnace will last.
7. **Tap the iron.** Look at the hearth to see how much iron is in it. When there's enough for your moulds, open the iron tap with the rabbling bar. Close it with fire clay before all the iron has run out, because slag comes after it. Slag is the waste from the ore, and it floats on the iron.
8. **Tap the slag.** Look at the slag tap now and then. When it shows this message, open it with the bar. The slag runs onto the floor, or into a dried shank ladle if you've put one under the spout.

   > Slag tap
   >
   > :msg[bf-info-slagready]
9. **Stop.** Stop charging, drain the hearth and then stop the blower. Iron you leave in the hearth sets there.

   > Hearth
   >
   > :msg[bf-state-banked]

A furnace that's lit but gets no air is called banked. It cools slowly and keeps its charge. If you start the blower again before the fire is out, the furnace goes on by itself.
:::

:::wrong
### Before it burns

- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[bf-info-incomplete] A block is missing or wrong. Show the outline to find it.
- :msg[bf-info-unbanded]{0=2 1=3} Put a band on each of the first three courses.
- :msg[bf-info-topunbanded]{0=3 1=5} Put a band or a small band on each of the five courses of the top.
- :msg[bf-info-toline]{0=1 1=8} Some courses round the bore are still bare. Line them with the trowel.
- :msg[game:placefailure-iiex-bandnohammer] Hold the band in your main hand and the hammer in your off hand.
- :msg[game:ingameerror-iiex-tunneldoor-shut] Lift the shutter. The door only takes a box while it's up.
- :msg[game:ingameerror-iiex-tunneldoor-boxpart] Fill the box. A full one holds 12 items.
- :msg[game:ingameerror-iiex-tunneldoor-boxroom] Wait until the last box has dropped into the furnace.
- :msg[game:ingameerror-iiex-tunneldoor-blastfurnace-refuses] Scrap and pig iron go in the cupola.
- :msg[game:ingameerror-iiex-tapnocoke] There isn't enough fuel at the bottom. Charge more.
- :msg[bf-info-burdenattuyeres] The burden went in before the bed of fuel. Hold left click with a shovel to dig it out, then start again with fuel.
- :msg[game:ingameerror-iiex-tapnoblast] The furnace won't light without air. Start the blower, and check that its pipe reaches the tuyeres.

### While it burns

- :msg[tap-err-nocanal] The iron tap is open, but the iron has nowhere to go. Start a canal under the spout, put a dry ladle there, or build a [ladle support](/current/iiex/stations/ladlesupport/) under it.
- :msg[bf-info-airstarved] The furnace isn't getting enough air. Turn the blower faster and look for a leak.
- :msg[bf-state-banked] The furnace gets no air at all. Start the blower and check its pipe.
- :msg[bf-info-noburden] There's only fuel left at the bottom of the furnace. Charge burden.
- :msg[bf-info-chargeheating] The charge has gone cold after a stop. Leave the blower on and wait. The message goes away by itself.
- :msg[bf-info-hungall] The burden is too cold to melt. Charge more fuel in each round, and give the furnace more air. Burden with no lime may stay stuck. If it does, dig it out and lay lime on it.
- :msg[bf-info-ironatnotch] The hearth is too full. Let iron out at the iron tap, then close the slag tap.

### When it has gone out

- :msg[bf-info-floodedtuyeres] Drain the hearth, then light the furnace again at an open tap.
- :msg[bf-info-outcokegone] Charge fuel until it reaches the tuyeres, then light it again.
- :msg[bf-info-outbanked] It was without air for too long. The charge is still in there, so start the blower and light it again.
:::
