---
stages:
  forming-nailcutter:
    - Shaft and flywheel
    - Cutter and rams
numbers:
  - label: Heat a nail plate to
    value: RollingTempC
    unit: C
  - label: Load on the shaft with no plate in the machine
    value: BenchStandingNm
    unit: N*m
---

The nail machine cuts nail plate into nails and strips. The line shaft does the work, and you hold the plate against the cutters.

:::before
- A line shaft that turns and ends at this machine, or a belt from a shaft that passes by
- The nail machine diagram, a vice bench, a long flask for the walls and the deck, and a floor flask for the small castings
- An iron plate, a steel plate and a hammer for the nail cutters
- Nail plates from the shear, and a fire to heat them

The machine needs a space two blocks wide, two deep and two high, though its iron is only one block wide. When you place it, the side with the tray is on your side. The line shaft joins at the back, one block up, on the side where the flywheel will be. Keep the block next to the shaft on the other side free as well, because the machine needs that space.
:::

:::build
Make the frame at the vice bench and place it. Then build its two stages with the wrench. You can't join a line shaft before the first stage. If there's already a shaft at that place, the first stage uses shaft keys as well.
:::

:::run
1. **Fit the cutters.** Make them in the hand grid. Then hold them and right click the machine.

   > Nail machine
   >
   > :msg[iiex:bench-die-fitted-nailcutter]{0="Nail cutters"}
   >
   > :msg[iiex:bench-takes]{0="Iron nail plate"}
2. **Heat the plates.** Heat them in the hollow fire forge until they glow brightly. The vanilla forge doesn't take them.
3. **Cut.** Hold the plates, then hold right click on the opening above the tray. The machine takes one plate at a time and moves on to the next for as long as you hold.

   > Nail machine
   >
   > :msg[iiex:bench-in-work]{0="Iron nail plate"}
   >
   > :msg[iiex:bench-stroking]{0="1.4"}
4. **Stop when you like.** If you let go, you get the plate back, and it keeps the cuts it has. Hold it there again to finish it.
5. **Empty the tray.** Right click it with an empty hand. One plate gives one bundle of nails and strips, and the tray holds a full stack.

To take the cutters out, sneak and right click the machine above the tray with an empty hand. They don't wear.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:ingameerror-iiex-bench-otherdie-riveter] That die belongs to the heading machine, so it stays in your hand.
- :msg[game:ingameerror-iiex-bench-otherdie-boltcutter] That die belongs to the bolt cutter, so it stays in your hand.
- :msg[game:ingameerror-iiex-partworked-riveter] If you've started a heading rod or a small square, you have to finish it at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] If you've started a bolt blank, you have to finish it at the bolt cutter.
- :msg[game:ingameerror-iiex-bench-nodie-nailcutter] There are no cutters in the machine. Fit them first.
- :msg[game:ingameerror-iiex-bench-nojob-nailcutter] This machine only takes nail plate.
- :msg[iiex:bench-held-stalled] The shaft isn't turning. Follow the line back to the wheel to find out why.
- :msg[iiex:stroke-held-cold] Let go, heat the plate and hold it there again.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[iiex:bench-binfull]{0=32 1="Iron nails and strips"} Empty the tray.
:::
