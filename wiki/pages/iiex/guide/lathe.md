---
handbook: 16-lathe
read: 851a0a65b6
---

Up to now every round part was filed round by hand. The engine lathe turns it true on the line shaft's power, and it is the only way to the rolls, chocks and screws of the rolling mill. Build it before the mill.

:::need
- A turning line shaft, and the leg vice on your vice bench
- :item[iiex:diagram-lathe], and the castings it gives
- Bolts and nuts, iron rods, iron plates and brass bushes
- A steel ingot for the cutter
:::

:::have
- :pic{name=lathe.webp alt="The engine lathe"} :item[iiex:forming-lathe-n]
- :pic{item="iiex:machinecutter-steel"} :item[iiex:machinecutter-steel]
:::

## Build the frame

:::steps
1. **Cast the parts.** Draw the lathe diagram, carve its patterns and pour the castings in the flasks.

   ::pic{name=lathe-01.webp alt="The lathe castings laid out before the vice bench: bed section, headstock, sole plate and smaller parts"}
2. **Work them in the vice.** The bed sections and the headstock are filed and scraped in the leg vice before they go in. The sole plates go in as cast.

   ::pic{name=lathe-02.webp alt="A bed section on the vice bench beside the leg vice"}
3. **Lay the frame.** Put the diagram in the vice bench and lay the castings and bolts and nuts on their shadows. Work it with the wrench, then the scraper.

   ::grid{recipe=lathe}

   ::pic{name=lathe-03.webp alt="The vice bench window with the lathe diagram, six half sole plates, five bed sections, the headstock and three bolts and nuts"}
4. **Place it.** The lathe is six blocks long and two deep. The line shaft joins it at ground level, at the end where the headstock stands, so put it where your line can reach. With the frame in your hand, sprint and right click moves the headstock and the shaft end to the other end of the bed. See [Turning a machine in your hand](/current/iiex/guide/building/).

   ::pic{name=lathe-04.webp alt="The lathe frame placed, with the line shaft coming to its headstock end"}
:::

## Build it up

:::steps
5. **Make the spindle set.** At the vice bench, from a turned iron rod and two brass bushes. It goes in at the next stage.

   ::grid{recipe=lathespindle}
6. **Pay the first stage.** Keep what it takes in your hotbar, hold a hammer and right click the frame.

   :key[rightmouse]

   ::takes{block=forming-lathe-n stage=2}

   ::pic{name=lathe-06.webp alt="The frame with the spindle set and tailstock on it, and the block info listing what the next stage needs"}
7. **Join the drive.** The second stage takes a cast iron main shaft and the gears that drive the spindle.

   ::takes{block=forming-lathe-n stage=3}

   ::pic{name=lathe-07.webp alt="The gears fitted at the headstock, with the drive shaft joined to the line"}
8. **Fit the carriage.** The saddle, the cross slide and the brackets come from the vice; the feed screws and pinions from the bench.

   ::takes{block=forming-lathe-n stage=4}

   ::pic{name=lathe-08.webp alt="The carriage fitted on the bed with its feed screw"}
9. **Finish it.** Rack bars, crank handles and the lever are smithed at the anvil.

   ::takes{block=forming-lathe-n stage=5}

   ::pic{name=lathe-09.webp alt="The finished engine lathe on its line shaft"}
:::

## Turn your first piece

:::steps
10. **Smith a cutter.** One steel ingot on the anvil gives :item[iiex:machinecutter-steel].

    The cutters, bits, blades and dies of the machines all need steel, while the hand tools can still be made of iron. Steel comes from vanilla's cementation furnace, which turns iron ingots into blister steel for the anvil to work into steel.

    ::pic{name=lathe-10.webp alt="A hot cutter being smithed on the anvil"}
11. **Fit it.** Hold the cutter and right click the tool post.

    :key[rightmouse]

    ::pic{name=lathe-11.webp alt="The crosshair on the empty tool post of the finished lathe"}
12. **Mount a short piece.** A bush blank or a chock goes straight in: hold it and right click the chuck.

    :key[rightmouse]

    ::pic{name=lathe-12.webp alt="A brass bush blank held in the chuck"}
13. **Or mount a long one.** A rod, a screw blank or a :item[iiex:castrollerblank] is held at both ends. Right click the tailstock with it first, and the tailstock moves up to fit it. Then right click the chuck with the piece.

    :key[rightmouse]

    ::pic{name=lathe-13.webp alt="An iron rod held between the chuck and the tailstock"}
14. **Choose the roll, for a roller blank.** It can become any of five rolls. Draw the diagram of the one you want, such as :item[iiex:diagram-item-rollersflat-top], and hold it in your off hand when you start the cut.

    ::pic{name=lathe-14.webp alt="A roller blank held between the chuck and the tailstock"}
15. **Cut.** Hold right click on the turret, the slide that carries the cutter, or on the tailstock's handwheel. The cut goes on while you hold and the shaft turns. Let go, and the piece keeps its progress.

    :key[rightmouse]

    ::pic{name=lathe-15.webp alt="The lathe cutting the rod, with the block info reading Cutting"}
16. **Take the piece.** When the block info says it is done, right click the chuck with an empty hand.

    :key[rightmouse]

    ::pic{name=lathe-16.webp alt="The finished iron rod between the chuck and the tailstock, with the block info telling the player to take it out"}
:::

The cuttings fall on the bed. Right click the bed with an empty hand to take them; iron and cast iron cuttings go back into the cupola as scrap. The lathe's own page tells every job it does.

:::wrong
- :msg[game:ingameerror-iiex-lathe-setfirst]
- :msg[exlib:machine-tool-info-nodrive] The shaft stands still. Go back along the line to the wheel.
- :msg[exlib:machine-tool-info-notool] The tool post is empty. Fit a cutter.
- :msg[iiex:lathe-info-bedfull] Right click the bed with an empty hand and take the cuttings.
- :msg[game:ingameerror-iiex-lathe-occupied]
- :msg[game:ingameerror-iiex-lathe-homemounted]
:::

:::good
- Every job wears the cutter a little. A worn-out one drops among the cuttings.
- To take the cutter out, hold nothing, then sneak and right click the tool post.
- To send the tailstock home, take the piece out, then sneak and right click the tailstock with an empty hand.
- For the mill you need the rolls of one roll set at least, its chocks and its screws, and the screw boxes threaded.
:::
