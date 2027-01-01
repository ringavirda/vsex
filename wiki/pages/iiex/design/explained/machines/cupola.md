---
public: true
mods: [iiex]
stage: "The foundry"
order: 510
covers: ["iiex:furnace-cupolahearth-*", "iiex:furnace-cupolatop-*", "iiex:cupolahat"]
---

# Cupola furnace

A foundry has a pile of pig iron, a heap of old castings and a mould that is ready now. It needs that iron liquid, a few hundred kilograms of it, today and maybe not tomorrow. The furnace for this is the cupola, a small brick shaft that melts iron again. In the game it is the [cupola](/current/iiex/machines/cupola/), and nearly every machine part you cast comes out of it. This page is about how such a simple furnace works, and why ours is charged and tapped the way it is.

![The cupola in the game, three blocks across and ten high. The charging door is in the upper half, and the round port low on the left takes the air.](images/cupola.webp)

## Why not pour from the blast furnace?

A blast furnace can't be stopped for the night. It is kept going for months and even years (Kirk p. 136). A cupola "can readily be put in and out of blast" (Kirk p. 1), and it melts a little or a lot at nearly the same cost for each ton. So the blast furnace casts its iron into pigs, and the foundry melts them when there is something to pour.

![A small cupola being tapped, in modern times. The iron runs down a short spout into a ladle.](images/explained-cupola-tapping.jpg)

It is also cheap to run. Kirk, who wrote a whole book on cupolas in the 1890s, reckoned about 10 kg of coke for 100 kg of iron. A reverberatory furnace, where the fire is kept away from the iron, took five times that and more (Kirk p. 1). The cupola saves so much because the iron lies right on the fuel, and the hot gas has to climb through the whole pile to get out. The higher the shaft, the more of that heat stays in the iron (Kirk p. 13). There is a price for lying so close: poor coke spoils the iron, because what is in the fuel gets into the metal (Kirk p. 143).

The game has the same split. The blast furnace gives you pig iron, and pig iron isn't good enough for shafts, gears and rollers. Those have to be cast iron, and only the cupola makes it. It takes pigs, scrap and old cast iron parts, so a spoiled casting isn't lost. And you can light it for one part and let it go out afterwards.

## Fuel and iron in layers

You could throw everything in together. But founders found out that a cupola melted half as much again when fuel and iron went in by turns, a layer of each (Kirk p. 80).

