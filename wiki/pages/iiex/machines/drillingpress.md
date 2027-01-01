---
stages:
  forming-drillingpress:
    - Column
    - Brackets
    - Table
    - Bearing and tie
    - Main shaft and base cone
    - Head
    - Head shaft and head cone
    - Spindle and handle
    - Belt
---

The drilling machine drills the holes in gears, pulleys and flywheel bosses. It's also the last step in finishing a cast shaft, after the shaping machine has planed it. You can do the same work by hand at the vice bench. Build this machine before the shaping machine, because you have to drill a gear before you can cut its teeth.

The [Bagge Blowing Machine](/current/bbm/machines/blower/) is a separate mod that needs this one. You drill one of its parts on this machine too.

:::before
- A line shaft that turns
- The drilling machine diagram, and a vice bench with its leg vice fitted
- Small flasks, a long flask, a floor flask and a pit flask for the castings, and dry cores for the column and the head
- A steel ingot for the drill bit

The sole plate's pattern is on the drilling machine diagram too.

The machine is one block wide, three deep and three high. When you place it, the table is on your side. The line shaft joins at the back, behind the column, at ground level.
:::

:::build
Finish the castings in the leg vice before you use them. Only the sole plate and the tie are ready as cast. Make the spindle set at the vice bench too.

Then bolt the sole plate at the vice bench to make the frame, place it and build the stages. Some stages need the wrench, some the hammer, and three need no tool.
:::

:::run
1. **Fit the bit.** Smith one from a single ingot on the anvil. Then hold it and right click the spindle.
2. **Mount the piece.** Hold it and right click the table.
3. **Drill.** Hold right click on the lever at the side of the head. The drill goes down for as long as you hold and the shaft turns. If you let go, it stays where it is until you hold again.

   > Drilling machine
   >
   > :msg[exlib:machine-tool-info-cutting]{0="drilling" 1=40}
4. **Raise the drill.** When the piece is done, right click the lever once.

   > Drilling machine
   >
   > :msg[iiex:drillpress-info-raise]{0="Drilled pinion blank"}
5. **Take the piece.** Right click the table with an empty hand.

You have to drill the L16 line gear from both sides. The machine stops halfway. Raise the drill, right click the table to turn the gear over, then hold the lever again.

You can take a piece out before it's done. It remembers how deep the hole is, and so does a piece that drops when the machine is broken.

Cuttings pile up on the sole plate. Right click them to pick them up, and melt them in the cupola as scrap. The bit wears a little with each piece. To take it out, sneak and right click the spindle with an empty hand.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[exlib:machine-tool-info-nodrive] The shaft isn't turning. Follow the line back to the wheel to find out why.
- :msg[exlib:machine-tool-info-overload] The wheel does drive the shaft, but the machines on the line need more than it gives, so everything on it stands still. Stop one of the other machines, or add another wheel.
- :msg[exlib:machine-tool-info-notool] Fit a drill bit. The last one may have worn out.
- :msg[game:ingameerror-iiex-drillpress-needsbit]{0="Iron machine cutter"} That cutter is for the lathe or the shaping machine.
- :msg[exlib:machine-tool-info-held]{0="drilling" 1=40} You let go of the lever. Hold it again.
- :msg[exlib:machine-tool-info-chips] Take the cuttings off the sole plate.
- :msg[exlib:machine-tool-info-chips-other]{0="Brass cuttings"} The sole plate keeps the cuttings of one metal at a time, so you need to take these off before you drill another.
- :msg[iiex:drillpress-info-raiseturn]{0="L16 line gear casting"} Right click the lever, then the table, and go on drilling.
- :msg[game:ingameerror-iiex-drillpress-raise] Right click the lever, then the table.
- :msg[game:ingameerror-iiex-drillpress-raiseturn] Right click the lever, then the table.
- :msg[game:ingameerror-iiex-drillpress-occupied] Right click the table with an empty hand.
- :msg[game:ingameerror-iiex-drillpress-nojob]{0="Spur gear"} The piece doesn't need drilling, or it's a cast shaft that you haven't planed yet.
- :msg[game:ingameerror-iiex-drillpress-nojob-bench]{0="L21 line gear casting"} This gear is too big for the machine. Drill it by hand at the vice bench.
:::
