---
title: Calcining kiln
order: 7
---

The kiln is planned for Alpha 2 and is being redesigned: a kiln of hooped brick standing on cast columns. This page is the kiln as the development build has it. The new one is on [the calcining kiln](/preview/iiex/design/explained/machines/calcining-kiln/).

## What it does

The calcining kiln roasts iron ore. Ironstone burnt with a little fuel loses its water and its carbonic acid and comes out
red and porous, and the blast furnace wins 9.2 units of iron from each roasted ore unit against 8.5 from a raw one. The
kiln is optional: raw ore charges a furnace too. It also calcines flint, for the linings of furnaces.

It is a shaft of brick, 5 cells wide, 5 deep and 8 tall. Eight columns of charge stand round a central pillar, each five
cells tall, 1280 units in all, and a draw eye at the foot of the wall serves each column.

::shape{file="furnaces/calcining-kiln/furnace-multiblock-kiln-composed-proposed.json" views="iso" title="The calcining kiln"}

## Building it

1. Place the core first. It sits at floor level in the middle of the first layer, under the pillar, walled in.
2. Sneak plus sprint plus right-click it for the build outline and the shopping list.
3. Lay the footing and the walls in the brick the core is laid in, leaving the columns open. The lower four layers take
   banded brick and the upper two hooped brick.
4. Set a draw eye in each of the eight eye cells: three on the front, three on the back and one on each side. An eye
   hangs facing the player who places it.
5. Lay the cast cone on the floor under the pillar and the cast head on top of it, and stand a [[Top Hopper]] on the head.
6. Keep laying until the outline reports complete.

The walls take 91 bricks of the core's brick. Beside them you need the Calcining Kiln Core, the eight eyes, the cone with
its eight floor plates, the head with its four ring segments and four bolts, seven bands and two thin hoops.

## Charging

The mix is made first, on a [[Bedding Floor]]: iron ore, with kiln fuel laid over it, dug as kiln charge, one
for each ore with the fuel carried in it. About one part of fuel to twenty of ore by heat is right. Leaner, the ore comes
out raw; richer, it fuses into ore clinker, which is worse than raw ore. Ore or flint, whichever is laid first, sets the
bed and the other is refused.

The charge goes in at the [[Top Hopper]], which takes kiln charge and nothing else and holds 128 at a time.

## Lighting and the draught

The kiln never lights itself. Open an eye and hold a lit torch to it with sneak and right-click, or a firestarter with
right-click, for a second and a half. That column lights if the lowest of its charge is kiln charge, however full the
kiln is. Each column is lit at its own eye.

With the door open the column burns at full air. Door shut and register open, it burns at half. Both shut, it is banked: it
smoulders and cools, and goes out below 400 C. A column with no fuel left in the lowest two blocks goes out after a minute.
A relight starts from the heat the charge kept.

## Drawing

Dig the roasted ore out at an open eye with a shovel. A dig lifts the bottom band, two items, and the column sinks one
band. A band lifted before its fuel is spent comes out as kiln charge and can go back in at the top. The product is
roasted ironstone, laid on a bedding floor as ore. Flint calcines at 1000 C and comes out as calcined flint; below that it
comes out as flint again.

The eye reads its column: the door and the register, the fire out, banked or burning with its height and heat, the
bottom band and the roasted bands under the fire. The core reads how many columns burn and how full the kiln is.

## What goes wrong

**The torch does nothing at the eye.** The eye is shut, or the lowest charge of its column is not kiln charge, or the kiln
is not finished. Sneak plus sprint plus right-click the core to bring back the build outline.

**The ore comes out raw.** The mix was lean, or the band was drawn before its fuel was spent. Read the mix on the bedding
floor and dig slower.

**The ore comes out as clinker.** The mix was rich. Lay less fuel.

**The column went out.** It was banked, or it burnt through its fuel with nothing drawn. Light it again at its eye.
