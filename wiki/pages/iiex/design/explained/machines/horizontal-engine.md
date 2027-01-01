---
public: true
mods: [iiex]
stage: "Steam engines"
order: 1030
covers: ["iiex:enginehorizontal-*"]
---

# Simple horizontal engine

A [Watt engine](watt-engine.md) turns a shaft, but it needs a rocking beam, a tall frame to carry it and a steady supply of cold water. With the cylinder laid on its side it can push the crank directly, and the engine becomes smaller and cheaper. Our engine of this kind isn't in the mod yet; it is planned for Alpha 2. This page is about what was gained by laying the engine down, and how much of the real one ours will keep.

::shape{file="engines/horizontal/machine-mpenergy-megablock-engine-horizontal-proposed.json" views="iso" title="Our drawing of the coming engine. The cylinder lies at the far right with the valve box on its near side, and the crank and the flywheel are at the left. The belt drives the governor, the two balls on the pillar."}

## Leaving out the beam

The beam came from the mines. The first steam engines worked pumps, with the piston on one end of a lever and the pump rods on the other. When Watt's engines began to turn mills the beam stayed, although all it did there was carry the push of the piston over to the crank.

A cylinder lying at the height of the crank doesn't need it. The piston rod comes straight out of the cylinder and ends in a sliding block, the crosshead. A second rod, the connecting rod, joins the crosshead to the crank, and there is nothing else between the steam and the shaft. Such an engine is called direct-acting.

One difficulty stays. The connecting rod swings up and down as the crank goes round, so it pushes the crosshead sideways as well as along. Watt had answered this with the links of his parallel motion. Here the crosshead simply runs between straight iron bars, the guides, and they take the sideways push.

![A horizontal engine by Tangye, with its parts named. The cylinder is on the left, the crosshead slides in the middle of the bed, and the connecting rod runs from it to a crank made as a heavy disc.](images/explained-horizontal-engine-plate-tangye.jpg)

::shape{file="engines/horizontal/machine-mpenergy-megablock-engine-horizontal-proposed.json" views="west" selective="Bed/*,Cylinder/*,Piston/*,Guides/*,Crosshead/*,ConRod/*,Bearings/*,Crankshaft/Crank/*,Crankshaft/Shaft/*" title="Ours from the same side, with the flywheel and the valves taken away. The crosshead is the block with brass above and below it, between the two guides, and the connecting rod rises from it to the crank on the right."}

Ours is laid out the same way, only its crank is a pair of forged arms with a pin between them. We drew it after an engine that Ransomes and Sims made in 1862.

## Everything on one bed

A beam engine leaned on its house, and the house had to be built for it. Around 1800 Murdock and Southern, who worked for Boulton and Watt, began to make small engines "all the parts of which are supported one by another", or by a frame standing "quite independently of the building" (Farey p. 677).

The horizontal engine took this furthest. Its cylinder, guides and crank bearings all sit on one long iron casting, the bed-plate, so they stay in line with each other wherever the engine is put. Fairbairn recommended it for iron works because it was compact and handy, "much cheaper in its original cost", and because an engine on "a large bed plate" needs "a comparatively small amount of masonry" (Fairbairn Mills II p. 258).

Mill-owners took longer to be convinced. An article of 1870 lists the same savings and adds that a horizontal engine can run at "a greatly higher speed". The owners' "strong prejudice" against such engines, it says, is "rapidly dying out" (Van Nostrand p. 34), but it doesn't tell what they had against them. By the time Thurston wrote, an engine for large power was "usually an horizontal direct-acting engine" (Thurston History p. 311).

![A horizontal mill engine running at Quarry Bank Mill. The cylinder is at the far end of the red bed, the bright disc in front is the crank, and the flywheel turns in its pit beside the bed.](images/explained-horizontal-engine-quarry-bank.jpg)

You will notice the difference as soon as you choose a place for it. Our Watt engine stands in a tall house, while this one will be only two blocks high above the floor, with a pit beside the bed for the lower part of the flywheel. Its crank turns at the height of the [line shaft](line-shafting.md), so the engine will join the shaft without any gears between them. We plan it with less than half the cast iron of the Watt.

## One valve in place of four

Steam has to be let in at one end of the cylinder while the other end empties, and then the other way round. Watt's engine did this with four separate valves and the gear to work them. Murdock's patent of 1799 did it with one sliding piece, "in a more simple manner than the four valves and working gear", and some thirty years later Farey could write that it was "now universally adopted" (Farey p. 677).

This is the slide valve. An iron box, the steam chest, is fixed to the side of the cylinder and kept full of steam from the boiler. In its wall are three openings side by side: one leads to each end of the cylinder, and the middle one leads out. The valve is a hollow block that slides over them. When it uncovers one of the outer openings, steam goes in there, and at the same time its hollow joins the other outer opening to the middle one, so the used steam can leave.

![A cylinder with a slide valve, cut open. This engine stands upright, so ours is the same thing laid on its side. The valve is on the right in its chest, and the two curved passages lead from it to the two ends of the cylinder.](images/explained-horizontal-engine-slide-valve.png)

The valve is moved by an eccentric, a round disc fixed on the shaft off its centre. As the shaft turns, the disc pushes a ring around it back and forth, and a rod carries that movement to the valve.

## Letting the steam expand

