---
handbook: 17-hollowfire
read: "b66f803b30"
---

A vanilla forge heats an ingot. The rolling mill wants more: shingled blooms, piles, long bars and plates, all hot enough to roll. The hollow fire forge holds them all in an open fire, and with air blown into it, it gets them hot enough for the mill. Build it before the mill.

:::need
- :item[iiex:diagram-furnace-hollowfire] and :item[iiex:diagram-furnace-hollowfireair], and the castings they give
- 13 refractory bricks for the base and 20 more for the walls, and 1 fire clay
- Iron rods, iron plates and bolts and nuts
- 2 forged levers and 4 iron hoisting chains, smithed at the anvil
- A wrench, a hammer and a trowel
- A vanilla bellows, or a :item[iiex:furnace-twintubblower-n] with its pipe
- Coke, charcoal or coal, and a torch or a firestarter
:::

:::have
- :pic{name=hollowfire.webp alt="The hollow fire forge"} :item[iiex:furnace-hollowfire-n]
:::

## Lay the base

:::steps
1. **Cast the parts.** Draw both diagrams, carve their patterns and pour the castings. The stand pipe, the nozzle, the tue iron and the blast valve are cast on end in the pit flask round a dry core.

   ::pic{name=hollowfire-01.webp alt="The castings of the hollow fire forge laid out on the ground"}
2. **Lay the bricks.** Put the hollow fire forge diagram in the vice bench, lay 13 refractory bricks of one kind on the shadow and press Craft.

   ::grid{recipe=reverberatory pick=iiex:furnace-hollowfire-n}

   ::pic{name=hollowfire-02.webp alt="The vice bench with the hollow fire forge diagram, 13 refractory bricks laid in, and the base as the result"}
3. **Place it.** The forge is three blocks across, two deep and three high. Leave the block behind the middle free for the air pipe, and the block against the right end of the front row free for a bellows, as you stand facing the mouth.

   ::pic{name=hollowfire-03.webp alt="The brick base of the forge placed"}
:::

## Build it up

Each stage is paid on the forge itself: keep what it takes in your hotbar, hold the tool it names and right click the forge.

:key[rightmouse]

:::steps
4. **Fit the air fittings.** The cast fittings go in first, with the wrench.

   ::takes{block=furnace-hollowfire-n stage=2}

   ::pic{name=hollowfire-04.webp alt="The nozzle and the stand pipe fitted on the base"}

   ::pic{name=hollowfire-04b.webp alt="The blast valve and the pipe port on the back of the base"}
5. **Lay the fire floor.** The fire plates with the hammer, then the brick floor with the trowel.

   ::takes{block=furnace-hollowfire-n stage=3}

   ::takes{block=furnace-hollowfire-n stage=4}

   ::pic{name=hollowfire-05.webp alt="The brick fire floor laid, with the opening for the fuel in the middle"}
6. **Raise the frame.** The uprights and the lintel with the wrench.

   ::takes{block=furnace-hollowfire-n stage=5}

   ::pic{name=hollowfire-06.webp alt="The uprights and the lintel standing round the forge"}
7. **Close the roof.** The roof plates and the brick above them with the trowel.

   ::takes{block=furnace-hollowfire-n stage=6}

   ::takes{block=furnace-hollowfire-n stage=7}

   ::pic{name=hollowfire-07.webp alt="The roof closed over the mouth"}
8. **Hang the doors.** The front plate and the door posts, then the leaves with their levers and chains, all with the wrench.

   ::takes{block=furnace-hollowfire-n stage=8}

   ::takes{block=furnace-hollowfire-n stage=9}

   ::pic{name=hollowfire-08.webp alt="The finished forge with both leaves down"}
:::

The forge takes no stock, fuel or light until the last stage is paid.

## Light the fire

:::steps
9. **Lift a leaf.** The mouth is closed by two leaves. Right click a leaf or its lever to lift it, and again to let it down.

   :key[rightmouse]

   ::pic{name=hollowfire-09.webp alt="Both leaves lifted, the mouth and the empty hearth open"}
10. **Lay the fuel.** Hold coke, charcoal or coal and right click the fuel heap under the mouth. Each click adds one piece. The heap takes one kind at a time, and no lignite.

    :key[rightmouse]

    ::pic{name=hollowfire-10.webp alt="Coke heaped in the middle of the hearth"}
