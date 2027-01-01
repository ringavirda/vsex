---
handbook: 09-sandcasting
read: "3ab54d7f07"
---

You can pour copper and bronze into clay moulds, but liquid iron would shatter a clay tool mould, and there's no clay mould for a machine part anyway. That's why you need sand casting for iron: you press a shape into damp sand, let the iron run in and take the part out when it has set. There are two ways to do it, for two different jobs. In a sand bed you cast pigs, which are plain bars of iron you store and melt again later. In a flask, which is a box of sand, you cast machine parts from wooden patterns.

:::need
- 24 sand and the sand casting bed diagram for the bed
- The flask diagram, 4 planks, 1 iron nails and strips, 1 sand and 1 fire clay for a small flask
- Sand and blue clay for green sand
- Planks and resin or beeswax for pattern boards, and a knife
- A canal of :item[iiex:molten-canal-straight-fire-ns] with iron in the hearth to fill it. Run it from the blast furnace for pigs, and from the cupola for parts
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

## Casting pigs in the sand bed

A blast furnace keeps making iron whether you need a part or not, so the first thing you need is somewhere to run it. That's what the sand bed is for.

:::steps
1. **Digging the pit.** The sand bed lies in a pit four blocks by six and one deep. The iron mustn't find a way out, so every block of the floor has to be solid ground, and every side needs a solid block along it. If your ground is flat, you can build walls round the bed instead of digging. That also puts the bed level with the start of the canal, so you don't need a slope.

   ::pic{name=sandcasting-01.webp alt="The pit of the sand bed, four blocks by six and one deep"}
2. **Bringing the canal in.** The iron can only enter the bed at one corner, so it's best to find that corner before you lay any sand. Stand outside one of the short walls and face the pit. The canal has to come through that wall at its left end, in line with the pit's left edge. Lay that piece of canal first.

   ::schematic{layout="casting/sandbed-canal" views="plan" title="The canal and the pit" names="1=Where the iron enters; 2=Main channel; 3=The five rows; 4=Solid block round the pit; 5=Canal" caption="The pit from above. Stand at the foot of the plan. The whole may be turned to any side."}

   ::pic{name=sandcasting-02.webp alt="The pit walled in on flat ground with the canal coming through the near wall at its left end"}
3. **Laying the bed.** Now stay where you are, because you lay the bed from that same side. Hold the :item[iiex:diagram-molten-sandbed] in your main hand and 24 sand in your off hand, then right click the floor of the pit. If something's wrong with the pit, the blocks that cause the problem show in red.

   :key[rightmouse]

   ::pic{name=sandcasting-03.webp alt="The preview of the sand bed in the walled pit, aimed at the pit floor"}
4. **Carving the channels.** The bed is plain sand at first, and the iron only runs into what you've carved. Right click the main channel to cut it, then right click each row beside it that you want to fill. If you expect little iron, a few rows are enough.

   :key[rightmouse]

   ::pic{name=sandcasting-04.webp alt="The sand bed with its main channel and first rows carved"}
5. **Pouring.** With the rows carved, open the furnace's tap. The iron runs down the canal, into the main channel and from there into the rows.

   ::pic{name=sandcasting-05.webp alt="Iron running down the canal into the main channel of the sand bed"}
6. **Collecting the pigs.** When a row has set, right click it, and the pigs go into your inventory. The row turns back to plain sand, so you need to carve it again before the next pour. It's worth casting pigs whenever the furnace has iron to spare and storing them, because later you'll melt them in the cupola to make parts.

   :key[rightmouse]

   ::pic{name=sandcasting-06.webp alt="The sand bed with pigs set in its rows and the count ready to collect"}
:::

## Getting a flask ready

:::steps
7. **Making the small flask.** Pigs all have the same shape, but a machine part needs a mould of its own, and you make that in a flask. The small one is the easiest to start with. Put the :item[iiex:diagram-molten-smallflask] in the vice bench, lay out the planks, nails and strips, sand and fire clay, and work them with a hammer.

   ::pic{name=sandcasting-07.webp alt="The vice bench window with the flask diagram, four boards, nails and strips, sand and fire clay"}
8. **Setting the flask.** The metal enters the flask through its spout, so place the flask with the spout facing the end of a canal.

   ::pic{name=sandcasting-11.webp alt="The empty small flask with its spout to the end of a canal"}
9. **Mixing green sand.** Dry sand won't hold the shape of a part, so for casting you need green sand, which is damp and has clay in it. Put 8 sand around 1 blue clay in the hand grid, and you get 8 green sand.

   ::grid{recipe=greensand}
