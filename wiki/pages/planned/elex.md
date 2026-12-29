---
public: true
planned: elex
order: 60
summary: "Shaft power turned into current: carried across country by wire, refining copper and melting steel without fuel."
---

# Electrical Expanded (elex)

**Status** Planned. Nothing is built yet: the machines and the way current behaves have a first design. Its power
figures were set on a smaller engine than the one now planned to drive it, so this page gives proportions, not
kilowatts. They are working numbers and may change.

**Where it comes** Last in the order, after siex and the [lighting and chemistry](lighting-chemistry.md) mod. It is
built on siex, whose great steam engine turns its generators. It does not require lighting and chemistry.

In iiex and siex power is a turning shaft, and a machine stands where the shaft can reach it. This mod turns that
power into current. A wire carries it across country, and it does two things no shaft can: it refines copper purer
than any furnace, and it melts steel with no fuel at all.

## Power and copper in the game today

| What the game does | What follows |
|---|---|
| Power is a windmill or a water wheel turning wooden axles | a machine stands in line with what drives it |
| There is no current and no wire to carry it | power cannot be sent anywhere a shaft does not go |
| Copper is one metal, whatever it was smelted from | nothing is gained by refining it |
| Sulfuric acid is cooked in a pot from water, saltpeter and sulfur | the one chemical this mod must have is already there |

## Two kinds of current

The mod keeps both currents of the period, and they are not two steps of one ladder. Each does something the other
cannot.

| | Direct current | Alternating current |
|---|---|---|
| Made by | the dynamo | the alternator |
| Over distance | sags with every length of wire | carries without loss of voltage |
| Voltage | what the dynamo makes, and no other | stepped up and down by a transformer |
| Best for | refining copper, batteries, a lit workshop beside the engine | long lines, lamps across a whole base, the arc furnace |
| What the player watches | the voltage at the far end | the frequency, which falls as the engine labours |

A rectifier turns alternating current into direct where it is used. Nothing turns direct current into alternating: a
player who builds a direct current plant and then wants distance builds a second generator.

## Making current

Both generators take the place of the flywheel on siex's Corliss engine, the mill engine at the top of its power
ladder, and no smaller engine turns one. An engine that drives a generator gives no shaft power, so a works that
electrifies an engine must turn its machines some other way.

How much of the engine's power becomes current depends on the wire in the coils:

| Coils wound with | Share of the engine's power | Which generators |
|---|---|---|
| Impure copper | about 20% | the dynamo only |
| Pure copper | about 80% | the dynamo and the alternator |

Block info shows the engine's power and the generator's side by side, so the loss is in plain sight.

### Starting from nothing

Pure copper is made with current, and good generators are made with pure copper. The way in is a poor dynamo:

1. Wind a dynamo with impure copper. It gives a fifth of what the engine puts in, enough for one refining cell.
2. Run that cell for the first pure copper.
3. Rebuild the dynamo with pure coils. The same engine now runs about four cells.
4. With pure copper coming in quantity, wind an alternator, and the long lines and the arc furnace open up.

The first dynamo is meant to be outgrown. Its whole job is to make the copper that replaces it.

## Wire and the grid

Wire is made from copper rod or plate, pulled through smaller and smaller dies on a machine turned by a shaft. It
runs on a shaft and not on current because the first cable has to exist before any current can be carried.

| Piece | What it does |
|---|---|
| Cable | runs along a wall, floor or ceiling; out and return in one block, so one line is a whole circuit |
| Heavy cable | for the generator and the largest machines |
| Inset cable and outlet | wiring hidden in walls and floors, with a tap for lamps and small loads |
| Power pole | carries lines in long spans, strung by clicking from pole to pole; two ordinary lines and one heavy |
| Transformer | raises the voltage for a long line and lowers it at the far end |
| Rectifier | alternating to direct, and a larger one for three-phase lines |
| Synchroniser | brings two alternators into step so they can share a load |
| Battery | stores direct current |

### What a direct line does

Every length of wire has a resistance. The further a machine is from the dynamo, and the more is drawn through the
line, the lower the voltage that reaches it. A machine whose voltage falls too low cuts out, and the rest keep
running. Impure copper resists more than pure, and a longer run more than a short one.

Current also heats the wire. A short surge does no harm. A line held over what it can carry grows hotter until it
melts, and the circuit is broken there. Heavier cable or purer copper is the cure, and a shorter line.

### What an alternating line does

An alternating line holds its voltage over any distance, which is why it is the backbone of a large base. What it has
instead is frequency. The generator turns with its engine, and as the load grows the engine slows and the frequency
falls with it. A rectifier works only within a band of frequency, so an engine that is labouring loses its direct
current side first, as a warning, before it stops.

