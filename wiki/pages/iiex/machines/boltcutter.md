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

The bolt cutter threads bolt blanks into bolts and nuts, cold. It does the work of the screw plate at the vice bench, on the line shaft's power, and it runs while you hold it.

:::before
- A line shaft that turns and ends at this machine, or a belt from one that passes by.
- The bolt cutter diagram and a vice bench, a long flask for the bed and the head, and a floor flask for the legs and the carriages.
- A steel ingot, for a thread die.
- Bolt blanks from the heading machine or the anvil.

The machine is three blocks wide, three long with its bin, and two high. The line shaft joins at the end away from the bin, in the middle, at ground level. Put the machine down on open ground and the bin comes toward you. Hold it at the end of a line shaft instead, and it shows turned to join that shaft; sneak and right click places it.
:::

:::build
Make the frame at the vice bench and place it, then pay its three stages with the wrench. No line shaft can join before the first stage. If one already stands at that end, the first stage takes shaft keys as well.
:::

:::run
1. **Fit a thread die.** Smith one from a single ingot on the anvil. Then hold it and right click the machine.

   > Bolt cutter
   >
   > :msg[iiex:bench-die-fitted-boltcutter]{0="Steel thread die"}
   >
   > :msg[iiex:bench-takes]{0="Bolt blanks"}
2. **Thread.** Hold the blanks and keep right click down on the carriages, between the hand wheels. The machine takes one lot at a time and goes on to the next while you hold.

   > Bolt cutter
   >
   > :msg[iiex:bench-in-work]{0="Bolt blanks"}
   >
   > :msg[iiex:bench-stroking]{0="4.2"}
3. **Stop when you like.** Let go, and the blanks stay in the machine. Hold right click there again to go on, with an empty hand or with more blanks. A wrench gets them out instead.

   > Bolt cutter
   >
   > :msg[iiex:bench-unheld]
4. **Empty the bin.** Right click it with an empty hand. One lot of blanks gives one lot of bolts and nuts.

The thread die wears with each lot. It threads 250 lots. A worn-out die drops out of the machine: put it in the hand grid with a chisel to get 8 bits of its metal back.

To take a die out before that, hold nothing, then sneak and right click the machine anywhere but the bin.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:ingameerror-iiex-bench-otherdie-nailcutter] The die is for that machine and stays in your hand.
- :msg[game:ingameerror-iiex-bench-otherdie-riveter] The die is for that machine and stays in your hand.
- :msg[game:ingameerror-iiex-partworked-nailcutter] A begun nail plate is finished only at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] A begun heading rod or small square is finished only at the heading machine.
- :msg[game:ingameerror-iiex-bench-nodie-boltcutter] The machine is empty, or the last die has worn out. Fit a thread die.
- :msg[game:ingameerror-iiex-bench-nojob-boltcutter] It takes bolt blanks and nothing else. Make them at the heading machine with the bolt die.
- :msg[iiex:bench-held-stalled] The shaft stands still. Go back along the line to the wheel.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[game:ingameerror-iiex-bench-binfull-full]{0="Bolts and nuts"} The bin is full. Empty it.
:::
