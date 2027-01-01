---
public: true
mods: [iiex]
stage: "The machine shop"
order: 830
covers: ["iiex:forming-drillingpress-*", "iiex:forming-horizontalboring-*", "iiex:handdrill-*"]
---

# Drilling and boring machines

Nearly every machine is full of holes, and they come in two kinds. Some only have to be there, like the hole for a bolt. Others have to be so round and straight that a piston can slide in them and let no steam past. Workshops had a machine for each kind. In the game the first is the [drilling machine](/current/iiex/machines/drillingpress/), which makes the holes in your gears and pulleys. The second is the boring machine. It isn't in the mod yet; it is planned for the next alpha. This page is about why one machine wasn't enough.

::shape{file="forming/drillingpress.json" views="iso" title="The drilling machine in the game. The drill hangs from the head over the round table, and the power comes in low at the back."}

## A drill finds its own way

A drill cuts with its point, so it can start in solid metal where there was no hole before. But the point is also all that guides it. If one of its two edges is ground a little longer than the other, the drill pushes itself to the side, and the hole comes out crooked and too wide (Rose p. 443). A hard spot in the iron does the same.

![Two drills cut through (Rose p. 443, Figs. 1718 and 1719). On the left one edge is longer than the other, and the point has left the middle line H. On the right the edges are ground alike.](images/explained-drilling-and-boring-points.jpg)

For a bolt that doesn't matter, because a bolt hole is made a little too wide anyway. And a good drill was very quick. Rose reports one that went through seven centimetres of hammered iron in 1 minute 20 seconds, and made 120 to 130 such holes before it had to be ground again (Rose p. 278).

In the game the drill never goes crooked, and you don't grind it. We kept only that it wears: each piece takes a little off the bit, until you need a new one.

## The hand on the feed

A man can drill iron with a crank, but he has to turn the drill and press it down at the same time. The drilling machine takes over the turning. The drill sits in a thick upright shaft, the spindle, and a belt and a pair of slanted gears turn it. The pressing stays with the man, but now he has a wheel or a lever to do it with.

![Two drilling machines from Sellers of Philadelphia, one with a square table and one with a round one (Sellers 1895 p. 23, Plates 10 and 11). The belt runs on the stepped pulley at the foot of the column, and the weight behind the head balances the spindle.](images/explained-drilling-and-boring-sellers-36.jpg)

::shape{file="forming/drillingpress.json" views="east" selective="DrillHousing/*,Base/Shaft2/*,Bed/*" title="Ours from the same side, with the column taken away. The spindle is on the left with the wheel that lowers it, and the table is below. Your shaft comes in at the bottom right. The belt from there up to the head isn't drawn here."}

In ours you do the same. The shaft turns the drill, and the drill goes down only as long as you hold the lever. If you let go, it stays where it is in the hole. A drill that was fed by hand needed a man beside it, and we wanted you to be that man.

The stepped pulleys gave the workman several speeds, a slow one for wide holes and a quick one for narrow ones. Ours has the steps too, but the belt stays where it is, so there is nothing to choose.

## Work that is too big

The space between the spindle and the column decides what a drilling machine can take. A wide piece hits the column before its middle is under the drill. Workshops had another machine for that, the radial drill. Its head slides on a long arm, and the arm swings round the column, so the heavy piece stays where it is and the drill comes to it.

![A radial drill in the Dunaskin Museum. The head with the drill can slide along the arm, and the arm turns round the column at the left.](images/explained-drilling-and-boring-dunaskin.jpg)

We have no radial drill, but you'll meet the limit. The L16 line gear is so thick that the drill only gets halfway, so you turn the gear over and finish the hole from the other side. The L21 line gear doesn't fit at all, and you drill it by hand at the [vice bench](vice-bench.md).

## A hole that a piston has to fit

A steam engine's cylinder is cast with the hole already in it, but sand never leaves a hole that is quite round or quite straight. The inside has to be cut true afterwards, and this is what boring means.

Until about 1775 it was done much like the boring of a wooden water pipe. A disk with six or eight steel cutters sat on the end of a turning iron axis, and the cylinder was pulled against it on a sledge with chains (Farey p. 291). Nothing guided the disk except the rough hole itself, so wherever the casting was bent, the cut was bent as well. Its weight also lay on the lower cutters. The largest cylinders had to be turned round and bored four times, once for each quarter (Farey p. 294).

For the old engines this was thought good enough, but "Mr. Watt's engines required greater precision" (Farey p. 326).

## The bar through the middle

John Wilkinson found the answer at Bersham around 1775. He put a strong, straight bar right through the cylinder and let the cutters slide along it. The bar was "a sort of ruler" for them (Farey p. 326), and it no longer mattered how the casting had come out of the sand. The makers of Watt's engines wrote of a cylinder that he bored for them, more than a metre and a quarter wide, that it "does not err the thickness of an old shilling in any part" (Farey p. 328).