10. **Ramming the sand.** You can only press a shape into a full flask, so right click the flask with green sand to pack it full, which is called ramming.

    :key[rightmouse]

    ::pic{name=sandcasting-12.webp alt="The small flask rammed with green sand"}
:::

## Making a pattern

:::steps
11. **Making pattern boards.** The shape in the sand comes from a wooden pattern, and for that you first need boards. Put 4 planks and 1 resin or beeswax in the hand grid to get 4 of them.

    ::grid{recipe=patternboard pick=1}
12. **Cutting your first pattern.** A pattern is a wooden copy of the part, which you press into the sand to leave its shape. A good first one is the bowl of the shank ladle. Put the :item[iiex:diagram-shankladle] in the vice bench and choose the :item[iiex:pattern-castshankladle]. Then lay the pattern boards on their shadows and work them with a knife.

    ::pic{item=iiex:pattern-castshankladle}
:::

## Which iron to pour

Before you pour, look at the pattern's tooltip: it tells you which flask it fits, which metals you can pour and how hot the metal has to be. The metal matters because there are two kinds of iron. The blast furnace gives you pig iron, and [the cupola](/current/iiex/guide/cupola/) turns that into cast iron.

For most parts it's best to pour from the cupola, because some patterns won't take pig iron. Shafts, gear blanks, pulleys, which are the wheels a belt runs on, the coupling boxes that join shafts, and the roller blanks of the rolling mill have to be cast iron. Every other iron pattern also takes pig iron, so you can pour a big plain piece straight from the blast furnace. The one exception is the brass bush blank, for the smooth ring a shaft turns in, which has to be brass.

## Casting a part in the flask

:::steps
13. **Pressing the pattern.** Right click the packed flask with the pattern, and its shape stays in the sand. When you look at the flask now, you'll see how many units it needs. Have more than that in the cupola before you open the tap, or you may run out partway.

    :key[rightmouse]

    ::pic{name=sandcasting-13.webp alt="The small flask with the pattern pressed in and the units that fill it"}
14. **Pouring in one run.** Open the tap and let the flask fill without a break. If the metal stops for more than a few seconds, the piece that was filling comes out as scrap, which the game calls a cold shut. If you have no canal there, you can also pour by hand: hold right click with a filled ladle or crucible on the spout or on a pressed piece.

    ::pic{name=sandcasting-14.webp alt="Iron running down the canal into the small flask"}
15. **Shaking it out.** You can take the part out once the metal has set. Cast iron has to cool to 700 C for that, and pig iron to below 345 C. Then right click the flask with an empty hand, and the casting goes into your inventory. The sand stays in the flask, so you can press the next pattern right away.

    :key[rightmouse]

    ::pic{name=sandcasting-15.webp alt="The small flask full, its cast hardened"}
:::

If you pour the wrong metal, don't worry: you get it back as metal bits, so you only lose the work. Scrap castings also come back as bits, and you can melt the iron ones again in the cupola.

## The floor flask and the pit flask

Sooner or later you'll need a part that is too big for the small flask. For those there are two larger flasks, which you lay in a pit in the ground.

:::steps
16. **Digging the pit.** Which flask you get depends on how deep you dig. Both need a pit two blocks by two. If you want plates and gears, make it one deep for the floor flask. If you want shafts, columns and pipes, make it three deep for the pit flask. Then bring the canal to the top layer of the pit before you lay the flask, because the flask turns to face it.

    ::pic{name=sandcasting-16.webp alt="The pit of the floor flask with the canal at its top course"}
17. **Laying the flask.** You use the same diagram as for the small flask. Hold the :item[iiex:diagram-molten-smallflask] in your main hand and sand in your off hand, then right click the floor of the pit. The floor flask uses 2 sand and the pit flask uses 4.

    :key[rightmouse]

    ::pic{name=sandcasting-17.webp alt="The preview of the floor flask in its pit"}
18. **Ramming, pressing and pouring.** From here on you work in the same way as with the small flask. The one difference is that some patterns make several pieces in one pour. With such a pattern, press it once for each piece you want.

    ::pic{name=sandcasting-18.webp alt="The floor flask with its two plates cast"}
:::

## Making cores for hollow parts

Some parts, such as pipes, have to be hollow, and a pattern alone can't give you that. For those you need a core, a piece of dried sand that you put inside the mould. The metal can't fill the space it takes up, so the part comes out hollow.

