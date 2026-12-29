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

Some castings take more iron than you can carry. The standing ladle gathers it from the canals, keeps it liquid and lets it all go in one pour when you pull the lever.

:::before
- The ladle diagram, and a vice bench to join the standards.
- Two standards, cast in the long flask.
- A forged lever, made on an anvil.
- A hammer, a trowel and a wrench for the stages.
- At least one ladle support. The ladle takes metal only through a support, never from a shank ladle.

The ladle is three blocks wide, three deep and three high. Under the nozzle, in the middle of the lowest level, a block stays free for a canal start.
:::

:::build
Lay the canal start that leads the metal away first. Then aim at that block and place the standards over it. The lever comes to the side you stand on.

The lining takes refractory brick of any tier.
:::

:::run
1. **Set a support.** Every side but the lever's can have one, unless the outlet canal leaves there. Lead a canal to its launder, or stand the support under a furnace tap, its outer side to the furnace.
2. **Shut the stopper.** Look at the lever to see how it stands, and right click it to change it.

   > Ladle
   >
   > :msg[iiex:ladle-info-stopper-shut]
3. **Fill it.** Open the furnace tap. The ladle draws the metal from the support by itself. It holds one kind of metal at a time.
4. **Cover it.** Right click the ladle with :value[LadleCoverItems] charcoal or coke in hand. The metal then cools half as fast.
5. **Pour.** Right click the lever. The metal runs into the canal start under the nozzle, and with no start there it runs onto the floor. Right click the lever again to stop.

   > Ladle
   >
   > :msg[iiex:ladle-info-stopper-open]
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### It does not pour

- :msg[game:ingameerror-iiex-ladle-toocold] Let hot metal in from a support while the bath is still liquid.
- :msg[iiex:ladle-info-outlet-set] Break the metal out of the canal start with a crowbar.
- :msg[iiex:ladle-info-outlet-metal]{0="Pig iron"} Another metal stands in the canal. Let it run off.
- :msg[iiex:ladle-info-outlet-full] The canal is full. It goes on when there is room.
- :msg[iiex:ladle-info-outlet-blocked] Clear the block under the nozzle, or lay a canal start there.
- :msg[iiex:ladle-info-outlet-water] Take the water away.
- :msg[iiex:ladle-info-outlet-no-floor] Lay a floor or a canal start under the nozzle.

### It does not fill

- :msg[iiex:ladle-waits-launder-metal]{0="Cast iron" 1="pig iron"} Pour the ladle out before you let another metal in.
- :msg[iiex:ladle-waits-launder-full]{0="Pig iron"} Pour some out.
- :msg[iiex:ladle-waits-launder-set]{0="Pig iron"} Take the set metal out with a crowbar, or with a hammer and chisel once it is hard.

### Other refusals

- :msg[game:ingameerror-iiex-ladlecover]{0=2} You hold only one piece, or another fuel.
- :msg[game:ingameerror-iiex-canaltoohot] The metal in the ladle is still liquid or too hot for the tool.
- :msg[game:ingameerror-iiex-ladleliquid] Pour it empty first. Its supports break with it.
:::
