---
title: Ore handling and burden
covers: ["iiex:ore-beddingfloor-*", "iiex:furnace-coldblasttop-*", "iiex:furnace-cupolatop-*", "iiex:burden", "iiex:furnace-chargepile"]
order: 1
---

A shaft furnace does not eat ore. It eats **burden**, which is crushed iron ore blended with crushed
limestone flux, and it eats fuel, and the two go into the shaft as separate layers. Burden is made in one
block, the Bedding Floor, and charged through the charging door of the furnace's top part. Where to find ore enough for a
furnace is in [[Ore seams]].

## Making burden

The Bedding Floor is a low bay where ore and crushed limestone are laid in beds and burden is dug from them. It has
no mechanical power port, so it can be built before any axle exists, and it is the only source of
[[Blast Burden]].

| Part | Takes | Holds |
|---|---|---|
| bed | crushed iron ore and crushed limestone, in layers | 1125 items |

Sneak plus right-click lays one item and sneak plus sprint plus right-click lays the stack in hand.
Right-click takes one item off the top layer, and sprint plus right-click takes a stack. The same
material as the top layer thickens it and another starts a new layer. Nothing is spent
until the bed is cut. Six laid items give one burden, so 57 crushed ore and 3 crushed limestone, a mix of 5% lime, dig
out as 10 burden; what lies under the last whole burden comes back as it was laid. A shovel digs it: the first dig cuts
the bed, and each dig takes up to 16 burden through every layer at the whole bed's ratio. A cut bed takes no more until it is dug out, and that refusal is
the only batch boundary the machine has, and it is what keeps two loads from averaging into each other.

The ore is crushed iron ore, and the crushed iron ores of Industrial Story and Expanded Matter are taken too.
With either of those two installed, vanilla's crushed iron is not taken: it comes from crushing metal there. Puddling
fettle is grid-crafted from the same crushed ores of the two mods, six for four, and from vanilla's crushed iron as
before. The flux
is crushed limestone and nothing else; quern lime is not flux. Crushing itself is vanilla's: a
pulverizer turns nuggets into crushed ore and limestone, chalk or marble into crushed limestone. Scrap iron bits are not
ore. Without those two mods they do not crush; with either of them they crush into vanilla's crushed iron, which the
floor refuses. They stay cupola charge, and go back round as cast iron. See [[Iron and its grades]].

## Grade

Burden carries one quality, its flux fraction, and the grade is stamped onto the items dug from
the bed so the furnace can report what it is being fed.

| Grade | Flux fraction of the batch |
|---|---|
| under-fluxed | up to 3% |
| standard | over 3%, up to 8% |
| over-fluxed | over 8% |

A bed at exactly 3% reads under-fluxed, and one at exactly 8% standard. About one part crushed limestone in twenty is standard. The
bedding floor's block info names the grade the bed would dig as before it is cut.

Fuel is not part of the grade. Fuel is charged as its own layers and metered at the raceway, so it
is not a quality the burden item carries. See [[Coke and fuel]].

## What the lime costs

A blast furnace fed burden off its lime runs colder, and one fed too little also loses iron to the slag. The cupola
does not. The furnace reads the band by the fuel that burns: over 3% up to 8% on charcoal, as the grades above, and
4.5% to 20% on coke, with a mixed fire between. A 5% bed is inside the band on both and costs nothing.

The cost starts at nothing at the edge of the band and grows by the square:

| Lime | Hearth heat lost | Iron lost to the slag |
|---|---|---|
| half the lower edge | 75 C | 7.5% |
| none | 300 C | 30% |
| twice the upper edge | 75 C | none |

Each limestone item over the upper edge also makes as much slag as three items of ore. The `Burden:` line on the blast
furnace's charging door grades the burden in the melting zone by the band of the fuel burning there, so 10% lime reads
standard on coke.

The heat is read from the burden in the melting zone, the iron from each load by its own grade. With no lime a
cold-blast furnace stays under the 1482 C it needs, and the burden hangs.

## Charging the shaft

The charging door is in the front of the top part, the [[Blast Furnace Top]] or the [[Cupola Top]]. Its lever lifts the
shutter; with the shutter up the player tips a full charging box into its tank and it drips, and with
the shutter down it holds its load and refuses a box. The
Cupola's door also takes metal and fuel from the hand, one a click. The tank holds 150 units and
drips 8 items per second into the column the furnace nominates. It holds one material at a time, which
is how a round is laid.

A shaft's charge is measured in bands. One band is 2 items, a block is 16 bands, so one block of
shaft holds 32 items of any material. Two rules do all the bookkeeping:

1. Fuel may be added to a column only above the last burden, never beneath it.
2. Each load fills the lowest columns first, so the stockline self-levels.

Charge appears in the shaft as Charge blocks, one per block of column height. They are windows onto
the furnace's own columns, not containers. Right-clicking one with an empty hand takes one band off
the top of that column, whichever window was clicked. Breaking one splices that block's units out of
the column and drops them, one stack per material and grade, which is the recovery route for a
chilled furnace whose cold charge sits at the bottom of the shaft out of reach of a take.

Adding charge by hand through the pile blocks is not implemented. A held stack does nothing.

## Step by step

1. Build a Bedding Floor from any burned-brick colour except fire and clinker, or from boards.
2. Lay crushed iron ore and crushed limestone on it, reading the grade off the block info until it says standard.
3. Dig the bed with a shovel and take the burden.
4. Build the furnace's top part on the shaft.
5. Lift the shutter with an empty hand at the door, fill the door with coke and let it drip until it is empty.
6. Fill it with burden and let that drip.
7. Repeat steps 5 and 6, coke under burden, round after round, until the shaft is full.

## What goes wrong

**The floor refuses a lay.** The bed is cut and still holds the previous batch. Dig it out first.

**The door takes nothing.** The top part has to be built and its shutter up, and the box has to be full; only the Cupola takes anything by hand, a piece of metal or fuel. A hopper over a firebox furnace, such as
the puddling furnace, takes nothing either: those machines have no charge columns, so
the hopper would hold its load for ever. Fireboxes are charged by clicking the bed directly.

**Burden laid on a burning furnace sits there cold.** A new layer with fuel in it catches and joins
the fire; burden on its own does not. Lay whole rounds and the case never arises.

**The furnace will not light on a deep heap down one side.** Ignition is positional: what the fire
waits for is a complete bottom course across the whole shaft, not a quantity of charge. The door's
lowest-column-first rule produces that on its own if the rounds are laid whole.

**A lean charge does not melt.** The share of coke in the charge sets how hot the furnace runs. See
[[Furnaces and heat]] for the numbers.

**Another ore mod's crushed ore is not accepted.** The floor knows vanilla's crushed iron ore and that of Industrial
Story and Expanded Matter. Crush hematite, limonite or magnetite for the bed. With Industrial Story, limonite is roasted
first: its nuggets do not crush to iron ore as they come.
