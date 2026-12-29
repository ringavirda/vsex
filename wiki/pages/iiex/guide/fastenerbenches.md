---
handbook: 19-fastenerbenches
read: 3d83a18414
---

Every bolt so far was threaded by hand with the screw plate, every nail came from the anvil. Three machines on the line shaft take that work over: the heading machine heads rivets and bolt blanks, the bolt cutter threads the blanks into bolts and nuts, and the nail machine cuts nails. Build the heading machine first: it makes two of the goods, and its stock comes from the grooved roll set alone.

:::need
- A turning line shaft, or a line driven from it by a belt on a :item[iiex:pulley-1-main]
- :item[iiex:diagram-riveter], :item[iiex:diagram-boltcutter] and :item[iiex:diagram-nailcutter], and the castings they give
- Small squares, heading rods and nail plates from the :item[iiex:forming-rollingmill-n] and the :item[iiex:forming-shear-n]
- The :item[iiex:furnace-hollowfire-n], to heat them
- Iron and steel plates and a hammer for the dies, a steel ingot for the thread die
:::

:::have
- :pic{name=riveter.webp alt="The heading machine"} :item[iiex:forming-riveter-w]
- :pic{name=boltcutter.webp alt="The bolt cutter"} :item[iiex:forming-boltcutter-s]
- :pic{name=nailcutter.webp alt="The nail machine"} :item[iiex:forming-nailcutter-s]
:::

## Build the heading machine

:::steps
1. **Cast the parts.** Draw the heading machine diagram, carve its patterns and pour the castings.

   ::pic{name=fastenerbenches-01.webp alt="The heading machine castings laid out before the vice bench"}
2. **Lay the frame.** At the vice bench, lay the frame castings with bolts and nuts, and work them with the file and the wrench.

   ::grid{recipe=riveter}

   ::pic{name=fastenerbenches-02.webp alt="The vice bench window with the heading machine diagram, the bed, the two frames and two bolts and nuts"}
3. **Place it.** It is three blocks long. Keep what a stage takes in your hotbar, hold the wrench and right click it. The shaft comes first; then the line shaft joins the machine, and can run on from its other side.

   :key[rightmouse]

   ::takes{block=forming-riveter-w stage=2}

   ::takes{block=forming-riveter-w stage=3}

   ::pic{name=fastenerbenches-03.webp alt="The finished heading machine on its line shaft"}
:::

## Head rivets and bolt blanks

:::steps
4. **Make a die.** The die decides what the machine makes. An iron plate, a steel plate and a hammer in the hand grid make a :item[iiex:die-rivet] or a :item[iiex:die-bolt], by where you lay them.

   ::grid{recipe=die pick=iiex:die-rivet}

   ::grid{recipe=die pick=iiex:die-bolt}
5. **Fit it.** Hold the die and right click the machine. Sneak and right click with an empty hand takes it back. A die made for another machine stays in your hand, and a message names its machine.

   :key[rightmouse]

   ::pic{name=fastenerbenches-05.webp alt="The block info of the heading machine reading that the rivet die is fitted"}
6. **Heat the stock.** The rivet die takes a :item[iiex:headingrod], the bolt die a :item[iiex:smallsquare]. Heat it to :value[RollingTempC] C or more in the hollow fire.
7. **Load it.** Hold the hot piece and right click the working face, where the die sits. The heading machine then runs by itself, and the finished :item[iiex:rivet] or :item[iiex:boltblank] drop into its bin.

   :key[rightmouse]
8. **Empty the bin.** Right click the bin with an empty hand. It holds one kind at a time, so empty it when you change the die.

   :key[rightmouse]

   ::pic{name=fastenerbenches-08.webp alt="The crosshair on the heading machine, with rivets in its bin"}
:::

## Build the bolt cutter

:::steps
9. **Lay the frame.** Draw the bolt cutter diagram and pour its castings. At the vice bench, lay them with bolts and nuts and work them with the tools the window names.

   ::grid{recipe=boltcutter}

   ::pic{name=fastenerbenches-09.webp alt="The vice bench window with the bolt cutter diagram, the bed, the head, the legs and two bolts and nuts"}
