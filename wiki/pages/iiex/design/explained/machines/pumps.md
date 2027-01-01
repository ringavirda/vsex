---
public: true
mods: [iiex]
stage: "Boilers and pipes"
order: 950
covers: ["iiex:pipe-fluidintake-*", "iiex:enginefluidpump-*", "iiex:manualfluidpump-*", "iiex:injector-*"]
---

# Pumps

A boiler turns its water into steam all day long, and the condenser of an engine needs many times more water than that. Buckets can't keep up, so every steam plant has its pumps. They aren't in the mod yet; they are planned for Alpha 2, with the first boiler and engine. This page is about how a pump raises water and how it pushes it, and then about each of the pumps we have drawn.

::shape{file="pumps/mp-pump/machine-pipe-megablock-mppump-wood-runtime-proposed.json" views="iso" title="One of the coming pumps in our drawing, the beam force pump. A wooden axle turns the gears at the back, the beam rocks, and the barrel and its valves stand in front."}

## Raising water

The oldest kind of pump only lifts. A piston with a hole through it, called the bucket, goes up and down in an upright pipe. The hole has a flap on top that opens only upwards, and a second flap, the clack, sits lower down in the pipe. When the bucket rises, its flap is pressed shut and it carries the water above it up and over the top. New water comes in through the clack. On the way down the clack falls shut, the flap opens, and the bucket sinks through the water it will lift next (Farey pp. 154-155).

What brings the new water in is the air. The bucket leaves an empty space under it, and the open air, pressing on the pond outside, pushes water up into that space. It can do so only to "any height less than 34 feet", which is a little over ten metres (Farey p. 10). No pump, however strong, can suck water from deeper than that, so it has to stand near its water.

![Two kinds of pump, drawn for this page. On the left a lifting pump, which carries the water up on its bucket. On the right a forcing pump, which presses it out through a pipe at the side.](images/explained-pumps-lift-force.png)

## Pushing it further

A lifting pump can only spill water over its own top. To send it up a hill, or into a closed vessel, the water has to be pushed, and for that the piston must have no hole. Farey describes such a forcer, solid and "surrounded by two cup leathers", so that no water could pass it (Farey p. 249).

Going up, it draws water in through a clack, just as the bucket does. Going down, it presses on that water, the clack shuts, and the only way left is a side pipe with a second clack in it. Once the water is through, that one shuts behind it. So the water can be driven as high as the push will carry it.

![A forcing pump in section. The solid forcer is in the barrel on the left with the first clack under it. The second clack is in the side pipe on the right.](images/explained-pumps-forcing-plate.jpg)

Such a pump pushes only half of the time, and the water in a long pipe would start and stop with every stroke. The cure was a closed vessel with air in its top, set just after the pump. Each stroke squeezes the air a little, and while the pump draws breath the air presses the water on, which gives "an even stream, without any intermission" (Farey p. 251).

Our hand pump, beam force pump and Boiler Feed Pump are all of this pushing kind. A real pump drew through a pipe with small holes at its foot, to keep weed and chips out. Ours needs none, because nothing in the game clogs a pipe.

## Why can't a boiler fill itself?

A boiler with hardly any pressure could take its water from a cistern standing above it. But the steam presses on the water in the boiler, and it presses back up the feed pipe too. The stronger the steam, the higher the cistern has to stand, and soon no building is tall enough. Then the water must be forced in.

The feed also has to be plentiful. Valves leak, and some water is carried away with the steam, so a feed pump was to be "capable of discharging twice the quantity of water that is consumed in the generation of steam" (Bourne p. 225).

The pressure is what divides our pumps. Some move a lot of water but can't push it in against steam, so they are good for filling a cold boiler or a tank. The others give little, and give it against full pressure.

## The hand pump

Our simplest pump needs no machine to drive it. It is modelled on the small fire engines that men worked by hand: two barrels stand side by side under one rocking lever, so one of them pushes while the other draws, and there is a grip at each end of the lever for a player.

::shape{file="pumps/manual-pump/machine-pipe-megablock-manualpump-proposed.json" views="iso" title="Our hand pump, two blocks wide and two high. One player stands at each grip, and the rods beside the pivot go down into the two barrels."}

It is slow, because all its power comes from your arms. A cold Cornish boiler will take about an hour and a half of one player's pumping, or an hour of two. When the boiler is hot, one player won't get any water into it. Two will just manage it at the lowest pressure the boiler works at, as long as neither lets go of the lever.

## The beam force pump

The next one runs from a wooden axle, so a windmill or the base game's water wheel can drive it. The axle turns a crank through two wooden gears, and the crank rocks a beam. The other end of the beam carries a heavy iron plunger on a chain.

