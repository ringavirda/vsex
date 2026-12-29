---
stages:
  furnace-hollowfire:
    - Air fittings
    - Fire plates
    - Hearth brickwork
    - Frame
    - Walls and roof
    - Top course
    - Front plate
    - Doors
numbers:
  - label: Hot enough for the rolling mill
    value: RollingTempC
    unit: C
---

The hollow fire forge heats iron for the rolling mill: blooms, piles, bars and plates. It also takes ingots, iron balls, anvil faces and pieces begun on an anvil. The pieces lie in an open flame above the fuel. It needs air to reach rolling heat, from a bellows or from a tub blast machine.

:::before
- Two diagrams, the hollow fire forge diagram and the hollow fire forge air diagram, and a vice bench for the base.
- The pit flask, the floor flask and the long flask.
- A vanilla anvil for the forged levers and the chains.
- A wrench, a hammer and a trowel for the stages.
- A vanilla bellows, or a tub blast machine with riveted pipe.
- Coke, charcoal or coal, and a torch or a firestarter.

The forge is three blocks across, two deep and three high. As you place it, the mouth comes to face you, and the front row stands one block nearer than the block you set. Leave the block behind the middle free for the air pipe. Leave the block at the right end of the front row, as you face the mouth, free for a bellows.
:::

:::build
Lay the base at the vice bench from 13 refractory bricks of one tier, and place it. Everything else is paid on the forge. The bricks of one stage are of one tier too, but each stage may have its own.

The forge takes no fuel, fire or stock until the doors hang.
:::

:::run
1. **Lift a leaf.** Two leaves close the mouth. Right click a leaf or its lever to lift it, and again to let it down.
2. **Lay the fuel.** Right click the fuel heap under the mouth with coke, charcoal or coal. Each click adds one piece, up to 8 of one kind. Coke burns hottest.
3. **Light it.** Hold right click on the heap with a lit torch or a firestarter for three seconds, sneaking or not.
4. **Blow it.** Without air the fire stands at 800 C on coke, too cold for the mill. At full blast it reaches about 1300 C.
   - **With a bellows:** set it on the ground at the right end of the front row, with its nozzle to the forge, and pump. The fire dies down again when you stop.
   - **With a tub blast machine:** lead its pipe to the port behind the forge and right click the blast valve to open it. The air holds as long as the machine turns.

   > Hollow fire forge
   >
   > :msg[hollowfire-source-main]
5. **Lay a piece in.** Lift the leaf in front of the place, then right click the spot in the mouth with the piece. Short pieces and piles lie at the two ends, bars along the back and front rows, plates across the whole fire. A piece that reaches past the middle needs both leaves up.
6. **Let the leaves down.** Behind a lifted leaf a piece heats at half the rate.
7. **Take it.** Look at the forge: it lists every piece with its heat. When yours is hot enough, lift the leaf and right click the piece with an empty hand. Carry it to the mill at once.

The fire burns until the fuel is gone, and you cannot put it out. Lay only the fuel that the work needs. More air also burns it faster.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### The fire

- :msg[game:ingameerror-iiex-hollowfire-unbuilt] Pay the last stage first.
- :msg[game:ingameerror-iiex-hollowfire-nocoke] Lay fuel on the heap, then light it.
- :msg[game:ingameerror-iiex-hollowfire-wrongfuel] Let the heap burn down before you lay another kind.
- :msg[game:ingameerror-iiex-firebox-refused] Use coke, charcoal or a better coal.
- :msg[game:ingameerror-iiex-hollowfire-cokefull] Eight pieces fill the heap.

### No air

- :msg[iiex:hollowfire-source-none] Pump the bellows, or look at the pipe and at the machine that blows.
- :msg[iiex:hollowfire-cock-main] Right click the blast valve to open it.

### A piece does not go in

- :msg[game:ingameerror-iiex-hollowfire-doorshut] Right click the leaf in front of the place.
- :msg[game:ingameerror-iiex-hollowfire-bothleavesshut] The piece reaches past the middle of the fire.
- :msg[game:ingameerror-iiex-hollowfire-full] Take a piece out first.
- :msg[game:ingameerror-iiex-hollowfire-mixedpile]{0="Iron shingled bloom"} One place holds one kind of piece. Lay yours at another place.
- :msg[game:ingameerror-iiex-hollowfire-notstock] Only the pieces above go in.
- :msg[game:ingameerror-iiex-hollowfire-notsmithable] Pigs and castings do not go into this fire.
:::
