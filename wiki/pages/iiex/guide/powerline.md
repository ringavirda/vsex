---
handbook: 13-powerline
read: 05722b4a38
---

You know the windmill and the wooden axle. They are too weak for iron. Here you put a river to work: a breast wheel of brick and cast iron turns a line of iron shafts, and every large machine of your works stands along that line and takes its power from it.

:::need
- Rapid water, found in the rivulets of hills and mountains
- Common brick and mortar
- All the flasks and the cope, and a crucible for brass
- Cast iron from the :item[iiex:furnace-cupolahearth-n]
- Iron ingots for the shaft keys
:::

:::have
- :pic{name=breastwheel.webp alt="The breast wheel"} :item[iiex:mpenergy-breastwheel-normal-red-n]
- :pic{block="iiex:mpenergy-shaft-main-ns"} :item[iiex:mpenergy-shaft-main-ns]
- :pic{name=flywheel.webp alt="The flywheel"} :item[iiex:mpenergy-flywheel-normal-ns]
- :pic{name=takeoff.webp alt="The wooden axle drive"} :item[iiex:mpenergy-takeoff-n]
:::

## Choose the place

Your blast furnace and cupola already run on a vanilla water wheel, and they stop when it comes down. There are two ways to add the breast wheel:

- **Replace the vanilla wheel** and use its stream. Cast every part of the breast wheel and of the :item[iiex:mpenergy-takeoff-n] first. Stop the blower to bank the furnace, change the wheels, and start the blower again from the axle drive before the fire is out.
- **Build on a second rapid stream.** The blast furnace and cupola stay where they are, and you haul the pig and the castings to the machines. A cupola moved there needs a tub blast machine of its own on the axle drive.

:::steps
1. **Find rapid water.** The wheel needs the rapidly flowing water of some rivulets. A bucket of it pours out as plain water, so the wheel and its line must stand where you find it.

   ::pic{name=powerline-01.webp alt="Rapid water running down a hillside over rock steps"}
2. **Plan the floor.** The shaft leaves the wheel on the side of its geared ring, which is on the far side as you first hold the wheel; sprint and right click brings it to your side ([Turning a machine in your hand](/current/iiex/guide/building/)). It leaves two blocks above the lowest row, and the machines take the shaft at their own floor. Sink the wheel two blocks into the ground, or lay the floor of the works two blocks up.

   ::pic{name=powerline-02.webp alt="The breast wheel sunk beside the works floor, with the shaft lying at floor level"}
:::

## Build the breast wheel

:::steps
3. **Make the wheel's block.** Draw :item[iiex:diagram-mpenergy-breastwheel] and make the wheel at the vice bench from common brick and mortar, with a trowel.

   ::pic{name=powerline-03.webp alt="The vice bench window with the breast wheel diagram, brick and mortar in the grid and the wheel as the result"}
4. **Place it.** It fills a space six blocks wide, three deep and six high. Place it by the middle of its lowest row: the block in your hand shows how it will stand. The water comes in at the trough, high on one side, and leaves at the foot of the other side.

   ::pic{name=powerline-04.webp alt="The preview of the breast wheel over the ground where it will stand"}
5. **Make the parts it takes.** Most of its castings come from its own diagram. It also takes shafts, :item[iiex:bearing-plain] blocks, pinions and a :item[iiex:spurgear], from the shaft blank, plain bearing and gear blank diagrams. Shafts, pinions and spur gears are cast from cast iron only, so pour them from [the cupola](/current/iiex/guide/cupola/).

   ::pic{name=powerline-05.webp alt="Parts of the wheel laid out: spur gear, pinion, plain bearing and castings"}
6. **Cast the brass bushes.** Every plain bearing holds a :item[iiex:bush-brass]. Melt brass in a crucible, pour it in the small flask with the pattern of the brass bush blank diagram, which takes brass alone, and work the casting at the vice bench.

   ::pic{name=powerline-06.webp alt="Molten brass running into the pressed pattern of the brass bush in the small flask"}
7. **Build it up in stages.** The brickwork with the trowel, the ironwork with the wrench and the hammer, as on every structure.

   ::pic{name=powerline-07.webp alt="The breast wheel half built, the brickwork done and the first ironwork on it"}
8. **Lead the water in.** Bring the rapid water in a channel to the back of the trough, three blocks above the lowest row. The open top of the trough takes water as well. Rapid water runs only a few blocks on level ground, so a long channel falls in steps.

   ::pic{name=powerline-08.webp alt="Rapid water running in a walled channel into the trough of the breast wheel"}
9. **Leave the tail race open.** On the side away from the trough keep the block beside the lowest row clear for the spent water.

   ::pic{name=powerline-09.webp alt="The open tail race beside the lowest row, with the spent water running off"}
:::

## Lay the line

