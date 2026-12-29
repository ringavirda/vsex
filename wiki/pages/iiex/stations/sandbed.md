---
stages:
  casting-sandbed:
    - Sand
---

Iron that you do not pour into a part goes to the sand bed. A canal fills it and the iron sets into pigs, which you stack for the cupola. Slag run into the same bed sets into slag bricks, and what does not make a whole brick comes as slag lumps.

:::before
- A place in reach of the furnace's canal, low enough for the iron to run there.
- 24 sand of any rock, and a shovel for the pit.
:::

:::build
1. **Dig the pit.** Four blocks by six and one deep, with solid ground below and a solid block along every side.
2. **Lay the end of the canal.** Stand outside a short side and face the pit. The iron comes in through that side, at its left end.
3. **Lay the bed.** Stay there. With the diagram in your main hand and the sand in the off hand, right click the floor of the pit. If the pit is wrong, the cells that break it show red.

You cannot pick the bed up. Break it and most of the sand comes back.
:::

:::run
1. **Carve the main channel.** Right click the sand that runs along the pit from the canal. All the iron goes through it.
2. **Carve the rows.** Right click each row that you want to fill, one click for each. There are five. Iron stays out of a row that is still plain sand.

   > Bed
   >
   > :msg[iiex:castingbed-capacity]{0=8655}
3. **Let the iron in.** The channel fills first and takes 555 units. Then the rows fill one after the other, the one farthest from the canal first. A row takes 1620 units.

   > Bed
   >
   > :msg[iiex:castingbed-next]{0=5}
4. **Collect.** When a row has set, right click it. A full row gives 18 pigs, and the iron that stood between them comes as chunks and bits. Clear the channel the same way: it gives bits.
5. **Carve again.** What you have collected from is plain sand once more.

Only pig iron makes pigs. Any other iron comes out as bits, so pour that into flasks.
:::

:::wrong
### The bed does not go down

- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:placefailure-iiex-castingbed-needpit] Measure the pit again and fill every gap in its floor and sides.
- :msg[game:ingameerror-iiex-flaskpit-nosand]{0=24 1="pig bed"} The sand goes in the off hand, all 24 at once.

### It does not take the iron, or give it back

- :msg[iiex:castingbed-empty] If the canal runs and the basin stays empty, the canal ends beside the wrong corner.
- :msg[game:ingameerror-iiex-castingbed-alreadycarved] Pour, or collect what has set there.
- :msg[game:ingameerror-iiex-castingbed-toohot] Pig iron has to cool to about 345 C.

If you dig away the floor or a side of the pit later, the bed breaks. Iron that is still liquid runs out.
:::
