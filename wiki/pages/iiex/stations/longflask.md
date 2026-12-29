---
stages:
  casting-longflask:
    - Sand
    - Cross bars
    - First side
    - Second side
    - First end
    - Second end
    - Cope, optional
    - Bolts and rods of the cope
---

The long flask is for the biggest castings: machine beds, frames, wheel parts. It is an iron box in the ground, five blocks long. A hinged lid, the cope, goes on later for parts that are moulded from both sides.

The [Bagge Blowing Machine](/current/bbm/machines/blower/), a separate mod that needs this one, has parts cast in this flask too.

:::before
- The drag, which is the lower box, is made of castings from the floor flask. Its patterns come from the long flask drag diagram.
- The flask diagram, 1 sand and green sand.
- For the cope, the patterns of the long flask cope diagram. Its two hinge side halves and its staple side are cast in the long flask itself, once the drag stands.
:::

:::build
Dig a pit of two blocks by five, one deep, with solid ground below and a solid block along every side. The canal takes the place of a block in one of the short sides. Stand at that end when you lay the flask: with the diagram in your main hand and the sand in the off hand, right click the floor of the pit. Under the cope, metal comes in at this end only.

With both ends on, the drag casts every part whose pattern is open. Hang the cope when you need it. It folds back to the right as you stand at the canal, so keep a strip of five blocks clear there, two high, and the space over the flask.
:::

:::run
### Cast in the open drag

1. **Ram, press and pour.** Work as with the small flask, and press once for each piece you want. A canal, a ladle or a crucible can pour at both ends at once, and a ladle or crucible can also pour onto a pressed piece. If the cope is on, leave it open.
2. **Shake it out.** Right click with an empty hand when the metal has set.

### Cast under the cope

1. **Press the pattern.** Ram the drag with green sand first. If the part has a core, set it dry now.

   > Flask
   >
   > :msg[iiex:longflask-cope-bedded]{0=1 1=1}
2. **Close the cope.** Right click it with an empty hand.
3. **Ram the cope.** Right click it with green sand. This sand is used up: each cast under the cope takes one more.
4. **Drive the wedges.** Right click both cramps with a hammer.

   > Flask
   >
   > :msg[iiex:longflask-cope-ready]
5. **Pour.** The metal goes in at the end where you stood when you laid the flask. A ladle or crucible pours into the pouring box there.
6. **Open it.** Let the metal cool to about 350 C. Knock out both wedges with the hammer, lift the cope with an empty hand and shake the casting out.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### The cope does not go on

- :msg[game:ingameerror-iiex-longflask-copeblocked] Clear the strip beside the flask and the space over it.

### The pattern does not go in, or the cope does not close

- :msg[game:ingameerror-iiex-longflask-needscope] This part is moulded from both sides. Build the cope first.
- :msg[game:ingameerror-iiex-longflask-copeclosed] Right click the cope with an empty hand to lift it.
- :msg[game:ingameerror-iiex-longflask-coreclosed] Lift it, set the core and close it again.
- :msg[game:ingameerror-iiex-longflask-openwork] Leave the cope open and pour.
- :msg[game:ingameerror-iiex-longflask-nopattern] Ram the drag and press the pattern first.

### The metal does not come in, or is lost

- :msg[iiex:longflask-cope-unrammed] A closed flask takes no metal until the cope is rammed.
- :msg[iiex:longflask-cope-runout] A wedge was missing when the canal ran. Drive both before you open the tap.

### The casting does not come out

- :msg[game:ingameerror-iiex-longflask-unwedgehot] Under the cope the metal has to cool further than in the open drag.
- :msg[game:ingameerror-iiex-longflask-wedged] There are two cramps. Knock out both.
- :msg[game:ingameerror-iiex-longflask-liftfirst] Right click the cope with an empty hand.
:::
