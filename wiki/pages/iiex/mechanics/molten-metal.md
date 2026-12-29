---
title: Molten metal and casting
covers: ["iiex:molten-canal-*", "iiex:molten-shankladle-*", "iiex:casting-*", "iiex:greensand", "iiex:pattern-*", "iiex:slag*", "iiex:powderedslag"]
order: 4
---

Iron from a furnace is never carried in a bucket. It runs out of the tap into a canal, through the canal from block to
block, and into a mold, a casting bed or a ladle at the end. Hot metal stays liquid for hours, so what stops a run is
nearly always a gap, a full block or metal that was left standing.

How to lay the canal is in [molten canals](/current/iiex/guide/moltencanals/), and how to cast is in
[sand casting](/current/iiex/guide/sandcasting/).

## How metal runs

| Holder | It holds |
|---|---|
| canal piece | 110 units |
| canal start | 220 units |
| canal tap | 55 units |
| shank ladle | 600 units |
| ladle on its standards | 28,400 units |

Each canal block hands metal to a neighbour that holds less, up to 100 units a second. On a level canal the pour runs
on to the end. When it stops, a skin of 10 units stays in every block.

There is no pump and no switch in a canal. At a branch the metal goes both ways, and when the end is full the run fills
up behind it as far as the canal start. To choose the way, close the other one with a canal plate: hold the plate and a
hammer in the off hand, aim at a canal piece near the joint, and sneak and right-click. A see-through plate shows the
joint first, red with the reason when it cannot go there. Tongs draw it out again. A plate goes in while metal runs and
nothing is lost, but it cannot go in or out once the metal round it has set.

A level canal carries metal along and never down. For that there is the slope runner, ten blocks long and one block
lower at its end. It empties by itself when the pour stops. A plate does not fit in it, so close the level piece in front
of it.

A second metal does not mix with the first. A canal that holds copper takes no iron until the copper is out.

## How long it stays liquid

Metal cools by its surface, so a deep bath keeps its heat and a thin one loses it. Iron tapped from a furnace at 1500 C
stays liquid for about this long:

| Where it stands | Hours of game time |
|---|---|
| in a canal | 5 |
| in a full shank ladle | 18 |
| in a full ladle on its standards | 60 |

A piece of charcoal or coke on a shank ladle, or two on the standing ladle, covers the metal and doubles that time. In sand
and on the ground metal cools faster.

Pig iron sets under about 860 C and cast iron under 900 C. While it is liquid you can push it on with a
puddler's paddle. Once it has set, hold right-click on it with a crowbar to break it out. A chisel with a hammer in the off
hand does it too, but only when the metal is hard, under about 350 C. You get the metal back as bits, one for each 5 units.
Less than 5 units left over gives nothing.

## Molds and burns

A small tool mold of fired clay takes no metal hotter than 1340 C, and no pig or cast iron at any heat. Vanilla crucible
metal never gets that hot; iron straight from a furnace does. Use an iron mold for it. The large clay molds for the anvil and the
helve hammer hold any metal.

A filled iron mold can be lifted, and two things can happen:

- It burns you while the metal in it is over 200 C. Heavy leather gloves stop that. Tongs do not.
- It spills if you put it away while the metal is liquid. Take it with an empty hand and keep it in hand until you set
  it down.

Vanilla clay molds stay where they are, as in vanilla, unless the server has turned the same handling on for them. See
[[Settings for server owners]].

## Spilled metal

Metal that misses its mold lies on the floor as a puddle. When it is hard, break it out like metal in a canal. How
much you get back depends on the floor:

| Floor | You get back |
|---|---|
| cast iron, sand | all of it |
| stone, brick | three quarters |
| soil, gravel, wood | one quarter |

A wooden floor also catches fire. Metal spilled over water or a deep drop is lost. When the floor under a canal tap or a ladle
can take no more, the stream stops and the rest stays where it was.

## Casting in sand

The pattern decides everything about a cast. Its tooltip names the flask, the metals it takes and how hot the metal has to be. A
cast comes back as bits of the metal when:

- the metal was colder than the pattern asks for,
- it was a metal the pattern does not take,
- a hollow part was poured without its core.

A pour that stops for more than 6 seconds leaves a cold shut, and the piece it was filling is scrap. A pour that runs
out gives the pieces it filled and bits for the rest.

## What goes wrong

**The furnace tap runs nothing.** There is no canal start, ladle or ladle support under its spout, or the canal is full back to the
start.

**The metal stops halfway.** There is a gap in the canal, a plate in a joint or a block of set metal. Look at each block for what
it holds.

**The chisel is refused.** The metal has set but is still hot. Use a crowbar, or wait.

**The wrong branch fills.** The canal does not choose. Put a plate in the joint of the branch that should stay empty.

**The clay mold broke.** The metal was over 1340 C. Pour it into an iron mold.

**The mold is empty.** It was put away while the metal was liquid, and the metal ran out on the floor.
