---
stages:
  furnace-puddlinghearth:
    - Sole plates
    - Bed, first course
    - Bed, second course
    - Bed, third course
    - Tap front
    - Front casing
    - Door jambs
    - Rails
    - Door irons
    - Door and its chains
    - Heat board
  furnace-puddlingfirebox:
    - First course
    - Grate
    - Second course
    - Third course
    - Fourth course
    - Front casing
  furnace-puddlingroof:
    - First course
    - Second course
    - Third course
    - Planks struck out
  furnace-puddlingtop:
    - Bolts
    - Damper plate, lever and link
  furnace-puddlingpull:
    - Bolts
numbers:
  - label: The bed works at
    value: PuddlingProcessTempC
    unit: C
  - label: Balls can be gathered from
    value: PuddlingGatherTempC
    unit: C
  - label: The pigs melt down in
    value: PuddlingMeltHours
    unit: hours of game time
  - label: The boil, rabbled all through
    value: PuddlingBoilHours
    unit: hours of game time
  - label: Between two strokes of the bar
    value: PuddlingStrokeCooldownSec
    unit: s
  - label: Fire clay to stop the tap
    value: TapPlugClayCost
---

Pig iron breaks under the hammer. The puddling furnace turns it into iron that can be forged: four pigs melt on its bed, you stir the bath by hand, and out come six glowing balls for the helve hammer. It needs no blower, because the chimney draws the flame across the bed.

:::before
- The puddling furnace diagram, and a vice bench to make the hearth, the firebox, the roof, the chimney top and the damper pull.
- For the hearth: 22 common bricks of one kind and 5 mortar, laid in its stages. For the firebox: 48 of one kind and 8 mortar, 6 and 1 of them to make it. The two may differ.
- For the lining of both: a trowel, 37 refractory bricks and 5 mortar.
- For the chimney: 23 blocks for its foot, 56 for the seven courses above and 7 thin hoops or small bands. The foot is one kind of common brick, not rough clinker. Its lining, with the floor of the bore, takes a trowel, 15 refractory bricks and 2 mortar more. The 56 above are common brick, fire brick or refractory brick.
- For the middle of the chimney: flue blocks of refractory brick, one a course. A ring of fire or refractory brick may leave its middle open instead, unless it is the last ring.
- For a chimney over seven courses: eight blocks of brick and a hoop or band a course for as far up as the ring goes, and the flue blocks over it. The chimney stands at 7 to 14 courses.
- For the damper: an iron plate, a lever, a link, a bundle of bolts and nuts each for the chimney top and the damper pull, and chain, 5 to 8 lengths by the chimney's height.
- For the casing: 71 casing plates, 37 buckstay castings, 17 bolts and nuts, and 9 :item[iiex:band], the same bands that strap the blast furnace.
- A rabbling bar, a puddler's paddle, tongs, fire clay, a torch or a firestarter and a dried shank ladle.
- Coal, four pigs and four puddling fettle for each heat.
- A helve hammer. A hammer in the hand does not work the balls.

The furnace is eight blocks long, three deep and twelve to nineteen high, with the firebox at one end and the chimney at the other. The damper chain hangs in a fourth row, in front of the chimney. The doors and the cinder tap are on the same long side. Keep the ground clear in front of the tap for the ladle, and in front of the chimney for the damper chain.
:::

