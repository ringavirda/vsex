# Changelog - Iron Industry Expanded (`iiex`)

All notable changes to this mod are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/), and the project follows
[Semantic Versioning](https://semver.org/). For changes before this file existed,
see the git history.

The entries below 0.7.0 were released as **Pipes and Power Expanded** (`ppex`), whose
version numbers this mod continues. The iron half of the mod is new in 0.7.0. `ppex` stays
published as a separate mod: iiex does not carry its worlds, block entities or config over. `ppex`
0.7.1 and Steelmaking Expanded (`smex`) 0.10.1 load beside it and close in a world that has iiex:
machines already built keep working, nothing new can be built from the two, and their items are
removed from inventories and chests. For an old world, wait or start a new one.

## [0.8.0] - 2027-01-01

Requires Expanded Library 0.10.0: update the two together, and the Bagge Blower to 1.1.0 if you have it. A world of 0.7.0
opens in this version, but once it has saved the world, the world does not go back to 0.7.0, so make a copy before you
update.

### Added

- **The smoke stack, a brick chimney that draws the air through your hollow fires, so they no longer need a blower.** You build it on a floor of nine bricks, with three levels of brick round its intake and above them 8 to 16 courses of eight bricks, each held by one band, small band, hoop or thin hoop. More courses pull harder, and you can add them while the fires burn. The banded and hooped courses step in as they go up, and a last course under small bands becomes the chimney head.
- **The hollow fire takes a flue on its back.** Click a finished, cold and empty forge with the hollow fire flue diagram, then pay its three stages with a chisel, a trowel and a wrench. Joined to a smoke stack, the forge heats up to 950 C on coke without a blower, and its smoke goes up the chimney. The same tools take the flue off again and give back all but the fire clay.
- **Brick flues lead the smoke from the forges to the stack.** The straight flue goes level or upright, and the flue junction is a brick frame open on all six sides, for corners and branches. You lay them like cast iron shafts, only with a trowel in your off hand: right click turns the flue, sneak and right click lays it, and the bottom of the screen says what it joins and which ends are open. To close a side of a junction, right click it with the trowel, and to open it again, right click it with a hammer. With Ctrl either of them works on the side opposite. It's free, and the last open side can't be closed.
- **A flue has to be closed all along before the stack draws through it.** As long as one side leads nowhere, the forges on that flue get no draught, and their smoke comes out of the gap instead of the chimney. The block info of the forge, the flue and the stack tells you which block is open.
- The smoke stack diagram makes the stack's intake and both flues at the vice bench. You can still make the flues in the crafting grid for the same price.
- **The hollow fire has a cleaning opening with a small cast iron door.** You open and shut it with an empty hand. On a forge joined to a smoke stack the open door lets the draught in, and you shut it when you blow the fire with a blower. The door is poured with the frame casting, which now takes 630 units of iron instead of 515, and the frame stage takes 5 iron rods instead of 4.
- **You can put out a hollow fire with a shovel and get its fuel back.** Hold left click on the fuel heap with a leaf lifted, or on the cleaning opening with its door open, and then the leaves can stay down. The fuel comes out one piece at a time, and the fire goes out with the last one.
- The puddling furnace can be mirrored. Sprint and right click turns the hearth, the firebox or the roof you hold to the other hand, and the parts you place after it follow.
- The handbook has a page on the smoke stack and its flues.

### Changed

- **The shear is a lever shear now, and it cuts when you pull its hand lever.** It has a long cast lever with the jaw at one end, lifted by an eccentric behind two pairs of gears. Lay a piece on the rest beside the blades or on the block under the lower blade, then right click the hand lever behind the big one. A clutch takes hold for one cut and the hand lever goes back, so every cut needs its own pull. A right click takes a resting piece back. The blades are fitted and taken off at the head of the lever, over the lower blade.
- A cut at the shear takes about a quarter of the work it took in 0.7.0, and the gears spread it over a longer turn, so a water wheel without a flywheel makes every cut, cold ones too. The four-bar pile at 1.25 is parted in one cut, without the second click. A server that never changed the shear's strength setting takes the new one.
- The shear has a new bill: four castings, with the side frames and the lever new. Its frame takes 5 bundles of bolts, two iron rods and two turned rods; the shafts take seven plain bearings, a cast iron main shaft, two turned rods, two spur gears, two pinions and 2 bundles of bolts; the cutter takes the lever casting, a forged lever for the hand lever, an iron rod and a bundle of bolts. The shear blades are cut from one steel plate.
- A shear built in 0.7.0 keeps working, with its blades and its stages. A piece that was under the blades is still there and is cut once the line turns, or comes out with the wrench.
- **You need a trowel for the flues in a furnace's chimney too.** In 0.7.0 you set them with bare hands. A flue laid in 0.7.0 stays as it stands, and you finish a half-built chimney with the trowel.
- With both leaves down and no air a hollow fire is damped: 600 C on coke, and its fuel lasts three times as long.
- Brickwork of 3 or more bricks takes mortar now: the hollow fire, the ladle's lining and the cast pipe passthroughs. The hollow fire and the passthroughs have new grid patterns for it.
- The lines under the crosshair are shorter and name the action alone, as in the base game: "Pull the lever" at the shear, "Fill the box" for the charging box.
- You can no longer lay a block against a side of a machine's part that faces another part of the same machine, for example between the parts of the twin tub blower or the static ladle.
- The workbench makes its masonry with the Craft button: the bed of the breast wheel, the brick bedding floor and the molten canal pieces. They no longer take a trowel or a hammer.
- The drawing table's search also finds a diagram by what you make from it: type "sole plate" to see every diagram that has its pattern.
- A pattern several machines need is on the diagram of each. The sole plate is also on the puddling furnace and drilling machine diagrams, the handwheel on the fittings, the coupling box on the wooden axle drive and the slide on the shaper. The boards for the sole plate and the slide lie in other squares than before.
- Some diagrams moved in the drawing table's lists, so that each stands near the point where you first need it. The roller blank diagram is now under Forming.
- The flask diagram now has all fourteen patterns of the long flask, for the drag and for the cope, so you draw one diagram instead of three. Their boards lie further apart on the bench than before.
- The brass bush blank is on the bearing diagram, which is now the bearing and bush diagram. The main wall box is on the structural casting diagram, and the shaft blank is on the gear blank diagram, now the shaft and gear blank diagram, which stands under Power and shafting.
- The diagrams these replace turn into the new ones in your world, wherever they lie.
- The bedding floor diagram is under Furnaces, and the drawing table no longer lists a trade that has no diagrams.
- Digging the bed out of a bedding floor with a shovel takes as long as digging gravel. In 0.7.0 it went about 13 times faster than that.
- A pipe or a machine reads a pressure under 1 atm in kPa, as `5.2 kPa`. Imperial reads psi as before.
- The handbook page on ore, lime and burden starts with where to find iron ore.
- A finished furnace or smoke stack says so once when its last piece goes on, and again when you sneak, sprint and right click it with an empty hand.

### Fixed

- **A stranger can no longer take the plate or key off your padlocked cast anvil.** They could also knock the key out. Working iron on the anvil stays open to anyone, and another player's reinforcement keeps the plate and key in as well.
- **Candles can no longer be lit inside another player's claim from outside it.** This went for a drawing table, a ledger and an office table.
- A shear that stopped after its cut tells you to wait for the stroke to end when you change its blades. It asked for a piece that was no longer in it.
- The coal in a hollow fire glows for as long as the fire burns. With both leaves down it used to go black. The coal in a lit firebox glows from the start too, before the furnace is hot.
- A twin tub blower on a weak drive, like a small windmill, blows evenly. It used to stall and race every few seconds, and the furnace or hollow fire on its main got its air in bursts.
- A rolling mill that a heavy or cold piece stops says the rolls need more than the shaft gives, and tells you to lift the top roll. It used to say that the shaft wasn't turning and that the pass would go on by itself.
- A cut on the lathe goes on for as long as you hold right click and look at the lathe. It used to stop when the turret moved out from under your crosshair, so you had to follow it.
- The lathe, the drilling machine and the shaper say when cuttings of another metal are in the way, name them and tell you to clear them out. They used to say that the place for cuttings was full, though one curl lay there.
- The lathe says at once why it won't cut. It used to show the cut at 0% until the tool had wound in.
- The lathe, the drilling machine and the shaper say that the shaft is too weak for its load when the line is overloaded. They used to say that there was no drive.
- A belly helve on a shaft that other machines already load to the full says the shaft is too weak, not that it isn't turning.
- The handbook's Created by lists name every ingredient, boards and other parts of several kinds too, and say carved only where you work with a knife. They also say that a casting pattern is kept and how thick a rolled piece starts and ends.
- The drawing table no longer lists diagrams that an older version had and this one doesn't, with a code for a name and a black picture.
- The search field of the drawing table shows the whole letter: the tails of p and y were cut off.
- A long part is cut off at the edge of its slot in the drawing table, the ledger and the workbench, where it lay over the slots beside it.
- An overloaded breast wheel tells you to open the sluice further only when that is enough to carry the load.
- The rolling mill, the shear and the belly helve write their torque in N*m, as the breast wheel and the shafts do.
- A breast wheel that is still starting says it is gathering speed, and an overloaded one says whether opening its sluice will help.
- The corner bricks the trowel closes in a furnace's lining no longer turn into banded bricks once the hearth is gone. Each corner gave a crowbar a wrought band nobody had paid for.
- The core boxes of the tuyere and of the hollow fire's stand pipe, nozzle, tue iron and blast valve are cut on the same diagrams as their patterns, not on the cast pipe diagram.
- The descriptions of ten diagrams name all the parts you can make from them, and the drilling machine's no longer names mitre wheels.
- A stack of burden with no composition on it, such as one taken from the creative inventory, no longer swallows a charging box or any other item the player picks up. The item vanished and the stack grew by as many burden.
- A hollow fire is drawn in the brick each of its stages was paid with, the leaves' lining too.
- The hollow fire's hint for lighting it says to hold.
- A cupola or a puddling furnace knows at once that a course was laid, broken, ironed or stripped.
- The puddling furnace names the stack foot behind the hearth when only that lacks casing plates or buckstays, or when a brick of it is missing or of the wrong kind.
- A band on the base of a smoke stack straps every brick beside the intake and the flues, and the banded base counts as finished.
- A band straps every brick of a course that has a gap one brick wide, and a brick laid back into a banded course takes its strap again.
- A banded or hooped course gives its iron back once when you break it brick by brick or blow it up. A course that falls into pieces keeps the iron on the largest one. When a brick, a pipe passthrough or a furnace part makes one course of two, the spare iron drops.
- A brick with a band or a hoop on it counts wherever the same brick counts bare. A band on the foot of a finished puddling furnace used to make it read 7 blocks missing. When the casing goes over a banded foot, the band drops.
- A click that pays a stage is taken anywhere on an unfinished hollow fire, puddling hearth, cupola or blast furnace hearth.
- A furnace top, a static ladle or a ladle support stays where its ghost showed it, also when a block stands in the cell across the face you clicked. It used to appear and then turn out not to be there.
- A finished machine can be reinforced with a plain right click on any part of it. With the plumb and square or a padlock in hand, some machines used to take the click for themselves.
- The pressure of an air pipe that feeds a furnace no longer jumps to the blower's highest pressure and back every second.
- A reinforced ladle, furnace part, casting bed, pipe, shaft or railing keeps everything it holds when somebody strikes it, and stays joined to its neighbours. What it holds drops only when it really breaks.
- A padlock on the molten canal's start keeps a stranger from pouring a crucible or a shank ladle into it.
- A second player at the workbench no longer skips or stops the step another player is working.
- A hoop, a band and the crowbar leave a brick course alone when any brick of it is in another player's land claim.
- One order in the order book holds up to 100 products, and the book tells you when it is full. The order book and the drawing table no longer save whatever a changed client sends them, so nobody can fill a world's save that way.
- Eleven settings that broke a machine or the block info at 0 no longer take 0.
- A furnace's build outline shows its empty brick cells in the brick it is laid in.
- A large machine, a vice, a drawing board, a cope, a workbench piece, a parked ladle, a size 2 pulley, an L21 line gear or the cap and courses of a cupola's chimney can no longer reach into another player's land claim. Machines that already do keep working.
- With a diagram in the workbench, boards laid for its work are no longer cut into cogs.
- Two breast wheels on one line each show the part of the load they carry themselves. A second row shows the load of the whole line, and Overloaded only comes when all the wheels together are too weak.
- Two breast wheels that push the line against each other say so.
- A breast wheel with its sluice shut, or with no water, no longer reads Overloaded. It says that the sluice is shut or that no water runs.
- Metal you spill beside another player's land claim no longer runs into it or sets a fire there.
- In another player's claim, or where he has a padlock or a reinforcement, you can no longer take away what stands on a canal tap, a parked shank ladle, a railing, a stair part, a candle or a charging box.
- If you break a breast wheel before you've laid its first course of brick, you get its block back. It used to give nothing.
- The tub blast machine reads "Blocked: nothing takes the air from the pipe" when it turns but its pipe is full and nothing uses the air. It read as blowing.

## [0.7.0] - 2026-12-29

### For worlds of the previews

- Copy the world before the update.
- The mold pedestal of the molten canal is gone. Take the mold off it and break it before the update.
- The one-piece helve face set is gone. Split it in the crafting grid before the update.
- Settings of a preview are reset to their defaults once.
- A finished puddling hearth broken after the update gives up to 31 refractory bricks and 5 mortar, a finished
  puddling firebox up to 57 and 7 beside the firebox itself.
- A cupola top already standing keeps its old form until the cells beside its chimney are free, and gives back by the
  new bill.
- A cold blast furnace's hearth left half built loads with its courses bare: line them with the trowel.
- A sand flask laid in creative before the update drops nothing when broken.
- A standing blast furnace shows a gap on each side of its taps. What hung there drops.
- A blast furnace is slower to heat after lighting and slower to cool: one that was making iron when its blast was cut
  keeps its fire for 20 game hours or more.
- The puddling chimney's earlier top, with the damper and pull in one part, is gone, standing or in the inventory. The
  furnace works again with flue blocks in its ring, the new top, the pull and the chain.

### Added

- Each of the cupola's nine courses takes a hoop or a band by a click, with a hammer in the off hand, one kind on the
  whole furnace. The two chimney courses take a thin hoop or a small band, the lower one first. A thin hoop also costs
  brick of the top's kind and mortar for its taper, 2 and 1 on the lower course and 7 and 1 on the upper; a band costs
  its iron alone. The crowbar takes an iron off and gives back what was paid.
- The trowel lines a course of the cold blast furnace's or the cupola's brick with refractory brick: one right click
  on a laid brick of the course, paid in refractory brick and mortar from the hotbar and the backpack. A common
  brick other than fire brick on a corner of the course turns into its plain banded brick, unpaid, so the lining runs
  round unbroken; the outline tints the corners the click closes.
- The cold blast furnace's hearth is built in common brick, and its two courses round the bore are lined with the
  trowel like the wall's; a hearth built before the update counts as lined.
- The cupola's hearth is built in common brick too, and its two courses round the bore are lined with the trowel for 6
  refractory bricks and 1 mortar each, as is the first course of its top, on a brick of that course beside the door. The
  cupola counts five courses to line, these three and the two laid ones, and does not form while one is bare. A finished
  hearth or top built before the update counts as lined.
- A cold blast furnace's wall round the bore may be common brick with a refractory lining, in place of refractory
  brick. The four bricks behind the throat, in the top course, may be any brick. A wall standing in refractory brick
  stays as it is.
- A common brick with no lining in that wall shows as unfinished, not as a wrong block. The hearth and the chat report
  say how many courses are still to line: "Courses to line: 3 of 8". The outline shows an empty cell of the wall in
  lined brick.
- The puddling chimney takes a new top and a damper pull. Set the cast top on the flue and bolt, plate and lever it,
  bolt the pull to the front of the stack's foot, then click the pull with chain in hand and a hammer in the off
  hand: one length for every 36 voxels, 5 to 8 by the chimney's height. A right click on the ring throws the damper.
  A crowbar held on the pull, or breaking either part, gives the chain back. A pulley or a gear in the chain's way
  refuses the chain.
- **The puddling chimney stands at 7 to 14 courses over its foot**, was 7. A course is eight hooped or banded
  bricks round a flue block of refractory brick standing upright, and over the last such ring the flue block goes on
  alone. A ring of fire or refractory brick may leave its middle open, except in its last course. The new chimney top
  is set on the last flue block and is refused under 7 courses or over 14. The outline shows the least chimney, 7
  courses with the lowest hooped and the top on them.
- **The cast valve can be made.** Its body is cast from the fittings diagram, its seat cut on the lathe and the valve
  finished at the workbench.
- **The lathe has a second hand**, its headstock and line shaft port at the other end of the bed. With the lathe in hand,
  right click turns it, sprint with right click mirrors it and sneak with right click places it.
- **The shaping machine has a second hand**, its line shaft on the worker's other side, chosen the same way.
- **The nail machine has a second hand**, its line shaft on the worker's other side, chosen the same way.
- **The shearing machine has a second hand**, its nest at the other end of the machine, chosen the same way.
- With Geology Additions, bog iron stone crushes to iron ore for the bedding floor, 2.5 pieces a stone on average: crushed iron, or Expanded Matter's crushed limonite. With Industrial Story it crushes to limonite nuggets, to be roasted and crushed as that mod's limonite is.
- With Geology Additions, the ironstone seam also lies in its mudstone and siltstone, and the hematite flat in its dolostone. Only newly generated land changes.
- The handbook pages of the lathe, the drilling machine and the shaping machine list what each one makes, under Makes: each part with the piece it is cut from.
- The belly helve's handbook page lists what it makes, and another mod can give its pad jobs of its own, one
  `padwork` job file each. A piece whose job is gone is given back.
- With Geology Additions, dolostone crushes to crushed limestone and is a flux, and the sand and stone of its rocks pay building stages. The stone through-wall boxes are not made of them.
- A finished ladle support standing under a furnace tap, its outer face toward the furnace, takes the iron and the slag straight into its launder.
- The tap over a ladle support names the launder, not the ladle, when the launder holds another metal, and the tap and the support both say when the metal in the launder has set.
- The outer end of a lined ladle support's launder is closed by a stop of fire clay while no canal opens into it; a canal laid to that face takes the stop away and breaking the canal brings it back.
- The rolling mill draws a fitted roll set of another mod's own family, from the set's item shape, at the middle of the stand; a stand with such a set was drawn bare.
- **The canal tap takes another mod's vessel.** A block or item that implements `IMoltenFillable` is set under the tap with a plain right click, filled from the run, and lifted with sneak; while it takes nothing the metal waits in the canal and the tap says so.
- Set iron in three sizes, all cupola scrap: a 75 u lump and, of decarburized iron, a 25 u chunk and a 5 u bit, the lump also of pig iron. None is forged.
- **Cast iron parts melt again in the cupola.** With the shutter up, a right click on the charging door drops in one casting of pig or cast iron, one worked at the vice bench or on a machine tool (less what was cut off), or a cast column, beam, bracket, grate stair or bolted pulley.  The parts no longer count as scrap: the charging box refuses them. A part goes down with the sound of a hopper.
- A block or behaviour of another mod that implements `IFurnaceHeat` heats the puddling furnace from a firebox cell, after the fuel beds; a source that gives less than asked leaves the fire settling lower, and one that gives nothing lets it go out.
- The riveted valve and the riveted pipe passthrough (bend) are craftable under the fittings diagram at the vice bench: the valve takes one riveted straight and its gate's two castings, a cast frame and a cast gate moulded in the small flask, the bend passthrough one riveted bend and two bricks.
- **A pit is named on the block** (`pit` attribute: `diagram`, `sand`, optional `name`): another mod's flask stands in a dug pit under a diagram, and two blocks that name one pit are reported in the log, as is a pit with no `diagram` or no `sand`, which is left out.
- A tool mould's `moldFit` attribute (`oversize` or `small`) and the `config/moldfits` lists of any mod decide whether the canal tap takes it, and the clay heat gate follows; iiex lists `anvil` and `helvehammer`.
- A sand-casting pattern names the metals it casts, in its tooltip: millwork (the shaft, the gear blanks, the coupling box, the pulley and the roller blank) takes cast iron only, the brass bush blank brass, every other pattern pig iron or cast iron. Any other metal shakes out as its own bits.
- The iron breast wheel on one rapid stream gives 15 hp, twice as much as before. At full sluice it holds its starting torque up to its rated speed and gives its full power from there.
- The blast furnace hearth is listed in both creative tabs once for each common brick colour, drawn in that colour in the slot, the hand and on the ground; a hearth picked with the middle click keeps its colour, and the handbook holds one page for all of them.
- **The Office Table**, `iiex:crafting-officetable-*`: the legs are crafted from 4 planks and an iron nails and strips, and the placed frame takes a top of the same. A plank and nails make it the drawing table and a book makes it the Order Ledger. Both bills read through it. A drawing table or ledger from before it, placed or in a bag, gives back the legs and the top its frame held. Another player's reinforcement keeps a table's board or book where it is.
- **The Order Ledger**, `iiex:crafting-ledger-*`: the office table with a book on it, with candles fitted after. Put a diagram or an item in it and the window adds up the whole bill by department, shows it as a list or a chart, and keeps it as an order in a book shared by every player with access: take, tick, complete into a history of 50, copy back to a draft. Each order is written with one charcoal or coal. Its handbook page and wiki page are new.
- **Ledger: wrought iron to ore or to the puddling furnace**: the ledger's bill follows the iron plates, rods, ingots and nails of Stores down to the Bloomery (the blooms, the ore of any iron mineral and the charcoal, read from the game's own recipes and ore properties) or, by a button on the group, to the Puddling furnace (balls, pigs, heats, fettle and fuel), whose pigs join the Stores line of pigs. In ru and uk the puddled ball is named apart from the bloom, as "puddled bloom".
- The Bill section of a handbook page reads iiex's own work: the Foundry from the loaded patterns (pours, pieces, units, flask, green sand and cores), the cupola's units cast, metal charged in boxes and pigs, and coke in boxes, another metal's melt in a crucible, die jobs, mill feeds and core drying; a pour over the hearth pool is flagged for the ladle.
- The two-bloom rod pile, `iiex:stock-bloompilerod`: two shingled blooms laid end to end in the crafting grid. The belly helve welds it into a No. 2 iron rod in 20 blows.
- A vanilla anvil of tier 2 or better takes the three bloom piles hot, and the vanilla helve works each into its ingot, rod or plate at No. 1. The hand hammer is refused on them, as on a puddled ball.
- The rod pile, `iiex:stock-rodpile`: four merchant bar halves, or four square bar halves of No. 2 or better, laid two on two in the crafting grid. One pass at welding heat in the grooved set's 2.0 groove welds it into an iron rod, one grade above the lowest half.
- The shear cuts a four-bar pile left at 1.25 in the grooved set, too long to reheat, into two two-bar piles at the same gauge, grade and heat, in two strokes with a click on the nest between them, and each rolls on.
- The shaper's worked parts, planed or bored at the bench: `iiex:shaper-ways`, `iiex:shaper-ram` and the toolhead's `iiex:shaper-swivel`, `iiex:shaper-toolslide` and `iiex:shaper-clapper` on the bench top, and `iiex:shaper-saddle` in the vice. The saddle is worked from `iiex:castslide`, as the lathe's cross slide is: a blank that several vice routes take opens a dialog to pick what to work it into, and the pick stays on the blank while it is half worked.
- The shaper is built in four stages: the frame, then the table with its raising gear, the drive with the crank set and the rocker, and the ram with the toolhead, each paid on the block with a hammer. A broken shaper gives back what its paid stages took.
- The shaper's frame, laid at the workbench from `iiex:diagram-shaper`, which stays with the player: the cast frame, the planed ways, the standard casting and three bundles of bolts, then a wrench and the scraper. Its crank set, `iiex:assembly-shapercrank`, is a turned rod and two brass bushes at the same bench, with no grease.
- The shaper's castings: the frame (the bed and the west cover), the ways, the rocker, the ram and the toolhead's swivel and slide poured alone in the long flask, closed under the cope, the toolhead's clapper in the small flask, and the standard and the table in the pit flask. The ram is cast around a dry core, `iiex:drysandcore-castshaperram`, rammed in a core box carved at the bench. Each pattern carves from `iiex:diagram-shaper`; the ram's pattern comes with two loose pieces, the standard's with six and the table's with one.
- The drilling machine's worked parts, planed or bored at the bench, the head frame and the sleeve in the vice and the rest on the top: `iiex:drillpress-column`, `iiex:drillpress-table`, `iiex:drillpress-head`, `iiex:drillpress-headframe`, `iiex:drillpress-upperbearing`, `iiex:drillpress-sleeve`, `iiex:drillpress-headcone`, `iiex:drillpress-basecone` and `iiex:drillpress-brackets`. The column and the table are planed, the rest bored by chisel and hammer, file and calipers, and the sleeve's rack teeth are cut before its foot is bored; the cones and the brackets are bored in one route for both their pieces. The tie and every bolt hole stay as cast.
- The drilling machine's castings: the tie, the column, the table, the head frame, the upper bearing and the sleeve poured alone in the long flask, closed under the cope, the head cone, the base cone and the brackets (the top and the foot bracket as one pour) in the small flask, and the head in the pit flask. The column and the head are cast around dry cores, `iiex:drysandcore-castdrillpresscolumn` and `iiex:drysandcore-castdrillpresshead`, rammed in core boxes carved at the bench. Each pattern carves from `iiex:diagram-drillingpress`.
- The drilling machine is built in ten stages: the frame at the workbench, then the column, the brackets, the table, the tie on its bearing, the drive shaft with the base cone, the head, the head shaft with the head cone, the spindle with the sleeve and the capstan handle, and the belt, each paid on the block. The bolted stages take a wrench, the stages with plates or rods a hammer. A broken drilling machine gives back what its paid stages took. The small mitre wheels are not paid yet.
- The machine drill, `iiex:machinedrill-steel`, the bit the drilling machine cuts with: forged from one ingot of steel, 300 jobs, and not taken by a cutting machine.
- The rolling mill pays one apron casting, `iiex:cast-rollingmill-apron`, twice, at the front and at the back; the back apron casting is gone.
- Spent tools: a thread die, machine cutter or machine drill worn to zero durability becomes `iiex:spentthreaddie-{metal}`, `iiex:spentmachinecutter-{metal}` or `iiex:spentmachinedrill-{metal}`, which no machine takes. A chisel with one in the crafting grid gives bits of its metal: 8 from a thread die, 10 from a machine cutter and 4 from a drill bit.
- The hollow fire's ten castings, `iiex:cast-hollowfire-{part}`, each poured from its own pattern, the four tuyere parts (stand pipe, nozzle, tue iron, blast valve) on end in the pit flask around a dry core; the patterns carve at the bench from `iiex:diagram-furnace-hollowfire` (six) and `iiex:diagram-furnace-hollowfireair` (four).
- The hollow fire block: a brick body on a platform with two door leaves, each lifted by a click on the leaf, its lever or its pull chain and dropped by the next, and a blast valve, each staying where it is put.
- The hollow fire works: stock is laid on the place under the cursor and taken back at its mouth past a lifted leaf, coke goes in up to 8, a firestarter or torch lights it, and it burns coke and soaks the stock by game hours, blown by a vanilla bellows set against its east end. A lit fire is heard burning. Its block info names the heat, the blast, the coke and each piece.
- Piles are joined cold in the crafting grid and heated whole in any fire they fit: two shingled blooms side by side make `iiex:stock-bloompile2` (4 x 2 x 5, 100 u), four two on two make `iiex:stock-bloompile4` (4 x 4 x 5, 200 u), and four merchant bars or four square bars make `iiex:stock-pile4`. The belly helve's pad takes a bloom pile whole and refuses a lone bloom with "A lone bloom is finished: join two or four in the crafting grid".
- A four-bar pile rolled on the grooved set to 1.0 is cut at the shear to four square bars, and rolled on the flatwide set it makes a vanilla iron plate.
- The vanilla forge takes rolling stock that fits its 10 by 10 floor: every stock piece is `forgable` and laid on the floor, and a piece over 10 long or 10 wide is
  refused with "That piece is too big for the forge." The iron rod is `forgable` and laid on the floor the same way.
