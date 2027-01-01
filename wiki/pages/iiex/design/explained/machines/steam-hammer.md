---
public: true
mods: [iiex]
stage: "Wrought iron"
order: 750
covers: ["iiex:forming-steamhammer-*"]
---

# Steam hammer

For a long time the heaviest hammers of a forge were great beams lifted by cams, and the thicker the iron on the anvil, the weaker they struck. The steam hammer did away with the beam and hung the hammer straight on the piston of a steam cylinder. It isn't in the mod yet; it is planned for Alpha 2. This page is about how it came to be, what made it so easy to command, and how much of it we mean to keep.

::shape{file="hammers/steam-hammer/machine-pipe-megablock-steamhammer-proposed.json" views="iso" selective="Baulks/*,Cap/*,Anvil/*,AnvilFace/*,AnvilKey/*,SoleFront/*,SoleBack/*,SoleBolts/*,Cinders/*,HoldDown/*,StandardW/*,FootW/*,StandardE/*,FootE/*,GuideBox/*,GuideBoxBolts/*,Barrel/*,CoverB/*,CoverT/*,TieStuds/*,Gland/*,OilCups/*,Chest/*,ChestNeckFlange/*,ExhaustPipe/*,DepletedOut/*,Ram/*,LeverStand/*,Lever/*,HandRod/*,BrkQLow/*,BrkQHigh/*,BrkWLow/*,BrkWHigh/*,BrkELow/*,BrkEHigh/*,BrkHw/*,HwStay/*,ScrewW/*,ScrewE/*,Trip/*,Rock/*,Handwheel/*,BrkCrank/*,CrankPad/*,Crank/*,Valve/*,BrkRod/*" title="Our drawing of the coming hammer, with the ground round it left out. The cylinder is on top, the two standards carry it, and under the floor plate the anvil goes down to its bed of timber."}

## A shaft nobody could forge

In November 1839 James Nasmyth, who made machine tools near Manchester, got a letter about a new steamship, the Great Britain. Her paddle shaft was to be 76 cm thick, and no forge would take the order. "There is not a forge hammer in England or Scotland powerful enough", the letter said, and it asked whether one might dare to use cast iron (Nasmyth p. 239).

Nasmyth saw that it wasn't only a matter of weight. A forge hammer of that time, like the [belly helve](belly-helve.md), was a beam on a pivot, and it could rise only so far. A thick piece on the anvil filled most of that height, so the work that needed the hardest blow "received next to no blow at all" (Nasmyth pp. 239-240). The forgemen called such a hammer gagged.

So he gave up the beam. In his sketch a steam cylinder stands upside down on two legs, high above the anvil, and the hammer hangs on the end of its piston rod. Steam under the piston lifts it straight up, clear of whatever lies below, and when the steam is let out it drops. The hammer block that goes up and down is called the tup.

