---
handbook: 02-diagrams
read: "deac759140"
---

You already know how to lay a recipe in the hand grid and hit iron on an anvil. A blast furnace needs more than that: it needs a plan. Here you draw your plans on parchment and turn them into real parts, and everything else you build in this mod starts at these two pieces of furniture.

:::need
- 24 planks, 6 of them of one wood
- 6 iron nails and strips
- 2 iron ingots, a hammer and an anvil
- 1 charcoal or coal and 1 parchment for each drawing
:::

:::have
- :pic{block="iiex:crafting-designtable-n"} :item[iiex:crafting-designtable-n]
- :pic{block="iiex:crafting-workbench-n"} :item[iiex:crafting-workbench-n]
:::

## Set up the drawing table

:::steps
1. **Craft the office table.** Lay it out in the hand grid.

   ::grid{recipe=officetable}
2. **Place it and lay the top.** Keep 4 planks of one wood and 1 nails and strips in your hotbar and right click the table.

   ::pic{name=diagrams-02.webp alt="The office table with its top laid"}

   :key[rightmouse]
3. **Lay the board.** Keep the block above the table's left side free. With 1 plank and 1 nails and strips in your hotbar, right click the table with one of them in hand. It is now a drawing table.

   ::pic{name=diagrams-03.webp alt="The drawing table"}

   :key[rightmouse]
4. **Add candles, if you like.** Right click the table with 3 candles in one stack. They give light and nothing else.

   ::pic{name=diagrams-04.webp alt="The drawing table with its candles"}

   :key[rightmouse]
:::

## Draw a diagram

:::steps
5. **Fill the table.** Right click it to open the window. Charcoal or coal goes in the left slot, parchment in the right.

   :key[rightmouse]
6. **Choose a diagram.** Pick a category on the left, or type a name in the search field. The right side shows what the diagram makes. For your first, choose the :item[iiex:diagram-ore-beddingfloor]: you need its floor for [the ore](/current/iiex/guide/orehandling/) soon.
7. **Press Draw.** It takes one charcoal or coal and one parchment. Your diagram waits in the slot to the right of the button.
:::

::pic{name=window-drawingtable.webp window alt="The Drawing Table window with a diagram chosen"}

## Build the vice bench

:::steps
8. **Smith a screw plate.** It takes one iron ingot and serves you for many bolts.

   ::pic{item=iiex:screwplate-iron}
9. **Smith bolt blanks.** The second ingot gives 8 of them.

   ::pic{item=iiex:boltblank}
10. **Cut the threads.** Hold the screw plate in your main hand and the blanks in the off hand, then hold right click. Each blank becomes one :item[iiex:bolt].

    :key[rightmouse]

    ::pic{item=iiex:bolt}
11. **Craft the frame.** Again in the hand grid.

    ::grid{recipe=workbench}
12. **Place it.** It stands two blocks long.

    ::pic{name=diagrams-12.webp alt="The frame of the vice bench"}
13. **Lay the top.** Keep 5 planks and 1 bundle of bolts and nuts in your hotbar and right click the frame. The bench is ready.

    ::pic{name=diagrams-13.webp alt="The vice bench with its top laid"}

    :key[rightmouse]
:::

## Make your first part

Your first part is the bedding floor in planks, where ore and lime are mixed later. Every other part is made the same way.

:::steps
14. **Put the diagram in the bench.** Right click the bench and drop the diagram in its slot. A list shows everything it makes: the floor in brick, the floor in planks and the charging box.

    ::pic{name=diagrams-14.webp window alt="The Vice bench window with the bedding floor diagram in its slot and the three things it makes"}
15. **Choose the floor in planks and lay out the materials.** The grid shows a faint shadow of every item. Lay 6 planks of one wood and 2 iron nails and strips on their shadows.

    ::pic{name=diagrams-15.webp window alt="The floor in timber chosen, the shadows of 6 boards and 2 nails and strips in the grid"}
16. **Work it.** Close the window, take the hammer and hold right click on the bench until the boards are nailed. With a wrong tool nothing is lost: the bench tells you which one it wants.

    ::pic{name=diagrams-16.webp alt="The boards and nails lying on the bench, the hammer in hand"}

    :key[rightmouse]
17. **Take the floor.** It goes straight into your inventory. Keep it until you [mix the burden](/current/iiex/guide/orehandling/).

    ::pic{name=diagrams-17.webp alt="The bedding floor in planks"}
:::

::pic{name=window-vicebench.webp window alt="The Vice bench window with the materials of a riveted tuyere laid out"}

The window here shows another part, the riveted tuyere of the blast furnace: the list on the left, the grid in the middle, the tool on the right.

A part that shows no tool is made with the Craft button. A part with one step goes straight into your inventory, and while you hold on, the bench makes the next one from what is left in the grid. A part with several steps waits on the bench: open the window and take it from the Finished work slot.

The diagram stays in the bench. You draw it once and use it as often as you want.

:::wrong
- :msg[game:ingameerror-iiex-designtable-noinputs] One of the two slots of the table is empty.
- :msg[game:ingameerror-iiex-designtable-outputfull] Take the finished drawing out, then press Draw again.
- :msg[game:ingameerror-iiex-screwplate-noblank] The blanks go in the off hand, the screw plate in the main hand.
- :msg[workbench-outputfull] Open the bench and empty the Finished work slot.
- :msg[workbench-onekind-brick] The grid mixes two kinds of brick. Lay one kind only.
:::

:::good
- Every diagram is open to you from the first table. Nothing has to be unlocked.
- The leg vice on the side of the bench comes later, when you have castings to file. The bench works without it.
:::
