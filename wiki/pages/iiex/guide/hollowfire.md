---
handbook: 17-hollowfire
read: "e300c79cef"
---

The rolling mill only works iron that is at :value[RollingTempC] C or more, and the blooms, piles, long bars and plates you roll don't fit in a vanilla forge. The hollow fire forge is big enough to hold them, but it only gets that hot if you blow air into it. So before you build the mill, you need this forge and something that gives it air: either a vanilla bellows, or a blower and pipe.

:::need
### Brickwork

| Part | How many | Where made | What for |
|---|---|---|---|
| :pic{item="game:refractorybrick-fired-tier1"} Refractory brick | 33 |  | Base 13, above it 20 |
| :pic{item="game:mortar"} Mortar | 4 |  | Base 2, above it 2 |
| :pic{item="game:clay-fire"} Fire clay | 1 |  | Fire floor |

### Castings for the forge

| Part | How many | Where made | What for |
|---|---|---|---|
| :item[iiex:cast-hollowfire-hearthplates]{pic} | 1 | Floor flask | Fire floor |
| :item[iiex:cast-hollowfire-upright]{pic} | 4 | Long flask, 4 a pour | Frame |
| :item[iiex:cast-hollowfire-frame]{pic} | 1 | Long flask | Frame |
| :item[iiex:cast-hollowfire-roofplate]{pic} | 4 | Long flask, 4 a pour | Roof |
| :item[iiex:cast-hollowfire-front]{pic} | 1 | Long flask | Front |
| :item[iiex:cast-hollowfire-doorpost]{pic} | 2 | Long flask, 2 a pour | Front |

The patterns for these are on the :item[iiex:diagram-furnace-hollowfire].

### Castings for the air

| Part | How many | Where made | What for |
|---|---|---|---|
| :item[iiex:cast-hollowfire-reducer]{pic} | 1 | Pit flask, dry core | Air fittings |
| :item[iiex:cast-hollowfire-nozzle]{pic} | 1 | Pit flask, dry core | Air fittings |
| :item[iiex:cast-hollowfire-tueiron]{pic} | 1 | Pit flask, dry core | Air fittings |
| :item[iiex:cast-hollowfire-cock]{pic} | 1 | Pit flask, dry core | Air fittings |

The patterns for these are on the :item[iiex:diagram-furnace-hollowfireair], and so are their core boxes.

### Ironwork

| Part | How many | Where made | What for |
|---|---|---|---|
| :pic{item="game:rod-iron"} Iron rod | 20 |  | 14 for the doors |
| :pic{item="game:metalplate-iron"} Iron plate | 2 |  | Doors |
| :item[iiex:bolt]{pic} | 8 | Anvil, screw plate | Frame, doors and air |
| :item[iiex:lever]{pic} | 2 | Anvil | Doors |
| :item[iiex:chain-iron]{pic} | 4 | Anvil | Doors |

The levers and the chains take one iron ingot each.

### Tools

| Part | How many | Where made | What for |
|---|---|---|---|
| :item[iiex:trowel-iron]{pic} | 1 | Anvil, hand grid | Brickwork |
| Wrench and hammer | 1 each |  | Building |
| A torch or a firestarter | 1 |  | Lighting the fire |

### To run it

| Part | How many | Where made | What for |
|---|---|---|---|
| A vanilla bellows | 1 |  | Air by hand |
| :item[iiex:furnace-twintubblower-n]{pic} with its pipe | 1 | Vice bench | Air without pumping |
| :pic{item="game:charcoal"} Charcoal, coke or coal, but not lignite | Up to 8 |  | The fire |
:::

:::have
- :pic{name=hollowfire.webp alt="The hollow fire forge"} :item[iiex:furnace-hollowfire-n]
:::

## Casting the parts

:::steps
1. **Cast the parts.** The patterns are split between two diagrams, so you first need to draw both, cut their patterns and pour the castings. The hollow fire forge diagram has the forge itself, and the air diagram has the parts the air goes through: the stand pipe, the nozzle, the tue iron and the blast valve. Those four are hollow, so you have to pour them upright in the pit flask with a dry core.

   ::pic{name=hollowfire-01.webp alt="The castings of the hollow fire forge laid out on the ground"}
:::

## Laying the base

:::steps
2. **Lay the bricks.** You'll build the forge on a brick base, which you can make at the vice bench. Put the hollow fire forge diagram in it, lay 13 refractory bricks of one kind and 2 mortar on the shadows and press Craft.

   ::grid{recipe=reverberatory pick=iiex:furnace-hollowfire-n}

   ::pic{name=hollowfire-02.webp alt="The vice bench with the hollow fire forge diagram, 13 refractory bricks and 2 mortar laid in, and the base as the result"}
