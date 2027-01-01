---
handbook: 11-fitting
read: "80a760d94d"
---

You can use most castings straight out of the sand. A few, though, have to fit onto another part, and for that they still need a hole, a thread, a smooth sliding face or gear teeth. You can give them those by hand at the vice bench, with a file, a scraper and a drill. This page takes you from setting up the bench to finishing your first shaft.

:::need
You need a finished :item[iiex:crafting-workbench-n] and a casting that needs work, poured from the :item[iiex:furnace-cupolahearth-n].

### Leg vice

| Part | How many | Where made |
|---|---|---|
| :item[iiex:viceleg-fixed]{pic} | 1 | Anvil |
| :item[iiex:viceleg-hinged]{pic} | 1 | Anvil |
| :item[iiex:vicejaw]{pic} | 2 | Anvil |
| :item[iiex:vicespring]{pic} | 1 | Anvil |
| :item[iiex:vicescrew]{pic} | 1 | Anvil, screw plate |
| :pic{item="game:rod-iron"} Iron rod | 1 |  |
| :pic{item="game:metalnailsandstrips-iron"} Iron nails and strips | 1 |  |
| :item[iiex:bolt]{pic} | 1 | Anvil, screw plate |

The six smithed parts take one iron ingot each.

### Hand tools

| Part | How many | Where made | What for |
|---|---|---|---|
| :item[iiex:screwplate-iron]{pic} | 1 | Anvil | Cutting threads |
| :item[iiex:file-iron]{pic} | 1 | Anvil, hand grid | Filing castings |
| :item[iiex:scraper-iron]{pic} | 1 | Anvil, hand grid | Scraping castings |
| :item[iiex:calipers-iron]{pic} | 1 | Anvil | Checking the fit |
| :item[iiex:handdrill-iron]{pic} | 1 | Anvil, vice bench | Drilling holes |
| Chisel and hammer | 1 each |  | Teeth and keyways |

The ratchet brace takes 4 iron ingots and 1 iron nails and strips. The screw plate, the calipers, the file and the scraper take one ingot each, and the last two also need a stick each.

### First shaft

| Part | How many | Where made | What for |
|---|---|---|---|
| :item[iiex:castshaft]{pic} | 1 | Pit flask, 4 a pour | Becomes a shaft |
| :item[iiex:casting-floorflask-pit-n]{pic} | 1 | In a pit, with the flask diagram | For the blank |

The pattern is on the :item[iiex:diagram-item-gearblank], and the shaft has to be cast iron.

### Cast iron anvil, if you like

| Part | How many | Where made | What for |
|---|---|---|---|
| :item[iiex:castanvil-bare]{pic} | 1 | Long flask, then vice bench | The body |
| :item[iiex:anvilface-iron]{pic} | 1 | Anvil, from 3 iron ingots | To hammer on |
| :item[iiex:anvilkey]{pic} | 1 | Anvil, from an iron ingot | Holds the face |
| :item[iiex:casting-longflask-red-n]{pic} | 1 | In a pit, from castings | For the body |
:::

:::have
- :pic{item="iiex:legvice"} :item[iiex:legvice]
- :pic{block="iiex:mpenergy-shaft-main-ns"} :item[iiex:mpenergy-shaft-main-ns]
- :pic{name=castanvil.webp alt="The cast iron anvil"} :item[iiex:castanvil-bare]
:::

## Finding out which castings need work

If you aren't sure about a casting, look at its tooltip. When the casting needs work, a line there tells you to work it at the vice bench and how many steps it takes. To see what it will turn into, open the casting's own page. You don't need a diagram for any of this.

## Making and fitting the leg vice

A casting has to be held still while you work on it, and that's what the leg vice is for. You make it from parts and then fit it to your bench.

:::steps
1. **Smithing the parts.** You need six parts for the vice, and you can smith them at the anvil, from one iron ingot each: :item[iiex:viceleg-fixed], :item[iiex:viceleg-hinged], :item[iiex:vicejaw] (two of these), :item[iiex:vicespring] and :item[iiex:vicescrewblank].

   ::pic{name=fitting-01.webp alt="A hot vice part being smithed on the anvil"}
2. **Cutting the screw.** The screw blank has no thread yet, so you need to cut one before the vice can go together. Hold the screw plate in your main hand and the vice screw blank in your off hand, then hold right click.

   :key[rightmouse]

   ::pic{name=fitting-02.webp alt="The screw plate and the vice screw blank laid beside the vice bench"}
3. **Putting it together.** Now you have all the parts, and you can combine them in the hand grid with the iron rod, the nails and strips and the bolts and nuts.

   ::grid{recipe=legvice}
