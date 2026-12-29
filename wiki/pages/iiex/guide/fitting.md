---
handbook: 11-fitting
read: a4c09a1c0a
---

Most castings are used just as they leave the sand. A few have to fit another part first: a bore, a thread, a sliding way or gear teeth. Those you finish by hand at the vice bench, with a file, a scraper and a drill, the way a fitter did before there were machines to do it.

:::need
- A vice bench and a casting that needs work, poured from the :item[iiex:furnace-cupolahearth-n]
- 6 iron ingots for the leg vice, with an iron rod, 1 iron nails and strips and 1 :item[iiex:bolt]
- A screw plate
- An iron ingot and a stick each for a file and a scraper
- 4 iron ingots and 1 iron nails and strips for a ratchet brace, 1 iron ingot for calipers
- A chisel and a hammer, for keyways and gear teeth
:::

:::have
- :pic{item="iiex:legvice"} :item[iiex:legvice]
- :pic{block="iiex:mpenergy-shaft-main-ns"} :item[iiex:mpenergy-shaft-main-ns]
- :pic{name=castanvil.webp alt="The cast iron anvil"} :item[iiex:castanvil-bare]
:::

## Does it need work?

Read the casting's tooltip. A casting that needs work says to work it at the vice bench, and in how many steps. Its page says what it becomes. No diagram is needed.

## Fit the leg vice

:::steps
1. **Smith the parts.** At the anvil, one iron ingot each: :item[iiex:viceleg-fixed], :item[iiex:viceleg-hinged], two :item[iiex:vicejaw], :item[iiex:vicespring] and :item[iiex:vicescrewblank].

   ::pic{name=fitting-01.webp alt="A hot vice part being smithed on the anvil"}
2. **Cut the screw.** Hold the screw plate in your main hand and the vice screw blank in the off hand, and hold right click.

   :key[rightmouse]

   ::pic{name=fitting-02.webp alt="The screw plate and the vice screw blank laid beside the vice bench"}
3. **Put it together.** In the hand grid, with the iron rod, the nails and strips and the bolts and nuts.

   ::grid{recipe=legvice}
4. **Fit it.** Hold the leg vice and right click the finished bench. It needs the cell above the bench, the one in front of the vice and the one above that, all empty.

   :key[rightmouse]

   ::pic{name=fitting-04.webp alt="The finished vice bench with its leg vice fitted"}
:::

## Make the hand tools

:::steps
5. **A file and a scraper.** Smith a file bit and a scraper bit, one ingot each, and join each to a stick in the hand grid.

   ::grid{recipe=fileiron}
6. **Calipers and a ratchet brace.** The :item[iiex:calipers-iron] check a fit and are smithed from one ingot. The :item[iiex:handdrill-iron] drills; smith its bit, feed screw, lever and spindle and put them together with nails and strips.

   ::grid{recipe=handdrilliron}
:::

Files and scrapers of steel last longer than those of iron.

## Work your first casting

:::steps
7. **Cast a shaft blank.** Draw the :item[iiex:diagram-item-castshaft], cut the :item[iiex:pattern-castshaft] and pour it in the pit flask from the cast iron of [the cupola](/current/iiex/guide/cupola/). One pour gives four :item[iiex:castshaft].

   ::pic{name=fitting-07.webp alt="The pit flask filled with liquid cast iron from its canal"}
8. **Clamp it.** Right click the vice with the blank in hand, and the jaws close on it. A casting too big for the vice goes on the bench top instead.

   :key[rightmouse]

   ::pic{name=fitting-08.webp alt="A shaft blank held in the jaws of the leg vice"}
9. **Work it step by step.** File it, drill it with the ratchet brace and file it again. Hold the tool and hold right click on the piece until each step is done. The line over the hotbar names the next step and its tool, and a wrong tool only tells you the right one.

   :key[rightmouse]

   ::pic{name=fitting-09.webp alt="The block info of the vice bench naming the first filing step and its strokes, with the shaft blank in the vice"}
10. **Take the shaft.** Click it with an empty hand. The bits the file took off come with it: charge them into [the cupola](/current/iiex/guide/cupola/).

    ::pic{name=fitting-10.webp alt="The finished cast iron shaft held in the jaws of the vice"}
:::

## Make a cast iron anvil, if you like

:::steps
11. **Cast and dress it.** Cast the :item[iiex:castanvil-rough] in the long flask from the cast anvil diagram. Lay it on top of the bench, chip it with the chisel and file it flat.

    ::pic{name=fitting-11.webp alt="The rough anvil lying on top of the vice bench, with the block info counting the chisel strokes"}
12. **Give it a face.** Smith an :item[iiex:anvilface-iron] from three ingots and an :item[iiex:anvilkey] from one. [The cast iron anvil](/current/iiex/stations/castanvil/) tells how they go on, and what its horn bends.

    ::pic{name=fitting-12.webp alt="A cast iron anvil with its iron face on the ground"}
:::

You can take a piece out half worked. It keeps the steps it has, and goes on from there when you clamp it again. Everything else the bench and the vice do is on the page of [the vice bench](/current/iiex/stations/workbench/).

:::wrong
- :msg[game:ingameerror-iiex-workbench-viceblocked] A block stands in one of those three places.
- :msg[workbench-top-notvice] Right click the bench with the casting instead. The grid and the diagram slot have to be empty.
- :msg[workbench-viceheld] Take the casting out of the vice with an empty hand.
- :msg[game:ingameerror-iiex-screwplate-noblank] The blank goes in the off hand, the screw plate in the main hand.
:::

:::good
- The breast wheel and the line shaft need several shafts, so cast a full flask of blanks.
- A shaft is also finished on the shaper and the drilling machine once you have them; by hand it needs no power at all.
:::
