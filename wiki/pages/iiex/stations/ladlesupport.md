---
stages:
  molten-ladlesupport:
    - Launder
    - Lining
---

You need a ladle support to get metal into a standing ladle. It holds a short trough, called the launder, at the height of the ladle's rim, and the metal runs through it from a canal or a furnace tap. There's no other way to fill the ladle.

:::before
- A standing ladle, with solid ground beside it
- The ladle diagram, because the support is on the same diagram
- A vice bench with a chisel, a hammer and a wrench
- The trestle, cast in the long flask with its cope on, and the launder, cast in the floor flask
:::

:::build
Prepare the trestle at the vice bench. Then hold it and right click the ladle on the side where the metal will come in. The support goes beside that side. The space there has to be free, one block wide and three high.

A ladle can have up to three supports. You can't put one on the side of the lever, or on the side where the outlet canal leaves.
:::

:::run
1. **Lead the canal in.** End the canal at the outer side of the launder, on the same level. That's two blocks above the ground the support stands on.
2. **Let the metal run.** It goes through the launder into the ladle by itself.

While there's no canal at the outer end of the launder, a plug of fire clay closes it. You get this plug for free with the lining. It goes away when you lay a canal there and comes back if the canal is broken. If you put a canal plate in that joint, it stops the metal but the end stays open.

### Under a furnace tap

You can also put a finished support right under a furnace tap, for iron or for slag, with no canal between. Build the ladle so that the outer side of the support faces the furnace and the launder is in the block under the spout. For this, the furnace has to stand two blocks higher than the ground under the ladle. At a blast furnace, the support stands in the arch, and you leave the two blocks under the launder open in the brickwork below.

If the metal doesn't move, look at the support, or at the tap over it. The block info tells you why.
:::

:::wrong
### It cannot be placed

- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:placefailure-iiex-ladlesupport-needladle] Aim at the ladle, not at the ground beside it.
- :msg[game:placefailure-iiex-ladlesupport-leverside] The lever is on this side. Choose another one.
- :msg[game:placefailure-iiex-ladlesupport-outletside] Choose another side, or lead the outlet canal out somewhere else.
- :msg[game:placefailure-iiex-ladlesupport-sidetaken] This side already has a support. Choose another one.
- :msg[game:placefailure-iiex-ladlesupport-columntaken] Clear the blocks there.
- :msg[game:placefailure-iiex-ladlesupport-noground] Put a solid block under it.

### The metal waits

- :msg[iiex:ladle-waits-canal-launder]{0="Cast iron" 1="pig iron"} There's still another metal in the launder. Let it run into the ladle.
- :msg[iiex:ladle-waits-canal-ladle-metal]{0="Cast iron" 1="pig iron"} There's another metal in the ladle. Pour the ladle out first.
- :msg[iiex:ladle-waits-canal-ladle-full]{0="Pig iron"} The ladle is full. Open its stopper.
- :msg[iiex:ladle-waits-furnace-metal]{0="Cast iron" 1="pig iron"} You see this at the tap. There's another metal in the ladle, so pour the ladle out first.
- :msg[iiex:ladle-waits-furnace-launder]{0="Cast iron" 1="pig iron"} You see this at the tap. There's still another metal in the launder. Let it run into the ladle.
- :msg[iiex:ladle-waits-furnace-full]{0="Pig iron"} You see this at the tap. The ladle is full, so open its stopper.
- :msg[iiex:ladle-launder-set] You see this at the support and at the tap. You can also use a hammer and chisel on the metal once it's hard.
- :msg[tap-err-nocanal] The support isn't finished, or its outer side doesn't face the furnace.
:::
