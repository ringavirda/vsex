---
public: true
mods: [iiex]
stage: "Steam engines"
order: 1010
covers: ["iiex:enginewatt-*"]
---

# Watt beam engine

A breast wheel gives power only where a fast stream runs, and one stream feeds one wheel. The machine that freed the mills from their rivers was James Watt's steam engine, a cylinder at one end of a rocking beam and a turning shaft at the other. It isn't in the mod yet; it is planned for Alpha 2, as the first steam engine you will build. This page is about how Watt came to each of its parts, and which of them we mean to keep.

::shape{file="engines/watt/machine-pipe-megablock-engine-watt-rotative-proposed.json" views="iso" title="Our drawing of the coming engine. The flywheel stands in front with the two toothed wheels that turn it, the oak beam rocks on its frame, and the cylinder is at the far end."}

## A cylinder that stays hot

Before Watt, the engines that pumped water out of mines were Newcomen's. They filled a cylinder with steam and then sprayed cold water into it. The steam shrank back to water and left almost nothing behind, a vacuum, and the weight of the air outside pushed the piston down into it.

It worked, but it ate coal. The spray cooled the iron of the cylinder together with the steam, and all that iron had to be heated again before the next stroke. Watt saw that most of the fuel went into bringing "the whole cylinder, piston, and adjacent parts from the coldness of water to the heat of steam, no fewer than from 15 to 20 times in a minute" (Thurston History p. 88).

So he gave the two jobs to two vessels. In his patent of 1769 the cylinder is to "be kept as hot as the steam which enters it" (Thurston History p. 99), and the steam is let out of it and turned back to water somewhere else, in a cold vessel of its own (Thurston History p. 100). This is the condenser, and the rest of the engine follows from it.

The cold vessel slowly fills with water, and with the air that comes in with the steam. Both spoil the vacuum, so they are drawn out by pumps "wrought by the engines themselves" (Thurston History p. 100). The main one is called the air pump, and its rod hangs from the same beam as the piston.

![A double-acting engine by Boulton and Watt in section, with its parts named. The cylinder is on the right, and below it the condenser and the air pump stand in a tank of cold water. The flywheel is on the left.](images/explained-watt-engine-section.jpg)

::shape{file="engines/watt/machine-pipe-megablock-engine-watt-rotative-proposed.json" views="east" selective="Frame/*,CondenserSet/*,Cistern/CisternEnds/*,Cistern/CisternWest/*,Cistern/EductionSaddle/*,Cistern/ColdChestSet/*,Cistern/ColdBarrel/*,Cistern/ColdHead/*,Cistern/ColdFootBoxSet/*,Cistern/ColdSuction/*,Cistern/ColdDelivery/*,CylinderBlock/*,BeamSupport/*,Beam/*,Piston/*,ControlPiston/*" title="Ours from the same side, with the flywheel taken away. The cylinder is on the right, wrapped in wood to keep its heat. The air pump is the short iron barrel just left of it, and the tall one at the far left is the pump that brings cold water."}

Ours keeps all of this. The cylinder stands right over its condenser, and both the condenser and the air pump sit in an iron tank of cold water, the cistern. A pump on the beam will keep the cistern full, but it can only work once the engine runs, so the first filling will be yours to bring.

::shape{file="engines/watt/machine-pipe-megablock-engine-watt-rotative-proposed.json" views="iso" selective="CondenserSet/*,Cistern/CisternEnds/*,Cistern/CisternWest/*,Cistern/EductionSaddle/*,Cistern/ColdChestSet/*,Cistern/ColdBarrel/*,Cistern/ColdHead/*,Cistern/ColdFootBoxSet/*,Cistern/ColdSuction/*,Cistern/ColdDelivery/*,CylinderBlock/Cylinder/*,CylinderBlock/Eduction/*,CylinderBlock/GovThrottle/*" title="Only the vessels of ours, seen with most of the cistern's walls taken away. The large one at the back is the cylinder with the condenser under it, the air pump is in the middle, and the cold-water pump is in front."}

## Power from almost no pressure

The vacuum explains what looks strangest about a Watt engine, which is how gentle its steam is. In a well-loaded one the steam pushed on one side of the piston with only about a quarter of an atmosphere above the open air. On the other side the condenser held the pressure more than half an atmosphere below it (Farey p. 486). So about seven tenths of the push came from the vacuum, and the steam gave the rest.

A boiler for such steam didn't have to be strong. But the cylinder had to be large, since a gentle push gives more force only on a wider piston.

Our engine is planned to work in the same way, at the same low pressure. So if its cold water runs out, it will stop, however much steam the boiler still has.

## From pumping to turning

A mine pump only has to be pulled. Steam drove the piston of Watt's first engines one way, the weight of the pump rods drew it back, and a chain between the piston and the beam was enough. A mill wants a shaft that turns, and turns evenly.

The simple way to turn a shaft is a crank, but James Pickard had taken a patent on it for the steam engine in 1780. Watt didn't fight him in court. He "contrived other means of effecting the same object" (Farey p. 424), and the one his firm used was a pair of toothed wheels called the sun and planet. The planet is fixed to the foot of the rod that hangs from the beam, so it can't spin. It is carried round the sun, and its teeth push the sun round with the shaft.