3. **Place it.** The forge will be three blocks across, two deep and three high. Besides that, leave some room next to it free, because you'll need it later to bring air in. If you want to use a pipe, that's the block behind the middle. If you want to use a bellows, it's the block to the right of the front row, as you stand facing the doors.

   ::pic{name=hollowfire-03.webp alt="The brick base of the forge placed"}
:::

## Building the forge up

From here on, you build each stage on the forge itself. Keep the materials in your hotbar, hold the tool that the stage needs and right click the forge.

:key[rightmouse]

:::steps
4. **Fit the air fittings.** Start with the cast parts that will carry the air to the fire. You need the wrench for them.

   ::takes{block=furnace-hollowfire-n stage=2}

   ::pic{name=hollowfire-04.webp alt="The nozzle and the stand pipe fitted on the base"}

   ::pic{name=hollowfire-04b.webp alt="The blast valve and the pipe port on the back of the base"}
5. **Lay the fire floor.** The next two stages give you the floor that the fuel and the iron will lie on. Lay the fire plates with the hammer first, then the brick floor with the trowel.

   ::takes{block=furnace-hollowfire-n stage=3}

   ::takes{block=furnace-hollowfire-n stage=4}

   ::pic{name=hollowfire-05.webp alt="The brick fire floor laid, with the opening for the fuel in the middle"}
6. **Raise the frame.** Before you can close the forge at the top, you need its frame. Take the wrench again and put up the uprights and the lintel, which is the beam across them. The small cast iron door low in the front goes on with them. It closes the cleaning opening, through which you can rake the fire out later.

   ::takes{block=furnace-hollowfire-n stage=5}

   ::pic{name=hollowfire-06.webp alt="The uprights and the lintel standing round the forge, the cleaning door low in the front"}
7. **Close the roof.** With the frame up, you can lay the roof plates and then the brick on top of them, both with the trowel.

   ::takes{block=furnace-hollowfire-n stage=6}

   ::takes{block=furnace-hollowfire-n stage=7}

   ::pic{name=hollowfire-07.webp alt="The roof closed over the mouth"}
8. **Hang the doors.** Now only the front is missing. Fit the front plate and the door posts first, then hang the two doors with their levers and chains. You need the wrench for all of this.

   ::takes{block=furnace-hollowfire-n stage=8}

   ::takes{block=furnace-hollowfire-n stage=9}

   ::pic{name=hollowfire-08.webp alt="The finished forge with both leaves down"}
:::

You have to build every stage before you can use the forge. Until then, you can't put in fuel or iron, or light it.

## Blowing the fire

Without air, the fire reaches 800 C on coke and less on charcoal or coal, which is too cold for the mill. At full air, you can get it to about 1300 C on coke. So get the air ready before you light the fire. There are two ways to do it.

:::steps
9. **Set up a bellows.** The simplest way to get air is a vanilla bellows, but you have to pump it yourself. As you stand facing the doors of the forge, put it on the ground against the right end of the front row, with its nozzle to the forge. Once the fire is burning, pump it. The fire gets hotter with each stroke, but it dies down again when you stop, so you'll have to keep pumping while your iron heats.

   ::pic{name=hollowfire-12.webp alt="A vanilla bellows against the right end of the front row, the fire flaring at a stroke"}
10. **Or join the blast main.** If you don't want to pump by hand, you can use the blast main, the air pipe from your blower. This takes more building, but it gives you air for as long as the blower runs. Connect the riveted pipe of a :item[iiex:furnace-twintubblower-n] to the port behind the middle of the forge, then right click the blast valve at the back to open it.

    :key[rightmouse]

    ::pic{name=hollowfire-13.webp alt="The riveted pipe from the tub blast machine joined to the port at the back of the forge"}

    ::pic{name=hollowfire-13b.webp alt="The blast valve at the back of the forge, its block info reading open"}
:::

Whichever way you choose, keep an eye on the fuel once the fire is lit, because the more air you give it, the faster it burns.

## Lighting the fire

:::steps
11. **Lift a leaf.** You reach the fire through the mouth, which is closed by two doors called leaves. Right click a leaf or its lever to lift it, and again to let it down.

    :key[rightmouse]

    ::pic{name=hollowfire-09.webp alt="Both leaves lifted, the mouth and the empty hearth open"}
