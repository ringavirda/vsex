---
public: true
mods: [iiex]
stage: "Water power and shafts"
order: 620
covers: ["iiex:mpenergy-*", "iiex:spurgear", "iiex:bevelgear", "iiex:cast-flywheel-*"]
---

# Line shafting

A water wheel stands in one place and the machines stand in others, so something has to carry its power across the works. In the time of our mods that was a line of turning iron bars called shafting. In the game it is the line of cast iron shafts that starts at the [breast wheel](water-wheel.md), and the guide's chapter on [the power line](/current/iiex/guide/powerline/) shows how to lay one. This page is about how the real lines came to be, and which of their ideas ours follow.

![A machine shop kept as it was. The shaft runs under the ceiling, and a belt drops from it to each machine.](images/explained-line-shafting-shop.jpg)

::shape{file="mpenergy/shaft.json" views="iso" title="One length of our shaft, a block long and four voxels across. The small heads that stand out of it are the keys that hold it to its neighbors."}

## One source for the whole works

Early mills often had a water wheel for every machine or every pair of them (Fairbairn Mills II p. 50). That took a lot of water, and later a lot of fuel. It was cheaper to have one strong source and lead its power to where the work was, and William Fairbairn, who built mills all his life, thought the whole factory came out of that. Many kinds of work could now stand under one roof, driven through "lines of shafting coupled together in lengths, adapted to the bays or divisions of the building" (Fairbairn Mills II p. 50).

Some lines grew to 60 or 90 meters. At Saltaire, a great wool mill, all of them together would have reached more than three kilometers (Fairbairn Mills II pp. 50-51).

![Saltaire cut through, with its parts labelled. One upright shaft carries power from the engines to every floor, and on each floor a pair of angled gears turns it into the line under the ceiling (Fairbairn Mills II p. 103, Fig. 242).](images/explained-line-shafting-mill.jpg)

Such a line has a price, because it turns whether the machines are working or not. The heavy cast iron shafts of about 1800 could take almost as much power as the machines they drove (Fairbairn Mills II p. 72). We kept that in a mild form. Every length of shaft weighs what it would in iron, so it takes some force to keep it turning in its bearings and some time to bring it up to speed. A long line starts more slowly than a short one, and leaves a little less for the machine at its end.

## Fast and thin or slow and heavy

The same power can go through a thick shaft that turns slowly or a thin one that turns fast. Fairbairn chose the second way and said he owed his success to "increasing threefold the velocity of the shafting" (Fairbairn Mills II p. 72). Thin shafts were lighter to turn, and they left more light in the room.

He didn't throw the thick ones out, though. Close to the engine, where all the power passed through one shaft, it stayed cast iron, which is cheap and stiff. The long lines to the machines were made of wrought iron (Fairbairn Mills II p. 51).

Our shaft is the first kind, the main one. It is a quarter of a meter thick, about the same as the upright shaft at Saltaire (Fairbairn Mills II p. 102), and strong enough to drive a rolling mill. It looks heavy next to the base game's axles because it carries so much more, and because the breast wheel turns it at only about 21 turns a minute.

## Joints and bearings

A shaft can't be cast in one piece from wall to wall, so it was made in lengths, and the joint between two lengths was a weak spot for a long time. The oldest was a loose square box over two square ends, which wore itself out as it turned (Fairbairn Mills II p. 79). Fairbairn's own answer was to cut half of each end away, so that the two lie on each other, and to lock them with a key, a small iron wedge. He called it "the most accurate and durable" (Fairbairn Mills II p. 81).

