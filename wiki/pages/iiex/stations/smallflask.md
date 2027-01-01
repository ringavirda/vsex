The small flask is a box of sand for casting one small part at a time, like the bowl of a ladle, a handwheel or a gear blank. You pack it with damp green sand, press a wooden pattern into the sand and pour iron into the hollow. The three larger flasks work in the same way.

:::before
- Green sand, one for each flask
- A pattern from the vice bench. Its tooltip tells you which flask it fits, which metals you can pour and how hot the metal has to be
- A canal from the cupola, or a filled ladle or crucible
:::

:::build
Make the flask at the vice bench and set it at the end of the canal. The spout ends up on your side when you place it, so stand where the canal is.
:::

:::run
1. **Ram it.** Right click the flask with green sand to pack it full. You only do this once, because the sand stays in the flask from cast to cast.

   > Flask
   >
   > :msg[exlib:sandstation-needspattern]
2. **Press the pattern.** Right click the sand with it. The block info then shows how many units the flask needs. You keep the pattern, and it wears a little.
3. **Pour.** Open the tap, or hold right click with a filled ladle or crucible on the spout or on a pressed piece. The iron has to be 1300 C or hotter, and you need enough to fill the flask in one go.
4. **Let it set.** Cast iron can come out at 700 C. Pig iron has to cool further, to about 345 C.
5. **Shake it out.** Right click with an empty hand. The casting goes into your inventory, and the flask is ready for the next pattern.

If a cast goes wrong, you don't lose the metal. It comes out as bits, and you can melt the iron ones again in the cupola.
:::

:::wrong
### Before the pour

- :msg[game:ingameerror-exlib-sandstation-ramfirst] Pack the flask with green sand first, then press the pattern.
- :msg[game:ingameerror-iiex-flask-wrongflask]{0="floor flask"} This pattern is for another flask. The message names it.

### The cast is scrap

- :msg[exlib:sandstation-coldshut] The metal stopped for more than six seconds. Collect more iron before you open the tap.
- :msg[exlib:sandstation-misrun]{0="1250 C" 1="1300 C"} The metal was too cold. Shorten the canal, or pour hotter metal.
- :msg[exlib:sandstation-wrongmetal] Shake the flask out to get the bits, and pour a metal that the pattern's tooltip names.

### It does not come out

- :msg[game:ingameerror-exlib-sandstation-toohot]{0="700 C"} The metal is still too hot. The message tells you what it has to cool to: 700 C for cast iron, about 345 C for pig iron.
- :msg[game:ingameerror-exlib-sandstation-handfull] Your hand has to be empty. Put away what you're holding.
:::
