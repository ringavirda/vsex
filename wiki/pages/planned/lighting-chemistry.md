---
public: true
planned: lighting-chemistry
order: 50
summary: "Coal gas, tar and ammonia from coal baked in a closed vessel, and lamp oil from a well."
---

# Lighting and chemistry

**Status** Planned. Nothing is built yet: what the mod holds is settled, and its machines have a first design with
few figures. Where this page gives no number, there is none yet.

**Where it comes** After Iron Industry (iiex) and siex, and before [elex](elex.md), the last mod of the order. It
requires iiex. No other mod of the family requires it, though two of them gain something from it.

The iron works of this family burn coal for its heat and let everything else in it go up the chimney. This mod is the
industry that caught it. Coal baked in a closed vessel gives a gas that burns with a bright flame, a black tar, a
liquor full of ammonia, and coke. Beside it stands the other source of lamp light, oil from a well.

## Light and chemicals in the game today

| What the game does | What follows |
|---|---|
| A lantern is a metal plate, some nails, two clear quartz or glass slabs and a candle, and it burns for ever | light is paid for once and never thought of again |
| A small lantern gives light 18, a large one 20, and a chandelier with eight candles 24, the most a block can give | no lamp can win by being brighter |
| Sulfuric acid is cooked in a pot from 1 L of water, 1 saltpeter and 2 powdered sulfur | a little acid needs no industry |
| Sulfur and saltpeter are mined | neither has to be made from coal |
| Tar is an item, and nothing makes it | it has a name and no use |

A gas lamp therefore cannot be sold on brightness, and it does not take the lantern away. What it offers is one
works, one main and a whole street, yard or shop floor lit from it, in place of lanterns made and hung one at a time.
The early-game mod plans lanterns that burn fuel, beginning with fat and candles. Gas and kerosene join that same
system as two more fuels.

## The gasworks

The gasworks is a large structure, and the centre of the mod. Its heart is the retort house: a row of closed vessels
of fireclay or cast iron, heated from outside by a coke fire. Coal is sealed in with no air. It cannot burn, so it
comes apart, and leaves four things:

| Product | Where it is caught | What it is for |
|---|---|---|
| Town gas | led off from the retorts, cooled and cleaned | lamps first, then cooking and heating |
| Coal tar | settles in the gas main as the gas cools | tarring roofs and boats, burning under the retorts, or the still |
| Ammoniacal liquor | washed out of the gas | ammonia |
| Coke | raked out of the retort when the charge is done | any fire that burns coke, the works' own included |

The piece that marks a gasworks is the hydraulic main, a trough of water that the pipe from every retort dips into.
The water seals each retort from the others, and the tar drops out of the hot gas into it.

### Working it

The player charges the retorts with coal, seals them, keeps the coke fire under them, and rakes out the coke at the
end. The choice the player has is how to bake. A hotter and longer bake drives off more gas and leaves less tar, and
a gentler one the other way about.

### Two halves

The works can be run cheaply or thoroughly.

* **The simple works** makes gas and coke. Its gas is not washed, so it gives no liquor. Its tar is burned under the
  retorts or brushed on roofs and boats, which is what real gasworks did when the tar would not sell.
* **The recovery plant** adds a gas washer, which takes the ammoniacal liquor out of the gas, and a still for the
  tar.

### Three ways with coal

The family has three machines that take the gas out of coal, and they differ in what becomes of it.

| Machine | Mod | What becomes of the gas and tar |
|---|---|---|
| [Coke oven](../iiex/design/explained/machines/coke-oven.md) | iiex | burned inside the oven for its own heat; the oven gives coke and nothing else |
| Gas producer | siex | a lean fuel gas for the open hearth, with no tar to collect |
| Gasworks | this mod | all of it caught |

The coke oven stays as it is: it was the cheap oven because it burned what it drove off.

## Gas light

Gas runs from the works to the lamps through [pipes](../iiex/mechanics/pipe-networks.md), with mains along the street
and branches into the houses.

* **The gas lamp** is a fixture on the pipe. It takes gas and gives light while the gas lasts. A lamp that is out
  shows it, and its block info says why: no gas, no pressure, or a shut valve.
* **The gasholder** stores the gas. A retort house bakes at a steady rate, while everyone lights up at dusk, so the
  holder fills through the day and empties through the evening. It is the great iron bell of the period, rising and
  falling in its frame, and it keeps the lamps lit while the works stands idle.

There were two kinds of burner in the period. The open flame served most of the century. The incandescent mantle of
1885 put a fine mesh over the flame, which glowed far brighter than the flame itself. Whether the mod has both is
open.