![Fairbairn's joint. The two halves of the shaft lie on each other in the middle, and a round box goes over them (Fairbairn Mills II p. 81, Fig. 213).](images/explained-line-shafting-coupling.jpg)

Ours is the same cut without the box. You see it at the open end of a line, where half of the shaft is missing. The next length fills that half, and the :item[iiex:shaftkey] you drive in is what makes the two turn together.

A long shaft also bends under its own weight, and a bent shaft takes more power to turn. So the millwrights, the men who built mills and their machinery, let it bend by no more than a 1,200th of its length (Fairbairn Mills II p. 60). That meant holding it up often, by brackets on the floor, the ceiling and the walls, each with a brass lining for the shaft to run in (Fairbairn Mills II p. 93).

![A bracket from Fairbairn's book, bolted through a wall (Fairbairn Mills II p. 94, Fig. 230).](images/explained-line-shafting-hanger.jpg)

::shape{file="mpenergy/shaftsupportwall.json" views="iso" title="Ours for a wall. The plate goes against the wall, and the shaft runs in the brass ring."}

::shape{file="mpenergy/shaftsupportpedestal.json" views="iso" title="The one for the floor."}

We worked out the same limit for our shaft, with the pull of belts and gears added to its weight, and it comes to four blocks between two supports. That is why a line won't go further through empty air. The brackets themselves cost nothing and appear where the shaft passes a floor, a wall or a ceiling. That part is for play.

## Turning a corner

A shaft runs straight and a building doesn't. Where the power had to turn, the millwrights used two gears with slanted teeth, called bevel gears, and held both in one iron frame so that they couldn't move apart.

![Fairbairn's frame for a corner, hung from a beam. The line runs through its middle with a large gear on it, and a small shaft goes off to each side (Fairbairn Mills II p. 97, Fig. 238).](images/explained-line-shafting-bevel-front.jpg)

::shape{file="mpenergy/bevelgear.json" views="iso" selective="ShaftNS/*,HubS/*,JunctionPedestal/*,StubS/*" title="Our frame for the floor, with one gear on the line. The brass ring on the right is where the shaft to the side comes out."}

Ours is made after that drawing. It has a form for the floor, one for the ceiling and one for the wall, and the game picks the one that fits. The teeth are the weak part, as they were then. By the rule the millwrights used for teeth (Fairbairn Mills II pp. 43-44), gears that fit into one block carry only about a quarter of what the shaft can. So the heavy machines are better off on the straight line.

## Belts and gears

For the last step to the machine there were two schools. Lancashire and Yorkshire used toothed gears, while American mills used leather belts. Fairbairn found that gears wasted less, but he granted that belts were right for uneven work, because a belt slips when a machine jams and so takes the shock (Fairbairn Mills II pp. 1-3).

We have both, and the choice is the same. A belt reaches across the room and is cheap to make, but it slips when too much is asked of it. Gears hold, but both lines have to lie side by side, and the teeth take a lot of iron and work.

::shape{file="mpenergy/shaft-pulley2.json" views="iso" title="The larger of our two pulleys, the wheels a belt runs on."}

::shape{file="mpenergy/shaft-linegear21.json" views="iso" title="The largest of our gears for two lines side by side."}

Both can change the speed as well. In a small mill Fairbairn describes, the first pair of gears "nearly doubled" it (Fairbairn Mills II p. 123), and our largest gear on our smallest does just that.

## Power for one moment

A rolling mill needs hardly anything while it runs empty and a great deal while the bar is in the rolls. For such work the mills had a flywheel, a heavy rim that slows down a little when the load comes and gives up what it had stored. Plate rolling needed "the momentum of a large fly-wheel" to bring the plate through before it went cold (Fairbairn Mills II p. 259).

::shape{file="mpenergy/flywheel.json" views="iso" title="Our flywheel, three blocks across. Almost all of its iron is in the rim, where it stores the most."}

Our [flywheel](/current/iiex/machines/flywheel/) does the same, and it makes no power of its own. In Fairbairn's day the rim often had teeth, so that the power could be taken straight from it (Fairbairn Mills II p. 100). We left the teeth out, because a wheel that only stores can stand anywhere in the line.

A works also has to be able to stop one part without the rest. For that there was a coupling of two halves with claws, thrown in and out by a lever. If the claws are sloped, the driven side can also run ahead of the driving one, and they simply slide over each other (Fairbairn Mills II pp. 88-89).

![Fairbairn's coupling. The lever moves the right half along the shaft, in and out of the claws of the left one (Fairbairn Mills II p. 88, Fig. 223).](images/explained-line-shafting-clutch.jpg)

::shape{file="mpenergy/disengagingcoupling.json" views="west" selective="Driver/*,Driven/*,Lever/*" title="Ours without its frame. The claws meet in the middle, and the lever stands in front of them."}

Ours has the sloped claws. Between the breast wheel and a flywheel they let the flywheel run on when the water wheel slows down, so what it has stored goes into the machines and not back into the wheel.

## What we left out

Real shafting had to be oiled all day, and Fairbairn complains that the job was "generally left to the most negligent and most untidy person in the establishment" (Fairbairn Mills II p. 77). In a large cotton mill, a poorer oil could cost seven to eleven kilowatts (Fairbairn Mills II pp. 77-78), as much as our whole breast wheel gives. Our bearings need no oil. That was a choice for play.

## The real shafts and ours in figures

The strength of our shaft isn't a number we picked. It comes from the rule of the time for the heaviest shafts of a mill (Fairbairn Mills II p. 70), and its weight from the drawing.

| | Real mills | Ours |
|---|---|---|
| **Thickness of the main shaft** | 25 cm at Saltaire (Fairbairn Mills II p. 102) | 25 cm |
| **Turns a minute** | 94 for the upright shaft at Saltaire, near 200 for lines to spinning machines (Fairbairn Mills II pp. 102-105) | about 21 behind the breast wheel |
| **Speed gained by one pair of gears** | about 1.9 and 3.5 in two mills (Fairbairn Mills II pp. 123, 127-128) | 1.9 with the largest gear on the smallest |
| **Flywheel across** | 2.7 to 9.2 m (Fairbairn Mills II p. 101) | 3 m |

## After the main shaft

Thin wrought iron shafts for the light machines are planned for the next alpha. They are the second half of Fairbairn's idea, and will be easier to lead through a workshop than the heavy main. Larger gears are planned as well, for turning the main shaft round a corner with all of its power.

## Picture credits

- [Line shaft](https://commons.wikimedia.org/wiki/File:Line_shaft.jpg): Jet Lowe, Historic American Engineering Record, public domain, cropped.
- Figs. 213, 223, 230, 238 and 242: Fairbairn, Treatise on Mills and Millwork, pt. II, pp. 81, 88, 94, 97 and 103, [Library page](/library/treatiseonmillsm02fair/). Fig. 242 labelled for this site.
- The game's shafts, brackets, gears, pulley, flywheel and coupling: the shapes the mod ships.
