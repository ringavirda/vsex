---
public: true
mods: [iiex]
stage: "Wrought iron"
order: 710
covers: ["iiex:furnace-puddlingfirebox-*", "iiex:furnace-heatingcore-*", "iiex:furnace-puddlinghearth-*", "iiex:furnace-heatinghearth-*", "iiex:furnace-firebox-*", "iiex:furnace-puddlingroof-*", "iiex:furnace-puddlingtop-*"]
---

# Reverberatory furnace

Pig iron runs out of the blast furnace by the ton, but a smith can't use it, because it breaks under the hammer. The carbon has to be burned out of it, without the fuel spoiling it. The furnace that could do this keeps its fire in one room and its iron in another, and it is called reverberatory, after the heat that its roof throws back. In the game it is the [puddling furnace](/current/iiex/machines/puddlingfurnace/). This page is about why it has a low roof, a tall chimney and no blower.

![The puddling furnace in the game. The firebox is at the near end on the left, the doors are in the middle of the long side, and the chimney stands at the far end with its damper on top.](images/puddlingfurnace.webp)

## Keeping the coal off the iron

In a bloomery or a blast furnace the fuel lies right against the metal. That is hot and simple, but whatever is in the fuel gets into the iron. Before puddling, pig iron was cleaned in such a fire, and Fairbairn found it "liable to be deteriorated by the admixture of sulphur and other impurities of the fuel" (Fairbairn Iron p. 105).

Bell founders had known another way for a long time. A book printed in Venice in 1540 describes a furnace that melts bronze with only the flame of a wood fire, under a low vault (Biringuccio, De la pirotechnia, Book VII, ch. 1, leaves 101-103). In 1766 two workmen at Coalbrookdale, Thomas and George Cranage, patented the use of such a furnace for pig iron, with raw coal as the fuel, but it was not carried on there. Henry Cort patented his puddling in 1784, and he "unquestionably did succeed" (Percy p. 636).

![A puddling furnace cut open (Overman Fig. 85, p. 264, labelled here). The dashed line is the way of the flame, from the grate on the left, over the bridge and the iron, and out to the chimney on the right.](images/explained-reverberatory-furnace-section.jpg)

What keeps the two apart is only a low wall of brick, the fire bridge. It was a bit more than a third of a meter thick, and it left a gap of 25 to 30 cm under the roof (Truran p. 206). The flame goes over it, and the coal stays behind.

::shape{file="furnace/puddlingfirebox.json" views="iso" selective="Stage0/FootBack*,Stage0/FootEnd*,Stage0/PitFloor,Stage0/FootBridge*,Stage1/Back*,Stage1/FootUpper*,Stage2/*,Stage3/Back*,Stage3/End*,Stage5/Back*,Stage5/End*,Coke/*,LinedBridge/*,LinedChamber/BackMid*,LinedChamber/EndMidInner,LinedChamberHigh/BackHigh*,LinedChamberHigh/EndHigh" title="Our firebox with the front wall taken off. The low wall of light brick on the right is the fire bridge."}

Ours is made the same way. The firebox is a part of its own, and its fuel never touches your pigs. So you can burn ordinary black coal here, without making coke of it first. Only lignite burns too cool.

## A roof that heats the iron

The roof is low, and it comes down toward the chimney. The brick gets white hot and shines its heat down on the bed. Overman writes that the hearth is heated "in part directly by the flame, but chiefly indirectly by the reflected heat from the roof", and that the furnace has its name from this (Overman p. 263).

There was seldom more than half a meter between the bottom of the furnace and the roof (Overman p. 270), and at the chimney end only about 25 cm (Truran p. 206).

::shape{file="furnace/puddlingroof.json" views="south" selective="Stage1/*,Stage2/*,Stage3/*" title="Our roof from the side, with the fire on the left and the chimney on the right, as in Overman's section."}

Our roof comes down in the same way, but it is higher, about 1.3 m above the bed at the door and 0.8 m at the chimney end. That is because of the door, whose opening is about twice as wide as a real one. The arch has to clear it.

## The chimney instead of a blower

In this furnace "the necessity of blowing machinery is dispensed with" (Percy p. 627), because the chimney does the work. Hot gas is lighter than the air outside. It rises in the chimney, and fresh air pushes in through the grate to take its place. The taller the chimney, the stronger the pull.

![The same kind of furnace with its whole chimney, seen from the other side (Overman Fig. 84, p. 263). The plate on top is the damper, and a wire hangs down from its lever.](images/explained-reverberatory-furnace-stack.jpg)

To make it pull less, a plate was hung over its mouth, the damper. A wire led down from its lever to the side of the furnace, and with it "the draught can be regulated to a nicety" (Fairbairn Iron p. 106).

::shape{file="furnace/puddlingtop.json" views="iso" title="The top of our chimney. The plate lies over the opening, and the long arm of the lever, on the left, is where the chain hangs."}

Ours has the same plate and lever, with a chain down to a pull at the height of your hand. The chimney can be 7 to 14 courses high on top of its foot. Seven are the least that keep the furnace at its working heat even on a hot day. If the main door stands open, air comes in there and not through the grate, and the furnace cools below that heat. That's why there is a small door for stirring.

The price of a chimney is fuel. It only pulls if the gas is still very hot when it leaves, so a large part of the heat has to go out at the top. At Bromford it came to about 130 kg of coal for 100 kg of iron bars (Percy p. 657). Ironworks led the hot gas under boilers, so that it at least made steam (Percy pp. 691-692).