## Oil

The second source of light needs no coal. An oil well is a derrick built over a reservoir in the ground.

* **Finding it.** A reservoir is placed by world generation and is found by prospecting.
* **Lifting it.** The crude is raised by the family's own pumps. How deep a well can be worked depends on the pump: a
  better pump reaches a deeper reservoir.
* **Running dry.** A reservoir holds so much oil and does not fill again. A player can empty it for good.

Crude is no use as it comes up. It is boiled apart in the still.

## The still

A still is one machine for both raw materials. It heats a liquid, and the parts of it boil off one after another, the
lightest first; each is cooled back to a liquid and drawn off apart. What never boils stays in the bottom. The boiler
and the steam condenser of iiex already do the simplest case of this, with water and steam.

The still's height is the number of parts it can split a charge into. A short pot takes off one or two; a tall column
takes off the full set. It works a charge at a time, of crude or of coal tar.

| From crude oil | What it is for |
|---|---|
| Naphtha, the light part | the dye works |
| Kerosene, the middle part | kerosene lanterns, carried by hand, where the gas lamp is fixed to its pipe |
| Lubricating oil, the heavy part | nothing yet: no machine of the family takes oil |
| Petroleum coke, what is left | the better electrodes of elex's arc furnace; it is not a furnace fuel |

| From coal tar | What it is for |
|---|---|
| Naphtha and benzene, the light parts | the dye works |
| Creosote | its use is not designed yet |
| Pitch, what is left | the binder of the same electrodes |

Each liquid needs a pipe of its own, since a pipe carries one thing at a time. A tall still therefore has a pipe and
a condenser for every part it takes off.

## The chemist's bench

The bench, or vat, is one small block rather than a building. What it does is set by what is put in it, as the
still's work is, and five kinds of work are planned for it:

* making acid;
* nitration, the step from acid and benzene towards dyes;
* reduction, the step after it;
* dyeing, with the aniline colours that were first made from coal tar in 1856;
* washing kerosene with acid, so that it burns clean.

This is the reason gas, tar, oil and the bench are one mod. The dyes begin with the tar of the gasworks, take their
acid from the bench and their light oils from the still.

In the period acid was made by burning sulfur with saltpeter over water, the same two minerals the game's recipe
uses.

## What other mods gain

| Mod | What it gains | Without this mod |
|---|---|---|
| [Thermal mechanics](thermal.md) | ammonia, for a refrigerating machine driven by heat; the charge goes round and round, and is topped up only for what leaks | cooling with ice cut in winter |
| [elex](elex.md) | graphite electrodes for its arc furnace, from petroleum coke and pitch together | carbon electrodes made from coke or charcoal, which burn away faster |

Graphite takes both halves of the mod, a gasworks for the pitch and an oil well for the coke. Neither gives an
electrode alone.

## What it leaves alone

* The iron and steel line. Nothing in iiex or siex needs gas light, oil, tar or acid.
* The game's lanterns and candles. Gas is never the only way to have light.
* Sulfur and saltpeter, which go on being mined.
* Electric light, which is elex's.
* Heating a house. A gas fire is a use of the gas, but how a room warms is the thermal mod's.

## With and without it

The mod is optional. Without it coal is burned or coked as it is now, light comes from candles and lanterns, and acid
from the cooking pot. The refrigerating machine is the one thing in another mod that waits for it; elex runs without
it, on electrodes that wear out sooner.

With it, a town can be lit from one works. The price is that the works must be fed: a lantern hung on a wall asks for
nothing, and a gas lamp asks for coal in the retorts.

## Not settled yet

* Every rate: gas, tar and coke from a load of coal, how much gas a lamp burns, and how long a holder keeps a street
  lit.
* How bright a gas lamp is and how far it reaches, and whether open flame and mantle are two steps or one.
* Whether a lamp burns gas all the time or only when lit.
* Whether the retort house is one structure or a row of retorts built one by one.
* Whether tar and liquor run in pipes or are carried in buckets.
* What happens when a gas main is joined by mistake to a steam or air pipe, and whether a gas leak poisons. Town gas
  is a deadly gas, ammonia is a dangerous one, and the family has no rules yet for either.
* How an oil field shows how much is left in it, and what becomes of a derrick on a dry well.
* Whether oil and the gasworks belong in the one mod for good.
* A use for lubricating oil.
* Which acids besides sulfuric are made, and how acid passes between buckets and pipes.
* Whether the bench only adds to the game's acid recipe, or takes its place.
* Whether any sulfur is won from the gas, when it can be mined.
