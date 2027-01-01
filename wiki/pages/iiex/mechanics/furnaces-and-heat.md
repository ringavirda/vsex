---
title: Furnaces and heat
covers: ["iiex:furnace-coldblasthearth-*", "iiex:furnace-coldblasttop-*", "iiex:furnace-cupolahearth-*", "iiex:furnace-twintubblower-*", "iiex:furnace-puddlingtop-*", "iiex:hearthmetal-*"]
order: 3
---

A furnace in this mod doesn't have a fixed temperature. The fuel and the air heat it up, and the walls and the cold charge take heat away. It settles where the two balance. Look at a furnace to see both sides. If it's too cold for its work, one of three things is wrong: there's too little fuel, too little air or too much cold charge.

This page explains how the heat works. For how to build and run each furnace, see its own page: [blast furnace](/current/iiex/machines/coldblastfurnace/), [[Cupola]] and [[Puddling furnace]].

## Two kinds of furnace

| Kind | Furnaces | Where the air comes from | Where the fuel lies |
|---|---|---|---|
| shaft furnace | blast furnace, cupola | a blower, through the tuyeres | in the shaft, in layers with the ore or the metal |
| flame furnace | puddling furnace | its own chimney | in a firebox beside the bath, so it never touches the iron |

A tuyere is the nozzle that lets the blown air into a shaft furnace.

## What each furnace has to reach

| Furnace | Heat it needs | For |
|---|---|---|
| blast furnace | 1482 C | melting iron out of the burden |
| cupola | 1200 C | melting pig iron, scrap and cast iron parts into cast iron |
| puddling furnace | 1400 C | melting and boiling the pigs |
| puddling furnace | 1380 C | gathering the balls |

If a shaft furnace runs hotter than it needs, it also works faster. Every 200 C over the melting heat makes it melt 75% faster, up to double the normal speed.

## Fuel

A shaft furnace gets hotter if you put more fuel among the burden. The door of the blast furnace tells you what to charge: one box of fuel, then five boxes of burden on coke or three on charcoal. If you follow that and give it enough air, the heat is right. If the furnace gets too cold, charge less burden in the next rounds. More fuel only helps up to a point.

## Air for a shaft furnace

A shaft furnace only reaches its full heat if it gets enough air:

| Furnace | Air for full heat |
|---|---|
| blast furnace on charcoal | 472 L/s |
| blast furnace on coke | 620 L/s |
| cupola | 1,038 L/s |

One [[Tub Blast Machine]] at 10 turns a minute gives 418 L/s. That's about nine tenths of what the blast furnace needs on charcoal, and two thirds of what it needs on coke. The furnace still works with less air, but it loses more heat. With full air it loses 120 C to its walls. With one blower it loses about 135 C on charcoal and about 180 C on coke.

On charcoal you can make up for that with a faster axle or a second blower. On coke you can't. Even at their highest pressure, tub blast machines only get about :value[TwinTubBlowerAirOnCoke] L/s into the furnace, and neither a faster axle nor a second blower gets more in.

That's because the charge in the furnace holds the air back. You see this as the pressure in the pipe. With 418 L/s, the pipe shows 1.8 kPa on charcoal and 4.7 kPa on coke. The blower can't raise it above 5.2 kPa, so on coke it's near its limit and hard to turn. If the blast furnace gets much hotter than it needs, over 1749 C, it holds the air back even more. For more about the pipe, see [[Pipe networks and pressure]].

## The charge and the weather

The charge is cold when it goes in, so it cools the fire. In the cupola, a full charge takes away 310 C and a half-full one half of that. So a full cupola runs colder than one that's nearly empty. In the blast furnace it makes hardly any difference, 310 C when it's full and 341 C when it's nearly empty, so you gain nothing by letting it run down. The blast furnace also loses up to 300 C if the burden has too much or too little lime. See [[Ore handling and burden]].

If the weather is colder than 20 C, the furnace loses one degree for every degree below that. An open shutter on the charging door costs 10 C.

## Without air

A blast furnace or cupola that's lit but gets no air is called banked. It doesn't melt anything, cools slowly and keeps its charge. If you bring the air back while the hearth is over 500 C, it goes on by itself. If the hearth is under 500 C and has had no air for a game hour, the fire is out. Then you have to light it again at an open tap, with the blower running.

If burden is too cold to melt when it reaches the bottom, it gets stuck, and the furnace shows Hung. Give the furnace more air, and more fuel in the next rounds. If the fire under it has died, dig the charge out from the top with a shovel. Burden with no lime, or with far too much, may stay stuck. Dig that out too, and add what it's missing on the bedding floor.

## The chimney of the puddling furnace

The puddling furnace doesn't need a blower. The hot gas in the chimney is lighter than the air outside, so it rises and pulls fresh air through the fire. Look at the furnace to see how strong the pull is, how high the chimney is and how much of the air that the fire needs it gets.

With a chimney of nine courses or more, the furnace settles at about 1470 C. With seven it settles at about 1450 C. Both are hot enough. Two things make the pull weaker:

| What you do | Pull that's left |
|---|---|
| shut the damper | 35% |
| open the main door | 60% |

If you leave the door open, the furnace settles at about 1200 C, which is too cold for any work.

The damper is the flap that shuts the chimney. Keep it open while the pigs melt and boil. Shut it when you start to gather the balls, so that the fire doesn't burn the iron away while you work. The furnace cools down while it's shut. Below 1380 C the iron is too stiff to gather. If that happens, open the damper until the furnace is hot again.

When the fuel is gone, a puddling furnace cools by 480 C in a game hour, and the liquid iron sets when it gets too cold. So add fuel before the last of it has burned. If the furnace is still over 600 C, new fuel catches fire by itself.

## The hearth and its taps

In a shaft furnace, the liquid iron collects at the bottom of the hearth and the slag floats on it. The iron tap is at the bottom and the tuyeres are higher up. A blast furnace has a slag tap between them. A cupola doesn't, so its slag comes out of the iron tap after the last of the iron. Look at the hearth to see how much is in it.

| Furnace | Iron it holds before you have to let it out | Parts of iron to one part of slag |
|---|---|---|
| blast furnace on coke | 15,360 units | 1.8 |
| blast furnace on charcoal | 15,360 units | 4.5 |
| cupola | 8,670 units | 30 |

On a blast furnace, let the slag out when the furnace tells you to. Let the iron out before it rises to the slag tap. If it gets that high, it pushes the clay plug out and runs from the slag tap. If the liquid rises to the tuyeres, it puts the furnace out.

Whatever is left in the hearth when the furnace goes cold sets there. You can break it out with a crowbar or a chisel.

## What goes wrong

**The furnace is lit, but it doesn't get hot enough.** Look at the heat it gains and the heat it loses. If it gains too little, it needs more fuel or air. On a puddling furnace, check the damper and the main door first.

**It's hot enough, but nothing comes out.** Either there's only fuel in front of the tuyeres, or the burden hasn't come down yet. The block info tells you which.

**The blower runs, but the furnace doesn't get enough air.** The air is getting out somewhere. Look for an open end in the pipe and for a missing block in the wall.
