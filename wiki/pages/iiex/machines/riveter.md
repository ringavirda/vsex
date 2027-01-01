---
stages:
  forming-riveter:
    - Shaft and gears
    - Press and levers
numbers:
  - label: Heat a heading rod or a small square to
    value: RollingTempC
    unit: C
  - label: Load on the shaft with nothing in the machine
    value: BenchStandingNm
    unit: N*m
---

The heading machine makes rivets from heading rods, and bolt blanks from small squares. You load a hot piece and the machine does the rest by itself. The die you fit decides which of the two it makes.

:::before
- A line shaft that turns. The line can run on through this machine to the next one
- The heading machine diagram, a vice bench, a long flask for the bed and the frames, and a floor flask for the small castings
- An iron plate, a steel plate and a hammer for each die
- Small squares and heading rods from the shear, and a fire to heat them

The machine is one block wide, three deep and two high. When you place it, the end with the die and the bin is on your side. The line shaft joins at the middle block, one block up, from either side.
:::

:::build
Make the frame at the vice bench and place it. Then build its two stages with the wrench. You can't join a line shaft before the first stage. If there's already a shaft on either side, the first stage uses shaft keys as well.
:::

:::run
1. **Make a die.** You make both dies in the hand grid from an iron plate, a steel plate and a hammer. The iron plate goes in the upper left corner and the steel plate below it. For the rivet die, put the hammer in the lower right corner. For the bolt die, put it in the upper right corner.
2. **Fit it.** Hold the die and right click the machine. If there's already another die in it, you get that one back.

   > Heading machine
   >
   > :msg[iiex:bench-die-fitted-riveter]{0="Rivet die"}
   >
   > :msg[iiex:bench-takes]{0="Heading rod"}
3. **Heat the iron.** Use heading rods with the rivet die and small squares with the bolt die. Heat them in the hollow fire forge until they glow brightly. The vanilla forge only takes the small squares.
4. **Load it.** Hold the hot piece and right click the low block at the front, where the die sits. The machine takes one piece and finishes it without you. If you keep holding right click, it takes the next one from your hand as soon as it's ready.

   > Heading machine
   >
   > :msg[iiex:bench-in-work]{0="Heading rod"}
   >
   > :msg[iiex:bench-stroking]{0="4.2"}
5. **Empty the bin.** Right click the bin beside the die with an empty hand. One heading rod gives one bundle of 4 rivets, and one small square gives one bundle of bolt blanks. The bin only holds one kind at a time, so empty it when you change the die.

To take the die out, sneak and right click the machine with an empty hand, anywhere but the bin. The dies don't wear.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:ingameerror-iiex-bench-otherdie-nailcutter] That die belongs to the nail machine, so it stays in your hand.
- :msg[game:ingameerror-iiex-bench-otherdie-boltcutter] That die belongs to the bolt cutter, so it stays in your hand.
- :msg[game:ingameerror-iiex-partworked-nailcutter] If you've started a nail plate, you have to finish it at the nail machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] If you've started a bolt blank, you have to finish it at the bolt cutter.
- :msg[game:ingameerror-iiex-bench-nodie-riveter] There's no die in the machine. Fit one first.
- :msg[game:ingameerror-iiex-bench-nojob-riveter] The die in the machine is the wrong one for this piece. Change it.
- :msg[iiex:bench-waiting] The shaft isn't turning. The machine starts when it turns.
- :msg[iiex:stroke-held] The shaft stopped halfway through. The machine goes on when the shaft turns again.
- :msg[iiex:stroke-held-cold] Right click the machine with a wrench to get the piece back, then heat it.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[game:ingameerror-iiex-bench-midstroke] The machine is still working on a piece of the other kind. Let it finish.
- :msg[game:ingameerror-iiex-bench-busy] The machine has stopped on a piece of the other kind. Get it out with a wrench.
- :msg[game:ingameerror-iiex-bench-binfull-other]{0="Rivets (4)" 1="Bolt blanks"} Empty the bin.
- :msg[game:ingameerror-iiex-bench-binfull-full]{0="Rivets (4)"} The bin is full. Empty it.
:::