- The lathe's long-flask castings: the bed section (five go to a bed), the saddle with its apron, the headstock base, the
  front and rear headstock standards, the poppet with its clamp plate and the faceplate. Each is poured alone, closed under
  the cope, from its own pattern carved from the lathe's diagram; the saddle's pattern comes with three loose pieces, the
  bed section's with two, and the poppet's and the faceplate's with one.
- The lathe's small castings: the swing plate and the two small bearing brackets in the small flask, the large bearing
  bracket and the cross slide blank in the floor flask, and the half sole plate, two to a pour, in the floor flask. Each
  has its own pattern carved from the lathe's diagram.
- The lathe's worked castings: the bed section planed along its ways, the two guide screw brackets and the drive bracket
  bored, the cross slide planed and bored, the saddle planed and its nut threads chased, the two headstock standards and
  the faceplate bored, and the poppet bored and planed. A plane is scraper then file, a bore is chisel, file and calipers.
  The swing plate, the headstock base and the half sole plate are used as cast.
- The lathe's spindle set and feed screw. The set is laid at the workbench from the lathe's kept diagram, a turned rod,
  two brass bushes, and worked by calipers, scraper and bare hands. The feed screw is a turned rod cut with the
  screw plate and filed at the vice.
- The lathe's frame and stages. The frame is laid at the workbench from the lathe's kept diagram, six half sole plates, five
  bed sections, the headstock base, the two headstock standards, the bracket and six bolt bundles, and worked with a wrench
  and a scraper. Four stages follow on site, each with a hammer: the spindle group, the gear group with its drive and back
  shafts, the turret castings with the saddle, cross slide, swing plate and feed screws, and the turret's forged parts. Until the last stage is paid the
  lathe takes no piece, cutter or hold. The lathe is out of the creative-only state.
