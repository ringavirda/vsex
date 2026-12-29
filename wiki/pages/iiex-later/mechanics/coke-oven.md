---
title: The coke oven
covers: ["iiex:furnace-cokeovencore-*", "iiex:furnace-cokechargedoor-*"]
order: 10
---

## The Coke Oven

The oven is planned for Alpha 2 and is being redesigned: smaller, with a domed chamber, and with its air worked by hand. This page is
the oven as the development build has it. The new one is on [the beehive coke oven](/preview/iiex/design/explained/machines/coke-oven/).

Coal is not fuel here; coke is, and coke is baked from coal. Vanilla's sealed coal pile does this
one pile at a time. The Coke Oven Core anchors a one-chamber beehive oven that does it at the scale
an ironworks needs: nine cells of coal in its chamber, as much as 18 vanilla coal piles.

| Quantity | Value |
|---|---|
| bake time, per chamber | 12 game hours (24 real minutes at the default day; sleeping passes it) |
| warm-up before the clock starts | 2.5 game hours |
| coal that survives as coke | 0.75 of the charge, truncated |
| cells per chamber | 9, at 32 units each, 288 in all |
| coal that cokes | bituminous only |
| light temperature | 400 C |

A full chamber of 288 coal gives 216 coke, the same rate as vanilla's coal pile. The gain is the size of the charge,
not a better rate. Anthracite has no coking rate in vanilla and does not coke here either, and lignite is refused. The
accepted list lives in config, so a modded coal can be admitted without a patch.

Coal goes in through the [[Top Hopper]] in the oven's roof, under the lid. It cannot be put in by hand.

Coking is destructive distillation: the coal has to be heated out of contact with air. A chamber is
sealed only when both its closures are shut, the Charge Lid in the crown above it and the Coke Oven
Door at its front. A chamber standing open bakes nothing, however long it is left. Opening a lid
mid-bake pauses that chamber and shutting it again carries on from where it stopped; the clock is
not reset.

The chamber keeps its own clock; coke while one oven bakes takes a second oven.

### The drawing door

The Coke Oven Door is a wrought-iron door filled with fire brick, sliding between the two ribs of a cast-iron
frame. A lever on a post beside it balances the door, and a chain runs from the lever's tip to an eye on the door, and a
hand chain holds it to a hook in the wall. A right-click on the door or on the lever post works it. Open, it leaves its
opening clear, so the coke can be dug out through it; shut, it closes the opening. See [[Coke Oven Door]].

::shape{file="furnace/cokechargedoor.json" views="iso" anim="open" title="The coke oven's drawing door on its lever and chain"}

## Step by step

1. Build the oven up from its Coke Oven Core.
2. Open the Charge Lid on the roof and pour bituminous coal into the Top Hopper under it until the chamber holds 288.
   The hopper holds 128 at a time and empties itself into the chamber.
3. Shut the lid and the Coke Oven Door.
4. Hold a flame to the lower half of the door: a lit torch with sneak and right-click, or a firestarter with right-click.
5. Wait 14.5 game hours, 2.5 to heat up and 12 to bake.
6. Open the door and dig the coke out with a shovel, 2 coke to a dig.

## What goes wrong

**The flame will not take.** The chamber is not completely full, or the oven is not finished. It needs all 288 coal,
and the outline has to read complete.

**The chamber never progresses.** It is not sealed. Both the lid above it and the door in front of it must be shut.

**The hopper refuses the coal.** Only bituminous coal cokes. Charcoal and coke are not coal, anthracite will not coke,
and lignite is refused.

**The blast furnace refuses what came out of a campfire.** Raw coal has no fuel role, so a shaft
furnace does not see it as charge at all.

The page of the [coke oven](/preview/iiex/structures/cokeovencore/) has the rest: a broken wall, a fire that goes out, a broken core.
