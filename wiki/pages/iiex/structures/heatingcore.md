---
title: Heating furnace
order: 6
---

No release is planned to bring the heating furnace. The [[Hollow Fire]] heats every piece the works rolls. This page is the furnace as the development build has it.

## What it does

The heating furnace is the reheat for the forming shop. Stock cools while it is worked, a cold piece
will not bite in the rolls, and a vanilla forge tops out at an ingot and cannot hold a slab at all.
Anything lying on this hearth climbs back toward rolling heat while the player works at the
machines. See [[Rolling and the forming shop]].

It is a reverberatory furnace like the [[Puddling furnace]]: the fire burns in a firebox at one
end and the flame is drawn across a bridge and over the work.

::shape{file="furnace/heatinghearth.json" views="iso" title="The heating furnace hearth"}

## Building it

1. Place the core first, then sneak plus sprint plus right-click it for the build outline and the
   shopping list.
2. Lay the ash pit and the firebox at the far end from the core, and set the fire door in front of
   it. This firebox is two cells, so it holds twice what the puddling furnace's does, though it is
   charged with one click.
3. Set the heating hearth in the middle: three rows of stock lying in the flame.
4. Set the Heating Furnace Door in front of the hearth.
5. Lay the flue in the core's own column at the near end.
6. Keep laying until the outline reports complete.

The core's side variant fixes the facing and the furnace turns with it. The stack is fixed at the
height the layout declares.

## The run

1. Charge the firebox with fuel through the fire door and light it.
2. Right-click a hearth cell with a stock piece to lay it in that row. Right-click empty-handed to
   take it back.
3. Shut the Heating Furnace Door between visits. An open door spills the stack's pull into the room.
4. Work at the mill and the shear while the hearth soaks. A thin piece comes back faster than a
   thick one, because it is the surface that takes the heat. The soak runs on the calendar, so sleeping passes it.

A loaded centre row blocks both flanks, going in and coming out, so a full hearth unloads
centre-first. Whole stacks are never taken: each piece carries its own heat, so pieces go in one at
a time.

The hearth soaks at roughly a forge's rate per piece and carries no multiplier of its own. What it
is for is that it holds three pieces at once and takes shapes a forge refuses.

Long stock that is not being heated keeps in a Storage Rack, which fills by the length of what is
leaned in it rather than by the piece.

## What goes wrong

**The hearth refuses the piece.** Only the three cast stock pieces have hearth art and are
admitted today. The bloom, the piles and the rolled bars are refused here and by a vanilla forge
alike; the [[Hollow fire forge]] heats them. A piece can still be sheared, because shearing needs
no heat.

**A flank row refuses the piece.** The centre row is loaded.

**The firebox will not light.** The bed is empty, or the furnace is not built. A firebox lights at any fill, but only from a torch or a firestarter held on it (sneak and right-click), and only when some bed holds fuel.

**The furnace runs cool.** The Heating Furnace Door is open. Shut it between visits.

**It will not melt anything.** It is not meant to. The flame is carried over a bridge to the work,
which costs it heat, and the stack is fixed at the two courses the layout declares and cannot be
raised, so there is no way to drive it up to iron's melting point. The [[Crucible furnace]] is the
one furnace here whose chimney the player builds.
