---
stages:
  crafting-officetable:
    - Top
    - Candles, optional
  crafting-designtable:
    - Board
    - Candles, optional
---

Every part of your ironworks begins here, as a drawing on parchment. All diagrams are open to you from the first day, and each one costs only a piece of charcoal or coal and a sheet of parchment.

:::build
Craft the office table in the hand grid, place it and give it a top. Then lay the drawing board on it, with a plank and nails and strips on your hotbar. The finished table stands two blocks long and two high, so keep the block above its left side free. The candles are only for light: the table works without them.

Sneak and right click with an empty hand, away from the candles, to take the board off again. Both slots have to be empty.
:::

:::run
::pic{name=window-drawingtable.webp window alt="The Drawing Table window with the blast furnace diagram chosen: charcoal and parchment slots, Draw, the finished diagram, the categories, the list and what the diagram makes"}

1. **Fill it.** Right click the table to open it. Charcoal or coal goes in the left slot, parchment in the right. Lignite, bituminous coal and anthracite all draw as well as charcoal.
2. **Find the diagram.** Pick a category on the left, or type a part of its name in the search field. The search looks through all categories at once.
3. **Read it.** The right side shows the drawing, what the diagram makes and where you make it.

   > Window
   >
   > :msg[designtable-kept]
4. **Draw.** Press Draw and take the diagram from the slot to the right of the button. Drawings of one kind stack there.
5. **Light the candles.** Hold right click on them with a lit torch or a firestarter, sneaking or not. An empty hand puts them out.
:::

:::wrong
- :msg[game:ingameerror-iiex-officetable-short] Put a plank and iron nails and strips on your hotbar.
- :msg[game:ingameerror-iiex-officetable-blocked] Clear that block and click again.
- :msg[game:ingameerror-iiex-officetable-clear] Take everything out of the slots before you take the board off.
- :msg[game:ingameerror-iiex-designtable-noinputs] One of the two slots is empty. Nothing is used up.
- :msg[game:ingameerror-iiex-designtable-outputfull] Take the drawings out and press Draw again. Nothing is used up.
- :msg[game:ingameerror-iiex-designtable-candlesshort] Put 3 candles in one stack and right click again.
:::