- The shearing machine is built in three stages. Its frame is laid at the workbench from the shear's diagram: the four soles, the blade standard and the two housings as the shear's own castings, poured from their own patterns, with 6 bundles of bolts, 12 iron rods for the feed table and a turned rod for the fulcrum pin, then filed and wrenched down;
  the shafts stage takes four plain bearings, a cast iron main shaft, a turned rod, two coupling boxes, a spur gear
  and a pinion; two iron rods fit the cutter. It takes no stock and no blades, and adds no load to the run, until the last
  stage is paid, and it passes no drive between its two shafts until the shafts stage is. Its drawing and the blade set's are the detailed ones.
- The rolling mill's five castings, each poured from a wooden pattern carved from the rolling mill's diagram: the bed and
  the apron in the long flask, the standard and the pinion stand in the pit flask, and the chock in the small
  flask.
- The rolling mill's standard and chock worked at the bench: each is scraped and filed to a scraped stage, the standard's
  slide grooves included. On the top the standard's screw box seat is cut and the pinion stand's bearing seats are chipped
  and filed. The chock is scraped at the vice. The bed and the aprons are used as cast, with no bench work.
- The rolling mill's smithed parts: the screw's blank, the wrench, the nut plate's blank and the screw box's brass blank,
  each forged at the anvil from one ingot. At the vice the nut plate's screw hole is drilled, chiselled square and filed,
  and the screw box is chiselled to its hexagon and filed from a blank whose bore the lathe has threaded.
- The rolling mill's screw, chock and safety cap as items, the lathe's outputs: the screw is the smithed blank threaded, the chock the
  scraped chock bored. At the vice the chock takes two hand-drilled stud holes and becomes the safety cap. The lathe bores the chock, cuts the screw's thread
  and threads the screw box blank's bore, each by the held turret. The scraped chock has its own drawing.
- Crushed limestone, the burden's flux in place of quern lime. The vanilla pulverizer breaks limestone, chalk and marble stones to it with
  copper caps, one per stone, and the bedding floor lays it as flux; lime keeps mortar and vanilla's uses.
- The cast anvil's horn bends sheet and strap: a hot iron rod or plate laid on the horn with sneak + right click is
  struck with a hammer, one blow a swing, and counts a hit only at its working heat (741 C for iron). A hoop and a
  thin hoop take 5 blows, a band 7, the cupola cap cone 7 from two plates, and the shank ladle bowl 5, 3 and 2 from one
  plate. A blank that several parts take (a rod, two plates) opens vanilla's smithing picker to choose the part; a piece
  taken off part-bent goes back on its own part where it stopped. The iron rod now heats in the forge. The hoop, thin hoop and band recipes of the horn, the cone and the bowl are turned away from the hand grid,
  the bench and the vice. The cone and the bowl are new items.
  The cupola cap is also made from the cone and four iron strips, and the riveted shank ladle takes the bowl in place of
  a plate.
- The burden item is six laid ore and lime items in one item of two charge units, 1/16 m3 as a fuel item, about 48.5 u of
  iron on a standard bed; its stack is 64. The bedding floor counts its digs in burden items, 16 a dig, and returns the
  laid items under the last one when the bed is dug out. The blast furnace melts the burden that came down with the
  carbon, and its heat law takes a reference per fuel and a wall loss that grows as the burn slows.
- The blast furnace reads a round, not the lowest slice of its columns. Each charged band carries the round it came in
  with, the core counts rounds on the first fuel laid after burden, and the melting zone is the oldest round still holding
  carbon. Carbon burns and burden melts across the zone's columns in proportion to what each holds, gas rises through
  every column that holds charge, and a zone every column of which hangs burns nothing until the blast is raised or the
  hung piles are broken. A full door round of 25 coke and 128 burden melts steadily on the tubs.
  A flame far over the melt point tightens the shaft, raising its blast resistance, and the gauge reads the tuyeres that
  are fed.
- The banded brick: wrought bands round the faces of a furnace wall brick that show outside, one block a brick that
  picks its kind (face, corner, end) and side from what stands beside it. Bands are struck from an iron rod with the
  hammer, then crafted onto a brick or used on a placed brick of a furnace wall to band it in place. The cold blast
  furnace's lining and stack take it. The small band goes on a ring only, eight bricks round an open cell. A band goes
  round a ring by one click, each brick strapped by its place in it, and an open lined side takes it and keeps the
  lining. A crowbar takes a course's iron off, one of each kind back, and a lined brick stays lined.
- The hooped brick: the same for the round furnace towers, one block a refractory tier, with a thin pair for a stack.
  Hoops are struck from an iron rod, then crafted onto a brick or used on a placed refractory brick, one a course. The
  cupola takes it.
- The cupola cap, a sheet-iron cone over the cupola's throat made of two plates and four rods.
- A dried shank ladle in hand is filled with molten metal by `/exmod molten <metal> <units> [temperature]` for a creative or op
  player, so a pour can be tried without a lit furnace; it carries the metal and cools as a furnace-filled ladle does.
