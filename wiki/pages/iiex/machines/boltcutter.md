---
stages:
  forming-boltcutter:
    - Spindles
    - Carriages
    - Trip rods and vice screws
numbers:
  - label: Load on the shaft with nothing in the machine
    value: BenchStandingNm
    unit: N*m
---

The bolt cutter cuts the threads on bolt blanks and turns them into bolts and nuts. It works on cold iron. It does the same job as the screw plate at the vice bench, but with the power of the line shaft, and it runs for as long as you hold the button.

:::before
- A line shaft that turns and ends at this machine, or a belt from a shaft that passes by
- The bolt cutter diagram, a vice bench, a long flask for the bed and the head, and a floor flask for the legs and the carriages
- A steel ingot for a thread die
- Bolt blanks from the heading machine or the anvil

The machine is three blocks wide, three long with its bin, and two high. The line shaft joins it at the end away from the bin, in the middle, at ground level.

If you place it on open ground, the bin ends up on your side. If you hold it at the end of a line shaft instead, it turns itself to join that shaft. Sneak and right click places it.
:::

:::build
Make the frame at the vice bench and place it. Then build its three stages with the wrench. You can't join a line shaft before the first stage. If there's already a shaft at that end, the first stage uses shaft keys as well.
:::

:::run
1. **Fit a thread die.** Smith one from a single ingot on the anvil. Then hold it and right click the machine.

   > Bolt cutter
   >
   > :msg[iiex:bench-die-fitted-boltcutter]{0="Steel thread die"}
   >
   > :msg[iiex:bench-takes]{0="Bolt blanks"}
2. **Thread the blanks.** Hold the blanks, then hold right click on the carriages, between the hand wheels. The machine takes one bundle at a time and moves on to the next for as long as you hold.

   > Bolt cutter
   >
   > :msg[iiex:bench-in-work]{0="Bolt blanks"}
   >
   > :msg[iiex:bench-stroking]{0="4.2"}
3. **Stop when you like.** If you let go, the blanks stay in the machine. To go on, hold right click there again, with an empty hand or with more blanks. If you want the blanks back instead, use a wrench.

   > Bolt cutter
   >
   > :msg[iiex:bench-unheld]
4. **Empty the bin.** Right click it with an empty hand. One bundle of blanks gives one bundle of bolts and nuts.

The thread die wears a little with each bundle and lasts for 250. When it's worn out, it drops out of the machine. Put it in the hand grid with a chisel to get 8 bits of its metal back.

To take a die out before that, sneak and right click the machine with an empty hand, anywhere but the bin.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:ingameerror-iiex-bench-otherdie-nailcutter] That die belongs to the nail machine, so it stays in your hand.
- :msg[game:ingameerror-iiex-bench-otherdie-riveter] That die belongs to the heading machine, so it stays in your hand.
- :msg[game:ingameerror-iiex-partworked-nailcutter] If you've started a nail plate, you have to finish it at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] If you've started a heading rod or a small square, you have to finish it at the heading machine.
- :msg[game:ingameerror-iiex-bench-nodie-boltcutter] There's no die in the machine, or the last one has worn out. Fit a thread die.
- :msg[game:ingameerror-iiex-bench-nojob-boltcutter] This machine only takes bolt blanks. Make them at the heading machine with the bolt die.
- :msg[iiex:bench-held-stalled] The shaft isn't turning. Follow the line back to the wheel to find out why.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[game:ingameerror-iiex-bench-binfull-full]{0="Bolts and nuts"} The bin is full. Empty it.
:::
