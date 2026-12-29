---
stages:
  forming-shaper:
    - Saddle and table
    - Drive and crank
    - Ram and tool head
---

The shaping machine cuts the teeth of gears, slots the eyes of pulleys and bosses for their keys, and planes flat faces. It needs no hand on it while it cuts. The same work can be done by hand at the vice bench.

The [Bagge Blowing Machine](/current/bbm/machines/blower/), a separate mod that needs this one, has parts cut on this machine too.

:::before
- A line shaft that turns.
- The shaper diagram, and a vice bench with its leg vice fitted.
- A long flask and a pit flask for the castings, a dry core for the ram, and a slide casting for the saddle.
- A machine cutter, the same as the lathe's: one steel ingot on the anvil.
- A way to bore the gears and pulleys first, at the drilling machine or by hand.

The machine is one block wide, four long and three high. As you place it, the table comes toward you. The line shaft joins at ground level in the block behind the table, on the long side without the bolted cover.
:::

:::build
Work the ways, the ram, the tool head and the slide casting in the leg vice; the other castings are used as cast. Make the crank set at the vice bench as well. Then make the frame there, place it and pay its three stages with the hammer.
:::

:::run
1. **Fit the cutter.** Hold it and right click the tool head.
2. **Mount the piece.** Hold it and right click the table. The cut starts at once if the shaft turns, and for a gear the machine counts the teeth.

   > Shaping machine
   >
   > :msg[exlib:machine-tool-info-cutting-teeth]{0="slotting" 1=9 2=24}
3. **Leave it.** The machine stops by itself when the piece is done.

   > Shaping machine
   >
   > :msg[exlib:machine-tool-info-done]{0="Spur gear"}
4. **Take the piece.** Right click the table with an empty hand. A piece that you take out early, or that drops from a broken machine, keeps the work it has had.

A cast shaft comes here first: the shaping machine planes it, and then it is drilled. A bevel gear is bored and turned on the lathe before it comes here.

Cuttings gather at the foot of the machine. Right click them to take them; they go back into the cupola as scrap. The cutter wears with each piece. To take it out, hold nothing, then sneak and right click the tool head.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[exlib:machine-tool-info-nodrive] The shaft stands still. Go back along the line to the wheel.
- :msg[exlib:machine-tool-info-notool] Fit a machine cutter. The last one may have worn out.
- :msg[game:ingameerror-iiex-toolpost-needscutter]{0="Steel drill bit"} The drill bit belongs in the drilling machine.
- :msg[exlib:machine-tool-info-chips] Take the cuttings from the foot of the machine.
- :msg[game:ingameerror-iiex-shaper-occupied] Right click the table with an empty hand.
- :msg[game:ingameerror-iiex-shaper-nojob]{0="Pinion blank"} The blank has not been bored yet, or the piece needs no shaping.
:::