:::build
The firebox can stand at either end of the furnace, left of the doors as you face them or right of them. With the hearth in your hand, sprint and right click swaps the ends, as it gives the other hand of the engine lathe (the held item's help calls it Mirror), and sneak and right click places the hearth as shown. A firebox or roof set where the outline has it takes the hearth's facing and hand by itself.

Place the hearth first, then hold sneak and sprint and right click it: the outline of the furnace shows, with only the foot of the chimney. Set the firebox and the roof where the outline has them, and build up all three. The hearth and the firebox are built in common brick, one kind to a part, and the roof in refractory brick.

1. **Line the hearth and the firebox.** Both stand bare when their last stage is done, and the furnace takes no fire until they are lined. With a trowel in your main hand and refractory brick and mortar in your inventory, right click the wall of the part, away from the doors and the firebox mouth. One click lines one course:

   | Course | Hearth | Firebox |
   |---|---|---|
   | The second block from the ground | 6 bricks, 1 mortar | 14 bricks, 2 mortar |
   | The third block from the ground | 8 bricks, 1 mortar | 9 bricks, 1 mortar |

   From outside, the front wall of the hearth still shows common brick. Only the faces of the doorway are refractory.
2. **Lay the foot of the chimney.** It is three courses, to the outline, 23 blocks of one kind of common brick. Then line it, its floor under the throat and the bore included: with a trowel in your main hand and 15 refractory bricks and 2 mortar in your inventory, right click any brick of the foot once.
3. **Lay the chimney.** Seven to fourteen courses stand on the foot. Lay them as rings of eight blocks with a flue block of refractory brick standing upright in the middle. A ring of fire or refractory brick may leave the middle open, except in its last course. Over the last ring the flue block can go on alone.
4. **Iron the rings.** Hold a thin hoop in your main hand and a hammer in the off hand, and right click a brick: one hoop rings the whole course. A small band does the same, with one kind of iron on the whole chimney. Rough clinker takes a band only.
5. **Set the chimney top** on the last flue block and build it up. Bolt the damper pull to the front of the foot, then click the pull with chain in your main hand and a hammer in the off hand. While you aim at the pull with the chain in hand, it shows how the chain would hang, red where it cannot.
6. **Fit the casing.** Hold a wrench in your off hand and the iron in your main hand, keep bolts in your inventory, and right click the brickwork of the hearth, the firebox and the chimney foot. Casing plates go on first, then the buckstay castings, then the bands. One click fits as many plates of a row as you can pay for, one whole buckstay, or one band across the furnace.

A chimney already standing with the older top stays as it is and works as before: seven courses, their middle left open, and no damper pull.

The board beside the door is the heat board. It lists the whole work, marks the step you are at and names the tool for it.
:::

:::run
1. **Fettle the bed.** Six crushed iron ore in the hand grid give four puddling fettle. Open the main door with a right click on it, its lever or the hand chain, then right click the bed with four fettle in one stack.
2. **Charge it.** Right click the bed with pigs, four in all. Three pig iron chunks can stand in for a pig. Shut the door.

   > Hearth
   >
   > :msg[puddlinghearth-charge]{0=4 1=0 2=4}
3. **Fill the firebox.** Right click its mouth with coal to lay a course, or hold sprint as well to fill it. Lignite burns too cool.
4. **Light it.** Open the damper first: right click the ring of the damper pull, at the foot of the chain in front of the chimney. It is shut on a new furnace. Then hold right click on the coal with a lit torch or a firestarter, sneaking or not, as you light a firepit.
5. **Let it melt.** Keep both doors shut and the fire fed. The pigs melt only while the chamber is at its working heat.

   > Hearth
   >
   > :msg[puddling-softening]
   >
   > :msg[puddling-runningdown]
6. **Rabble the boil.** Open the small door, not the main one, so that the heat stays in. Hold right click on the bath with the rabbling bar, and give it a stroke every few seconds until the iron has come to nature. If you leave it, iron burns away into the cinder.

   > Hearth
   >
   > :msg[puddling-fallingback]
7. **Gather the balls.** Shut the damper when the hearth asks for it, and go on with the bar. Each stroke gathers one ball. Four pigs give six if no iron was burned.

   > Hearth
   >
   > :msg[puddling-balls]{0=0 1=6}:msg[puddling-advice-shutdamper]
8. **Draw them.** Open the main door and hold right click on the bed with the paddle. Each hold draws one ball.
9. **Shingle them hot.** Carry each ball to the anvil under the helve hammer, with tongs in your off hand. It becomes a bloom. Two blooms in the hand grid make a pile, and so do four. Heat the pile and lay it under the helve again: two blooms weld into an iron ingot, four into an iron plate.
10. **Tap the cinder.** When the last ball is off the bed, set the dried ladle on the ground in front of the tap and right click the tap with the rabbling bar. With no ladle there, the cinder runs onto the floor. The set cinder makes four fettle for the next heat.

    > Tap
    >
    > :msg[puddlingtap-cinder]{0=75}
11. **Stop the tap.** Right click it with fire clay. The bed takes no fettle while the tap is open.
:::

:::wrong
### Building it

- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:placefailure-exlib-noorientation] A firebox or roof you turned or swapped in your hand does not fit beside the part already standing. Put it away, take it again and place it without turning it.
- :msg[game:placefailure-iiex-hoopnothing] The course has a gap. Fill it, then hoop it.
- :msg[game:placefailure-iiex-puddlingtop-low] Carry the flue higher, then set the top.
- :msg[game:placefailure-iiex-puddlingtop-high] Take courses off the chimney, down to fourteen.
- :msg[game:placefailure-iiex-lining-foot-gap] Lay brick in every cell the foot is lined on, then use the trowel.
- :msg[game:placefailure-iiex-casingtwobricks]{0="red brick"} Relay the odd bricks, then fit the irons.
- :msg[game:placefailure-iiex-casingunbuilt] Pay the last stages of the part first.
- :msg[game:placefailure-iiex-casingplatesfirst]{0=north 1=3} Fit casing plates over the whole face before the buckstays.
- :msg[game:placefailure-iiex-casingstaysfirst] Fit the buckstays before the bands.

