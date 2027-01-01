---
handbook: 16-lathe
read: "30ce54efc7"
---

Before you can build a rolling mill, you need an engine lathe, because the mill's rolls, screws and chocks (the blocks that hold the rolls) can only be made on one. So far you've made round parts by hand with a file, while the lathe cuts them and bores holes on the power of your line shaft.

The lathe itself doesn't take any steel, but it can't cut anything without a steel cutter. So it's best to get at least one steel ingot under way while you're still building.

:::need
- A turning line shaft, and the leg vice on your vice bench
- :item[iiex:diagram-lathe], and the castings you make from it
- Bolts and nuts, iron rods, iron plates and brass bushes
- A steel ingot for the cutter
:::

:::have
- :pic{name=lathe.webp alt="The engine lathe"} :item[iiex:forming-lathe-n]
- :pic{item="iiex:machinecutter-steel"} :item[iiex:machinecutter-steel]
:::

## Making the frame

:::steps
1. **Cast the parts.** The main parts of the lathe are castings, so you first need to draw the lathe diagram and cut its patterns. Then pour the castings in the flasks.

   ::pic{name=lathe-01.webp alt="The lathe castings laid out before the vice bench: bed section, headstock, sole plate and smaller parts"}
2. **Work them in the vice.** You can use the sole plates as they are, but first you have to finish the bed sections and the headstock, which is the upright at one end that turns the piece you cut. File and scrape them in the leg vice.

   ::pic{name=lathe-02.webp alt="A bed section on the vice bench beside the leg vice"}
3. **Lay the frame.** When you have all of these ready, put the diagram in the vice bench and lay the castings and the bolts and nuts on their shadows. Work it with the wrench first, then the scraper, and you'll get the frame that the rest of the lathe is built on.

   ::grid{recipe=lathe}

   ::pic{name=lathe-03.webp alt="The vice bench window with the lathe diagram, six half sole plates, five bed sections, the headstock and three bolts and nuts"}
4. **Place it.** The lathe needs a place six blocks long and two deep. Before you put the frame down, think about where your line comes in, because the line shaft can only join the lathe at ground level, at the end with the headstock. If the headstock is at the wrong end, sprint and right click while you hold the frame to move it to the other end of the bed. See [Turning a machine in your hand](/current/iiex/guide/building/).

   ::pic{name=lathe-04.webp alt="The lathe frame placed, with the line shaft coming to its headstock end"}
:::

## Building the lathe up

It's best to have the parts for the stages ready beforehand. Some of them are castings that you finish in the vice, some you make at the vice bench and some you smith at the anvil.

:::steps
5. **Make the spindle set.** You need the spindle set for the very first stage, so make it before you start. At the vice bench, put it together from a turned iron rod and two brass bushes.

   ::grid{recipe=lathespindle}
6. **Build the first stage.** Now you can build on the frame itself. Keep the materials in your hotbar, hold a hammer and right click the frame.

   :key[rightmouse]

   ::takes{block=forming-lathe-n stage=2}

   ::pic{name=lathe-06.webp alt="The frame with the spindle set and tailstock on it, and the block info listing what the next stage needs"}
7. **Join the drive.** The second stage connects the lathe to your line. For it you need a cast iron main shaft and the gears that turn the spindle.

   ::takes{block=forming-lathe-n stage=3}

   ::pic{name=lathe-07.webp alt="The gears fitted at the headstock, with the drive shaft joined to the line"}
8. **Fit the carriage.** The carriage is the part that moves the cutter along the piece. Before you can fit it, you have to finish the saddle, the cross slide and the brackets in the vice, and make the feed screws and pinions at the bench.

   ::takes{block=forming-lathe-n stage=4}

   ::pic{name=lathe-08.webp alt="The carriage fitted on the bed with its feed screw"}
9. **Finish it.** For the last stage, you need a few forged parts: smith the rack bars, crank handles and the lever at the anvil.

   ::takes{block=forming-lathe-n stage=5}

   ::pic{name=lathe-09.webp alt="The finished engine lathe on its line shaft"}
:::

## Getting steel

Before the lathe can cut, it needs a cutter, and you can only make one from steel. From here on the cutters, bits, blades and dies of all the machines are made from it, though your hand tools can still be iron.

