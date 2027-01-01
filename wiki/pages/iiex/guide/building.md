---
handbook: 03-building
read: "bc27b832ee"
---

If you've built a water wheel in the base game, you know how this goes: you place the axle, and then add the beams, boards and nails to it click by click. The furnaces and machines of this mod go up in a similar way. You place the first part where you want the machine and then add to it one stage at a time. The difference is that for most stages you also need the right tool, and on a furnace you lay part of the walls yourself. If you've set up the drawing table and the vice bench, you've already done this, because you build them the same way.

:::need
- 1 iron ingot, a hammer and an anvil
- 1 stick
:::

:::have
- :pic{item="iiex:trowel-iron"} :item[iiex:trowel-iron]
:::

## Getting the tools ready

Which tool you need depends on the stage. For most brickwork it's a trowel, and for most other stages a wrench or a hammer. There's also one that needs a crowbar. You probably have a hammer already, so the trowel is the one to make first.

:::steps
1. **Smithing a trowel blade.** Start with the blade, which you can smith on the anvil from one iron ingot.

   ::pic{item=iiex:trowelblade}
2. **Giving it a handle.** Combine the blade and a stick in the hand grid, and your trowel is ready.

   ::grid{recipe=troweliron}
:::

## Placing the first part

:::steps
3. **Placing the part.** The machine grows from the part you place, so put it where you want the finished machine to stand.
:::

## Checking the space it needs

:::steps
4. **Showing the outline.** The finished machine is a lot bigger than its first part, so check that there's enough room before you build any further. To see how much it will take, hold sneak and sprint and right click the part. If it's one that stands alone, you'll see the space it will fill in amber. Do the same again to hide it.

   ::pic{name=building-08.webp alt="The footprint of a half-built engine lathe in amber"}

   :key[ctrl+shift+rightmouse]
5. **Checking a furnace.** A furnace also has walls that you lay yourself, and there the same click shows every block that's still missing, in the color of the block that goes there. If you've laid a wrong block, it shows in red, and an unfinished part shows in amber. The chat also lists what you still need, under "Structure incomplete! Still needed:". Once the furnace is complete, the outline disappears.

   ::pic{name=building-09.webp alt="The outline of a puddling furnace: the missing walls and flue, the unfinished hearth in amber, and a plank slab in the way in red"}
:::

## Building a stage

:::steps
6. **Reading the block info.** To find out what to bring, look at the part. The block info shows how many stages you've built and what you need for the next one. For example, a new office table shows:

   > Unfinished: 0 of 1 stages built
   >
   > Next stage needs:
   >
   > 4x Board (any wood)
   >
   > 1x Iron nails & strips

   ::pic{name=building-04.webp alt="A new office table, its block info open: 0 of 1 stages built, and the boards and nails it needs next"}
7. **Getting the materials ready.** Put everything the next stage needs in your hotbar. The game only looks there, starting with the slot you're holding, so it won't find anything that's in your bags.
8. **Taking the tool.** If the block info names a tool under Tool, hold it in your main hand.
9. **Building the stage.** Now right click the part once, and the stage is built. This uses up the materials and wears the tool a little. Go on in the same way with the next stage, until the block info lists nothing more.

   ::pic{name=building-07.webp alt="The office table with its top laid and its one stage built"}

   :key[rightmouse]
:::

## Choosing the material

You can often choose what to build a part from, but you only choose once, because the first brick, wood or metal you use sets the kind for the whole part. If you start a hearth in one kind of refractory brick, or one color of common brick, you'll need that same kind for every later stage. So before you start, make sure you have enough of it.

You can't mix kinds within a stage either. If you carry more than one, the game checks the slot you're holding, then your hotbar from left to right, and uses the first kind you have enough of. For example, if a stage needs six planks and you carry four pine and then ten oak, it uses the oak. If you care which one goes in, hold it in your hand.

If you don't have enough of any one kind, but would have enough with all of them together, the game says you can't mix two materials and takes nothing. If you're simply short, it tells you what's missing.

## Turning a machine in your hand

Some machines and large parts can face more than one way, so it's best to turn them before you place them. While you hold one, you see it in the world as it will stand, and the mouse works differently:

- **Right click** turns it a quarter turn instead of placing it.
- **Sprint and right click** mirrors it, if it has a mirrored version. You can tell by the held item's help, which then shows Mirror. You can mirror the breast wheel, the tub blast machine, the engine lathe, the shaping machine, the nail machine, the shearing machine and the puddling furnace's hearth, firebox and roof, and also the Bagge Blowing Machine if you play with that mod. On the puddling furnace this swaps the ends, so you can have the firebox to the left of the doors or to the right.
- **Sneak and right click** places it as shown.

The game remembers how you turned it until you put the item away. Until then you also can't open a chest or use a handle, because the click turns the machine instead, so switch to another slot when you need to.

The ladle support is the exception. You don't have to turn it, because it turns to face the ladle by itself, and you place it with a plain right click on a side of the ladle.

::pic{name=building-10.webp alt="The engine lathe in the hand, shown on the ground as it will stand"}

::pic{name=building-11.webp alt="The same lathe turned a quarter round"}

::pic{name=building-12.webp alt="The other hand of the lathe, its gears at the right end"}

## Taking it apart

If you've built something in the wrong place, you can break the part and get back the materials from every stage you built. Some of the materials get lost, though: you get :value[RccBrokenDropsRatio]{as=percent} of the brick, mortar, clay, sand, lime, iron nails and strips and rivets, and all of everything else.

::pic{name=building-13.webp alt="The parts of an engine lathe on the ground where it stood"}

:::wrong{title="When the game refuses"}
- :msg[game:ingameerror-missingstack]{0=1 1=Book} You don't have enough of what the stage needs in your hotbar. The message tells you the item and how many.
- :msg[exlib:ingameerror-construction-missingtool]{0=Trowel} You're holding the wrong tool, or none. Take the one the message names.
- :msg[exlib:ingameerror-construction-missingoffhand]{0=Hammer} You need a tool in your off hand for this stage. The message names it.
- :msg[exlib:ingameerror-construction-onematerial]{0=Pine 1=Oak} You don't have enough of any one kind, only of the kinds together, so get more of one of them.
- :msg[game:placefailure-entityintersecting] You're standing where the stage would go, or an animal is. Clear the space first.
:::

You don't lose anything when the game refuses a stage, so just fix the problem and click again.

:::good
- Some parts have an optional last stage, such as the candles on the drawing table and the order ledger. The block info never lists it, so you haven't missed anything if you leave it out.
- If you want to gather everything before you start, open the block's handbook page. It lists the stages under Built in place, with the materials and tool for each one and a Total.
- In creative mode, you can sprint and right click to build the next stage with no tool and no materials. If you break a part in creative mode, you get nothing back, but if you break it in survival, you get the materials of all its stages as usual.
:::