:::steps
10. **Cast and work the shafts.** Cast shaft blanks in the pit flask from cast iron, four to a pour, and work each into a :item[iiex:mpenergy-shaft-main-ns] at the vice bench with the file and the ratchet brace, or plane it on the shaping machine and drill it on the drilling machine.

    ::pic{name=powerline-10.webp alt="A cast shaft blank in the vice of the bench"}
11. **Smith shaft keys.** One iron ingot on the anvil gives 8 :item[iiex:shaftkey]. Every joint takes one.

    ::pic{name=powerline-11.webp alt="Shaft keys as hot iron on the anvil"}
12. **Lay a shaft.** Hold the shaft in your main hand and a hammer in the off hand and aim at the end of the line. Right click moves to the next placement.

    :key[rightmouse]

    ::pic{name=powerline-12.webp alt="The preview of the next shaft at the end of the line, with the hammer in the off hand"}
13. **Fix it.** Sneak and right click fixes the shaft in place.

    :key[shift+rightmouse]

    ::pic{name=powerline-13.webp alt="The shaft fixed at the end of the line"}
14. **Give it supports.** A shaft with a solid block beside, under or over it builds its own support there. Between two supports at most four shafts hang free, and past the last one at most two.

    ::pic{name=powerline-14.webp alt="A line of shafts crossing a ditch, with a support on each side and four shafts hanging free"}
:::

## Add a flywheel and a coupling

:::steps
15. **Set a flywheel.** A rolling pass asks for more at once than the water gives. A :item[iiex:mpenergy-flywheel-normal-ns] stores the turning of the line and gives it back. Make it from :item[iiex:diagram-mpenergy-flywheel], look along the line and set it between the wheel and the machines, one block lower than the shafts, since the line runs through its middle.

    ::pic{name=powerline-15.webp alt="The flywheel on the line"}
16. **Set a coupling, if you like.** A :item[iiex:mpenergy-disengagingcoupling-n-drawn] between the wheel and the flywheel stops the machines alone. Make it at the vice bench from its diagram, with two coupling box castings, two plain bearings, one bundle of bolts and nuts, and iron rods. Right click it with an empty hand to part the line, and again to join it.

    :key[rightmouse]

    ::pic{name=powerline-16.webp alt="The disengaging coupling on the line between the wheel and the flywheel"}
:::

## Let the water on

:::steps
17. **Open the sluice.** A new wheel stands still, because its sluice is shut. Right click the handwheel over the trough: each click opens it by a quarter.

    :key[rightmouse]

    ::pic{name=powerline-17.webp alt="The handwheel of the sluice on the side of the trough"}
18. **Close it a little.** Sneak and right click closes it by a quarter. The block info shows the water, the speed and the load.

    :key[shift+rightmouse]

    ::pic{name=powerline-18.webp alt="The block info of the breast wheel with the sluice three quarters open"}
19. **Watch the shafts.** A shaft shows its torque and its rating. Above the rating it gathers strain, and the strain does not go away. At 100% the shaft breaks.

    ::pic{name=powerline-19.webp alt="The block info where the line leaves the wheel, with the torque, the rating and the strain"}
:::

## Drive a vanilla machine

:::steps
20. **Cast the axle drive.** From :item[iiex:diagram-mpenergy-takeoff] cast the sole plates and the pit wheel in the floor flask and the standards in the long flask. Work the pit wheel and the standards at the vice bench, then make the drive from the sole plates.
21. **Dig the pit.** Dig a pit across the line, three blocks long, one wide and one deep. Look along the line and place the drive in the middle of the pit.

    ::pic{name=powerline-21.webp alt="The preview of the axle drive in the pit beside the line"}
22. **Build it up.** Besides its castings it takes coupling box castings (cast iron only, like its shafts and pinion), brass bushes, two cast iron shafts, a pinion and wooden cogs. The iron shaft runs through its left end and the wooden axle joins its middle, both just above the pit. The axle turns once for three turns of the shaft.

    ::pic{name=powerline-22.webp alt="The finished axle drive between the iron shaft and a wooden axle"}
:::

:::wrong
- :msg[breastwheel-nowater] The channel is dry or ends at the wrong block.
- :msg[breastwheel-tailblocked] The open block on the left of the lowest row is filled.
- :msg[game:placefailure-iiex-shaft-supports] Put a solid block under the line.
- :msg[castshaft-sheared] The load was too much for the shaft. Break it out, set a new one and lighten the load.
:::

:::good
- An overloaded wheel spills the water it cannot use. With the sluice under half, open it to half or more; past that, stop a machine.
- Plain running water counts for a tenth of rapid water.
- A crowbar in your main hand, with sneak and right click, takes a shaft off again.
- A windmill cannot drive the iron line through the axle drive.
- A bevel gear, shaft, belt or line gear that closes a ring which cannot turn fits all the same: the ring turns against itself, or its ratios cannot agree. The whole ring then stands still and its shafts read Jammed in their block information until you take a piece of the ring out.
:::
