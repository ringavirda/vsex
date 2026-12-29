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

The breast wheel turns the iron shafts that drive the large machines. It takes its power from rapid water, needs no fuel, and gives about 11 kW with its sluice full open.

:::before
- Rapid water, from a rivulet in the hills or mountains. A bucket pours it out as plain water, so build the wheel where you find it. If your furnaces already run on a vanilla wheel, replace it or build on a second stream: see [the power line](/current/iiex/guide/powerline/).
- The breast wheel diagram, and a vice bench to make the bed.
- A trowel for the brick, a wrench and a hammer for the ironwork.
- Cast iron shafts to lead the power away.

The wheel fills a space six blocks long, three deep and six high. You place it by its lowest row. The trough with the handwheel is at the end where the water comes in, high up, and the spent water leaves at the other end, at the bottom. The shaft leaves on the side of the geared ring, two blocks above the lowest row, so sink the wheel two blocks to have the shaft at floor level. As you first hold it, the geared ring is on the far side; sprint and right click brings it to your side. See [Turning a machine in your hand](/current/iiex/guide/building/).

![The breast wheel's two ways of standing, the geared ring to one side or the other.](images/breastwheel-hands.webp)
:::

:::build
Place the bed and build it up. The brick and mortar of the bed itself are paid at the bench. All the other brick goes in by the stages, and nothing is laid by hand.

Then dig the two channels. The water comes in against the back of the trough, or on top of it. Rapid water runs at most seven blocks on level ground, so a longer channel falls in steps. On the river itself of Rivers or Watersheds the iron wheel stands, as the water there is still water to the game; a side channel with a drop, or rapids, drives it. At the other end, keep the block beside the lowest row open and lead the spent water off.
:::

:::run
1. **Let the water on.** The sluice of a new wheel is shut. Right click the handwheel over the trough to open it by a quarter.
2. **Look at the wheel.** It shows the water at the trough, its speed, and the load against the most it can turn.

   > Breast wheel
   >
   > :msg[breastwheel-sluice]{0=4 1=4}
   >
   > :msg[breastwheel-water]{0="490 L/s"}
3. **Look at the shaft end.** It shows the torque on the shaft and what the shaft is rated for. Above the rating the strain grows, and it does not go away.
4. **Stop it.** Hold sneak and right click the handwheel until the sluice is shut.
:::

:::wrong
- :msg[breastwheel-nowater] The channel is dry, or it does not reach the trough.
- :msg[breastwheel-intake-standing] The water stands still. Lead running water to the trough.
- :msg[breastwheel-tailblocked] Open the block beside the lowest row, at the end away from the trough.
- :msg[breastwheel-drive-overloaded]{0=5200 1=4920} Open the sluice further, or stop a machine.
- :msg[breastwheel-shared]{0=1} Another wheel draws on the same spring, and each gets its share. Lead in water from a second spring.
- :msg[shaft-jammed] Take out a gear, a belt or a shaft of the ring, and the line turns again.
:::
