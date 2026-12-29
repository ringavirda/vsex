---
public: true
planned: water
order: 10
summary: "Water is counted: a lake holds so much, a stream carries so much a second, and what is taken is gone."
---

# Water mechanics

**Status** Planned. Nothing is built yet: the design is settled in its main lines, and its rates and figures are
still being worked out. The figures on this page are the current working numbers and may change.

**Where it comes** After Iron Industry (iiex) and the early-game mod, beside the [thermal mechanics](thermal.md)
mod, and before Industrial Homestead and siex. It requires iiex. No other mod of the family requires it.

In the game today water is a block that never runs out. A bucket poured out makes a new source, and a source next to
two or three others heals any hole taken from it. Rapid water exists as a second kind of water, placed on mountain
sides by world generation, so that a water wheel cannot be run from a bucket. This mod removes the cause of both:
water is counted. A lake holds so much water, a stream carries so much a second, and what is taken from one is no
longer there.

## Water in the game today

| What the game does | What follows |
|---|---|
| A source block is full water; flowing water runs 6 blocks from it and drains when it is no longer fed | a single source feeds a stream for ever |
| Filling a bucket never changes the block it fills from | a pond is never emptied by taking water from it |
| A full 10 L bucket poured out places a source block | water is made from nothing |
| A water wheel needs rapid water, which only world generation places | power from water depends on finding a rapid, not on building anything |
| Rain makes no water, nothing evaporates, the sea level is fixed | a pond stands at the level it was generated at |
| Only the top block of water freezes, one block deep | ice is the same in a mild frost and a polar winter |

## Bodies of water

A block of water is a cubic metre, 1,000 L. A connected stretch of still water is one body, with a volume in litres
and a level. Taking water out lowers the level; pouring water in raises it. A body is a pond, a lake or a level
stretch of a stream between two drops.

The level is shown with the game's own seven water heights, so a body steps down a seventh of a block at a time,
143 L in every block of its surface, and swimming, boats and farmland read it as they always have. A drawn surface
shows the part of a seventh between two steps, so a level that is falling slowly is seen to fall. A lake with 10,000
blocks of surface drops one seventh for every 1,430,000 L taken from it.

No player makes water. A bucket carries the water it took and no more, and pouring it back puts that water back.

## Where water comes from

* **Springs.** A spring gives water without end, at a rate set by how wet the climate is. It gives only while the
  water around it stands below the spring's own height: a dam below a spring backs the water up to the dam's lowest
  point and spills the rest, and a wall built over a spring holds nothing more. The springs are the water sources
  world generation already places on hillsides.
* **Rain.** Rain falls into a body and raises it, by an amount set by the climate. A pond fed by rain alone is a
  small store: a wheel run from one drains it in a few days.
* **The sea.** Salt water keeps the game's rules and never runs out. A pit dug below sea level and opened to the sea
  floods without end.
* **Very large lakes.** A fresh lake of more than 250,000 blocks of water is treated as endless, like the sea. The
  size is a server setting.

## Where water goes

* **Into the ground.** Water standing on soil soaks in, at a rate set by what the soil is. On rock it stands. A
  little water poured on flat earth spreads, soaks and is gone; on bare rock it lies as a shallow pool.
* **Ground water.** The ground holds water as a store with a level of its own, near the surface in wet country and
  deep in dry country. Water that soaks in raises it. A pit dug in soil below that level slowly fills from its
  walls, faster the deeper it goes below it. A pit dug in rock stays dry. Dumping a great deal of water into one
  place raises the ground water there, and it spreads slowly to the ground around. The store is finite: a pit
  that fills from the ground lowers it.
* **Small ponds.** A generated pond in dry ground soaks away; in wet ground it stays. Many small ponds are what
  swampy country looks like.
* **Puddles.** Rain gathers into puddles in scattered patches, drawn as a water surface on the blocks, not as water
  blocks. On earth they soak away after the rain stops; in a hollow of rock they stay.

## Moving water

Water that has settled is held as bodies and their levels. Only where water is running onto dry ground is it worked
out block by block: it fills the lowest open block first, as fast as the water arriving can fill it.

* **A breach.** Breaking the side of a lake opens a gap. The lake drains through it until its level falls to the
  floor of the gap. Below, the water spreads downhill, soaks into the ground it wets, and fills hollows, which
  become new bodies with their own levels.
