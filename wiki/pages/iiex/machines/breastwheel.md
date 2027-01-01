---
stages:
  mpenergy-breastwheel:
    - Bed, as you place it
    - First course of brick
    - Second course of brick
    - Third course of brick
    - Bearing soles
    - Axle
    - Centre, gear side
    - Centre, plain side
    - Shroud, gear side
    - Shroud, plain side
    - Bucket sole
    - Pinion and shaft end
    - Trough and sluice
numbers:
  - label: Water it takes at most
    value: BreastWheelStreamFlow
    unit: m3/s
  - label: Turns of the shaft for one turn of the wheel
    value: BreastWheelNormalRatio
  - label: Plain running water, as a share of rapid water
    value: BreastWheelPlainRunShare
---

The breast wheel is a large water wheel that turns the iron shafts for your heavy machines. It runs on rapid water and needs no fuel. With its sluice fully open it gives about 11 kW.

:::before
- Rapid water, from a rivulet in the hills or mountains. You can't move it, because a bucket pours it out as plain water, so you have to build the wheel where you find it. If your furnaces already run on a vanilla wheel, replace that wheel or build on a second stream. [The power line](/current/iiex/guide/powerline/) explains both.
- The breast wheel diagram, and a vice bench to make the bed
- A trowel for the brick, and a wrench and a hammer for the ironwork
- Cast iron shafts to carry the power away

The wheel is six blocks long, three deep and six high. The block you place belongs to its lowest row.

- **Water in:** high up, at the end with the trough and the handwheel.
- **Water out:** at the other end, at the bottom.
- **The shaft:** on the side with the geared ring, two blocks above the lowest row. If you want the shaft at floor level, sink the wheel two blocks into the ground.

When you first hold it, the geared ring is on the far side. Sprint and right click brings it to your side. See [Turning a machine in your hand](/current/iiex/guide/building/).

![The breast wheel's two ways of standing, the geared ring to one side or the other.](images/breastwheel-hands.webp)
:::

:::build
Place the bed and build it up. The bed already holds its own brick and mortar from the vice bench. You add the rest of the brick in the stages, so you never have to lay a block yourself.

Then dig the two channels:

- **The one that brings the water in** ends at the back of the trough, or on top of it. Rapid water runs at most seven blocks on level ground, so a longer channel has to drop in steps.
- **The one that leads it away** starts at the other end. Keep the block beside the lowest row open there.

If you play with Rivers or Watersheds, the wheel doesn't turn on the river itself, because the game counts the water there as still. Dig a side channel with a drop, or use rapids.
:::

:::run
1. **Let the water on.** The sluice is the gate that lets the water in, and it's shut on a new wheel. Right click the handwheel over the trough to open it by a quarter.
2. **Look at the wheel.** The block info shows the water at the trough, the speed, and the load compared with the most the wheel can turn. If a second wheel or another drive turns the same line, you see one more row, with the load of the whole line and the most that all of them can turn together.

   > Breast wheel
   >
   > :msg[breastwheel-sluice]{0=4 1=4}
   >
   > :msg[breastwheel-water]{0="490 L/s"}
   >
   > :msg[breastwheel-drive]{0="10.8 kW" 1=2410 2=4920}
   >
   > :msg[breastwheel-line]{0=4830 1=9840}

   While the wheel is starting, the last row can read :msg[breastwheel-fill-gathering]. This is normal and passes by itself.
3. **Look at the end of the shaft.** It shows the torque on the shaft and the torque it's rated for. If the torque goes over the rating, the shaft builds up strain, and the strain never goes away.
4. **Stop it.** Sneak and right click the handwheel until the sluice is shut.
:::

:::wrong
- :msg[breastwheel-shut] Right click the handwheel over the trough to open it.
- :msg[breastwheel-nowater] The channel is dry, or it doesn't reach the trough.
- :msg[breastwheel-intake-standing] The water isn't moving. Lead running water to the trough.
- :msg[breastwheel-tailblocked] Clear the block beside the lowest row, at the end away from the trough.
- :msg[breastwheel-drive-overloaded]{0=3000 1=2460} If a wider sluice gives more, the next row reads :msg[breastwheel-overloaded-open].
- :msg[breastwheel-drive-overloaded]{0=5200 1=4920} If the sluice already gives all it can, the next row reads :msg[breastwheel-overloaded-full].
- :msg[breastwheel-line-overloaded]{0=12030 1=9840} All the wheels on the line together are too weak for it. The next row on each wheel says whether its own sluice can still help.
- :msg[breastwheel-against] If you have a wheel at each end of a line, the water has to come in from the same side at both, or they push against each other. Take one wheel down and lay it again as the mirror image, with sprint and right click. Then turn it so that the end of its shaft meets the line again.
- :msg[breastwheel-shared]{0=1} Another wheel uses the same stream, and each one gets a share of the water. Lead in water from a second stream.
- :msg[shaft-jammed] Your shafts, belts or gears form a ring that can't turn. Take one piece out of the ring, and the line turns again.
:::
