---
public: true
mods: [iiex]
stage: "Steam engines"
order: 1050
covers: ["iiex:enginejetcondenser-*"]
---

# Jet condenser

An engine that blows its used steam into the open air throws away work it has already paid for in coal. A condenser wins that work back by turning the steam to water, and the jet condenser does it in the simplest way, with a spray of cold water. It isn't in the mod yet; it is planned for Alpha 2, as an addition to the [horizontal engine](horizontal-engine.md). This page is about why the spray won, what it costs in water and pumping, and how ours will stand on its own beside the engine.

::shape{file="condensers/jet-condenser/machine-pipe-megablock-condenser-proposed.json" views="iso" title="Our drawing of the coming condenser. The big riveted vessel is at the back with its two mains, the small engine that works its pump is on the left, and the open tank in front takes the warm water."}

## The air on the other side

The air around us presses on everything, and on a piston too. When the steam has done its work and the way out is opened, the air stands in that way, and the piston has to push the old steam out against it. So a part of every stroke is spent on nothing.

If the steam goes into a closed vessel and turns to water there, there is nothing left to push against. A cubic foot of steam makes only about a cubic inch of water (Farey p. 375), so the vessel is left almost empty, and an almost empty vessel is a vacuum. William Rankine counted 1.2 atm pressing against the piston in an engine that blows into the air, and less than 0.3 in one with a condenser (Rankine pp. 410-411).

The oldest engines made their vacuum inside the cylinder and cooled it at every stroke. How James Watt came to give the cold a vessel of its own is told on the page of the [Watt engine](watt-engine.md).

## Cold tubes or cold water

Watt's first condensers had no spray. The steam went into thin tubes standing in cold water, and it turned to water on their inner sides. All his first engines worked like that (Farey p. 325).

But heat has to pass through the wall of a tube, and that takes time. A large engine needed so many tubes that the condenser "would have been very voluminous". The water of most places was bad as well, and it left a crust on the tubes which kept the heat in (Farey p. 325).

So he let the cold water straight in among the steam. Then there is nothing to crust over. He had tried this early on and given it up, because the first engine leaked and he blamed its poor vacuum on the air that came in with the water. It was the size and the price of the tubes that brought him back to it (Farey p. 325).

