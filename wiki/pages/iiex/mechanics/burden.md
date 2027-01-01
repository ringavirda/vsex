---
title: Ore handling and burden
covers: ["iiex:ore-beddingfloor-*", "iiex:furnace-coldblasttop-*", "iiex:furnace-cupolatop-*", "iiex:burden", "iiex:furnace-chargepile"]
order: 1
---

You can't put raw ore in a blast furnace. The furnace takes **burden**, a mixture of crushed iron ore and crushed limestone, and it takes fuel. You charge the two in separate layers. You make burden on a Bedding Floor and tip it in through the charging door in the top of the furnace. To find enough ore for a furnace, see [[Ore seams]].

## Making burden

The Bedding Floor is a low, open box. You lay ore and crushed limestone on it in layers and then dig burden out of them. It needs no axle or shaft, so you can build it before any other machine, and it's the only way to get [[Blast Burden]].

| What you lay | How much fits |
|---|---|
| crushed iron ore and crushed limestone, in layers | 1125 items |

**Lay the layers.** Sneak and right click with an item to lay one piece. If you hold sprint as well, you lay the whole stack. More of the same material makes the top layer thicker, and a different one starts a new layer.

**Take some back.** Right click with an empty hand to take one item off the top. Hold sprint as well to take a stack. You don't use anything up until you start digging.

**Dig it with a shovel.** Hold left click. Each dig takes up to 16 burden. It cuts through every layer, so each dig has the same mix as the whole bed. Six items you laid give one burden. For example, 57 crushed ore and 3 crushed limestone, which is a mix of 5% lime, give 10 burden. If there are too few items left for a whole burden, you get them back as you laid them.

Once you start digging, you can't lay anything new until the bed is empty. This way two beds never get mixed.

### Which ore and which lime

You need crushed iron ore. You get it by putting iron ore nuggets, or the lumps from an ore seam, through the vanilla pulverizer. The floor also takes the crushed iron ores of Industrial Story and Expanded Matter. If you play with either of those two mods, you can't use vanilla's crushed iron here, because there you get it by crushing metal and not ore. Crushed ironstone and crushed massive hematite from the seams still work.

You can also make puddling fettle, which protects the bed of the puddling furnace, from crushed iron. Six pieces of vanilla's crushed iron make four, and so do six of the crushed iron ores of those two mods. The crushed ore from the seams doesn't work for this.

The lime has to be crushed limestone, which you get from limestone, chalk or marble in the pulverizer. Quern lime doesn't work.

Scrap iron bits aren't ore. Without those two mods you can't crush them. With either of them, they crush into vanilla's crushed iron, which the floor refuses. Melt scrap in the cupola instead, and you get cast iron. See [[Iron and its grades]].

## Grade

The grade of burden tells you how much lime is in it. The burden keeps its grade when you dig it out, so the furnace can tell you what you're charging. The game calls the lime flux.

| Grade | Share of lime in the bed |
|---|---|
| under-fluxed | up to 3% |
| standard | over 3%, up to 8% |
| over-fluxed | over 8% |

At exactly 3% the bed is still under-fluxed, and at exactly 8% it's standard. One part of crushed limestone in twenty is about right. Before you start digging, the block info of the bedding floor tells you which grade you'll get.

Fuel has nothing to do with the grade, because you charge it separately. See [[Coke and fuel]].

## What happens with too much or too little lime

If your burden is outside the right range, the blast furnace runs colder. With too little lime, you also lose iron to the slag.

The right range depends on the fuel. On charcoal it's over 3% and up to 8%, the same as the standard grade. On coke it's 4.5% to 20%. If you burn both at once, it's somewhere between. A bed with 5% is right for both.

Just outside the range you lose very little, but the loss grows quickly:

| Lime | Hearth heat lost | Iron lost to the slag |
|---|---|---|
| half the lower edge | 75 C | 7.5% |
| none | 300 C | 30% |
| twice the upper edge | 75 C | none |

Each limestone item over the upper limit also makes as much slag as three items of ore. The `Burden:` line on the blast furnace's charging door judges the burden by the fuel that's burning, so 10% lime shows as standard on coke.

If you charge burden with no lime at all, a cold-blast furnace never reaches the 1482 C it needs. The burden then gets stuck in the furnace and doesn't melt.

## Charging the furnace

The charging door is at the front of the top part, the [[Blast Furnace Top]] or the [[Cupola Top]]. Lift its shutter with an empty hand and tip in a full charging box. The load runs down into the furnace while the shutter is up. While it's down, the load stays in the door and you can't tip in another box.

A box holds 12 items of burden or fuel. In the blast furnace, a box of burden takes 1.5 seconds to run in and a box of fuel 4.5 seconds. In the cupola, a full box of metal takes 1.5 seconds. The cupola's door also takes metal and fuel by hand, one piece per click.

You charge in rounds, and the door tells you which box is due:

1. First, a bed of fuel at the bottom.
2. Then one box of fuel and five boxes of burden if you burn coke, or three boxes of burden if you burn charcoal.
3. Repeat step 2 until the furnace is full, and carry on as the charge sinks.

Every load fills the lowest places first, so the top of the charge stays level by itself. One block of the blast furnace holds 32 items of any material.

You can see the charge inside the furnace as Charge blocks. To take some out, hold left click on one with a shovel. Each dig takes two items off the top of that block in a blast furnace. Other tools and an empty hand do nothing. This is also how you clear a furnace that has gone cold. You can't add to the charge by hand through these blocks.

## Step by step

1. Build a Bedding Floor, from burned bricks of one of the seven colors or from boards. Fire brick and clinker don't work.
2. Lay crushed iron ore and crushed limestone on it, until the block info says standard.
3. Dig the bed with a shovel, or fill your charging boxes straight from it.
4. Build the furnace and its top part.
5. Lift the shutter with an empty hand and tip in full boxes of fuel until the bed is finished. The block info of the door counts the boxes.
6. Tip in the first round: one box of fuel, then five boxes of burden on coke or three on charcoal.
7. Repeat step 6, round after round, until the furnace is full.

## What goes wrong

**You can't lay anything on the floor.** You've already started digging this bed. Dig it empty first.

**The door takes nothing.** The top part has to be finished, the shutter has to be up and the box has to be full. Only the cupola takes anything by hand. The puddling furnace has no charging door, because you put coal straight into its firebox.

**You charged burden on a burning furnace and it stays cold.** A new layer only catches fire if there's fuel in it. Always charge whole rounds, and this doesn't happen.

**The furnace doesn't light, though there's a lot of fuel on one side.** The whole bottom layer has to be fuel, from wall to wall. If you charge whole boxes through the door, that happens by itself.

**The charge doesn't melt.** There isn't enough fuel in it. See [[Furnaces and heat]] for the numbers.

**The floor doesn't take the crushed ore of another mod.** It only takes the crushed ore from the seams, vanilla's crushed iron, and the crushed iron ores of Industrial Story and Expanded Matter. Crush hematite, limonite or magnetite for the bed. With Industrial Story you have to roast limonite first, because its raw nuggets don't crush into iron ore.
