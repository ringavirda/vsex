---
handbook: 07-blastfurnace
read: "219d011373"
---

A bloomery gives you one spongy lump at a time. The cold blast furnace gives you liquid iron, as much as you keep feeding it. It is a tower of brick on a hearth, strapped with iron bands, charged from the top and tapped at the bottom. It takes burden and fuel only; scrap is for the cupola.

:::need
- Boxes of :item[iiex:burden] and of fuel, each a full :item[iiex:chargingbox], from [Ore, Lime and Burden](/current/iiex/guide/orehandling/). For ore enough to fill the furnace, see [Ore seams](/current/iiex/mechanics/ore-seams/)
- The tub blast machine and its pipe, from Air Supply
- A canal under the iron tap, from the next page
- 58 common bricks of one colour and 8 mortar to make the hearth
- For its stages, 113 common bricks of the same colour, 16 mortar, 25 fire clay, 5 iron plates, 1 iron rod and 2 bolts and nuts
- To line the hearth, 38 refractory bricks and 4 mortar
- 2 tuyeres, each from 3 iron plates and 12 bundles of 4 rivets
- For the walls, 56 blocks of refractory brick, 192 blocks of common brick and 2 riveted pipe passthroughs; or 56 more common bricks in place of the refractory ones, lined with 96 refractory bricks and 11 mortar
- 15 iron ingots for 12 bands and 3 small bands: a band for each of the ten courses of wall and the two lower courses of the top, a small band for each of the three above them
- To make the top, 3 iron plates, a pull hook and 8 iron nails and strips
- For its stages, 46 common bricks of one kind, 6 mortar, 2 iron plates, 1 board, 3 bolts and nuts, a forged lever and an iron hoisting chain
- :value[TapPlugClayCost] fire clay for each time you stop a tap
- A trowel, a wrench, a hammer and a lit torch
:::

:::have
- :pic{name=coldblastfurnace.webp alt="The cold blast furnace"} :item[iiex:furnace-coldblasthearth-n]
- :pic{item="iiex:tool-rabble"} :item[iiex:tool-rabble]
:::

## Build the hearth

:::steps
1. **Make two tuyeres.** A tuyere is the nozzle that carries the air into the hearth. Draw the blast furnace diagram and make two :item[iiex:riveted-tuyere] at the vice bench from iron plates and rivets.

   ::pic{item=iiex:riveted-tuyere}

   ::pic{name=blastfurnace-01.webp alt="The vice bench with the tuyere: three iron plates and twelve bundles of rivets"}
2. **Make the hearth.** On the same diagram, at the vice bench.

   ::pic{name=blastfurnace-02.webp alt="The vice bench with the hearth: 58 bricks and 8 mortar"}
3. **Place it.** Put it on level ground with a clear space round it.

   ::pic{name=blastfurnace-03.webp alt="The hearth placed on level ground, its first brickwork only"}
4. **Build up its stages.** Most take bricks and a trowel, some a wrench or a hammer. Two stages take no tool, only a tuyere each.

   ::pic{name=blastfurnace-04.webp alt="The hearth half built"}

   ::pic{name=blastfurnace-04b.webp alt="The hearth almost finished"}
:::

## Lay the walls

:::steps
5. **Show the outline.** Hold sneak and sprint and right click the hearth. Every missing block shows in the colour of the block it wants. The hearth is tinted as well until its courses are banded and lined.

   :key[ctrl+shift+rightmouse]

   ::pic{name=blastfurnace-05.webp alt="The hearth with the missing walls and top standing over it as tinted boxes"}
6. **Lay the side courses.** Three courses run along each long side of the hearth, courses 1 to 3 of the plan. In the middle of the third goes a :item[iiex:pipe-riveted-passthrough-fire-ns], in line with the tuyere.

   ::pic{name=blastfurnace-06.webp alt="The three side courses along the long sides of the hearth, a passthrough in the third"}