- The shank ladle replaces the molten barrel: 600 units on a shank, cooling at 6 C a game hour (about 45 at iron heat, vanilla scaling it with temperature) and pouring 50 units a second, picked up and
  carried with its contents. A placed or parked ladle takes two cells, the bowl's and the shank's, the shank toward the
  player who sets it down. It comes off the workbench diagram craft daubed and wet, refuses the tap and any pour, and
  dries in a campfire as a firepit cook at 600 C for 45 s.
- The cast ladle bowl, 700 units of cast iron poured in a small flask from its own pattern, replaces the cast barrel.
  At the workbench its lugs are drilled with a hand drill, the shank is hammered on and the bowl daubed, which makes the
  cast shank ladle.
- The slope runner: one block laid whole over ten cells carries molten metal down one block; the drop at its end
  pours into a canal start, which starts the level canal below. Crafted at the workbench from the molten canal diagram
  at the cost of ten slope pieces.
- The charging box: a sheet-iron box carried in both hands that holds one load of one material, 12 items of coke or
  burden, or for metal a quarter of the cupola's metal block in units. Right-click with stock in the other hand fills it
  to its measure; it shows heaped once it holds anything. Right-click on a pile of pigs fills it with up to 10 whole
  pigs.
- The tally board on the charging door, beside the lever: a selection box with no click, whose block info shows the
  round (1 coke box, then 5 burden boxes), the box due and the courses loaded. The door's block info names the box due;
  a box tipped out of turn tips in like any other.
- **Grating stairs**, `iiex:castiron-gratestairs-*`: an open stair with no brick, two grating treads on a pair of raking strings of cast buckstay, so a flight reads as one stair and is seen through. Joined in the crafting grid from a floor grating, 2 Buckstay castings and a bundle of bolts with a hammer. It takes the raking railing on either side or both, turns with a wrench, takes the chisel while bare, and gives back itself and its railings when broken.
- The raking railing goes on any upright stair: the game's brick, plank, stone, path and shingle stairs and the slag brick stairs take it as a railing, `iiex:castiron-rakingrailing-*`, standing in the cell above on the side aimed at. A second on the other side, aimed at the stair or at the railing, rails both; a side already railed or an occupied cell above refuses it, an upside-down stair refuses it, and a block that is no stair says "A raking railing goes on stairs". The railing gives the item back when broken or when its stair is broken or turned.
- A railing in hand shows where it would go: the straight and the raking railing are drawn as a ghost on the edge or the side of the stair aimed at, in red where the click would be refused.
- A railing comes off again: with the wrench in the main hand, `shift` and `rightmouse` on a railed iron-tread or grating stair, a standing raking railing or a level railing takes off the railing on the side aimed at, one a press, and gives it back (a `both` railing keeps the other side; the last one removes the block). A plain right click still turns the stair, rails with it.
- **The iron-age furnace chain**: the cold blast furnace and the cupola, charged in layers from the top and blown from below, and the puddling furnace.
  The burden descends against the rising hot gas (a counter-current model), so charge
  order, fuel carbon and blast supply all matter; a starved or chilled shaft stalls
  recoverably instead of vanishing its contents.
- **Sand casting**: a moldable casting bed, reusable patterns that carry the mold
  shape, and cast-iron machine parts and gears.
- **Molten-metal network** - canals and cells that carry tapped iron per block, cool
  in place, glow while hot, and can be chiselled back out once hardened.
- **Mechanical-energy (MP) network** for cast-iron machines: flywheels store energy as
  spinning inertia (not a battery), transmissions gear it, and the rolling mill spends
  it forming stock through roll-set tooling.
- **Tub Blast Machine** - the iron tier's only air source: a mechanically driven pair of
  bellows that cold-blasts a furnace from an axle.

### Changed

- The shaping machine cuts one tooth of a gear at each stroke of its ram and turns the blank as the ram comes back. It cut
  two, so a gear now takes twice as long.
- Machines, furnace parts and other blocks of more than one cell show nothing in the hand, and neither do castings,
  patterns and parts big enough to hide the view, nor the frames, standards and beds of machines. The arms hang as with
  an empty hand. The slot and the piece on the ground look as before, and the shank ladle still shows.
- The cupola's top is built of brick of your own kind, not fire brick: six stages, with 48 common
  bricks and 8 mortar, the first course bare until the trowel lines it. Without hoops its chimney stands in its full brick, the steps and the square head with it,
  before any iron is on. The hoops and the cap are no longer stages of it, and its bolts go into the first course.
  A top built before this keeps its hoops and cap and loads finished. Its cap sits one block higher; where a block
  stands there, the cap is not drawn until the block is gone.
- The cupola top's chimney is drawn on its new shape, hooped or banded by the irons on its courses, with its boxes to match.
  The cap is set on a top by hand, with a hammer in the off hand, once its upper chimney course has its iron; the
  crowbar takes it off, an older top's too.
- The cupola's chimney goes up over a roof by as many as six more courses: a thin hoop on a hooped chimney or a small
  band on a banded one, clicked on its head with a hammer in the off hand, with 4 or 3 bricks of its kind and 1 mortar.
  The cap moves up with the head. The crowbar on the head takes the cap off, then a course at a time, all given back.
- The cupola takes brick of any kind in its laid courses, hooped or banded. The brick in the middle of each side is
  lined with a trowel, or is refractory of tier 1 or better. The top claims the three by three its chimney stands in, up
  to the head, and each further course claims a three by three more.
- A course of a cold blast furnace's wall is what the furnace has at that height. A wall built against the furnace is
  banded and unbanded on its own.
- A broken cold blast hearth gives back one band for each banded course of its foot, and the bricks and
  pass-throughs of those courses come off bare.
- The puddling furnace's stack foot is laid in one kind of common brick, and its bore, the floor
  under it included, is lined by trowel for 15 refractory bricks and 2 mortar. Refractory brick laid in a wall or the
  floor counts as lined.
- A wall of the puddling furnace's stack foot takes its casing plates and buckstays once that wall is laid, whatever
  its floor and the other walls hold. The outline of a casing iron shows red wherever the click is refused.
- The banded brick of a cold blast furnace's wall above the foot leans in once the hearth part stands. Its selection,
  collision and breaking cracks follow the lean, and weather snow does not settle on the ledges.
- The ring of bricks over the puddling furnace's hearth takes a thin hoop or a small band, one kind on the whole
  chimney. Each course is its own eight bricks: iron and crowbar leave a wall against it alone.
- Once the lined bricks on both sides of a corner of a lining course stand, the corner brick is drawn with the
  missing corner of refractory, so the lining runs round unbroken. A lined face brick drawn upright over a solid block
  cracks as it is drawn.
- The cold blast furnace's top part is a square top of one kind of common brick, the player's choice, and drawn in it:
  two courses round the shaft, then a stepped chimney two blocks high over the throat with a corbelled head. It takes
  46 brick and 6 mortar in place of the refractory and fire brick, the bolts of its first course go in with that course,
  and it takes no bands as a stage: its two lower courses are banded by hand with a band, the three above with a small
  band.
- The cold blast furnace's chimney takes its whole room, three blocks by three over both its upper courses: nothing else
  stands beside it there, and the top is refused where a block is in the way.
- The puddling chimney's new top leaves the block over its damper plate free. A block there does not hold the smoke.
- A furnace top standing from before whose chimney has no room says "The chimney has no room", and takes its new shape
  once the room is clear.
- **The cupola hearth is built of common brick and lined with the trowel.** It takes 50 common bricks of one kind and 8 mortar, drawn in the kind paid, and its last stage of hoops is gone. A hearth already built keeps its hoops, gives them back when broken as before, and reads as built of tier 1.
- The cupola's open door takes pigs, chunks, bits, scrap, coke and charcoal from the hand, one a click, as it took cast
  iron parts, so a cupola runs without a charging box. On the tally board every 750 units of metal by hand count as one
  metal box and every 12 coke or charcoal as one coke box.
- The puddling hearth is built in common brick: 22 bricks of one kind (any fired colour, fire brick or refractory) and
  5 mortar, was 40 refractory bricks and 7 mortar. The kind paid first is the one the later courses take, and the
  hearth is drawn in it.
- The puddling firebox is built in common brick. It is made from 6 bricks of one kind (any fired colour, fire brick or
  refractory) and 1 mortar, was 11 refractory bricks and 2 mortar, and its stages take 42 more of that kind and 7
  mortar, was 79 refractory bricks and 11 mortar. It is drawn in its brick as an item and when placed, and gives that
  brick back when broken.
- **The puddling hearth and firebox are lined by trowel once they are built**, one course a click: 6 and 8 refractory
  bricks for the hearth's two courses, 14 and 9 for the firebox's, and 5 mortar in all. The furnace does not light while a
  course is bare. A hearth or a firebox finished before the update counts as lined and reads as tier 1 throughout.
- The hollow fire's air line is drawn at the size of the blast main, and its reducer and blast cock are now named
  stand pipe and blast valve. A standing fire takes the new shape when it loads and keeps its stage, its valve and
  the pipe joined to it; the six boxes over its roof are gone. Its air fittings take 12 bolt heads, was 16. The stand
  pipe casting takes 535 units, was 190, the nozzle 255, was 60, and the blast valve 185, was 40. A casting you hold
  is the same item and serves as before, a flask already pressed takes the new units and a part poured one needs the
  balance, and a finished fire gives back the heavier castings when broken. The nozzle
  and blast valve castings stack to 8, was 32, and the stand pipe casting to 4, was 8.
- The puddling chimney top casting is at its own size and takes 681 units, was 1338. A casting you hold pays the same
  stage and weighs the new amount, and a flask already pressed takes the new units. It stacks to 2, was 1.
- The arches over the blast furnace hearth's taps are three blocks wide, and the eight cells beside the taps are free: a
  standing hearth gives them up when it loads. The hearth takes 52 common bricks and 8 mortar.
- The belly helve's face set, forged as one item from six iron ingots, is now two: the helve hammer face (two ingots)
  and the helve hammer pad (four ingots, or quickest from two iron plates laid on the anvil). The last stage takes one of
  each, and a helve already standing gives one of each when broken. A face set left half forged has no plan any more, and the
  work may show the outline of another part.
- The puddled ball is smaller, as drawn: four lie in the forge and four in one short place of the hollow fire.

- A blast furnace or cupola top goes over the shaft from whichever brick round the opening you aim at, its door to the
  side aimed at or the side you turned it to.
- The piece in the rolling mill, in the shearing machine and on the cast anvil's horn casts a shadow.
- A machine in hand that can face more than one way is turned with a right click and placed with sneak and right click;
  sprint and right click gives its other hand where it has two.
- The breast wheel goes down with its gear side and port on the far side, and sprint and right click brings them to the
  near side.
- The tub blast machine goes down across the view, its counter toward the player, its axle on the far side and its pipe
  end to the right; sprint and right click puts the pipe end to the left. Either hand drops and picks the same item.