It has a useful side effect. The shaft and the flywheel turn "twice, during each complete stroke of the engine" (Farey p. 450). A beam engine is slow, and this doubles the speed of its shaft without any more gears.

![The sun and planet of a Boulton and Watt engine. The right wheel is the planet, fixed to the foot of the upright rod. The left one is the sun, on the shaft.](images/explained-watt-engine-sun-and-planet.jpg)

::shape{file="engines/watt/machine-pipe-megablock-engine-watt-rotative-proposed.json" views="west" selective="BeamSupport/*,Beam/*,Shaft/*,Drive/*" title="Ours, with only the beam, its frame and the drive left. The rod comes down from the right end of the beam, and the planet at its foot sits to the right of the shaft it turns."}

Ours will have the sun and planet too. You will see the lower wheel swing round the other as the beam rocks, with the shaft making two turns for every stroke up and down. That is about 49 turns a minute, more than twice as fast as the shaft that comes out of the breast wheel's wall.

## A rod that goes straight

For an even turn the engine had to push on the way back as well, so steam was let in above and below the piston by turns. This is what double-acting means. But a chain can't push. The makeshifts used before, chains or toothed racks on the curved end of the beam, had a "rudeness of design" that was "only equalled by its insecurity" (Thurston History p. 112).

A stiff rod can push, and there the trouble is the beam. Its end swings along an arc, while the piston rod has to go straight up and down through a tight hole in the cylinder's lid. Pinned straight to the beam, it would be pulled sideways at every stroke.

Watt hung the rod on a small set of links instead. As the end of the beam swings one way, a second lever, fixed to the frame, pulls the links the other way. The two arcs cancel out, and the rod goes up in a line that is very nearly straight. The links are called the parallel motion, and Farey, writing about forty years later, says it "has since been universally adopted" (Farey p. 431).

![The parallel motion as a diagram. The beam swings round A on the right, the short lever C-D is fixed on the left, and between them they keep the piston rod E-F upright.](images/explained-watt-engine-parallel-motion.png)

It is in our drawing as well, in the thin bars between the piston rod and the beam.

## Holding the speed

A mill doesn't load its engine evenly. When a machine is taken off the shaft, the engine would race, and when one is put on it would sag. Watt put a valve in the steam pipe, the throttle, and joined it to two iron balls spinning on an upright spindle. If the engine runs too fast, the balls fly further out and close the throttle a little; if it slows, they sink and open it (Farey pp. 435-436). Water wheels and windmills already had such balls, and Watt's step was to put them to steam (Thurston History p. 116).

On the breast wheel you are the governor. On this engine we mean to leave it to the balls: the shaft will keep its speed by itself, and the steam it takes will follow the work you give it. An engine with little to do will take little steam, and one asked for more than its boiler can give will slow down and in the end stand still.

Starting it will still be up to you. A real engine was first blown through with steam to drive the air out, then its flywheel was pushed a little way round by hand, and only then was the cold water let into the condenser (Farey pp. 459-460). We plan to keep those three steps. If you let the water in before the air is out, no vacuum will form and the engine will stand still.

## An engine without a shaft

There will be a second form of the engine, the beam Watt. It has no flywheel, no sun and planet and no governor, and its beam works a blowing cylinder for the [blast furnace](blowing-machines.md) directly.

One thing in the plan is out of its time. Watt's engines ran on wagon boilers, named after the covered wagon they looked like (Farey p. 353), and ours will run on a [Cornish boiler](cornish-boiler.md), which came about a generation later. Such engines did get Cornish boilers in the nineteenth century, only not in Watt's own day.

## The real engine and ours in figures

The makers sold their engines by a "nominal" horse power that was well below what they could do. A good engine carried "half as much more" all day long (Farey p. 486). The real column is the size they called thirty horse, with the speed of an engine of our stroke. Our figures are the ones we plan with.

| | Real engine | Ours, planned |
|---|---|---|
| **Width of the cylinder** | 760 mm (Farey p. 575) | 750 mm |
| **Strokes a minute, up and down** | 25 with a stroke of 1.2 m, 23 with 1.4 m (Farey p. 574) | 24.4 with a stroke of 1.26 m |
| **Turns of the shaft a minute** | twice the strokes (Farey p. 450) | 48.8 |
| **Push on the piston, vacuum included** | 88 kPa (Farey p. 486) | 88 kPa |
| **Power at the shaft** | 34 kW, half as much again as thirty horse (Farey p. 486) | 33.5 kW |

That is the power of three breast wheels from one engine, wherever there is coal and a pond.

## Picture credits

- [Boulton and Watt sun and planet gear](https://commons.wikimedia.org/wiki/File:Boulton_and_Watt_sun_and_planet_gear.jpg): Andy Dingley, CC BY-SA 3.0, cropped.
- The woodcut of the parallel motion: Farey, A Treatise on the Steam Engine, p. 431, [Library page](/library/treatiseonsteame01fareuoft/). Labelled for this site.
- Fig. 31: Thurston, A History of the Growth of the Steam-Engine, p. 119, [Library page](/library/historyofgrowtho00thuriala/). Labelled for this site.
- The game's engine: our drawing of the coming machine.
