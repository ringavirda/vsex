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

The shearing machine cuts rolled iron to length. It halves bars, and it cuts the stock of the fastener machines from pieces that you have rolled down at the mill.

:::before
- The shearing machine diagram, the long flask for its two castings, and a vice bench for the frame.
- A file and a wrench.
- A line shaft that turns. A belt slips under most cuts.
- Two iron plates, two steel plates and a hammer for the blades.

The machine is four blocks long, one deep and two high. The line shaft runs across it at the end where the gears stand, and goes on to the next machine. The low bed at the other end is the nest, where the iron is cut.
:::

:::build
Make the frame at the vice bench and place it. Both stages are paid with the wrench. After the first, the line shaft joins it.

Make the shear blades in the hand grid, two iron plates over two steel plates.
:::

:::run
1. **Fit the blades.** Right click the machine with them. To take them back, hold nothing, then sneak and right click.
2. **Cut.** Right click the nest with the piece. The cut comes with the next fall of the blade.

   > Shearing machine
   >
   > :msg[iiex:shear-stroking]{0=1.2}
3. **Go on cutting.** A bar falls in two at one stroke. From a piece that yields four, each stroke cuts one off, and the last stroke parts the final two. The rest drops at the nest: pick it up and feed it again. Finish all its cuts: the mill does not take a piece that is part cut.

A hot cut is easier. Cold iron can be cut as well, if the line is strong enough: while it cuts, the machine shows what the cut draws from the line.

| You feed | You get |
|---|---|
| Merchant bar or square bar | 2 halves |
| Plate bar | 2 nail plates |
| Small square | 2 shaft keys |
| Square bar, rolled on to 0.5 | 4 small squares |
| Small square, rolled on to 0.25 | 4 heading rods |
| Four-bar pile, rolled to 1 in the grooved set | 4 square bars |
| Two-bar pile, rolled to 1 in the grooved set | 2 square bars |

A four-bar pile that is only rolled down to 1.25 can be parted into two two-bar piles. That cut takes two strokes. After the first, let the line pick up speed and right click the nest again.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### The machine refuses the piece

- :msg[game:ingameerror-iiex-shear-nobladeset] Fit a set of blades.
- :msg[game:ingameerror-iiex-shear-needsblades]{0="Steel drill bit"} The shear takes blade sets only, and the tool stays in your hand.
- :msg[game:ingameerror-iiex-shear-nojob]{0="Square bar work item (Iron)" 1="Iron merchant bar, Iron plate bar"} The piece is not at a size the shear cuts. Roll it further, until the mill says what the shear cuts from it.
- :msg[game:ingameerror-iiex-partworked-nailcutter] A begun nail plate is finished only at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] A begun heading rod or small square is finished only at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] A begun bolt blank is finished only at the bolt cutter.
- :msg[game:ingameerror-iiex-bench-midstroke] A piece is under the blades.
- :msg[game:ingameerror-iiex-bench-busy] The blades stand still on a piece. Free it with a wrench.

The last two also show when you fit or take back blades while a piece is in the machine. Taking blades from a machine that
has none says none are fitted.

### The cut stops half way

- :msg[iiex:shear-waiting]{0=1 1=2} Right click the nest again.
- :msg[iiex:shear-held-cold] Right click the machine with a wrench to free the piece, and heat it in the hollow fire forge.
- :msg[iiex:shear-held-cold-noheater] Add a flywheel to the line, or take another machine off it.
- :msg[iiex:stroke-held-belt] Join the machine to the line shaft itself.
- :msg[iiex:stroke-held] The line is too weak or stands still. The cut goes on when it turns again.
:::
