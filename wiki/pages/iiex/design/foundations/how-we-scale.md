---
public: true
mods: [iiex]
order: 3
---

# How we scale from the sources

The books this mod is built on are full of good numbers: how much iron a furnace made in a week, how much charcoal it burned, how much air it was blown. We couldn't simply copy them. The bloomery you start with is already far more generous than a real one, as [Vanilla against reality](vanilla-against-reality.md) shows, so a blast furnace with its true output would look poor beside it. This page is about how we got round that.

The figures from the books are turned into metric, and what a book doesn't state outright is worked out from what it does.

## Ratios instead of numbers

What survives the move into the game is the ratio. A book can tell us how many times more iron a blast furnace made than a simple bloomery fire. If the game keeps that ratio, the step from one to the other is as big as it was, whatever scale the game itself is on.

So we needed one fire that is both in the books and in the game. In the game it is the vanilla bloomery. In the books it is the bloomery fire that Overman described in America around 1850.

| | Vanilla bloomery | Overman's fire |
|---|---|---|
| **Iron made** | 600 units in 10 game hours, so 60 an hour | 16.6 kg an hour |
| **Fuel burned** | 6 pieces for those 600 units | 2.08 kg of charcoal for each kg of iron |

What made 16.6 kg an hour in a book makes 60 units an hour in the game, and a furnace that burned half as much charcoal as Overman's fire for the same iron burns half as much as your bloomery. The old books decide how the furnaces compare with each other, and the base game decides how big the numbers are.

## The blast furnace as an example

![The cold blast furnace in the game. With all the air it can use, it does the work of about six bloomeries.](images/coldblastfurnace.webp)

The charcoal furnace that Overman describes made 16 to 18 tonnes of iron a week (Overman, p. 165). That is about six times his bloomery fire, and so our furnace, given all the air it can use, makes about as much as six vanilla bloomeries.

| The furnace burns | Air it can use | Iron in a game hour | Bloomeries it replaces |
|---|---|---|---|
| **Charcoal** | 472 L/s | 371 units | 6.2 |
| **Coke** | 620 L/s | 395 units | 6.6 |

The iron follows the air, because the air is what burns the fuel. That is what makes the blower worth your attention. One tub blast machine turning ten times a minute gives 418 L/s, nine tenths of what the furnace can use on charcoal, while on coke the same machine leaves it a third short. The figures for coke rest on the Dowlais furnaces in Wales, which were blown 25 tons of air for each ton of iron (Truran, p. 78).

## Why does it burn so little fuel?

Overman's blast furnace needed only 0.6 of the charcoal that his bloomery fire did for the same iron (Overman, p. 151 and p. 248), so ours needs 0.6 of what your bloomery does.

| | In the books, for a kg of iron | Share of the bloomery's fuel | Pieces for 1,000 units of iron |
|---|---|---|---|
| **Bloomery** | 2.08 kg of charcoal | 1 | 10 |
| **Blast furnace on charcoal** | 1.25 kg | 0.60 | 6 |
| **Blast furnace on coke** | 2.27 kg (Truran, p. 120) | 0.39 | 3.9 |

Coke looks like a contradiction here: by weight the real furnace burned more of it, and in the game it burns fewer pieces. That's because you handle fuel by the piece and not by the kilogram. We take all pieces to be the same size, and coke is much the denser of the two, so one piece of coke weighs as much as 2.8 pieces of charcoal.

We also left the two fuels as uneven as they were. With the same air, charcoal makes more iron than coke, and we didn't bend a number to make them equal.

## What stays real

**Air** is real. The litres a second and the pressure in your blast pipe are the ones a real furnace had, so the pipes and blowers of the books fit it without any factor in between.

**Machines** have their real size, in blocks of a metre. The [water wheel](../explained/machines/water-wheel.md) shows best what follows from that: its power is simply the weight of the water in its buckets and the height they carry it down.

**Fuel in a firebox** is weighed, because the grate of the puddling furnace is taken from real grates, and those were measured by the coal they burned in an hour. There a piece of charcoal counts as 19 kg, a piece of coke as 54 and a piece of coal as 96. Those weights are nearly twice what the size of the piece would give, and that is a choice made for play.

**What the base game already does** stays as it was. We don't touch the bloomery, the ingot and what is smithed from it, or the charcoal pit, because everything else is measured against them.