12. **Lay the fuel.** With a leaf up, hold coke, charcoal or coal and right click the fuel heap under the mouth. Each click adds one piece, and you can put in up to 8. Choose your fuel before you start, because you can only use one kind at a time. Lignite doesn't work here at all.

    Coke burns hottest. If you want to know what to expect from your fuel, look at the forge before you light it. The block info gives the heat with no air and the heat at full blast.

    :key[rightmouse]

    ::pic{name=hollowfire-10.webp alt="Coke heaped in the middle of the hearth"}
13. **Light it.** Take a lit torch or a firestarter and hold right click on the heap for three seconds. It works the same whether you sneak or not.

    :key[rightmouse]

    ::pic{name=hollowfire-11.webp alt="The fuel heap burning in the open mouth"}
:::

## Heating a piece

:::steps
14. **Lay it in.** Each kind of piece has its own place in the fire. Piles and short pieces go at the two ends, bars go along the back and front rows, and plates go across the whole fire. Lift the leaf in front of the place you want to use, then hold the piece and right click that spot in the mouth. If the piece reaches past the middle, you have to lift both leaves, and the game tells you which one is down.

    :key[rightmouse]

    ::pic{name=hollowfire-14.webp alt="A pile lying in the back of the mouth beside the fire"}
15. **Let the leaves down.** Don't forget to close the leaves again, because a piece behind an open leaf only heats at half the speed.

    ::pic{name=hollowfire-15.webp alt="Both leaves down, the cleaning door shut below them"}
:::

## Taking the piece out

:::steps
16. **Watch it.** You can follow the heat in the block info without opening anything. It shows how hot the fire and each piece are, how much air you have and how much fuel is left. If a piece heats too slowly, check the air first.

    ::pic{name=hollowfire-16.webp alt="The forge with its block info: the heat of the fire, the air, the fuel left and the heat of the piece"}
17. **Take it.** When a piece is at :value[RollingTempC] C or more, it's ready to roll. Lift the leaf, right click the piece with an empty hand, and take it straight to the mill before it cools.

    :key[rightmouse]
:::

Once the fire is lit, it burns until the fuel is gone, so it's best to add only as much fuel as you need for the pieces you want to heat. If you want to stop earlier, you can put the fire out and get the fuel back with a shovel: lift a leaf, aim at the fuel heap and hold left click. The fuel comes out one piece at a time, and the fire goes out with the last one.

:key[leftmouse]

You can also rake the fire out with the leaves down, through the cleaning opening low in the front of the forge. Right click its cast iron door with an empty hand to open it, then hold left click on the opening with the shovel. As long as the forge has no chimney, it makes no difference to the fire whether this door is open or shut.

If you only need a break between two heats, let both leaves down and cut the air. On coke the fire then sinks to 600 C, and its fuel lasts three times as long as in a fire you don't blow. The block info says :msg[iiex:hollowfire-damped]

You can also fit a finished forge with a flue that joins it to a tall chimney. The chimney then draws the air through the fire, so you need neither a bellows nor a blower. See [[Smoke Stack and Flues]].

:::wrong
- :msg[iiex:hollowfire-source-none] The forge gets no air. Pump the bellows, or check the pipe and the blower.
- :msg[iiex:hollowfire-cock-main] The pipe is connected but the valve is closed. Right click the blast valve to open it.
- :msg[game:ingameerror-iiex-hollowfire-unbuilt]
- :msg[game:ingameerror-iiex-hollowfire-doorshut]
- :msg[game:ingameerror-iiex-hollowfire-bothleavesshut] The piece reaches past the middle of the fire, so one open leaf isn't enough for it.
- :msg[game:ingameerror-iiex-hollowfire-wrongfuel] Let the heap burn down, or rake it out with a shovel, before you add another fuel.
- :msg[game:ingameerror-iiex-firebox-refused]
- :msg[game:ingameerror-iiex-hollowfire-cokefull]
- :msg[game:ingameerror-iiex-hollowfire-nocoke]
- :msg[game:ingameerror-iiex-hollowfire-full] Take a piece out, or put the new one in a place where it fits.
- :msg[game:ingameerror-iiex-hollowfire-notsmithable]
- :msg[game:ingameerror-iiex-partworked-nailcutter] If you've started a nail plate, you have to finish it at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] If you've started a heading rod or a small square, you have to finish it at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] If you've started a bolt blank, you have to finish it at the bolt cutter.
:::

:::good
- The forge isn't only for the mill. You can also heat ingots, iron balls, anvil faces and pieces you've started on an anvil here, as well as the heading rods and nail plates for the fastener machines.
- If you need to move the forge, you won't lose what's in it. When you break it, every piece drops and keeps its heat, and the fuel left in the heap drops too.
:::
