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

A rolling mill or a shear asks for more at once than a breast wheel gives. The flywheel stores the turning of the shaft line and gives it back in that moment. It makes no power of its own.

:::before
- The flywheel diagram, and a vice bench to make the frame.
- A line of cast iron shafts, turned by a breast wheel.
- A wrench.

The flywheel is three blocks wide, three high and one thick, and all nine blocks must be free. The line runs through its middle, so its frame stands one block lower than the shafts.
:::

:::build
Leave a gap of one block in the line, between the breast wheel and the machines. Look along the line and place the frame below the gap. The axle closes the line, but the wheel stores nothing until all its spokes are in.
:::

:::run
1. **Let it gather speed.** Start the line before you work the machines. It takes longer to come up to speed with a flywheel on it.
2. **Look at it.** It shows its speed, what it has stored and what it loses to friction.

   > Cast iron flywheel
   >
   > :msg[flywheel-turning]{0="21 rpm"}
   >
   > :msg[flywheel-stored]{0="24.9 kJ"}
3. **Do not gear it up too far.** Above 176 rpm the wheel bursts into bits of cast iron, and nothing warns you but the speed it shows.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[flywheel-still] The drive is too weak for the load and the friction of the wheel together. Open the sluice of the breast wheel, or take a machine off the line.
:::
