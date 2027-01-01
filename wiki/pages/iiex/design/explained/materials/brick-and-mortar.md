---
public: true
mods: [iiex]
stage: "Fuel, brick and chimneys"
order: 330
---

# Brick, lime and mortar

Every furnace in this mod is a brick wall around a fire, and so was every real one. You carry two kinds of brick for it, and the dearer kind goes only on the inside. This page is about why a furnace needs two kinds, what holds the bricks together, and how much of that the game keeps. How a part is put up brick by brick is told in [Building in Stages](/current/iiex/guide/building/).

![A charcoal blast furnace cut open (Overman p. 153, Fig. 52), with labels added from his account of building one. The thin light wall round the hollow is the lining, and nearly everything else is rough stone.](images/explained-brick-and-mortar-furnace.jpg)

## It isn't the heat that ruins a furnace

Clay and sand hardly melt in any fire a furnace can make, so it would seem easy to make a brick that lasts. Overman, who built furnaces, opens his chapter on bricks by saying that heat is the wrong thing to blame: "It is not heat which destroys our furnace hearth or lining" (Overman p. 452). What destroys it is the stuff that is being melted. Ash, lime and the rust of iron all join with the clay of a brick, and what they make together melts much sooner than the clay did. So the brick is slowly dissolved by the slag that runs down it.

That is why a furnace wants a special brick, and why the brick is made of fire clay, which is clay with as little as possible in it that would melt. The good kind was as hard as stone and was found with the coal. It was ground under heavy iron wheels, and to test it you needed only a smith. He kept a small piece in the hottest part of his forge for an hour or two, and if it stayed white and didn't turn glassy, it was good (Overman p. 455).

The base game has this brick already. Its refractory brick is made of fire clay too, with crushed quartz and bauxite in it, and we took it as the nearest thing to the fire brick of the books. It comes in three tiers, and tier 1 is enough for every furnace you can build in the mod today. We chose tier 1 because it is the easiest to get. A better tier fits as well, but you never have to look for one.

## Good brick only where the fire is

Fire brick cost more than common brick, so nobody built a whole furnace of it. A handbook for boiler rooms gives the rule in one line: fire brick in every part "exposed to the hot gases", and common brick for the walls, the foundations and the backing (Hawkins p. 236). Even in the fireplace of a boiler the good brick was only about 23 cm thick, and further along, where the gases had cooled a little, half of that (Hawkins pp. 236-237).

Overman's furnace in the first picture is built in the same way. The lining is a thin shell, and the great mass of stone around it only has to stand there. When fire brick was too dear or couldn't be had, he used a white, fine-grained sandstone for the shell (Overman p. 156).

::shape{file="furnace/cupolahearth.json" views="iso" selective="Stage1/SideN0,Stage1/SideN02,Stage1/SideW0,Stage1/SideW02,Stage1/SideS0,Stage1/SideS02,Stage1/Floor,Stage2/SideW12,Stage3/*,Stage4/*,Stage5/*,Stage6/TuyereBrickW,Stage6/TuyereWRiveted/*,Stage7/*,RoundY0/CornerNW0,RoundY0/CornerSW0,RoundY1/CornerNW1,RoundY1/CornerSW1,RoundY2/CornerNW2,RoundY2/CornerSW2,PlateRound/PlateW,LinedCourse1/SideN1,LinedCourse1/SideW1,LinedCourse1/NWCube1,LinedCourse1/SWCube1,LinedCourse2/SideN2,LinedCourse2/SideS2,LinedCourse2/NWCube2,LinedCourse2/SWCube2,LinedIronTap/*,LinedTuyeres/Tw*" title="The hearth of the cupola in the game, cut open. The dark brick is common brick, and the light brick around the hollow is the lining."}

Our furnaces follow this rule, and you meet it as the lining. You build the walls of a [cupola](../machines/cupola.md) or of the hearth of a [blast furnace](../machines/blast-furnace.md) in common brick of any color. Then you take a trowel and cover the inside with refractory brick. One click does a whole layer. The furnace doesn't run until the inside is covered.

It saves you a lot of the good brick. The tower of the blast furnace can be built with 56 blocks of refractory brick round the hollow, which take 224 bricks. If you build those in common brick and line them, 96 refractory bricks are enough.

## Bricks that are cut to fit

A furnace is round inside, and a brick is square. If you lay square bricks in a circle, the joints open like a fan, and the gap has to be filled with mortar. It was better to change the brick, so fire bricks were made for a circle, a corner, the side of a door or an arch (Hawkins p. 237), and Overman's came from the mould with the right slant for the furnace (Overman p. 156).

![Fire bricks of different shapes (Hawkins p. 236, Fig. 106). The numbers are inches. The second from the left is the plain brick, about 23 cm long, and the others close a curve or a corner.](images/explained-brick-and-mortar-shapes.jpg)

We have no such bricks. The cupola in the picture above is square inside, so there is nothing to turn, and where a part has an arch or a door, its stages take the same plain brick as the rest.

## Two walls, two mortars

The common brick and the fire brick weren't only different bricks. They were also laid in different mortar.