![Watt's condenser in section, with the parts named. Steam comes down into the condenser on the right, and the jet enters from its side. The air pump is in the middle, the hot well is at the upper left, and all of it stands in cold water.](images/explained-jet-condenser-plate-x.jpg)

The water needs no pump to force it in. The vessel is almost empty, so the air outside presses the water through the pipe by itself (Farey p. 594). Later condensers broke the jet up into a spray, as in the next picture, so that more of the water touches the steam at once.

![A later condenser in section. The cold water comes down the pipe in the middle and leaves through a ball full of small holes. The wide opening on the right and the narrow one at the foot are the vessel's other two.](images/explained-jet-condenser-rose.jpg)

## The pump that pays for the vacuum

All that water has to come out again, and it can't run out by itself, for the same reason that it ran in. Air has to come out too. A little is dissolved in the water and a little leaks in at the joints, and it doesn't turn to water like the steam does, so it would slowly fill the vessel.

The pump that lifts both out is called the air pump. With the spray it had to be larger than before and took more of the engine's power, but the engine ran so much better that it could "afford amply" for that (Farey p. 325). In Watt's engines it moved a ninth of what the cylinder did (Farey p. 592). We sized ours by the same ninth, for one horizontal engine.

The pump throws the water into a small tank called the hot well. In spite of the name the water in it is only lukewarm. In Watt's engines a pump took the boiler's water from there (Farey p. 355), so a little of the heat came back. Ours will have its hot well open, so that you can see the warm water arrive, and with a pump you will be able to feed the boiler from it. That should save about a twentieth of the coal. Most of the water has to go elsewhere, because the condenser takes far more than the boiler does.

## An engine of its own

Watt hung the air pump on the great beam of the engine, and in later mill engines it was often worked straight from the piston rod. The condenser was then part of the engine.

![An engine of 1914 at Craven Mills. By the photographer's account the drum in front is the condenser with its air pump, and the engine's low-pressure cylinder is the one behind it.](images/explained-jet-condenser-craven-mills.jpg)

Ours is a separate machine. The horizontal engine is planned to run without a condenser at first, and you can add one later, joined to it only by a pipe. So the air pump can't take its motion from the engine, and it gets a small steam cylinder of its own, with a lever between the two.

::shape{file="condensers/jet-condenser/machine-pipe-megablock-condenser-proposed.json" views="north" selective="Bed/*,PumpEngine/Standards/*,PumpEngine/Lever/*,PumpEngine/PLinkN/*,PumpEngine/PLinkS/*,PumpEngine/HLinkN/*,PumpEngine/HLinkS/*,PumpEngine/PumpXHead/*,PumpEngine/HeadXHead/*,PumpEngine/Pump/*,PumpEngine/SteamHead/*,PumpEngine/Chest/*,PumpEngine/Delivery/*,PumpEngine/PlugRod/*,PumpEngine/PlugSocket/*,PumpEngine/TumblerStand/*,PumpEngine/Tumbler/*,PumpEngine/ValveLink/*,PumpEngine/ValveSpindle/*,PumpEngine/SpindleBox/*,HotWell/*" title="Ours with the vessel taken away. The steam cylinder stands under the tall guides and swings the lever, the air pump right of it hangs from the same lever, and the bent pipe carries the water to the hot well on the left."}

The way the rods hang is taken from the small engines of William Murdock, who worked for Watt's firm. A cross rod sits on top of the piston rod, and a side rod goes from each of its ends to the lever (Farey p. 678). Murdock's lever drove the shaft and the air pump together, while ours will work only the pump. We haven't found an air pump of just this kind in the books, so if you know one, we would like to read about it.

The vessel is our own choice as well. The condensers of this kind that we found in the books are cast iron. Ours is riveted from boiler plate, which is ordinary boiler work, and only its foot and its cover are cast. A flat lid of plate that wide would be bent in by the air pressing on it.

::shape{file="condensers/jet-condenser/machine-pipe-megablock-condenser-proposed.json" views="north" title="Ours from the back. The round opening in the side of the vessel takes the cold water, with the cock beside it. The large bent pipe on top brings the steam from the engine, and the hot well is on the left."}

## How much cold water?

Steam holds a lot of heat, and the cold water has to take nearly all of it. Watt worked it out as a sum. The steam had to end as water of 38 C, and each kilogram of cold water could take up only a small part of its heat, so he needed about 21 kilograms of water for one of steam. In practice he allowed almost 29, as the water isn't always so cold (Farey p. 376).

The sum was useful in another way too. If an engine took more cold water than that, Watt could be "certain that steam is wasted by leaks or by condensation in some improper place" (Farey p. 376).

The man at the engine set the water by a cock and judged it by the warmth of what came out. It was best when it was "blood-warm", and above 43 C the vacuum was no longer good (Farey p. 375). More water would have made the vacuum better still, but every litre had to be pumped out again. So Watt left the last thin steam where it was, and where water was short and warm, a poorer vacuum was cheaper than more pumping (Farey p. 375).

Ours is planned with such a cock, with five marks from shut to fully open. Fully open it will take 23 kilograms of water for each kilogram of steam. At half of that the engine will lose only a little of its power, but at a quarter the vacuum will be gone.

## What it will ask for and give

For one engine at full work that comes to about 7 litres a second, more than any other machine of the mod will drink. A pond of about 14 blocks should keep up with it. Once there is a vacuum, the condenser will draw the water in by itself. The warm water should be led away, because in a small pond it would come round again, and the vacuum would fade as the pond warms.

In return the engine will do much more with the same coal. On the steam of one [Cornish boiler](cornish-boiler.md) fired hard, the horizontal engine is planned to give 53 kW into the open air and 85 kW with the condenser. Without it, that would need a second boiler. The condenser will take more iron than the boiler, but no brick, and it won't have to be stoked.

The order of starting will matter. The air pump goes first, until a gauge on the vessel shows a vacuum, which takes two or three minutes. Then you open the water, and then the engine. If the water fails later, nothing will break. A small brass valve at the foot of the vessel will let the steam out in puffs, and the engine will go on with the power it has without a condenser. Watt's condensers had such a valve too, but only for blowing the air out at the start (Farey p. 324).

## The real condenser and ours in figures

The real figures are those of Watt's engines as Farey gives them, and ours are the ones we plan with.

| | Watt's condenser | Ours, planned |
|---|---|---|
| **Cold water for a kilogram of steam** | 21 kg by the sum, 29 kg allowed (Farey p. 376) | 23 kg |
| **Warmth of the hot well** | 36 to 43 C (Farey p. 375) | 40 C |
| **Vacuum, below the open air** | 0.93 atm (Farey p. 378) | 0.93 atm |
| **Air pump against the cylinder** | a ninth (Farey p. 592) | a ninth |

## Picture credits

- Plate X, cropped and labelled for this site from its printed key: Farey, A Treatise on the Steam Engine, [Library page](/library/treatiseonsteame01fareuoft/).
- [Jet condenser, New Catechism of the Steam Engine](https://commons.wikimedia.org/wiki/File:Jet_condenser_(New_Catechism_of_the_Steam_Engine,_1904).jpg): Hawkins, 1904 edition of the 1897 book, public domain, scanned by Andy Dingley.
- [Steam engine at Craven Mills](https://commons.wikimedia.org/wiki/File:Steam_engine_at_Craven_Mills_-_geograph.org.uk_-_388255.jpg): Chris Allen, CC BY-SA 2.0.
- The game's condenser: our drawing of the coming machine.