- The blast furnace hearth goes down with its iron tap toward the player; it came to the right hand.
- A shaft furnace's top or a puddling roof put over its hearth takes the hearth's side, whichever way you look.
- Set iron and set slag in a shaft furnace's hearth keep the colour of their heat from 550 C, give light by it through the hearth and an open tap, and darken as they cool. The charge pile and the hearth draw hot material as heated textures in 50 C bands, and coke and charcoal as embers from 850 C.
- Hot metal lying in a block (on a workbench or rack, in a seat, in the hollow fire, the scrap of a charge pile, the pigs and balls of a puddling hearth) is a softer red, near the colour of a bar on the anvil.
- **The cupola has no slag tap.** Its slag floats on the iron and leaves by the iron tap after the last of it, into a ladle, a canal or onto the floor. The hearth holds 8 960 u to the tuyeres, about 8 670 of it iron; it warns under 640 u of room, and the charging board names charged iron that will not fit. A cupola already standing keeps its fire, charge, pool and paid stages; the fire clay, bolts and plate built into its slag hole are not handed back. A canal or ladle under the old spout stays where it is.
- Scrap gives back only the metal in the item, its smithed voxels in whole bits: an anvil key is 40 units (100 before), a worn thread die chisels into 8 bits, a worn machine cutter into 10 and a worn drill bit into 4 (16 each before), with no mill scale beside them. The anvil key and the spent thread die stack to 32 (16 before).
- A lit firebox bed, in the puddling firebox, glows by the heat of its furnace's chamber, and one with no furnace draws cold. The hollow fire's lit coke glows by the fire's heat and its stock takes the colour of its own heat from 550 C. Coke and charcoal draw as embers from 850 C.
- A hot piece shows its heat on the workbench,  on the nail, bolt and rivet benches, turning in the lathe and as the metal in a carried shank ladle, and darkens as it cools.
- The puddling hearth shows its temperature: the bath, liquid, boiling or set, is drawn as heated iron in place of lava and reddens, turns orange and yellows with its heat, a set bath still lights an open door, and the pigs, chunks, fettling, tap canal, grains and balls take the colour of their heat from 550 C. The cinder skin stays dull.
- A built ladle and ladle support leave a click they have no use for to the held item instead of swallowing it.
- Set metal gives one bit for each 5 units and nothing for less, and the chisel takes a shank ladle out at 5 units a bit, as breaking it does.
- A canal tap or a ladle pouring onto a floor gives only what the floor takes, and the stream stops when it is full.
- A row of the casting bed gives the slag past its last whole brick as slag lumps.
- The shearing machine says why it will not fit or give back its blades.
- A worn-out thread die leaves what its `wear` or `machinetool.spent` attribute names. A die of another mod with neither leaves nothing; the bench no longer takes the spent item from the die's code.
- The nail cutter, the riveter and the bolt cutter read their work from job files (`config/jobmachines` and `config/jobs`): a die is any item a job names in `needs.tool`, and the `machinejob` and `benchcut` item attributes are not read by them.
- The nail cutter's front frame is drawn whole: its east post, the lintel over the plate and the sill under it were missing.
- A die of another mod fitted in the nail cutter, the riveter or the bolt cutter is drawn from its item's own shape, and so is a piece in work the bench has no drawing of.
- A set puddling bath is broken out with chisel and hammer through the main door, not raked out with an empty hand: each hit takes a lump, a chunk or bits of its iron for the cupola, the last one bringing the tap cinder, and breaking the hearth drops the same iron; a live bath gives one tap cinder, and a fettled, uncharged hearth gives back its fettle.
- The puddling furnace's door lever and its hand chain raise and lower the main door, as the hollow fire's do.
- A lined brick that wears no band no longer offers the crowbar the band of the course beside it.
- A puddling furnace's cinder tap leaves a click with an item it has no use for to the held item instead of swallowing it.
- A ladle or crucible poured by hand into an open flask may start on the spout or on any pressed piece; a flask with its cope shut takes it at the pouring box only. Metal shows in a flask's runners only where a canal fed it.
- A blast furnace fed burden off its lime runs up to 300 C colder; short of lime it also loses up to 30% of its iron to the slag, and lime over the band makes more slag. The band is 3% to 8% on charcoal and 4.5% to 20% on coke, and the charging door grades the burden in the melting zone by the fuel burning there.
- A canal plate is fitted by hand: plate in the main hand, hammer in the off hand, sneak and right-click near a joint. A see-through plate shows the joint first, red with the reason when it cannot go there. It was driven with a plain right-click; in creative it still is, and the plate is no longer used up there.
- Machine metals show how each part was made: cast, finished where it slides or turns, forged levers and links, plate trays and steel cutting edges.
- A part about to be fitted shows pale, and red where it cannot go on. A pulley or line gear on a shaft shows alone, without the shaft it goes on.
- The oval and round grooves of the grooved rolls are cut with sloped sides, so the round pass closes round the bar instead of as a square-cornered slot.
- The machines' cutting tools need steel: the machine cutter, the drill bit and the thread die are forged from a steel ingot only, the shear blades take two iron plates over two steel plates, and the nail cutters and the rivet and bolt dies one iron and one steel plate. An iron cutter, bit, blade set or thread die already in a world keeps working and still gives its bits when spent; no recipe makes it, and the creative tabs and the handbook no longer list it, new or worn out. The file, the scraper, the hand drill and the screw plate are still made from iron or steel.
- Plain bearings stack to 4, where they stacked to 1: the shearing machine's frame stage fits the hotbar.
- The nail machine, the heading machine and the bolt cutter refuse a die of another machine when it is fitted: the die stays in the hand and the message names its machine.
- Every molten canal piece and the slope runner are laid with a trowel in the off hand: right-click turns the see-through shape to its next placement and sneak with right-click lays it, for one use of the trowel, a whole slope runner included. Nothing is laid without a trowel. A laid piece is never turned again, by the wrench or by a neighbour, and a pickaxe breaks it and gives it back whole, a slope runner with the metal set in it.
- A lit cupola's board calls a coke box only when the coke standing in the bed is under 4 items, not when it falls under the well and 4 items. A heat of 140 metal boxes now takes one coke box after the bed instead of sixteen, and heats of up to 100 boxes take none.
- A torch held to a charged, cold cupola or blast furnace with no blast arriving is refused, "No blast reaches the tuyeres, start the blower first", and the hover names the blast instead of the coke; a furnace still over 500 C takes the flame as before, and a running one whose blower stops banks as before.
- A refused torch says why at every furnace and fire: the shaft furnaces, the puddling firebox and the hollow fire tell it once while the button stays down, and the torch is kept.
- A value in iiex's section of `ex_values.json` or `ex_recipes.json` that was never changed now takes the new default of an update. A section an earlier preview wrote carries no record of its defaults and is reset to them once, tuned values included.
- **Plated pipe is riveted pipe.** The pipe family, its cap, its tuyere and its diagram carry the name `riveted` in code, item, recipe and lang: `iiex:pipe-riveted-*`, `pipecap-riveted`, `riveted-tuyere`, `diagram-pipe-riveted`, shown as "Riveted pipe" ("Клёпаная труба", "Клепана труба"). The plated shank ladle is the riveted shank ladle likewise. A world saved on an earlier preview resolves the old blocks and items to the new ones, with the cap, fasteners, a hearth's saved tuyere and a canal tap's parked ladle; the config entries `PlatedPipeBurstPressure`, `PlatedPipeThroughput` and `PlatedPipeAirThroughput` are `RivetedPipe...` and a file written by an earlier preview starts from the defaults.
- An open charging shutter costs the cold blast furnace and the cupola 10 degrees, not 100, so a cold blast furnace on tub blowers melts with the shutter up.
- The sand casting bed's block info prints the metal line of the row or the channel under the crosshair only, and the pigs and castings ready share one line, so it never runs past six lines.
- A belt strings between pulleys up to 8 blocks apart from shaft to shaft, where 5 was the most, so a shaft on the floor above drives a machine below.
- Machines and structures can be made louder: `.exmod sound` takes 0 to 3 in tenths, each player's own, saved with their other display settings. The squeal of a slipping belt follows it at once.
- The charging box is made at the vice bench from the bedding floor diagram, out of 2 iron plates and 1 iron rod worked with a hammer, and no longer in the hand grid.
- The wall box pours two, open face down, in the pit flask as well as at the floor and long flasks.
- The rolling mill's apron stands four to a pour in the pit flask, two with the canal on the right, as well as in the long flask.
- The take-off standard, the beam and the belly helve's standard pour one at a time in the pit flask as well as in the long flask, the belly helve's stock and anvil as well as at the floor flask.
- **Railings stand as one block with posts.** A railing is one block in a cell that holds the rails on its edges and a cast newel post on its corners, and a railed stair holds its rails and newels the same way, so a railing and a newel share a cell. The newel is cast six to a pour, standing in the pit, and is set and taken off one part at a time at the aim.
- The corner railing is gone: a corner is two railings and a newel post. A cell that held a corner railing loads as the two railings on its edges and a newel at the corner, and corner railings in inventories become straight railings.
- The railing, the newel post and the raking railing show upright in the inventory, turned as the shaft and the pulley blocks are.
- The sand casting bed and the furnaces' metal pool are out of the creative inventory: the bed is built in place from its diagram.
- The long flask, the floor flask and the pit flask are out of the creative inventory: they are built in place from their diagram and sand.
- The sand casting bed, the floor flask, the pit flask and the long flask are out of the handbook list too, and the guide links to them open the diagram that lays them. Every diagram's tooltip says what it makes and how it is placed.
- The cast-iron floor grating takes the chisel, in survival too: it opens as its 2-voxel sheet, and each further grating adds its 512 voxels as material.
- The hollow fire lays a pile whole on its place and gives it back as it went in; pieces laid on one another no longer join into a pile in the fire. The one- and two-bar piles, the merchant bar pieces of ten and five and the shear's half and quarter cuts of a merchant bar are gone.
- Furnaces on one air main settle it together by pressure: each takes its share of the blowers' air in proportion to
  `K^(-1/2)` instead of the first to tick taking its fill, and the main costs a Darcy loss over its length, a metre a
  node and ten a fitting, riveted 25.0 and cast 30.0 Pa a metre per (m3/s)^2.
- The charging door of the blast furnace and the cupola takes only full charging boxes: right-click the open door with a
  full box to tip the whole load into its tank and leave the box empty. A part-full box is refused, and at the blast furnace loose stock too. A
  box that does not fit the room left in the tank stays full.
- The puddling furnace keeps no stored state: a lit firebox burns the fuel its stack draws, in
  kilograms a game hour converted to items at the fuel's mass (`FuelItemMassCharcoalKg`, `FuelItemMassCokeKg`,
  `FuelItemMassCoalKg`) from the fullest bed alone, so `FireboxBurnUnitsPerHour` is gone and a full bed lasts as long as
  its kilograms over the draw, a lit bed can be topped up before it runs out, a bed that went out lights again only when full, and the half-bed floor is gone. A spent furnace
  cools toward ambient at 480 C a game hour and its work follows the falling heat.
- The tub blast machine runs on vanilla's own speeds: one waterwheel in rapid water gives it about half its rated air,
  and a windmill in a good wind gives it all of it.
- A pour into a molten canal runs on down a level canal at the pour's pace and leaves a 10 unit skin in each canal once
  it stops, and a small flask or sand casting bed pulls 100 units a second from its canal.
- A canal cell holds 110 units, so a level run carries the tap's 100 units a second, and the start and tap
  hold 220 and 55; the 10 unit skin is unchanged.
- A shank ladle of metal below its melting point is set whether or not it has hardened: breaking it drops metal bits
  and spills nothing, and the crowbar breaks it out; the chisel still waits for hardened metal.
- A cupola charged through its door counts each item at its own metal units - a pig 75, a chunk 25, a bit a twentieth
  of an ingot - and a coke item at 94, so a door-charged load now melts. It returns 0.96 u of cast iron per metal unit
  with 2 u of slag per 60 u of cast iron, and renders 62.4 metal units per unit of carbon (`CupolaMetalPerCarbonUnit`),
  about 5 850 u per coke item.
