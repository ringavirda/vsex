---
stages:
  crafting-officetable:
    - Top
    - Candles, optional
  crafting-designtable:
    - Board
    - Candles, optional
---

You draw all your diagrams here, and nearly everything in the ironworks starts with one. You can draw every diagram from the first day. Each one costs one piece of charcoal or coal and one sheet of parchment.

:::build
Craft the office table in the hand grid, place it and add its top. Then put the drawing board on it, with a plank and iron nails and strips in your hotbar. The finished table is two blocks long and two high, so keep the block above its left side free. The candles are only for light, and the table works without them.

The same office table can also be your order ledger, if you put a book on it instead of the board. So you can take the board off and use the table for the other one.

To take the board off again, sneak and right click with an empty hand, away from the candles. Both slots have to be empty.
:::

:::run
::pic{name=window-drawingtable.webp window alt="The Drawing Table window with the blast furnace diagram chosen: charcoal and parchment slots, Draw, the finished diagram, the categories, the list and what the diagram makes"}

1. **Fill it.** Right click the table to open it. Put charcoal or coal in the left slot and parchment in the right. Lignite, bituminous coal and anthracite all work as well as charcoal.
2. **Find the diagram.** Pick a category on the left, or type part of a name in the search field, either the diagram's own or that of a part you need. The search looks through all the categories at once.
3. **Read it.** On the right you see the drawing, what you can make from the diagram and where you make it.

   > Window
   >
   > :msg[designtable-kept]
4. **Draw.** Press Draw and take the diagram from the slot to the right of the button. Diagrams of the same kind stack there.
5. **Light the candles.** Hold right click on them with a lit torch or a firestarter, sneaking or not. Right click them with an empty hand to put them out.
:::

:::wrong
- :msg[game:ingameerror-iiex-officetable-short] Put a plank and iron nails and strips in your hotbar.
- :msg[game:ingameerror-iiex-officetable-blocked] Clear that block and click again.
- :msg[game:ingameerror-iiex-officetable-clear] Take everything out of the slots before you take the board off.
- :msg[game:ingameerror-iiex-designtable-noinputs] One of the two slots is empty. You haven't used anything up.
- :msg[game:ingameerror-iiex-designtable-outputfull] Take the drawings out and press Draw again. You haven't used anything up.
- :msg[game:ingameerror-iiex-designtable-candlesshort] Put 3 candles in one stack and right click again.
:::
