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

The nail machine cuts nail plate into nails and strips. The line shaft does the work, and you hold the plate to the cutters.

:::before
- A line shaft that turns and ends at this machine, or a belt from one that passes by.
- The nail machine diagram and a vice bench, a long flask for the walls and the deck, and a floor flask for the small castings.
- An iron plate, a steel plate and a hammer, for the nail cutters.
- Nail plates from the shear, and a fire to heat them.

The machine needs a space two blocks wide, two deep and two high, though its iron is only one block wide. As you place it, the side with the tray comes toward you. The line shaft joins at the back, one block up, on the side where the flywheel will be. Keep the block next to the shaft on the other side free as well: the machine needs it.
:::

:::build
Make the frame at the vice bench and place it, then pay its two stages with the wrench. No line shaft can join before the first stage. If one already stands at that place, the first stage takes shaft keys as well.
:::

:::run
1. **Fit the cutters.** Make them in the hand grid. Then hold them and right click the machine.

   > Nail machine
   >
   > :msg[iiex:bench-die-fitted-nailcutter]{0="Nail cutters"}
   >
   > :msg[iiex:bench-takes]{0="Iron nail plate"}
2. **Heat the plates.** Bring them to a bright heat in the forge or the hollow fire forge.
3. **Cut.** Hold the plates and keep right click down on the opening above the tray. The machine takes one plate at a time and goes on to the next while you hold.

   > Nail machine
   >
   > :msg[iiex:bench-in-work]{0="Iron nail plate"}
   >
   > :msg[iiex:bench-stroking]{0="1.4"}
4. **Stop when you like.** Let go, and the plate comes back to your hand with the cuts it has had. Hold again to finish it.
5. **Empty the tray.** Right click it with an empty hand. One plate gives one lot of nails and strips, and the tray holds a full stack.

To take the cutters out, hold nothing, then sneak and right click the machine above the tray. They do not wear.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:ingameerror-iiex-bench-otherdie-riveter] The die is for that machine and stays in your hand.
- :msg[game:ingameerror-iiex-bench-otherdie-boltcutter] The die is for that machine and stays in your hand.
- :msg[game:ingameerror-iiex-partworked-riveter] A begun heading rod or small square is finished only at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] A begun bolt blank is finished only at the bolt cutter.
- :msg[game:ingameerror-iiex-bench-nodie-nailcutter] The machine is empty. Fit the cutters first.
- :msg[game:ingameerror-iiex-bench-nojob-nailcutter] It takes nail plate and nothing else.
- :msg[iiex:bench-held-stalled] The shaft stands still. Go back along the line to the wheel.
- :msg[iiex:stroke-held-cold] Let go, heat the plate and hold it there again.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[iiex:bench-binfull]{0=32 1="Iron nails and strips"} Empty the tray.
:::
