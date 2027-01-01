---
public: true
mods: [iiex]
stage: "The blast furnace"
order: 450
---

# Blast and furnace heat

A blast furnace needs two things to go right at once: enough air, and a fire hot enough to melt iron. This page has the figures for both. The figures for air come from the old books. The books don't say how many degrees a fire gains and loses, so those figures are ours, set around one real temperature. How it all works while you play is in the guide under [furnaces and heat](/current/iiex/mechanics/furnaces-and-heat/).

## The air behind a tonne of iron

The heaviest thing that went into a blast furnace was air. Truran, who wrote about the ironworks of Wales, worked out how much was blown for each ton of pig iron (Truran p. 78). Here it is in metric.

| Furnace | Air | Its weight |
|---|---|---|
| **Dowlais, Wales, on coal** | 20,400 m3 | 25 t |
| **Staffordshire, on coal** | 17,700 m3 | 22 t |
| **Wales, on anthracite** | 22,500 m3 | 27 t |
| **Scotland, on ore with coal in it** | 6,200 m3 | 8 t |

A charcoal furnace took less air than the ones on coal. From what Overman says about its blast and its make, we get about 16,500 m3 for a tonne (Overman pp. 165, 401), so Dowlais needed nearly a quarter more. Ours keeps that difference: with the same air, you make about a quarter more iron on charcoal than on coke. How many litres a second that is stands on the page about [the blast furnace](../machines/blast-furnace.md), and how it becomes units of iron is in [how we scale](../../foundations/how-we-scale.md).

## The push it takes

The charge stands in the way of the air, so the air has to be pushed through it. Coke needed more push than charcoal, and a wide hearth more than a narrow one, because the air had to reach the middle (Truran p. 116).

| | Real furnaces | Ours, at full air |
|---|---|---|
| **On charcoal** | 3.4 to 6.9 kPa (Overman pp. 411, 426) | 2.3 kPa |
| **On coke, in a hearth 0.9 m wide** | 10 to 14 kPa (Truran p. 116) | 10.3 kPa |

Our figure for charcoal looks too low, but it belongs to the smallest amount of air that Overman gives. In the game the pressure rises with the square of the air, so twice the air takes four times the push. We set it so that the middle of Overman's range for air meets the middle of his range for pressure, at about 5 kPa.

## How hot is hot enough?

A furnace can hold a lot of heat and still not melt anything, because the slag only runs above a certain temperature. In Johnson's furnaces that was about 1510 C (Johnson Principles p. 32), and for one good slag he gives 1482 C (Johnson Principles p. 50). That is also where iron melts in the game, so it is the line your furnace has to reach.

![Johnson's diagram of the heat that each pound of coke has to give (Johnson Principles p. 94, Fig. 6). The further right, the more iron is asked of the coke. The line going up is the heat needed in the shaft, and the one going down is the heat needed in the hearth.](images/explained-blast-and-heat-fig6.jpg)

Johnson counted the shaft and the hearth apart. We gave the whole fire one temperature, which is what it gains less what it loses. Here is that sum for a full furnace on a day of 20 C, with all the air it can use and five boxes of burden to one of coke.

| | Heat |
|---|---|
| **A lit fire by itself** | 950 C |
| **What the coke adds** | 1085 C |
| **Lost through the walls** | 120 C |
| **Lost to the cold charge** | 310 C |
| **The fire settles at** | 1605 C |

## What one more box does

What you change is the fuel. This is where the same furnace settles with more or less burden for each box of it, as long as the limestone in the burden is right.

| Boxes of burden to one of fuel | On coke | On charcoal |
|---|---|---|
| **3** | 1645 C | 1643 C |
| **4** | 1645 C | 1513 C |
| **5** | 1605 C | 1434 C, too cold |
| **6** | 1528 C | 1380 C, too cold |
| **7** | 1472 C, too cold | 1342 C, too cold |

The door counts five boxes on coke and three on charcoal, and both leave a margin of more than 100 C. One box more still melts and saves fuel, but on coke only with full air. With less air more of the heat is lost through the walls. One [tub blast machine](../machines/blowing-machines.md) at ten turns a minute costs you about 15 C on charcoal and nearly 60 C on coke, so on coke the sixth box is then too much.

More fuel stops helping at 1645 C. That keeps you clear of another trouble: real furnaces could run so hot that the charge hung and the pressure shot up (Johnson Principles pp. 122-123). Ours holds the air back above 1749 C, and with cold air it never gets there.

## What comes after it

Heated air will be one more line in the sum. It is planned for the steel mod that follows this one, and what it did for real furnaces is on the page about [hot blast](../practices/hot-blast.md).

## Picture credits

- Fig. 6: Johnson, Principles, Operation and Products of the Blast Furnace, p. 94, cropped, [Library page](/library/principlesoperat00john/).
