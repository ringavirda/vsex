---
stages:
  mpenergy-takeoff:
    - First standard
    - Second standard
    - Bushes
    - Axle and pit wheel
    - Wooden cogs
    - Iron shaft and pinion
---

The wooden axle drive turns a vanilla axle from the iron shaft line, so that one breast wheel can run your querns, pulverizers and helve hammers too. The axle turns once for three turns of the iron shaft.

:::before
- The wooden axle drive diagram, and a vice bench to make the bed.
- A line of cast iron shafts, turned by a breast wheel.
- Wooden axles to the machine you want to drive.
- A wrench and a hammer.

The drive is three blocks wide, three high and one thick, and all nine blocks must be free. Both shafts pass through it one block above its lowest row: the iron shaft at the end with the small pinion, the wooden axle at the big wheel in the middle.
:::

:::build
Look along the line and place the bed so that the pinion end closes a gap in the iron line. In a pit across the line, three blocks long, one wide and one deep, both shafts lie just above the floor.

The last stage joins the iron line. Then join the wooden axle to the middle of the drive.
:::

:::run
1. **Start the iron line.** The drive has no controls, and turns while the line turns. Look at it to see what it takes from the line and how fast the axle side goes.

   > Wooden axle drive
   >
   > :msg[exlib:mp-takeoff-info-taken]{0=850}
   >
   > :msg[exlib:mp-takeoff-info-speed]{0="7 rpm"}
2. **Do not drive it backwards.** It works one way: a windmill on the wooden axle never turns the iron line.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[exlib:mp-takeoff-info-rating]{0=3280} It gives all it can. Take a machine off the wooden axle.
- :msg[exlib:mp-takeoff-info-overrun] A windmill or a water wheel on the wooden axle turns it faster than the drive does. That does no harm.
:::
