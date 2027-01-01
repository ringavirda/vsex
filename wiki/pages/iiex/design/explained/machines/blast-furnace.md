---
public: true
mods: [iiex]
stage: "The blast furnace"
order: 410
covers: ["iiex:furnace-coldblasthearth-*", "iiex:furnace-coldblasttop-*", "iiex:ore-beddingfloor-*"]
---

# Cold-blast furnace

A bloomery gives you a lump of iron and then has to be emptied and filled again. A foundry can't live on that, because it needs liquid iron, and much more of it. The answer was a furnace that never stops: a tall hollow stack that is kept full from the top while iron and slag, the melted waste of the ore, are let out at the bottom. In the game it is the [blast furnace](/current/iiex/machines/coldblastfurnace/), the first machine that makes metal by the hundred units. This page is about why the real one had such an odd shape, and how much of it we kept.

![The blast furnace in the game, seven blocks across at the foot and fifteen high. The charging door is near the top, and the air comes in through the round port in the side.](images/coldblastfurnace.webp)

It is called cold-blast because the air is blown in just as it is. Heating the air first came later, and that is told in [hot blast](../practices/hot-blast.md).

## Why is it so tall?

The fire in a blast furnace is small. The fuel burns only at the bottom, right in front of the tuyeres, the nozzles that the air is blown through (Johnson Principles pp. 2-4). Everything above that is there to use what the fire gives off.

The gas from the fire is very hot, and it is full of carbon monoxide, which can pull the oxygen out of ore. On its way up it does both jobs at once: it heats the cold charge and turns the ore in it into iron. That takes time and distance. If the gas left the top still hot, the fuel that made it so would be wasted, so the furnace was built high enough for the charge to take the heat first.