- The blast furnace burns fuel and makes iron in proportion to the air it takes, not to a fixed carbon rate per tuyere:
  each m3 of free air makes `BfMakePerAirCharcoal` (0.2183) or `BfMakePerAirCoke` (0.1767) units of iron, and the fuel
  burned is `BfFuelPerUnitCharcoal` (0.0060) or `BfFuelPerUnitCoke` (0.00388) items a unit made. With the blast cut or short of the furnace's need, the draught's share of the need burns instead, so a furnace left unblown burns on slowly. The raceways make `BfRacewayGasPerSecond` (7) of gas heat
  capacity a second at full blast, shared by the columns that hold fuel, and the cupola burns
  the carbon its air buys, with `CupolaRacewayGasPerCarbonUnit` (100) gas a unit, so it melts 48 u of cast iron a second
  on the tubs' 418 L/s and nothing with the blast cut. Its blast resistance is its own, `CupolaBlastDemandK` (3.20 kPa
  per (m3/s)^2, coke only), and its air need is `CupolaBlastNeedPerCell` (259.4 L/s) for each chargeable cell, 1038 L/s
  as drawn, so one twin tub set reads 0.40 of it. Gone: `BfRacewayCarbonPerTuyerePerSecond`, `BfBurdenPerCarbonUnit`, `BfRacewayGasPerCokeUnit`,
  `CupolaRacewayCarbonPerTuyerePerSecond`, `CupolaTuyereIntakeVolume` and `CupolaRacewayBurnScale`.
- **The brass bush blank is a cast slug.** It is a solid octagonal slug of 269 u, poured from a crucible of brass at the
  runner cup of the small flask from its own pattern, and the anvil plan is gone. The lathe turns and bores a bush from
  it in one job, and the vice route still works it by hand.
- The bedding floor replaces the Burdenmaker: ore and lime are laid in beds on a brick or plank floor and dug out with a
  shovel, 16 items at a time, instead of dropped from two hoppers by a gate. The Burdenmaker block, its recipe and its
  three capacity settings are gone; `BeddingFloorDigItems` sets the dig.
- The bench lists the bedding floor as a row per material, brick and timber, and its laying is a hammer step at the
  bench instead of a hammer in the grid.
- Liquid metal that leaves its holder over an iron floor puddles there instead of vanishing: a mold carried
  off the active hand or set on a rack, and a canal, casting cell, long cell or casting bed broken with
  metal in it. The puddle holds 100 units, spreads over neighbouring iron floor cells, burns a player
  standing in it while hot, and chisels into metal bits once hard, three quarters of what was spilled. On
  any other block the metal is still lost.
- Each open end of a pipe run leaks: 8 L/s of gas at 1 atm, in proportion to the run's pressure,
  or 10 L/s of water.
- The machines take their period names: Crop Shear to Shearing Machine, Nail Cutter to Nail Machine, Twin-Tub Blower to Tub Blast Machine, Crank Shaper to Shaping Machine, Drilling Press to Drilling Machine.
- Cast-iron floors, stairs, beams, brackets, columns, railings and binders sound as iron underfoot, and the grating and the grating stairs as open grating: two sets of four footsteps in `sounds/walk`, one picked at each step. Casing and wall boxes keep the stone step.
- The shearing machine cuts a small square into two small square halves. A half does wherever a shaft key is asked for: on shafts, gears and pulleys, and in the lathe, the main wall boxes and the Bagge blower. One stage takes its keys in one kind, keys or halves. Shaft keys are still smithed at the anvil, and halves lie on the ground in a loose heap, as bolts do.
- **The casting patterns hold no `cavity` or `feeds` boxes.** The metal of each filling stands in its shape under the group `Metal`, where a patch changes it.
- **Merged into one mod.** The iron half and the pipes and power of `ppex` are now a single mod, `iiex`. The iron line needs blast, and blast needs the pipes. `ppex:` blocks are not migrated: a world built with `ppex` keeps using `ppex`.
- **One config section, `iiex`**, in
  `ex_values.json` and `ex_recipes.json`. `/exmod config iiex` and
  `/exmod recipes iiex <level>` drive all of it.

### Removed

- The helve face set of the previews and the cast iron plate, items no player could make.
- The puddling chimney's earlier top, which held the damper and its pull in one part.
- The mold pedestal of the molten canal. Small molds are set on the ground and poured by hand from a crucible or a ladle.

### Fixed

- A block standing where a furnace must stay empty is named in the chat report, "In the way: 1 x Fire brick flue", and
  marked red by the outline. The report asked for air.
- The shaping machine's cutter now reaches the piece in every job, and pulleys and large bosses show the keyway bar in their eye.
- The shaping machine has seats for the parts of the Bagge blower sample, whose five jobs held them beside or under the cutter.
- The lathe's carrier stands on the end of the roll's neck with its tail in the faceplate's slot, no longer in the roll's
  body, and the cutter starts past the carrier.
- A floor or pit flask whose pit is opened drops its sand and never its own block. One laid in creative takes no sand
  and drops, like the sand bed and the long flask, the kind of sand held at the click; one laid in creative before the
  update drops nothing.
- A pipe passthrough with a band drops, and is picked as, the plain passthrough.
- Air blown through an unlit cupola or blast furnace is seen leaving its chimney, faint, and round the cap where one
  stands.
- The cupola cap is outlined and solid as it is drawn, a low hat on four legs, and the gap under it is open. It was a
  whole block in the middle. The cap now takes the nine cells over the chimney, which must be free to set it.
- The shown hearth of a blast furnace and of a cupola, held to be placed, is the hearth as it is built, before its
  lining, hoops and bands, and the blast furnace top is shown without its bands.
- A blast furnace hearth and a puddling firebox are shown in the brick of the one in hand. The hearth was always shown
  cream and the firebox red.
- Inside a lined furnace a brick's underside or top that looks into the shaft is refractory over the whole face. It
  showed the common brick behind the lining.
- The print of the round column head and of the round and the square column shaft in the pit flask stands empty until its
  core is set. The core was drawn from the pressing on.
- The block info box is wide enough for the longest line of a construction bill, a finish of the office table and a
  furnace's draught. The end of that line was cut off.
- When only a part of what a machine, a bin or a mould gives you fits in the inventory, the rest drops to the ground.
  It was lost.
- The shown structure of a blast furnace and of a cupola takes in the whole chimney of the top. Its two courses were
  tinted only inside their own brick, where the tint cannot be seen.
- With chain in hand and the damper pull aimed at, the chain shows as it would hang from the lever to the ring, and
  red where the click is refused.
- Metal that has set in a canal no longer draws a clay stop at every joint of the run.
- The pipe of a pipe pass-through runs through the brick. It was drawn only at the two ends, and the brick showed
  inside.
- A furnace that stands across a chunk border no longer goes out or loses its charge while one of its chunks is
  unloaded: it waits, and catches up once the chunk is back.
- A slope runner is laid with no canal start under its far end, and holds its metal until one stands there. Its see-through
  shape always shows, red with the reason where it cannot lie, and marks the block the start belongs in: amber while the
  start is missing, green once it stands.
- The metal of a slope runner ends at the lip of its drop. It ran on through the air over the brick at the foot.
- The metal of a slope runner lies along the slope as one sheet instead of in steps, and falls from the lip as wide as
  the channel.
- A blast furnace given more air than it needs works through its charge faster without the lower charge running
  cooler the harder it is blown.
- A blast furnace warming its charge again after a long stop reads "Charge is heating up" instead of "Hung".
- Piles of short rods, bars, nail plates and file bits on the ground no longer have pieces floating at their sides: their layers lie one way instead of crossing.
- A bloom or bar leaving the rolling mill comes to rest on the far table, and a bolt cutter's pieces on its bed, instead of falling through to the ground.
- The vice bench's window lists every step of a job under the Work heading, and is titled "Vice bench"; the belly
  helve's beam is no longer named "Belly helve helve".
- At the vice bench the cast main shaft, the pulley, the prop stand and the scraped chock sit between the jaws. The
  shaft lay on top of them, the scraped chock hung above them, and the jaws cut into the pulley and the prop stand.
- A fuel box tipped while the last bed box still drips is no longer laid as bed. A blast furnace whose first burden
  lies on the bed with no fuel of its own, charged before this update or by skipping that box, gives it its share off
  the top of the bed when it is lit, and reaches melting heat.
- On a dedicated server the bedding floor takes ore, nuggets, metal bits and pig iron again. It refused every one as
  having no texture to draw. An item whose texture is broken is now laid too, and shows the game's unknown texture.
- Charging boxes set on the ground show and tell their load again; one lying there from before is picked up and put
  down once.
- A casing plate, stay or rod used with sneak on the top of a furnace's cased cell is fitted. It was laid on the
  ground there.
- The blast furnace and the cupola show what stands in the hearth in two lines of one form: "Iron: 12417 of 15360 u"
  and "Slag: 3291 u".
- A pipe pass-through fixed into a wall is offered first the way through it. In a cold blast furnace's wall one laid
  along the wall let no blast through and nothing said so; the hearth's info now names it.
- A blast furnace on a weak or wavering blast no longer hangs for good. A dip under the melt line burned coke and
  melted nothing, which left the melting zone short of coke. A hung shaft that still gets air now melts its burden with
  the coke it burns, and each moment the flame comes back melts its share. The blast furnace also keeps
  its heat while air still arrives: the hearth cools toward a weaker flame over hours, not in an instant, so a short
  stop or sag of the blowers costs little.
- A blast furnace's hearth no longer reaches the flame's heat the moment it is lit. At a blow-in it climbs on the
  blast's heat and the bed burns away with the climb. With one tub blast machine at full speed the first iron comes
  about nine minutes after lighting on charcoal and eleven on coke. Under 500 C the fire goes out only after a game
  hour without air.
- A plain brick of the puddling furnace's stack foot that is broken and laid again counts as built. It left the
  furnace unable to be lit for good once that wall's plates were on.
- A hot puddled ball, bloom, bar, sheet or casting held with tongs sits in the jaws. It was held off to the side.
- With a canal piece in hand that joins nothing there, a plain click on a casting bed slot that has a casting to take
  out or sand to carve goes to the bed. It did nothing.
- A lit torch held on a fire with a plain right click lights it, as a sneak click does: the hollow fire,
  the puddling firebox, the open iron tap and the candles of the tables and the ledger. The
  hollow fire's and the candles' help lines name sneak.
- The twin tub blower shows and sounds the air leaving its blast connector while it blows with nothing joined to it.
- **A flywheel or another machine's shaft port no longer comes back apart from its shaft when a world is opened
  again**, or when its area loads back in. It could stand still beside a turning shaft until it was rebuilt.
- **A flywheel keeps turning, and a pipe keeps what it held, after you quit the world and load it again.** Both
  could come back empty: the flywheel standing still and spinning up from rest.
- A belly helve whose shaft stops under a lifting cam holds its hammer on the cam, also after the world is loaded
  again. It dropped to the pad through the cam.
- A hot piece mounted in the lathe, the shaper or the drilling press glows and cools visibly.
- Parts that stood upright or on an edge on the workbench, such as the mill rolls, the column shafts, the plain
  bearing and the coupling box, lie flat on the top at true size.
- Sneak and sprint clicks follow the game's own "Mouse click modifiers", so they can be set apart from ducking and running.
- A furnace door clicked again half way turns back from where it stands.
- The belly helve's prop clicked again half way turns back from where the post stands.
- Placing a twin tub blower no longer freezes the game on every one after the first, and a pig bed on every one placed.
- The long flask's cope just hung stands thrown back at once. It was drawn shut to the player who hung it until it was
  closed and lifted by hand or its chunk loaded again.
- The long flask's cope clicked again half way turns back from where it stands, and one left open stands open when
  its chunk loads.
- A main shaft meets the main through-wall box in its lap joint, as it meets another shaft. Its end was drawn short,
  with a gap before the box. The shaft in an upright box also turned against the shaft beside it.
- A shaft, bevel or cast pipe no longer draws its support over a hole in the block beside it: the shaft of a
  through-wall box, the pipe of a passthrough, or a port of a machine. Their plain faces still take one. A shaft that had
  no other support there now counts as unsupported; standing lines do not drop on loading.
