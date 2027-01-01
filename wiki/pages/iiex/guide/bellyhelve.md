---
handbook: 15-bellyhelve
read: "3c4a1cef62"
---

Puddled balls and piles of iron have to be hammered before they're any use, and the belly helve does that for you. It's a big cast iron hammer that runs on your line shaft. It can do the same work as a vanilla helve hammer over a bronze anvil or better, but it works twice as much metal with each blow and doesn't need a wooden axle. It also welds your piles into No. 2 iron, which makes tools that last longer, while a vanilla helve's piles stay No. 1 iron. Besides that, you can break pigs into chunks with it.

:::need
- A turning line from the breast wheel
- The floor flask and the long flask with its cope
- Oak planks and iron ingots
- Plain bearings, brass bushes and bolts
:::

:::have
- :pic{name=bellyhelve.webp alt="The belly helve"} :item[iiex:forming-bellyhelve-n]
:::

## Making the parts

:::steps
1. **Draw the diagram.** The heavy parts of the helve are castings, and all their patterns are on the :item[iiex:diagram-bellyhelve], so start by drawing it at the drawing table.

   ::pic{name=bellyhelve-01.webp alt="The drawing table window with the belly helve diagram chosen"}
2. **Pour the long castings.** For the helve itself, which is a beam with the hammer head on its end, the standards and the cam ring, you need the long flask under its cope, which is the upper half.
3. **Pour the rest.** The anvil, the prop stand and the stock, which is the heavy block the anvil stands on, are simpler to cast, and the floor flask is enough for them.
4. **Work them.** Before you can build with the castings, you have to finish them at the vice bench. Only the stock is ready as it is.
5. **Smith the small parts.** Besides the castings, you need a few parts of forged iron: the :item[iiex:helvelifter], the :item[iiex:helveprop], the :item[iiex:helveface] and the :item[iiex:helvepad]. You can smith them from iron ingots at a vanilla anvil. For the pad, it's quickest to lay two iron plates on the anvil.

   ::pic{name=bellyhelve-05.webp alt="The smithed lifter, prop and faces laid on the floor"}
:::

## Choosing the place

:::steps
6. **Find the right side of the line.** The shaft lifts the hammer with cams, the raised teeth on the cam ring, and they only work if the shaft turns the right way. That's why it matters which side of the shaft the helve's anvil is on. To find the side, stand at the breast wheel and look along the line. If the line is straight, the anvil belongs on the right side of the shaft.

   ::pic{name=bellyhelve-06.webp alt="Looking along the line: the anvil on the right side of the shaft"}
7. **Dig the pit.** You also need enough room there, because the helve lies across the shaft and is one block wide and four long. The anvil will stand two blocks to the right of the shaft, and the stock under it sits below the floor, so dig a pit one block deep in that spot. If the shaft runs one block higher than the pit, just above the floor, everything is where it should be.

   ::pic{name=bellyhelve-07.webp alt="The pit dug across the end of the line, one block wide and four long"}
:::

## Building the helve

:::steps
8. **Make the block.** You'll build the helve up from a single block. To make it, use the stock casting and oak planks at the vice bench.

   ::pic{name=bellyhelve-08.webp alt="The vice bench window with the belly helve diagram, the stock casting and oak boards in the grid"}
9. **Set it.** So that the helve ends up facing the right way, stand on the right side of the line, look at the shaft and place the block in the pit.

   ::pic{name=bellyhelve-09.webp alt="The preview of the belly helve block in the pit beside the shaft"}
10. **Build it up in stages.** Now you can add the rest of the parts with the wrench and the hammer. Once the cam ring is in, the line runs on through the helve, so if you want more machines behind it, join the next shaft on its other side.

    ::pic{name=bellyhelve-10.webp alt="The belly helve with its first stage built: the two standards at the far end of the pit"}

    ::pic{name=bellyhelve-10-done.webp alt="The finished belly helve across the line, its anvil in front"}
:::

## Starting the hammer

:::steps
11. **Knock the prop out.** A new helve doesn't strike yet, because its hammer is held up by a prop. With the line turning, right click the handle of the prop to knock it out. You'll see the hammer strike three times for every turn of the shaft.

    :key[rightmouse]

    ::pic{name=bellyhelve-11.webp alt="The helve held up by its prop"}
12. **Stop it.** You can stop the hammer at any time without stopping the line. Right click the prop again, and it goes back in its place under the hammer.

    :key[rightmouse]
:::

## Hammering the balls

:::steps
13. **Lay the ball on.** Now you can turn the puddled balls from your furnace into blooms. Right click the anvil with a hot :item[iiex:puddled-ironball], and the helve does the rest by itself, one piece at a time. When the :item[iiex:stock-bloom] is finished, it drops off the anvil while it's still hot.

    :key[rightmouse]

    ::pic{name=bellyhelve-12.webp alt="The helve shingling a hot puddled iron ball on its anvil"}
:::

## Welding the piles

:::steps
14. **Pile the blooms.** You can't work a single bloom on the helve. To get ingots, rods or plates, you need to weld several blooms together, so first put them into a pile in the hand grid. How you lay them decides what you'll get. Two side by side make a two-bloom pile, two one above the other make a two-bloom rod pile, and four make a four-bloom pile.

    ::grid{recipe=piles pick=1}

    ::grid{recipe=piles pick=2}

    ::grid{recipe=piles pick=3}
15. **Weld the piles.** After that, heat the whole pile and lay it on the anvil. The two-bloom pile becomes an iron ingot, the rod pile an iron rod and the four-bloom pile an iron plate.

    You can save some fuel if you make the pile while the blooms are still hot, because it starts at their average heat. If it cools before you get to the anvil, just heat it again.

    ::pic{name=bellyhelve-14.webp alt="A bloom pile on the pad of the belly helve's anvil"}
:::

If you need pig iron chunks, you can break a pig on the same anvil. You don't have to heat it for that, so just lay it on cold or hot, whichever way you have it.

:::wrong
- :msg[game:ingameerror-iiex-bellyhelve-backward] The shaft turns the wrong way for the helve. You can build the breast wheel or the helve facing the other way, or put a pair of line gears between two shafts, which reverses the turn.
- :msg[bellyhelve-info-riding] The shaft turns faster than 40 times a minute, so the hammer never lands. If you drive the helve from a breast wheel, you only need to wait, because the cams slow the shaft down within a few turns. If the line is faster than that, you have to gear it down.
- :msg[bellyhelve-info-stalled] The line is too weak for the hammer. If the sluice is less than half open, open it to half. Otherwise take another machine off the line.
- :msg[bellyhelve-info-pad-cold] The piece has cooled on the anvil. Take it off with an empty hand, heat it again and lay it back.
- :msg[game:ingameerror-iiex-pad-lonebloom] There's nothing to weld a single bloom to. Put two or four together in the hand grid and lay the pile on instead.
:::

:::good
- If you already have a vanilla helve hammer over a bronze anvil or better, you can do the same work on balls and piles with it, at half the metal per blow. Its piles only give No. 1 iron, though, so for No. 2 iron you need the belly helve.
:::
