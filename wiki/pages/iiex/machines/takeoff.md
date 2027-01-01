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

The wooden axle drive turns a vanilla wooden axle from your iron line shaft. With it, one breast wheel can also run your querns, pulverizers and helve hammers. The axle turns once for every three turns of the iron shaft.

:::before
- The wooden axle drive diagram, and a vice bench to make the bed. The pattern for the coupling boxes is on it too
- A line of cast iron shafts, turned by a breast wheel
- Wooden axles to the machine you want to drive
- A wrench and a hammer

The drive is three blocks wide, three high and one thick, and all nine blocks have to be free. Both shafts go through it one block above its lowest row. The iron shaft goes through the end with the small pinion, and the wooden axle joins at the big wheel in the middle.
:::

:::build
Look along the line and place the bed so that the end with the pinion fills a gap in the iron line. If you want both shafts just above the floor, dig a pit across the line first, three blocks long, one wide and one deep, and place the drive in it.

The last stage joins the iron line. Then join the wooden axle to the middle of the drive.
:::

:::run
1. **Start the iron line.** The drive has nothing to switch on. It turns whenever the line turns. Look at it to see how much torque it takes from the line and how fast the wooden axle turns.

   > Wooden axle drive
   >
   > :msg[exlib:mp-takeoff-info-taken]{0=850}
   >
   > :msg[exlib:mp-takeoff-info-speed]{0="7 rpm"}
2. **Don't try to drive it backwards.** It only works one way. A windmill on the wooden axle never turns the iron line.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[exlib:mp-takeoff-info-rating]{0=3280} The drive is giving all it can. Take a machine off the wooden axle.
- :msg[exlib:mp-takeoff-info-overrun] A windmill or a water wheel on the wooden axle is turning it faster than the drive does. That does no harm.
:::