- With BetterEr Prospecting the density reading lists massive hematite. It was left out.
- The prospecting pick's density reading names the massive hematite seam "Massive hematite", not "Hematite flat".
- The bedding floor takes the crushed iron ore of Industrial Story and Expanded Matter. It refused both.
- With Realistic Water the breast wheel reads the mod's flowing water as running water. It saw no water there.
- The cinder skin of a puddling bath left unworked glows, at 425 C under the bath's heat. It hid the hot bath under a cold
  grey face.
- A puddling furnace's set bath stops giving light through its open door once it has cooled.
- Six crushed iron ore of Industrial Story or Expanded Matter make four puddling fettle in the hand grid, as six
  vanilla crushed iron do.
- A furnace's hearth window or charge pile that loaded before the furnace, as across a chunk border, stayed blank until the furnace next changed. It now draws once the furnace has loaded.
- With Expanded Matter or Industrial Story installed, vanilla's crushed iron is not iron ore: there it is crushed
  from metal bits and ingots, and gave back more iron than went in.
- `TapUnplugClayRefund` gives that much fire clay back for breaking a tap plug out. It did nothing.
- The two cone pulley patterns of the drilling machine show the whole pulley, and the pipe junction's core box, the lathe's
  cross slide and poppet and the breast wheel's gate have no loose piece in the hand.
- The settings `BfUnitsPerSolidNugget`, `BfIronPerMeltCycle` and `BfBlastMixPerMeltCycle`, which did nothing, are gone.
- Drilling the eye of the bevel gear blank, the size 1 pulley and the 11 and 16 line gear blanks gives cast iron
  cuttings, and what is made of them holds that much less metal. Turning the drilled bevel blank gives one cutting.
- A cast main shaft that has parted gives 103 cast iron bits in place of 123, the metal left in it after planing.
- An undo, a WorldEdit removal and a creative break give neither pulley nor belt.
- A filled ladle shows the hint to cover it with fuel on its middle block too. Only the blocks around it did.
- A schematic pasted into a world with other item ids keeps the cast anvil's face plate, key and horn piece, the piece on the belly helve's pad and the scrap queued at a charging door, except a stack whose saved id number the destination world has no item or block for, which is still lost.
- Puddling cinder stays cinder wherever it is poured from the shank ladle. A canal, the ladle on a support, a mold, a sand bed and a puddle on the floor took it for blast furnace slag. Set, it gives one tap cinder for every 75 units in each, and it and blast furnace slag refuse each other.
- A shank ladle of puddling cinder set at a tap takes nothing from it. Slag from the furnace turned into tap cinder in it, and iron went under the cinder.
- Metal poured into a shank ladle takes the mean heat of the bath by units, at a tap, on the ground and in the hand. A few units of hot iron heated or re-melted a full ladle, and a few cool ones chilled it.
- A pasted schematic no longer mis-reads what is stored inside a parked vessel or mold or a piece in the hollow fire; the same exception holds.
- A padlock keeps a stranger off the handwheel of a valve,  the molten canal's plate, chisel, crowbar, paddle, ladle and mould, and off the metal in a locked canal cell reached from the next one, as it does on a door.
- A padlock keeps a stranger from taking off, capping, keying, fitting onto or joining parts to a locked piece set by hand, and another player's reinforcement keeps the piece, its caps and fitted parts from being taken off. Taking your own piece off returns the padlock.
- The walls of a finished bedding floor no longer swallow a click they have no use for, so the held item acts.
- Metal falls where a shank ladle's pour is aimed.
- A shank ladle aimed at a small clay mold with metal too hot for it says that the metal would shatter the mold.
- A shank ladle and a crucible pour into the cup, and onto the pressed pieces of an open mould, in whichever cell of a multi-cell flask they lie.
- A definition of the sand casting bed, the floor or long flask or the fastener bench with no `structureTurn` attribute is logged as a load error. Its footprint and ports stood at turn 0 with no message.
- The rolling mill's next pass line gives the gauge the next feed leaves, half way to the gap, not the gap itself.
- The handbook says a piece out of the rolling mill lands on the ground past the far deck, not on it.
- Metal bits and mill scale that did not fit when a part was taken from the vice bench are taken by the next empty hand. They stayed on the bench until it was broken, and a new blank was refused with a line naming the empty output slot.
- Metal that has cooled below 21 C reads cold, not "hardened (0 C)".
- The lathe's turret, tailstock and tool boxes move with the drawn parts. While a bevel blank was fed they stood at rest as the turret moved.
- The boxes of the shaper's ram and tool post and of the drilling machine's bed move with the drawn parts.
- The drilling machine's moving parts and the piece mounted on it are lit where they stand, so their shade follows the light around the machine.
- A workbench that is broken or blown up drops a half-worked blank with the work done on it, which goes on from there when it is put back.
- A ladle poured under an unwedged cope of the long flask runs out at the joint, as a canal pour does, and no ladle pours into a closed pattern whose cope is open or not rammed.
- A sand flask names the right temperature when the cast is too hot to shake out, about 345 C for pig iron, and says to ram the sand when a pattern is offered to an unrammed flask.
- A nail plate, heading rod, small square or bolt blank a fastener bench has begun is taken only by that kind of bench. A begun small square could be cut on the shearing machine into whole heading rods, and a begun bolt blank threaded with the screw plate into a whole lot; those, the rolling mill and the hollow fire now leave such a piece in the hand.
- A part-cut piece keeps its cut when the lathe, the shaping machine or the drilling machine holding it is broken.
- A hot piece stays hot through a cut on the lathe, the shaping machine or the drilling machine.
- A piece put on the shaping machine the moment a finished one is taken off is cut. The machine stopped with it uncut.
- The drilling machine says it takes a drill bit when another machine tool is offered at the spindle.
- A ladle at a tap with nothing under the spout and an item at an empty bedding floor keep their own use; a refused click at a tap, an unbuilt hearth or a carved casting bed now says why.
- A click a machine does not use now reaches the item in hand: at the drilling press bit, the lathe and shaper cutter,  the molten canal tap, the hollow fire with a firestarter or torch, the puddling hearth at its bed and body, and the cupola and blast furnace hearths away from their tap-holes.
- A built lathe, shaping machine or drilling machine lets the item in hand act on its middle cell too, and Ctrl+Shift shows an unfinished one's outline without paying its next stage.
- A built nail cutter, bolt cutter or riveter lets the item in hand act on its middle cell too.
- A built floor flask, long flask or sand bed lets the item in hand act where the flask or bed has no use for it.
- Ctrl+Shift on an unfinished workbench shows its outline without paying its next stage.
- Ctrl+Shift on an unfinished shearing machine or rolling mill shows its outline without paying its next stage, and a torch or a liquid container used with Shift on a built one's outer cells now acts itself.
- A held machine shows as itself, see-through, and red where it cannot stand.
- The preview of every machine matches what is placed: its parts at rest and no optional fitting.
- The preview of the blast furnace hearth and of the cupola hearth shows the tuyeres, and the blast furnace hearth's nozzles too.
- A shovel in a cupola's or another furnace's charge takes out whole pieces worth what went in: a pig comes out as one pig and a lump of coke as one lump, where a dig could give out many times the metal charged. Metal too little for a whole piece comes out as bits.
- A broken furnace hearth gives back the whole pieces its charge is worth, and the rest of a part-melted casting as bits, where each part-melted piece came back whole.
- Pigs and scrap dug out of a furnace that went out no longer carry a burden grade and stack with clean ones.
- A pile that goes cold in the rolls before its welding pass ends comes out as it was laid, where it was welded and raised a grade cold.
- White, pink and green marble stones crush to crushed limestone in the vanilla pulverizer, as limestone and chalk do.
- The bench window gives the line above the work list and each step the height their wrapped text needs, so the Work label no longer crowds that line and a step's hit count is not cut off.
- The puddling roof's description names refractory brick, not firebrick.
- A laid cast iron shaft, the bevel, line gear and pulley shafts and the cast wall box among them, shows the torque it carries, its rating and its strain when looked at. A sheared shaft shows no torque.
- The water in the breast wheel's trough meets the head race: it lies level at the race's height with the sluice shut or open, where it stood over a low race with the trough's floor bare between them.
- Brass cuttings go into a crucible again. The bush and every brass casting come within reach of a one ingot remelt: brass patterns pour from 960 C, and the vice gives 38 brass bits for the bush instead of one.
- A refused construction click no longer goes on to what is held: a brick in the hand is no longer thrown when the stage wants a tool.
- A stage that wants a tool says so when its block material, such as a cast iron shaft, is held against any cell of the machine.
- A count of one in a hand assembly line reads in the singular: "1 Shaft key", not "1 Shaft keys".
- A pipe set against a shut valve  is offered in line with it and its joint is bolted like any other; pipes already standing are billed nothing.
- A hand assembly line counts one bundle of bolts as "1 Bolts and nuts", the item's name, not "1 Bolt".
- Particles land on a railing's own boxes, where they lay on a whole cube over the cell, and a railing cell that holds no railing or post can be aimed at and broken.
- The hollow fire names everything it takes when it refuses an item, ingots, plates and blooms included.
- The shear and the fastener machines say to wait for the stroke to end when fed during one, in place of asking to take the stock out.
- A spent die, cutter or drill bit names the hand grid as where it is chiselled, and the unfaced cast anvil says its horn works.
- 28 patterns, the roller blanks among them, drew the missing-texture placeholder.
- Pig iron and cast iron bits, and the refusal of a mixed construction, name the material in words instead of a `material-` key.
- The game no longer warns at start of smithing recipes without a code of their own.
- A world no longer warns at start that claystone, sandstone and conglomerate have no limonite for the ironstone outcrop; what generates is unchanged.
- The shear, rolling mill, nail, bolt and rivet benches  and twin-tub blower are no longer placed with a player or animal in their footprint, and neither the workbench vice or a long piece, a parked ladle, a size 2 pulley nor a 21-tooth line gear is fitted onto one.
- Stairs, railings, passthroughs and canal slopes placed in an earlier preview are kept (a slope piece becomes straight canal and the metal in it is lost). The separate firebox and preview 1's casing block are not converted.
- A main shaft at the take-off's port meets the port's lip: its end was drawn 3 voxels short, which left a gap on each side of the joint and the key beside its hole.
- A nail machine, bolt cutter or rivet machine broken or picked gives back the item its recipe crafts, whichever way it stood.
- The puddling hearth's hover keeps to six lines while the bath asks for the rabble: "Rabble now" takes the tool line's place.
- The rolling mill's hover puts the cut the shear can make and the passes still to go on a line each while a piece is under the rolls.
- Held railings and newel posts show where they will be placed.
- **The nail machine, heading machine, shearing machine and rolling mill turn to all four directions, their worked side toward the player.** Machines already placed keep their look and contents.
- **The sand bed's trough runs metal only while a canal pours in.** The stream on the trough floor is a thin film drawn while metal runs into the basin and gone when the pour stops, and no longer follows the basin's fill; it falls from the trough's lip into the basin as a face of metal.
- The sand bed's falling metal stands in front of its trough's lip and no longer flickers through it, and the metal in a furnace tap's trough runs from inside the tap-hole.
- **The furnace top no longer flickers dark as its charge piles relight.** A lit cell is relit in one lighting step, and the cells that light (canals, taps, puddles, ladles, flasks, molds, charge piles) sync without a redraw packet.
- **Hot metal lights the room as soon as it runs.** A canal, tap, puddle, ladle, flask, mold, casting bed or charge pile lights its cell on the player's side when its glow arrives, instead of a step late or not at all, and a cell that goes dark is taken out once.
- **A charging hopper or tunnel door no longer redraws its chunk on every drip.** The tank syncs its count without a redraw; the client redraws the hopper only when the heap it draws changes stock or height step.
- **The cold blast hearth no longer names a time for slag to reach the notch.** The line measured the whole hearth's fill from empty at the present make, not what it held. Looking at the slag notch now says how much slag stands over it and runs once it is opened, or that the pool is still under it.
- **The ledger's bill no longer lists a batch's surplus as "Left over".** The extra pieces of a whole batch leave the bill and the chart, and a byproduct of a craft reads "Also makes: ...", with no box to tick.
- **Machines preview every port they open.** The preview of a machine with ports on cells other than its principal (the lathe and the other forming machines, the furnace hearths, the wheels, flywheels and take-offs) rings them all, not the principal's alone; `PortRingLawGuards` holds each machine to it.
- **Every item of the mod now sets down on the ground or names why it cannot.** Items lay by their own size: bars, plates, ingots, pigs, bits and screws pile, small parts lie four or two to a block, hand tools lean on a wall, and loose heaps spread. A full pile reaches the top of its block and carries the next one; a block holds 128 pigs. Work items, anything over 24 voxels and the stock pieces over one block stay in the hand.
- **A diagram hangs on the scroll rack rolled up**, as vanilla's scrolls do, and no longer lies on the ground.
- **The slope runner is placed in one piece, and the drop's spout stands over the start's basin.** It is set against a level canal cell and is refused with no cell to run from, where the old slope and drop pieces had to be laid one at a time in order.
- **The mold pedestal's outline no longer stands above its drawing.** Its selection box and collision box stop at the top of the pedestal, one voxel under the full block.
- **The slope runner is placed in one piece, and the drop's spout stands over the start's basin.** It is set against a level canal cell above a canal start and is refused with no cell to run from or no start under its drop, where the old slope and drop pieces had to be laid one at a time in order.
- **A shaft ring that cannot turn stands Jammed.** A bevel gear, shaft, belt or line gear that closes a ring turning against itself, or one whose ratios cannot agree (a 1:2 belt, a line gear loop), fits, and the whole ring stands at rest, its shafts, couplings and breast wheel reading "Jammed" in their block information, until a piece of the ring is taken out or broken. A ring of bevels laid back to its own wheel no longer drives the wheel backwards, and belts and line gears closing such a ring are no longer refused.
- **A thrown coupling's driven side coasts down.** Each side of the disengaging coupling carries a main shaft cell's standing torque and inertia, so a machine with none of its own on the port (an unfinished rolling mill or lathe) no longer keeps turning after the lever is thrown.
- **The shaft line and the machines on it stop while the game is paused.** The lathe, the fastener benches, the belly helve, the drilling machine, the shaper, the shear and the rolling mill take their frame time from exlib's `ClientFrame.Dt`, so their carriages, props, blades and rolls hold on the frame the menu opens and go on from it.
- **A cupola left running while you were away no longer burns about twice the coke.** The blower keeps the water wheel's average speed through the time away, so the coke and melt match a cupola you stayed beside.
- **The cupola's and the cold blast furnace's info reads in two panels.** Looking at the hearth part shows the state, the melt and the taps; looking at the top part shows the charge and the make rate. What is wrong comes after the state on the first line, as "Firing, 1450 C: Starved for air", so a choked furnace no longer fills the panel with an extra line.
- **A blower feeding a furnace through its port cells works against the air main's friction too.** The blast reads as the main's length and its bends make it, where the blowers ran at half load against the furnace alone.
- **The bedding floor takes coke, charcoal, coal, anthracite and lignite again.** Each lays as a store layer of its own and digs back as laid, top first, and a charging box fills from it with the fuel the furnaces burn; peat is still refused.
- **Molten canal brickwork lines up with brick blocks beside it.** Every level face of a canal piece takes the brick texture at its own height in the block, as a full block does, so the courses run on from a wall into the canal; the sloped beds keep theirs.
- **Putting the last item of a stack down with the right button held no longer takes it straight back.** The hollow fire's mouth, the belly helve's pad, the puddling bed's pig and chunk, the vice, the bench top,  and the cast anvil's plate, key and horn blank spend the press when the stack in hand is one or whole, so the next start does not come with an empty hand.
- **The sand of a lifted cope no longer jumps to the open frame and flickers there.** It falls out as the long flask's cope is lifted, and goes back to the player when nothing was poured.
- **Holding the right button on a control**: the charging door, the puddling doors, the damper, the hollow fire's leaves and blast valve, the coupling lever, the helve's prop, the hand valves, the ladle's stopper, the long flask's cope, the shear's blades and the lathe's cutter work once per press and no longer start again every quarter second while the button is held; fuel and the sluice still repeat.
- **A chunk with stock in a hollow fire or a plate on a cast anvil stopped drawing.** Their item meshes were on the item atlas, which the chunk tesselator refuses, and the chunk was requeued without end; they now draw on the block atlas.
- **A bend, a junction and the canal start draw their molten metal across every arm, not one arm at a time.** Past half fill a T drew only its branch and a start only its outlet.
- **The canal start and tap draw their metal as high as the canal cell beside them at the same units.** The start measured against its double capacity and the tap against its half, a step at the joint.
- **The floor, pit and long flasks draw the metal in their cup and runner notch while a pour runs through them.** Only the impression's floor showed it.
- **A carried shank ladle's metal glows with its heat.** The metal surface in the bowl takes the incandescent colour; the ladle's body stays as it is.
- **Lime laid on an iron course in the bedding floor shows its top at once, without a dig.**
- **Gray, black, brown, orange, red and tan brick casings, floors, stairs, wall boxes, floor flasks and axle walls are no longer see-through in the inventory or blue when placed.**
- **A workbench placed before the bench-top layout no longer stops the world from loading.**
- The bedding floor draws: its floor and walls, built stage by stage, and the ore and lime laid on it
  show again. They were not drawn at all.
