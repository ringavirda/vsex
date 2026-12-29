---
title: Belt
covers: ["iiex:belt"]
---

A leather belt, cut from two leathers. Strung between two fitted [pulleys](/current/iiex/parts/pulley/) it joins two shaft runs into one network at the ratio of the pulleys' sizes. A belt stacks to 64, and a worn one shows its wear on a bar and in its description.

## Stringing it

1. Right-click a fitted [pulley](/current/iiex/parts/pulley/) with the belt in hand. That holds the first end: the pulley glows and the line above the hotbar says so.
2. Aim a second fitted pulley: the strap a click would string shows between the two, green, or red with the reason when the click would refuse. Right-click it. The belt is strung and used up; the first pulley draws the strap. Hold sneak on that click to string the belt crossed: its two runs cross between the pulleys and the driven shaft turns the other way.

Both pulleys must turn about parallel axes and stand in one plane across them, at most 8 blocks apart from axis to axis, with their rims clear of each other. Nothing may stand in the strap's way and no other belt may cross it: a belt claims the cells inside its loop and every cell the strap truly crosses. A size 1 belt claims its own row alone and runs directly over a floor or under a ceiling. A refusal shows its line and clears the first end.

A block placed in the belt's path later takes the belt off as an item at the first pulley, as does taking either pulley off or breaking its shaft. Sneak and right-click with an empty hand on either pulley does the same. The dropped belt keeps its wear. An undo, a WorldEdit removal and a creative break give neither pulley nor belt.

## Grip and wear

A belt 4 voxels wide grips 390 N*m on a size 1 pulley and 1300 N*m on a size 2. A belt between the two sizes grips on the small one. Past the grip it slips and carries 0.8 of it; the energy slipped wears the belt. One in-game day of slipping at the slip torque and a speed of 2 rad/s wears a belt out, and a slower or gentler slip lasts longer. A belt worn out snaps with a leather sound, the strap is gone and nothing drops. The server option that turns shaft parting off turns snapping off with it, and the belt stays at full wear and keeps slipping.

A pulley's block information reads the grip, whether it holds or slips, and the wear in per cent. A slipping belt puffs grey smoke off the rim of the pulley it slips on, the smaller one or both of a like pair, and squeals there; both grow with the slip and stop when it holds or the line stands.

## What goes wrong

**"Jammed: a ring in this line cannot turn; take a piece of the ring out to free it"**, in a shaft's block information. A belt between unequal pulleys, or a crossed belt, that closes a ring whose turns cannot agree is strung, and the ring stands still. Take the belt or another piece of the ring out to free it. A ring whose turns agree runs.

**"The pulleys must turn about parallel axes."** / **"must stand in one plane across their axis."** / **"are too far apart for a belt."** / **"are too close together - their rims would touch."** Each is one of the checks above, made in that order.

**"Something stands in the belt's way."** / **"Another belt already runs there."** A block or a belt crosses the strap.

**"A belt already runs on this pulley."** A pulley carries one belt.