11. **Light it.** Hold a lit torch or a firestarter and hold right click on the heap for three seconds, sneaking or not.

    :key[rightmouse]

    ::pic{name=hollowfire-11.webp alt="The fuel heap burning in the open mouth"}
:::

## Blow it

Without air the fire stays below :value[RollingTempC] C, too cold for the mill. Look at the forge while it is unlit: the block info gives the heat it reaches unblown and at full blast on the fuel in the heap. Coke burns hottest.

:::steps
12. **Pump a bellows.** Set a vanilla bellows on the ground against the right end of the front row, with its nozzle to the forge, and pump it. Each stroke blows the fire up, and it dies down again when you stop.

    ::pic{name=hollowfire-12.webp alt="A vanilla bellows against the right end of the front row, the fire flaring at a stroke"}
13. **Or join the blast main.** Join the riveted pipe of a :item[iiex:furnace-twintubblower-n] to the port behind the middle of the forge, then right click the blast valve at the back to open it. The air keeps coming as long as the blower runs. More air also burns the fuel faster.

    :key[rightmouse]

    ::pic{name=hollowfire-13.webp alt="The riveted pipe from the tub blast machine joined to the port at the back of the forge"}

    ::pic{name=hollowfire-13b.webp alt="The blast valve at the back of the forge, its block info reading open"}
:::

## Heat a piece

:::steps
14. **Lay it in.** Lift the leaf in front of the place you want, hold the piece and right click that spot in the mouth. Piles and short pieces lie at the two ends, bars along the back and front rows, plates across the whole fire. A piece that reaches past the middle needs both leaves up.

    :key[rightmouse]

    ::pic{name=hollowfire-14.webp alt="A pile lying in the back of the mouth beside the fire"}
15. **Let the leaves down.** A piece behind a lifted leaf heats at half the rate.

    ::pic{name=hollowfire-15.webp alt="Both leaves down over the burning fire"}
16. **Watch it.** The block info gives the heat of the fire, the air, the fuel left and the heat of every piece.

    ::pic{name=hollowfire-16.webp alt="The forge with its block info: the heat of the fire, the air, the fuel left and the heat of the piece"}
17. **Take it.** When a piece stands at :value[RollingTempC] C or more, lift the leaf and right click the piece with an empty hand. Carry it to the mill at once.

    :key[rightmouse]
:::

The fire burns until its fuel is gone. There is no way to put it out, so lay only the fuel the work needs.

:::wrong
- :msg[iiex:hollowfire-source-none] No air arrives. Pump the bellows, or look at the pipe and the blower.
- :msg[iiex:hollowfire-cock-main] The pipe is joined and the valve is closed. Right click the blast valve to open it.
- :msg[game:ingameerror-iiex-hollowfire-unbuilt]
- :msg[game:ingameerror-iiex-hollowfire-doorshut]
- :msg[game:ingameerror-iiex-hollowfire-bothleavesshut] The piece reaches past the middle of the fire.
- :msg[game:ingameerror-iiex-hollowfire-wrongfuel] Burn the heap down before you lay another fuel.
- :msg[game:ingameerror-iiex-firebox-refused]
- :msg[game:ingameerror-iiex-hollowfire-cokefull]
- :msg[game:ingameerror-iiex-hollowfire-nocoke]
- :msg[game:ingameerror-iiex-hollowfire-full] Take a piece out, or lay the new one where its size fits.
- :msg[game:ingameerror-iiex-hollowfire-notsmithable]
- :msg[game:ingameerror-iiex-partworked-nailcutter] A begun nail plate is finished only at the nail machine.
- :msg[game:ingameerror-iiex-partworked-riveter] A begun heading rod or small square is finished only at the heading machine.
- :msg[game:ingameerror-iiex-partworked-boltcutter] A begun bolt blank is finished only at the bolt cutter.
:::

:::good
- The forge also heats ingots, iron balls, anvil faces and pieces begun on an anvil, and the heading rods and nail plates of the fastener machines.
- Breaking the forge drops every piece at its heat, and the fuel left in the heap.
:::
