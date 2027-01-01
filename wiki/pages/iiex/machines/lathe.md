---
stages:
  forming-lathe:
    - Spindle and tailstock
    - Drive gears
    - Carriage
    - Rack and handles
---

The engine lathe cuts round parts and bores holes in the middle of them. The line shaft turns the piece, and you feed the cutter by hand. You need the lathe before the rolling mill, because the mill's rolls, screws and chocks (the blocks that hold the rolls) can only be made on it.

The [Bagge Blowing Machine](/current/bbm/machines/blower/) is a separate mod that needs this one. You cut some of its parts on the lathe too.

:::before
- The lathe diagram, and a vice bench with its leg vice for the castings
- The long flask and the floor flask
- A vanilla anvil for the rack bars, the crank handles, the lever and the cutter
- A hammer for the stages
- A line shaft that turns
- A steel machine cutter, smithed from one steel ingot

The lathe is six blocks long, two deep and two high. The line shaft joins it at ground level, at the end with the headstock and the gears. The turret sticks out on one of the long sides, so keep that side clear to stand on.
:::

:::build
Make the frame at the vice bench and place it. You build the rest on the frame with the hammer. Make the lathe spindle set at the vice bench before you start, because the first stage needs it.

While you hold the frame, sprint and right click moves the headstock and the shaft end to the other end of the bed. See [Turning a machine in your hand](/current/iiex/guide/building/).
:::

:::run
1. **Fit the cutter.** Right click the tool post with it.
2. **Mount a short piece.** Right click the chuck with a bush blank, a bevel gear blank, a screw box blank, a chock or the body of a cast stop valve.
3. **Or mount a long one.** A rod, a screw blank or a roller blank has to be held at both ends. Right click the tailstock with the piece first, and the tailstock moves to fit its length. Then right click the chuck with it.
4. **Choose the roll.** You can make a roller blank into any of five rolls. Hold the diagram of the one you want in your off hand when you start the cut. You keep the diagram.
5. **Cut.** Hold right click on the turret, or on the handwheel of the tailstock. The lathe cuts for as long as you hold and the shaft turns, and a faster shaft cuts faster. If you let go, or if the lathe is broken, the piece keeps the work you've done on it.

   > Lathe
   >
   > :msg[exlib:machine-tool-info-cutting]{0=turning 1=40}
6. **Take the piece.** When it's done, right click the chuck with an empty hand.

   > Lathe
   >
   > :msg[exlib:machine-tool-info-done]{0="Turned iron rod"}
7. **Clear the chips.** Right click the bed with an empty hand. You can melt iron and cast iron cuttings in the cupola as scrap.

A steel cutter lasts 600 jobs. When it's worn out, it drops among the chips. To take a cutter out before that, sneak and right click the tool post with an empty hand.

To send the tailstock back to its end, take the piece out, then sneak and right click the tailstock with an empty hand.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### The piece does not go in

- :msg[game:ingameerror-iiex-lathe-setfirst] This is a long piece, so right click the tailstock with it first.
- :msg[game:ingameerror-iiex-lathe-occupied] Take the old piece out first. Right click the chuck with an empty hand.
- :msg[game:ingameerror-iiex-lathe-nojob-bench]{0="this piece"} The lathe can't work this piece. Try the vice bench.

### Nothing is cut

- :msg[exlib:machine-tool-info-nodrive] The shaft isn't turning. Follow the line back to the wheel to find out why.
- :msg[exlib:machine-tool-info-overload] The wheel does drive the shaft, but the machines on the line need more than it gives, so everything on it stands still. Stop one of the other machines, or add another wheel.
- :msg[exlib:machine-tool-info-notool] Fit a cutter.
- :msg[exlib:machine-tool-needs-diagram]{0="Flat top roller diagram, Flat bottom roller diagram, ..."} Hold the diagram of the roll you want in your off hand, then start the cut again.
- :msg[iiex:lathe-info-bedfull] Right click the bed with an empty hand to take the cuttings.
- :msg[iiex:lathe-info-bedother]{0="Iron cuttings"} The bed keeps the cuttings of one metal at a time, so you need to take these before you cut another. Right click the bed with an empty hand.
- :msg[exlib:machine-tool-info-held]{0=turning 1=40} You let go of the button. Hold right click on the turret again.

### The tailstock stays

- :msg[game:ingameerror-iiex-lathe-homemounted] It's still holding a piece. Take the piece out first.
:::