::shape{file="pumps/mp-pump/machine-pipe-megablock-mppump-wood-runtime-proposed.json" views="west" selective="Frame/*,Gearing/*,Motion/*,Pump/Leather/*,Pump/BaseM/*,Pump/BaseE/*,Pump/ChestE0/*,Pump/ChestE1/*,Pump/ChestN0/*,Pump/ChestN1/*,Pump/ChestLid0/*,Pump/ChestLid1/*,Pump/ChestLid2/*,Pump/ChestLid3/*,Pump/BoxN0/*,Pump/BoxN1/*,Pump/BoxN2/*,Pump/BoxN3/*,Pump/BoxN4/*,Pump/BoxN5/*,Pump/BoxE0/*,Pump/BoxE1/*,Pump/BoxE2/*,Pump/BoxE3/*,Pump/BoxE4/*,Pump/BoxE5/*,Pump/BoxSD0/*,Pump/BoxSD1/*,Pump/BoxSW0/*,Pump/BoxSW1/*,Pump/BoxSW2/*,Pump/BoxSW3/*,Pump/BoxSE0/*,Pump/BoxSE1/*,Pump/BoxSE2/*,Pump/BoxSE3/*,Pump/BoxTopN/*,Pump/BoxTopS/*,Pump/BoxTopW/*,Pump/BoxTopE/*,Pump/StrapChestNWX/*,Pump/StrapChestNWZ/*,Pump/StrapChestNEX/*,Pump/StrapChestNEZ/*,Pump/StrapBoxNWX/*,Pump/StrapBoxNWZ/*,Pump/StrapBoxNEX/*,Pump/StrapBoxNEZ/*,Pump/StrapBoxSWX/*,Pump/StrapBoxSWZ/*,Pump/StrapBoxSEX/*,Pump/StrapBoxSEZ/*,Pump/Door0Gasket/*,Pump/Door0/*,Pump/Door0Bar/*,Pump/Door1Gasket/*,Pump/Door1/*,Pump/Door1Bar/*,Pump/PumpBolts/*,Suction/*,Delivery/*,Counter/*" title="The beam force pump from the side, with the staves of its barrel taken away. The gears are on the left, and on the right the plunger hangs from the beam on its chain."}

A chain can lift but not push, so the beam only raises the plunger. What presses the water out is the plunger's own weight as it sinks. This sets a limit no axle can change: when the water stands about five blocks above the pump, it holds the plunger up, and the beam rocks on over a slack chain. Nothing breaks, but nothing is pumped either. So it fills tanks and cold boilers, but can't feed a boiler under steam.

A larger pump with three barrels is planned for the iron shafts, but it isn't drawn in its final form yet.

## The Boiler Feed Pump

This one is made for pushing. A belt from an iron shaft turns the wheel on top, and a pin on each end of the wheel's axle works a thin plunger at the side of the column. A thin plunger moves little water, but the same force drives it in much harder. We took it from the catalogues of the 1880s, where such a pump had an iron column with the wheel above and one pump on its side. Ours has a pump on both sides.

::shape{file="pumps/boiler-feed-pump/machine-pipe-megablock-boilerfeedpump-proposed.json" views="iso" title="Our Boiler Feed Pump, one block of floor and two blocks high. The belt runs on the wheel at the top, and a rod goes down to a plunger on each side."}

It will feed a Cornish boiler at any pressure the boiler can work at, and several boilers from one line. It can't tell when they are full, though. A small brass handle opens a way back from the outlet to the inlet, and then the water only goes round.

## The pumps on the engine

A beam engine rocks anyway, so its makers hung the pumps it needed from the same beam. The [Watt engine](watt-engine.md) had one for the cold water of its [condenser](jet-condenser.md), and Farey gives its size as a twenty-fourth part of the cylinder (Farey p. 592). Another took some of the warmed water that came out of the condenser and forced it into the boiler.

Ours will have both. The cold-water pump is part of the engine. The feed pump will be a fitting you can add. It is much smaller, because a condenser takes over twenty times as much water as the boiler does. And the water it sends in is already warm, which saves a little coal. Both work only while the engine turns.

## Feeding a boiler with its own steam

The strangest way to feed a boiler has nothing in it that moves. Steam from the boiler is let through a narrow cone and comes out at about 500 metres a second. It meets cold water there and turns to water itself, but it keeps its speed, and the thin fast jet drives itself and the cold water into the very boiler the steam came from (Hawkins p. 206). This is the injector, invented by the Frenchman Henri Giffard.

![An injector in section. Steam comes in at the top and water at the bottom. They meet in the row of cones in the middle, and the jet goes to the boiler on the right. What doesn't get in runs out of the overflow below.](images/explained-pumps-injector-hawkins.jpg)

::shape{file="pumps/injector/machine-pipe-block-injector-sketch-proposed.json" views="iso" title="Our injector. The steam comes in at the top, the two arms go to the water and the boiler, and the brass pipe near the foot is the overflow."}

::shape{file="pumps/injector/item-injectortubes-brass-sketch-proposed.json" views="iso" title="The brass cones that go inside it, with the cap that closes the body and the overflow pipe."}

Hawkins calls it "not an economical device, but it is simple and convenient" (Hawkins p. 211). Little heat is lost, since the steam goes back into the boiler with the water (Hawkins p. 208). He would have every boiler fed in two ways, one of them an injector, in case the other fails (Hawkins p. 206).

Ours is planned with the same two weaknesses. It needs steam, so it can't fill a cold boiler. And it needs cool water to turn the steam back, the cooler the stronger the steam is. In return it needs neither a shaft nor a belt, and any of the weaker pumps can bring it its water.

## The pumps side by side

A Cornish boiler of ours is planned to boil away about a quarter of a litre a second under its hottest fire.

| Pump, as planned | Driven by | Water it gives | Into a boiler under steam |
|---|---|---|---|
| **Hand pump** | one or two players | 2 L/s, or 3 L/s with two | only with two players, at the lowest pressure |
| **Beam force pump** | a wooden axle | about 7 L/s | no |
| **Boiler Feed Pump** | a belt from an iron shaft | 1 to 3 L/s | yes |
| **Feed pump on the Watt engine** | the engine's beam | 0.6 L/s | yes |
| **Injector** | the boiler's steam | 0.2 to 0.4 L/s | yes |

## Picture credits

- Fig. 2: Farey, A Treatise on the Steam Engine, p. 249, [Library page](/library/treatiseonsteame01fareuoft/). Labelled for this site.
- Fig. 101: Hawkins, Maxims and Instructions for the Boiler Room, p. 207, [Library page](/library/maximsinstructio00hawk/).
- The two pumps: drawn for this site from Farey pp. 154-155 and 249-250.
- The game's pumps and injector: our drawings of the coming machines.
