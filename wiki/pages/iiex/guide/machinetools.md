---
handbook: 20-machinetools
read: 9038ea140a
---

At the vice bench you bore an eye with the ratchet brace and cut teeth with file and chisel, one stroke at a time. The drilling machine and the shaping machine do that work on the line shaft's power. You can do without both: every part they give can also be made by hand. Build them when you make many gears and pulleys, and build the drilling machine first, because a gear is bored before its teeth are cut.

:::need
- A turning line shaft, and the leg vice on your vice bench
- :item[iiex:diagram-drillingpress] and :item[iiex:diagram-shaper], and the castings they give
- Dry cores for the drilling machine's column and head and the shaper's ram
- Bolts and nuts, iron rods, iron plates, brass bushes, turned iron rods and three feed screws
- A cast iron main shaft, a plain bearing, pinions, a spur gear and a belt
- A steel ingot for the drill bit
:::

:::have
- :pic{name=drillingpress.webp alt="The drilling machine"} :item[iiex:forming-drillingpress-n]
- :pic{name=shaper.webp alt="The shaping machine"} :item[iiex:forming-shaper-n]
- :pic{item="iiex:machinedrill-steel"} :item[iiex:machinedrill-steel]
:::

## Build the drilling machine

:::steps
1. **Cast the parts.** Draw the drilling machine diagram, carve its patterns and pour the castings. The column and the head are poured round a dry core, so make their core boxes from the same diagram.

   ::pic{name=machinetools-01.webp alt="The drilling machine castings laid out before the vice bench"}
2. **Work them in the vice.** The column, the brackets, the table, the head, the head frame, the sleeve and both cones are filed and scraped in the leg vice before they go in.

   ::pic{name=machinetools-02.webp alt="The drilling machine column casting on the vice bench beside the leg vice"}
3. **Lay the frame.** Put the diagram in the vice bench and lay the sole plate and bolts and nuts on their shadows. Work it with the wrench.

   ::grid{recipe=drillingpress}

   ::pic{name=machinetools-03.webp alt="The vice bench window with the drilling machine diagram, the sole plate and the bolts and nuts"}
4. **Place it.** It stands three blocks high and three deep. The line shaft joins at the back, behind the bed, at ground level.

   ::pic{name=machinetools-04.webp alt="The drilling machine frame placed, with the line shaft coming to its back"}
5. **Make the spindle set.** At the vice bench, from a turned iron rod and two brass bushes.

   ::grid{recipe=drillspindle}
6. **Raise the column, the brackets and the table.** Keep what a stage takes in your hotbar, hold its tool and right click the frame, once a stage.

   :key[rightmouse]

   ::takes{block=forming-drillingpress-n stage=2}

   ::takes{block=forming-drillingpress-n stage=3}

   ::takes{block=forming-drillingpress-n stage=4}

   ::pic{name=machinetools-06.webp alt="The column, brackets and table raised, with the block info listing what the next stage needs"}
7. **Join the drive.** A plain bearing and the tie carry the main shaft, and the base cone goes on it.

   ::takes{block=forming-drillingpress-n stage=5}

   ::takes{block=forming-drillingpress-n stage=6}

   ::pic{name=machinetools-07.webp alt="The main shaft and base cone fitted, joined to the line"}
8. **Mount the head.** The head with its frame, then the head shaft and the head cone.

   ::takes{block=forming-drillingpress-n stage=7}

   ::takes{block=forming-drillingpress-n stage=8}

   ::pic{name=machinetools-08.webp alt="The head, head shaft and head cone mounted on the column"}
9. **Fit the spindle.** The spindle set, the sleeve and the pinion of the capstan handle.

   ::takes{block=forming-drillingpress-n stage=9}

   ::pic{name=machinetools-09.webp alt="The spindle set and the capstan handle fitted"}
10. **Lay the belt.** The last stage is the belt over the cones.

    ::takes{block=forming-drillingpress-n stage=10}

    ::pic{name=machinetools-10.webp alt="The finished drilling machine with its belt over the cones"}
:::

## Drill your first piece

:::steps
11. **Smith a bit.** One steel ingot on the anvil gives :item[iiex:machinedrill-steel].

    ::pic{name=machinetools-11.webp alt="A hot drill bit being smithed on the anvil"}
12. **Fit it.** Hold the bit and right click the spindle.

    :key[rightmouse]

    ::pic{name=machinetools-12.webp alt="The crosshair on the empty spindle of the drilling machine"}
13. **Mount the piece.** Hold a gear blank, a pulley or a boss and right click the bed.

    :key[rightmouse]

    ::pic{name=machinetools-13.webp alt="A spur gear blank mounted on the bed, with the block info naming it"}