Two alternators cannot simply be joined. They must turn at the same speed and in step, which the player brings about
at the synchroniser. Once they are locked the whole grid is one.

The limit on any grid is the engine. Ask for more than it has and it stalls, and everything on its line goes dark
together.

## Refining copper

elex holds the electric age's part of copper. There are two machines.

**The converter.** Copper matte, the rich melt of copper, iron and sulfur that a copper furnace makes, is blown with
air. It is not a new vessel but siex's Bessemer converter, worked on copper. The player charges it and blows out the
iron, tilts it a little to skim off the slag, blows again to drive off the sulfur, and tilts it fully to pour. What
comes out is converter copper, about 98% pure: fit for wire, with a high resistance.

**The refining cell.** One plain block, fed with direct current. A plate of impure copper hangs in a bath of acid;
the current takes the copper off it and lays it down again, pure, on the other side. One plate goes in and one plate
comes out.

* The bath is filled once, by bucket, with the game's own sulfuric acid. The acid is not used up by the work, so it
  asks only for a small top-up now and then.
* The dirt left behind holds the gold and silver that were in the copper. Winning them is this mod's part too, and
  how is not designed.

## The arc furnace

The arc furnace is the end of the line. Three thick carbon rods, one to each phase of a three-phase supply, come down
onto a charge in a lined bath, and the arc between them melts it. There is no coke, no blast and no hot blast stove.
It pays for that in current: by the working proportions a furnace takes three alternators, on three engines, locked
together by a synchroniser. That power station is the largest thing in the whole family to build.

The furnace is as hot as the power that reaches it. When the voltage sags or the frequency falls the arc cools, and a
charge that was melting stops.

### Electrodes

The rods burn away as the furnace works, and the player fits new ones by hand.

| Electrode | Made from | How it wears |
|---|---|---|
| Carbon | coke or charcoal | fast |
| Graphite | petroleum coke and coal-tar pitch, both from the lighting and chemistry mod | slowly |

That is the only difference between them. A furnace on carbon electrodes makes everything a furnace on graphite does,
and carbon is what the first arc furnaces ran on.

### What it makes

* **High-speed steel.** A tool steel that stays hard when it is hot and needs no tempering, the top of the family's
  tool metals. Nothing else can make it. The furnace melts clean steel from siex's open hearth, since Bessemer steel
  carries too much nitrogen, and tungsten and chromium are added in the ladle: about 18% and 4% of the metal. Their
  ores, wolframite and chromite, are both in the game.
* **Scrap and iron ore without coke.** The furnace also melts down scrap, and can smelt ore directly. Both are other
  ways to do what the family's furnaces already do. The metal that goes in is the metal that comes out, with no
  bonus.

## Electric light

A bulb burns on either current. A dynamo can light the shop it stands in from the first day; lighting a village takes
the alternating line.

## What it leaves alone

* The iron and steel line. Nothing in iiex or siex needs current, and a player who stops at siex has a finished game.
* The game's windmills, water wheels and axles, and iiex's [shafting](../iiex/mechanics/shaft-power.md).
* Early copper, bronze and brass, which are the early-game mod's, and the coal-fired copper furnace, which is the
  [non-ferrous](non-ferrous.md) mod's.
* Gas and kerosene lamps, which are the lighting and chemistry mod's.

## With and without it

The mod is optional, and nothing in the family waits for it. Without it, power goes by shaft, copper is the game's
copper, and tools stop short of high-speed steel.

Lighting and chemistry makes it better and is not needed: with it the arc furnace burns graphite electrodes in place
of carbon ones. The acid comes from the game in either case, and sulfur is not needed at all, since copper ore brings
its own.

## Not settled yet

* The power of a generator, a cell and the arc furnace in kilowatts, now that the engine is far larger than the one
  they were worked out on.
* Which copper counts as impure copper. If the game's own copper will do for the first coils and cables, a player can
  start at once; if not, the converter must be built first.
* Whether the mod needs the non-ferrous mod for the matte its converter blows.
* Whether the arc furnace can run slowly on a weaker or a direct supply, before there are three alternators.
* Whether three-phase current comes from one alternator, from three held in step, or from either.
* What happens to the machines on a shaft when its engine is turned over to a generator, and whether an impure dynamo
  is rebuilt where it stands or taken down.
* How long an electrode lasts, and by how much graphite is the better.
* How tungsten is won from its ore.
* Whether the arc furnace smelts copper ore as well.
* How much acid a cell takes, and how much is topped up.
* What becomes of a cable laid in a ring, and how the heat of a long line is counted.
* Whether the cores of transformers and alternators are plain iron or silicon steel.
* Whether batteries are lead and acid, dry cells, or both.
* How the player is shown the frequency, and what the synchroniser looks like in the hand.