### Before it burns

- :msg[game:ingameerror-iiex-igniteincomplete] A brick, a hoop or a band is missing. Show the outline to find it.
- :msg[game:ingameerror-iiex-ignitecasing] Some of the casing is still missing.
- :msg[game:ingameerror-iiex-ignitefootunlined] Right click a brick of the chimney's foot with the trowel.
- :msg[game:ingameerror-iiex-ignitepartsunlined] Right click the bare walls of both parts with the trowel, once for each of the two courses.
- :msg[bf-info-toline]{0=1 1=4} A course of the hearth or the firebox is still bare. Line it with the trowel.
- :msg[game:ingameerror-iiex-ignitefoottwobricks] Relay the odd bricks.
- :msg[game:ingameerror-iiex-firebox-refused] Use a better coal than lignite.
- :msg[game:ingameerror-iiex-hearth-mainshut] The small door is only for the rabbling bar.
- :msg[game:ingameerror-iiex-hearth-needsfettle] Lay four fettle, then the pigs.
- :msg[game:ingameerror-iiex-hearth-tapopen] Stop the tap with fire clay.

### While it burns

- :msg[puddling-heatunder]{0="1400 C"} Shut the main door, open the damper and feed the fire.
- :msg[puddling-boilstands] Open the damper. It is shut only to gather the balls.
- :msg[puddling-settled]{0=25} You left the bath too long. Go on with the bar to save the rest.
- :msg[game:ingameerror-iiex-hearth-colddamped] Open the damper, wait, then shut it again.
- :msg[game:ingameerror-iiex-hearth-coldvented] Work through the small door.
- :msg[game:ingameerror-iiex-puddlingtap-ballsleft] Go on with the rabbling bar.
- :msg[game:ingameerror-iiex-puddlingtap-noroom] Set an empty ladle there.
- :msg[game:ingameerror-iiex-shingle-hand] Lay it on the anvil under the helve hammer.

### When it has gone out

- :msg[puddling-frozen] The fire failed. Draw the balls that are ready. Then open the main door and, with a chisel in your hand and a hammer in the off hand, hold right click on the bed. Each hit breaks a lump, a chunk or bits out of the set iron, and the last one brings the tap cinder with it. The iron is pig iron if the bath set before the boil was well under way, and decarburized iron after that; both are remelted in a cupola. Breaking the furnace's hearth instead drops the set iron and the cinder. A molten bath gives only one tap cinder. A hearth that was fettled and not yet charged gives back its fettle.
:::
