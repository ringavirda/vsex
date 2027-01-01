---
handbook: 02-diagrams
read: "fb9900eb05"
---

To make most parts in this mod, you first need a diagram, which is a drawing of the part on parchment. You draw it at the drawing table and then make the part from it at the vice bench. This page takes you from setting up both to your first part. It's worth getting used to them now, because you'll use them for almost everything else in the mod.

:::need
- 24 planks, 6 of them of the same wood
- 6 iron nails and strips
- 2 iron ingots, a hammer and an anvil
- 1 charcoal or coal and 1 parchment for each drawing
:::

:::have
- :pic{block="iiex:crafting-designtable-n"} :item[iiex:crafting-designtable-n]
- :pic{block="iiex:crafting-workbench-n"} :item[iiex:crafting-workbench-n]
:::

## Setting up the drawing table

:::steps
1. **Crafting the office table.** The drawing table starts out as a plain office table, which you can craft in the hand grid. It's two blocks long, so find a place with enough room for it.

   ::grid{recipe=officetable}
2. **Laying the top.** The table you've placed still needs its top. Put 4 planks of one wood and 1 nails and strips in your hotbar, then right click the table to lay it.

   ::pic{name=diagrams-02.webp alt="The office table with its top laid"}

   :key[rightmouse]
3. **Laying the board.** What turns it into a drawing table is a board on top. The board is two blocks high, so keep the block above the table's left side free. Put 1 plank and 1 nails and strips in your hotbar, then right click the table while holding one of them. If you ever need the board off again, empty the table's slots, then sneak and right click it with an empty hand.

   ::pic{name=diagrams-03.webp alt="The drawing table"}

   :key[rightmouse]
4. **Adding candles, if you like.** You can also put candles on the table, though they only give light. To do that, right click it with 3 candles in one stack.

   ::pic{name=diagrams-04.webp alt="The drawing table with its candles"}

   :key[rightmouse]
:::

## Drawing a diagram

:::steps
5. **Filling the table.** Right click the table to open its window. You need something to draw with and something to draw on, so put charcoal or coal in the left slot and parchment in the right one.

   :key[rightmouse]
6. **Choosing a diagram.** To find the diagram you want, pick a category on the left, or type the name of the diagram or of a part you need in the search field. The right side shows what you can make with it. For your first one, choose the :item[iiex:diagram-ore-beddingfloor], because you'll need the floor it makes for [the ore](/current/iiex/guide/orehandling/) soon.
7. **Drawing it.** Press Draw, and the finished diagram appears in the slot to the right of the button. Each drawing uses up one piece of charcoal or coal and one sheet of parchment.
:::

It works the other way round too. If you know the part but not its diagram, open the part's handbook page, and under Made at you'll see which diagram you need.

::pic{name=window-drawingtable.webp window alt="The Drawing Table window with a diagram chosen"}

## Setting up the vice bench

:::steps
8. **Crafting the frame.** Now that you can draw diagrams, you need a vice bench to use them at. It starts as a frame, which you can craft in the hand grid too.

   ::grid{recipe=workbench}
9. **Placing it.** The bench is two blocks long like the table, so leave as much room for it.

   ::pic{name=diagrams-12.webp alt="The frame of the vice bench"}
10. **Smithing a screw plate.** The frame still needs a top, and that is held on with bolts, which you don't have yet. To cut the threads on them you need a screw plate, so smith one at the anvil from one iron ingot. Keep it afterwards, because it only wears a little each time and you can make many more bolts with it.

    ::pic{item=iiex:screwplate-iron}
11. **Smithing bolt blanks.** The bolts themselves start out as blanks. Smith the second ingot into them, and you get 8.

    ::pic{item=iiex:boltblank}
12. **Cutting the threads.** To turn the blanks into bolts, hold the screw plate in your main hand and the blanks in your off hand, then hold right click. Each blank becomes one :item[iiex:bolt].

    :key[rightmouse]

    ::pic{item=iiex:bolt}
13. **Laying the top.** Now you have everything for the top. Put 5 planks and 1 bundle of bolts and nuts in your hotbar, then right click the frame, and the bench is ready to use.

    ::pic{name=diagrams-13.webp alt="The vice bench with its top laid"}

    :key[rightmouse]
:::

## Making your first part

Now that you have a diagram and a bench, you can make your first part. It's a bedding floor made of planks, the block you'll mix ore and lime on later. You make every other part in the same way, so this is a good one to learn on.

:::steps
14. **Putting the diagram in the bench.** Right click the bench and drop the diagram in its slot. You'll see a list of everything you can make from it, which here is the floor in brick, the floor in planks and the charging box.

    ::pic{name=diagrams-14.webp window alt="The Vice bench window with the bedding floor diagram in its slot and the three things it makes"}
15. **Laying out the materials.** Choose the floor in planks from the list. The grid then shows a faint shadow of each item in the place where it goes, so all you have to do is lay 6 planks of one wood and 2 iron nails and strips on their shadows.

    ::pic{name=diagrams-15.webp window alt="The floor in timber chosen, the shadows of 6 boards and 2 nails and strips in the grid"}
16. **Working it.** With everything laid out, close the window, take the hammer and hold right click on the bench until the boards are nailed together. Don't worry about holding the wrong tool: you lose nothing, and the bench tells you which one to use. If a part takes several steps, the bench names the next one each time.

    ::pic{name=diagrams-16.webp alt="The boards and nails lying on the bench, the hammer in hand"}

    :key[rightmouse]
17. **Taking the floor.** The finished floor goes straight into your inventory. Keep it until you [mix the burden](/current/iiex/guide/orehandling/), the ore and lime mixture for the blast furnace.

    ::pic{name=diagrams-17.webp alt="The bedding floor in planks"}
:::

::pic{name=window-vicebench.webp window alt="The Vice bench window with the materials of a riveted tuyere laid out"}

To see how the window looks with a bigger part, here is the riveted tuyere of the blast furnace. The list is on the left, the grid is in the middle and the tool is on the right.

Not every part works quite like the floor. If a part shows no tool, you don't have to work it at all, and you can just press the Craft button to make it. How you get the finished part depends on its steps. A part with one step or none goes straight into your inventory, and if you worked it with a tool and keep holding right click, the bench makes the next one from what's left in the grid. A part with several steps stays on the bench when it's done, so don't forget to take it from the Finished work slot in the window before you start the next one.

The diagram stays in the bench and doesn't get used up, so you only have to draw it once.

:::wrong
- :msg[game:ingameerror-iiex-designtable-noinputs] One of the table's two slots is empty. You need both charcoal or coal and parchment to draw.
- :msg[game:ingameerror-iiex-designtable-outputfull] There's still a finished drawing in the table. Take it out, then press Draw again.
- :msg[game:ingameerror-iiex-screwplate-noblank] The screw plate has nothing to cut. Hold the blanks in your off hand and the screw plate in your main hand.
- :msg[workbench-outputfull] The last part you made is still on the bench. Open the bench and empty the Finished work slot.
- :msg[workbench-onekind-brick] You have two kinds of brick in the grid, and a part can only be made of one. Swap the odd ones out. It's the same with wood and metal.
:::

:::good
- You can draw every diagram from the start, because there's nothing to unlock.
- You don't need the leg vice on the side of the bench yet. It comes later, when you have [castings to file](/current/iiex/guide/fitting/), and until then the bench works without it.
:::
