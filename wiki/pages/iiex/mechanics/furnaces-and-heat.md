---
title: Furnaces and heat
covers: ["iiex:furnace-coldblasthearth-*", "iiex:furnace-coldblasttop-*", "iiex:furnace-cupolahearth-*", "iiex:furnace-twintubblower-*", "iiex:furnace-puddlingtop-*", "iiex:hearthmetal-*"]
order: 3
---

A furnace here has no fixed temperature. It gains heat from its fuel and its air and loses some to its walls and its
charge, and it settles where the two balance. Look at a furnace to read both sides. When it is too cold for its work,
one of three things is wrong: too little fuel, too little air or too much cold charge.

This page explains the heat. How to build and run each furnace is on its own page: [blast furnace](/current/iiex/machines/coldblastfurnace/),
[[Cupola furnace]] and [[Puddling furnace]].

## Two kinds of furnace

| Kind | Furnaces | Where the air comes from | Where the fuel lies |
|---|---|---|---|
| shaft furnace | blast furnace, cupola | a blower, through the tuyeres | in the shaft, in layers with the ore or the metal |
| flame furnace | puddling furnace | its own chimney | in a firebox beside the bath, so it never touches the iron |

## What each furnace has to reach

| Furnace | Heat it needs | For |
|---|---|---|
| blast furnace | 1482 C | melting iron out of the burden |
| cupola | 1200 C | melting pig iron, scrap and cast iron parts into cast iron |
| puddling furnace | 1400 C | melting and boiling the pigs |
| puddling furnace | 1380 C | gathering the balls |

A shaft furnace that runs hotter than it needs also works faster. Every 200 C over the melting heat adds 75% to the
melting speed, up to double.

## Fuel

More fuel among the burden makes a shaft furnace hotter. The door of the blast furnace asks for one box of fuel and then
five boxes of burden on coke, or three on charcoal. Keep to that and the heat is right with a good blast. If the
furnace chills, lay the next rounds with less burden. Extra fuel helps only up to a point.

## Air for a shaft furnace

A shaft furnace gives its full heat only with the air it needs:

| Furnace | Air for full heat |
|---|---|
| blast furnace on charcoal | 472 L/s |
| blast furnace on coke | 620 L/s |
| cupola | 1,038 L/s |

One [[Tub Blast Machine]] at 10 turns a minute gives 418 L/s, about nine tenths of what the blast furnace needs on
charcoal and two thirds of what it needs on coke. The furnace still runs on less. It only
loses more heat: the blast furnace loses 120 C to its walls at full air, about 135 C with one blower on charcoal
and about 180 C with one on coke. On charcoal a faster axle or a second blower wins that back. On coke the furnace never
has its full heat from tub blast machines: at their highest pressure it takes about :value[TwinTubBlowerAirOnCoke] L/s,
and neither a faster axle nor a second blower gets more in.

The furnace holds the air back, and that is the pressure you read in the pipe. With 418 L/s it reads 1.8 kPa on
charcoal and 4.7 kPa on coke. The blower raises the pipe to 5.2 kPa at most, so on coke it is near its limit and heavy to
turn. If the blast furnace gets much hotter than it needs, past 1749 C, it holds back the air harder still. More about
the pipe is in [[Pipe networks and pressure]].

## The charge and the weather

The charge cools the fire. In the cupola a full shaft costs 310 C and a half-full one half of that, so a full cupola runs
colder than one that is nearly empty. The blast furnace pays about the same whatever stands in it, 310 C full and 341 C
nearly empty, so there is nothing to win by letting it run down. It also loses up to 300 C on burden off its lime: see
[[Ore handling and burden]].

In weather colder than 20 C the furnace loses one degree for each degree the air is below that. An open shutter on the
charging door costs 10 C.

## Without air

A blast furnace or cupola that gets no air is banked. It melts nothing, cools slowly and keeps its charge. Bring the
air back while the hearth is over 500 C and it goes on by itself. Under 500 C it is out once it has had no air for a
game hour, and you light it again at an open tap with the blower running.

Burden that comes down too cold to melt hangs in the shaft, and the furnace reads Hung. More air and more fuel in the
next rounds free it. If the fire has died under it, dig the charge out from the top with a shovel.
Burden with no lime, or far over its band, may not come free: dig it out too, and on the bedding floor lay what it lacks.

## The chimney of the puddling furnace

The puddling furnace needs no blower. Hot gas in the chimney is lighter than the air outside, and it draws fresh air
through the fire. Look at the furnace to read the pull, the height of the chimney and the share of the air the fire needs.

With a chimney of nine courses or more the furnace settles at about 1470 C, and with seven at about 1450 C. Both are
enough to puddle. Two things cut the pull:

| What you do | Pull left |
|---|---|
| shut the damper | 35% |
| open the main door | 60% |

With the door left open the furnace settles at about 1200 C, too cold for any work. The damper is a tool: keep
it open while the pigs melt and boil, and shut it when the iron comes to nature, so that the fire does not burn the
iron away while you gather the balls. The chamber then cools. Under 1380 C the iron is too stiff to gather, and you
open the damper until it is hot again.

A puddling furnace whose fuel is spent cools by 480 C in a game hour, and the bath sets as it goes under its
heat. Lay the next fuel before the last has burned down. Fuel laid in a chamber still over 600 C catches by itself.

## The hearth and its taps

In a shaft furnace the iron gathers at the bottom of the hearth and the slag floats on it. The iron tap sits at the
bottom and the tuyeres above. A blast furnace has a slag tap between them; a cupola has none, and its slag runs from
the iron tap after the last of the iron. Look at the hearth to see how much stands in it.

| Furnace | Iron held before it must be drawn | Iron to one part of slag |
|---|---|---|
| blast furnace on coke | 15,360 units | 1.8 |
| blast furnace on charcoal | 15,360 units | 4.5 |
| cupola | 8,670 units | 30 |

On a blast furnace, draw the slag when the slag tap asks for it, and draw the iron before it reaches that height:
iron that gets there forces the clay plug out and runs from the slag tap. If the pool rises to the tuyeres, it puts
the furnace out.

What is left in the hearth when the furnace goes cold sets there. A crowbar or a chisel breaks it out.

## What goes wrong

**The furnace is lit and does not get hot enough.** Read the heat in and the heat loss. A small gain means
too little fuel or air. On a puddling furnace look at the damper and the main door first.

**It is hot enough and makes nothing.** Only fuel lies in front of the tuyeres, or the burden has not come down yet. Its
block info says which.

**The blower runs and the furnace still starves.** The air gets out on the way. Look for an open end in the pipe and for
a wall block that is missing.