7. **Lay the stack.** Above them the stack closes: three courses seven blocks square, then four courses five blocks square. Refractory brick lines the bore, common brick goes outside, and the space between takes any brick. The bore may be laid in common brick instead and lined: hold a trowel, carry refractory brick and mortar, and right click a brick of a laid course. One click lines the course, for 18 bricks and 2 mortar, or 6 and 1 on the ninth. The hearth's two courses of brick round the bore are lined the same way, and must be: 17 refractory bricks and 2 mortar for the lower one with the floor under the bore, 21 and 2 for the upper.

   ::pic{name=blastfurnace-07.webp alt="The stack closed, seven blocks square below and five above"}
:::

::schematic{code="iiex:furnace-coldblasthearth-n" views="plan" layers="0-9" title="The walls of the blast furnace" names="1=The hearth, the block you placed; 2=Refractory brick of any tier, or common brick lined; 3=Common brick, banded when its course is done; 4=Any brick; 5=Riveted pipe passthrough, in line with a tuyere; 7=The rest of the hearth, lay nothing" caption="The walls from above, a plan for each course, counted from the ground. A blank cell is the open shaft."}

| Courses | Common brick | Any brick | Lining | Passthroughs | Bands |
|---|---|---|---|---|---|
| 1 and 2, each | 14 | - | - | - | 1 |
| 3 | 12 | - | - | 2 | 1 |
| 4 to 6, each | 24 | 4 | 12 | - | 1 |
| 7 and 8, each | 12 | - | 8 | - | 1 |
| 9 | 16 | 4 | 4 | - | 1 |
| 10 | 16 | 8 | - | - | 1 |
| All | 168 | 24 | 56 | 2 | 10 |

## Band the courses

:::steps
8. **Smith bands.** Each :item[iiex:band] is one iron ingot on the anvil.

   ::pic{item=iiex:band}

   ::pic{name=blastfurnace-08.webp alt="A hot band on the anvil"}
9. **Strap each course.** Hold a band in your main hand and a hammer in the off hand, and right click a brick of a finished course. One band straps the whole course. The hearth's own courses are banded too.

   :key[rightmouse]

   ::pic{name=blastfurnace-09.webp alt="A course of the stack lit up in green over the banded courses"}
:::

## Set the top

:::steps
10. **Make the top.** On the blast furnace diagram, at the vice bench.

    ::pic{name=blastfurnace-10.webp alt="The vice bench with the top: three iron plates, a pull hook and eight nails and strips"}
11. **Set it on the stack.** Turn its door to the side you want to charge from, then build up its stages in one kind of common brick; its chimney stands two blocks high. Band its five courses as you did the walls: a band on each of the two lower, a small band on each of the three above.

    ::pic{name=blastfurnace-11.webp alt="The top placed on the banded stack"}

    ::pic{name=blastfurnace-11b.webp alt="The finished top with its charging door"}
12. **Join the air.** Lay the pipe from the tub blast machine to both passthroughs.

    ::pic{name=blastfurnace-12.webp alt="The blower beside its water wheel, its pipe running round to both sides of the furnace"}
:::

## Charge it

:::steps
13. **Lift the shutter.** Right click the door's shutter with an empty hand.

    :key[rightmouse]

    ::pic{name=blastfurnace-13.webp alt="The charging door on the top with its shutter down"}
14. **Tip in a box.** Right click the shutter with a full charging box. The door's block info names the box due: a bed of fuel comes first, then rounds of one fuel box and the burden: five boxes on coke, three on charcoal. Leave the shutter up until the box has dropped, because nothing falls into the shaft while it is down.

    :key[rightmouse]

    ::pic{name=blastfurnace-14.webp alt="The charging door with its shutter up, the block info naming the fuel box due for the bed"}
15. **Let the shutter down.** When the door is empty, right click it again with an empty hand. An open door lets heat out.
:::

## Light it

