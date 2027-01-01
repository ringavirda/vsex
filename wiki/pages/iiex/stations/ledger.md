---
stages:
  crafting-ledger:
    - Book
    - Candles, optional
---

The ledger tells you everything you need for a furnace or a machine before you start. Put in the diagram or the thing itself, and it adds up every part, tool and raw material behind it. It also keeps orders, so that several players can work from one list. You don't need it for anything else, so building one is up to you.

:::build
Craft the office table in the hand grid, place it and add its top. Then put a blank book on it. It's two blocks long, and the candles need the block above its far end, so keep all three blocks clear. The candles are only for light.

To take the book off again, empty the slots, then sneak and right click with an empty hand, away from the candles. If the ledger has orders in it, you get an order book that keeps them. Right click an office table with the order book to bring them back. A ledger with no orders gives you back a blank book.
:::

:::run
### Add up a bill

A bill is the list of everything you need for the things you want to make.

1. **Put in what you want to make.** Right click the ledger to open it. The left slot of the Bill tab takes a diagram or an item. For a diagram, it lists everything you can make from it. For an item, it lists the item itself.
2. **Add the products.** Set the number under Makes and press Add. You can change the diagram and add more, and the draft keeps what's already in it.
3. **Read the bill.** It's sorted by the place where you do the work. Stores is what you have to dig, cut or buy. Needed once is what you use but don't use up.
4. **Choose a way to make it.** If you can make something in more than one way, its line has a button. Each click switches to the next way and adds up the bill again.
5. **Look at the chart, if you like.** Chart shows the same bill as a picture, with raw materials on the left and products on the right. Left click a thing to add it to the draft, right click it to change how it's made, and drag to move around.

### Keep an order

1. **Enter it.** Put charcoal or coal in the right slot, give the order a title and press Enter in book. Each order uses up one piece.
2. **Take it.** On the Orders tab, choose the order and press Take, so the others see who's working on it. Release gives it up again.
3. **Tick it off.** Click the box of a line when that line is done, and again to untick it.
4. **Close it.** Complete moves the order to History, even if some lines aren't ticked. Copy to draft puts its products into your draft again.

To light the candles, hold right click on them with a lit torch or a firestarter, sneaking or not. Right click them with an empty hand to put them out.
:::

:::wrong
- :msg[game:ingameerror-iiex-officetable-writtenbook] The book has writing in it. Use a blank one.
- :msg[game:ingameerror-iiex-officetable-clear] Take everything out of the slots before you take the book off.
- :msg[ledger-makes-none] The ledger doesn't know how to make this item. Put in its diagram.
- :msg[game:ingameerror-iiex-ledger-nomedium] The right slot is empty.
- :msg[game:ingameerror-iiex-ledger-full] The book is full. It holds :value[MaxOpen] open orders.
- :msg[game:ingameerror-iiex-ledger-manyproducts] You can put up to :value[MaxHeads] different products in one order. If you need more, press Enter in book and start a new order for the rest.
- :msg[game:ingameerror-iiex-ledger-manychoices] An order keeps up to :value[MaxChoices] sources and ways that you've changed. If you need to change more, put some of the products in another order.
- :msg[game:ingameerror-iiex-ledger-notworker] You can only do this if you wrote the order or took it. Ask one of those two players to press Complete.
- :msg[game:ingameerror-iiex-ledger-notyours] You can only remove an order if you wrote it or are allowed to build there. To release one, you can also be the player who took it. On land that nobody has claimed, anyone can do both.
- :msg[game:ingameerror-iiex-designtable-candlesshort] Put 3 candles in one stack and right click again.

If you break a ledger with orders in it, they drop in an order book.
:::
