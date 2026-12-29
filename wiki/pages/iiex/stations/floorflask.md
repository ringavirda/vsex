Parts too big for the small flask are cast in the ground. The floor flask lies in a shallow pit and takes what is wide and flat: plates, gears, frames. The pit flask goes three blocks down, and long or hollow parts stand on end in it: shafts, columns, pipes.

The [Bagge Blowing Machine](/current/bbm/machines/blower/), a separate mod that needs this one, has parts cast in these flasks too.

:::before
- The flask diagram. The one that made your small flask lays these two as well.
- Sand of any rock: 2 for the floor flask, 4 for the pit flask. Green sand to ram it.
- A pattern that names the floor flask or the pit flask. Many can go in either.
- For a hollow part, a dry core for each piece.
:::

:::build
1. **Dig the pit.** Two blocks by two, with solid ground below and a solid block along every side. One deep makes a floor flask, three deep a pit flask.
2. **Bring the canal.** It takes the place of one block in the side of the pit, in the top course.
3. **Lay the flask.** With the diagram in your main hand and the sand in the off hand, right click the floor of the pit. The flask turns its runner to the canal.

The pit flask has a second runner, on the next side of the pit. A second canal or a ladle can pour there while the first one runs, and both fill the same mould.
:::

:::run
1. **Ram it.** Right click the flask with green sand. It stays in for every cast after this one.
2. **Press the pattern.** Some patterns make several pieces in one pour. Right click once for each piece you want: the flask counts them.

   > Flask
   >
   > :msg[exlib:sandstation-readypieces]{0="Floor plates pattern" 1=1 2=2 3=291}
3. **Set the cores.** A hollow part needs a dry core in each piece before the metal comes. Right click the pit flask with the core.

   > Pit flask
   >
   > :msg[exlib:sandstation-cored]{0=1 1=1}
4. **Pour.** Fill it in one run. The big moulds take thousands of units, so gather the iron in the hearth or in ladles first.
5. **Shake it out.** Right click with an empty hand when the metal has set. Cast iron comes out at 700 C, pig iron at about 345 C.

You cannot pick these flasks up. Break one and most of the sand comes back.
:::

:::wrong
### The flask does not go down

- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:ingameerror-iiex-flaskpit-misfit]{0=2 1=3 2=1 3="2 x 2"} The pit has the wrong size. The message names one that fits.
- :msg[game:placefailure-iiex-flaskpit-badpit] Fill the cells that show red.
- :msg[game:ingameerror-iiex-flaskpit-badcanal]{0="floor flask"} A canal comes in where the flask has no runner. Close that side with a block.
- :msg[game:ingameerror-iiex-flaskpit-nosand]{0=4 1="pit flask"} The sand goes in the off hand.

### The pattern or the core does not go in

- :msg[game:ingameerror-exlib-sandstation-pressfull] That is as many as one pour makes.
- :msg[game:ingameerror-iiex-flask-greencore] A core dries in a day.
- :msg[game:ingameerror-iiex-flask-coreseat]{0="pit flask"} Press the pattern first. One that makes a solid part takes no core.

### Pieces come out as scrap

- :msg[exlib:sandstation-coldshut] Only the piece that was filling is lost. Keep the metal running.
- :msg[exlib:sandstation-core]{0="Dry straight pipe core" 1=0 2=1} A piece without its core is scrap. Set the core before you pour.

If you dig away the floor or a side of the pit, the flask breaks.
:::
