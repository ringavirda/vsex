---
stages:
  mpenergy-flywheel:
    - Axle
    - First four spokes
    - Last four spokes
numbers:
  - label: Its own friction on the line
    value: FlywheelStandingNormalNm
    unit: N*m
  - label: Inertia
    value: FlywheelInertiaNormal
    unit: kg*m2
---

A heavy pass on the rolling mill needs more power at once than a breast wheel can give. The flywheel stores power while the line turns and gives it back at that moment. It doesn't make any power itself.

:::before
- The flywheel diagram, and a vice bench to make the frame
- A line of cast iron shafts, turned by a breast wheel
- A wrench

The flywheel is three blocks wide, three high and one thick, and all nine blocks have to be free. The line runs through its middle, so its frame stands one block lower than the shafts.
:::

:::build
Leave a gap of one block in the line, between the breast wheel and the machines. Look along the line and place the frame below the gap. The axle closes the line again, but the wheel doesn't store anything until all its spokes are in.
:::

:::run
1. **Let it gather speed.** Start the line before you use the machines. With a flywheel on it, the line takes longer to come up to speed.
2. **Look at it.** The block info shows its speed, how much energy it has stored and how much it loses to friction.

   > Cast iron flywheel
   >
   > :msg[flywheel-turning]{0="21 rpm"}
   >
   > :msg[flywheel-stored]{0="24.9 kJ"}
3. **Don't gear it up too far.** Above 177 rpm the wheel starts to build up strain, and the strain never goes away. Nothing in the block info warns you of it. At full strain it bursts into bits of cast iron. A breast wheel joined straight to the line never turns it that fast.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[flywheel-still] The drive is too weak for the machines and the friction of the wheel together. Open the sluice of the breast wheel, or take a machine off the line.
:::
