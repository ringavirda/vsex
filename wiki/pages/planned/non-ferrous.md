---
public: true
planned: non-ferrous
order: 35
summary: "The steam age's bulk copper, the mixed ores it is made from, and the washing machines that dress them."
---

# Non-ferrous metals

**Status** Planned. Nothing is built yet. What the mod holds is settled: the steam age's bulk copper, the mixed ores
it is made from, and the washing machines that dress them. How each of these works is still a proposal, and the
figures on this page are working numbers that may change.

**Where it comes** At the same stage as [Industrial Homestead](homestead.md), after the [early-game](early-game.md),
[water](water.md) and [thermal](thermal.md) mods and before [siex](siex.md). It requires Iron Industry (iiex), and
iiex does not require it.

In the game today copper is a metal of the first hours. A few surface nuggets and a pocket of malachite see a player
through to bronze, and after iron it is hardly used again. Real copper went the other way: the easy ore near the
surface was the small part, and the great mines worked the sulfides below it with steam engines, washing floors and
coal furnaces. This mod is that second half: ore that is plentiful and hard to work, and the machines that make it
pay.

## Which mod makes which metal

Metals other than iron are divided among three mods by the age of the method, not by the metal.

| Age | Mod | What it makes |
|---|---|---|
| Before iron industry | [early-game](early-game.md) | copper from shallow ore, the bronzes, brass, lead, silver, zinc and mercury |
| Steam | non-ferrous | copper in bulk from deep ore; washed lead and zinc ore |
| Electric | [elex](elex.md) | copper blown in a converter, pure copper, and the gold and silver left behind in refining it |

iiex and siex keep to iron and steel.

## Ore in the game today

| What the game does | What follows |
|---|---|
| A deposit holds one metal | a mine gives one thing, and rock is the only waste |
| Its copper ores are native copper and malachite | both melt to copper in a crucible; there is no copper sulfide, the ore most copper has come from |
| A deposit is the same at the top and the bottom | digging deeper finds nothing different |
| Ore is broken with a hammer and melted | nothing is washed, and no machine helps |
| Copper has few uses after iron | there is no reason to make a great deal of it |

## Mixed ore

Proposed. The mod adds two kinds of ore body, each with a sign at the surface, a small weathered part near it, and a
larger part below the ground water where several minerals lie together.

| Body | At the surface | Shallow | Deep |
|---|---|---|---|
| Copper body | a rusty cap, a green stain | malachite and a little native copper | the richest copper ore at the water line, then copper pyrites with iron pyrites, and streaks of an ore that carries arsenic |
| Lead-zinc vein | a pale crust | galena and zinc blende | galena, which carries silver, and zinc blende, in fluorite, barite and calcite |

The copper body is wider than it is deep. The vein is a few blocks thick and runs steeply down from where it shows.
The rusty cap over copper is iron ore itself, and can be mined as such.

A block of deep ore drops one mixed ore, and its block info names the minerals in it and their shares. The pick does
not sort them. Water does.

A body is sized by what real ones hold beside a real iron field: working figures are about 16,000 units of copper in
one copper body, 160 ingots, and about 49,000 units of lead and 8,000 of zinc in one vein. The deep part starts at
the ground water, so it has to be drained while it is mined.

The bodies appear beside the game's own deposits, in ground not yet generated. With the early-game mod installed,
its setting for the world decides whether the old deposits stay, and it adds bodies of its own.

## The washing floor

Proposed, and first in the order: washing comes before the copper furnace, which is fed by it.

Crushed ore is a mix of heavy grains and light ones. Shaken in water, the heavy settle first and the rock is carried
off. Two machines do this in bulk. Both stand on iiex's iron shafting, both want water, and both hand their products
on by chute.

### The jig

The jig takes ore from the crusher. Two pistons, 120 strokes a minute, pulse water up through a bed of ore lying on
a sieve, and the heavy grains work their way down into one of two boxes underneath.

* The heavier mineral gathers in the first box, the lighter in the second. A slide on each lets it out.
* Rock goes over the end and drops as gravel, taking about a tenth of the metal with it.
* A third of the ore is too fine to jig. It washes into a box of its own, for the next machine.

A box whose slide is left shut fills, and then its mineral goes over the end with the rock.

### The round buddle

The buddle takes the jig's fines. It is a low, wide cone set in a pit, 7 blocks across, with arms turning over it
that spread the fines in a thin film of water. Heavy grains settle near the middle, light ones further out, sand at
the rim.