![The two ways of boring, drawn for this page from Farey's descriptions (Farey pp. 291 and 326). Above, the disk of cutters follows the bent hole. Below, it slides along Wilkinson's bar.](images/explained-drilling-and-boring-two-ways.jpg)

Without that bar Watt's engine would have stayed an idea. This is also why the boring machine comes so early in our plans: it will be the machine you need before your first steam engine.

::shape{file="machine-tools/boring-machine/machine-mp-megablock-horizontalboring-proposed.json" views="iso" selective="Base/*,ShaftGroup/*,Items/Job30/Work30/*,Items/Job30/Chairs30/*,Items/Job30/Straps30/*,Items/Job30/Spin30/*" title="Our drawing of the coming machine, with a cylinder strapped down on it. The bar runs through the cylinder and is held at both ends."}

## Heavy work stays still

On a [lathe](lathe.md) the piece turns and the tool stands still. A cylinder weighs far more than the tool, so here it was better to do it the other way: the casting is bolted down, and the cutters go round inside it (Rose p. 218).

In the machine that Rose draws, a worm, which is a short thick screw, turns a big toothed wheel on the end of the bar. That makes the bar slow and very strong. A second screw lies inside the hollow bar and moves the cutter head along. To get a cylinder on or off, the support at the far end has to be moved out of the way (Rose p. 219).

![A cylinder boring machine, with its parts named (Rose p. 219, Fig. 738).](images/explained-drilling-and-boring-fig738.jpg)

::shape{file="machine-tools/boring-machine/machine-mp-megablock-horizontalboring-proposed.json" views="south" selective="Base/*,ShaftGroup/*,Items/Job30/Spin30/*,Items/Job30/Chairs30/*" title="Our drawing from the same side, without the cylinder. The handwheel and the big toothed wheel are at the left. The cutter head sits on the bar near them, and the arm beside it and the one at the far end cut the ends of the cylinder flat."}

Ours will follow Rose's machine closely. You will strap the cylinder down, slide the far support back into its place and then hold the handwheel at the end of the bar, and the head will creep through the cylinder while the shaft turns it. The first cylinder will be the one of the [Watt engine](watt-engine.md), and after it the barrels of its two pumps. Each width will need a cutter head of its own, so a new size of engine will be something you have to prepare for.

## What ours asks and leaves out

The drilling machine takes its power from a line of iron shafts and needs a steel drill bit. It drills gears, pulleys and the middles of flywheels, and it finishes a cast shaft after the [shaper](shaper-and-planer.md) has planed it. The guide puts it first of the machine tools, in the chapter on [the drilling machine and the shaping machine](/current/iiex/guide/machinetools/), because a gear has to be drilled before its teeth can be cut.

It doesn't drill the rivet holes in plates. A boiler has so many of them that drilling each one would only have made building slower for you, not more interesting. No hole gets a thread cut in it either: parts are held by bolts that go right through, with a nut on the other side.

The line between the two machines is sharper in the game than it was. A real drilling machine could be fitted with a bar and do some boring as well (Rose p. 431), but in the game a cylinder will always go to the boring machine.

## The real drilling machine and ours in figures

Our machine takes its size from the one in Sellers's catalogue that is pictured above.

| | Sellers's drilling machine | Ours |
|---|---|---|
| **Round table, across** | 0.66 m (Sellers 1895 pp. 23-24) | 0.69 m |
| **Spindle's lower bearing above the floor** | 1.52 m (Sellers 1895 pp. 23-24) | 1.5 m |
| **How far the drill goes down** | 0.30 m (Sellers 1895 pp. 23-24) | 0.31 m |
| **Spindle to column** | 0.46 m (Sellers 1895 pp. 23-24) | 0.56 m |
| **Speeds** | several, by the stepped pulley and gears (Sellers 1895 p. 23) | one, set by your shaft |

## After the drilling machine

A drilled gear goes on to the [shaper](shaper-and-planer.md), which cuts its teeth. The boring machine will come together with steam, and the two belong together: Wilkinson's bar made Watt's engine possible, and in the game it will do the same for yours.

## Picture credits

- Figs. 1718, 1719 and 738: Rose, Modern Machine-Shop Practice, pp. 443 and 219, [Library page](/library/modernmachinesho01roseuoft/). Fig. 738 labelled for this site, the other two set side by side.
- Plates 10 and 11: Sellers, Machine Tools for Working Metal (1895), p. 23, [Library page](/library/WilliamSellersAndCoMachineToolsCatalogue1895/).
- [Belt Driven Radial Drill, Dunaskin Museum](https://commons.wikimedia.org/wiki/File:Belt_Driven_Radial_Drill,_Dunaskin_Museum_-_geograph.org.uk_-_6281904.jpg): Billy McCrorie, CC BY-SA 2.0, resized.
- The two ways of boring: drawn for this page from Farey, A Treatise on the Steam Engine, pp. 291 and 326, [Library page](/library/treatiseonsteame01fareuoft/).
- The game's machines: the shape the mod ships, and our drawing of the boring machine.