Common brick is laid in lime mortar, which goes hard because the lime in it turns back to stone. A limekiln does the opposite and takes that stone apart with heat. So lime mortar on the hot side of a furnace would be burned back to what it was before, and lime is also one of the things that eat into the brick beside it (Overman p. 452).

Fire brick was therefore laid in fire clay, which Hawkins calls "quite unlike the ordinary mortar" (Hawkins p. 237). He wanted these joints "as thin as possible". Clay alone had a fault of its own, though: it cracks as it dries and leaves holes. Fine sand helped, because the mixture shrinks less, and the best mortar of all was fire clay with pounded slag from the furnace (Overman pp. 457-458). It was no harm if this melted a little sooner than the brick. The mortar was meant to be "a kind of solder between one stone and another" (Overman p. 457).

The rough stone outside had a third kind, which was weak on purpose. Overman wanted little mortar there and mostly coarse sand in it, and he left open channels through the stone, so that the steam from the wet wall could get out (Overman p. 156).

The game has only one mortar. The base game's mortar lays every brick there is, and we use it for the lining too. You still meet fire clay, but as a lining for the [canals](../machines/molten-canals.md) that carry melted iron.

## Stone, taken apart and put back

Lime mortar is an odd material when you follow it from the start. You heat limestone until a gas leaves it, and what remains is quicklime. Quicklime is greedy for water. If you pour water on it, it hisses, gets hot, bursts and falls to a fine powder that takes up about three and a half times the room (Gillmore p. 67). This is called slaking. Mixed with sand and laid in a wall, the slaked lime then takes the same gas back out of the air, bit by bit, and is limestone again (Gillmore p. 68).

![Three limekilns at the Twyford waterworks in England. The iron bands round the brick keep the kilns from cracking open as they heat and cool.](images/explained-brick-and-mortar-limekilns.jpg)

The sand isn't there to make the lime go further. A paste of lime shrinks so much when it hardens that it is useless as mortar without a large share of sand (Gillmore p. 70). Slaking was easy to spoil as well. Workmen poured in too much water, which made the lime weak, or too little and then some more, which chilled it and left it full of lumps (Gillmore p. 180).

The base game has this whole chain, and we left it as it is. You cook lime to quicklime, slake it in a barrel and mix it with sand in a barrel, and you can't spoil any of it.

## A wall that needs no waiting

The part that would surprise a real mason is how fast you're done. A mason soaked his common bricks before he laid them, because a dry brick drinks the water out of the mortar, and the mortar needs that water to set (Hawkins p. 241). Then came the waiting. A new boiler was to stand for two weeks before anybody lit a fire under it, if there was time for that. The first fire was kept very small for a whole day, and three days passed before it was allowed to make steam (Hawkins p. 28). A wall heated while its mortar was still green, or heated too suddenly, was easily damaged.

In the game a wall is ready the moment you've laid it. You don't soak anything, nothing has to dry, and a new furnace can be lit at full fire at once. The lining doesn't get eaten away either, although this is what Overman's chapter begins with. The [page on the blast furnace](../machines/blast-furnace.md) tells why we left that out.

What we did keep is the iron round the outside. Brick is strong when it is pressed and weak when it is pulled, and a hot wall pulls itself apart. You can see the bands on the limekilns above, and every layer of our blast furnace and cupola needs one before the furnace will run.

## One brick for three hundred

The number of bricks is nothing like the real one. We read a block as a cubic meter, and it would take about 600 real bricks to fill it. The base game asks for two common bricks a block, or four refractory ones, and we took over the same measure for the walls you lay yourself. So each common brick in your hand stands for about three hundred real ones.

| | Real | In the game |
|---|---|---|
| **Size of a brick** | about 23 x 11 x 6 cm (Hawkins p. 237) | an item, half a block of wall or a quarter |
| **Common brick in a cubic meter** | about 600 | 2 |
| **Refractory brick in a cubic meter** | about 600 | 4 |
| **Mortar on the hot side** | fire clay with sand or slag | the same mortar as everywhere |
| **Mortar elsewhere** | lime and sand | lime and sand |
| **Before the first fire** | two weeks (Hawkins p. 28) | nothing |
| **Life of the lining** | until the slag has eaten it | no limit |

## What comes after it

A brick kiln is planned for the next alpha. It will fire more bricks at a time than the base game's kilns do.

## Picture credits

- [Three lime kilns, Twyford Waterworks](https://commons.wikimedia.org/wiki/File:Three_lime_kilns,_Twyford_Waterworks,_from_the_north_(geograph_4996913).jpg): Christine Johnstone, CC BY-SA 2.0.
- Section of a charcoal furnace, Fig. 52: Overman, The Manufacture of Iron, p. 153, [Library page](/library/manufactureofiro00overrich/), labelled for this site from p. 156.
- Fire brick shapes, Fig. 106: Hawkins, Maxims and Instructions for the Boiler Room, p. 236, [Library page](/library/maximsinstructio00hawk/).
- The game's cupola hearth: the shape the mod ships.
