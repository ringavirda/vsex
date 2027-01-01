---
handbook: 04-ledger
read: "b9d5facfa2"
---

A furnace or a machine takes a lot of parts, and each of those has its own materials, so it's hard to keep track of everything you need. The order ledger adds it all up for you. Put in a part, a machine or a diagram, and you'll see every material, tool and job you need, down to the ore you have to dig. You can also write your orders down in its book, and since everyone at the ledger can use it, it's easy to share the work with others. If you'd rather not bother with it now, you can safely skip this page, because nothing else in the mod depends on the ledger.

:::need
- 8 planks
- 2 iron nails and strips
- 1 book
- 1 charcoal or coal for each order you write
:::

:::have
- :pic{block="iiex:crafting-ledger-n"} :item[iiex:crafting-ledger-n]
:::

## Setting up the ledger

:::steps
1. **Crafting the office table.** The ledger is an office table with a book on it, so you first need the table. You can craft it in the hand grid.

   ::grid{recipe=officetable}
2. **Laying the top.** Place the table and give it its top. Put 4 planks of one wood and 1 nails and strips in your hotbar, then right click the table.

   ::pic{name=ledger-02.webp alt="The office table with its top laid"}

   :key[rightmouse]
3. **Laying the book.** To turn the table into an order ledger, right click it with a blank book of any color. Make sure that nobody has written in the book, because one with writing in it won't work.

   ::pic{name=ledger-03.webp alt="The order ledger"}

   :key[rightmouse]
4. **Adding candles, if you like.** You can also put candles on the ledger, though they only give light. Right click it with 3 candles in one stack. To light them, hold right click on them with a lit torch or a firestarter, sneaking or not. To put them out, click them with an empty hand.

   ::pic{name=ledger-04.webp alt="The order ledger with its candles"}

   :key[rightmouse]
:::

You can also move your orders to another table later. Empty the ledger's slots, then sneak and right click it with an empty hand, and you get an order book with the orders in it. You can put it on any other office table with a right click. If you haven't written any orders, you get a plain book back.

## Adding up a bill

Before you start on a build, you'll want to know what it takes. The ledger shows you that as a bill, which is the full list of everything the build needs.

:::steps
5. **Opening the ledger.** Right click the ledger and go to the Bill tab.

   :key[rightmouse]
6. **Putting in what you want.** Put it in the left slot, called Diagram or item. With a diagram you can choose from every product it makes, and with an item only the item itself. You can't order some items directly, and the window then says :msg[ledger-makes-none] If you see that, put in the diagram for that item instead.
7. **Choosing a product.** Pick the product under Makes, set the count with the - and + buttons and press Add. If you want more than one product in the bill, add the others in the same way.

   ::pic{name=ledger-07.webp window alt="The Bill tab with the bedding floor diagram in the left slot and its three products under Makes"}
8. **Reading the list.** To see what you have to get and do, press List. It sorts the bill into groups, one for each shop that does the work. It's best to begin with the group called Stores, because there you'll find the raw goods, which you have to dig, cut or buy. Under Needed once you'll find the tools, which you only have to get one time, because they don't get used up.

   ::pic{name=ledger-08.webp window alt="The bill of one bedding floor in brick: Erecting, then Stores with 7 bricks and 2 mortar, then Needed once"}
9. **Choosing how to make something.** You can make some things in more than one way, such as pig iron from different ores, and the line of such a thing has a button. Click it to switch to the next way, and the ledger adds the bill up again.
10. **Reading the chart.** If you'd also like to see what goes into what, press Chart. It shows the same bill as a drawing, with raw goods on the left and products on the right. Point at an item to highlight what it's made of and what it goes into, and drag to move the chart. If an item has more than one source, you can change it here too by right clicking the item. The chart leaves out tools that don't get used up, so check the list for those.

    ::pic{name=ledger-10.webp window alt="The chart of two plain bearings, raw goods at the left and the bearings at the right"}

    :key[rightmouse]
:::

## Working through an order

Once the bill holds everything you want, you can write it in the book as an order. That way you and the others can tick off the work as you go.

:::steps
11. **Getting something to write with.** You need charcoal or coal to write, so put some in the right slot. Each order you write uses up one piece.
12. **Entering it in the book.** Give the order a title, add a note if you like, and press Enter in book. If you'd rather start over, press Clear to empty your draft.
13. **Finding it again.** You'll find the orders that aren't done yet on the Orders tab, under Open. Select one to see its lines.
14. **Taking an order.** When you're ready to start on an order, press Take, so the others can see it's yours. Anyone at the ledger can take an open order. If you change your mind, press Release to let it go again.
15. **Ticking the lines.** Click a line's box when you've done that line, and click it again if you need to untick it. That way everyone can see how many lines are done and who did them.
16. **Completing it.** Once it's all finished, press Complete, and the order moves to History. If you need the same things again later, you don't have to choose them all once more, because you can press Copy to draft on the old order. Keep in mind that this replaces whatever is in your draft with the products of that order.
:::

:::wrong
- :msg[game:ingameerror-iiex-officetable-writtenbook] This book has writing in it, and you need a blank one.
- :msg[game:ingameerror-iiex-ledger-nomedium] You have nothing to write with, because the right slot is empty. Put a piece of charcoal or coal in it and press Enter in book again.
- :msg[game:ingameerror-iiex-ledger-full] The book already holds :value[MaxOpen] open orders, so you need to complete or remove one first.
- :msg[game:ingameerror-iiex-ledger-manyproducts] You can put up to :value[MaxHeads] different products in one order. If you need more, press Enter in book and start a new order for the rest.
- :msg[game:ingameerror-iiex-ledger-manychoices] An order keeps up to :value[MaxChoices] sources and ways that you've changed. If you need to change more, put some of the products in another order.
- :msg[game:ingameerror-iiex-ledger-notworker] You can only complete an order if you wrote it or took it.
- :msg[game:ingameerror-iiex-ledger-notyours] You can only remove an order if you wrote it, or if you own the land claim the ledger stands on. You can release an order if you wrote it, took it or own the claim. On unclaimed land, anyone can release or remove an order.
:::

:::good
- If you only want to know about one part, you don't need the ledger, because the part's bill is also on its handbook page, under Bill.
- You can put up to :value[MaxCount] of each product in an order.
- The candles are an optional stage, so the block info never lists them.
:::