![Ireland's cupola of the 1850s, cut open (Kirk Fig. 26, p. 160, labelled here). Fuel alone lies at the bottom, and above it the layers go up to the charging door. Its single tuyere in the middle of the floor "never came into general use" (Kirk p. 161).](images/explained-cupola-ireland-labelled.jpg)

The reason is that iron melts only in one thin zone, 15 to 20 cm deep, a little above the tuyeres (Kirk p. 77). The tuyeres are the nozzles that the air is blown through. Under that zone there has to be fuel and nothing else, the bed. The iron sits on the bed and melts, and the bed burns down under it. Then the next layer of fuel arrives and lifts the bed back to where it was (Kirk p. 81). With too much iron in a layer the bed sinks too low, the iron comes out dull, and in the end it stops melting (Kirk p. 128).

This is what the board beside our charging door keeps track of. It calls for fuel first, until the bed is laid, and then for metal, one box at a time. It calls for fuel again only when the bed has burned low. If it calls for nothing, there is already as much metal on the bed as the fuel can melt, and it is time to wait.

## A lined shaft with air from two sides

![A cupola from Kirk's book, cut open (Kirk Fig. 1, p. 23). The opening at the top is the charging door. The air comes in through the openings low in the wall, left and right.](images/explained-cupola-section-kirk.jpg)

Inside, a cupola is a plain tube of fire-brick. Kirk's were cased in riveted boiler plate (Kirk p. 2), but he also shows English ones "built of common brick, banded with wrought-iron bands and lined with firebrick" (Kirk p. 155). Ours is that kind. It stands on common brick of any color, only the bore is lined with refractory brick, and every course has its hoop or band.

At least two tuyeres were used, one opposite the other. With only one, the blast drove the heat against the far wall and burned the lining away there. From two sides the air meets in the middle (Kirk p. 54).

::shape{file="furnace/cupolahearth.json" views="iso" selective="Stage1/SideN0,Stage1/SideN02,Stage1/SideW0,Stage1/SideW02,Stage1/SideS0,Stage1/SideS02,Stage1/Floor,Stage2/SideW12,Stage3/*,Stage4/*,Stage5/*,Stage6/TuyereBrickW,Stage6/TuyereWRiveted/*,Stage7/*,RoundY0/CornerNW0,RoundY0/CornerSW0,RoundY1/CornerNW1,RoundY1/CornerSW1,RoundY2/CornerNW2,RoundY2/CornerSW2,PlateRound/PlateW,LinedCourse1/SideN1,LinedCourse1/SideW1,LinedCourse1/NWCube1,LinedCourse1/SWCube1,LinedCourse2/SideN2,LinedCourse2/SideS2,LinedCourse2/NWCube2,LinedCourse2/SWCube2,LinedIronTap/*,LinedTuyeres/Tw*" title="The hearth of ours, cut open. The lighter brick is the lining round the bore. The grey floor is sand, and the iron tap with its spout is on the left. One tuyere is at the back, and the other was in the wall that is cut away."}

So our hearth has two air ports facing each other, and the pipe from the blower goes to both. The floor of the hearth is sand, as it was in the real one, and it falls toward the tap so that the iron runs out by itself.

## The weight of a charge

The layers only work if each has the right weight. Kirk had no patience with men who guessed. Counting shovels or baskets of fuel was "the greatest fallacy of all" (Kirk p. 212). He wanted a scale on the scaffold, right beside the charging door.

::shape{file="furnace/cupolatop.json" views="iso" selective="Stage1/*,LinedY5/*,Stage2/*,Stage7/*,RoundY5/*,RoundY6/*,Y5Hoops/*,Y6Hoops/*,TaperY7/*,TaperHoopsY7/*,TaperY8/*,TaperHoopsY8/*,TaperFoot/*,RoundHead/*" title="The top of ours with its hoops on. The charging door is low on the left. The board above it is the one that calls the boxes."}

Our charging box stands in for the scale. It is full at 750 units of metal, whether that is ten pigs or a heap of scrap, or at twelve pieces of fuel, and the door takes only full ones. Here we went against the book. Kirk wouldn't have fuel tipped from a box at all, because it falls in one place; the iron was to be thrown in by hand and the fuel with a shovel (Kirk p. 84). In ours a box spreads itself evenly. If you'd rather do it his way, you can put everything in by hand, a piece at a time.

## One hole for iron and slag

A blast furnace has a second tap for its slag, the melted waste. Many cupolas had none. They were charged with metal that was already clean, so there was little slag, and it ran out at the tap-hole with the iron (Kirk p. 53).

We gave ours a single tap for the same reason. The slag floats, so the iron comes out first and the slag follows after the last of it. That is the moment to close the tap, unless you have put a ladle there for the slag.

Kirk also said not to store iron in a cupola, because it "can be kept hotter in a ladle" (Kirk p. 20). Ours does let you store it. With the tap closed the iron rises in the hearth until there is enough for your flask. If it rises as far as the tuyeres, though, the cupola goes out.

## What happens at the end of the day

A real cupola was emptied in a way you wouldn't forget. Its bottom was a pair of iron doors held up by a prop. When the last iron was out, the prop was knocked away, the doors fell, and "a sheet of flame and dust instantly shoots out ten feet or more" (Kirk p. 99).

Ours has no doors in the bottom. You stop charging, drain the hearth and stop the blower, and the fire dies by itself. Iron that is still in the hearth sets there.

A cupola could also be kept for the next day. Kirk knew of one whose blower broke down in the afternoon. The tuyeres were packed with sand, and the next morning it melted well again (Kirk p. 276). In the game a cupola that has lost its air is banked: it cools slowly for many hours, and if the blower comes back before it is cold, it goes on melting.

We left out the wear. The lining of a real cupola was often torn out and replaced every few months (Kirk p. 12). In ours it stays good.

## What the cupola asks of you

It needs air, and more than you would think from its size. One [tub blast machine](blowing-machines.md) gives less than half of what the cupola can use. That is enough to melt, and with two it melts faster.

Fuel is the easy part. One box of coke can melt more than ninety boxes of metal, far more than any real cupola could do. We had to go that low, because all our furnaces burn less than the real ones, and melting a pig again shouldn't cost more coke than making it from ore.

If the cupola stands under a roof, its chimney can be raised by up to six courses, and a cap of sheet iron goes on top. Neither changes the melt.

A little metal is lost each time. From 100 units you get 96 back, and the rest goes with the slag.

How to build and run it is in the guide's chapter on [the cupola](/current/iiex/guide/cupola/), and what becomes of the iron is in [sand moulding](../practices/sand-moulding.md).

## The real cupola and ours in figures

| | Real cupolas | Ours |
|---|---|---|
| **Width of the bore** | 0.46 to 1.5 m (Kirk p. 14) | 1 m |
| **Height to the charging door** | 3.7 to 4.6 m for a bore of 1 m (Kirk p. 14) | 4 m |
| **Tuyeres** | at least two, opposite each other (Kirk p. 54) | two, opposite each other |
| **Air at full pace** | 1,040 L/s for a bore of 1 m (Kirk p. 309) | 1,040 L/s |
| **Tap-holes** | one is enough for all the iron (Kirk p. 17) | one, for iron and slag |
| **Coke for 100 kg of iron** | 9 to 11 kg (Kirk p. 1) | much less |

## More iron than one can melt

There is only one size of cupola in the game. When a casting was too large for one, founders lit several in a row and tapped them into one channel (Kirk p. 194), and the answer to more iron is the same in the game: build another. Stronger blowers driven by steam are planned for the next alpha, and they will let each of them melt faster.

## Picture credits

- [Cupola Furnace Iron](https://commons.wikimedia.org/wiki/File:Cupola_Furnace_Iron.JPG): Ab5602, public domain, cropped.
- Figs. 1 and 26: Kirk, The Cupola Furnace, pp. 23 and 160, [Library page](/library/cupolafurnace01kirk/). Fig. 26 is labelled for this site.
- The game's cupola: the shapes the mod ships.
