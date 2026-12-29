---
stages:
  forming-rollingmill:
    - First standard
    - Second standard
    - Chocks
    - Pinion stand
    - Lower shafts
    - Top shaft
    - Safety caps
    - Screws
    - First apron
    - Second apron
numbers:
  - label: Rolls best at
    value: RollingTempC
    unit: C
  - label: Cold iron is harder to roll by
    value: RollingColdStressMultiplier
    unit: times
---

The rolling mill squeezes hot iron between two rolls, a little thinner with every pass. It makes the bars and the plates that the shear and the fastener machines work on, and it welds piles of bar into better iron.

:::before
- The rolling mill diagram, and a vice bench for the frame and the parts.
- An engine lathe for the rolls, the chocks, the screws and the screw boxes.
- A wrench for every stage.
- A line shaft that turns.
- A hollow fire forge, lit and blown, close by.
- Iron shingled blooms from a helve.

The mill is five blocks long, three deep and two high. The line shaft joins it at ground level at either end and runs through to the next machine. Iron goes in on one long side and comes out on the other, so leave room to walk round.
:::

:::build
Make the frame at the vice bench and place it. All ten stages are paid on the frame with the wrench. The mill takes no rolls and no iron until the second apron hangs.

The rolls come last. Lay two of them together in the hand grid to make a roll set: an upper and a lower grooved roll, an upper and a lower flat roll, or two wide flat rolls. Make the grooved set first.
:::

:::run
1. **Fit the roll set.** Right click the rolls with it. A wrench on the rolls takes it off again.
2. **Heat the iron.** Take it out of the fire at :value[RollingTempC] C or more.
3. **Find the side.** Hold the piece and look at the mill. It names the side to feed from and the next pass. The side follows the way the shaft turns.

   > Rolling mill
   >
   > :msg[rollingmill-info-side]{0=north}
   >
   > :msg[rollingmill-info-next]{0=2 1=1.75 2=1.5}
4. **Feed it.** Right click the deck on that side. The piece goes through once and comes to rest on the far deck's table.
5. **Go round.** Pick it up, carry it back and feed it again, until the game says it is finished. Heat it again when it cools: cold iron loads the shaft far more.

| Set | From | You get |
|---|---|---|
| Grooved | Bloom | Square bar |
| Grooved | Square bar | Stock for 4 small squares, cut at the shear |
| Grooved | Small square | Stock for 4 heading rods, cut at the shear |
| Grooved | Four-bar pile | Stock for 4 square bars, cut at the shear |
| Grooved | Rod pile | Iron rod, in one pass |
| Flat | Bloom | Merchant bar |
| Wide flat | Bloom | Plate bar |
| Wide flat | Four-bar pile | Iron plate |

**Piles.** Four merchant bars in the hand grid make a four-bar pile, and four merchant bar halves a rod pile. A square bar rolled from a bloom is No. 1 iron and joins no pile. One of No. 2 iron does.

**The gap.** Only the wide flat set is screwed down. Before a pass, set the gap that the mill names. Hold right click on the screw at either end to lower the top roll, and hold sneak as well to raise it. Every new gap takes two passes: leave the screw alone for the second.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### The mill refuses the piece

- :msg[game:ingameerror-iiex-rollingmill-norollset] Fit one.
- :msg[game:ingameerror-iiex-rollingmill-offdeck]{0=north} Walk round to that side.
- :msg[rollingmill-info-needs]{0="wide flat roll set"} The set in the mill does not roll this piece.
- :msg[game:ingameerror-iiex-rollingmill-wontweld] A pile welds at rolling heat only.
- :msg[game:ingameerror-iiex-rollingmill-partcropped] The shear has begun on this piece.
- :msg[game:ingameerror-iiex-partworked-nailcutter] A begun nail plate is finished only at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] A begun heading rod or small square is finished only at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] A begun bolt blank is finished only at the bolt cutter.
- :msg[game:ingameerror-iiex-rollingmill-raised] Right click a screw.

### The gap is wrong

- :msg[game:ingameerror-iiex-rollingmill-wontbite]{0=1.5} The rolls are too close. Raise the top roll.
- :msg[game:ingameerror-iiex-rollingmill-noreduction] Lower the top roll.
- :msg[game:ingameerror-iiex-rollingmill-locked] Grooved and flat rolls need no setting.

### The rolls stop

- :msg[rollingmill-info-stalled] Hold sprint and right click a screw. The top roll lifts and the piece comes back to your hand. Heat it, right click the screw to lower the roll, and feed it again. If it jams hot, take another machine off the line or add a flywheel.
- :msg[rollingmill-info-stalled-nodrive] The shaft stands still. The pass goes on when it turns again.
:::
