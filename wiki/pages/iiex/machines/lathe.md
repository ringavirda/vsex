---
stages:
  forming-lathe:
    - Spindle and tailstock
    - Drive gears
    - Carriage
    - Rack and handles
---

The engine lathe turns metal round and bores it true. The rolls, the chocks and the screws of the rolling mill are cut on it, so it comes before the mill. The line shaft turns the piece, and you feed the cutter by hand.

The [Bagge Blowing Machine](/current/bbm/machines/blower/), a separate mod that needs this one, has parts cut on the lathe too.

:::before
- The lathe diagram, and a vice bench with its leg vice for the castings.
- The long flask and the floor flask.
- A vanilla anvil for the rack bars, the crank handles, the lever and the cutter.
- A hammer for the stages.
- A line shaft that turns.
- A steel machine cutter, smithed from one steel ingot.

The lathe is six blocks long, two deep and two high. The line shaft joins it at ground level, at the end where the headstock and the gears stand. The turret stands out on one of the long sides, so keep that side clear to stand at.
:::

:::build
Make the frame at the vice bench and place it. The rest is paid on the frame with the hammer. Make the lathe spindle set first, also at the vice bench: the first stage takes it.

With the frame in your hand, sprint and right click moves the headstock and the shaft end to the other end of the bed. See [Turning a machine in your hand](/current/iiex/guide/building/).
:::

:::run
1. **Fit the cutter.** Right click the tool holder with it.
2. **Mount a short piece.** Right click the chuck with a bush blank, a bevel gear blank, a screw box blank or a chock.
3. **Or mount a long one.** A rod, a screw blank or a roller blank is held at both ends. Right click the tailstock with the piece first, and the tailstock moves to its length. Then right click the chuck with it.
4. **Choose the roll.** A roller blank can become any of five rolls. Hold the diagram of the one you want in your off hand when you begin the cut. The diagram is not used up.
5. **Cut.** Hold right click on the turret, or on the handwheel of the tailstock. The cut goes on while you hold and the shaft turns, and a faster shaft cuts faster. When you let go, the piece keeps its progress, and it keeps it too if the lathe is broken.

   > Lathe
   >
   > :msg[exlib:machine-tool-info-cutting]{0=turning 1=40}
6. **Take the piece.** When it is done, right click the chuck with an empty hand.

   > Lathe
   >
   > :msg[exlib:machine-tool-info-done]{0="Turned iron rod"}
7. **Clear the chips.** Right click the bed with an empty hand. Iron and cast iron cuttings go back into the cupola as scrap.

A steel cutter lasts 600 jobs. A worn-out cutter drops among the chips. To take a cutter out before that, hold nothing, then sneak and right click the tool holder. To send the tailstock home, take the piece out, then sneak and right click the tailstock with an empty hand.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### The piece does not go in

- :msg[game:ingameerror-iiex-lathe-setfirst] Long pieces need the tailstock.
- :msg[game:ingameerror-iiex-lathe-occupied] Right click the chuck with an empty hand.
- :msg[game:ingameerror-iiex-lathe-nojob-bench]{0="this piece"} Not every casting is lathe work.

### Nothing is cut

- :msg[exlib:machine-tool-info-nodrive] The shaft stands still. Go back along the line to the wheel.
- :msg[exlib:machine-tool-info-notool] Fit a cutter.
- :msg[exlib:machine-tool-needs-diagram]{0="Flat top roller diagram, Flat bottom roller diagram, ..."} Hold the diagram of the roll you want, then begin the cut again.
- :msg[iiex:lathe-info-bedfull] Right click the bed with an empty hand and take the cuttings.
- :msg[exlib:machine-tool-info-held]{0=turning 1=40} You have let go. Hold right click on the turret again.

### The tailstock stays

- :msg[game:ingameerror-iiex-lathe-homemounted] A mounted piece holds it.
:::