:::steps
16. **Lay the canal.** Put a canal under the iron tap first, because you light the furnace at an open tap.

    ::pic{name=blastfurnace-16.webp alt="The canal running from the arch of the iron tap"}
17. **Make a rabbling bar.** Lay it out in the hand grid.

    ::grid{recipe=puddlingtools pick=iiex:tool-rabble}
18. **Open the tap.** The taps are stopped with clay. Right click the iron tap with the rabbling bar to break the plug out.

    :key[rightmouse]

    ::pic{name=blastfurnace-18.webp alt="The iron tap in its arch, the rabbling bar in hand"}
19. **Light it.** With the blower running, hold right click on the open tap with a lit torch, sneaking or not, for about three seconds, until the furnace catches; a firestarter does not light it. With no air at the tuyeres the torch is refused: :msg[game:ingameerror-iiex-tapnoblast].

    :key[rightmouse]

    ::pic{name=blastfurnace-19.webp alt="The iron tap open, a lit torch in hand"}
20. **Stop the tap.** Right click it with :value[TapPlugClayCost] fire clay in your hand, so that the iron can gather. With one tub blast machine at full speed the first iron comes about nine minutes after lighting on charcoal and eleven on coke; more air brings it sooner.

    :key[rightmouse]

    ::pic{name=blastfurnace-20.webp alt="The iron tap stopped with fire clay again"}
:::

## Tap the iron and the slag

:::steps
21. **Watch it.** The block info shows the state, from *Firing* to *Melting*, and how much iron stands in the hearth.

    ::pic{name=blastfurnace-21.webp alt="The block info at the iron tap: Melting, the iron and the slag standing in the hearth"}
22. **Tap the iron.** When there is iron to run, open the iron tap with the bar. Stop it again with fire clay.

    ::pic{name=blastfurnace-22.webp alt="The iron running from the arch down the canal to the pig bed"}
23. **Tap the slag.** Slag floats on the iron and has its own tap. When the furnace says so, open that one: the slag runs from the spout into a canal, into a dried shank ladle set under it, or to the floor.

    :msg[bf-info-slagready]

    ::pic{name=blastfurnace-23.webp alt="The slag tap open, the slag running from its spout into a canal"}
:::

The furnace with its blower, canals and beds round it is on the page of [the blast furnace plant](/current/iiex/Blast-furnace-plant/).

:::wrong
- :msg[game:ingameerror-iiex-tapnocoke] The bottom of the shaft is not filled with fuel. Charge more.
- :msg[game:ingameerror-iiex-tunneldoor-boxpart] Top the box up.
- :msg[game:ingameerror-iiex-tunneldoor-shut] Lift the shutter first.
- :msg[game:ingameerror-iiex-tunneldoor-blastfurnace-refuses] Scrap and pig iron go to the cupola.
- :msg[game:placefailure-iiex-bandnohammer] Hold the hammer in the off hand.
- :msg[bf-info-toline]{0=1 1=8} Line the bare courses round the bore with the trowel.
- :msg[game:ingameerror-iiex-tap-plugneedsrabble] An empty hand cannot open a tap.
- :msg[game:ingameerror-iiex-tapnotenoughclay] Hold :value[TapPlugClayCost] fire clay.
- :msg[bf-info-airstarved] The blower gives too little. Turn it faster and look for a leak.
- :msg[bf-state-banked] No air arrives at all. The furnace cools, and in the end the fire goes out.
- :msg[bf-info-ironatnotch] The iron stood too long and rose to the slag tap. Stop that tap with fire clay and run the iron more often.
- :msg[bf-info-outcokegone] Charge fuel and light it again at an open tap.
- :msg[bf-info-floodedtuyeres] Drain the hearth before you light it again.
:::

:::good
- The outside has to be banded, or the furnace does not form.
- A crowbar takes a band off again.
- Once you can cast, a :item[iiex:cast-tuyere] does the work of a riveted tuyere.
:::
