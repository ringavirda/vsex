---
public: true
mods: [iiex]
stage: "Fuel, brick and chimneys"
order: 310
covers: ["iiex:furnace-firebox-*"]
---

# Fuels

Fuel makes heat, but in a furnace that is only half of its work. Air has to get through it as well, so it must lie in firm lumps and keep that shape while it burns. And whatever else is in it can end up in the iron. This page is about how the people of the period dealt with that, first with charcoal, then with coal and coke, and why the furnaces in the game don't all burn the same things. Which fuel goes where, and how much of it, is in the guide under [coke and fuel](/current/iiex/mechanics/coke-and-fuel/).

## Getting the harm out of it

Wood and coal are not pure carbon. They hold water, hydrogen and oxygen too, and Overman says that this harms iron in any furnace, and most of all in the blast furnace (Overman p. 103). The cure was to char the fuel first. If you light a chip of wood and push the flame down into a narrow tube, the gas burns off at the mouth, and where no air gets in, a black coal is left (Overman p. 103). That coal is nearly all carbon.

Charring for an ironworks did the same thing with a whole stack of wood. It was covered with dust and leaves, lit from inside and left to char in its own heat, with only a few holes for the smoke (Overman pp. 105-106).

![A charcoal heap at work (Overman p. 106, Fig. 26). The smoke comes out of holes in the cover. Where the heap was too cold at the foot, the collier opened more holes there to draw the fire down.](images/explained-fuels-charcoal-heap.jpg)

You make charcoal in the pit of the base game, which works on the same idea: a covered fire that can't get enough air to burn the wood away. So we left it as it is.

## Clean but soft

Johnson calls charcoal "almost an ideal furnace fuel" (Johnson Principles p. 183). It has next to no sulphur, only about a tenth of the ash of coke, and that ash even helps to melt the waste in the ore. It is full of pores, so it burns fast.

What it lacks is strength. In a tall furnace the fuel at the bottom carries everything above it, and when it is crushed, the gaps close and the air can't get through. Charcoal was so soft that it "could only be used in the old-time forges and low furnaces with feeble blast" (Fulton p. 328). It also needed forests, and wood was hard to come by, so charcoal furnaces always stayed small (Johnson Principles p. 183).

Our [blast furnace](../machines/blast-furnace.md) has the size of such a charcoal furnace, so charcoal is at home in it. It doesn't get crushed in the game, but there is less in it: a piece of charcoal has a little more than a quarter of the carbon of a piece of coke. That is because it is so light. We count it at 19.2 kg and coke at 53.9 kg, and only about 69% of charcoal is carbon that stays to burn in the fire (Johnson Principles p. 183).

## Coal straight from the mine

Coal was cheap and there was plenty of it, so furnacemen tried to use it as it was. In a blast furnace this went badly with most coals. They have few pores and burn slowly, and when they get hot they give off tar. Even a little tar was enough to block the way for the gas, and the charge then hung in the furnace instead of sinking (Johnson Principles p. 185).

Anthracite seemed to be the way out. It is a very hard coal that has lost its gas and tar in the ground, under heat and pressure (Johnson Principles pp. 183-184). In 1851 Overman thought it "undoubtedly the most perfect of all fuels for the manufacture of iron" (Overman p. 99), and until about 1860 it was the main fuel of American blast furnaces (Johnson Principles p. 184). Then its faults told. The pressure that made it hard had closed its pores, so it burned slowly and a furnace made little iron with it. It also split in the heat, and the splinters filled the gaps that the air needed (Johnson Principles pp. 184-185).

In ours neither of them goes into a blast furnace or a cupola. For the tarry coals that is what happened. For anthracite it is stricter than the real thing, because it was the main fuel of a whole country's furnaces for a time.

## Strong and full of holes

Coke is to coal what charcoal is to wood. The coal is baked until its gas and tar have burnt off, and what stays behind is a hard grey sponge of carbon. Fulton asked two things of a furnace fuel above all: a hard body and a full structure of cells (Fulton p. 330). Charcoal has the cells and anthracite is hard, but coke has both. It could stand under a tall charge and still let the air through, and so it took over.

![Coal turning into coke in a beehive oven, a low brick dome (Fulton p. 159, Fig. 10). The lines show how the baking works its way down from the top, and it takes about 33 hours to reach the floor. A bed of coal 58 cm deep swells to 80 cm and shrinks to 53 cm when it is put out with water.](images/explained-fuels-coking-fig10.jpg)

