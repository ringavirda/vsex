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

The drilling machine bores the eyes of gears, pulleys and bosses, and it turns a planed cast shaft into a line shaft. The same work can be done by hand at the vice bench. Build this one before the shaping machine: a gear is bored before its teeth are cut.

The [Bagge Blowing Machine](/current/bbm/machines/blower/), a separate mod that needs this one, has a part drilled on this machine too.

:::before
- A line shaft that turns.
- The drilling machine diagram, and a vice bench with its leg vice fitted.
- Small flasks, a long flask, a floor flask and a pit flask for the castings, and dry cores for the column and the head.
- A steel ingot for the drill bit.

The machine is one block wide, three deep and three high. As you place it, the table comes toward you. The line shaft joins at the back, behind the column, at ground level.
:::

:::build
Most of the castings are worked in the leg vice before they go in; only the sole plate and the tie are used as cast. Make the spindle set at the vice bench too. Then bolt the sole plate for the frame, place it and pay the stages. Some take the wrench, some the hammer, and three take no tool.
:::

:::run
1. **Fit the bit.** Smith one from a single ingot on the anvil. Then hold it and right click the spindle.
2. **Mount the piece.** Hold it and right click the table.
3. **Drill.** Keep right click down on the lever at the side of the head. The drill goes down while you hold and the shaft turns. Let go, and it stays where it is until you hold again.

   > Drilling machine
   >
   > :msg[exlib:machine-tool-info-cutting]{0="drilling" 1=40}
4. **Raise the drill.** Right click the lever once when the piece is done.

   > Drilling machine
   >
   > :msg[iiex:drillpress-info-raise]{0="Drilled pinion blank"}
5. **Take the piece.** Right click the table with an empty hand.

The L16 line gear is drilled from both sides. Half way the machine stops: raise the drill, right click the table to turn the gear over, and hold the lever again.

You can take a piece out before it is done. It keeps the depth it has, as does a piece that drops from a broken machine.

Cuttings gather on the sole plate. Right click them to take them; they go back into the cupola as scrap. The bit wears with each piece. To take it out, hold nothing, then sneak and right click the spindle.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[exlib:machine-tool-info-nodrive] The shaft stands still. Go back along the line to the wheel.
- :msg[exlib:machine-tool-info-notool] Fit a drill bit. The last one may have worn out.
- :msg[game:ingameerror-iiex-drillpress-needsbit]{0="Iron machine cutter"} The cutter belongs in the lathe or the shaping machine.
- :msg[exlib:machine-tool-info-held]{0="drilling" 1=40} You let go of the lever. Hold it again.
- :msg[exlib:machine-tool-info-chips] Take the cuttings off the sole plate.
- :msg[iiex:drillpress-info-raiseturn]{0="L16 line gear casting"} Right click the lever, then the table, and drill on.
- :msg[game:ingameerror-iiex-drillpress-raise] Right click the lever, then the table.
- :msg[game:ingameerror-iiex-drillpress-raiseturn] Right click the lever, then the table.
- :msg[game:ingameerror-iiex-drillpress-occupied] Right click the table with an empty hand.
- :msg[game:ingameerror-iiex-drillpress-nojob]{0="Spur gear"} The piece needs no drilling, or a cast shaft has not been planed yet.
- :msg[game:ingameerror-iiex-drillpress-nojob-bench]{0="L21 line gear casting"} This gear is too large for the machine.
:::
