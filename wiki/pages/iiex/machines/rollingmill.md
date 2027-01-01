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

The rolling mill presses hot iron between two rolls, and the iron gets a little thinner with every pass. It makes the bars and plates that you need for the shear and the fastener machines, and it welds piles of bars into better iron.

:::before
- The rolling mill diagram, and a vice bench for the frame and the parts
- An engine lathe for the rolls, the chocks, the screws and the screw boxes
- A wrench for every stage
- A line shaft that turns
- A hollow fire forge close by, lit and blown
- Iron shingled blooms from a helve hammer

The mill is five blocks long, three deep and two high. The line shaft can join it at either end, at ground level, and it runs on through the mill to the next machine. The iron goes in on one long side and comes out on the other, so leave room to walk round.
:::

:::build
Make the frame at the vice bench and place it. If there's already a shaft at either end, placing it uses shaft keys as well. You build all ten stages on the frame with the wrench. You need four chocks, because two of them become the safety caps. You can't put in rolls or iron until the second apron is on.

Make the rolls last. Put two of them together in the hand grid to make a roll set. Make the grooved set first:

- **Grooved:** an upper and a lower grooved roll
- **Flat:** an upper and a lower flat roll
- **Wide flat:** two wide flat rolls
:::

:::run
1. **Fit the roll set.** Right click the rolls with it. To take it off again, right click the rolls with a wrench.
2. **Heat the iron.** Take it out of the fire when it's at :value[RollingTempC] C or more.
3. **Find the side.** Hold the piece and look at the mill. The block info tells you which side to feed it from and what the next pass is. The side depends on which way the shaft turns.

   > Rolling mill
   >
   > :msg[rollingmill-info-side]{0=north}
   >
   > :msg[rollingmill-info-next]{0=2 1=1.75 2=1.5}
4. **Feed it.** Right click the deck on that side. The piece goes through once and stops on the table on the far side.
5. **Go round.** Pick it up, carry it back and feed it in again, until the game says it's finished. If it cools down, heat it again, because cold iron loads the shaft far more.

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

**Piles.** Four merchant bars in the hand grid make a four-bar pile, and four merchant bar halves make a rod pile. A square bar that you rolled straight from a bloom doesn't go into a pile, because it's No. 1 iron. A square bar of No. 2 iron does.

**The gap.** You only set the gap between the rolls for the wide flat set. The block info ends with the gap for the next pass, for example "gap 1.5". Set the rolls to that gap. Hold right click on the screw at either end to lower the top roll. To raise it, hold sneak as well. Each new gap takes two passes, so leave the screw alone for the second one.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### The mill refuses the piece

- :msg[game:ingameerror-iiex-rollingmill-norollset] Fit a roll set.
- :msg[game:ingameerror-iiex-rollingmill-offdeck]{0=north} Walk round to that side.
- :msg[rollingmill-info-needs]{0="wide flat roll set"} The rolls in the mill don't work on this piece. Fit the set that the message names.
- :msg[game:ingameerror-iiex-rollingmill-wontweld] A pile only welds at rolling heat, so heat it again.
- :msg[game:ingameerror-iiex-rollingmill-partcropped] You've already cut pieces off this one at the shear. Finish it there.
- :msg[game:ingameerror-iiex-partworked-nailcutter] If you've started a nail plate, you have to finish it at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] If you've started a heading rod or a small square, you have to finish it at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] If you've started a bolt blank, you have to finish it at the bolt cutter.
- :msg[game:ingameerror-iiex-rollingmill-raised] The top roll is up. Right click a screw to lower it.

### The gap is wrong

- :msg[game:ingameerror-iiex-rollingmill-wontbite]{0=1.5} The rolls are too close together. Raise the top roll.
- :msg[game:ingameerror-iiex-rollingmill-noreduction] The rolls are too far apart. Lower the top roll.
- :msg[game:ingameerror-iiex-rollingmill-locked] You don't need to set the gap for grooved or flat rolls.

### The rolls stop

- :msg[rollingmill-info-stalled] The piece is stuck. Hold sprint and right click a screw. The top roll lifts and you get the piece back. Heat it, right click the screw to lower the roll, and feed it in again. If it gets stuck while it's still hot, take another machine off the line or add a flywheel.
- :msg[rollingmill-info-stalled-nodrive] The shaft isn't turning. The pass goes on when it turns again.
:::