The baking has its price, because part of the coal burns to heat the rest. A well-run beehive oven gave 66 parts of coke for a hundred parts of coal (Fulton p. 348). In the game you bake coke in the oven of the base game, which gives three pieces for four of bituminous coal, so it is a little kinder. Ovens of our own are planned for the next alpha, and the real ones are described on the page about [the beehive coke oven](../machines/coke-oven.md).

## A fire that never touches the iron

There was another way to use cheap coal. If the fuel burns in a room of its own and only the flame goes over the metal, its tar can't block anything and its ash stays behind. This is how the [puddling furnace](../machines/reverberatory-furnace.md) works. The coal lies on iron bars, and the air comes up between them.

![A coal fire on bars, here under a steam boiler (Hawkins p. 26, Fig. 1). The coal lies at an even depth from the door on the right to the low wall on the left, so that the heat is even too. The space under the bars is where the air comes in.](images/explained-fuels-fuel-bed.jpg)

The fire had to be tended with care. Where the bars lay bare, too much air came through and the fuel burned badly (Hawkins p. 27). Coke needed more draught than coal, about 12 to 13 parts of air to one of fuel against 9 to 10, and less of it could be burned on the same bars in an hour (Hawkins pp. 28-29).

In the game this room is the firebox of the [puddling furnace](/current/iiex/machines/puddlingfurnace/). You don't have to rake it, because the fuel you add always spreads evenly over the whole fire.

## Why do our furnaces count fuel in two ways?

A blast furnace uses up its fuel to make the iron: the carbon takes the oxygen out of the ore. So in the blast furnace, and in the cupola too, what counts is how much carbon a piece holds. Coke is the measure, and charcoal comes to 0.28 of it.

In a puddling furnace the iron only gets the flame. What counts there is how hot the fuel burns, and the Firebox takes anything that reaches 1000 C. That lets in coke, charcoal, anthracite and most coals, and also a fuel from another mod if it burns hot enough. Firewood and peat stay out.

Lignite, the soft brown coal, is the exception. It reaches 1100 C, but the puddling furnace still refuses it. We hold it to be too wet and too full of ash for the heat that puddling needs. Overman would not have agreed with us in every case, because he writes that some kinds of lignite are "a good fuel in the puddling furnace" (Overman p. 100).

How fast the fire burns is decided by the chimney and not by the fuel. It draws the same weight of any fuel through the fire in an hour, about 95 kg with the damper open. A piece of coal is much heavier than a piece of charcoal, and that is why a Firebox full of coal lasts about a day and one full of charcoal only about four hours.

## Real fuels and ours in figures

The real grates are given for one square metre of bars. Ours is for the whole fire of a puddling furnace, so the columns are to be compared from fuel to fuel and not straight across.

| | Real fuels | Ours |
|---|---|---|
| **Carbon in charcoal** | about 69% of its weight (Johnson Principles p. 183) | 0.28 of a piece of coke |
| **Coal burned in an hour** | 71 kg on a square metre (Hawkins p. 29) | about 95 kg, 1 piece |
| **Coke burned in an hour** | 46 kg on a square metre (Hawkins p. 29) | about 95 kg, 1.8 pieces |
| **Coke from a hundred parts of coal** | 66 (Fulton p. 348) | 75, in the base game's oven |
| **Time to bake it** | 48 or 72 hours (Fulton p. 158) | 12 hours, in the base game's oven |

On real bars coke burned a third slower than coal. Ours burns the same weight of both, so coke doesn't last longer in it as it did in a real fire.

We left out what fuel does to the metal. Sulphur doesn't get into your iron, whichever fuel you burn, and no fuel chokes a furnace.

## What comes after it

Coal seams are planned for the next alpha together with the coke ovens. What a furnace went through for each ton of iron is on the page about [ore and fuel per ton](../numbers/ore-and-fuel-per-ton.md).

## Picture credits

- Fig. 26: Overman, The Manufacture of Iron, p. 106, [Library page](/library/manufactureofiro00overrich/).
- Fig. 10: Fulton p. 159, [Library page](/library/coketreatiseonma00fultuoft/).
- Fig. 1: Hawkins, Maxims and Instructions for the Boiler Room, p. 26, [Library page](/library/maximsinstructio00hawk/).
