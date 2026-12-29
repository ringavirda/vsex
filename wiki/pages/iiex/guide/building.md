---
handbook: 03-building
read: e94bda1201
---

In vanilla a block is crafted and placed, and that is the end of it. A furnace or a machine here is too big for that. You place its first part where it is to stand and build it up on the spot, a stage at a time, paying each stage with materials and often a tool. The drawing table and the vice bench go up this way too, so you have done it once already.

:::need
- 1 iron ingot, a hammer and an anvil
- 1 stick
:::

:::have
- :pic{item="iiex:trowel-iron"} :item[iiex:trowel-iron]
:::

## Get the tools

Most brickwork is laid with a trowel. Most of the rest wants a wrench or a hammer, and one stage a crowbar.

:::steps
1. **Smith a trowel blade.** It takes one iron ingot on the anvil.

   ::pic{item=iiex:trowelblade}
2. **Give it a handle.** Lay the blade and a stick in the hand grid.

   ::grid{recipe=troweliron}
:::

## Build a stage

:::steps
3. **Place the part.** Put it where it is to stand.
4. **Read the block info.** Look at the part. It counts the stages built and lists what the next one needs. A new office table, for one, shows:

   > Unfinished: 0 of 1 stages built
   >
   > Next stage needs:
   >
   > 4x Board (any wood)
   >
   > 1x Iron nails & strips

   ::pic{name=building-04.webp alt="A new office table, its block info open: 0 of 1 stages built, and the boards and nails it needs next"}
5. **Put the materials in your hotbar.** Only the hotbar is read, the held slot first. What is in your bag behind it does not count.
6. **Take the tool.** If the block info names one under Tool, hold it in your main hand.
7. **Right click the part once.** The materials leave your hotbar, the tool wears a little and the part grows by one stage. Repeat until the block info has nothing left to ask.

   ::pic{name=building-07.webp alt="The office table with its top laid, the one stage paid"}

   :key[rightmouse]
:::

## One material to a part

The first brick, wood or metal you pay with sets the kind for the whole part. A hearth begun in one kind of refractory brick, or in one colour of common brick, takes that same kind at every later stage. Have enough of one kind before you begin.

A stage is paid from one kind, the first that has enough on its own: the held slot is looked at first, then the hotbar from left to right. Four pine planks ahead of ten oak, on a stage of six, pay it in oak. The game refuses a stage as two materials only when no single kind is enough but the kinds you carry would be together, and takes nothing. Otherwise, when the hotbar is short, it names what is missing.

## Turning a machine in your hand

A machine or a large part that can face more than one way shows in the world how it will stand while you hold it, and a right click does not set it down. Right click turns it a quarter round. Some machines, such as the breast wheel, the tub blast machine, the engine lathe, the shaping machine, the nail machine, the shearing machine and the puddling furnace's hearth, firebox and roof, have two hands; sprint and right click changes from one to the other, and the held item's help shows Mirror when there is one. On the puddling furnace it swaps the ends: the firebox stands to the left of the doors or to the right. Sneak and right click places it as shown. What you chose stays until you put the item away. With one in your hand, a chest or a handle you click is not opened or worked: the machine turns instead. The ladle support is the exception: it looks to the ladle by itself, and a plain right click on a side of the ladle places it.

::pic{name=building-10.webp alt="The engine lathe in the hand, shown on the ground as it will stand"}

::pic{name=building-11.webp alt="The same lathe turned a quarter round"}

::pic{name=building-12.webp alt="The other hand of the lathe, its gears at the right end"}

## See where it will reach

:::steps
8. **Show the outline.** Hold sneak and sprint and right click the part. A part that stands alone shows its footprint in amber. The same click hides it.

   ::pic{name=building-08.webp alt="The footprint of a half-built engine lathe in amber"}

   :key[ctrl+shift+rightmouse]
9. **Check a furnace.** On a furnace the same click shows every block still missing, each in the colour of the block it wants, a wrong block in red and an unfinished part in amber. The chat lists what is still needed under "Structure incomplete! Still needed:". The outline goes when the furnace is complete.

   ::pic{name=building-09.webp alt="The outline of a puddling furnace: the missing walls and flue, the unfinished hearth in amber, and a plank slab in the way in red"}
:::

## Take it apart

Break the part and every stage you paid gives its materials back. Brick, mortar, clay, sand, lime, iron nails and strips and rivets come back at :value[RccBrokenDropsRatio]{as=percent}, everything else whole.

::pic{name=building-13.webp alt="The parts of an engine lathe on the ground where it stood"}

:::wrong{title="When the game refuses"}
- :msg[game:ingameerror-missingstack]{0=1 1=Book} Your hotbar is short of what the stage names. The count and the name are those of the stage.
- :msg[exlib:ingameerror-construction-missingtool]{0=Trowel} You hold the wrong tool, or none. The message names the right one.
- :msg[exlib:ingameerror-construction-missingoffhand]{0=Hammer} The stage wants a tool in your off hand. The message names it.
- :msg[exlib:ingameerror-construction-onematerial]{0=Pine 1=Oak} No single kind is enough, but the kinds you carry would be together. Add more of one kind.
- :msg[game:placefailure-entityintersecting] The stage would grow into the space where you or an animal stand. Step aside.
:::

Nothing is taken when a stage is refused. Put it right and click again.

:::good
- An optional last stage, such as the candles on the drawing table and the order ledger, is never asked for in the block info. Pay it only if you want it.
- The handbook page of every block lists its stages under Built in place, with the materials and tool of each and a Total.
- In creative mode, sprint and right click pays the next stage with no tool and no materials. A part broken by a player in creative mode gives nothing back; broken in survival, it gives back its stages like any other.
:::
