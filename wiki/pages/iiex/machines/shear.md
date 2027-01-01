---
stages:
  forming-shear:
    - Shafts
    - Cutter
numbers:
  - label: A cold cut is harder by
    value: ShearColdMultiplier
    unit: times
---

The shearing machine cuts rolled iron to length. It cuts bars in half, and it cuts the small pieces for the fastener machines from iron you've rolled thin at the mill. The blades sit at one end of a long cast lever, and your line shaft lifts the other end through two pairs of gears. The shaft turns four times for one cut, so even a breast wheel without a flywheel is strong enough.

:::before
- The shearing machine diagram, the long flask for its four castings, and a vice bench for the frame
- A file and a wrench
- A line shaft that turns. A belt slips on most cuts, so join the machine to the shaft itself
- A steel plate and a hammer for the blades

The machine is four blocks long, one deep and two high. The line shaft runs across it at the end with the gears, and goes on to the next machine. The blades are at the other end, in the open jaw under the lever. That's where you put in the iron.
:::

:::build
Make the frame at the vice bench and place it. Both stages need the wrench. You can join the line shaft after the first one. If there's already a shaft at either end, the first stage uses shaft keys as well. Small square halves will do instead of the keys. The big lever is the last casting you need, for the second stage.

Make the shear blades in the hand grid, from a steel plate and a hammer.

A shear you built in 0.7.0 goes on working with its blades and shows the new shape with the long lever. If you break it, you get back its blades, the frame and all the parts a shear is built with now, the lever among them, so you can put it up again without casting anything.
:::

:::run
1. **Fit the blades.** Right click the head of the lever over the lower blade with them. To take them out again, sneak and right click the same place with an empty hand.
2. **Lay the piece.** Right click with the piece on the rest beside the blades, or on the block under the lower blade. It lies down across the lower blade with its end on the rest, and it stays there until you start the cut. Right click there again if you want it back.
3. **Pull the hand lever.** It stands behind the big lever, to the left of the blades, or to the right on a mirrored shear. Right click it once, and a clutch joins the big lever to the turning gears for one cut. Then the hand lever goes back by itself. You may have to wait a moment for the clutch to take hold.

   > Shearing machine
   >
   > :msg[iiex:shear-stroking]{0=1.2}
4. **Go on cutting.** A bar is cut in two with one pull of the lever. If a piece gives four, each cut takes one off, and the last one separates the final two. What's left of the piece drops at the blades, so pick it up, lay it down again and pull the lever for the next cut. Finish all the cuts before you go back to the mill, because the mill doesn't take a piece that's partly cut.

A hot cut is easier. Cold iron takes twice the force, but a breast wheel can cut it too, as long as no other machine is using up its power. During the cut, the block info shows how much torque it takes from the line.

| You feed | You get |
|---|---|
| Merchant bar or square bar | 2 halves |
| Plate bar | 2 nail plates |
| Small square | 2 [small square halves](/current/iiex/materials/smallsquarehalf/) |
| Square bar, rolled on to 0.5 | 4 small squares |
| Small square, rolled on to 0.25 | 4 heading rods |
| Four-bar pile, rolled to 1 in the grooved set | 4 square bars |
| Two-bar pile, rolled to 1 in the grooved set | 2 square bars |

If you only roll a four-bar pile down to 1.25, you can cut it into two two-bar piles. One cut is enough for that.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### The machine refuses the piece

- :msg[game:ingameerror-iiex-shear-nobladeset] Fit a set of blades.
- :msg[game:ingameerror-iiex-shear-needsblades]{0="Steel drill bit"} The shear only takes blade sets, so the tool stays in your hand.
- :msg[game:ingameerror-iiex-shear-nojob]{0="Square bar work item (Iron)" 1="Iron merchant bar, Iron plate bar"} The shear doesn't cut this piece at its current thickness. Roll it further, until the mill says what the shear will cut from it.
- :msg[game:ingameerror-iiex-shear-shaftstands] You pulled the hand lever while the line shaft stood still. You don't have to pull it again, because the cut starts when the shaft turns.
- :msg[game:ingameerror-iiex-partworked-nailcutter] If you've started a nail plate, you have to finish it at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] If you've started a heading rod or a small square, you have to finish it at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] If you've started a bolt blank, you have to finish it at the bolt cutter.
- :msg[game:ingameerror-iiex-bench-midstroke] The hand lever is pulled and the cut isn't finished. Wait until the big lever has sunk back.
- :msg[game:ingameerror-iiex-bench-busy] There's already a piece in the machine. If it's still lying on the rest, right click it to take it back. If the blades have stopped on it, get it out with a wrench.

You also see the last two messages if you fit or take out blades while there's a piece in the machine.

### The cut stops half way

- :msg[iiex:shear-held-cold] The piece is too cold. Right click the machine with a wrench to get it out, and heat it in the hollow fire forge.
- :msg[iiex:shear-held-cold-noheater] This piece doesn't go in any fire, so you have to cut it cold. Take another machine off the line, so that the shear gets all of its power.
- :msg[iiex:stroke-held-belt] The belt is slipping. Join the machine to the line shaft itself.
- :msg[iiex:stroke-held] The line is too weak or has stopped. The cut goes on when the shaft turns again.
:::
