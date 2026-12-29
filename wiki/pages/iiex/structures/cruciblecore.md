---
title: Crucible furnace
order: 5
---

The furnace is planned for Alpha 2 and is being redesigned: two melting holes under covers, with no damper. This page is the furnace as the development build has it. The new one is on [cementation and crucible steel](/preview/iiex/design/explained/practices/crucible-and-cementation-steel/).

## What it does

The crucible furnace melts blister steel whole in sealed pots, so the steel comes out with no slag
streaks and no soft spots. It is a deep hole in the floor with fuel packed around four lidded pots,
and everything about running it comes down to one lever: the damper.

It reaches 1600 C, the highest temperature in the mod, on natural draught alone. There is no blower
and there never will be, so how tall the chimney is built is how hot the furnace gets.

::shape{file="furnaces/crucible-furnace/furnace-block-draftcruciblehearth-proposed.json" views="iso" title="The crucible hearth"}

## Building it

1. Place the core first, then sneak plus sprint plus right-click it for the build outline and the
   shopping list.
2. Dig and line the ash pit under the hearth. Ash falls through the grate into it.
3. Set the crucible hearth beside the core: four melting holes over a grate, each a stand for one
   pot.
4. Set the charge lid over the hearth. It is the furnace's only opening, and open it vents the
   chimney's pull.
5. Hang a coke-oven door as the damper, in the underfloor flue between the ash pit and the foot of
   the chimney. Right-click it to open or shut the draught. It is at the bottom of the stack here
   rather than at the top, because everything above it is the player's own chimney.
6. Lay the flue and the first course above it as the outline marks them.
7. Then raise the chimney by hand: a ring of brick around an open middle, course after course. A
   course is one air cell ringed by brick on all four sides.

The core reads the chimney every tick and reports what it is pulling, the metres of stack it counts
and the share of the air the fire needs that gives. The flue and its first course stand 3 m; the
furnace first clears its melting point at 8 courses laid on them, 11 m in all, and a ninth only
burns more fuel. A taller stack never pulls less, but the furnace stops getting hotter once it has
the air it needs.

## The charge

The feedstock is vanilla blister steel out of the stone coffin, and it goes into the pot cold. A
cold blister ingot on an anvil is crushed rather than forged: one ingot comes back as chunks and
bits. Heat the same ingot first and it forges into shear steel exactly as before.

A pot takes 110 units, which is a little more than one crushed ingot, and pours 100 units of
crucible steel. The difference is the melt loss. The pot itself is fire clay, clayformed and fired
in a pit kiln; ordinary clay will not hold 1600 C. A pot gives three heats and then breaks after its
last pour.

Right-click a melting hole with a charged pot to seat it. Which cell is clicked picks which hole.

## The run

1. Seat the pots and charge the hearth with fuel through the charge door.
2. Shut the damper.
3. Light the fire. The shut damper is what makes it gentle, and a cold pot taken straight into full
   draught cracks. Each hole reports how far through its warming it is. The preheat is 2 game hours.
4. When every pot has come up, open the damper. That is the one deliberate act in a heat.
5. Full draught takes the fire past 1600 C and the pots melt, each on its own clock, about
   5 game hours apiece, advanced every half hour. A pot seated late finishes late, and a furnace
   running well above its melt line finishes sooner.
6. Pull a finished pot with an empty hand or with tongs.
7. Pour it into a canal start, a Shank Ladle or a Cast Iron Ingot Mold. One pot fills one mold
   exactly.

A heat of four pots is 2 game hours of preheat, 2.5 to cross into melting and 5 melting, and a full bed of
coke burns for about 5.5, so top the bed up through the heat. A game hour is 2 real minutes at the default day, and a
heat can be slept through.

## What goes wrong

**The pots were lost.** The damper was opened before they had come up. The charge falls through into
the ash pit and can be picked back out, but the pots are gone.

**The furnace lights and never clears 1600 C.** The chimney is too short. Read the share of the air
it needs off the core and keep laying until it reads 100%.

**A taller chimney made no difference.** The furnace already had the air it needs, so the extra
courses only burn more fuel.

**The heat crawls with the damper shut.** It is meant to. A shut damper keeps about a third of the
stack's pull, which is the preheat.

**A pot broke.** Three heats is what a pot gives. Keep making pots.

**The fire went out before the heat finished.** The bed burnt down, a full one of coke in about 5.5 game hours
at 8 courses of stack. Charge it before lighting, and top it up before the last course drops.