* **Streams.** A stream is a chain of level stretches and the drops between them. A stream in steady flow is held
  as one run with one flow, and its depth follows from that flow. The water in a channel is counted like any other.
* **Away from the player.** Water keeps its accounts when its chunks are not loaded. A lake breached and left is
  an empty bed when the player returns. Water that a breach sends into unloaded ground reaches a body there if it
  ends in one, and otherwise soaks away.

## Water power

A water wheel is driven by a flow of water and the height it falls, taken from a body that the flow can empty. Rapid
water is not needed. A player dams a spring or a stream, cuts a channel from the overflow, and sets the wheel where
the channel drops. The more water runs and the further it falls, the more power the wheel gives.

Working figures for one wheel stream, 490 L/s, the flow of a breast wheel a block wide:

| | |
|---|---|
| Water in a game day of 48 minutes | 1,411,200 L |
| A 2,000 block pond with no spring, under one stream | empty in about 1.4 game days |
| A 250,000 block lake under one stream | about 177 game days |
| Rain area that would feed one stream | about 606,000 blocks, larger than any lake that is not already endless |
| Water power on a 3 m fall, and the wheel's shaft power | 14.4 kW and 11.0 kW |

A wheel on a pond with nothing feeding it therefore runs a day or two and stops. A wheel that runs for good needs a
spring, or a stream a dam holds back.

Engines can pump water up into a raised reservoir and let it down through a wheel later. This stores power, but
never makes it: lifting water costs more than the wheel gets back on the way down.

## Ice

Ice is the frozen top of its body and part of its water. It thickens with the cold, by the physical law of ice
growth, rather than stopping at one block: a long, hard winter makes ice that has to be cut through to reach the
water, and any body freezes solid to its bed given a cold long enough. Ice that melts or is broken gives back the
water that froze, and no more.

Working figures, counting a game day of cold as a day: a winter a quarter of the game year long gives about 58 cm
of ice at -10 C and about 81 cm at -20 C. Ice a whole block deep takes a polar cold. Snow lying on the ice slows its
growth.

Running water freezes only in a far harder cold than still water: a wheel stream does not freeze in any race a player
builds, while a trickle can freeze within a short run. A race whose sluice is shut is still water and freezes like a
pond.

Ice at an intake or under a wheel passes no water. An intake set below the ice draws from the water under it. A pipe
full of water that freezes cracks, as it already does in the pipe network.

## What it adds

* **Irrigation canals.** Canals that carry water to fields, filled by hand, by a channel from a body of water, or
  from an open pipe.
* **Sprinklers.** Heads on small pipe, set on the floor or the ceiling, fed from a raised tank or a pump. A head wets the
  farmland within 3 blocks for as long as its pipe has water. A wound clock on one valve opens and shuts the whole run at
  set intervals.
* **Sinks.** Fixtures that draw water from the pipe network inside a house.
* **Flooding.** Mines and pits below the water flood, and are drained by pumps. Flooding moves into this mod and
  runs on its ground water.

## What it leaves alone

* World generation. The mod places no rivers and changes no terrain. Its streams are the ones a spring, an overflow
  or a breach makes. When the game adds rivers of its own, the mod is to follow them.
* The sea and salt water.
* Tides. There are none: the sea is water that never changes.

## With and without it

The mod is optional. The breast wheel, the pipe network's intake and flooding each work without it: the wheel runs
on rapid water as it does now, and an intake draws on a store of its own. With the mod installed, the same blocks
draw on counted water instead. The mod needs iiex, for its pumps and for the machinery its fixtures are made on.

## Not settled yet

* The time scale for springs, rain and wheels, and the rate of a spring in each climate.
* How fast each kind of ground soaks water, and the numbers behind the ground water store.
* Reeds, fish and the rest of what lives in water, which the game ties to full source blocks.
* What a 10 L bucket does when poured on the ground or into a body.
* The names and classes of bodies of water.
* How a body that runs past the loaded chunks is counted, and what the whole system costs a server.
* A breach into caves, ice left over a level that falls under it, and a lake drained on a server against its
  owner's will.
* Worlds with other water mods, and the game's own rivers when they arrive.
* The irrigation canal's block and its fall.
* How the rules for puddles gather them, and whether puddles are kept outside loaded chunks.
* What still makes water: a deep well, a broken tank.
* The block that shows ice in sevenths, and the temperature a spring issues at.
