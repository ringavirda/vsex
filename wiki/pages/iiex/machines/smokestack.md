A smoke stack is a tall brick chimney that draws the air through your hollow fire forges and takes their smoke away. The hot gas rising in it pulls fresh air through the fire, so a forge gets hot enough for the rolling mill without a bellows or a blower. The smoke goes from the forges to the stack through brick flues, and several forges can share one stack.

:::before
- The smoke stack diagram and a vice bench, for the intake
- Furnace brick of any kind: fire brick, rough clinker, refractory brick or brick courses. The smallest stack takes 96
- One iron for each course of the shaft: a :item[iiex:band], an :item[iiex:band-thin], a :item[iiex:hoop] or a :item[iiex:hoop-thin]
- A hammer to put the irons on
- Brick flues, enough to reach your forges, from the crafting grid or the vice bench, and a trowel in your off hand to lay them
- The hollow fire flue diagram, and the parts of a flue for each forge you want to join

The stack stands on a square of three by three blocks, and the open middle of it needs clear sky above.
:::

:::build
You make the intake at the vice bench from one iron rod, one brick and one mortar. You can tell it from a flue by the iron grate in its front. The rest you build from brick on the spot:

| Part | Bricks | Irons |
|---|---|---|
| Floor, three by three | 9 | none |
| Three levels of the base | 23 and the intake | none, or a band on each if you like |
| Shortest shaft, 8 courses | 64 | 8 |
| Each further course, up to 16 | 8 | 1 |

1. **Laying the floor.** Lay nine bricks, and set the intake on them in the middle of one edge, with its front facing outward.
2. **Building the base.** Build three levels of brick on the floor and leave one block open behind the intake, because the smoke rises there. If you want to bring a flue in from the side, put it in the middle of that side wall instead of a brick. The base stands without iron, but if you want it to match a banded shaft, you can put a band on each level.
3. **Raising the shaft.** For each course, lay eight bricks round the open middle. Then hold the iron in your main hand and a hammer in your off hand, and right click a brick of the course.

The iron also gives the course its shape:

| Iron | The course you get |
|---|---|
| Band | square, full width |
| Hoop | round, full width |
| Small band | square, narrow |
| Thin hoop | round, narrow |

You can make the chimney narrower as it rises, but not wider again. Small bands don't go next to thin hoops, and you can't mix bands and hoops among the wide courses. If you put thin hoops over wide hoops, build at least three courses of them, because fewer don't count.

The stack works once it has eight courses. It pulls harder with each course you add, up to sixteen, and you can add them while the fires burn. To get an iron back, hold right click on its course with a crowbar. If you break the intake, you get the bands of the base back too.
:::

:::run
1. **Making the flues.** For four brick flues you need four bricks and one mortar in the crafting grid, or eight fired refractory bricks of one tier and one mortar. The smoke stack diagram has them too, so you can also make them at the vice bench from the same materials. There are two kinds, and they cost the same. The straight flue goes level or upright. For a corner or a branch you need the flue junction, a brick frame that's open on all six sides.
2. **Laying the flues.** You lay both kinds the way you lay cast iron shafts, only with a trowel. Hold the flue in your main hand and the trowel in your off hand, because you can't lay a flue without it. You see how the flue will stand, and rings show you where it can join. The line at the bottom of the screen says what it joins and which ends are open. Aim at the hood, the intake or the open end of another flue, and it turns so that they join. If you need it the other way, right click turns it, and sneak and right click lays it. Two flues join where their openings meet, so a run can also climb a wall. Lead it to the front of the intake or to the middle of a side wall of the base. One run can be up to 256 blocks long. A straight flue you've laid stays as it is, so if you need another one there, break it and lay it again.
3. **Closing the open sides.** Don't leave a side open that leads nowhere, because the smoke gets out there and the forges on that flue get no draught until you close it. To close a side of a junction, take the trowel in your main hand and right click that side. If you need it again later, right click it with a hammer to open it. If the side stands against a wall and you can't reach it, Ctrl and right click on the side opposite does the same. It's free, but you can't close the last open side. If no flue comes in at the front of the intake, close it with a block.
4. **Marking the forge.** A finished [hollow fire forge](/current/iiex/machines/hollowfire/) needs a flue of its own before you can join it. Let the fire burn out, or rake it out with a shovel, and take the pieces out. Then right click the forge with the hollow fire flue diagram. You keep the diagram, and until you've fitted the first part, another click takes the mark off.
5. **Fitting the forge's flue.** Put the parts of a stage in your hotbar and right click the forge with its tool. You can't use the forge until all three stages are done.

   | Stage | Tool | Parts |
   |---|---|---|
   | The mouth, cut through the roof | chisel | 1 fire clay |
   | The hood | trowel | 8 fired refractory bricks of one tier, 2 fire clay |
   | The irons | wrench | 4 iron rods, 1 bundle of bolts and nuts |
6. **Joining the forge.** Lay the first flue against the back of the hood, two blocks above the ground the forge stands on. From there you can go to either side, straight back or up. For one forge a stack of eight courses is enough.
7. **Joining more forges.** Lead the flues of several forges together with flue junctions. Only three lit forges can draw through one opening of the stack, and six through the whole stack. If you light one more than that, none of them gets any draught, so bring the fourth forge in through another opening.
8. **Drawing the fire.** The stack draws its air through the cleaning opening low in the front of the forge, but a small cast iron door closes it. So right click the door with an empty hand to open it. Another click shuts it again.

   | Cleaning door | Blower | Heat on coke |
   |---|---|---|
   | open | off | up to 950 C, by the stack |
   | shut | on | the full heat of the blast |
   | shut | off | 800 C, or 600 C with both leaves shut |
   | open | on | half the blast is lost in front, so you get the other half or the stack's draught, whichever is more |

   The mill needs 900 C. Coke gets there with two thirds of the full draught, charcoal needs nearly all of it, and coal doesn't get that hot at all.
9. **Taking the flue off.** Put the fire out and empty the forge as before. Then sneak and right click it with the wrench, the trowel and the chisel in turn. You get the bricks, rods and bolts back, but not the fire clay.
:::

:::wrong
- :msg[iiex:smokestack-blocked] A flue or another block stands in the open middle. Take it out.
- :msg[iiex:smokestack-covered] The middle has to be open to the sky, so clear away whatever stands over it.
- :msg[iiex:smokestack-nothing] No forge has reached the stack yet. Check that the openings of the flues meet all the way.
- :msg[iiex:smokestack-openfront] Close the front of the intake with a block.
- :msg[iiex:smokestack-crowded] More than six lit forges are joined, and none of them gets any draught. Let one go out.
- :msg[iiex:flue-nostack] The run doesn't reach a finished chimney.
- :msg[iiex:hollowfire-stack-open]{0=4 1="open to the north"} One side of the flues leads nowhere. Count that many blocks along the flue from the forge and close the side there.
- :msg[iiex:hollowfire-stack-none] The flues of the forge don't reach a finished chimney that's open to the sky.
- :msg[iiex:hollowfire-stack-stopped] The stack can't draw any air through the fire. Right click the cleaning door with an empty hand to open it.
:::