10. **Place it and pay its stages.** Three stages, all with the wrench. The line shaft joins it at one end only.

    ::takes{block=forming-boltcutter-s stage=2}

    ::takes{block=forming-boltcutter-s stage=3}

    ::takes{block=forming-boltcutter-s stage=4}

    ::pic{name=fastenerbenches-10.webp alt="The finished bolt cutter on its line shaft"}
11. **Smith a thread die.** One steel ingot on the anvil gives a :item[iiex:threaddie-steel]. Fit it as the heading machine's die.

    ::pic{name=fastenerbenches-11.webp alt="A hot thread die being smithed on the anvil"}
:::

## Thread bolts

:::steps
12. **Hold the blanks.** Bolt blanks go in cold. Hold them and keep right click down on the die or its handle.

    :key[rightmouse]

    ::pic{name=fastenerbenches-12.webp alt="The bolt cutter loaded with bolt blanks"}
13. **Keep holding.** The machine works only while you hold. If you let go, the blanks stay in it; hold right click there again with an empty hand to go on.
14. **Take the bolts.** They drop into the bin as :item[iiex:bolt]. Right click the bin with an empty hand.

    ::pic{name=fastenerbenches-14.webp alt="The crosshair on the bolt cutter's bin, holding bolts and nuts"}
:::

The thread die wears with each bundle. A worn-out die gives bits of its metal back, with a chisel in the hand grid. The other dies do not wear.

## Build the nail machine

:::steps
15. **Lay the frame.** Draw the nail machine diagram, pour its castings and lay them at the vice bench with bolts and nuts, worked with the file and the wrench.

    ::grid{recipe=nailcutter}

    ::pic{name=fastenerbenches-15.webp alt="The vice bench window with the nail machine diagram, the walls, the deck and the bolts and nuts"}
16. **Place it and pay its stages.** Two stages, both with the wrench. The line shaft joins it at one end only.

    ::takes{block=forming-nailcutter-s stage=2}

    ::takes{block=forming-nailcutter-s stage=3}

    ::pic{name=fastenerbenches-16.webp alt="The finished nail machine on its line shaft"}
17. **Make the cutters.** An iron plate, a steel plate and a hammer in the hand grid, and fit them as a die.

    ::grid{recipe=die pick=iiex:nailcutters}

    ::pic{name=fastenerbenches-17.webp alt="The nail machine with its cutters fitted"}
:::

## Cut nails

:::steps
18. **Heat a nail plate.** The shear cuts :item[iiex:nailplate] from plate bar. Heat it in the hollow fire.
19. **Cut it.** Hold the plate and keep right click down on the working face until the nails and strips drop into the bin.

    :key[rightmouse]

    ::pic{name=fastenerbenches-19.webp alt="A hot nail plate in the nail machine"}
20. **Or stop.** If you let go, the plate comes back to you with the work done so far kept on it.
:::

The nail machine and the bolt cutter stand at the end of a line, or take a belt.

:::wrong
- :msg[iiex:bench-waiting] The shaft does not turn. The piece stays in the press and goes on when it does.
- :msg[iiex:bench-held-stalled] The shaft does not turn while you hold.
- :msg[iiex:stroke-held-cold] Right click the machine with a wrench to get the piece back, and heat it.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[iiex:bench-unheld] Hold right click on the machine to work it.
- :msg[game:ingameerror-iiex-bench-otherdie-riveter]
- :msg[game:ingameerror-iiex-bench-otherdie-boltcutter]
- :msg[game:ingameerror-iiex-bench-otherdie-nailcutter]
- :msg[game:ingameerror-iiex-bench-nodie-riveter]
- :msg[game:ingameerror-iiex-bench-nodie-boltcutter]
- :msg[game:ingameerror-iiex-bench-nodie-nailcutter]
- :msg[game:ingameerror-iiex-bench-nojob-riveter]
- :msg[game:ingameerror-iiex-bench-midstroke]
- :msg[game:ingameerror-iiex-bench-busy]
- :msg[game:ingameerror-iiex-bench-binfull-full]{0=rivets} Empty the bin.
- :msg[game:ingameerror-iiex-bench-binfull-other]{0=rivets 1=bolts} Empty the bin when you change the die.
:::

:::good
- Bolts and nuts from the bolt cutter are the same bundles you threaded by hand at the vice bench.
- The heading machine passes the drive on, so the line can run through it to the next machine.
:::