- The slag path, path slab, path stairs, brick slab and brick stairs take snow, and breaking a
  snowed one clears the snow instead of breaking it. Snowed path stairs still turn with a wrench,
  and a snowed path or path slab stays lockable.
- A solidified bend canal picks the same clean canal an empty one picks and drops.
- The puddling charge door was crafted facing south. It is now crafted facing north, the block the creative inventory lists, so the
  handbook page shows its recipe and a crafted one stacks with one broken and picked back up.
- A furnace, tap, canal or mold that stayed lit or pouring started a new copy of its fire or molten
  sound before the last one had ended, until the game ran out of voices and every sound stopped. Each
  now waits for its clip to end.
- Every machine sound follows the new `.exmod sound` volume and, like vanilla machines, the
  game's sound-effects slider, loops and one-shots alike. That now includes
  the sizzle of a broken canal or ladle still holding metal, and the furnace tap's plug.
- Breaking a sand casting bed once its first stage was built threw a `KeyNotFoundException` and
  left the bed standing: its first-stage bricks stored a wildcard that is never captured, since that
  stage is never paid by hand. The brick code is already the bed's own colour and stores nothing.
- **The long flask cope's ends poured from the right in the pit flask stand their metal on the right.** They took the left pour's filling.
- A cast iron shaft or gear that has strained keeps its strain when it is taken off or broken out: it says so in the hand, has it again when fitted, and stacks only with parts strained as much. A wall box keeps its shaft's strain too. Gear wheels that ran meshed each take the strain the mesh gathered.
- A shaft broken by overload gives back cast-iron bits, not a sound shaft, also with a pulley, a bevel gear or a line gear on it. A cast wall box with a broken shaft gives back its wall block, its casting and a plain bearing with the bits, and no box.
- Weather snow no longer settles in the open flue or shaft of the cupola or the cold blast furnace, where a snow layer left the structure incomplete.
  Each marks the core under its open column with exlib's `CellRoles.NoSnow`; the cupola and the
  cold blast furnace mark their hearth cells as well, where hearth metal can stand.

### Known incompatibilities

- SheydersMod: machines look flatter and differently coloured than the vanilla blocks around them, as the mod's textures have no specular maps and machine bodies that animate are lit as animated meshes.

### Internal

- Every block entity that hand-wrote its `ToTreeAttributes`/`FromTreeAttributes` pair now declares
  its state through `[Persist]` or `Persisted`; the save format is unchanged (proved by a
  `TreeKeys` golden per class).
- `FurnaceCellRoles` moves onto exlib's `CellRole` (now a string-keyed record struct); the nine
  furnace roles and their single-cell rule are unchanged. `IronIndustryExpandedModSystem` sets
  `MetalRegistry.DefaultRecoveryFallback` from `IiexConfig.MetalRecoveryFallback` at `.Start`, so
  the slag recovery fallback the family shares now lives in config rather than hardcoded in exlib.
- Machines built in stages drop their hand-written `CanRunProduction => IsConstructed`
  gates now that `ExRightClickConstructable` publishes `IProductionReadiness` itself; behaviour is
  unchanged (construction still gates production by default, `GatesProduction` opts a machine out).
- The railing, the raking railing and the stairs name layout files (`layouts/structural`) for the
  boxes of the parts they hold; the boxes are unchanged.

## [0.6.3] - 2026-06-21

### Added

- **Manual boiler draining with buckets** - take water back out of a boiler by hand.
- **Localizable measurement units.** `.exmod measure` reports your display units and
  `.exmod measure metric` / `imperial` switches them (L/atm/C vs gal/psi/F); a
  display-only change, the simulation stays metric.
- **Recipe-cost levels** for iiex's construction recipes, switchable via the shared
  `/exmod recipes` command.
- **Russian and Ukrainian** translations.

### Changed

- **Boilers no longer have an upper boil limit** - water is gated on the way in, so
  the old hard cap was removed - and the boiler **water-draw speed is gated to
  10 L/s**, so it no longer gulps its whole intake buffer in one tick.
- An **open boiler lid drops pressure to 0 atm while idle**.
- **Molten chiselling generalized** into the shared behaviour (consistent
  tool/sound/recovery handling).
- **Boilers no longer drop their base block when broken** - a broken boiler scatters
  its build materials (custom salvage ratio) instead of dropping the whole mega-block.
- **Raised break-tool requirements** for mega-blocks.
- Machines **read live config changes** without a world reload.

### Fixed

- The **Watt engine** now displays its togglable pressure band correctly.
- The **Cornish engine** now correctly costs bricks to construct.
- Assorted **valve** issues.
- Network blocks that are not pipes could incorrectly **burst**.
- Right-click-constructable blocks ignored their **last construction stage** when
  computing dropped materials.
- **Handbook**: command strings displayed incorrectly, and measurement units did not
  refresh mid-session after a `.exmod measure` change.
- Block display-name ordering and assorted localization issues.

## [0.6.2] - 2026-06-18

### Added

- The **handbook now documents** the mod's chat commands.

The boiler bucket-draining and localizable measurement-unit work from this cycle are
listed under 0.6.3 above.

## [0.6.1] - 2026-06-16

### Added

- **Craftable iron and steel gears** for the machine recipes.

### Changed

- Tuned **steam-engine power scaling**.

### Fixed

- The **fluid network** now displays pressures below 1 atm; corrected engine power
  calculation.

## [0.6.0] - 2026-06-14

### Changed

- Build and packaging maintenance (resolved Cake build warnings) ahead of the new
  publish pipeline.

## [0.5.1] - 2026-06-14

### Added

- **Manual hand-cranked fluid pump** - an engine-free water pump.

## [0.5.0] - 2026-06-13

The first release of **Low Pressure Expanded**, split out from Steelmaking
Expanded as the home of the new steam-power system.

### Added

- **Unified pipe network** carrying gas, steam or water, with network-wide pressure
  and temperature.
- **Boilers** and **steam engines** (Watt and Cornish).
- **Sub-machines** driven by the engines: a water pump and an air blower.
- **Gas/pressure valves**, a directional **pressure-relief valve**, and a **condenser**.
- **Mechanical-power integration** so engines can drive vanilla MP machines.