4. **Fitting it to the bench.** The bench has to be finished before it can take the vice. Make sure that three blocks are empty: the one above the bench, the one in front of the vice, and the one above that. Then hold the leg vice and right click the bench.

   :key[rightmouse]

   ::pic{name=fitting-04.webp alt="The finished vice bench with its leg vice fitted"}
:::

## Making the hand tools

With the vice you can hold a piece, but to work on it you also need tools, a different one for each kind of step.

:::steps
5. **A file and a scraper.** Start with a file and a scraper, which takes the rough top layer off a casting. Smith a file bit and a scraper bit from one ingot each, then join each of them to a stick in the hand grid.

   ::grid{recipe=fileiron}
6. **Calipers and a ratchet brace.** To check that a part fits, you need :item[iiex:calipers-iron], which you can smith from one ingot. For the holes you need a hand drill, the :item[iiex:handdrill-iron]. Smith its bit, feed screw, lever and spindle, then put them together with nails and strips at the vice bench, using a file and a hammer.

   ::grid{recipe=handdrilliron}
:::

For gear teeth you need a chisel, with a hammer in your other hand. You also use them to cut keyways, the grooves for the small iron wedge that keeps a wheel from slipping on its shaft. For threads you can use the same screw plate as for the vice.

If you already have steel, it's worth making the file and the scraper from it, because they last longer than iron ones.

## Working your first casting

:::steps
7. **Casting a shaft blank.** A shaft is a good first piece, because you'll need several of them for the breast wheel and the line shaft anyway. Draw the :item[iiex:diagram-item-gearblank] and cut the :item[iiex:pattern-castshaft]. Then press the pattern into the pit flask and pour in cast iron from [the cupola](/current/iiex/guide/cupola/). A full flask gives you four :item[iiex:castshaft].

   ::pic{name=fitting-07.webp alt="The pit flask filled with liquid cast iron from its canal"}
8. **Clamping it.** Hold one of the blanks and right click the vice, and the jaws close on it. Later you may have a casting that is too big for the vice. You don't need the vice for a piece like that, so put it on top of the bench instead.

   :key[rightmouse]

   ::pic{name=fitting-08.webp alt="A shaft blank held in the jaws of the leg vice"}
9. **Working it step by step.** With the blank in the vice, look at the line above your hotbar, which names the next step and its tool. Take that tool and hold right click on the piece until the step is done. A shaft needs filing, then drilling with the ratchet brace, then filing again. Don't worry about picking the wrong tool: you can't spoil the piece with it, and the bench tells you which one it should be.

   :key[rightmouse]

   ::pic{name=fitting-09.webp alt="The block info of the vice bench naming the first filing step and its strokes, with the shaft blank in the vice"}
10. **Taking the shaft.** After the last step, click the shaft with an empty hand to take it. You also get the bits that the file took off. They're worth keeping, because you can melt them in [the cupola](/current/iiex/guide/cupola/).

    ::pic{name=fitting-10.webp alt="The finished cast iron shaft held in the jaws of the vice"}
:::

If you need the vice for something else, you can stop halfway through a piece and take it out. It keeps the steps you've done, so you can carry on from there when you clamp it again.

## Making a cast iron anvil, if you like

:::steps
11. **Casting and dressing it.** An anvil is a piece that is too big for the vice, so you work it on top of the bench. First cast the :item[iiex:castanvil-rough] in the long flask from the cast anvil diagram. Then lay it on the bench, chip it with the chisel and file it flat.

    ::pic{name=fitting-11.webp alt="The rough anvil lying on top of the vice bench, with the block info counting the chisel strokes"}
12. **Giving it a face.** The anvil still needs a face to hammer on. Smith an :item[iiex:anvilface-iron] from three ingots and an :item[iiex:anvilkey] from one. The page of [the cast iron anvil](/current/iiex/stations/castanvil/) shows how they go on and what you can bend on the anvil's horn.

    ::pic{name=fitting-12.webp alt="A cast iron anvil with its iron face on the ground"}
:::

For everything else you can do with the bench and the vice, see the page of [the vice bench](/current/iiex/stations/workbench/).

:::wrong
- :msg[game:ingameerror-iiex-workbench-viceblocked] There's a block in one of the three places that the vice needs empty: above the bench, in front of the vice, or above that. Clear it and try again.
- :msg[workbench-top-notvice] The piece doesn't need the vice, so right click the bench with it instead. The grid and the diagram slot have to be empty for that.
- :msg[workbench-viceheld] There's still a casting in the vice. Take it out with an empty hand before you use the grid.
- :msg[game:ingameerror-iiex-screwplate-noblank] The screw plate needs something to cut. Hold the blank in your off hand and the screw plate in your main hand.
:::

:::good
- The breast wheel and the line shaft need several shafts, so it's best to cast a full flask of blanks right away.
- You don't need any power to finish shafts by hand. Once you have the shaping machine and the drilling machine, you can let those do the work instead.
:::
