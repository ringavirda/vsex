---
title: Ore seams
covers: ["iiex:seamore-*", "iiex:crackedore-*", "iiex:looseore-*"]
order: 0
---

Vanilla iron ore lies in level discs one block thick, buried in the rock and mostly found one at a time. A blast
furnace eats far more than that, so the mod adds two large bodies of iron ore: the **ironstone seam**, a sloping sheet that
can come up to the grass, and **massive hematite**, a small rich lens hidden in limestone. Vanilla's own iron ore is
left as it was, and either kind will feed a furnace.

![An ironstone seam, drawn block for block from a generated world with the ground over one corner taken away. The orange sheet is the ore, coloured to stand out: it comes up to the soil at the back and slopes down into the rock; under the rest of the ground it runs on unseen. The dark stones on the grass are loose ironstone, drawn larger than they are. The trees and the person are for scale.](images/ore-seam-cutaway.webp)

| | Ironstone seam | Massive hematite |
|---|---|---|
| Rock | claystone, shale, sandstone, conglomerate | limestone |
| Rock with Geology Additions | also mudstone and siltstone | also dolostone |
| Shows on the ground | yes, where it comes up | never |
| Whole length and width | 336 to 624 blocks along the seam, 168 to 312 down the slope | 64 by 48 blocks |
| Thickness | mostly 2 to 4 blocks, swelling and pinching from place to place | 3 blocks, thinning to nothing at the edge |
| Slope | down 2 to 4 blocks in every 10 | nearly level, at most 1 in 10 |
| Depth | from the surface down | 12 to 40 blocks under the surface |
| Iron | the lean ore | twice the iron of ironstone |

The lengths are the size a seam is drawn at. It exists only where the rock is one that carries it, so most seams are cut
into pieces, some of them small, and the deep end often stops at the rock below.

## What the ore looks like

Ironstone is a dark brown block speckled with rust orange and a few darker marks. It is darker than claystone, sandstone and
conglomerate, and browner than grey shale; against conglomerate the difference is smallest, so look for the rust flecks. Massive
hematite is a very dark red, knobbed all over with rounded lumps and dotted with a few pale specks. The whole block is that
colour, where vanilla's hematite shows as patches of ore on a face of plain rock.

![Ironstone in claystone, shale, sandstone and conglomerate: four cuts of ground with grass on top. In each the brown band two blocks thick, stepping down a block, is the ore.](images/ore-in-rock.webp)

![Two cuts of limestone. On the left a dark red band two blocks thick is massive hematite; on the right a thin line of ore patches is vanilla's own hematite.](images/hematite-in-rock.webp)

![One face of each, square on: ironstone and shale above, massive hematite and limestone below.](images/ore-faces.webp)

## Finding ironstone

Walk low ground in claystone, shale, sandstone or conglomerate and look for **Loose ironstone**, dark brown stones scattered on the
ground. They lie only where the seam is less than about 10 blocks down, in a belt along the line where it reaches the
surface, and they thicken towards that line. Right-click one to pick it up: it is a lump of ore.

![Loose ironstone on a bank by the water: dark brown stones flecked with rust, the seam close under the ground.](images/oreseams-02.webp)

![Loose ironstone in grass and bushes, where it is easier to miss.](images/oreseams-01.webp)

![The same seam cut down its slope, true to scale. Loose ironstone lies over the shallow end; farther down the grass shows nothing, though the seam is still under it. The long dashed line is 48 blocks under the ground, as deep as a density reading looks.](images/ore-seam-section.svg)

The top edge of a seam is set by height, not by the ground above it. In a world of the default height, with the sea at 110, it
lies between about y 108 and y 137. Low country cuts across it and shows it. Under high ground the
same seam is there with nothing to see on top. Most loose ironstone therefore lies between a few blocks under sea level and 10 blocks
above it, on ground lower than the country around.

Seams are large and far apart. In two worlds measured at the Normal setting, 4 by 4 km of each, the nearest ironstone was about a
kilometre from an average spot, and more than 2 km from one spot in ten. Several pieces of seam often lie
close together, so search around the first one before travelling on.

In shale the first few blocks at the surface may have weathered to vanilla's poor or medium limonite. The strip is deepest in hot, dry country
and missing in cold, wet country. Dig under it and the ironstone begins.

## Finding massive hematite

It is much the rarer of the two: the same two worlds held one lens between them. Nothing on the surface gives it away. Take readings with the prospecting pick over limestone, then sink a shaft where the
reading is best. It starts 12 to 40 blocks down.

![A massive hematite lens in limestone, cut through the middle. This one is 26 blocks down and the ground above gives no sign of it.](images/ore-seam-lens.svg)

## Reading the prospecting pick

A density reading names the two as **Ironstone** and **Massive hematite**. Vanilla's *Hematite* and *Limonite* on the same list are
its own small discs.

- The reading looks at the top 48 blocks under the surface, wherever in the column the samples were dug.
- The word tells how likely a seam is in this area and how much of those 48 blocks is rock that can carry one. It does not say that a
  seam lies under your feet, and a seam can run on under a place that reads *Very poor*.
- With none of the right rock in the top 48 blocks, the seam is not named at all.

Node search counts the ore blocks close to the pick, and a seam is the largest thing it will ever meet: beside one it
usually reports huge amounts of *Ironstone* or *Massive hematite*. How far it looks is a setting of the base game: 6 blocks
each way in the Standard playstyle, 8 in Exploration, and off in Wilderness Survival.

## Mining a seam

Both ores need a bronze pickaxe or better.

Start where the seam shows and follow it down. It falls 2 to 4 blocks for every 10 you go, so a stair cut in the ore itself
stays in the ore. It also rolls gently up and down, by up to 7 blocks: when it leaves the face, look a few blocks above and
below before giving it up.

A block gives 1.25 lumps on average.

With the base game's cave-ins switched on, as they are in Wilderness Survival, a seam roof is unstable. Ore with open space
under it may come down when a block beside it is dug, and the further it is from a solid pillar the likelier that is. It
lands as **Cracked ironstone** or **Cracked massive hematite**, which gives the same lumps. Leave pillars or set support
beams, as in any mine.

## What the ore gives

| | Ironstone lump | Massive hematite lump |
|---|---|---|
| Crushed ore | 6 | 12 |
| Iron in a bloomery | 30 units | 60 units |
| Iron in a blast furnace | 51 units | 102 units |

For the bloomery, strike the lump with a hammer in the crafting grid for nuggets, or crush it. For the blast furnace, crush it in a
pulverizer, with the caps that crush iron nuggets, and lay it with lime on the [[Bedding Floor]]; see [[Ore handling and burden]].

Both ores go into either furnace raw. Roasting ironstone for a better yield belongs to a later version, with the calcining kiln.

## The world setting

**Iron ore seams** is chosen when a world is created, and cannot be changed later.

| Setting | Seams |
|---|---|
| None | none |
| Sparse | half as many |
| Normal | the default |
| Rich | twice as many |

It changes how many seams there are, not their size, and leaves vanilla's iron alone.

Seams are laid only when land is first generated. In a world older than the mod, travel to country nobody has visited. Land
already explored never gets one. A world made before the mod was added counts as Normal.

## Other deposits

The two on this page are the only seams in the released mod. Coal seams are planned for the second alpha; until
then coal is found as in the base game.
