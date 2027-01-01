---
stages:
  molten-ladle:
    - Bottom
    - First course
    - Second course
    - Rim
    - Floor
    - Lining, first course
    - Lining, second course
    - Nozzle
    - Lever
numbers:
  - label: Holds
    value: LadleCapacity
    unit: units
  - label: Pours
    value: LadlePourRate
    unit: units/s
---

Some castings need more iron than you can carry. The standing ladle collects it from your canals and keeps it liquid, and you let it all out in one pour with a lever.

:::before
- The ladle diagram, and a vice bench to join the standards
- Two standards, the side frames of the ladle, cast in the long flask with its cope on
- A forged lever, made on an anvil
- A hammer, a trowel and a wrench for the stages
- At least one ladle support. Metal only gets into the ladle through a support. You can't fill it from a shank ladle

The ladle is three blocks wide, three deep and three high. In the middle of the lowest level, under the nozzle, there's a free block for a canal start.
:::

:::build
First lay the canal start that will lead the metal away. Then aim at that block and place the standards over it. The lever ends up on the side you're standing on.

You can use refractory brick of any tier for the lining.
:::

:::run
1. **Set a support.** You can put one on every side except the lever's, and except the side where the outlet canal leaves. Run a canal to the launder, the short trough on the support. Or place the support under a furnace tap, with its outer side to the furnace.
2. **Shut the stopper.** The stopper is the plug that closes the nozzle. Look at the lever to see whether it's open or shut, and right click the lever to change it.

   > Ladle
   >
   > :msg[iiex:ladle-info-stopper-shut]
3. **Fill it.** Open the furnace tap. The metal runs from the support into the ladle by itself. The ladle holds one kind of metal at a time.
4. **Cover it.** Right click the ladle with :value[LadleCoverItems] charcoal or coke in your hand. The metal then cools half as fast.
5. **Pour.** Right click the lever. The metal runs into the canal start under the nozzle. If there's no canal start, it runs onto the floor. Right click the lever again to stop.

   > Ladle
   >
   > :msg[iiex:ladle-info-stopper-open]
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### It does not pour

- :msg[game:ingameerror-iiex-ladle-toocold] The metal is already too cold to pour. Let in hot metal from a support before it sets.
- :msg[iiex:ladle-info-outlet-set] Metal has set in the canal start. Break it out with a crowbar.
- :msg[iiex:ladle-info-outlet-metal]{0="Pig iron"} There's another metal in the canal. Let it run off first.
- :msg[iiex:ladle-info-outlet-full] The canal is full. The ladle goes on pouring when there's room.
- :msg[iiex:ladle-info-outlet-blocked] Clear the block under the nozzle, or lay a canal start there.
- :msg[iiex:ladle-info-outlet-water] There's water under the nozzle. Remove it.
- :msg[iiex:ladle-info-outlet-no-floor] Lay a floor or a canal start under the nozzle.

### It does not fill

- :msg[iiex:ladle-waits-launder-metal]{0="Cast iron" 1="pig iron"} Pour the ladle out before you let another metal in.
- :msg[iiex:ladle-waits-launder-full]{0="Pig iron"} The ladle is full. Pour some out.
- :msg[iiex:ladle-waits-launder-set]{0="Pig iron"} Metal has set in the ladle. Take it out with a crowbar, or with a hammer and chisel once it's hard.

### Other refusals

- :msg[game:ingameerror-iiex-ladlecover]{0=2} You only have one piece in your hand, or it's a different fuel.
- :msg[game:ingameerror-iiex-canaltoohot] The metal in the ladle is still liquid or too hot for the tool.
- :msg[game:ingameerror-iiex-ladleliquid] Pour the ladle empty before you break it. Its supports break with it.
:::