![Overman's model charcoal furnace of 1851, cut open (Overman p. 152, Fig. 51, labelled here). The hollow in the middle is what matters. The rest of the stonework holds it up.](images/explained-blast-furnace-section.jpg)

In ours the gas also warms the charge on its way up, so cold burden that has just gone in at the door takes a while to reach the fire. This is why the first iron comes minutes after you light the furnace and not at once, and why a furnace that has stood without air needs time before it melts again.

## A hollow shaped like a bottle

If you could look into the stack, you would see a bottle: a narrow neck at the top, a wide belly, and a narrow foot. None of this is decoration. The charge swells as it heats, so it needs more room on the way down, and the gas needs more room on the way up (Johnson Principles p. 134). At the belly, called the boshes, the walls turn inward again at about 60 degrees (Overman p. 153), so that the shrinking, melting charge is led into the hearth.

The hearth, the part at the very bottom where the metal collects, had to be narrow. In one that was too wide, half-smelted ore came down as dust and set in lumps that wouldn't melt (Overman p. 190).

You lay this shape yourself. The hollow in our furnace, the bore, is three blocks wide in the lower courses and closes to one block at the ninth, so the neck and the belly are both there. We left the boshes without their slope, because the bore is laid from whole bricks.

::shape{file="furnace/coldblasthearth.json" views="iso" selective="Stage1/*,Stage2/*,Stage3/C2*,Stage3/IronArchHead/*,Stage3/SlagArchHead/*,Stage3/TuyereWCast/*,Stage3/TuyereECast/*,Stage4/NozzleWCast/*,Stage4/NozzleECast/*,Stage5/*,Stage6/*,Stage7/*,LinedFloor/*,LinedCourse1/*,LinedCourse2/*,LinedIronTap/*,LinedSlagTap/*,LinedTimpstone/*,LinedBackStone/*" title="The hearth of ours before the walls go up. The lighter brick is the lining round the bore. The two tuyeres come in from opposite sides, as in Overman's furnace, and the arch in the left wall is for the slag tap."}

## Iron below, slag above

Two liquids gather in the hearth, and they have to come out separately. Nature helps here, because slag is lighter than iron and floats on it (Overman p. 145). The old furnaces had a wall across the front of the hearth, the dam. When the slag had risen to its top, "a regular current of the cinder will flow off by itself" (Overman p. 189). Cinder was their word for slag. The iron stayed behind the dam until the founder opened a hole low down and let it out (Overman p. 190).

![The hearth of the same furnace, cut from the back on the left to the dam on the right (Overman p. 159, Fig. 57, labelled here). The stone hanging over the front, the timp, kept the blast from escaping that way.](images/explained-blast-furnace-hearth.jpg)

::shape{file="furnace/coldblasthearth.json" views="north,south" selective="Stage1/*,Stage2/*,Stage3/C2*,Stage5/*,Stage6/*,Stage7/*,LinedFloor/*,LinedCourse1/*,LinedCourse2/*,LinedIronTap/*,LinedSlagTap/*,LinedTimpstone/*,LinedBackStone/*" title="The two ends of ours. The first view is the iron side, where the spout sits low in its plate. The second is the slag side, where it sits higher."}

We gave the slag a tap of its own on the far side instead of a dam. The heights still do the sorting. The iron tap drains from the bottom, so if you leave it open too long, the slag follows the iron. The slag tap stands higher, and if you let too much iron collect, it pushes the clay out of that tap and runs off there.

## Walls that may move

The inside of the stack is white hot and the outside is cold, so the inside grows and the outside doesn't. A solid wall would crack. Overman's furnace therefore had two walls: a lining of fire-brick about 40 cm thick, and a rough outer wall, with a gap of some 20 cm between them that was filled with broken stone (Overman p. 157). The outer wall was held together by iron, twenty flat bars in five rows, tied at the corners from top to bottom (Overman p. 157).

![The same furnace from outside (Overman p. 155, Fig. 54). The stack leans inward as it rises, and the iron bars go round it at five heights.](images/explained-blast-furnace-front.jpg)

Ours has both ideas. The bricks round the bore have to be refractory, because only they stand the heat, while the rest of the wall can be common brick. And no course counts as finished until you have hammered a band round it. That is a rule we made for play, but it comes from those bars: brick alone doesn't hold a furnace. The middle courses lean inward when the furnace is complete, just as the stone ones did.

Our linings don't wear out and there is no gap to fill. That is a choice for play: tearing down a finished stack would only punish you for using it.

## Feeding it from the top

A furnace that is always full can only be filled from above. That is why so many of them stood against a hillside, with a bridge from the slope to the top (Overman p. 149).

![Joanna Furnace in Pennsylvania. The stack is square, it narrows as it rises, and the arch at its foot is where the men worked.](images/explained-blast-furnace-joanna.jpg)

Fuel and ore went in by turns, the fuel first (Overman p. 195). The amount of fuel stayed the same from round to round. If the furnace ran too hot or too cold, it was the ore that was changed (Overman p. 195). The ore wasn't put in as it came, either. It was spread on the yard in flat beds, one kind over another with the limestone on top, and dug from the side so that every barrow held some of each (Overman pp. 199-200).

::shape{file="furnace/coldblasttop.json" views="iso" title="The top of ours. The shutter hangs on a chain in the front, and the pegs on the board beside it count the boxes of the round. The chimney stands above the door."}

All of this is in the game. You lay the [bedding floor](/current/iiex/stations/beddingfloor/) in layers and dig the burden out with a shovel, and at the door each round starts with one box of fuel. On coke five boxes of burden follow it and on charcoal three, because coke carries more ore. The door only counts for you. You can put in more burden and get a colder furnace, or more fuel and get a hotter one, which is the same choice the founder had.

Overman's stack had a chimney with a door over its mouth, and the manager opened and shut it to keep the top at the right heat (Overman p. 158). Ours has the door too, and an open one costs heat.

## What the furnace asks of you

The air is the hard part. A furnace this size burns with a small gale, and no hand bellows can give it that, so a blowing machine has to stand beside it and never stop. The one you have at this point is the [tub blast machine](blowing-machines.md). On charcoal it is enough for full heat when the axle turns about eleven times a minute. On coke it isn't, because coke needs more air and the wooden tubs can't push hard enough, so the furnace runs slower and cooler.

If the air stops, the furnace isn't lost. It cools slowly, and if the blower comes back before the fire is out, it goes on by itself. If it does go out, iron left in the hearth sets there.

We left out the slow start. A new stack was dried for a week or more, heated for some days, and only came to its full make after three or four weeks (Overman pp. 165, 184-186). You can light yours as soon as the bed of fuel is in and the air is on.

How to build and run it is in the guide's chapter on [the blast furnace](/current/iiex/guide/blastfurnace/), and the real day's work is in [running a blast furnace](../practices/running-a-blast-furnace.md).

## The real furnace and ours in figures

Ours is drawn at about the true size of Overman's charcoal furnace, in whole blocks. The figures for coke come from larger furnaces, scaled to its volume, because the books don't describe a coke furnace this small.

| | Real furnaces | Ours |
|---|---|---|
| **Height of the stack** | 8.2 m at Malapane (Overman p. 145), 10.7 m on Overman's model (Overman p. 152) | 12 m |
| **Chimney on top** | 3 to 3.7 m (Overman pp. 157-158) | 3 m |
| **Width of the belly** | 2.9 m (Overman p. 152) | 3 m |
| **Width of the neck** | 1 to 1.2 m (Overman pp. 146, 152) | 1 m |
| **Tuyeres** | two, facing each other (Overman pp. 152, 160) | two, facing each other |
| **Air, on charcoal** | 470 to 940 L/s (Overman p. 401) | 472 L/s |
| **Air, on coke** | 610 to 910 L/s for this volume (Truran pp. 113-115) | 620 L/s |
| **Iron for one part of slag, on charcoal** | about 4.5 (Johnson Principles p. 48) | 4.5 |
| **Iron for one part of slag, on coke** | about 1.9 (Johnson Principles p. 48) | 1.8 |

The slag is where you notice the fuel most. A furnace on coke makes more than twice as much of it for the same iron, so its slag tap has to be opened much sooner.

## After the cold blast

The next step for this furnace is a stronger blower. A steam engine that blows air is planned for the next alpha, and it will give a coke furnace all the air it can burn. Pig iron itself is only the beginning, because it is too brittle to forge. What was done about that is in [the puddling furnace](reverberatory-furnace.md).

## Picture credits

- [Joanna Furnace](https://commons.wikimedia.org/wiki/File:Joanna_Furnace.JPG): Smallbones, CC0, cropped.
- Figs. 51, 54 and 57: Overman, The Manufacture of Iron, pp. 152, 155 and 159, [Library page](/library/manufactureofiro00overrich/). Figs. 51 and 57 are labelled for this site, from Overman's text.
- The game's furnace: the shapes the mod ships.