Steam at the pressure of a boiler goes on pushing after the boiler is shut off from it, because it expands. If it is let in for the whole stroke, this push is lost. If it is stopped at a quarter of the stroke instead, each kilogram of it does about 2.4 times as much work (Bourne p. 183). This moment is called the cut-off.

A plain slide valve can stop the steam a little early if its edges are made wider, but then it always stops it at the same point. For anything better a second valve was added, a plate that slides on the back of the first and shuts the steam off by itself. Thurston calls such an engine "a very effective machine", though he sees one weakness. If the governor has to set the cut-off, the plate is "heavy work" for it. On the best of them the cut-off was set by a screw, and the governor worked a throttle in the steam pipe (Thurston History p. 311).

But a throttle wastes something too, because it slows the engine by making the steam weaker. Rankine compares the two and finds that cutting off earlier "makes the engine more economical" (Rankine p. 417).

::shape{file="engines/horizontal/machine-mpenergy-megablock-engine-horizontal-proposed.json" views="iso" selective="GovStand/*,Governor/*,GovCross/*,Lever/*,LinkRod/*,SpindleCut/*,SpindleMain/*,RodCut/*,RodMain/*,Belt/*,Crankshaft/Crank/*,Crankshaft/Shaft/*,Crankshaft/Eccentrics/*,Crankshaft/DrivePulley/*" title="Only the shaft, the valves and the governor of ours. The two brass rings at the front go round the eccentrics, and their rods run back to the two flat valves at the far right, one lying on the other. The belt turns the governor, and the governor moves the slotted link where the upper rod ends."}

Ours will have the two valves, and there we give the cut-off to the governor in spite of Thurston's warning. The balls will raise and lower a slotted link between the eccentric's rod and the plate, and the plate will shut the steam off sooner or later. You will be able to see it at work: when the engine has little to do, the balls spin high, the puffs of the exhaust get short and less steam is used.

Expansion makes the push uneven, strong at the start of the stroke and weak at the end. The heavy flywheel evens it out by carrying the shaft over the weak part. Ours will be nearly three blocks across, in the same proportion to the stroke as on the engines of 1862.

## Running without cold water

In a Watt engine most of the push comes from the vacuum in its condenser. This engine is pushed by the pressure of its steam, at about 3.4 atmospheres, so it can simply blow the used steam out into the air. Fairbairn's engine for iron works did the same, and he calls it "non-condensing" (Fairbairn Mills II p. 257).

This makes it our engine for a dry place. Only its [boiler](cornish-boiler.md) will need water, where the Watt stops as soon as its cold water runs out. A vacuum still helps, though, because the piston then doesn't have to push against the air outside. If there is water nearby, you will be able to lead the exhaust to a [jet condenser](jet-condenser.md) and get about two thirds more power from the same cylinder.

Starting it will be a small job of its own. A cold cylinder turns the first steam back into water, and the piston can't squeeze water out of its way. So there will be two small taps under the cylinder, the drain cocks. You will let in a little steam until it blows out of them clear, shut them, and then open the steam valve fully.

One loss we leave out. Even in a warm cylinder, part of the steam turned to water at every stroke, and in one set of trials about 37 percent of what left the boilers couldn't be accounted for in the cylinder (Bourne p. 367). Ours will do better than a real engine for that reason.

## The real engine and ours in figures

The real figures come from several engines. Ours are the ones we plan with, and they stand beside our other engines on the [ratings page](../numbers/engine-ratings.md).

| | Real engines | Ours, planned |
|---|---|---|
| **Width of the cylinder** | 250 to 760 mm (Thurston History pp. 311, 313) | 625 mm |
| **Power** | 19 kW from the smallest of these, 170 to 190 kW from the largest (Thurston History pp. 311, 313) | 56 kW, or 95 kW with a condenser |
| **Pressure of the steam, above the open air** | 3.3 atm in the boiler, on Allen's engine of 1862 (Bourne p. 356) | 3.4 atm |
| **Speed of the piston** | 2.4 m a second in a large mill engine (Van Nostrand p. 34) | 1.5 m a second |
| **Turns of the shaft a minute** | 48 in the same engine, with a stroke of 1.5 m (Van Nostrand p. 34) | 73 with a stroke of 0.625 m |

Without a condenser that is 1.7 times the power of our plain Watt engine, on slightly less steam. One Cornish boiler fired hard will be enough for 53 kW.

## What comes after it

The Watt engine isn't finished when this one arrives. A refit planned for the same alpha will let it do more work for its coal than the horizontal engine does, so the choice will be between saving coal and saving iron and room. Much later, in the steel mod, comes the [Corliss engine](corliss-engine.md), which also lies flat.

## Picture credits

- [Horizontal Steam Engine, Quarry Bank Mill](https://commons.wikimedia.org/wiki/File:Horizontal_Steam_Engine,_Quarry_Bank_Mill_-_geograph.org.uk_-_5908152.jpg): David Dixon, CC BY-SA 2.0.
- [Slide-valve cylinder, section (Heat Engines, 1913)](https://commons.wikimedia.org/wiki/File:Slide-valve_cylinder,_section_(Heat_Engines,_1913).jpg): public domain, scanned by Andy Dingley. Labelled for this site.
- Fig. 95: Thurston, A History of the Growth of the Steam-Engine, p. 312, [Library page](/library/historyofgrowtho00thuriala/). Turned upright and labelled for this site.
- The game's engine: our drawing of the coming machine.
