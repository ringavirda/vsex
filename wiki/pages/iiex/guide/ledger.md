---
handbook: 04-ledger
read: "0407d230f0"
---

A blast furnace takes a lot of stone, brick and iron, and a machine takes parts that take parts of their own. The order ledger adds it all up for you. Put in a part, a machine or a diagram and it lists every material, tool and job behind it, down to the ore you have to dig. It also keeps orders in its book for everyone who works at it. You can do without it: nothing else waits for it.

:::need
- 8 planks
- 2 iron nails and strips
- 1 book
- 1 charcoal or coal for each order you write
:::

:::have
- :pic{block="iiex:crafting-ledger-n"} :item[iiex:crafting-ledger-n]
:::

## Set up the ledger

:::steps
1. **Craft the office table.** Lay it out in the hand grid.

   ::grid{recipe=officetable}
2. **Place it and lay the top.** Keep 4 planks of one wood and 1 nails and strips in your hotbar and right click the table.

   ::pic{name=ledger-02.webp alt="The office table with its top laid"}

   :key[rightmouse]
3. **Lay the book.** Right click the table with a blank book in hand, of any colour. It is now an order ledger. To move your orders, sneak and right click with an empty hand: the ledger gives an order book, and an office table takes it back.

   ::pic{name=ledger-03.webp alt="The order ledger"}

   :key[rightmouse]
4. **Add candles, if you like.** Right click the ledger with 3 candles in one stack. They give light and nothing else. Hold right click on them with a lit torch or a firestarter, sneaking or not, to light them, and click them with an empty hand to put them out.

   ::pic{name=ledger-04.webp alt="The order ledger with its candles"}

   :key[rightmouse]
:::

## Add up a bill

:::steps
5. **Open it.** Right click the ledger and go to the Bill tab.

   :key[rightmouse]
6. **Put in what you want.** The left slot, Diagram or item, takes it. A diagram lists every product it makes, an item lists itself. If the window says :msg[ledger-makes-none] Put in the diagram the thing is drawn on instead.
7. **Choose a product.** Pick it under Makes, set the count with the - and + buttons and press Add. Add more products the same way.

   ::pic{name=ledger-07.webp window alt="The Bill tab with the bedding floor diagram in the left slot and its three products under Makes"}
8. **Read the list.** List shows the bill in groups, one for each shop that does the work. Raw goods stand under Stores: that is what you have to dig, cut or buy. Tools that are not used up stand under Needed once.

   ::pic{name=ledger-08.webp window alt="The bill of one bedding floor in brick: Erecting, then Stores with 7 bricks and 2 mortar, then Needed once"}
9. **Pick a way, if there is one.** A line that can be made in more than one way carries a button. Click it to take the next way, and the bill is added up again.
10. **Read the chart.** Chart draws the same bill with raw goods at the left and products at the right. Point at a thing to light what it is made of and what it goes into, and drag to move the chart. Right click a line with more than one source to change the source. Tools that are not used up are left out of the chart; the list has them.

    ::pic{name=ledger-10.webp window alt="The chart of two plain bearings, raw goods at the left and the bearings at the right"}

    :key[rightmouse]
:::

## Keep an order

:::steps
11. **Fill the right slot.** Charcoal or coal goes in it. Each order you write takes one piece.
12. **Enter it in the book.** Give the order a title, and a note if you like, and press Enter in book. Clear empties your draft.
13. **Find it.** On the Orders tab, open orders stand under Open. Select one to see its lines.
14. **Take it.** Press Take to claim the order, Release to let it go. Anyone at the ledger can take an open order.
15. **Tick the lines.** Click the box of a line when it is done. The order shows how many are done and by whom. Click it again to untick it.
16. **Complete it.** Press Complete, and the order moves to History. Copy to draft puts the products of an old order into your draft, in place of the ones it holds.
:::

:::wrong
- :msg[game:ingameerror-iiex-officetable-writtenbook] A book with writing in it is not taken.
- :msg[game:ingameerror-iiex-ledger-nomedium] The right slot is empty. Put a piece of charcoal or coal in it and press Enter in book again.
- :msg[game:ingameerror-iiex-ledger-full] The book holds :value[MaxOpen] open orders. Complete or remove one first.
- :msg[game:ingameerror-iiex-ledger-notworker] Only the player who wrote the order, or the one who took it, can complete it.
- :msg[game:ingameerror-iiex-ledger-notyours] Only the player who wrote the order, or the owner of the land claim the ledger stands on, can remove it. To release an order you must have written it, taken it or own the claim. On land no one has claimed, anyone can release or remove an order.
:::

:::good
- The bill of a single part is also on the part's own handbook page, under Bill.
- An order can hold up to :value[MaxCount] of each product.
- The candles are an optional stage: the block info never asks for them.
:::