:::steps
19. **Making the core box.** To shape a core you need a mould of its own, called a core box. Cut it at the vice bench from pattern boards, using the diagram of the part.
20. **Making the core.** Put the core box and 1 green sand in the hand grid. You keep the box, so you can make as many cores with it as you like.
21. **Letting it dry.** You can't use a new core yet, because it's still damp, which the game calls green. It dries in a day, so it's worth making your cores a day before you want to cast.
22. **Setting the core.** Press the pattern into the pit flask, then right click the flask with the dry core. Check that it's in before you pour, because if you forget it, the piece comes out as scrap.

    :key[rightmouse]

    ::pic{name=sandcasting-22.webp alt="The pit flask with a column base pressed and its core set"}
:::

## Building and using the long flask

For the biggest castings you need the long flask. It has two halves: the lower box is called the drag, and the lid is called the cope. You can cast many parts in the drag alone, but for parts that are shaped on both sides you need the cope as well.

:::steps
23. **Cutting the patterns of the drag.** The long flask is itself built from castings, so you have some casting to do before you can lay it. The patterns for both halves are on the :item[iiex:diagram-molten-smallflask] you already have. Start with the drag, and cast its pieces in the floor flask.
24. **Laying the drag.** Dig a pit two blocks by five and one deep, and bring the canal to one of its short ends, at the same depth as the pit. Then stand at that end and right click the floor of the pit with the flask diagram and sand, as you did for the floor flask. Once the drag is down, build it up with the bars, the sides and the ends you've cast.

    ::pic{name=sandcasting-24.webp alt="The drag of the long flask in its pit"}
25. **Hanging the cope.** You pour the long sides of the cope in the long flask itself, so finish the drag first and cast them there. Then add the cope's castings, bolts and rod to the flask.

    ::pic{name=sandcasting-25.webp alt="The cope hung on the long flask and thrown back"}
26. **Casting under the cope.** Some patterns need the lid shut, and the game calls these closed patterns. For one of these, pack the drag with green sand, press the pattern and set its dry core if it has one. Then right click the cope to close it, pack that with green sand too, and drive in both wedges with a hammer, because without them the iron runs out.

    With the cope closed, metal can only go in at one end, the one where you stood when you laid the flask. If you use a ladle or crucible, pour into the pouring box there. Each casting uses up the green sand in the cope, so have more ready for the next one.

    :key[rightmouse]

    ::pic{name=sandcasting-26.webp alt="The cope shut on the long flask, rammed and wedged, with the block info reading ready to pour"}
27. **Opening the flask.** A big casting needs time to cool, so wait until cast iron is below 360 C, or pig iron below 345 C. Then you can knock out the wedges with the hammer, lift the cope and take the casting out with an empty hand.

    ::pic{name=sandcasting-27.webp alt="The long flask opened, the cope thrown back and the cold casting lying in the drag"}
:::

:::wrong
- :msg[game:placefailure-iiex-castingbed-needpit] The pit has the wrong size or an open side. Measure it again and close every side with a solid block.
- :msg[game:placefailure-iiex-flaskpit-badpit] The flask's pit has a hole under it or an open side. Fill the red blocks.
- :msg[game:ingameerror-iiex-castingbed-alreadycarved] You've already cut this row, so you can pour into it. If there's metal in it, collect what has set.
- :msg[game:ingameerror-iiex-castingbed-toohot] The iron in that row is still soft. Wait until it's below 345 C.
- :msg[game:ingameerror-iiex-longflask-lifthot] The metal in the long flask is still too hot. Wait until it's below 360 C for cast iron or 345 C for pig iron.
- :msg[game:ingameerror-iiex-flask-greencore] The core is still damp. Wait until it has dried, which takes a day.
- :msg[game:ingameerror-exlib-sandstation-wrongmetal] This pattern doesn't take the metal you poured. Shake the casting out to get the bits back, then pour a metal that the pattern's tooltip names.
- :msg[game:ingameerror-iiex-longflask-needscope] This is a closed pattern, so you need to hang the cope on the long flask first.
- :msg[game:ingameerror-iiex-longflask-copeblocked] The cope needs room to swing. Clear the blocks above and beside the flask.
- :msg[game:ingameerror-iiex-longflask-wedged] The wedges still hold the cope shut. Knock both out with a hammer.
- :msg[iiex:longflask-cope-runout] A wedge was missing when the iron came in. Pack the cope and drive in both wedges before you open the tap.
:::

:::good
- If you aren't sure where a pattern goes, look at its tooltip, which names its flask and its metals. You can't spoil anything by trying it in the wrong flask, because the flask just tells you which one it needs.
- Iron cools as it runs, and iron that's too cold spoils the casting. That's why it's best to keep the canal from the furnace to the flask short.
:::