You get steel from the vanilla cementation furnace, which takes a few days to turn iron ingots into blister steel. You then work the blister steel into steel on the anvil.

## Fitting a cutter

:::steps
10. **Smith a cutter.** One steel ingot is enough to smith a :item[iiex:machinecutter-steel] on the anvil.

    ::pic{name=lathe-10.webp alt="A hot cutter being smithed on the anvil"}
11. **Fit it.** Hold the cutter and right click the tool post, which is the holder for it. If you want it back, sneak and right click the tool post with an empty hand.

    :key[rightmouse]

    ::pic{name=lathe-11.webp alt="The crosshair on the empty tool post of the finished lathe"}
:::

## Mounting a piece

:::steps
12. **Mount a short piece.** How you mount a piece depends on its length. For a short one, such as a bush blank or a chock, you only need the chuck, the clamp that holds and turns the piece. Hold the piece and right click the chuck.

    :key[rightmouse]

    ::pic{name=lathe-12.webp alt="A brass bush blank held in the chuck"}
13. **Or mount a long one.** A rod, a screw blank or a :item[iiex:castrollerblank] is too long for the chuck alone, so you have to hold it at both ends. The far end sits in the tailstock, which has to stand at the right distance before you mount the piece. Right click the tailstock with the piece first, and you'll see it move up to fit the length. Then right click the chuck with the same piece.

    :key[rightmouse]

    ::pic{name=lathe-13.webp alt="An iron rod held between the chuck and the tailstock"}
:::

## Choosing a roll

:::steps
14. **Choose the roll, for a roller blank.** You can make any of five rolls from the same roller blank, so you have to show the lathe which one you want. Draw the diagram of that roll, such as the :item[iiex:diagram-item-rollersflat-top], and hold it in your off hand when you start the cut.

    ::pic{name=lathe-14.webp alt="A roller blank held between the chuck and the tailstock"}
:::

## Cutting

:::steps
15. **Cut.** Once the piece is mounted, hold right click on the turret, which is the slide that carries the cutter, or on the tailstock's handwheel. The lathe cuts for as long as you hold and the shaft turns. You don't have to do it all in one go, because the piece keeps its progress if you let go.

    :key[rightmouse]

    ::pic{name=lathe-15.webp alt="The lathe cutting the rod, with the block info reading Cutting"}
16. **Take the piece.** When the block info says it's done, right click the chuck with an empty hand to take the piece out.

    :key[rightmouse]

    ::pic{name=lathe-16.webp alt="The finished iron rod between the chuck and the tailstock, with the block info telling the player to take it out"}
:::

The tailstock stays where you set it, so if the next piece is the same, you can mount it right away. If you want the tailstock back in its place, take the piece out first, then sneak and right click the tailstock with an empty hand.

While you work, the cuttings pile up on the bed. Don't throw them away, because you can melt iron and cast iron cuttings in the cupola as scrap. To pick them up, right click the bed with an empty hand.

## Parts for the rolling mill

Now you can cut the parts you need before you can use the mill: the rolls for at least one roll set, the mill's chocks and screws, and the threaded screw boxes that the screws turn in.

:::wrong
- :msg[game:ingameerror-iiex-lathe-setfirst]
- :msg[exlib:machine-tool-info-nodrive] The shaft isn't turning. Follow the line back to the wheel to find out why.
- :msg[exlib:machine-tool-info-overload] The wheel does drive the shaft, but the machines on the line need more than it gives, so everything on it stands still. Stop one of the other machines, or add another wheel.
- :msg[exlib:machine-tool-info-notool] The tool post is empty, so you need to fit a cutter.
- :msg[iiex:lathe-info-bedfull] There's no more room for cuttings. Right click the bed with an empty hand to clear them out.
- :msg[iiex:lathe-info-bedother]{0="Iron cuttings"} There's room left, but the bed keeps the cuttings of one metal at a time. Right click it with an empty hand to clear them out, and then you can cut the new metal.
- :msg[game:ingameerror-iiex-lathe-occupied]
- :msg[game:ingameerror-iiex-lathe-homemounted]
:::

:::good
- Every job wears the cutter a little, so it's worth having a spare one. When a cutter is worn out, it drops among the cuttings.
- If you want to know what else you can make, the lathe's own page lists everything.
:::