![Nasmyth's first drawing, a page of sketches (Nasmyth p. 241). Lower left is the hammer, with a man at the lever and a round shaft on the anvil. Upper right is a second view, with the anvil block in the ground, and lower right the old helve.](images/explained-steam-hammer-first-drawing.jpg)

The ship was given a screw instead of paddles, and the shaft was never forged (Nasmyth p. 243). The first hammer was made in France, without Nasmyth knowing of it. A visitor from the works at Le Creusot had been shown the sketch and taken notes, and when Nasmyth came there himself, he admired a large crank and asked how it had been forged. "It was forged by your steam hammer!" was the answer (Nasmyth p. 246). He took out his patent in 1842, and then made one for his own works, with a block of 1.5 tonnes that fell 1.2 metres (Nasmyth pp. 247-248).

Watt had proposed a hammer driven by steam as early as 1777 (Thurston History p. 111), but Nasmyth was the first to give it a practical form (Percy p. 695).

## Two legs and a cylinder

The frame has the shape of an upturned Y. Two standards of cast iron stand astride the anvil and carry the cylinder, and between them are the guides that keep the tup from swinging as it falls (Bauerman p. 291).

![Percy's drawing of Nasmyth's hammer at the Atlas Works in Sheffield (Percy p. 696, Fig. 176). The cylinder is on top, the two standards are on a plate at floor level, and the hand lever is on the right. Below the ground the anvil stands on upright timbers in a pit.](images/explained-steam-hammer-percy-176.jpg)

This is the hammer we chose to follow, one of the small ones, with a block of 760 kg. A puddling forge would have had one of 1.5 to 3 tonnes to beat its balls of iron, and hammers for armour plate and ships' cranks went from 5 to 50 tonnes (Bauerman p. 292). The size we took is one for smithing.

::shape{file="hammers/steam-hammer/machine-pipe-megablock-steamhammer-proposed.json" views="north" selective="Baulks/*,Cap/*,Anvil/*,AnvilFace/*,AnvilKey/*,SoleFront/*,SoleBack/*,SoleBolts/*,Cinders/*,HoldDown/*,StandardW/*,FootW/*,StandardE/*,FootE/*,GuideBox/*,GuideBoxBolts/*,Barrel/*,CoverB/*,CoverT/*,TieStuds/*,Gland/*,OilCups/*,Chest/*,ChestNeckFlange/*,ExhaustPipe/*,DepletedOut/*,Ram/*,LeverStand/*,Lever/*,HandRod/*,BrkQLow/*,BrkQHigh/*,BrkWLow/*,BrkWHigh/*,BrkELow/*,BrkEHigh/*,BrkHw/*,HwStay/*,ScrewW/*,ScrewE/*,Trip/*,Rock/*,Handwheel/*,BrkCrank/*,CrankPad/*,Crank/*,Valve/*,BrkRod/*" title="Ours from the front, the same way round as Percy's. The piston rod comes down between the standards to the tup over the anvil, and the handwheel and the valve rods are on the right."}

Ours will have the same two legs, each a single solid casting, joined at the top by the box that guides the tup. The lever and the handwheel are both on the front, because you will stand at the anvil and need them within reach.

## Steam above the piston

In the first hammers the steam only lifted, and the blow was no more than the weight coming down. In 1843 Nasmyth let steam in above the piston too, "to aid gravitation" (Nasmyth p. 249). The steam pushes the tup down faster than it would fall, so a hammer of the same weight hits harder (Bauerman pp. 291-292). By Percy's time this kind, which was called double-acting, had been taken up almost everywhere (Percy p. 697). Only the very largest, above 12 to 15 tonnes, seldom had it (Bauerman p. 292).

::shape{file="hammers/steam-hammer/machine-pipe-megablock-steamhammer-proposed.json" views="iso" selective="Barrel/BarrelA0/*,Barrel/BarrelA1/*,Barrel/BarrelA2/*,Barrel/BarrelA3/*,Barrel/BarrelA4/*,Barrel/BarrelA5/*,Barrel/BarrelA6/*,Barrel/BarrelB0/*,Barrel/BarrelB1/*,Barrel/BarrelB2/*,Barrel/BarrelB3/*,Barrel/BarrelB4/*,Barrel/BarrelB5/*,Barrel/BarrelB6/*,Barrel/CylFlangeB1_r1/*,Barrel/CylFlangeB2_r1/*,Barrel/CylFlangeB3_r1/*,Barrel/CylFlangeB4_r1/*,Barrel/CylFlangeB5_r1/*,Barrel/CylFlangeB6_r1/*,Barrel/CylFlangeB7_r1/*,Barrel/CylFlangeB8_r1/*,Barrel/CylFlangeB9_r1/*,Barrel/CylFlangeT1_r1/*,Barrel/CylFlangeT2_r1/*,Barrel/CylFlangeT3_r1/*,Barrel/CylFlangeT4_r1/*,Barrel/CylFlangeT5_r1/*,Barrel/CylFlangeT6_r1/*,Barrel/CylFlangeT7_r1/*,Barrel/CylFlangeT8_r1/*,Barrel/CylFlangeT9_r1/*,Barrel/CylFacingShade/*,Barrel/CylFacingFace0_s0/*,Barrel/CylFacingFace0_s1/*,Barrel/CylFacingFace1/*,Barrel/CylFacingFace2/*,Barrel/CylFacingFace3/*,Barrel/CylFacingFace4/*,Barrel/CylFacingFace5/*,Barrel/CylFacingCore0_s0/*,Barrel/CylFacingCore0_s1/*,Barrel/CylFacingCore1/*,Barrel/CylFacingCore2/*,Barrel/CylFacingBack0_s0/*,Barrel/CylFacingBack0_s1/*,Barrel/CylFacingBack1_s0/*,Barrel/CylFacingBack1_s1/*,Barrel/CylWall0_s0/*,Barrel/CylWall0_s1/*,Barrel/CylWall1/*,Barrel/CylWall2_s0/*,Barrel/CylWall2_s1/*,Barrel/CylWall3/*,Barrel/CylEndCore00/*,Barrel/CylEndCore01/*,Barrel/CylEndBack00/*,Barrel/CylEndBack01/*,Barrel/CylEndCore10/*,Barrel/CylEndCore11/*,Barrel/CylEndBack10/*,Barrel/CylEndBack11/*,CoverT/CoverTPlate1_r1/*,CoverT/CoverTPlate2_r1/*,CoverT/CoverTPlate3_r1/*,CoverT/CoverTPlate4_r1/*,CoverT/CoverTPlate5_r1/*,CoverT/CoverTPlate6_r1/*,CoverT/CoverTPlate7_r1/*,CoverT/CoverTPlate8_r1/*,CoverT/CoverTPlate9_r1/*,CoverT/CoverTPlateMiddle17_r1/*,CoverT/CoverTBoss1_r1/*,CoverT/CoverTBoss2_r1/*,CoverT/CoverTBoss3_r1/*,CoverT/CoverTBoss4_r1/*,CoverT/CoverTBoss5_r1/*,CoverT/CoverTBossMiddle9_r1/*,CoverB/CoverBPlate1_r1/*,CoverB/CoverBPlate2_r1/*,CoverB/CoverBPlate3_r1/*,CoverB/CoverBPlate4_r1/*,CoverB/CoverBPlate5_r1/*,CoverB/CoverBPlate6_r1/*,CoverB/CoverBPlate7_r1/*,CoverB/CoverBPlate8_r1/*,CoverB/CoverBPlate9_r1/*,CoverB/CoverBPlateEye17_r1/*,CoverB/CoverBPlateEye18_r1/*,CoverB/CoverBPlateEye19_r1/*,CoverB/CoverBPlateEye20_r1/*,CoverB/CoverBPlateEye21_r1/*,CoverB/CoverBPlateEyeEye25_r1/*,CoverB/CoverBPlateEyeEye26_r1/*,CoverB/CoverBPlateEyeEye27_r1/*,CoverB/CoverBPlateEyeEye28_r1/*,CoverB/CoverBPlateEyeEye29_r1/*,CoverB/CoverBBoss1_r1/*,CoverB/CoverBBoss2_r1/*,CoverB/CoverBBoss3_r1/*,CoverB/CoverBBoss4_r1/*,CoverB/CoverBBoss5_r1/*,Chest/ChestWall0/*,Chest/ChestWall1/*,Chest/ChestWall2/*,Chest/ChestNut0/*,Chest/ChestNut1/*,Chest/ChestNut2/*,Chest/ChestGlandBox0/*,Chest/ChestGlandBox1/*,Chest/ChestGlandBox2/*,Chest/ChestGlandBox3/*,Chest/ChestGlandBox4/*,Chest/ChestGlandBox5/*,Chest/ChestGlandBox6/*,Chest/ChestGlandBox7/*,Chest/ChestGlandBush0/*,Chest/ChestGlandBush1/*,Chest/ChestGlandBush2/*,Chest/ChestGlandBush3/*,Chest/ChestGlandBush4/*,Chest/ChestGlandBush5/*,Chest/ChestGlandBush6/*,Chest/ChestGlandBush7/*,Chest/ChestBottom/*,Chest/ChestTop0/*,Chest/ChestTop1/*,Chest/ChestFace0_s0/*,Chest/ChestFace0_s1/*,Chest/ChestFace1/*,Chest/ChestFace2/*,Chest/ChestCover/*,Gland/GlandBush0/*,Gland/GlandBush1/*,Gland/GlandBush2/*,Gland/GlandBush3/*,Gland/GlandBush4/*,Gland/GlandFollower1_r1/*,Gland/GlandFollower2_r1/*,Gland/GlandFollower3_r1/*,Gland/GlandFollower4_r1/*,Gland/GlandFollower5_r1/*,Gland/GlandNutW/*,Gland/GlandNutE/*,GuideBox/GBCheekW_s0/*,GuideBox/GBCheekW_s1/*,GuideBox/GBCheekE_s0/*,GuideBox/GBCheekE_s1/*,GuideBox/GBLipFW_s0/*,GuideBox/GBLipFW_s1/*,GuideBox/GBLipFE_s0/*,GuideBox/GBLipFE_s1/*,GuideBox/GBFlangeW/*,GuideBox/GBFlangeE/*,GuideBox/GBFlangeF/*,Ram/*,Anvil/*,AnvilFace/*,AnvilKey/*,Cap/*,Baulks/*,Valve/*,StandardW/*,StandardE/*,SoleFront/*,SoleBack/*,FootW/*,FootE/*,ChestNeckFlange/*" title="Ours with the near half of the cylinder taken off. The piston is at the bottom, its rod goes down to the tup, and the valve chest is on the left."}

The valve chest is a flat box on the side of the cylinder. A valve slides inside it, and it lets steam in at one end of the cylinder while the used steam goes out at the other. The hammer we chose was double-acting, and ours will be too.

## Cracking an egg

What people came from far away to see was how gently it could strike. Nasmyth's hammer could crack the end of an egg standing in a wine glass, and the next blow "would shake the parish" (Nasmyth p. 249). The man at the lever moved the valve himself, and by keeping some of the steam from getting out he could stop the tup anywhere on its way (Bauerman p. 292). Nasmyth wrote that he could "think in blows" (Nasmyth p. 249).

In a puddling forge this was more than a show. A ball of poor iron went to pieces under the helve, which has only one blow, but under a steam hammer it could be pressed together with light strokes first and struck harder as it became firm (Percy p. 695, Bauerman p. 292).

![An 8-ton hammer by Thwaites and Carbutt of Bradford (Bauerman p. 293, Fig. 29), labelled from Bauerman's text. The man's platform and his two handles are on the left. In the middle is the tappet on the block, with the bent lever it strikes on its way up, and at the top is the cylinder.](images/explained-steam-hammer-bauerman-labelled.jpg)

On this one the machine did a part of the work itself. A small stud on the tup, the tappet, struck a lever on the way up, and that lever turned the valve and ended the lift (Bauerman p. 293). Gear that kept the hammer going all by itself was tried too, and given up again (Nasmyth p. 249).

We mean to keep both halves of this. A handwheel will set how high the tup rises before it is sent down again, in three steps, and that decides how deep a blow goes into the iron. The lever will give the blow, and holding it will repeat the blows. The lightest will come fastest, because the tup has the shortest way to go.

## Why is the anvil so heavy?

A hammer strikes its anvil as hard as it strikes the iron, and an anvil that shares its bed with the frame shakes the frame to pieces. At the Atlas Works the anvil weighed about seven times as much as the hammer block. It went down through a hole in the floor plate without touching it, with a gap of less than 2 mm all round, and stood on sixteen upright timbers in a pit of its own (Percy p. 698).

Ours is drawn in the same way. Much of the anvil will be out of sight below your floor, on its bed of oak, with the ground rammed tight around it.

## What it will be for

The hammer won't make anything that can't be made without it. A helve chooses for itself where to strike, and at the hand anvil you move the hammer about over iron that lies still. Under the steam hammer it will be the other way round, as it was in a real forge: the hammer always comes down in the same place, and you hold the iron in tongs and move it under the blows. Every blow will flatten as much as the whole face of the tup covers, so large pieces should go much faster than by hand. For finer work there will be a narrow bar to press with and a hot set, which is a chisel for cutting hot iron.

It will also do what the belly helve does with balls and blooms, and you will need only the lever for that. We want it to keep up with several puddling furnaces, as the real ones did: one of 2.5 tonnes was enough for twelve (Bauerman p. 292).

Dies are planned together with the hammer. They are two blocks with a hollow between them in the shape of the finished piece. The gun trade of Birmingham stamped small parts in this way, and the steam hammer made it possible for large ones (Nasmyth pp. 250-251). In ours they will stamp the heads of tools.

It will need neither a stream nor a shaft, only steam from a [Cornish boiler](cornish-boiler.md), so you can put it where you want to work. The steam goes out into the open air after each blow, as it did from the hammer by Thwaites and Carbutt (Bauerman p. 293), and the boiler will have to be filled again when its water runs low.

## The real hammer and ours in figures

The real figures are for the hammer at the Atlas Works, and those of ours come from its drawing.

| | Real hammer | Ours, planned |
|---|---|---|
| **Weight that falls** | 760 kg, the block alone (Percy p. 698) | 870 kg, with the rod and the piston |
| **Longest fall** | 1.02 m (Percy p. 698) | 1.0 m |
| **Weight of the anvil** | 5.3 t (Percy p. 698) | 5.3 t |
| **Floor plate** | 3.0 x 2.2 m (Percy p. 698) | 3.0 x 2.2 m |
| **Blows a minute** | 80 to 100 for small hammers (Overman p. 337) | 60 at the hardest, 100 at the lightest |

## What it didn't replace

The steam hammer took over much of the helve's work, but not all of it. A helve cost a fifth or a sixth as much, and for ordinary bar iron, where every bloom wants the same blow, it did as well (Truran p. 231). The page on [shingling and piling](../practices/shingling-and-piling.md) tells what both of them did to the iron.

A much heavier hammer, for forging steel ingots, is meant for the steel mod.

## Picture credits

- First drawing of the steam hammer: Nasmyth, James Nasmyth, Engineer: An Autobiography, p. 241, [Library page](/library/jamesnasmythengi00nasmiala/).
- Fig. 176: Percy, Metallurgy: Iron and Steel, p. 696, [Library page](/library/metallurgyartex02percgoog/).
- Fig. 29: Bauerman, A Treatise on the Metallurgy of Iron, p. 293, [Library page](/library/treatiseonmetall00bauerich/). Labelled for this site from his text.
- The coming hammer: the mod's own drawing.
