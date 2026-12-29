The small flask casts one part at a time: the bowl of a ladle, a handwheel, a gear blank. You ram it with green sand, press a wooden pattern into the sand and pour iron into the hollow. The three larger flasks work in the same way.

:::before
- Green sand, one for each flask.
- A pattern from the vice bench. Its tooltip names the flask it goes in, the metals it takes and how hot they must be.
- A canal from the cupola, or a filled ladle or crucible.
:::

:::build
Make the flask at the vice bench and set it at the end of the canal. The spout comes to your side as you place it, so stand where the canal is.
:::

:::run
1. **Ram it.** Right click the flask with green sand. You do this once: the sand stays in the flask from cast to cast.

   > Flask
   >
   > :msg[exlib:sandstation-needspattern]
2. **Press the pattern.** Right click the sand with it. The flask tells how many units it needs. The pattern stays with you and wears a little.
3. **Pour.** Open the tap, or hold right click with a filled ladle or crucible on the spout or on a pressed piece. Have enough iron ready to fill the flask in one run, at 1300 C or hotter.
4. **Let it set.** Cast iron can come out at 700 C. Pig iron has to cool further, to about 345 C.
5. **Shake it out.** Right click with an empty hand. The casting goes to your inventory, and the flask is ready for the next pattern.

A spoiled cast is not lost. It comes out as bits of its own metal, and the cupola melts the iron ones again.
:::

:::wrong
### Before the pour

- :msg[game:ingameerror-exlib-sandstation-ramfirst] A pattern needs sand under it. Ram the flask first.
- :msg[game:ingameerror-iiex-flask-wrongflask]{0="floor flask"} Take the pattern to the flask it names.

### The cast is scrap

- :msg[exlib:sandstation-coldshut] The metal stopped for more than six seconds. Gather more iron before you open the tap.
- :msg[exlib:sandstation-misrun]{0="1250 C" 1="1300 C"} The metal came too cold. Shorten the canal, or pour hotter.
- :msg[exlib:sandstation-wrongmetal] Shake it out for its bits, and pour a metal that the pattern's tooltip names.

### It does not come out

- :msg[game:ingameerror-exlib-sandstation-toohot]{0="700 C"} The line names the temperature for the metal in the flask: 700 C for cast iron, about 345 C for pig iron.
- :msg[game:ingameerror-exlib-sandstation-handfull] Put away what you hold.
:::
