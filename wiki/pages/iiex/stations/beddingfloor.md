---
pictures:
  ore-beddingfloor-black: [brick]
  ore-beddingfloor-oak: [timber]
stages:
  ore-beddingfloor-black:
    - Walls
  ore-beddingfloor-oak:
    - Walls
---

Here crushed ore and lime become burden, the load that a blast furnace takes. You lay them on the floor in layers and dig down through all of them at once, and that mixes them. Brick and timber work the same.

:::before
- The bedding floor diagram, and a vice bench to make the floor.
- A trowel for a brick floor, or a hammer for a timber one.
- Iron ore in bulk: [Ore seams](/current/iiex/mechanics/ore-seams/) shows where to find it.
- A vanilla pulverizer for the ore and the lime.
- A shovel, and a charging box to carry the burden.

The floor is three blocks wide and four long. Its front is open, and the burden is thrown out there, so keep that side clear.
:::

:::build
Make the floor at the vice bench and place it. Then raise the walls with bricks of the same colour or boards of the same wood.
:::

:::run
1. **Lay the ore.** Sneak and right click the floor with crushed iron ore to lay one. With sprint held as well you lay the whole stack.
2. **Lay the lime.** Do the same with crushed limestone. Aim for 3 lime to 57 ore, which is 5% flux. From 3% to 8% is standard, and the floor tells you where you stand. A blast furnace on coke takes 4.5% to 20%: see [[Ore handling and burden]].

   > Bedding floor
   >
   > :msg[iiex:beddingfloor-willdig]{0="5" 1="standard"}
3. **Take some back.** Right click with an empty hand to take one off the top, or with sprint held to take a stack. This works only until the first dig.
4. **Dig it.** Hold left click with a shovel. Each dig throws out up to :value[BeddingFloorDigItems] burden. Or right click the bed with a charging box, and the box fills straight from the cut.
5. **Dig it empty.** Once cut, the floor takes nothing new until the last burden is out. Six laid items give one burden.

   > Bedding floor
   >
   > :msg[iiex:beddingfloor-cut]{0="4" 1="10"}

A full bed is 1125 laid items.

The floor also stores things. Crushed ore with no lime on it, or a bed of ore chunks, nuggets, metal bits or furnace scrap, digs back as you laid it.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[game:ingameerror-iiex-beddingfloor-shovel] You right clicked with the shovel.
- :msg[game:ingameerror-iiex-beddingfloor-cut] The bed has been dug into. Dig out the rest first.
- :msg[game:ingameerror-iiex-beddingfloor-full] Dig this bed before you lay more.
- :msg[game:ingameerror-iiex-beddingfloor-takes-empty] The item fits neither kind of bed.
- :msg[game:ingameerror-iiex-beddingfloor-takes-open] Only ore lies there so far. Lay lime on it, or take the ore off to lay something else.
- :msg[game:ingameerror-iiex-beddingfloor-takes-burden] Lumps and scrap need a bed of their own.
- :msg[game:ingameerror-iiex-beddingfloor-takes-lumps] Ore for burden needs a bed of its own.

Only a shovel leaves the floor standing. Any other tool breaks it, and the bed spills out.
:::
