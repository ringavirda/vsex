Parts that are too big for the small flask are cast in the ground. The floor flask lies in a shallow pit and is for wide, flat parts: plates, gears and frames. The pit flask goes three blocks down and is for long or hollow parts that stand on end: shafts, columns and pipes.

The [Bagge Blowing Machine](/current/bbm/machines/blower/) is a separate mod that needs this one. You cast some of its parts in these flasks too.

:::before
- The flask diagram, the same one you used for the small flask
- Sand of any rock: 2 for the floor flask, 4 for the pit flask
- Green sand to pack it
- A pattern that names the floor flask or the pit flask. Many patterns fit both
- For a hollow part, a dry core for each piece
:::

:::build
1. **Dig the pit.** Make it two blocks by two, with solid ground below and a solid block along every side. For a floor flask make it one deep, and for a pit flask three deep.
2. **Bring the canal.** It takes the place of one block in the side of the pit, in the top layer.
3. **Lay the flask.** With the diagram in your main hand and the sand in your off hand, right click the floor of the pit. The flask turns its runner, the channel where the metal comes in, to the canal.

The pit flask has a second runner, on the next side of the pit. You can pour from a second canal or a ladle there while the first one runs. Both fill the same mould.
:::

:::run
1. **Ram it.** Right click the flask with green sand to pack it full. The sand stays in for every cast after this one.
2. **Press the pattern.** Some patterns can make several pieces in one pour. Right click once for each piece you want, and the block info counts them.

   > Flask
   >
   > :msg[exlib:sandstation-readypieces]{0="Floor plates pattern" 1=1 2=2 3=291}
3. **Set the cores.** A core is a piece of dried sand that keeps the inside of a part hollow. Each hollow piece needs one before you pour. Right click the pit flask with the core.

   > Pit flask
   >
   > :msg[exlib:sandstation-cored]{0=1 1=1}
4. **Pour.** Fill it in one go. The big moulds take thousands of units, so collect enough iron in the hearth or in ladles first.
5. **Shake it out.** When the metal has set, right click with an empty hand. Cast iron comes out at 700 C, pig iron at about 345 C.

You can't pick these flasks up. If you break one, you get most of the sand back.
:::

:::wrong
### The flask does not go down

- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:ingameerror-iiex-flaskpit-misfit]{0=2 1=3 2=1 3="2 x 2"} The pit is the wrong size. The message names one that fits.
- :msg[game:placefailure-iiex-flaskpit-badpit] Fill the blocks that show red.
- :msg[game:ingameerror-iiex-flaskpit-badcanal]{0="floor flask"} The canal comes in on a side where the flask has no runner. Close that side with a block.
- :msg[game:ingameerror-iiex-flaskpit-nosand]{0=4 1="pit flask"} Put the sand in your off hand.

### The pattern or the core does not go in

- :msg[game:ingameerror-exlib-sandstation-pressfull] That's as many as you can make in one pour.
- :msg[game:ingameerror-iiex-flask-greencore] The core is still damp. It dries in a day.
- :msg[game:ingameerror-iiex-flask-coreseat]{0="pit flask"} Press the pattern first. If the part is solid, it doesn't need a core.

### Pieces come out as scrap

- :msg[exlib:sandstation-coldshut] The metal stopped partway. Only the piece that was filling is lost. Next time, keep the metal running.
- :msg[exlib:sandstation-core]{0="Dry straight pipe core" 1=0 2=1} A piece without its core comes out as scrap. Set the core before you pour.

If you dig away the floor or a side of the pit, the flask breaks.
:::
