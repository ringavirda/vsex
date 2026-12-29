---
stages:
  crafting-ledger:
    - Book
    - Candles, optional
---

Before you start on a furnace or a machine, ask the ledger what it takes. Put in the diagram or the thing itself, and it adds up every part, tool and raw good behind it. It also keeps orders, so that several players can work through one list. Nothing in the ironworks waits for it.

:::build
Craft the office table in the hand grid, place it and give it a top. Then set a blank book on it. It stands two blocks long, and the candles need the block above its far end, so keep all three clear. The candles are only for light.

Sneak and right click with an empty hand, away from the candles, to take the book off again, once the slots are empty. A ledger with orders gives an order book, which keeps them: right click an office table with it and they are back. A ledger with none gives back a blank book.
:::

:::run
### Add up a bill

1. **Put in what you want.** Right click the ledger to open it. The left slot of the Bill tab takes a diagram or an item. A diagram lists every product it makes, an item lists itself.
2. **Add the products.** Set the count under Makes and press Add. You can change the diagram and add more: the draft keeps what is in it.
3. **Read the bill.** It is sorted by the shop that does the work. Stores is what you have to dig, cut or buy. Needed once is what you use but do not use up.
4. **Choose a way.** A line that can be made in more than one way has a button. Each click takes the next way and adds the bill up again.
5. **Look at the chart, if you like.** Chart draws the same bill as a picture, raw goods at the left and products at the right. Left click a thing to add it to the draft, right click it to change its source, and drag to move about.

### Keep an order

1. **Enter it.** Put charcoal or coal in the right slot, give the order a title and press Enter in book. Each order uses up one piece.
2. **Take it.** On the Orders tab, choose the order and press Take, so that the others see who works on it. Release gives it up again.
3. **Tick it off.** Click the box of a line when that line is done, and again to untick it.
4. **Close it.** Complete moves the order to History, whether or not every line is ticked. Copy to draft puts its products into your draft again.

Light the candles by holding right click on them with a lit torch or a firestarter, sneaking or not. An empty hand puts them out.
:::

:::wrong
- :msg[game:ingameerror-iiex-officetable-writtenbook] A book with writing in it is not taken.
- :msg[game:ingameerror-iiex-officetable-clear] Take everything out of the slots before you take the book off.
- :msg[ledger-makes-none] The ledger knows no way to make this item. Put in the diagram it is drawn on.
- :msg[game:ingameerror-iiex-ledger-nomedium] The right slot is empty.
- :msg[game:ingameerror-iiex-ledger-full] The book holds :value[MaxOpen] open orders.
- :msg[game:ingameerror-iiex-ledger-notworker] Ask one of the two to press Complete.
- :msg[game:ingameerror-iiex-ledger-notyours] On land that no one has claimed, anyone may remove an order.
- :msg[game:ingameerror-iiex-designtable-candlesshort] Put 3 candles in one stack and right click again.

A broken ledger with orders drops them in an order book.
:::