14. **Drill.** Hold right click on the lever. The drill goes down while you hold and the shaft turns, and stops where it is when you let go.

    :key[rightmouse]

    ::pic{name=machinetools-14.webp alt="The drill going down on the lever, with the block info reading Cutting"}
15. **Raise the drill.** When the block info says the piece is done, right click the lever once.

    :key[rightmouse]

    ::pic{name=machinetools-15.webp alt="The block info saying the piece is done and to raise the drill first"}
16. **Take the piece.** Right click the bed with an empty hand.

    :key[rightmouse]

    ::pic{name=machinetools-16.webp alt="The drill raised and the drilled blank ready to take off the bed"}
:::

The L16 line gear is drilled from both sides. Half way the block info tells you to turn it over: raise the drill, right click the bed to turn the piece, and hold the lever again. The L21 line gear is drilled by hand at the vice bench.

## Build the shaping machine

:::steps
17. **Cast the parts.** Draw the shaper diagram, carve its patterns and pour the castings. The ram is poured round a dry core.

    ::pic{name=machinetools-17.webp alt="The shaper castings laid out before the vice bench"}
18. **Work them in the vice.** The ways, the ram and the toolhead are scraped and filed in the leg vice, and so is a slide casting for the saddle. The frame and the standard go in as cast.

    ::pic{name=machinetools-18.webp alt="The shaper ways casting on the vice bench beside the leg vice"}
19. **Lay the frame.** At the vice bench, with the shaper diagram in the slot. Work it with the wrench, then the scraper.

    ::grid{recipe=shaper}

    ::pic{name=machinetools-19.webp alt="The vice bench window with the shaper diagram, the frame, the ways, the standard and bolts and nuts"}
20. **Place it.** It stands four blocks long and three high. The line shaft joins it from the side, at ground level.

    ::pic{name=machinetools-20.webp alt="The shaper frame placed, with the line shaft coming to its side"}
21. **Make the crank set.** At the vice bench, from a turned iron rod and two brass bushes.

    ::grid{recipe=shapercrank}
22. **Pay the stages.** Each is paid with the hammer: the saddle and the table, then the drive with its crank set and rocker, then the ram and the toolhead.

    :key[rightmouse]

    ::takes{block=forming-shaper-n stage=2}

    ::pic{name=machinetools-22a.webp alt="The saddle and table fitted, with the block info listing what the drive takes"}

    ::takes{block=forming-shaper-n stage=3}

    ::takes{block=forming-shaper-n stage=4}

    ::pic{name=machinetools-22.webp alt="The finished shaping machine on its line shaft"}
:::

## Shape your first piece

:::steps
23. **Fit a cutter.** The shaper takes the same :item[iiex:machinecutter-steel] as the lathe. Hold it and right click the tool head.

    :key[rightmouse]

    ::pic{name=machinetools-23.webp alt="The crosshair on the empty tool head of the finished shaper"}
24. **Mount a bored piece.** Hold it and right click the table. The cut starts by itself.

    :key[rightmouse]

    ::pic{name=machinetools-24.webp alt="A drilled spur gear blank mounted on the shaper with no drive yet"}
25. **Let it run.** The shaper needs no hand on it: it cuts as long as the shaft turns, and for a gear the block info counts the teeth.
26. **Take the piece.** When the block info says it is done, right click the table with an empty hand.

    :key[rightmouse]

    ::pic{name=machinetools-26.webp alt="The finished spur gear on the shaper, with the block info saying it is done"}
:::

A cast shaft goes the same way round: the shaper planes its faces, then the drilling machine bores it, and it comes off as a cast iron main shaft. At the vice bench a file and a ratchet brace do the same.

:::wrong
- :msg[exlib:machine-tool-info-nodrive] The shaft stands still. Go back along the line to the wheel.
- :msg[exlib:machine-tool-info-notool] There is no bit or cutter in the machine. Fit one.
- :msg[exlib:machine-tool-info-chips] Cuttings have filled it. Right click the heap on the sole plate of the drilling machine, or at the foot of the shaper.
- :msg[game:ingameerror-iiex-drillpress-raise] The drill is still down. Right click the lever first.
- :msg[game:ingameerror-iiex-drillpress-raiseturn] The drill is still down in a half-drilled piece. Right click the lever, then the bed.
- :msg[game:ingameerror-iiex-drillpress-occupied] Take the piece out first: right click the bed of the drilling machine or the table of the shaper with an empty hand.
:::

:::good
- A piece the machine has no job for is refused with its name. Work it at the vice bench or on the other machine.
- Bits and cutters wear a little with each piece. A worn-out one drops among the cuttings.
- To take the bit or the cutter out, hold nothing, then sneak and right click the spindle or the tool head.
- Iron and cast iron cuttings go back into the cupola as scrap.
:::
