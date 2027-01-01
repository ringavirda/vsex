---
pictures:
  molten-shankladle: [riveted, cast]
---

The shank ladle is the one you carry. Fill it at a furnace tap or at the end of a canal, walk to the mould and pour. It holds :value[ShankLadleMaxUnits] units, which is enough for the small castings.

:::before
- The shank ladle diagram, a vice bench and a hammer
- A bowl. Cast one in a small flask, or bend one from an iron plate on the horn of a cast iron anvil
- An iron rod, 4 bundles of 4 rivets and 3 fire clay
- A firepit to dry it in
:::

:::build
Both kinds of bowl make the same ladle. A new ladle is wet when it comes off the vice bench, and you can't fill it until you've dried it in a firepit. Drying takes 45 seconds at 600 C. You only have to do it once.
:::

:::run
1. **Put it at the tap.** Right click a furnace tap or a canal tap with the dried ladle. It needs two free blocks: one under the spout, and one behind that for its long handle, called the shank. The ground under the spout has to be solid.
2. **Fill it.** Open the furnace tap, and close it again when the ladle is full.

   > Shank ladle
   >
   > :msg[iiex:moltenshankladle-info-content]{0="600" 1="600" 2="Pig iron" 3="liquid" 4="1400 C"}
3. **Pick it up.** Sneak and right click it. The metal stays in.
4. **Pour.** Hold right click on a flask, a casting bed or a mould. After a moment the metal runs out, :value[ShankLadlePourRate] units a second. Let go to stop. Don't sneak while you do this, or you set the ladle down. On a flask, start on the spout or on a pressed piece. If the flask has its cope shut, you can only pour into the pouring box.

Metal cools in a ladle. If you put a piece of charcoal or coke on top, it cools half as fast. If the ladle is on the ground, right click it with the fuel in your hand. If you're carrying it, hold the fuel in your off hand and right click.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing where the ladle's shank would go at a canal tap. Step aside.

### It does not fill

- :msg[game:ingameerror-iiex-ladlewet] Dry it in a firepit first.
- :msg[game:ingameerror-iiex-ladlenospout] Clear the block under the spout.
- :msg[game:ingameerror-iiex-ladlenoroom] Clear the block behind it.

### It does not pour

- :msg[game:ingameerror-iiex-ladle-aimempty] The ladle is empty. Fill it at a tap.
- :msg[game:ingameerror-iiex-ladle-aimcold] The metal has gone solid. Set the ladle down and take the metal out with a crowbar, or with a hammer and chisel once it's hard.
- :msg[game:ingameerror-iiex-ladle-aimnoroom] Look at the mould. It isn't ready for metal yet.
- :msg[game:ingameerror-iiex-ladle-aimothermetal] There's another metal in that mould. Use a different one.
- :msg[game:ingameerror-iiex-ladle-aimslagonmetal] Pour the slag somewhere else.

Don't break a ladle that holds liquid metal, because the metal runs out over the floor.
:::
