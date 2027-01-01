---
public: true
mods: [iiex]
stage: "The machine shop"
order: 870
---

# Machine-tool sizes

A workshop ordered a machine tool by one number, the size of the work it could take. We chose the size of ours in the same way, from two American catalogues of the 1890s, Sellers and Niles, because we found no older ones with sizes in them. The other measures of each machine are in the tables of [the lathe](../machines/lathe.md), [the shaper and the planer](../machines/shaper-and-planer.md) and [the drilling and boring machines](../machines/drilling-and-boring.md). This page is about that number, and about speed and power, where we had to choose more ourselves. The planer and the boring machine aren't in the mod yet; they are planned for the next alpha.

## The number in the name

Each kind of machine was measured by what limits it. On a lathe the work has to turn above the bed, so its number is the widest piece that clears the bed. This is called the swing.

| Machine | What its number says | On sale | The one we followed |
|---|---|---|---|
| **Lathe** | the widest piece that turns over the bed | 0.30 to 1.83 m (Sellers 1895 p. 128) | 1.22 m |
| **Shaper** | the length of its stroke | 23 to 41 cm (Sellers 1895 pp. 175-177), 61 cm (Niles p. 113) | 61 cm |
| **Drilling machine** | the widest piece it can drill in the middle | 0.61 to 1.52 m (Niles pp. 179-181) | 0.91 m (Sellers 1895 p. 23) |
| **Planer** | the width and height that pass under its bridge | 0.51 to 3.05 m (Sellers 1895 p. 188) | 0.91 m |
| **Boring machine** | the width of the cylinder | 0.25 to 0.56 m (Sellers 1895 p. 75), up to 1.52 m (Niles p. 154) | 0.25 to 1.12 m |

Most of ours are from the middle of the list. You notice the number when a piece doesn't fit: the largest line gear is wider than the drilling machine can take, so you have to drill it by hand.

## A shaper longer than Rose advised

The shaper is the one we took from the top of the list. Its tool sits on the end of a bar, and the further that reaches out, the less firmly it is held. So Rose wanted no more than about 46 cm of stroke (Rose p. 397). The makers of the Niles machine went to 61 cm with a bar 1.6 m long that keeps "its full bearing at any length of stroke" (Niles p. 113).

![The Niles shaper that ours takes its stroke from (Niles, facing p. 113). The work is bolted to one of the two tables in front.](images/explained-machine-tool-sizes-shaper24.jpg)

Ours has one table, a cube of about 62 cm. The catalogue gives no size for the tables, so that is our own figure.

## How fast the iron went past the tool

If the iron runs past too quickly, the tool can't stand it, so shops had rules for how fast each cut could go.

| The cut | Speed |
|---|---|
| **Cast iron on a lathe** | 9 to 14 m a minute (Rose p. 294) |
| **A drill, at its edge** | 6 m a minute (Rose p. 278) |
| **A planer's table, cutting** | 5.5 m a minute (Sellers 1895 p. 187) |
| **The same table, going back** | 22 m a minute (Sellers 1895 p. 187) |

You don't set these speeds in the game, but they are in the power of your machines, because a faster cut takes off more iron and needs more power for it.

## How much power a machine needs

We worked the power out ourselves. The speed of the cut and its depth give the iron that comes off in a second, and what a kilogram of it takes is under [hand work rates](work-rates.md). The depth is the weak point, because we found no figure for it.

| Machine | Power of its cut | Where it comes from |
|---|---|---|
| **Lathe** | 0.82 kW | cast iron at the highest of the speeds above, with a cut 3 mm deep |
| **Shaper** | 0.57 kW | a planer's cut, less the time the tool goes back |
| **Drilling machine** | 0.36 kW | our own figure; a cut that Rose describes took about half as much (Rose p. 278) |

All three together come to 1.75 kW. That is a small part of what one [breast wheel](../machines/water-wheel.md) gives, so you can put the whole workshop on one line of shafts. The planer is planned at 0.78 kW and the boring machine at 1.62 kW.

## One speed instead of many

A real machine had a small shaft of its own between it and the main one, the countershaft. From there, stepped pulleys and gears gave the workman a choice of speeds, fifteen of them on a big lathe (Rose p. 143). Ours have one.

| Machine | Real countershaft, turns a minute | Ours, turns of your shaft a minute |
|---|---|---|
| **Lathe** | 90 or 180 (Sellers 1895 p. 113) | 48 |
| **Shaper** | 200 (Niles p. 113) | 48 |
| **Drilling machine** | 110 (Sellers 1895 p. 23) | 102 |

The last column is the speed at which ours reach the power above. We took the drill's from Rose's speed for a hole of 19 mm. The 48 turns are our own.

The [breast wheel's](../machines/water-wheel.md) shaft is slower than all of them, so gears that speed the line up are worth their iron. A machine on a shaft at half its proper speed still cuts, but it needs twice as long, and one on a faster shaft is done sooner. If the line can't turn it hard enough, it stops.

## Picture credits

- 24-Inch Shaping Machine: Niles p. 112, unnumbered plate, catalogue of 1891, [Library page](/library/cu31924063726289/).
