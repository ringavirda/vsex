---
pictures:
  molten-shankladle: [riveted, cast]
---

This is the ladle you carry. Fill it at a furnace tap or at the end of a canal, walk to the mould and pour. It holds :value[ShankLadleMaxUnits] units, enough for the small castings.

:::before
- The shank ladle diagram, a vice bench and a hammer.
- A bowl. Cast one in a small flask, or bend one from an iron plate on the horn of a cast iron anvil.
- An iron rod, 4 bundles of 4 rivets and 3 fire clay.
- A firepit to dry it in.
:::

:::build
The two kinds of bowl make the same ladle. It comes off the vice bench wet, and a wet ladle takes no metal. Dry it in a firepit once, and it stays dry for good. It needs 600 C for 45 seconds.
:::

:::run
1. **Set it at the tap.** Right click a furnace tap or a canal tap with the dried ladle. It needs two free blocks, one under the spout and one behind that for the shank, and solid ground under the spout.
2. **Fill it.** Open the furnace tap and stop it again when the ladle is full.

   > Shank ladle
   >
   > :msg[iiex:moltenshankladle-info-content]{0="600" 1="600" 2="Pig iron" 3="liquid" 4="1400 C"}
3. **Pick it up.** Sneak and right click it. The metal stays in.
4. **Pour.** Hold right click on a flask, a casting bed or a mould. After a short moment the metal runs, :value[ShankLadlePourRate] units a second. Let go to stop. While sneaking you would set the ladle down instead. On a flask, start the pour on the spout or on a pressed piece. A flask with its cope shut takes it at the pouring box only.

Metal in a ladle cools. A piece of charcoal or coke on top makes it cool half as fast. Right click the standing ladle with the fuel in hand. For a ladle you carry, hold the fuel in the off hand and right click.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where the ladle's shank would rest at a canal tap. Step aside.

### It does not fill

- :msg[game:ingameerror-iiex-ladlewet] Dry it in a firepit first.
- :msg[game:ingameerror-iiex-ladlenospout] Clear the block under the spout.
- :msg[game:ingameerror-iiex-ladlenoroom] Clear the block behind it.

### It does not pour

- :msg[game:ingameerror-iiex-ladle-aimempty] Fill it at a tap.
- :msg[game:ingameerror-iiex-ladle-aimcold] Set the ladle down and take the metal out: with a hammer and chisel once it is hard, or with a crowbar.
- :msg[game:ingameerror-iiex-ladle-aimnoroom] Look at the mould: it is not ready for metal.
- :msg[game:ingameerror-iiex-ladle-aimothermetal] Use another mould.
- :msg[game:ingameerror-iiex-ladle-aimslagonmetal] Pour the slag somewhere else.

Do not break a ladle that holds liquid metal: the metal runs out over the floor.
:::
