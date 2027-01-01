---
stages:
  casting-sandbed:
    - Sand
---

The sand casting bed is for iron that you don't pour into parts straight away. A canal fills it and the iron sets into pigs, which you store for the cupola. You can also run slag into a bed. It sets into slag bricks, and you get what's left over as slag lumps.

:::before
- A place that the furnace's canal can reach, low enough for the iron to run there
- The sand casting bed diagram
- 24 sand of any rock, and a shovel for the pit
:::

:::build
1. **Dig the pit.** Make it four blocks by six and one deep, with solid ground below and a solid block along every side.
2. **Lay the end of the canal.** Stand outside a short side and face the pit. The iron comes in through that side, at its left end.
3. **Lay the bed.** Stay there. With the diagram in your main hand and the sand in your off hand, right click the floor of the pit. If something's wrong with the pit, the blocks that cause the problem show in red.

You can't pick the bed up. If you break it, you get most of the sand back.
:::

:::run
1. **Carve the main channel.** Right click the sand that runs along the pit from the canal. All the iron goes through this channel.
2. **Carve the rows.** Right click each row you want to fill, one click for each. There are five. The iron doesn't run into a row that's still plain sand.

   > Bed
   >
   > :msg[iiex:castingbed-capacity]{0=8655}
3. **Let the iron in.** The channel fills first and takes 555 units. Then the rows fill one after the other, starting with the one farthest from the canal. Each row takes 1620 units.

   > Bed
   >
   > :msg[iiex:castingbed-next]{0=5}
4. **Collect.** When a row has set, right click it. A full row gives 18 pigs, and you get the iron between them as chunks and bits. Clear the channel in the same way. It only gives bits.
5. **Carve again.** Any part you've collected from is plain sand again.

You only get pigs from pig iron. Any other iron comes out as bits, so pour that into flasks.
:::

:::wrong
### The bed does not go down

- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:placefailure-iiex-castingbed-needpit] Measure the pit again and fill every gap in its floor and sides.
- :msg[game:ingameerror-iiex-flaskpit-nosand]{0=24 1="pig bed"} Put all 24 sand in your off hand at once.

### It does not take the iron, or give it back

- :msg[iiex:castingbed-empty] If iron runs down the canal and the bed stays empty, the canal ends at the wrong corner.
- :msg[game:ingameerror-iiex-castingbed-alreadycarved] You've already carved here. Pour, or collect what has set.
- :msg[game:ingameerror-iiex-castingbed-toohot] Wait until it has cooled. Pig iron has to cool to about 345 C.

If you dig away the floor or a side of the pit later, the bed breaks. Any iron that's still liquid runs out.
:::