## A bed of iron plates and cinder

Melted iron and its slag eat into brick and sand, and iron is lost with them (Overman p. 372). So the bed of a puddling furnace was made of cast iron plates, with open air under them to keep them from melting (Overman p. 263; Percy p. 646). Iron oxide lay on the plates about 5 cm thick, and round the sides was old slag that had been roasted, called bull-dog (Percy p. 643).

::shape{file="furnace/puddlinghearth.json" views="iso" selective="Stage1/*,Stage2/*,Stage3/*,Stage4/*,LinedBackHigh/*,LinedBackMid/*,LinedFlueBridge/*,Fettle/*,Stage5/Base,Stage5/Slab,Bath/*" title="Our hearth without its front. The melted iron lies in the bed, with a rim of fettle round it. The light brick at its right end is the flue bridge, which keeps the iron out of the chimney."}

This lining was more than protection. The carbon in the iron burns partly with the air, and partly with the oxygen in the cinder and the iron oxide (Percy p. 658). So the bed itself helps to clean the iron.

In the game the lining is the fettle. You make it from crushed iron ore and lay it fresh for every load. Afterwards it runs off through the tap as cinder, and that makes the fettle for the next load.

## Why does the iron turn solid in the fire?

Carbon is what makes pig iron melt so easily. As it burns out, the iron needs more and more heat to stay liquid (Truran p. 246). The furnace is hot enough for pig iron, but not for iron without carbon. So it begins to stiffen, though the fire is as hot as before. It "comes to nature", as the puddlers said, and stands in the liquid slag as pasty grains (Percy p. 656).

We set our working heat for this. Cast iron melts at 1200 C in the game and iron at 1482 C, and the furnace works at 1400 C, between the two. Any hotter, and the clean iron would stay liquid.

![Puddling in the early twentieth century, from Macfarlane's textbook of 1917. The man works a long bar through the hole in the door.](images/explained-reverberatory-furnace-rabbling.jpg)

Until then the iron had to be stirred through a small hole in the door, with an 18 kg bar about 2.4 m long (Percy p. 646). Percy calls it "probably the severest kind of labour in the world" (Percy p. 656). At the end the puddler rolled the grains together into balls and pulled them out for the hammer.

::shape{file="furnace/puddlinghearth.json" views="south" selective="Stage1/*,Stage2/*,Stage3/*,Stage4/*,Stage5/*,Stage6/*,Stage7/*,Stage8/*,Stage9/*,Stage10/*,Stage10/*/*,Stage10/*/*/*,Stage11/*,TapCanal/*,LinedBackHigh/*,LinedBackMid/*,LinedDoorHead/*,LinedFlueBridge/*,LinedJambs/*" title="The front of ours. The main door is on the left, hung on its lever, with the small door low in it. The board on the right shows the heat."}

You do the same work in ours, through the same two doors. If you stop stirring during the boil, it takes longer and some of the iron burns away into the cinder, so you get fewer balls. How the work goes, step by step, is in [puddling](../practices/puddling.md).

## When the damper comes down

The books don't agree on the damper. Overman wants it shut during the boil, "to exclude atmospheric air" (Overman p. 269). The puddler whom Percy timed at Bromford in 1859 had it open for the boil, and let it partly down once the first ball was out (Percy pp. 655-656). By then there is nothing left to burn but the iron itself, and a smoky flame protects it.

We followed Percy. The damper is open for the melting and the boil, and it comes down when the balls are gathered. Our furnace doesn't know a smoky flame from a clean one, though. A shut damper stops the iron from burning, but it also cools the furnace. The iron stays soft enough to gather for a while, and then it is too stiff.

## What the furnace asks of you

It needs no wheel and no blower, but a lot of brick for the chimney and a lot of cast iron plates for the walls. The fire takes about one piece of black coal an hour.

A real furnace wore out fast. It was patched every week and rebuilt about every six months (Percy p. 647). In ours only the fettle is used up.

How to build and work it is in the guide's chapter on [the puddling furnace](/current/iiex/guide/puddlingfurnace/).

## The real furnace and ours in figures

| | Real puddling furnaces | Ours |
|---|---|---|
| **Height of the chimney** | 9 to 12 m (Overman p. 261) | 9 to 16 m |
| **Bed to roof** | seldom over 0.5 m (Overman p. 270) | 1.3 m at the door, 0.8 m at the chimney end |
| **Balls from one load** | six at Bromford (Percy p. 656) | six from four pigs |
| **Time for one load** | 1 to 1 3/4 hours (Percy p. 657) | about 50 minutes of game time |
| **Lining of the bed** | roasted slag and iron oxide (Percy p. 643) | fettle from iron ore or old cinder |

## What comes after it

The same kind of furnace was also used to heat iron through before rolling, with a bed of sand (Overman p. 372). Here the [hollow fire](/current/iiex/machines/hollowfire/) does that work. A reheating furnace of this kind is planned for the steel mod that follows this one.

## Picture credits

- Figs. 84 and 85: Overman, The Manufacture of Iron, pp. 263 and 264, [Library page](/library/manufactureofiro00overrich/). Fig. 85 is labelled for this site, with the way of the flame.
- [Puddler rabbling a charge](https://commons.wikimedia.org/wiki/File:Puddling_furnace_Rabbling.jpg): Walter Macfarlane, The Principles and Practice of Iron and Steel Manufacture (1917), public domain, cropped.
- The game's furnace: the shapes the mod ships.
