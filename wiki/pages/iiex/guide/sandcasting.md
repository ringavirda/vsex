---
handbook: 09-sandcasting
read: bb83f26c40
---

In vanilla you pour a crucible into a clay mold, one tool head at a time. Here the iron comes by the hundreds of units, from a furnace's tap, and runs into hollows you cut in damp sand. A sand bed turns it into pigs, and a flask with a wooden pattern turns it into the parts of your machines.

:::need
- 24 sand and the sand casting bed diagram for the bed
- The flask diagram, 4 planks, 1 iron nails and strips, 1 sand and 1 fire clay for a small flask
- Sand and blue clay for green sand
- Planks and resin or beeswax for pattern boards, and a knife
- A canal of :item[iiex:molten-canal-straight-fire-ns] from the blast furnace for pigs, and from the cupola for parts, with iron in the hearth
:::

:::have
- :pic{block="iiex:casting-sandbed-n"} :item[iiex:casting-sandbed-n]
- :pic{item="iiex:pig"} :item[iiex:pig]
- :pic{block="iiex:casting-smallflask-n"} :item[iiex:casting-smallflask-n]
- :pic{name=floorflask.webp alt="The floor flask"} :item[iiex:casting-floorflask-floor-n]
- :pic{name=pitflask.webp alt="The pit flask"} :item[iiex:casting-floorflask-pit-n]
- :pic{name=longflask.webp alt="The long flask"} :item[iiex:casting-longflask-fire-n]
- :pic{item="iiex:cast-shankladle"} :item[iiex:cast-shankladle]
:::

## Cast pigs in the sand bed

:::steps
1. **Dig the pit.** Four blocks by six and one deep, with solid ground under every cell and a solid block along every side. On flat ground you can wall it in instead: such a bed stands level with the start of the canal and needs no slope.

   ::pic{name=sandcasting-01.webp alt="The pit of the sand bed, four blocks by six and one deep"}
2. **Bring the canal in.** Iron enters at one corner only. Stand outside a short wall and face the pit: the canal comes through that wall at its left end, in line with the pit's left edge. Lay that canal piece first.

   ::schematic{layout="casting/sandbed-canal" views="plan" title="The canal and the pit" names="1=Where the iron enters; 2=Main channel; 3=The five rows; 4=Solid block round the pit; 5=Canal" caption="The pit from above. Stand at the foot of the plan. The whole may be turned to any side."}

   ::pic{name=sandcasting-02.webp alt="The pit walled in on flat ground with the canal coming through the near wall at its left end"}
3. **Lay the bed.** From the same spot, hold the :item[iiex:diagram-molten-sandbed] in your main hand and 24 sand in the off hand, and right click the floor of the pit. Red cells show what breaks the pit.

   :key[rightmouse]

   ::pic{name=sandcasting-03.webp alt="The preview of the sand bed in the walled pit, aimed at the pit floor"}
4. **Carve the channels.** Right click the main channel to cut it, then each row beside it. Iron runs only into what you have carved, so carve as many rows as you mean to fill.

   :key[rightmouse]

   ::pic{name=sandcasting-04.webp alt="The sand bed with its main channel and first rows carved"}
5. **Pour.** Open the furnace's tap and let the iron run down the canal into the bed.

   ::pic{name=sandcasting-05.webp alt="Iron running down the canal into the main channel of the sand bed"}
6. **Collect the pigs.** When a row has set, right click it. Its pigs go to your inventory and the row turns back to plain sand: carve it again for the next run. Cast pigs while the furnace has iron to spare and stockpile them: the cupola remelts them for your parts.

   :key[rightmouse]

   ::pic{name=sandcasting-06.webp alt="The sand bed with pigs set in its rows and the count ready to collect"}
:::

## Make a flask and a pattern

:::steps
7. **Make the small flask.** Put the :item[iiex:diagram-molten-smallflask] in the vice bench, lay out the planks, nails and strips, sand and fire clay, and work it with a hammer.

   ::pic{name=sandcasting-07.webp alt="The vice bench window with the flask diagram, four boards, nails and strips, sand and fire clay"}
8. **Mix green sand.** 8 sand round 1 blue clay in the hand grid give 8 green sand.

   ::grid{recipe=greensand}
9. **Make pattern boards.** 4 planks and 1 resin or beeswax in the hand grid give 4 boards.

   ::grid{recipe=patternboard pick=1}
10. **Cut your first pattern.** Put the :item[iiex:diagram-shankladle] in the vice bench and choose the :item[iiex:pattern-castshankladle]. Lay the pattern boards on their shadows and work them with a knife. The pattern's tooltip names the flask it goes in, the metals it takes and how hot the metal has to be.

    ::pic{item=iiex:pattern-castshankladle}
:::

## Cast a part in the flask

:::steps
11. **Set the flask.** Place it with its spout to the end of a canal.

    ::pic{name=sandcasting-11.webp alt="The empty small flask with its spout to the end of a canal"}
12. **Ram it.** Right click the flask with green sand.

    :key[rightmouse]

    ::pic{name=sandcasting-12.webp alt="The small flask rammed with green sand"}
13. **Press the pattern.** Right click the rammed flask with the pattern. Look at the flask: it says how many units fill the impression. Have more than that in the cupola before you open the tap.

    :key[rightmouse]

    ::pic{name=sandcasting-13.webp alt="The small flask with the pattern pressed in and the units that fill it"}
14. **Pour in one run.** Open the tap and let the flask fill without a pause. A feed that stops for a few seconds leaves a cold shut, and the pieces of that cast come out as scrap. To pour by hand, hold right click with a filled ladle or crucible on the spout or on a pressed piece.

    ::pic{name=sandcasting-14.webp alt="Iron running down the canal into the small flask"}
