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

The hollow fire forge heats iron for the rolling mill: blooms, piles, bars and plates. It also takes ingots, iron balls, anvil faces and pieces you've started on an anvil. The pieces lie in the open flame above the fuel. The fire only gets hot enough for rolling if you blow air into it, from a bellows or a tub blast machine.

:::before
- The hollow fire forge diagram and the hollow fire forge air diagram. The second one has the patterns and the core boxes for the stand pipe, the nozzle, the tue iron and the blast valve
- A vice bench for the base
- The pit flask, the floor flask and the long flask
- A vanilla anvil for the forged levers and the chains
- A wrench, a hammer and a trowel for the stages
- A vanilla bellows, or a tub blast machine with riveted pipe
- Coke, charcoal or coal, and a torch or a firestarter

The forge is three blocks across, two deep and three high. When you place it, the mouth faces you, and the front row is one block nearer to you than the block you set.

Leave two blocks free: the one behind the middle for the air pipe, and the one at the right end of the front row, as you face the mouth, for a bellows.
:::

:::build
Make the base at the vice bench from 13 refractory bricks of one tier, and place it. You build everything else on the forge itself. All the bricks of one stage have to be the same tier, but the next stage can use another.

You can't put in fuel or iron, or light the forge, until the doors are on.
:::

:::run
1. **Lift a leaf.** The mouth is closed by two doors, called leaves. Right click a leaf or its lever to lift it, and again to let it down.
2. **Lay the fuel.** Right click the fuel heap under the mouth with coke, charcoal or coal. Each click adds one piece, up to 8 of the same kind. Coke burns hottest.
3. **Light it.** Hold right click on the heap with a lit torch or a firestarter for three seconds, sneaking or not.
4. **Blow it.** Without air the fire only reaches 800 C on coke, which is too cold for the mill. At full blast it reaches about 1300 C.
   - **With a bellows:** put it on the ground at the right end of the front row, with its nozzle to the forge, and pump. The fire dies down again when you stop.
   - **With a tub blast machine:** connect its pipe to the port behind the forge and right click the blast valve to open it. You get air for as long as the machine turns.

   > Hollow fire forge
   >
   > :msg[hollowfire-source-main]
5. **Lay a piece in.** Lift the leaf in front of the place, then right click that spot in the mouth with the piece. Short pieces and piles go at the two ends, bars along the back and front rows, and plates across the whole fire. If a piece reaches past the middle, lift both leaves.
6. **Let the leaves down.** A piece behind an open leaf heats at half the speed.
7. **Take it.** Look at the forge to see every piece and how hot it is. When yours is hot enough, lift the leaf and right click the piece with an empty hand. Take it to the mill straight away.

Once the fire is lit, it burns until the fuel is gone, and more air burns it faster. So it's best to only add as much fuel as you need. If you want to stop earlier, you can put the fire out and get the fuel back with a shovel: lift a leaf, aim at the fuel heap and hold left click. The fuel comes out one piece at a time, and the fire goes out with the last one.

You can also rake the fire out with the leaves down, through the cleaning opening low in the front of the forge. A small cast iron door closes it. Right click the door with an empty hand to open it, then hold left click on the opening with the shovel. Without a chimney on the forge, it makes no difference to the fire whether this door is open or shut. If you've joined the forge to a [smoke stack](/current/iiex/machines/smokestack/), the stack draws its air through it.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### The fire

- :msg[game:ingameerror-iiex-hollowfire-unbuilt] Build the last stage first.
- :msg[game:ingameerror-iiex-hollowfire-nocoke] Put fuel on the heap, then light it.
- :msg[game:ingameerror-iiex-hollowfire-wrongfuel] Let the heap burn down, or rake it out with a shovel, before you add another kind.
- :msg[game:ingameerror-iiex-firebox-refused] Use coke, charcoal or a better coal.
- :msg[game:ingameerror-iiex-hollowfire-cokefull] The heap only holds eight pieces.

### No air

- :msg[iiex:hollowfire-source-none] Pump the bellows, or check the pipe and the tub blast machine.
- :msg[iiex:hollowfire-cock-main] Right click the blast valve to open it.

### A piece does not go in

- :msg[game:ingameerror-iiex-hollowfire-doorshut] Right click the leaf in front of that place to lift it.
- :msg[game:ingameerror-iiex-hollowfire-bothleavesshut] The piece reaches past the middle of the fire, so lift both leaves.
- :msg[game:ingameerror-iiex-hollowfire-full] Take a piece out first.
- :msg[game:ingameerror-iiex-hollowfire-mixedpile]{0="Iron shingled bloom"} Each place only holds one kind of piece. Put yours somewhere else.
- :msg[game:ingameerror-iiex-hollowfire-notstock] Only the pieces named at the top of this page go in.
- :msg[game:ingameerror-iiex-hollowfire-notsmithable] Pigs and castings don't go in this fire.
:::
