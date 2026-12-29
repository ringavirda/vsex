---
stages:
  forming-riveter:
    - Shaft and gears
    - Press and levers
numbers:
  - label: Heat a heading rod or a small square to
    value: RollingTempC
    unit: C
  - label: Load on the shaft with nothing in the machine
    value: BenchStandingNm
    unit: N*m
---

The heading machine makes rivets from heading rod and bolt blanks from small squares. You load a hot piece and it works by itself. The die you fit decides which of the two it makes.

:::before
- A line shaft that turns. It can run on through this machine to the next one.
- The heading machine diagram and a vice bench, a long flask for the bed and the frames, and a floor flask for the small castings.
- An iron plate, a steel plate and a hammer for each die.
- Small squares and heading rods from the shear, and a fire to heat them.

The machine is one block wide, three deep and two high. As you place it, the end with the die and the bin comes toward you. The line shaft joins at the middle block, one block up, from either side.
:::

:::build
Make the frame at the vice bench and place it, then pay its two stages with the wrench. No line shaft can join before the first stage. If one already stands at either side, the first stage takes shaft keys as well.
:::

:::run
1. **Make a die.** An iron plate, a steel plate and a hammer in the hand grid give either die. The hammer goes in the lower right corner for the rivet die and in the upper right for the bolt die; the iron plate goes in the upper left corner and the steel plate below it.
2. **Fit it.** Hold the die and right click the machine. If another die is in it, that one comes back to you.

   > Heading machine
   >
   > :msg[iiex:bench-die-fitted-riveter]{0="Rivet die"}
   >
   > :msg[iiex:bench-takes]{0="Heading rod"}
3. **Heat the stock.** The rivet die takes heading rod and the bolt die takes small squares. Bring them to a bright heat in the forge or the hollow fire forge.
4. **Load it.** Hold the hot stock and right click the low block at the front, where the die sits. The machine takes one piece and finishes it without you. Keep right click down, and it takes the next one from your hand as soon as it is ready.

   > Heading machine
   >
   > :msg[iiex:bench-in-work]{0="Heading rod"}
   >
   > :msg[iiex:bench-stroking]{0="4.2"}
5. **Empty the bin.** Right click the bin beside the die with an empty hand. One heading rod gives four rivets, and one small square gives one lot of bolt blanks. The bin holds one kind at a time, so empty it when you change the die.

To take the die out, hold nothing, then sneak and right click the machine anywhere but the bin. The dies do not wear.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:ingameerror-iiex-bench-otherdie-nailcutter] The die is for that machine and stays in your hand.
- :msg[game:ingameerror-iiex-bench-otherdie-boltcutter] The die is for that machine and stays in your hand.
- :msg[game:ingameerror-iiex-partworked-nailcutter] A begun nail plate is finished only at the nail machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] A begun bolt blank is finished only at the bolt cutter.
- :msg[game:ingameerror-iiex-bench-nodie-riveter] The machine is empty. Fit a die first.
- :msg[game:ingameerror-iiex-bench-nojob-riveter] The die in the machine is not the one for this piece. Change it.
- :msg[iiex:bench-waiting] The shaft stands still. The machine begins when it turns.
- :msg[iiex:stroke-held] The shaft stopped half way. The machine goes on when it turns again.
- :msg[iiex:stroke-held-cold] Right click the machine with a wrench to get the piece back, and heat it.
- :msg[iiex:stroke-held-belt] Stop another machine on that belt, or fit larger pulleys.
- :msg[game:ingameerror-iiex-bench-midstroke] A piece of the other kind is still in the press. Let the machine finish it.
- :msg[game:ingameerror-iiex-bench-busy] The press stands still on a piece of the other kind. Free it with a wrench.
- :msg[game:ingameerror-iiex-bench-binfull-other]{0="Rivets (4)" 1="Bolt blanks"} Empty the bin.
- :msg[game:ingameerror-iiex-bench-binfull-full]{0="Rivets (4)"} The bin is full. Empty it.
:::