15. **Shake it out.** Wait until the metal has set, at 700 C for cast iron and below 345 C for pig iron, then right click the flask with an empty hand. The casting goes to your inventory, and the sand stays rammed for the next pattern.

    :key[rightmouse]

    ::pic{name=sandcasting-15.webp alt="The small flask full, its cast hardened"}
:::

Pour your parts from [the cupola](/current/iiex/guide/cupola/). Shafts, gear blanks, coupling boxes, pulleys and roller blanks take cast iron only, and the brass bush blank takes brass. Every other iron pattern takes pig iron too, so the blast furnace can also pour a big plain piece straight. Another metal comes back as its own bits: nothing is lost but the work. Scrap comes back as metal bits as well, and the cupola melts the iron ones again.

## The floor flask and the pit flask

:::steps
16. **Dig the pit.** Two blocks by two: one deep for the floor flask, which casts plates and gears, three deep for the pit flask, which casts shafts, columns and pipes. Bring the canal to the top course of the pit first, and the flask turns to it.

    ::pic{name=sandcasting-16.webp alt="The pit of the floor flask with the canal at its top course"}
17. **Lay the flask.** Hold the :item[iiex:diagram-molten-smallflask] in your main hand and sand in the off hand, and right click the floor of the pit. The floor flask takes 2 sand, the pit flask 4.

    :key[rightmouse]

    ::pic{name=sandcasting-17.webp alt="The preview of the floor flask in its pit"}
18. **Ram, press and pour** as in the small flask. Where a pattern makes several pieces, press it once for each.

    ::pic{name=sandcasting-18.webp alt="The floor flask with its two plates cast"}
:::

## Cores for hollow parts

:::steps
19. **Make the core box.** It is cut at the vice bench from pattern boards, on the diagram of the part.
20. **Make the core.** Put the core box and 1 green sand in the hand grid. The box stays with you.
21. **Let it dry.** A green core turns into a dry one after a day.
22. **Set the core.** Press the pattern into the pit flask, then right click the flask with the dry core. A piece cast without its core comes out as scrap.

    :key[rightmouse]

    ::pic{name=sandcasting-22.webp alt="The pit flask with a column base pressed and its core set"}
:::

## The long flask

:::steps
23. **Draw the two diagrams.** The long flask is built from castings: the :item[iiex:diagram-item-longflaskdrag] and the :item[iiex:diagram-item-longflaskcope] give their patterns. Cast the drag's pieces in the floor flask.
24. **Lay the drag.** Dig a pit two blocks by five and one deep, and bring the canal to one of its short ends first, in the same course as the pit. Stand at that end, lay the pit with the flask diagram and sand like the floor flask, then build it up with the bars, the sides and the ends.

    ::pic{name=sandcasting-24.webp alt="The drag of the long flask in its pit"}
25. **Hang the cope.** Once the drag stands, cast the long sides of the cope in it, then pay the cope's castings and its bolts and rod to the flask.

    ::pic{name=sandcasting-25.webp alt="The cope hung on the long flask and thrown back"}
26. **Close it over a closed pattern.** Ram the drag, press the pattern and set its dry core if it has one. Right click the cope to close it, ram it with green sand, and drive both wedges with a hammer. A closed pattern is fed only from the end where you stood when laying the flask, where a ladle or crucible pours into the pouring box, and each cast uses up the green sand in the cope.

    :key[rightmouse]

    ::pic{name=sandcasting-26.webp alt="The cope shut on the long flask, rammed and wedged, with the block info reading ready to pour"}
27. **Open it.** When cast iron has cooled below 360 C, or pig iron below 345 C, knock the wedges out with the hammer, lift the cope and shake the casting out with an empty hand.

    ::pic{name=sandcasting-27.webp alt="The long flask opened, the cope thrown back and the cold casting lying in the drag"}
:::

Two sand beds in their pits, one for iron and one for slag, are on the page of [the blast furnace plant](/current/iiex/Blast-furnace-plant/).

:::wrong
- :msg[game:placefailure-iiex-castingbed-needpit] Measure the pit again and close every side with a solid block.
- :msg[game:placefailure-iiex-flaskpit-badpit] A flask's pit has a hole under it or an open side. Fill the red cells.
- :msg[game:ingameerror-iiex-castingbed-alreadycarved] The row is cut already. Pour, or collect what has set in it.
- :msg[game:ingameerror-iiex-castingbed-toohot] The iron in that row is still soft. Wait until it is below 345 C.
- :msg[game:ingameerror-iiex-longflask-lifthot] The iron in the long flask is still liquid. Wait until it is below 360 C for cast iron, 345 C for pig iron.
- :msg[game:ingameerror-iiex-flask-greencore] Wait until the core has dried.
- :msg[game:ingameerror-exlib-sandstation-wrongmetal] Shake the cast out for its bits, and pour a metal the pattern's tooltip names.
- :msg[game:ingameerror-iiex-longflask-needscope] Hang the cope on the long flask first.
- :msg[game:ingameerror-iiex-longflask-copeblocked] Clear the blocks above and beside the flask.
- :msg[game:ingameerror-iiex-longflask-wedged] Knock both wedges out with a hammer.
- :msg[iiex:longflask-cope-runout] The cope was not rammed or wedged when the iron came. Ram and wedge it before you open the tap.
:::

:::good
- The tooltip of every pattern names its flask and its metals, and a flask that cannot take it tells you which one can.
- Iron that cools on a long canal spoils the casting: keep the canal from furnace to flask short.
:::