The player works it at two points. As the deposit rises he plugs the rows of holes in its tail board, so the water
leaves above it; plugged too low, the ore washes away. And when it is full he digs it out with a shovel, ring by
ring: the inner ring is the heavy mineral, the next the lighter one or a mixture to be fed again, and the outer ring
is sand.

Working figures for one of each, at full speed and with all the water they need:

| | Jig | Round buddle |
|---|---|---|
| Takes, in a game hour | 12 pieces of crushed ore | 10 pieces of fines |
| Water | 0.91 L/s | 10 L/s |
| Power at the shaft | 0.23 kW | 0.20 kW |
| Holds | a stack in each box | 250 pieces, about 25 game hours of feed |

Both are light work beside the crusher: iiex's breast wheel gives 11 kW on one stream. Less water or a slower shaft
gives a slower machine. Water can come from a stream, a pond, the tail race of a water wheel or a pump. The floor
falls from one machine to the next, so that nothing has to be lifted, and a hillside saves the digging.

### What washing gives

| Ore | Heavier product | Lighter product | Left over |
|---|---|---|---|
| deep copper ore | copper concentrate, its pyrites still in it | - | gravel and sand |
| deep lead-zinc ore | galena | zinc blende | gravel and sand |
| any ore of a single mineral | itself, unchanged | - | - |

Water sorts by weight and by nothing else. Copper pyrites, iron pyrites and zinc blende weigh almost the same, and
no washing floor parts them; that is left to the furnace.

## Copper by the Welsh process

Proposed. From about 1700 to the 1880s the copper works around Swansea smelted by one method. It used one kind of
furnace over and over, burning coal and no charcoal: the reverberatory, with a fire at one end, a low roof, and a
shallow hearth the flame is drawn across to a tall stack. The coal never touches the metal. iiex's puddling furnace
is of the same family.

The mod's copper furnace has a hearth of its own for roasting, and then takes the copper through four stages:

| Stage | What is done | What comes out |
|---|---|---|
| Roasting the ore | the concentrate lies in the flame until its sulfur has burned off | roasted concentrate |
| 1. Coarse metal | it is melted | matte, about a third copper, and slag |
| 2. White metal | the matte is roasted and melted again | matte, about three quarters copper, and slag |
| 3. Blister copper | air is drawn over the melt until the last sulfur leaves | raw copper, holding the ore's gold and silver |
| 4. Poling | green wood poles are stirred into the melt | the game's own copper |

A player with a few ingots to make has quicker ways; this one is for a mine that brings up copper by the cartload.

The sulfur is lost up the stack. Catching it to make acid belongs to the [lighting and
chemistry](lighting-chemistry.md) mod. The gold and silver stay in the copper: only electric refining, in elex, wins
them.

The furnace has a second use. Copper alloys mixed wrong become waste metal, and it melts them down and gives back
their copper.

## Lead, zinc and silver

The vein's galena smelts to lead in the crucible as it does now. Its silver needs the cupellation hearth of the
early-game mod, and its block info says so.

Zinc blende goes to that mod's retort furnace, which distils it to zinc for brass. The retort furnace, brass and
mercury are the early-game mod's, not this one's.

## What it leaves alone

* The easy copper. The game's deposits, the pan and the crucible still give a player his first metal.
* Hand work. The early-game mod's hand washing stays; the machines do the same work faster.
* The mining tiers. Each ore needs the pick that the game's ore of the same metal needs.
* Iron ore. iiex's iron ore was roasted, not washed, and comes off the washing floor as it went in.
* Converters and pure copper. Blowing matte to copper in minutes came late in the century, and waits for elex.

## With and without it

The mod is optional. Without it, iiex runs on the game's own copper and brass, and uses brass only for the bushes
its shafts turn in. With it, the same shafting, crusher, chutes and pumps that serve an iron works serve a copper
works as well.

Without the early-game mod the bodies' shallow parts hold the game's own ores, melted as the game melts them. With
it they hold the weathered ores its furnaces are made for, and its shaft furnace can smelt the first of the deep
ore, on charcoal and in small lots. This mod's furnace is the bulk way.

## Not settled yet

* What the copper is for. The mods that would use it in quantity are planned for later, and how many bodies a world
  holds waits on them.
* The depth of the bodies and the distance between them.
* What takes the vein's zinc blende when the early-game mod, whose retort furnace distils it, is not installed.
* Everything about the copper furnace's size: its charge, its fuel, its hours, the height of its stack.
* Whether the furnace runs on its stack alone or under a blast.
* Whether the Welsh process is four stages, or keeps the further ones some works used.
* Copper slag: how much there is, and what it is good for.
* Whether melting waste metal is a stage of the same furnace or a separate way of working it.
* Nickel ore, which may come later or not at all.
