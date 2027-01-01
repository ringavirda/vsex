---
stages:
  forming-shaper:
    - Saddle and table
    - Drive and crank
    - Ram and tool head
---

The shaping machine cuts gear teeth, cuts the key slots in the holes of pulleys and bosses, and planes flat faces. It works by itself, so you don't have to hold anything while it cuts. You can also do the same work by hand at the vice bench.

The [Bagge Blowing Machine](/current/bbm/machines/blower/) is a separate mod that needs this one. You cut some of its parts on this machine too.

:::before
- A line shaft that turns
- The shaper diagram, and a vice bench with its leg vice fitted
- A long flask and a pit flask for the castings, a dry core for the ram, and a slide casting for the saddle. The slide's pattern is on the shaper diagram
- A machine cutter, the same kind as for the lathe: one steel ingot on the anvil
- A way to drill gears and pulleys first, at the drilling machine or by hand

The machine is one block wide, four long and three high. When you place it, the table is on your side. The line shaft joins at ground level in the block behind the table, on the long side without the bolted cover.
:::

:::build
Finish the ways, the ram, the tool head and the slide casting in the leg vice. The other castings are ready as cast. Make the crank set at the vice bench as well. Then make the frame there, place it and build its three stages with the hammer.
:::

:::run
1. **Fit the cutter.** Hold it and right click the tool head.
2. **Mount the piece.** Hold it and right click the table. If the shaft is turning, the cut starts at once. For a gear, the block info counts the teeth.

   > Shaping machine
   >
   > :msg[exlib:machine-tool-info-cutting-teeth]{0="slotting" 1=9 2=24}
3. **Leave it.** The machine stops by itself when the piece is done.

   > Shaping machine
   >
   > :msg[exlib:machine-tool-info-done]{0="Spur gear"}
4. **Take the piece.** Right click the table with an empty hand. If you take a piece out early, or the machine is broken, the piece keeps the work you've done on it.

Two pieces need more than one machine:

- **A cast shaft** comes here first. The shaping machine planes it, and then you drill it.
- **A bevel gear** comes here last. You drill it, then turn it on the lathe, and then cut its teeth here.

Cuttings pile up at the foot of the machine. Right click them to pick them up, and melt them in the cupola as scrap. The cutter wears a little with each piece. To take it out, sneak and right click the tool head with an empty hand.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[exlib:machine-tool-info-nodrive] The shaft isn't turning. Follow the line back to the wheel to find out why.
- :msg[exlib:machine-tool-info-overload] The wheel does drive the shaft, but the machines on the line need more than it gives, so everything on it stands still. Stop one of the other machines, or add another wheel.
- :msg[exlib:machine-tool-info-notool] Fit a machine cutter. The last one may have worn out.
- :msg[game:ingameerror-iiex-toolpost-needscutter]{0="Steel drill bit"} That drill bit is for the drilling machine.
- :msg[exlib:machine-tool-info-chips] Take the cuttings from the foot of the machine.
- :msg[exlib:machine-tool-info-chips-other]{0="Brass cuttings"} The shaper keeps the cuttings of one metal at a time, so you need to take these from the foot of the machine before you cut another.
- :msg[game:ingameerror-iiex-shaper-occupied] Take the old piece out first. Right click the table with an empty hand.
- :msg[game:ingameerror-iiex-shaper-nojob]{0="Pinion blank"} You haven't drilled this blank yet, or the piece doesn't need any shaping.
:::
