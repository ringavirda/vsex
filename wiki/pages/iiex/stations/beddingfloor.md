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

On the bedding floor you mix crushed ore and lime into burden, the mixture that a blast furnace takes. You lay them on the floor in layers, then dig down through all the layers at once, and that mixes them. Brick floors and timber floors work the same way.

:::before
- The bedding floor diagram, and a vice bench to make the floor
- Bricks in one of the seven colors and mortar for a brick floor, but not fire brick or clinker. Or boards and iron nails and strips for a timber one
- A trowel for a brick floor, or a hammer for a timber one
- A lot of iron ore. [Ore seams](/current/iiex/mechanics/ore-seams/) shows where to find it
- A vanilla pulverizer for the ore and the lime
- A shovel, and a charging box to carry the burden

The floor is three blocks wide and four long. Its front is open, and the burden is thrown out on that side, so keep it clear.
:::

:::build
Make the floor at the vice bench and place it. Then build the walls with bricks of the same color or boards of the same wood.
:::

:::run
1. **Lay the ore.** Sneak and right click the floor with crushed iron ore to lay one piece. If you hold sprint as well, you lay the whole stack.
2. **Lay the lime.** Do the same with crushed limestone. Aim for 3 lime to 57 ore, which is 5% flux. Over 3% and up to 8% is standard, and the block info tells you how much you have. If the blast furnace burns coke, it takes 4.5% to 20% instead. See [[Ore handling and burden]].

   > Bedding floor
   >
   > :msg[iiex:beddingfloor-willdig]{0="5" 1="standard"}
3. **Take some back.** Right click with an empty hand to take one item off the top. Hold sprint as well to take a stack. You can only do this before the first dig.
4. **Dig it.** Hold left click with a shovel. Each dig throws out up to :value[BeddingFloorDigItems] burden. You can also right click the bed with a charging box, and the burden goes straight into the box.
5. **Dig it empty.** Once you start digging, you can't lay anything new until all the burden is out. Every six items you laid give one burden.

   > Bedding floor
   >
   > :msg[iiex:beddingfloor-cut]{0="4" 1="10"}

A full bed holds 1125 items.

You can also use the floor for storage. If you lay crushed ore with no lime on it, or a bed of ore chunks, nuggets, metal bits or furnace scrap, you get back what you laid.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[game:ingameerror-iiex-beddingfloor-shovel] You right clicked with the shovel. Hold left click to dig.
- :msg[game:ingameerror-iiex-beddingfloor-cut] You've already started digging this bed. Dig out the rest first.
- :msg[game:ingameerror-iiex-beddingfloor-full] Dig this bed before you lay more.
- :msg[game:ingameerror-iiex-beddingfloor-takes-empty] You can't lay this item on the floor.
- :msg[game:ingameerror-iiex-beddingfloor-takes-open] There's only ore on the floor so far. Lay lime on it, or take the ore off to lay something else.
- :msg[game:ingameerror-iiex-beddingfloor-takes-burden] Lumps and scrap need a bed of their own.
- :msg[game:ingameerror-iiex-beddingfloor-takes-lumps] Ore for burden needs a bed of its own.

Only dig with a shovel. Any other tool breaks the floor, and the bed on it spills out.
:::
