# Changelog - Expanded Library (`exlib`)

All notable changes to this mod are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/), and the project follows
[Semantic Versioning](https://semver.org/). For changes before this file existed,
see the git history.

## [0.10.1] - 2027-01-02

### Fixed

- **Crash on holding a machine in an old world** (ExpandedLib): the game crashed when a player held a shear, rolling mill, nail machine or riveter in a world first played on an early preview of Iron Industry Expanded. The world remembers directions these machines no longer have, and exlib took them for blocks it could place. It leaves them out now, for every large machine.
- **Crash beside Dense Ground Storage** (ExpandedLib.Industry): with both mods installed Dense Ground Storage stopped halfway through its start, and the game crashed when a player covered a mold in a pit with dry grass. The patch that lets a crucible pour on any block of a large mold now leaves the game's own lookup in place, so both mods work whichever starts first.

## [0.10.0] - 2027-01-01

### Added

- **Two hands as two block types** (ExpandedLib): `ExSideChoice` without a `key` tells the hands apart by the first part of the block's code, for a block whose released codes have no group for it. `BlockBehaviorExSideChoice.IsMirrored` says whether a block is the mirrored hand.
- **`MirrorLaw`** (ExpandedLib.Testing): compares a mirrored hand's shape and layout with the drawn hand's reflected in x = 8 or z = 8.
- **`BlockEntityMpBench.TurnedToRest`** (ExpandedLib.Industry): a bench that counts the radians its node turned, not speed by time, overrides it to have `StrokeLeft` called once more when the run comes to rest, for the turn made in the step it stopped in.
- **A layout says which faces take a block** (ExpandedLib): a cell of a layout file lists them in `attachFaces` (`LayoutAssetCell.AttachFaces`), letters of `neswud` in the north frame, `""` for none. On a filler cell it stands in place of the definition's `allowAttach` or `attachFaces`; on the cell `[0, 0, 0]` it covers the principal of a `BlockFilledMegastructure`, which then takes a block on a plain right click, and holds one that needs a support, on the listed faces only (`BlockLayouts.PrincipalAttachFaces`, `BlockFilledMegastructure.CanAttachBlockAt`). For example, `{ "at": [1, 0, 0], "attachFaces": "eu" }`. A code-first definition with a layout takes no `allowAttach` from the `Attach`, `'+'` or `Host` symbols of its footprint, so list the faces in the layout file.
- **`Protection`** (ExpandedLib): asks land claims, padlocks and reinforcement at once whether a player may use, or build and take away, at a cell or at several. `Refusal` gives the first reason, `Refuses` also tells the player. A filler cell answers for its principal too. A block that does an act of its own asks it first, as in `Protection.Refuses(world, player, EnumBlockAccessFlags.BuildOrBreak, pos)`.
- **The stranger law** (ExpandedLib.Testing): `StrangerLaw.Run` lets a stranger click, strike and break every finished block of a domain under a claim, a padlock and reinforcement, and names what he changed or got.
- **`IHandAssemblyFaces`** (ExpandedLib): a hand-assembled block that joins by faces and is no network node gives its open faces, its placements and what it joins, and gets the rings, the line and the keys of a shaft or a pipe.
- **`PipeNetworkState.SupplyPressure`** (ExpandedLib.Industry): the pressure a gas run is fed to, which is the highest it stood at over its last two network seconds, or what stands in it while it leaks. Judge a machine's working pressure on it when the machine draws from the run itself, because whether `SettledPressure` shows that draw depends on which of them ticks first. It is null until three network ticks after a run is loaded, merged, split or first filled, so fall back to `SettledPressure` until then.
- **`StructureClick.PaysStage`** (ExpandedLib): whether a click is meant for the next stage of an unfinished machine.
- **`BlockEntityMultiblockStructure.CheckStructure`** (ExpandedLib): checks a structure at once on the server, not at the next monitor tick.
- **A structure tells that it is complete** (ExpandedLib): a player within 32 blocks reads its complete line once when it completes, not when its
  chunk loads nor within 10 seconds of its loss, and again on the sneak and sprint right-click with an empty hand
  where no other action takes the click.
- **A mod can drop a key from its config section** (ExpandedLib): `ExConfigDocument.RemoveKeys`. A saved section keeps every key its config class no longer has, until the mod removes it here.
- **A pipe block decides what shuts its open ends** (ExpandedLib.Industry): implement `IPipeEndRule` on the node block. Ends of a block without it are shut by any block but air, as before.
- **A pipe block writes its own readout** (ExpandedLib.Industry): override `BlockPipe.WriteRunInfo` to replace the lines a player reads on a run. `BlockEntityPipe.FlowRate` and `BlockEntityPipe.OpenEnds` give the flow and the count of leaking ends.
- **Breaks that may be refused** (ExpandedLib): `BlockBreak.Stands` says after the base call whether the block is still there, `BlockBreak.StandsBlast` says the same after `base.OnBlockExploded`, `BlockBreak.Refused` asks the behaviours for a break that never makes that call. `BlockEntitySandStation.BreakHarvest` reads what a break of the station spawns.
- **The refused break law** (ExpandedLib.Testing): `BlockLaws` strikes every block, filled, under a behaviour that stops the break, and it must keep everything.
- **`SourceLaws.UnaskedBreaks`** (ExpandedLib.Testing): names a block's `OnBlockBroken` override that drops or removes something before it knows whether the break was refused.
- **A reflected layout and footprint** (ExpandedLib): `MultiblockLayoutBuilder.MirrorX` and `StructureFootprint.MirrorX` turn a structure and its filler cells into the other hand.
- **The brick an empty cell is outlined in** (ExpandedLib): a structure's block may name it in its `multiblockOutlineVariant` attribute.
- **A `fill` that tells its neighbours** (ExpandedLib): a setup's `fill` with `"update": true` tells the neighbours of each cell it set once its box stands, on the test harness and in a scenario. Without it none are told.
- **Refits** (ExpandedLib): `ConstructionStages.Refit` (JSON `refits`) declares a further set of parts a finished machine takes, paid stage by stage
  with its own save entry, slot and drops. `MarkRefit` starts one or answers the refusal as a `ClickAnswer`,
  and `IRefitHost` lets the machine refuse the work with a sentence, or every refit while it is broken down.
  A right-click with the refit's diagram marks the machine or takes the mark off; the held diagram shows the added parts, the cells and the bill.
  `GetDiagramInteractionHelp` is that click's hover help, for a block that answers its controls' help itself.
  A sneaking right-click with the tool of the last paid stage takes that stage back and gives its materials, but those required with `spent`.
  A layout names a refit's stage `domain:refit/stage`: a cell whose boxes all start at such stages is the machine's from the refit's first paid stage,
  and `OpensPortAt` and `ClosesPortAt` change the ports of standing cells at its last.
  `ExRefit.MachinesFor` lists the machines a diagram's refits are for. The handbook's page of a machine names its refits, and leaves out one whose
  diagram the running release withholds.
- **`emptied` beside a refit's boxes** (ExpandedLib): a layout cell with `emptied` may carry boxes that all start at a refit's stages. The machine holds
  the cell from its first stage and the refit only gives it boxes. `MegablockFrames` (ExpandedLib.Testing) reads a cell whose boxes all start at a
  refit's stage as whole.
- **`WindowRig` for a window that reads the loaded blocks** (ExpandedLib.Testing): its api has an object cache, and code that takes it as an `ICoreAPI` sees the same world.
- **Refits in the block laws** (ExpandedLib.Testing): `DrawLaw`, `StageSoundLaw`, `StructureBreaks` and `BreakLaw` judge every stage of
  every refit on a finished block; `StructureBreaks.Spawn.Refit` names the refit a break was made at.
- **A setup builds a refit** (ExpandedLib.Testing, ExpandedLib.DevTools): `refit` beside `complete` on a `place` or a layout's block, or in a `complete`
  step, completes the machine, marks the refit with its diagram and pays its stages, on the harness and in the live runner; `to` then takes 0, a
  number of stages, a stage's name or `"all"`.
- **`StackDraught.MixedGasC`** (ExpandedLib.Industry.Heat): shares the pull of one `StackBore` among the `StackInlet`s of its `StackRun`s.
- **`MpRunReading.DriveNm`** (ExpandedLib.Industry): the torque a run is driven with before any load, so a machine on a standing "mpshaft" run can tell an overload from a missing drive.
- **How drives share a line** (ExpandedLib.Industry): `MpRun.ReadDrives` gives, at a node of an "mpshaft" run, the part of the load its own drive bears, the load on all the drives and the most they give together, and how many push against it.
- **A main's readout on a machine that is no pipe** (ExpandedLib.Industry): `PipeReadout` syncs the run a machine blows into and prints the lines a pipe prints, and `BlowerReadout` prints whether the blower stands, blows, or is blocked by a full main that nothing draws on.
- **`BlastGaugeLaw`** (ExpandedLib.Testing): an air main a furnace draws on keeps its gauge at whatever moment of the second a blower blows into it, and every type of the mod that calls `BlastMain.Blow` is judged.
- **Whose fire a spill is** (ExpandedLib.Industry): `MoltenSpill.Land`, `Pour` and `Ignite` take the uid of the player who let the metal go, and `TapPort.SetPlugged` takes the uid of who opens the hole, kept as `OpenedByUid`. Without one the fire belongs to nobody and is not set inside a claim.
- **Claims with no player at hand** (ExpandedLib): `LandClaims.AnyForeign` tells whether cells are in the claim of another owner than the cell an act comes from.
- **A multiblock tells when a part of it is unloaded** (ExpandedLib): `BlockEntityMultiblockStructure.AnyCellUnloaded()` is true while a cell of the layout lies in a chunk that is not loaded. Return it from `StandsStill` to keep the machine from running on cells that read as air.
- **`BlockLock.HoldsProtection`** (ExpandedLib): whether a player holds the plumb and square or a padlock. A block that answers a click itself asks it and returns false, so the item gets the click.
- **`ProtectionLaw`** (ExpandedLib.Testing): on every cell of a finished machine a right click with the plumb and square or a padlock must reach the item. `BlockLaws` runs it as `protection`.

### Changed

- **`HelpLaw`** (ExpandedLib.Testing) also refuses a colon (HT9) and more than 7 words (HT10) in a help line.
- **A joint takes one of several fasteners** (ExpandedLib): the `Fastener` of a `HandAssemblySpec` may be an any-of of whole codes, `@(a:b|a:c)`. A joint is paid in one kind, the names are read joined by "or", and taking the part off gives back the kind that was spent. The first code named is given back where none is recorded.
- **Breaking gives an any-of back** (ExpandedLib): a construction stage paid through an any-of ingredient gives back the code it was paid in. A stage that asked one code alone before it took an any-of names that code in the ingredient's `formerCode` (`ConstructionStage.Formerly`), and it is given back where no paid code was stored. An any-of with neither, and one of a stage built free in creative with Ctrl, gives nothing back.
- **`MegablockFrames` counts a door's shut leaves** (ExpandedLib.Testing): a part drawn inside the shut box of a cell's door is within its cells. An entry of a reaches file that only covered such a door is reported as unused.
- **A square rod has no sheet face** (ExpandedLib.Testing): the view rule G15 judges a thin item only when one side is thinner than both others.
- **For modders, a stalled server hands no machine a long tick** (ExpandedLib): the `dt` of a live tick is at most twice the interval on `BEBehaviorFastForward` and on a `loaded` production machine too, as it already was on the others. Time spent unloaded or slept is still replayed.
- **A world does not open on a game version the library was not made for** (ExpandedLib): a build for 1.22 ends the server on 1.23 before the world is
  loaded, and the reverse, because the game would throw out the contents of every machine it has no code for. The log, or the screen in single player, says which version is needed.
- **A world does not open beside an outdated mod either** (ExpandedLib): with Pipes and Power Expanded below 0.7.1 or Steelmaking Expanded below
  0.10.1 the server stops before the world is loaded, where it only wrote a message before. The log, or the screen in single player, says in English,
  Russian or Ukrainian which version is installed and which is needed. It names an exlib to go back to only when every other mod runs on it, says
  nothing of a mod that is switched off, and finds an outdated mod in the folders of the config and of `--addModPath` too.
- **A two-handed block follows its site** (ExpandedLib): where `StandAllowed` takes no stand of the drawn hand, a placement puts down an allowed stand of the mirrored one, and sprint and right click goes only to a hand the site takes.
- **Test folders of the templates** (ExpandedLib.Templates): the templates write tests into `Integration`, `Rules` and `Support`, and goldens into `Data/goldens`.
- The test harness reads a mod's goldens from `tests/Data/goldens` when that folder exists, else from `tests/goldens`.
- **Pressures under 1 atm** (ExpandedLib): in metric, `ExMeasure.Pressure` prints a pressure under 1 atm in kPa with one decimal, as `5.2 kPa`, and `PressureRange` prints both figures so when the limit is under 1 atm. From 1 atm on they print atm, and imperial prints psi, as before.
- **A Release build of a mod names no folder of the build machine** (ExpandedLib): its dll and pdb name the sources from the repository root, as `/_/src/A.cs`. Set `DeterministicSourcePaths` to `false` in the project to keep full paths.

### Fixed

- **A machine that stands across the edge of a land claim** (ExpandedLib): its cells outside the claim no longer let a stranger use or break it when its main cell stands inside.
- **A flame held to a filler cell asks the main cell's protection** (ExpandedLib): a land claim or another player's padlock there stops it. The flame was handed to the main cell unasked.
- **A furnace of Steelmaking Expanded whose flues end in an open pipe no longer chokes** (ExpandedLib.Industry). `PipeNetwork.TryProduceGas` answers `true` when a full run let the gas out by its open end.
- **A charged pipe run that springs a leak loses its pressure while a blower or a boiler still feeds it** (ExpandedLib.Industry). In 0.9.0 and 0.9.1 the gas fed in made up for the leak, so the run could stand above 1 atm with an open end. It now falls to 1 atm, as it did on 0.8.4.
- **A machine tool says at once why it will not cut** (ExpandedLib.Industry): `BlockEntityMachineTool` judges the piece as the cut is begun and while `BeforeCut` answers false. Chips of another item have a line of their own, with their name; `ChipsInfoKey` and `OtherChipsInfoKey` give a machine its own words.
- **An overloaded machine tool no longer reads as one without a drive** (ExpandedLib.Industry): `MachineCutVerdict.Overloaded` is the verdict while the run stands though its drive gives torque.
- **A hold on a moving control outlasts the part** (ExpandedLib): `ControlHold.Keeps` goes on while the aim is on any cell of the same machine. It ended when the part moved out from under the crosshair.
- **A paragraph of a handbook page file starts without a blank** (ExpandedLib): the file's own line break after a `<br>` was shown as one.
- **A diagram a mod no longer has is not listed** (ExpandedLib): `RecipeDiagram.IsDiagram` and the lists of a bill leave out the items that only an old
  save remembers.
- **Iron Industry Expanded 0.7.0 runs on this version** (ExpandedLib): the overload of `ConstructionStage.Require` it calls is back, so the library can be updated alone.
- **Definitions register in one order on every build** (ExpandedLib): `ReflectionScan.GetCandidateTypes` sorts an assembly's types by full name, so
  the recipes of a mod load, and lists of them read, the same whichever machine compiled it.
- **A structure's missing blocks are counted on a client that never drew its outline** (ExpandedLib).
- **A take-off with the wrench tells the block of a break** (ExpandedLib): `OnBlockBroken` of the block's behaviours and of its block entity runs before a
  hand-assembled piece comes off, so contents spill and what stood on the piece settles as when it is broken. The piece itself still comes back once.
- **One reinforcement for a whole structure** (ExpandedLib): reinforcing, locking or striking any cell of a large machine now counts for the whole of it, and a blast takes its strength once. Reinforcements already put on separate cells of a machine are added together the first time it is asked about.
- **Spilled metal and land claims** (ExpandedLib.Industry): metal spilled outside another player's claim no longer runs into it or sets a fire there.
- **A refused break changes nothing** (ExpandedLib, ExpandedLib.Industry): where a reinforcement or another mod's behaviour stops the break, a pipe, a shaft or a sand station keeps its place in the network, its caps and its casting.
- **Old blocks far from spawn** (ExpandedLib): blocks and chests of an older version of a mod are brought up to date wherever you walk. Before, only those near spawn were: further out they stayed unknown blocks, though the log said they were migrated. A machine there that had lost its contents and could not be used or broken works again too. A world already opened with 0.9.1 comes right as you visit each place.
- **exlib's assets and texts in a mod's own repository** (ExpandedLib.Testing): the package copies exlib's `modinfo.json` and assets into `exlib/` of the test output, and a harness world and `RealLang` read them there when the repository holds no exlib. A world loaded none of exlib's shapes, patches and texts, with no message, and `RealLang` answered with bare keys, as `exlib:unit-celsius`.
- **A padlock holds against a crucible** (ExpandedLib.Industry): a player a padlock keeps off a block that takes liquid metal can no longer pour a crucible into it, at the block or through a filler cell, sneaking or not. The refused player is shown the game's line.
- **A padlock holds against the wrench** (ExpandedLib): a player a padlock keeps off a network block, such as a pipe or a valve, can no longer turn it with a wrench. The refused player is shown the game's line.
- **A steady gauge on an air main** (ExpandedLib.Industry): the pressure of a main that blows a furnace stays at what the furnace takes the air at. It jumped to the blower's highest pressure once a second and fell back. The furnace's air is the same as before.
- **Blocks and items of other mods that fail** (ExpandedLib, ExpandedLib.Industry): where exlib asks another mod's block or item for its boxes, mesh, name, colour or interaction help and that code throws, the log names its code once and the game goes on with a plain answer: the boxes of its JSON, no mesh, its code as the name, no help lines. Changing the held item while looking at such a block could end the game.
- **Build outline** (ExpandedLib): wrong blocks show through the cells still to build.
- **Interaction help** (ExpandedLib): the lines follow the held item while you keep looking at the same block.
- **`TestWorld`** (ExpandedLib.Testing): a replaced block's `OnBlockRemoved` runs with the new block already in the cell, as the game's does.
- **Stages paid in two materials** (ExpandedLib): where several construction stages store their material under one key, the first paid stage picks it and the later ones take that material alone, which the help and the block info name. Such a machine could be paid in iron and then in steel, and breaking it gave steel for every stage. A machine already built that way can be finished in the last material it was paid in.
- **Large machines and land claims** (ExpandedLib): a megablock is no longer placed with a part of its footprint in a claim where the player may not build; the right to use alone is not enough. The refusal names the owner, and the preview shows the claimed cells red.
- **Pipes across a chunk edge** (ExpandedLib, ExpandedLib.Industry): steam or water used while the far part of a run was out of range no longer comes back when you return, and what the run gained meanwhile is kept. Two parts of a saved run that load apart each bring their own share.
- **Kept scenarios of an earlier session** (ExpandedLib.DevTools): a scenario run after a restart passes over a plot where a kept one stands. It started on the first plot again and failed at its first block.
- **Drops of a break outside the plot** (ExpandedLib.DevTools): `break` collects what a block drops wherever it stands. For a block more than 2 cells outside the plot it read "dropped nothing".
- **Runs beside another network** (ExpandedLib.DevTools): `run` and a run of a layout count the cell past each end as part of the run only when a network stands there and the two cells connect. A pipe of another run or a machine on no network past the end failed the step.
- **A machine that lost cells to 0.9.0 gets them back from a mod built since** (ExpandedLib): 0.9.1 laid them again only for a mod built against an older exlib. A mod marked `ExPublishedSaveKeys` now gets them back too, whatever it is built against.
- **A finished machine leaves the plumb and square and the padlock to the item** (ExpandedLib): `ExRightClickConstructable` and `ClickPipeline` took the click, so a machine could be reinforced or locked only with sneak held.

## [0.9.2] - 2026-12-30

### Changed

- **Recording is on where the dev tools mod is installed** (ExpandedLib.DevTools): every player may start `/exmod record`; `AllowPlayRecorder` false keeps it to players with `controlserver`. The mod's zip is a file of each exlib release.

### Fixed

- **Crash on opening the handbook** (ExpandedLib): with some mods installed the game crashed when a player opened the handbook, because exlib took a file of theirs for one of its own handbook pages. It leaves such files alone now, and a page it cannot read is named in the log and no longer stops the handbook.
- **Crash beside a display block** (ExpandedLib): with Universal Display Lib installed the game crashed soon after joining a world, when a player looked at one of its blocks with an item in it, because exlib asked the block for its outline before the block had finished loading. It now waits until the block is ready, and if a block of another mod fails there, the log names it and the game goes on.
- **Other mods' models and outlines** (ExpandedLib): a model of another mod that cannot be drawn on the ground no longer ends the game, and an outline of enormous size no longer stops it.

## [0.9.1] - 2026-12-29

### Fixed

- **Older machines run through missed time** (ExpandedLib): Pipes and Power Expanded and Steelmaking Expanded machines were run through the time a player slept or was away: boilers could explode, engines break and furnaces go out. They stand still for that time again, as before 0.9.0.
- **Older machines that lost cells** (ExpandedLib): boilers, engines, the fluid pump and the mechanical blower of the same two mods lost cells of their body and their pipe connections when a chunk loaded, and read as incomplete. They keep them, and a machine 0.9.0 has already damaged is made whole when its chunk loads. A cell something was built in stays as it is: take that out and load the world again. What an explosion took and what had leaked away does not come back.
- **exlib failed to start beside some mods** (ExpandedLib): a mod with optional support for another mod that is not installed could stop exlib, and with it every mod built on it, or keep a server from starting. exlib now starts; a block method it cannot reach is named in one warning with its mod and what is lost.
- **Admin commands of older mods open to every player** (ExpandedLib): in 0.9.0 any player on a server could run `/exmod molds` of Steelmaking Expanded and switch its molds off. It asks for the `controlserver` privilege again, as does every `/exmod` command of a mod built for an older exlib that names no privilege of its own.
- **Roof beams lost to the thaw** (ExpandedLib): the game's roof beams and ridge beams, and the iron-tread stairs of Iron Industry Expanded, took a snowed form in snow and could lose every beam, or every railing and newel post, as it melted. They take no snow now, as in the game without exlib, and those standing snowed in a saved world are cleared as their chunk loads, with everything on them kept.
- **For modders** (ExpandedLib): a production machine of a mod compiled against an exlib older than 0.9.0 now takes the `loaded` fast-forward mode unless its block or class names another.
- **For modders** (ExpandedLib): the footprint of such a mod's filler host is laid at the angle its own `StructureAngle` or `BodyAngle` gives, not at its side's.
- **For modders** (ExpandedLib): the snow cover of a block with a dash in its code is found only for exlib's blocks and those of a mod that lists exlib among its dependencies, and never for a block with a block entity in any of its covers.
- **A network node with no `type` group** (ExpandedLib): `NetworkNodeContractCheck` names what refuses the placement and the entity behaviour that serves a block which is no piece of a run. It said the block can never be placed, also of one whose class places itself.

## [0.9.0] - 2026-12-29

### Fixed

- **A network block that declares another as its drop** (ExpandedLib): one whose only `drops` entry is a network block of
  another type drops, and is picked as, that block in its fallback orientation. It dropped itself.
- **The preview's textures** (ExpandedLib): the see-through preview of a held block wears what its stack is placed in, read from the attributes the construction's `placedKeys` name. It was drawn in the block's own textures.
- **Block info box too narrow for an indented line** (ExpandedLib): the longest line of a construction bill no longer loses its end. `ExInfo.Indented` writes such a line and `ExInfo.Plain` takes its markup out again.
- **Chains and belts too bright** (ExpandedLib.Industry): `ChainRenderer` and `BeltRenderer` darken a face by where it looks, as the parts beside them are, and `BeltMesh` gives its faces normals. The mesh handed to either needs its normals in the vertex flags.
- **Light that stayed dark in a place built while the player was away** (ExpandedLib): a torch, lamp or glowing metal set there once the player had arrived could light nothing around it, on the player's screen or in the light the server stores and sends. Mended on both sides for every light, of the game and of every mod.
- **What a full inventory leaves over** (ExpandedLib, ExpandedLib.Industry): parts given back by a construction stage or hand assembly, chiselled metal and castings drop what found no room in the inventory; it was lost when only a part of the stack fitted.
- **The outline round a buried cell** (ExpandedLib): where a megablock part's own drawing hides a footprint cell from all four sides, the build outline and the outline of a lone part tint the cells beside it that the drawing reaches. The cells are tinted only and are never wanted.
- **Coal at a red heat** (ExpandedLib): burning fuel from 550 to 850 C turns red band by band toward the game's ember texture. It drew darker than cold coal.
- **Ignite beside a fire** (ExpandedLib.DevTools): a scenario's `ignite` step passes when the block catches from a neighbour while the flame is held.
- **Missing report** (ExpandedLib): an empty cell whose wanted code is an alternation holding the filler is listed with the missing blocks.
- **A reason shared by several cells** (ExpandedLib): the missing report writes it once.
- **A block in the way in the missing report** (ExpandedLib): a block standing in a cell that stays empty is named, as "In the way". The report asked for air.
- **No positions in the missing report** (ExpandedLib): a part to turn is named with its side alone, once for each side. The outline marks where it stands.
- **Two lines of one name in the missing report** (ExpandedLib): wanted codes that read alike are counted together, and a code that takes a filler or a part is named after the part.

### Changed

- **Stroke jobs of a machine tool** (ExpandedLib.Industry): `work.strokes` counts whole strokes of the machine, not turns of the drive. A machine's `data.stroke` gives the `turns` of the drive a stroke takes and the `index`, the part of its clip at which it is counted; without it a stroke is one turn. A stroke begun part way is not counted, and a load keeps the count and the drive's angle. `BlockEntityMachineTool.StrokesAt` gives a client the count at the angle it draws, and `StrokeSense` the way its clip plays.
- **A belt's reach** (ExpandedLib.Industry): `MpBeltReachBlocks` is 8 by default, up from 5.
- **A wrong block with a reason** (ExpandedLib): when `BlockEntityMultiblockStructure.UnfinishedReason` answers a line for a cell holding a block the layout does not take, the cell counts as unfinished, not wrong. The override is asked for every such cell, so one that answered for a cell whatever stood there now has to look at the block.
- **The outline's colour of an empty cell** (ExpandedLib): a structure's block may name it per wanted code in its `multiblockOutlineAs` attribute.

- **A filler cell with an empty box list** (ExpandedLib): `FillerCell.CollisionBoxes` or `BlockEntityStructureFiller.CollisionBoxes` set to an empty array is a cell with no box, neither solid nor selected, where it was the full cube; null is still the full cube. A cell whose principal is gone keeps the full cube.

### Added

- **Selection of a claimed cell** (ExpandedLib): a principal's block entity that implements `ICellSelection` answers the
  selection boxes of a filler that carries its own boxes. It was always the one box over them.
- **Refused hand-assembled megablocks are drawn** (ExpandedLib): a held `BlockFilledMegastructure` that is offered no
  placement shows red with its reason. `IHandAssemblyPart.CellMarks` outlines the cells another block belongs in.
- **Scenario checkpoints** (ExpandedLib.DevTools): a scenario run saves the world and what the player holds before a
  top-level step, and `exmod scenario NAME -From <step>|last` goes on from there. Its result lines read
  `from step <n>:` and it writes no recording.
- **`IStructureFittings`** (ExpandedLib): a block entity with fittings on its structure's laid blocks. A setup's
  `complete`, on the test harness and in a scenario, calls `FitRemaining()` once the layout stands and every part has
  its last stage, and not when `to` stops short of it.
- **Cells a standing part takes** (ExpandedLib): `FootprintClaims` lays or frees filler cells of a built part, all or none, and `IClaimedCells` on its block entity keeps the ones beyond the declaration with the part.
- **One any-of choice across stages** (ExpandedLib): an any-of ingredient whose `storeAs` key an earlier stage has
  stored asks that code alone, so later stages take the brick the first one was paid in. `StageWildcardsCheck` allows
  such a key to be stored by several stages whose any-of codes are the same. A `paidTextures` template fills a stored
  code by its path.

- **Snow kept off cells outside a layout** (ExpandedLib): `BlockEntityMultiblockStructure.NoSnowBeyondLayout` adds world cells to the ones the structure marks in `NoSnowCells`.
- **Parts outside a layout** (ExpandedLib): `BlockEntityMultiblockStructure.MissingBeyondLayout` adds cells the layout does not draw to its completion check, outline and report, `OwnsBeyondLayout` makes `OwnsCell` and `FindAnchorOwning` answer for them, and `MissingCell.Reason` gives such a cell its own report line.
- **`ChainMesh`** and **`ChainRenderer`** (ExpandedLib.Industry): a chain of whole links drawn between two points that move, turned and never stretched, lit cell by cell.
- **Stages that have gone** (ExpandedLib): `ConstructionStages.Gone` (JSON `stagesGone`) names a stage a construction no longer has, the stage it is read as, and the keys and marks it sets, so a part saved on it keeps what it paid. `ConstructionStages.Numbered` (JSON `stagesNumbered`) gives the older list's order, by which a part saved with a stage's number and no name is read.
- **`ExDrops.GiveOrDrop`** and **`ExDrops.Give`** (ExpandedLib): give a player a stack; the first drops what found no room, the second leaves it on the stack. The game's `TryGiveItemstack` answers true when any part fits.
- **`GiveUse`** (ExpandedLib.Testing): names every source line that calls `TryGiveItemstack` past `ExDrops`.
- **`ExDrops.OnTop`** (ExpandedLib): raises a spawn point out of the collision boxes of its cell, so a dropped stack rests on top of them.
- **`show.hide`** (ExpandedLib): a job lists elements of its piece's shape that a machine tool leaves out while the piece is mounted, from the mesh and the selection box.
- **A pipe passthrough assembled by hand goes through the wall** (ExpandedLib.Industry): `BlockPipePassthrough` offers first the way that meets a neighbour's pipe joint, else, in a wall, the way from open side to open side.
- **A hot piece in tongs sits between the jaws** (ExpandedLib): a mod that depends on exlib gets the game's tongs transforms from the item views pass, unless a collectible states its own. `TongViews.PoseOf` and `TongViews.Hold` give a mesh made at run time its own.
- **Hot long stock in tongs is no longer carried two-handed** (ExpandedLib): the long carry stops while a piece is too hot to touch and held in tongs, and returns when it cools.
- **Turning a held machine** (ExpandedLib): with a megablock that stands in two or more ways in hand, right click turns it, sprint and right click gives its other hand, and sneak and right click places it as shown; the choice stays until the item is put away. A block that answers a right click by itself gets it first, as a chest does. The held item's help names the clicks. `"placed": { "turned": false }` leaves a block out.
- **`MpRun.TryRestoreAngle`** (ExpandedLib.Industry): puts an "mpshaft" run that has not turned back at a node's saved angle after a load; the run saves no angle itself.
- **`TestWorld.AddPlayer`** (ExpandedLib.Testing) is public: a test reads what a client player is told of a refused click.
- **`flame` law** (ExpandedLib.Testing, run by `BlockLaws.Run`): a flame held to a built fire that answers `IIgnitable` reaches the held item with a plain and a sneak click, and a help line offering one names sneak.
- **`ignite` by a client's hand** (ExpandedLib.DevTools): under `EXMOD_HAND=client` the setup step holds a lit torch, or the stack of its `with`, on the fire as a player does, with its `keys`, `control` and `face`.
- **`ignite` on a fire that lights inside the ask** (ExpandedLib.DevTools, ExpandedLib.Testing): a block that refuses the hold while its block or saved state changes counts as lit, and both runners aim the player at the cell of `at`, on the box of the step's `control`.
- **`TestWorld.ClientApi`** (ExpandedLib.Testing): its world answers `PlayerByUid` with the players of the world, so a client entity reads its player.
- **`TestWorld.ClientApi`** (ExpandedLib.Testing): its world's `Claims.TryAccess` answers true, as the server world's does, so a client's click reaches the block's behaviors.
- **`DrawnCell.WithParts`** (ExpandedLib.Testing): a drawn cell with the moving parts of a `BEBehaviorMotion` at their pose.
- **`MotionHeat`** (ExpandedLib.Motion): the glow of a carried item stack from its temperature, read again only when it has changed.
- **`MotionAttachment.WorkItem`** (ExpandedLib): a smithing work item carried on the motion layer is drawn with the anvil's work item shader, hot or cold, as vanilla draws it on an anvil.
- **`MotionGlow.WorkTempC`** (ExpandedLib): a hot work piece on the motion layer is drawn as `HeatShader.Work` draws it; a machine tool's mounted piece glows as it cools. `HeatLaw.ColdAttachments` (ExpandedLib.Testing) finds a `MotionAttachment` made with no glow.
- **`PortReloadLaw`** (ExpandedLib.Testing, `Laws/`), run by `BlockLaws.Run` as `port reload`: every port
  a footprint cell hosts is on the network of the member stood against it after their chunk loads back.
  `TestWorld.LoadChunkAt` reads every block entity before it initializes any, as the game does.
- **`GameWorlds`**, **`TestWorld.MarkSwept`** and **`Sweep`** (ExpandedLib.Testing): a test assembly shares one loaded game, put back after each case.
- **`ClientTwin.DrawMotion`** (ExpandedLib.Testing): gives a twin's motion parts to the client's renderer, as its next frame does.
- **`MultiblockAnchorLink<T>.Rescan`** (ExpandedLib): lets a part scan for its anchor again at once after a scan that found none.
- **`BlockBehaviorExSideChoice`** (ExpandedLib, registered `ExSideChoice`): declares the two hands of a two-handed block, two mirrored states of one variant group. A placement, the preview, drop and pick give the drawn hand, on a block network node too, unless the player has turned the held block to the other. `PlacementLaw` holds the drawn hand for both and names a placement that lands the mirrored one.
- **`IMegablockFootprint.StandAllowed`** (ExpandedLib) and the block attribute `placed` (`front`, `worked`): a megablock of two or more cells that leaves `PlacedBlock` to the library is placed with its declared front toward the player, among the states `StandAllowed` takes. `IMegablockPlacement.PlacedBlock` has a default body with the same rule.
- **A mounted piece on a mirrored machine tool** (ExpandedLib.Industry): the mirrored hand of a machine tool with `ExSideChoice` holds its piece in the seat taken across the cell's middle on the axis of `face`, turned and never reflected, with the spindle line and the piece's selection box beside it. A seat of `config/jobmachines` names the axis its pieces are even along in `evenAlong` (`JobSeat.EvenAlong`, `MachineAnchor.EvenAlong`), z when left out.
- **`BlockLock.TakingRefusal`** (ExpandedLib): the padlock or another player's reinforcement that keeps a player from an act that takes work away from a block, as dismantling does.
- **`BillSources.RegisterFrame`** (ExpandedLib): names the block that a stage-built block made by no grid recipe is changed from. Its bill takes one of that block in place of its first stage, and the handbook lists it as built of it.
- **`JobLoader.WholeNumber`** (ExpandedLib): the reader of a job file's whole numbers, for a work schema's own keys. A work schema that throws on a job or machine file refuses that file by name and the rest load; a job file whose output or byproduct is no block or item is refused.
- **`formerCode` in an `exlib-seam` deposit** (ExpandedLib): a renamed seam reads the ore maps that world regions saved under its old code.
- **Slags of their own kind** (ExpandedLib.Industry): `separateSlag` in `config/metals/` (`MetalDef.SeparateSlag`, `MoltenMetal.IsSeparateSlag`) names a slag that lands as a slag heap and neither shares a bath with common slag nor pushes it along a canal. `legacyMark` (`MetalDef.LegacyMark`) loads a saved stack carrying that attribute as the metal's own item, and `MetalRegistry.SetRecoveryCount` replaces the units-per-bit rule of recovery for one molten item.
- **The `machining` work schema** (`MachiningWork`, ExpandedLib.Industry): machine tools as `config/jobmachines` files, their mount points as seats, and cuts as jobs, with the `MachineKind` and the `MachiningJob`s built from them. Of two jobs of one machine that pose one item differently, or cut one piece by one step under one diagram, the first in load order stands and the later is reported and left out of `MachiningWork.JobsOf`. Each cut makes a process line a piece, naming its step and machine, and a bill edge at each block of the machine for its output and each byproduct.
- **The heat glow layer** (ExpandedLib): `HeatGlow` is the one curve of temperature to vertex glow, incandescence colour and 50 C bands; a block declares its hot shape groups with `ExBlockDef.HeatGlow` (`attributes.heatGlow`), its entity answers them through `IGlowsWithHeat`, and `HeatShape` and `HeatTextures` draw them in a chunk mesh. A `HeatShape` is one reading of the heat (`Read` for declared groups, `At` for a whole shape, as of a hot item) that gives both the mesh key and the glowing shape, and holds a falling band for `HeatGlow.FallHoldC`. `HeatShape.Fuel` is `At` for burning fuel, which draws the game's ember texture in a band `HeatGlow.Embers`. `ExMeshCache.SharedShape` gives the one parsed shape of a path. A group declared `"as": "fuel"` draws the ember texture in a band `HeatGlow.Embers`. `HeatGlow.Set` writes a temperature's glow into a mesh and `HeatTextures.MeshOf` meshes a hot item. `HeatShader` sets a live draw's shader (`Surface`, `BeginWork` with `EndWork`, `Work`) and `HeatGlow.Light` is the block light of hot metal. A hot piece a machine tool turns on its mount glows. Hot metal in a chunk mesh is baked to the colour of the live piece on the anvil (`HeatTextures.ShadeMetal`); a group declared `"as": "surface"`, a texture code under `surfaceTextures` and `HeatShape.Surface` keep the colour of metal in a mould (`HeatTextures.Shade`). The page is Heat Glow.
- **`HeatLaw`** (ExpandedLib.Testing): finds a second glow curve, a bright shape group that is not declared, a declared group that does not follow its temperature, and a hot class drawn without the layer.
- **Schemas for the editor** (ExpandedLib): a build of a project that references the package copies the file format schemas into `.exmod/schemas` of its repository.
- **The nearest known name in a catalogue refusal** (ExpandedLib): an unknown key of a catalogue file, and in a job or machine file an unknown seat, department, stack type, work schema, work key or step key, is reported with the known name it most likely means. A machine key written with the wrong domain is offered the declared key of the same name.
- **`BlockLayouts.ReadFile`** (ExpandedLib): the layout a reference names, for a part that places its own cells, such as a fitting; a layout read this way gives no block a footprint.
- **`MaterialRoleDef.UnlessMods`** (ExpandedLib): a material role row, `unlessMods` in `config/materialroles.json`, is dropped while any of the mods it names is loaded, and no path prefix row of its role takes the code it names.
- **`TestModLoader.Without`** (ExpandedLib.Testing): makes mod ids absent. `em` and `industrialstory` are absent until added, where `IsModEnabled` answered true for every id.
- **`ConstructionStage.Skipping`** (ExpandedLib): refuses variants of the wildcard in the ingredient last required.
- **`CollectibleMappings`** (ExpandedLib.Testing): names each block entity or behaviour source that saves a stack and does not override both collectible mapping methods, and each source that fixes a stack's id without handing the stack to its collectible.
- **The `rolling` job work** (ExpandedLib.Industry): every machine whose work is `rolling` gets one job a stock form and roll set branch, derived at load, from the form's item to the thinnest stopping point of the branch (`RollingWork`). `RollSetSpec`, `RollSetItem` and `RollSets` moved here from `iiex`.
- **Feedstock admissions count as made** (ExpandedLib.Industry): `ObtainabilityCheck` takes the code a loaded piece is taken in as for made, so a stock piece needs no exemption.
- **`IJobWorkSchema.PrintsJobs` and `BillsJobs`** (ExpandedLib): a work schema may keep its jobs out of the process text and out of the bills. The bills list the jobs kept off the text after the other jobs.
- **`currentStageName`** (ExpandedLib): a construction saves the built stage's name beside its index, and a load takes the stage of that name, so a stage put into a construction does not move a saved build. A save with no name, or with a name no stage has, is read by the index.
- **The `casting` work schema** (`CastingWork`, ExpandedLib.Industry): casting stations as `config/jobmachines` files and patterns as jobs, with the station and the `MoldSpec` built from them; its station code is the machine's full key, and a bare station word no kind declares names iiex's. The jobs add nothing to the process text or the bills. `IJobWorkSchema.ClashReport` gives the field and words of a clash. A number beyond a float's range in a job or machine file is refused. Sand stations cast from these jobs: `CastingWork.For` and `SpecsOf` give a pattern's specs, `CastingPatterns.IsPattern` is true for an item a casting job names, and the station kinds are the casting machines of `config/jobmachines`; `config/castingstations` is not read, and a `mold` attribute casts nothing: the load reports every item that carries it, and the wiki page Extending-Processes (A pattern for a station) says how to write the job. `CastingStationRegistry`, `CastingStationSet`, `CastingStationKind.SameAs` and `MoldSpec.TryParse*` are gone: `CastingWork.Stations` and `TryStation` look a station up, and a station from C# is a machine declared with `JobRegistry.DefineMachine`. A setup (`SetupScene`) loads the job files whether or not it crafts.
- **`IMegablockPlacement.SiteRefusal`** (ExpandedLib): a megablock names a placement failure code for a site it cannot stand on. It is asked of the variant placed, ahead of the replaceable, land claim, room and creature checks by a filled megastructure, a network node and a block `ExOrientable` places; any other block under `ExMegablock` asks it once the principal cell's own checks have passed, and the preview does not ask it. `ExOrientable` now places a megablock behind the hand-assembly gate, lifted by its `PlacingLift`, and returns what `DoPlaceBlock` answers. A filled megastructure places the variant its `PlacedBlock` names and answers what `DoPlaceBlock` returns, so a subclass needs no `TryPlaceBlock` to turn itself.
- **`BlockNetworkNode.CellRefusal`** (ExpandedLib): a network node names a placement failure code for a cell no orientation of it may be placed in; `TryPlaceBlock` asks it first, so a subclass needs no override of its own for it.
- **`BlockSandStation.SiteRefusal`** (ExpandedLib.Industry): the pit check of a sand station is an `IMegablockPlacement` site refusal in place of a `CanPlaceBlock` override; a subclass overrides it to name its own code.
- **`BlockEntityMachineTool.ClipFrames`** (ExpandedLib.Industry): the frames of a clip of the machine's shape. The mounted piece's box now follows the whole pose of its seat's parent element, the elements above it included.
- **A layout's `moving` section**: parts posed by the machine's clips, a named value, a named angle or as an attachment, with selection and collision boxes that follow them (`LayoutMovingPart`, `LayoutMotionSource`). A part names the construction `stage` it first stands at, and its collision counts where a placement or a stage refuses for a player or creature in the way. A block lists its value names through `IMotionValues`. `ShapeMotion.Pose` also takes an element's path.
- **A machine tool can draw its piece through `Motion`**: `BlockEntityMachineTool.PieceByMotion`, `PieceAttachments` and `PieceKey`. A piece drawn so turns about the kind's spindle by `SpindleAngleRad`, or at the spindle's rate while cutting when that is null.
- **The `Motion` block entity behaviour** (`BEBehaviorMotion`, `MotionSetup`, `MotionAttachment`): draws a machine's moving parts and the meshes it carries at the pose its own state gives, runs a clip by itself, takes the machine's own textures (`MotionTextures`) and a glow a part (`MotionGlow`), and answers as the machine's `IMotionSource`. It adds the still body to the chunk mesh, and a changed stage swaps the parts once the chunk has the new body. `TurnBack` and `Throw` turn a clip caught part way back from where it stands, `Throw` given an element also for two clips timed differently, and `MoveTo` moves one clip from where it stands to a place in it. It saves nothing.
- **`ClipLaws.Mirrored`** (ExpandedLib.Testing): two clips that swing one way and back are checked to mirror each other.
- **`IMotionSource`** (ExpandedLib.Motion) takes the place of `IControlPose`: `Motion` and `PreviousMotion` are a `MotionState` where `ControlPose` and `PreviousControlPose` were a clip and frame.
- **`ShapeMotion`, `MotionState`, `MotionClip`, `MotionOffset`** (ExpandedLib.Motion): where a shape's clips and turns put an element, as a matrix relative to its rest place. It repeats the game's animator for clips blended by `Add` and needs none, so a server computes the place the client draws. The page is Motion.
- **The drive law judges a machine drawn by `Motion`** (ExpandedLib.Testing): without an animator, `DriveLaw` takes a machine's poses, port lips and driven elements from the parts of its `BEBehaviorMotion`, and a machine drawn by neither is a finding.
- **`StructureStanding`** (ExpandedLib): one answer to whether a block with an `ExRightClickConstructable` stands built, its stage index, whether a named stage is paid, and a `StructureState`.
- **`ExItems.SetHeat` and `ExItems.CarryHeat`** (ExpandedLib): give a stack a temperature, or the heat of another stack.
- **`BEBehaviorFuelBed`** (ExpandedLib.Industry): the firebox's fuel bed, one cell of a single fuel drawn in layers, moved from `iiex`, where the C# type was `BEBehaviorFirebox`; the class key is unchanged. A blocktype names it `iiex.BEBehaviorFirebox`, with the properties `layers`, `unitsPerLayer`, `capacity`, `minBurnC`, `bedElement` and `layerPrefix`; `SetDefaults` gives the values of a bed that states none.
- **`BEBehaviorSecondFuelBed`** (ExpandedLib.Industry): a second fuel bed beside a `BEBehaviorFuelBed` on one block entity, saved under its own keys, moved from `iiex`, where the C# type was `BEBehaviorFireplaceBed`; the class key is unchanged. A blocktype names it `iiex.BEBehaviorFireplaceBed`.
- **`fit` of the held stack** (ExpandedLib): the `fit` setup step's `stack` is optional; without it the step fits what the active slot holds and leaves the rest of that stack, and `HandAssemblyPlay.Fit` and `ScenarioPlayer.Fit` take a null `itemCode` for the same.
- **`HandFitPlan.Tool`** (ExpandedLib): a cell fit's plan may name the off-hand tool the fit needs in place of the def's `tool`; client, server, the `fit` setup step and the scenario player ask for it.
- **`IFinishedLook`** (ExpandedLib): a staged block whose finished look is not what its stages add names the elements its preview draws; a block without stages may implement it too.
- **`IHandAssemblyPart.LaidGhost`** (ExpandedLib): a block drawn by its cell or its neighbours answers the meshes its preview shows there, and `IHandFitTarget.FitGhost` takes the cell.
- **`ClickPipeline.LeavesToPlacement`** (ExpandedLib): the clicks a pipeline passes ahead of its rules and its construction, for a click a held item answers itself and for a held block the engine places against an unfinished machine.
- **`ClickPipeline.WorksFrom`** (ExpandedLib): a machine works from a named construction stage on; each later stage is optional and paid by a verb through `ClickPipeline.Construct`. `BlockSandStation` (ExpandedLib.Industry) is an `IClickPipelineHost`, so a built one leaves a click it has no use for to the held item.
- **`ControlRouter.Verb` and `Body`** (ExpandedLib): control and body handlers that take a `StructureClick` and answer a `ClickAnswer`, in one registration order; a click they take or refuse holds the control.
- **One order for a machine's clicks** (ExpandedLib): a block that implements `IClickPipelineHost` answers its right-clicks through a `ClickPipeline` - build projection, `Before` rules, construction, `ControlRouter`, `Rule` rules, block behaviors - whose handlers take a `StructureClick` and answer `ClickAnswer.Pass`, `Taken` or `Refused(code, args)`. A host that is an `IFillerInteractionTarget` leaves `OnFillerInteractStart` to its default, which runs the pipeline. On such a block a finished `ExRightClickConstructable` leaves the click to the held item. A filler hands a host the click with the cell clicked, in place of `OnFillerInteractStart`, and a `BlockFilledMegastructure` that is a host runs its pipeline for a click on its own cell, and swallows a Ctrl click with an art-pigment item held that the pipeline passed, as a filler cell does.
- **`SavedOffset`** (ExpandedLib): writes a position, or a list of them, into a block entity's tree as offsets from the entity, so a copy pasted by WorldEdit names the cells beside itself.
- **A pasted belt or gear mesh joins** (ExpandedLib): a network member that lists far cells walks the graph again when a schematic places it, so a WorldEdit copy drives once both ends stand. `WorldEditLaw` places its copy the same way.
- **`BEBehaviorMpBelt.Slack`** (ExpandedLib.Industry): a belt whose far cell, in a loaded chunk, holds no belt back to it, as a copy of one pulley has.
- **Setups** (ExpandedLib.Testing): the walk before a run reads a block from an `expect` of its code on, so steps after a block changed into another are checked against the new one.
- **`TestWorld.LoadAssets`** (ExpandedLib.Testing): a mod's `worldgen/` files load with its assets and read as patched; `LoadAsGame` leaves them out.
- **`WorldEditLaw`** (ExpandedLib.Testing, `Laws/`): builds each structure at two places, pastes a copy of the first as WorldEdit does and names every saved value that changed in the copy or depends on the place, and every blocktype that does not stand.
- **`SourceLaws.AbsolutePositions`** (ExpandedLib.Testing): a coordinate put into a tree by a `ToTreeAttributes`, a `DeclareState` or a method named `Save*` or `Write*` fails outside `SavedOffset`.
- **`MotionView`, `MotionLight`** (ExpandedLib.Motion): whether a moving thing shows in the pass being drawn, whether it is past the distance at which moving parts stand still, and the light of the cell it is in, for renderers that draw parts of their own.
- **`.exmod motionpause [0|16|32|48|64|96|128]`** (ExpandedLib): the player's choice of how many blocks away the moving parts of machines stand still; 0, which is never, at first, so belts keep turning at any distance; where a machine is paused, its belt, a slipping belt's smoke and the belly helve's sparks stop too.
- **`BEBehaviorMultiblockLayout`** (ExpandedLib): the layout check of a multiblock structure as a block entity behaviour, registered `ExMultiblockLayout`; `BlockEntityMultiblockStructure` adds it itself and keeps every member. Its `_structure` and `_highlightedStructure` are now protected properties: source builds as before, a mod built against the fields must be rebuilt.
- **A layout without the base class** (ExpandedLib): `ExMultiblockLayout` declared on any other block entity turns to the block's `side` or `orientation`, checks itself every 3 s, reports with the block's `multiblock-{code}-incomplete` and `-complete` lang keys and publishes `IProductionReadiness`; the build-outline gesture, the no-snow cells and fast-forward coupling find it.
- **`MultiblockLayoutLaw`** (ExpandedLib.Testing): the block law `multiblock layout` names a block with a `multiblockStructure` attribute whose block entity does not carry the check.
- **`KeyedNetwork<TStore>`, `KeyedTable<T>`, `IKeyedStore<TStore>`** (ExpandedLib): a base for a network whose state is per `NodeKey`. A merge, a split by keys and a rebuild from the root move the store and every registered table; `OnJoined` and `OnShared` take what has no key.
- **Moved save keys** (ExpandedLib): `SavedKeyMove` and `ISavedKeyMoves` declare a block-entity tree key that moved or was dropped, for the release check. `ReleasedCodes.Covered` carries the rows, `ReleasedCodes.Missing` passes a key a row covers and reports a stale row.
- **The `fuelbed` item attribute** (ExpandedLib.Industry): `{ "as": "coke", "kg": 0.4, "texture": "..." }`, every field optional, read once a world loads into `FuelBedRegistry` (`FuelBedData`, `FuelKind`). A bad `as`, a `kg` of 0 or less and a missing texture are load problems.
- **`StockFormSet.Read`** (ExpandedLib.Industry): reads one `config/stockforms` file's text before the catalogue has loaded, for a definition provider; registers nothing.
- **Stock forms of piles and roll set families** (ExpandedLib.Industry): a `config/stockforms` form takes `setSpread`, `pile`, `broadsideOn` and `item`, and `spreadExponent` may be 0 or absent. `StockForm` gains `SetSpread`, `IsPile`, `BroadsideOn`, `Item`, `IsBroadsideOn`, `EntryWidthOn`, `EntryLengthOn`, `ExponentOn` and a roll set family on `WidthAt`; `StockFormRegistry.LeavesAs` answers what a piece was admitted from. The file's schema is `build/schemas/stockforms.1.json`.
- **`MoltenHold`, `MoltenHoldKeys`, `ArrivalHeat`, `MoltenThermalChange`** (ExpandedLib.Industry): the metal, slag, heat and set state of one molten holder, apart from any block. The owner passes the world, capacity and cooling rate with each call, names its own save keys or writes the values back through the setters, and picks one of two laws for the heat of arriving metal. It can also keep the metal's own stack, saved under a `MoltenHoldKeys.OfStack` name and mapped for schematics. `MoltenHold.StackOf` gives the stack a renderer draws a metal code with. `BEBehaviorMoltenCell` keeps its members and its save keys on top of it.
- **`IMoltenHeld`** (ExpandedLib.Industry): a block entity or behaviour lists the `MoltenHold`s it keeps metal in; `BEBehaviorMoltenCell` implements it.
- **`MoltenStream`, `IMoltenStreamSource`, `MoltenSpout`, `MoltenRenderer`, `MoltenStreamRenderer`** (ExpandedLib.Industry): the pour of a spout. A block declares `moltenSpout`; the entity feeds a `MoltenStream` each drain tick, and the client draws the falling column, the metal on the trough floor and the sparks.
- **`BlockEntityMpBench`, `BenchCut`, `BenchFeed`, `BenchDecision`, `BenchVerdict`** (ExpandedLib.Industry.Benches): a stroke bench driven off an "mpshaft" run, what one stroke of a die does to the piece, and what happens to a blank offered to a fastener bench.
- **Words and bills of a job** (ExpandedLib): a `config/jobmachines` file takes an optional `line` (`JobMachine.Line`, a new last parameter of its constructor), and `IJobWorkSchema.HandbookOnly` keeps a job off tooltips. A bill keeps a job's `needs.tool`, one way for each item a wildcard matches, and the machine's first block for a schema that `BillsMachine` (`strokes`); only hand-step jobs leave a `game:` part out. `BillWay.IsNamedBy` reads a saved choice that names a shear or fastener bench way by the block.
- **The `strokes` work schema** (`StrokesWork`, `StrokeJob`, `StrokeJobs` in ExpandedLib.Industry.Benches): the jobs of a stroke bench as `config/jobs` files. `JobRegistry.ToolOf` gives the jobs a held tool serves, and `IJobWorkSchema` has default members, among them `Clashes`, which the job loader reports, and `HandbookOnly`.
- **Job fields for machine tools** (ExpandedLib): a job's `show` takes `outputSeat` and `outputTurn`, `stroke` is the name of a clip and `tooling` a list of `{ "from", "tool" }` in frame order (`JobTooling`); a seat of `config/jobmachines` takes `parent`, `scale`, `centres` and `hides` (drawn out by iiex's lathe, shaper and drilling press, not by `BlockEntityMachineTool` itself), and `BlockEntityMachineTool.SeatNamed` answers it; `IJobWorkSchema.CheckMachine` checks a machine's `data`.
- **`FastForwardMode.Loaded`** (ExpandedLib): a production machine of this mode, set by the block's `"fastForward": "loaded"` or an override, is no member of a fast-forward group and counts only the seconds its real ticks cover, at the calendar's speed. It earns nothing while unloaded or for a jump of the calendar and saves no stamp.
- **Definition files from C# providers** (build): a mod built against an exlib checkout that sets `ExpandProviderDefinitions` has its providers' definitions written into `assets/<domain>/{blocktypes,itemtypes,recipes}`; the files of withheld releases stay out of its output and package, which hold every other file in the form the shipped release loads. Its definitions are no longer injected at runtime: the game reads the files (a release override, another mod's replacement or decorator still injects). `DefinitionGoldens.Collect` accepts a file that states what the code-first definition of its location builds.
- **`BlockBehaviorMegablock`** (`ExMegablock`, ExpandedLib): a block of any base that implements `IFillerHost` takes the room and entity checks, the filler cells and the preview of a megablock. It refuses a player or a creature in its footprint. `IMegablockPlacement` is for a block that turns itself on placing. Code that tests `is IMegablockFootprint` calls `MegablockFootprint.Of(block)` instead.
- **`hosts` on a seam's `outcrop`**: the host rocks that have the weathered strip; in any other the layer block stands, with no warning.
- **`RccFake.Plant`** (ExpandedLib.Testing): puts a construction with a chosen number of paid stages on a block entity; the planted behaviour adds no block info, takes no click and drops nothing. `RccFake.Complete` gives an entity with no initialised construction one of the stages its block declares. `RccFake.Stages` gives stages named as a block declares them.
- **`ShapeTextures.Missing`, `RecipeCodes.SmithingCodes`** (ExpandedLib.Testing): textures with no png, and smithing recipes with no code or a shared one.
- Every mod zip and the developer bundle carry `NOTICE.txt` beside `LICENSE.txt`.
- **The `structureTurn` block attribute** (ExpandedLib): degrees `IFillerHost.StructureAngle` adds to the angle of the `side` or `orientation` variant, default 0; the sum is folded below 360.
- **`DeadKeys.OfDeclared`** (ExpandedLib.Testing): the keys a block entity writes and never reads, and reads and never writes.
- **A layout control's `elements`** (ExpandedLib): a control of a layout file may list the paths of the shape's elements its box is measured from (`LayoutControl.Elements`); the load check refuses one the shape lacks.
- **Dry cores and taps in the sand station** (ExpandedLib.Industry): `BlockEntitySandStation` seats a held item carrying the attribute `sandcore` (`"dry"`, or `"green"`, which is refused) in a cored pattern's pieces, and takes its cups and feed surfaces from the filling's `Tap` and `Tap2` elements. A station needs no C# for either.
- **A mold pattern is an item** (ExpandedLib.Industry): a block is not a pattern (`CastingPatterns.IsPattern` is false for it), a sand station does not take it, and the load logs, for one that carries `mold`, `<code>: a pattern must be an item, not a block`.
- **A sand station glows** (ExpandedLib.Industry): `BlockSandStation` gives block light from the liquid metal in its cavity, in the steps of `HeatGlow.Light`; `BlockEntitySandStation.LitGlow` is the level last published and `GlowHold` holds a falling one. `PitCheck`, `FirstSand` and `FlaskHelp` are the pit, paid sand and help lines of a sunk station.
- **A sand station of many cells** (ExpandedLib.Industry): `BlockSandStation` takes `fillerOffsets` or a layout, passes clicks and help from every cell to its entity and spills its liquid metal when broken. With the block attribute `pit` it is placed only in its pit (`exlib-sandstation-badpit`), breaks when the pit opens, and, broken or blown up after a diagram click paid its `pit.sand`, drops that sand in place of itself. A derived block names its help lines' lang keys by `HelpFamily`.
- **`MoltenSpill`** (ExpandedLib.Industry): lands liquid metal and slag as puddles on a floor. A mod supplies the puddle by a block that is an `IMoltenPuddleBlock` with an `IMoltenPuddle` entity; with none loaded the metal is lost. The block attribute `spillFloor` names the `SpillFloor` a block makes in place of its material's.
- **`StructureFillers.EntityInTheWay`** (ExpandedLib): the footprint cell a player or animal stands in, for a block that claims filler cells to refuse with `entityintersecting`. `MegablockLaw` (ExpandedLib.Testing) fails a megablock that is placed over one.
- **`BlastMain`, `BlastOperatingPoint`** (ExpandedLib.Industry): the ledger through which blowers and furnaces share an air main, and the blast law of a furnace's tuyeres.
- **`BlastMain.Blow` and `BlastMain.GaugeKPa`**: a blower pushes its air into a main and records the offer in one call, and reads the gauge it blows against in another. The TwinTubBlower sample blows through `Blow`, so a furnace reads its air.
- **`AirPort`, `AirTaken`** (ExpandedLib.Industry.Heat): a machine's draw on the air mains under its intake cells, read and taken in one call (`Take`) or two (`Read`, `Draw`).
- **`BlockNetwork.OnTick(in NetworkStep)` and `NetworkRoles`** (ExpandedLib): a network's step carries the game hours since its previous one, and `NetworkRoles` finds a role on a node's block entity or a behaviour on it. A network that overrides only the three-argument `OnTick` runs as before.
- **`NetworkFamily`, `NetworkState` and `BlockNetworkModSystem.Register`** (ExpandedLib): a network type registers as a record of its factory, state, chunk rule and step interval, and the interval is read from the record. exlib's five types register this way; `RegisterNetworkType` and `ReplaceNetworkType` work as before.
- **`TapPort`** (ExpandedLib.Industry.Heat): one tap-hole of a furnace: the plug, the pour into the `ILiquidMetalSink` under its spout or onto the floor, the stream that shows it, and the save under the host's key prefix.
- **`ChargeColumn`** (ExpandedLib.Industry.Heat): the charge in one shaft column, with `ChargeSegment`, `ChargeBandRun` and `BurdenMix`, the parts of ore, flux and fuel a band holds.
- **`HearthPool`, `StackDraught`** (ExpandedLib.Industry.Heat): the layered liquid of a furnace hearth, with `PoolMaterial`, `PoolLayer`, `PoolSegment` and `PoolBandRun`, and Rankine's chimney rule, which takes its rates as a `StackDraughtRates`.
- **`Fire`, `IFurnaceHeat`, `HeatAsk`, `FuelBeds`** (ExpandedLib.Industry.Heat): one lit flag for a machine, and what it burns behind one interface. `FuelBeds` is a furnace's fuel beds as one source. `BEBehaviorFuelBed.Lit` follows its furnace's `Fire`; `SetLit` is not public.
- **`BlockEntityMultiblockMachine.StandsStill`** (ExpandedLib.Structures): a machine whose parts reach into an unloaded chunk answers true and stands as in an unloaded chunk; it catches up as after a load.
- **`HeatBody`, `BankCurve`** (ExpandedLib.Industry.Heat): a hot body's temperature and ambient with the laws that move it, and a banked hearth's fall by the calendar. Each saves under the keys its host gives.
- **`ChargeShaft`** (ExpandedLib.Industry.Heat): the columns of one shaft over the cells its host gives: which column takes a load, the charging rounds, and the save under the host's keys.
- **`SoakBed`** (ExpandedLib.Industry.Heat): the heats of pieces soaking in a chamber, one per place, moved both ways or only up, saved under the host's keys; `SoakBed.Toward` is the up-only law alone.
- **`BEBehaviorMpDrive`** (ExpandedLib.Industry): a machine's place on an "mpshaft" run. Its drive cell may be another cell than the machine's own, as a port on a footprint cell; then it joins no node and only reads the run there.
- **`BEBehaviorMpDrivePort`, `IMpDriveHost`** (ExpandedLib.Industry): a port on a footprint cell that couples its main only while the principal's `DriveOpen` is true.
- **`MpDriveJoin`** (ExpandedLib.Industry): the call by which an `IMpDriveHost` rebuilds its run from the port's cell when `DriveOpen` changes.
- **Casting station `name`, `block` and `surface`** (ExpandedLib.Industry): `CastingStationKind` and a casting machine of `config/jobmachines` say what the station is called, which blocks stand as it and which surfaces file draws the metal of its fillings. All three are required.
- **A pattern's `metals`** (ExpandedLib.Industry): a casting job's `work.metals` is an optional list of metal item codes. A cast of another metal shakes out as that metal's own bits, the pour warns the players near and the filled station's info says so. Without the list any metal casts.
- **`FillingShape`, `FillingShapes`** (ExpandedLib.Industry) and **`TestFillings`** (ExpandedLib.Testing): the metal of a filling, read from the group `Metal` of its shape; `TestFillings.Declare` stands boxes a test types as such a shape.
- **Fillings are checked at load** (ExpandedLib.Industry): a filling without its `-right` twin on a block with `feedSides`, a texture code the station's block has not and metal outside the block's cells are each logged as `invalid filling`.
- **A setup played by a client's hand** (ExpandedLib.DevTools): with `EXMOD_HAND=client` in the server's environment a live run acts through the first joined player, in survival at the default reach, and asks the `IScenarioHand` registered in `ScenarioHands.Registered` for each `interact`, `use`, `place`, `break`, `select`, `assemble`, `fit`, `cap` and `takeoff`, and for a `window` step's open, put, take and close (`Open`, `Put`, `Take`, `Shut`). A `window` step's `press` takes `clicks`, the controls the hand works (`Press`, `HandClick`): an element's key, or `{"in": key, "row": index or stack code, "zone": name, "text": typed}`; the step fails unless the server receives exactly the press's `id` and `data`. A `craft` with no `at` lays the bill in the inventory window's crafting grid and takes the product (`Lay`, `Make`). A `pickup` stands the player on the item so the game collects it, and the player keeps the step's off hand while the stack is too hot to hold, until a later step draws a stack for the off hand or nothing hot is held. A `use` passes when the held item or the clicked block answered the click. An act the hand refuses, a `cap` on an end that lies against a solid block, and a `press` that names no `clicks`, is done by the server and printed as `not by hand`, with the count before the `done` line. A hand implements `IScenarioHand.Look`, reads what the client offers through `ScenarioHands.Offered`, takes the points a named `hit` may be met at from `ScenarioHands.HitPoints` and ends a press with `HandAct.Offered` and `HandAct.Line`. An `expect` the hand names in `IScenarioHand.Unseen` is not read in its run and is listed as `not by hand`. An act during which the client leaves the game fails at once and says so. Without the variable the server's own player acts as before. An item the client's player collected before a `pickup` step asked for it answers the step when a slot gained the dropped count.
- **Tongs for a live run's hot stack** (ExpandedLib.DevTools): where a client's hand plays an `interact` whose stack is too hot to hold and the step names no `offHand`, the player is given tongs in the off hand.
- **One step of a setup replayed** (ExpandedLib.DevTools): `/exmod scenario run <name>@<step>` runs the setup up to that top-level step and the `expect`s right after it, with no settle wait, pack ledger or recording. The server does every step before the last `place` at or before it, ending a `wait` of fixed seconds once the `expect`s after it come to hold.
- **`/exmod probe counts`** (ExpandedLib.DevTools): loads every saved chunk column and writes the world's blocks, block entities and stacks by code and each machine's stage, wholeness and fire, with the codes no loaded mod knows, to `<dataPath>/probe/worldcounts.json`.
- **Setup `live` key** (ExpandedLib.Setups): a setup or scenario file may say why it needs a live server (`player break`, `reload`, `engine order` or `playthrough`); `exmod test live` runs the files that do.
- **Handbook page files** (ExpandedLib, ExpandedLib.Testing): a text page's content is read from `assets/<domain>/handbook/<language>/<page>.vtml`, `<page>` the file name of its `config/handbook` descriptor, in the player's language or else English. A page code two domains give is logged as an error and the first is kept; a block's Guide line is titled by the page of its own domain. `HandbookFiles` lists a repository's page files and reports a page missing in a language, a file with no descriptor and a link to a missing page.
- **`ExBlockDef.HandLaid` and `HandAssemblySpec.Laid`** (ExpandedLib): a laid part is set by hand assembly with the tool alone, spending the part and one use of the tool and no fastener. It is never taken off, a wrench neither turns it nor wears on it, and a change of a neighbour neither turns it nor breaks it unsupported; `HandAssemblySpec.Of` now reads a spec that names no fastener (empty `Fastener`, `PerJoint` 0). A node beside a non-member block its `IsValidNonNetworkConnection` names counts that arm as joined. The trowel has a noun in `handassembly-tool-trowel`, and the Russian and Ukrainian tool lines no longer agree in gender with it.
- **`ExParticles.Quads`** (ExpandedLib.Industry): spawns a quad cloud with its opacity and size evolutions, glow flags, optional passing through terrain and its own velocity; nothing while a recording replays.
- **`ExStorage.GroundProps`, `ExStorage.PileModel`, `ExStorage.Exempt`, `ExStorage.ScrollRack` and `ExRolledSheet`** (ExpandedLib), **`StorageLaw`** (ExpandedLib.Testing, `Laws/`): the storage rule writes an item's whole GroundStorable properties and its pile model, marks an item never stored with its reason (`ExStorage.ExemptKey`), and makes a sheet item rackable on the vanilla scroll rack, drawn rolled there; the law fails an item variant neither ground storable nor exempt with a reason.
- **`IBlockToItemMigration`** (ExpandedLib): held stacks of a removed block become a number of items, while its placed instances follow an `IBlockCodeMigration`.
- **`CodeRelocation.RemapItems`** (ExpandedLib): the item counterpart of `Remap`, pairing every live `{newDomain}:{newBase}[-variants]` item with its historical code, for an `IItemCodeMigration`. The chunk sweep that carries a remapped block's inventory over also offers the remaps to a block-entity behavior that stores item codes outside an inventory: an assembled part's cap and a construction's stored code are swapped for the live ones.
- **`ExStorage.Store`, `StorageVariant`, `StorageMeasure`** (ExpandedLib), **`StorageEmitter`, `ShapeExtents.Measure`** (ExpandedLib.Testing): `Store` writes what each variant of an item stores into its definition, plain keys when every variant gets the same and `behaviorsByType` or `exlibStorageExemptByType` wildcards otherwise; `StorageEmitter` writes a mod's table of every variant's posed extents, fill and texture from its shapes, and fails when the table and the shapes disagree.
- **`ControlPress`** (ExpandedLib): a handler that flips a state calls `ControlPress.Take(player, principalPos)` on client and server; the press then answers every later step of the held click true with no effect, so the game never restarts the click, until release, a change of hotbar slot or the aim leaving the machine. `BlockStructureFiller`, `BlockFilledMegastructure` and `BlockNetworkNode` hold it; a principal that answers its own cell's step, stop or cancel asks `Holds` and calls `End`. `TestPlayer.HoldButton` holds the button for a number of seconds.
- **Bloomery and Puddling departments** (ExpandedLib): `BillDepartment.Bloomery` and `BillDepartment.Puddling` sort between Smithy and Foundry, each with a heading of its own, and their lines offer no other maker. `Bill.Forgings(world, code)` lists the smithing recipes that make a code, those of `game:` codes too, which a bill takes from Stores and `Bill.Routes` does not answer for.
- **Molten step face** (ExpandedLib, ExpandedLib.Industry): `MoltenSurfaceRenderer` draws a vertical face of metal, in its own texture, glow and light, down to a joined molten surface that stands lower at the block's edge, as wide as the channel the two share; `SurfaceRenderer.DrawBeyond` is the hook it draws it from.
- **`MpRunReading.LoadNm` and `MpRun.DragNm`** (ExpandedLib.Industry): the run's reading holds the torque every node of its group opposes the drive with, at the node's own speed; `DragNm` answers the torque a link at a cell puts on the line that drives it, past its ratio.
- **Grade ladder anchor** (ExpandedLib.Industry): a `config/gradeladders` file may name an `anchor` metal and give a grade `toward`, 0 to 1. `CollectibleBehaviorGrade` then moves a member's durability, attack power and per-material mining speed that share of the way to its twin's (the code with the ladder's metal replaced by the anchor); a stat whose twin is lower, or a member with no twin, takes the grade's factors. `GradeLadder.Anchor` and `GradeStep.Toward` carry them.
- **Bill** (ExpandedLib, ExpandedLib.Industry): `Bill.Expand` turns a product into its whole bill by department from the readers registered with `BillSources`. Every product's handbook page lists its whole bill. A work line may carry `BillNote`s from its edge's `Describe` and read them in place of its count; `BillSources.RegisterStation` names the block a station key prints as; a melt registered for a code answers before a machine's declaration of it and is told the units of each parent's pour beside their sum (`IBillMelt.Melt`); an edge that undoes another never makes the code its own product is made from, and a stage-built block keeps its stages ahead of its frame recipe.
- **Bill of several products** (ExpandedLib): `Bill.Expand(world, heads)` takes `BillHead`s and sums each code's need over all of them before rounding; a head's `Route` picks among `Bill.Routes(world, code)` for that code everywhere in the bill. `BillText.Lines` gives the handbook's own text for each line, with the items it shows; the Bill section is built from it. The client reads every edge once on a worker thread when the level is finalized. A way that needs no melt, neither for what it takes nor for its tools and station, is the default before one that does. A pattern is named by the words its matches share, reads "any kind" only for numbered grades, and shows no block a player cannot hold.
- **Layout gate**: `WindowLayout` no longer reports horizontal tabs as outside the dialog.
- **Recorder `lightBy`** (ExpandedLib.DevTools): a client recording's `load` entry carries `lightBy`, the second's light changes counted by the hooked method, the first two callers outside the engine's common layer and Harmony, and the block code.
- **`SetupStarts` and `SetupRunOptions.DrawnControls`** (ExpandedLib.Testing): finds the setup files a change has made stale over one loaded world, without playing them: codes, recipes, controls and their cells, stages, members, methods, lang keys, packet ids and pack shorts.
- **`SetupRunOptions.Status` and `StatusLaw.Read`** (ExpandedLib.Testing): a setup case judges the status law over every block entity after each step and each second of its run, so a state the setup reaches that prints past the line limit fails the case.
- **`AimedPlacement`** (ExpandedLib): `AimedPlacement.Preview(held, capi, aims)` draws the ghost of the one block a held item or block would add at the aim, in the look of the hand assembly ghost and red where its `Refusal` is set. The collectible answers the variant and the cell.
- **Named legend cells** (ExpandedLib): the missing-blocks report names a pattern legend code by the lang key `{domain}:structure-legend-{code}` when the key exists, before it falls back to the first block the pattern matches; an exact code is still named by its block.
- **Staged cell boxes** (ExpandedLib): a `fillerOffsets` row and a `principalCell` attribute read `stage` and `until` on a box object in `collisionBoxes`, `selectionBoxes`, `particleCollisionBoxes` or `controls`, the construction stage the box stands from and the one it is gone at; `StageSpan`, `CellBoxes.At(stage)` and `From(stage)`, `CellBoxes.CollisionStages`, `SelectionStages` and `ParticleStages`, `ControlBox.Span`, `FillerCellSpec.CollisionStages` and `SelectionStages`, `ControlBoxes.Compose(turned, state, builtStage)` and `ControlBoxes.BuiltStage` carry them. A block with no `stage` keys answers as before.
- **Construction refused over an entity** (ExpandedLib): a construction stage whose new collision boxes would hold an interactable entity is refused, with vanilla's "entity in the way" message to a client player; dropped items do not refuse it.
- **`NameLaw`** (ExpandedLib.Testing, `Laws/`), run by `BlockLaws.Run` as `name`: a placed cell's title starts with the name of its own block, and a structure filler's title is its principal's, which `BlockStructureFiller.GetPlacedBlockName` now answers.
- **`ExItemDef.HandGrip` and `attributes.itemViews.grip`** (ExpandedLib, ExpandedLib.Testing): a tipped lump, bar, plate or bulk item is held by a declared point of its shape, in voxels, with the handle side up out of the fist as the knife's back is; a tipped item is boxed along its shape's axes, so its slot and ground views follow that box; the view gate G14 `hand.tip` fails a hand that closes more than half a voxel from the declared grip.
- **`IControlBoxSource`** (ExpandedLib): a principal's block entity or behaviour adds selection boxes to a control the block declares, such as a box over a part the entity holds; `ControlBoxes` clips them to each cell they cross and they never collide.
- **`MachineKind.PieceControl` and `MachineMount.Box`** (ExpandedLib.Industry): a machine's `data.pieceControl` names the control the mounted piece's box joins, so the piece is taken out by clicking it; the box is the hull of the piece's shape placed by its seat, or the job's `show.boxes`. `BlockEntityMachineTool.ControlBoxesOf` answers it.
- **`BlockEntityMachineTool.ProgressRate`** (ExpandedLib.Industry): the job's progress fraction gained per real second over the last cut tick, synced, so a client carries the progress between syncs.
- **`BlockEntityMachineTool.OnJobDone`** (ExpandedLib.Industry): a virtual hook called on the server once a job's output is in the work slot, after its byproducts, the tool's wear and the piece, step and diagram state are settled.
- **Optional last construction stage** (ExpandedLib): `ExConstructionStage.Optional` (JSON `optional`, `ConstructionStage.Optional()`) marks a last stage as a fitting; once the stages before it are built, the block info says nothing of it and the construction help offers nothing, and it is paid as any other stage. `IsComplete` stays false until it is. The build-outline gesture passes such a part by. An optional stage 0 or one before the last is refused when the block loads.
- **`ExChunkMesh`** (ExpandedLib): `OfItem` meshes an item for a chunk's terrain pool with its textures on the block atlas, and `Textures` is the texture source it tesselates with. The chunk tesselator draws a face only from the block atlas, so a bare `TesselateItem` mesh in `OnTesselation` made it requeue the chunk without end.
- **`ItemViewKind.Pile`** (ExpandedLib, ExpandedLib.Testing): a heap of small loose items such as rivets or bolts, chosen only by `attributes.itemViews.kind: "pile"` or `.Views(ItemViewKind.Pile)`, never by the drawn box. `ItemViews.Pile` lays it out in the game's nails-and-strips hold, top-down in the slot at the plate's span and resting on the ground at the plate's scale, and the view gates judge it in its own G3 band (0.2245 to 0.4248) and in the plate's bands on every other gate.
- **Hand assembly candidates** (ExpandedLib): `ExBlockDef.HandAssembly(tool, fastener, perJoint)` declares a block as hand-assembled, and `HandAssemblyCandidates.Of` lists the placements a held part offers at an aim (network node tokens and turns, `ExOrientable` facings, or the block itself) ordered by the straight on the anchor, joints made, open ends, arms and look, with `HandAssemblyTarget`, `AssemblyCandidate`, `IHandAssemblyPart` and the `HandAssembly` behaviour.
- **Hand assembly fix** (ExpandedLib): `HandAssemblyModSystem` carries a fix on the `exlib:assembly` channel; the server checks the part, range, claim, tool, loaded chunks, cell, candidate, network and fasteners, then takes the fasteners (hotbar, then backpack) and the part, places the candidate and records its joints on `BEBehaviorAssembled` (`Fixed`, `FastenerAt`, `SetFastener`, `Joint`). A survival placement of an opted-in block outside the handler is refused, naming its tool only where the off hand does not hold it and a placement is offered that no padlock or network refuses; in creative the first candidate is placed fixed.
- **Fixed pieces** (ExpandedLib, ExpandedLib.Industry): a hand-assembled piece keeps its token when a neighbour changes and the wrench no longer turns it; `AssemblyTakeOff` on the `exlib:assembly` channel returns the piece and the fasteners of its joints to a sneaking player holding the tool, breaking loses them, a piece set by a world set fixes the token it was set with, and a plain wrench click on a weeping pipe re-makes the joint through `BlockNetworkNode.WrenchFixed`.
- **Hand assembly client** (ExpandedLib): with a hand-assembled part in the main hand, the ghost of the shown placement is drawn translucent (red when the tool or fasteners are short) with the arm ends highlighted, right-click steps through the placements, sneak and right-click holds one stroke of the tool per joint to fix it, the tool in the main hand takes a fixed piece off the same way, and a line names the joins, open ends and cost.
- **`ScrollingMeshRenderer`** (ExpandedLib): draws a block entity's mesh with its own repeating texture scrolled along `ScrollAxis.U` or `V` at `Speed` texture lengths a second, settable every frame without a jump: a running belt or chain.
- **Machining times** (ExpandedLib.Industry): a machine job takes `sqrt(E / P / 30) / 10` real seconds at the rated speed, within `MachineCut.JobMinSeconds` and `JobMaxSeconds` (1 and 12 s). `MachineCut.Energy` is the period energy that wear, sheds and the load torque read, `MachineCut.GameEnergy` is what a run is credited against and `MachineCut.JobSeconds` the time. `MachineCut.HandSeconds` gives the same scale over a man's power, within `HandMinSeconds` and `HandMaxSeconds` (2 and 24 s).
- **`BEBehaviorMpTakeoff`** (ExpandedLib.Industry): the one-way iron-to-vanilla link, a consumer on an "mpshaft" run and a generator node on a vanilla network, declared with `ratio`, `ratedNm` and `facings`. It holds the vanilla network at the iron speed over the ratio and 5 rad/s a unit, loads the iron run with the network's resistance sum times 7,000 N*m over the ratio, and gives no torque and takes no load while a vanilla producer runs the network faster. A behaviour that implements `IMpEnergyConsumer` is now read as the consumer of its block entity's node, as a producer behaviour already was.
- **`power` and `break` in the setup harness** (ExpandedLib.Testing): a `power` step with `network: "mpshaft"` stands an `MpTestSource` (stall torque in N*m, free speed in rad/s) on a cell of a shaft run, and a `break` step by the world removes a block through `TestWorld.BreakRunsBlockHooks`; a `network` reading calls `NodeTorqueNm()` and `CarriedNm()` of the shaft run at its cell.
- **`BlockSandStation` and `BlockEntitySandStation`** (ExpandedLib.Industry): a sand station declared in JSON alone, named by the block's `sandStation.station` attribute (and an optional `sandStation.cup`). A player rams it with the kind's moulding sand, presses a pattern, pours from a launder or a carried pour, and shakes the casting out; a multi-cell station derives the entity. The station kind gains a required `sand.item`.
- **`mods/bbm`**: the Bagge blower, an example mod that depends on iiex, holding the shape of a three-cylinder blowing machine and its castings with their patterns, placed and built in stages on a bed of any one brick; a shaft on its port turns it and it blows the blast main on its air cell. It has its own creative tab, a handbook page in en, ru and uk, an icon and a README, the way into its source.
- **`samples/SashWeights`**: a casting sample with its content in JSON alone, declaring a station kind, a plank box-flask block on the sand station and a four-piece sash-weight pattern, and a 2 x 2 pit flask with a dry core and a cored eight-piece pattern, with a test that presses, pours and shakes out.
- **`samples/WasherPunch`**: a machine-job sample, a hand fly press whose work comes from a `config/jobmachines` file and two `config/jobs` files, and a drilling machine on that host with a bit item, an iron plate job from JSON and a meteoric plate job from C#.
- **Machining** (ExpandedLib.Industry): the `machining` work schema (`MachiningWork`) and `CuttingMaterialRegistry`. Machines
  come from `config/jobmachines`, cuts from `config/jobs` or `JobRegistry.Contributors`, materials from
  `config/cuttingmaterials` or C#. A cut is keyed by its machine, step, piece and diagram; its time is the removed mass
  times the material's specific energy (Hartig's, for cast and wrought iron) over the step's cut power.
  `BlockEntityMachineTool` is the self-acting host on an mpshaft run, `MachineTool` gains a tool kind and
  `MachineToolWear.Apply` spends it, and `MachiningChecks` (ExpandedLib.Testing) checks the riding seats, the jobs a
  machine leaves out, the envelopes and the cuttings mass.
- **`/exmod molten <metal> <units> [temperature]`** (ExpandedLib.Industry): a creative or op player fills the vessel in hand
  (an `IMoltenFillable`) or else the `ILiquidMetalSink` looked at with molten metal, at the melting point plus 100 C (slag at 1500 C)
  unless a temperature is given, capped at what the target holds.
  The `/exmod` server root now requires only `chat`; `config`, `recipes`, `verify`, `heal` and `scenario` each require
  `controlserver` themselves, so a creative player who is not an op reaches `molten` and nothing else.

### Changed

- The `interaction` and `help` laws (ExpandedLib.Testing) hold a flame for 5 s with its box looked at, as a player does, so a fire that lights from a held torch is no longer reported as doing nothing. A flame line whose `GetMatchingStacks` matches nothing is not clicked, since the game does not show it.
- `StageWildcards` rule (d) says the ingredient lists no `allowedVariants`, and `CraftWalk` follows a structure's block to what its recipes wait on, or says that no recipe makes it, where it named the `core:` code (ExpandedLib, ExpandedLib.Testing).
- A placed machine whose first drawing is its block's own mesh stands as that mesh while its meshes are cut on a worker thread, and the meshes of construction stages that wear the block's own textures are cut there too; what a worker cuts is uploaded a few parts a frame.
- The `TwinTubBlower` and `BurdenMaker` samples are drawn through the motion layer, with no `ConstructedAnimator`, and name their construction stages.
- **A machine tool without `PieceByMotion` draws its piece in the chunk mesh** (ExpandedLib.Industry), at rest at its seat, whatever its kind declares; a piece that turns or rides an element needs the `Motion` behaviour.
- **Turning parts are drawn on the motion layer** (ExpandedLib.Industry): the parts of a `BEBehaviorTurningParts` out of view are not drawn, and past the player's `motionpause` distance they stand still, as other moving parts do. They still cast no shadow.
- **A plain right click no longer places a machine that can be turned** (ExpandedLib): sneak and right click places it. A block with a use of its own, such as a chest, is not used by that click.
- `SurfaceRenderer` uploads its meshes at the first frame that draws them, not as it is made.
- **Megablock placement** (ExpandedLib): a turned megablock network node is placed by the player's look whatever face is aimed at, and with sneak and sprint held a turned megablock aimed at an unfinished multiblock is not placed, so the click shows the outline.
- **`TreeKeys.OfDeclared`** (ExpandedLib.Testing): also probes a block entity on a block that declares no behaviour, so the keys of the behaviours its constructor adds are listed.
- **`TestWorld.LoadAsGame`** (ExpandedLib.Testing): runs `OnLoaded` of every block and item outside the `game` domain before the systems' `AssetsFinalize`, so a network block it loaded joins its run when a test places it.
- **`ClipActions` draws through the motion layer** (ExpandedLib): a block that declares the behaviour is drawn with no animator, and moves as before from the same json. Code that read `animUtil.animator` on such a block finds none, unless a `ConstructedAnimator` built it.
- **`BEBehaviorClipActions.Compose` and `Refresh`** (ExpandedLib): a block entity says which elements a block it does not `Claim` draws, and has them asked again.
- **Machine tools cut from job files** (ExpandedLib.Industry): `BlockEntityMachineTool` reads its machine from `config/jobmachines` (`work` `machining`, the file's `blocks` naming the block) and its cuts from `config/jobs` or `JobRegistry.Contributors`, and `MachiningChecks` reads the same. A mod moves each machine kind to a job machine file and each job to a job file, one for each machine that does it; any file left in `config/machinekinds` or `config/machiningjobs`, in any domain, is reported at load and not read. A job's `hand` route is not read, and `MachiningChecks` has no `HandParity` or `MachinesFirst`: a part made by hand too has a job of a bench machine with the same output. A part cut piece of an older save keeps its progress. A file's job whose cut cannot be worked out is reported at load with its file.
- **A large machine is lit where it stands** (ExpandedLib): each cell of a footprint draws its own part of the body in the chunk mesh, so a long or tall machine takes the light of every cell and not of one. A part an animator draws is as before. An `OnTesselation` that records what it last drew asks `BlockEntityStructureFiller.AsksForCell` first.
- **`SectionLaw`** (ExpandedLib.Testing): a machine three cells long or more that draws its body from one cell fails.
- **Machine tools cut from job files** (ExpandedLib.Industry): `BlockEntityMachineTool` reads its machine from `config/jobmachines` (`work` `machining`, the key its block's `machinekind` attribute names) and its cuts from `config/jobs` or `JobRegistry.Contributors`. A job in `config/machiningjobs` alone is not cut; a mod moves each to a job file. A file in `config/machinekinds` or `config/machiningjobs` is reported at load when its mod ships no `config/jobmachines` or `config/jobs` file beside it. A part cut piece of an older save keeps its progress. A file's job whose cut cannot be worked out is reported at load with its file.

- **Registries name a second registrant** (ExpandedLib, ExpandedLib.Industry): a second mod that changes what a key holds logs one warning, in singleplayer too, in `FlowBores`, `JobRegistry.DefineSchema`, `CraftSequenceRegistry` tool and place defaults, `BillSources`, `ExReleases`, `ExMoldGate`, `MetalRegistry.DefaultRecoveryFallback`, `StructureFillers.FillerCode`, `BEBehaviorFuelBed.SetDefaults`, `MoltenMetal.TemperatureFormatter` and, for a role value or a text source that is ignored, `MaterialRoleRegistry` and `ProcessText`. Which value stands is unchanged.
- A construction ingredient with `storeWildCard` and no `allowedVariants` refuses a code that goes on past the stored variant: `sand-*` refuses the layered `sand-granite-3`. End the pattern at the variant (`log-placed-*-ud`) or list the values. A creative payment with Ctrl stores the variant of the first loaded match. `StageWildcardsCheck` accepts both.
- `MoltenChisel.BuildRecovery` returns null for less than one bit, where it gave one. `MoltenSpill.Pour` is silent when nothing lands.
- **The version is 0.9.0, and the API is marked not stable yet**: until 1.0.0 a minor release can change or remove a public signature. iiex and the samples ask for exlib 0.9.0.
- **One wear rule for fitted tooling** (ExpandedLib.Industry): `MachineToolWear.Apply` reads what a worn-out tool leaves from its `wear` attribute, `{ "spent": code, "count": n }` (`MachineToolWear.AttributeKey`), and from `machinetool.spent` only where `wear` is absent. Sand stations wear their patterns by it, so `OnDamageItem` behaviors are not called for a pattern. A finished machining job's output keeps the grade of its piece.
- **The `RivetedPipes` sample's tier** is `rivetedpipes_riveted`, in its block codes (`pipe-rivetedpipes_riveted-*`) and shape paths, so it no longer replaces iiex's `riveted` burst rating. A tier of that name has the cast friction factor, as any tier exlib does not name.
- **Samples beside iiex**: `TwinTubBlower`'s classes are `BlockTwinTubBlower` and `BlockEntityTwinTubBlower`, and `SmokeStack`'s grade ladder is `smokestack-copper` over copper ingots and rods, so neither claims a bare entity key, ladder code or item that iiex does.
- **A pour by hand** (ExpandedLib.Industry): on an open mould, a carried pour into a sand station may start on any pressed piece as well as in the cup; closed work takes the cup only. A launder face that no canal has fed draws no metal in its tap and runners.
- **Fit and cap ghosts** (ExpandedLib): the ghost of a part about to be fitted keeps its texture, washed pale, and red where the fit is refused. `IHandFitTarget.FitGhost` is a new default member answering the meshes of the fitted part alone; null, the default, draws the whole block of `FitResult`. A held machine's preview is unchanged.
- **`ExBlockState.Pos` and a `[Persist]` `BlockPos`** (ExpandedLib): saved as an offset from the block entity under `<key>Off`, in place of `<key>X`, `<key>Y` and `<key>Z`. A mod's older saves are read from the three ints and converted when the block entity is next saved.
- **Belts, gear meshes and turning parts save offsets** (ExpandedLib.Industry): the far cell and port cells of `BEBehaviorMpBelt`, the port cells of `BEBehaviorMpMesh` and the run anchor of `BEBehaviorTurningParts` are saved as offsets from the block entity (`mpBeltFarOff`, `mpBeltFromOff`, `mpBeltToOff`, `mpMesh<n>/fromOff` and `toOff`, `turnRun/s<slot>/off`), so a pasted copy no longer names the original's cells. Older saves are read from their `X`, `Y` and `Z` ints and converted when the block entity is next saved.
- **A structure filler saves its principal as an offset alone** (ExpandedLib): `BlockEntityStructureFiller` writes `ox`, `oy` and `oz` and no longer `cx`, `cy` and `cz`, so a filler pasted by WorldEdit names nothing of the original. An older save's absolute position is still read, and is written on only while it names no principal.
- **Fast-forward members save offsets** (ExpandedLib): the coupling positions and group peers of a `BEBehaviorFastForward` or production machine are saved as offsets from the block entity (`ff_portsOff`, `ff_peersOff`), so a pasted machine is no longer stepped with its original. A mod's older saves are read from `ff_ports` and `ff_peers` and converted when the block entity is next saved.
- **A window render with no system font folder fails** (ExpandedLib.Testing): on Linux, when no Arial or Liberation Sans folder exists, `WindowRig` throws naming the folders looked in and what to install, in place of measuring with another font.
- `WikiParity.Check` (ExpandedLib.Testing) takes an `abstract` or `virtual` declaration as true when any overload of that name matches it.
- **A machine tool's drawn connectors** (ExpandedLib.Industry): a `BlockEntityMachineTool` on a block that is itself an `INetworkMember` takes its drawn connectors from the block.
- **The live scenario and probe commands need `EXMOD_LIVE=1`** (ExpandedLib.DevTools): without it in the server's environment the dev tools mod registers neither `/exmod scenario` nor `/exmod probe`. The `exmod` launcher sets it; the recorder does not need it.
- **The play recorder is in the dev tools mod** (ExpandedLib.DevTools, `exlibdev`): `/exmod record`, `.exmod record`, the recorder's channel and the recording provider interfaces left exlib, and `AllowPlayRecorder` moves from the `exlib` section of `ex_values.json` to `exlibdev`.
- **Breaking: `RepoPaths` reads one repository** (ExpandedLib.Testing): `RepoPaths.Wiki` is `Wiki(modId)`, `<root>/wiki/pages/<modId>`; `Handbook(modId)` is `<assets of the mod>/handbook/en`; `DocsRoot`, `Docs(modId)`, the `exmod.json` `docs` entry and `EXDOCS_ROOT` are gone.
- **Breaking: the design page sizes gate is gone** (ExpandedLib.Testing): `ViewCatalogue` and gate G12 are removed, and `ViewGates.Rules` and `ViewGates.Findings` take no catalogue.
- **`SelectorCoverage.GoldenBlocktypes` reads the domain's own goldens** (ExpandedLib.Testing): `goldens/<domain>/blocktypes` under the tests folder of the mod or sample that ships the domain, else under the manifest's test projects, never a deeper folder of the same spelling.
- **A pattern holds no boxes** (ExpandedLib.Industry): a job's `work` and its `right` take no `cavity` or `feeds`, and the metal stands in the filling's shape under a top-level group `Metal`.

  | Before, in the pattern | Now, in the filling's shape |
  |---|---|
  | `"cavity": [{ "x1": 3, "y1": 2, "z1": 5, "x2": 4, "y2": 3, "z2": 11 }]` | `{ "name": "Piece1", "from": [3, 2, 5], "to": [4, 3, 11] }` |
  | `"cavity": [[ box, box ]]` | `Piece1` and `Piece1_b` |
  | `{ "kind": "tap", "boxes": [[7, 12, 12, 9, 14, 14]] }` | `{ "name": "Tap", "from": [7, 12, 12], "to": [9, 14, 14] }` |
  | `{ "kind": "gate", "into": 2, "boxes": [...] }` | `Gate1Into2` |
  | `"right": { "cavity": [...], "feeds": [...] }` | the `Metal` of the `-right` shape |

- **Breaking:** the pipe network, molten network, mechanical-energy network and iron grade tunables are no longer on `ExlibConfig` and `ExlibValues`: they are on `IndustryConfig` and `IndustryValues` (ExpandedLib.Industry), in the `exlib.industry` section of `ex_values.json`, edited with `/exmod config exlib.industry`. A value in the `exlib` section moves there at load. `ExlibValues.LitresPerPipe`, `GasLeakRate`, `LiquidLeakRate` and `EvaporationLitresPerDay` stay, obsolete, and answer from the new section.
- **Untouched config values follow updates** (ExpandedLib): each config section records under `$defaults` the default every value was written beside, and on the server a value still equal to it takes the running build's default; a changed value stays. `ExConfigRegisterAttribute.MovedKeysFrom` and `ResetUnrecorded`, on `ExConfigRegister<T>` too, move values from another section and reset a section that carries no record.
- **Breaking:** `MachineTool`, `MachineToolSpec` and `MachineToolWear` are in `ExpandedLib.Industry` under the namespace `ExpandedLib.Industry.Machining`. Item attributes are unchanged.
- **Faster start** (ExpandedLib): filling the item views of dependent mods, which a server and a client each do while loading a world, takes about a quarter of the time. The views are unchanged.
- **`TestWorld.LoadAsGame`** (ExpandedLib.Testing): reads each shape and texture from its file when it is first asked for, not every one during the load.
- **A setup's `complete` with a `to` below the last stage leaves a multiblock's layout alone** (ExpandedLib.Testing, ExpandedLib.DevTools): only the construction stages up to `to` are paid; no cell is raised and no completion is asked.
- **`HandbookSync` is gone** (ExpandedLib.Testing): handbook prose is authored in the page files, with no HTML source and no lang key to sync; `HandbookFiles` takes its place.
- **`FlowPipeClass.Riveted` and `BlockPipe.RivetedTier`** (ExpandedLib.Industry): the plated pipe class and tier are renamed riveted, tier value `riveted`; `Plated` and `PlatedTier` are gone, and the `PlatedPipes` sample is `RivetedPipes`. A friction factor of 0.025 is unchanged.
- **Definitions in asset files are checked too** (ExpandedLib, ExpandedLib.Testing): `AssetCheckSource.BlockDefinitions` yields a domain's enabled blocktype files beside its registered definitions, so `/exmod verify` judges a JSON block as it does a code-first one. `DefinitionGoldens.Collect` and `CollectOwned` read the blocktype, itemtype and recipe files of a mod whose assembly carries `ExDomain`, and throw when a file and a code-first definition hold one location; the golden checks still cover the code-first ones only. `SelectorCoverage.GoldenBlocktypes` lists the blocktype files as well.
- **Machine-sound volume** (ExpandedLib.Industry): `ExSounds.MachineVolume` and `.exmod sound` take any tenth from 0 to 3, so a player can make machines louder than recorded; 1 stays the default and saved values keep their meaning. A refused value answers with the range, a saved value outside it is clamped and one that is not a number plays at 1.
- **`AimedPlacement`** (ExpandedLib): can draw a given mesh in place of the block's own.
- Game 1.20 is no longer a supported series: `exmod.json` lists 1.22 and 1.21, `AllGameTfms` drops net7.0 and the legacy CI matrix drops its 1.20 row. The 1.20 guards in the code stay.
- **`PlacedDescriptionPatch`** (ExpandedLib): the placed-block info of every block of exlib and of any mod whose modinfo lists exlib no longer carries the block's description; the item tooltip alone carries it.
- **Sand station state lines** (ExpandedLib): the `sandstation-needssand` and `sandstation-needspattern` lines read "No sand rammed" and "Sand rammed, no impression" in en, ru and uk, as states rather than instructions.
- **`StatusLaw`** (ExpandedLib.Testing): reads a sand station's rammed-sand level and bars the word "ram" from a state line.
- **A standing footprint follows its block** (ExpandedLib): as a machine's chunk loads on the server, its filler cells take the port, behaviours, boxes and attach faces its block declares now, and a filler the block no longer reserves is cleared.

### Fixed

- **A filler left by a broken machine** (ExpandedLib): one whose machine was broken while its chunk column was not loaded is cleared as the column loads.
- **A live `use` of a held item selects its cell** (ExpandedLib.DevTools): the server's scenario player kept the block selection of an earlier click through the hold, so a torch could be asked about another cell and light nothing.
- **A live `break` with `take` counts what is left** (ExpandedLib.DevTools): a drop the inventory took whole was reported as one it had no room for.
- **`ExBlockDef.Drop` with a quantity** (ExpandedLib): writes it as the game reads it, so the block loads and drops that many.
- **A live `complete` pays a shaft key** (ExpandedLib.DevTools): a stage that opens a port against a fixed shaft end is laid its fastener, as the setup harness lays it. The stage was not built.
- **A live `interact` places a held block the clicked block declines** (ExpandedLib.DevTools): without sneak the client places it after the block, and the setup harness did; `exmod scenario` left it in the hand.
- **`BlastMain.Blow`** (ExpandedLib.Industry): air blown into a footprint cell with nothing joined to it is seen and heard leaving its open face, as at an open pipe end.
- **A machine's shape file is parsed once** (ExpandedLib): the poses, each set of meshes and the warm of the construction stages of a `BEBehaviorMotion` parsed it each for itself, which lengthened the pause as the first machine of a kind appeared.
- **A rebuild of a machine with its own textures reuses the built mesh** (ExpandedLib): `ConstructedAnimator` tesselated at every rebuild an entity that gave it a texture source, also where the source answered none. A lathe or shaper with no cutter now pauses the game for it only the first time each set of parts is drawn, and the construction stages of a shaper with no cutter are tesselated ahead of their clicks.
- **A stopping server saves what its networks hold** (ExpandedLib). The game disposes the mods before it saves
  the chunks, and `BlockNetworkModSystem.Dispose` had cleared the graph by then: a flywheel saved no run through
  `MpRun.SaveRun` and a pipe flow cell no node. `Dispose` now leaves the graph.
- **A machine's port joins its network again when its chunk loads back** (ExpandedLib): a port on a footprint cell stayed on a network of its own when the graph was walked during the load, before the cell had made its membership.
- **`ClientTwin.Frames`** (ExpandedLib.Testing): a client with no player view no longer throws while a `BEBehaviorMotion` is drawn.
- **`TestWorld.Channels`** (ExpandedLib.Testing): making a channel no longer replaces the player the world has under the uid `test`.
- **The generated Ingredient for and Created by lists** (ExpandedLib): routes that print the same head and details are one row, as a structure built of several bricks or made in two hands was one row each; the row shows the icons of all of them, and the `Made from` and `Used for` lines name such a route once.
- **`ShapeExtents`** (ExpandedLib.Testing) no longer measures an element with no size, so the empty group at the origin of a shape drawn away from it does not count toward its extents.
- **Faces turned up show in held previews** (ExpandedLib): seen from close by, the see-through body of a held machine or part lost the top faces between the feet and the eyes, and the ground showed there.
- Sneak and sprint clicks follow the game's own "Mouse click modifiers", so they can be set apart from ducking and running.
- **The draw and facing laws see a machine's moving parts** (ExpandedLib.Testing): what a `BEBehaviorMotion` draws through its renderer is judged with the still body; what the machine carries is not.
- **Two worlds loading at once** (ExpandedLib.Testing): `LoadAssets` starts the game's mod systems for one world at a time, so none is passed over because another load was filling its tables.
- **`ClientTwin`** (ExpandedLib.Testing): a delayed callback a twin registers comes due with the world's `AdvanceBlockEntityTime`. It never ran.
- **A pasted or moved pipe keeps its gas** (ExpandedLib): a block entity of a network node that reads its tree on the server after joining, as under WorldEdit, restores the saved run state into a run that holds nothing. A cell whose tree changes whether it severs its run, as a pasted open valve's does, joins again first; one that severs it restores nothing.
- **A restored pipe pool fits its run** (ExpandedLib.Industry): a run that stands smaller than the one that saved its pool, as a partial WorldEdit copy does, keeps only its share by volume, from its first network tick.
- **`StructureBreaks`** (ExpandedLib.Testing): a structure whose `drops` name another block of the run breaks with that block defined, instead of failing on the unresolved drop.
- **A block or machine drawn incomplete** (ExpandedLib): one that changed while the ground around it was still arriving stayed incomplete until its chunk was redrawn. Mended for every block, of the game and of every mod.
- The Drives and Driven by lists of a handbook page give partners of one name one line; the wheel had a line for each brick colour. The Russian and Ukrainian Makes lines read right for any noun.
- A schematic paste maps the stacks nested inside a stack that a declared block state, an assembled part's cap or a molten hold keeps, not only the stack itself.
- **A padlock holds against a click pipeline** (ExpandedLib): a block carrying `Lockable` refuses a stranger before its controls and rules; `BlockLock.Refuses` asks the same for a block that answers a click itself. `MoltenBar.BreakOut` leaves a locked cell of the stretch as it is.
- **Hand assembly asks the padlock and the reinforcement** (ExpandedLib): a player a padlock locks out of a piece can no longer take it off, cap or uncap it, key it, fit onto it, re-make its weeping joint or join a new part to it, and another player's reinforcement holds against taking a piece, cap or fitted part off. The owner's take-off removes the reinforcement and returns the padlock. `IHandFitCellTarget.FurtherCells` names the other cells a fit reaches, and a padlock on one refuses it.
- A vanilla crucible pours into a sink through any cell of its structure, and neither a crucible nor a held megablock that pours there (`IMegablockFootprint.PoursOn`) is swallowed by a filler cell.
- **Cold metal reads cold** (ExpandedLib.Industry): metal under 21 C in a sand station, canal, puddle or casting bed is named cold in place of a figure such as 0 C.
- **A sequenced bill asks the item** (ExpandedLib): a bench step takes a stack only when the stack's own `MatchesForCrafting` accepts the recipe, as the crafting grid does.
- **A setup's load fills every family catalogue** (ExpandedLib.Testing): casting stations, mould fits, stock forms, cutting materials, job and job machine files and fuel bed data load as the game loads them, and a catalogue file at fault ends the load.
- **A sand station's refusals** (ExpandedLib): the too-hot line names the temperature the metal in it waits for, a pattern on unrammed sand is told to ram first, and a carried pour obeys `IntakeAllowed` as a canal does.
- **A machine tool keeps a piece's cut and heat** (ExpandedLib.Industry): breaking it drops a part-cut piece with its progress, and a job's output takes the heat of the piece it was cut from.
- **Held previews** (ExpandedLib): a held machine or part shows as itself, see-through, and red where it cannot stand.
- **A pipe joint is made against a neighbour that passes nothing** (ExpandedLib): a shut valve, a pressure valve, a sheared shaft and a canal set solid take the joint as any piece does, so hand assembly offers a part turned to them and charges its fasteners; pieces already laid are billed nothing.
- **The live scenario runner joins what it places and builds before it waits** (ExpandedLib.DevTools): a mechanical block a step places joins on every face it connects by, so an angled gear carries power, and `complete` walks the stages of a multiblock and of its unfinished parts before it waits for the structure.
- **`TestWorld`'s client world answers `SearchBlocks` and `SearchItems`** (ExpandedLib.Testing), as the server world does.
- **A mixed construction's refusal names a rock or a refractory tier in words** (ExpandedLib).
- **A stage is paid ingredient by ingredient** (ExpandedLib): fixed codes, then wildcards, then any-ofs, each stored choice in one variant, so a wildcard's leftover no longer makes an any-of read as mixed; a stage short of material is refused as missing it, not as mixed.
- **The machine's own cell reports a block its next construction stage takes** (ExpandedLib): hand assembly no longer takes that click as a step of the held part, so the construction refuses it for the missing tool.
- **A held part takes a plain click only where it joins** (ExpandedLib): with a hand-assembled part in hand, a plain click that makes no joint at the aim goes on as with any held block, so the aimed block answers it first; the shown placement still steps, and the part is not placed (survival shows the tool line). A construction stage passes a hand-assembled part it does not take, and a structure's filler cell hands it to the principal. No placement is shown on a door, a trapdoor, a container that opens or a block that `IFillerInteractionTarget.UsesPlainClick`.
- **`TestWorld.LoadRecipes` resolves crushed, ground and smelted stacks** (ExpandedLib.Testing), so a tooltip that reads one no longer throws.
- The twin-tub blower sample is refused while a player or animal stands in its footprint.
- **One load order on every machine** (ExpandedLib.Testing): `TestWorld` loads and records files in ordinal order of their paths, not in the order the file system lists them, so recipes, routes and other exports come out the same on two machines.
- **Jobs of withheld releases**: a job is left out as a grid recipe is when a code contributor adds it, when a step's tool or offhand is withheld, and on a server's client; a wildcard input keeps the `allowedVariants` the release ships. Contributed process and machining jobs follow the same rule.
- **A recipe with a `diagram` is no longer reported for a 5x5 grid** (ExpandedLib): the recipe check held another mod's workbench recipes to the hand's 3x3 and logged `grid 5x5 is larger than 3x3`; they craft as before.
- **A list in a config file replaces the coded one** (ExpandedLib): it was appended to the list the config class initialises, at every load.
- **A casting job whose filling holds another number of pieces than it casts is reported at load** (ExpandedLib.Industry): the job, for its pieces or those of `work.right`, is refused with both numbers.
- **Looking at an unfinished construction no longer searches every item and block for its tool** (ExpandedLib): the collectibles a stage's `tool` or `offHandTool` pattern matches are found once per world.
- **A molten surface steps down to a lower one in its own block** (ExpandedLib.Industry): `MoltenSurfaceRenderer` draws the face of metal down to a lower surface of another renderer of the same block as it does across the block's edge, wherever the lower one reaches or runs past the higher one's edge. `SetSolids` names the solid boxes of the block; a face inside one is not drawn.
- **A bill no longer lists a batch's surplus as "Left over".** The crafts' extra pieces leave every bill, and a byproduct a craft also yields reads "Also makes: ..." (`BillLineKind.Leftover` is now `BillLineKind.Byproduct`, lang `bill-byproduct`); `BillLine.Needed` holds what the bill needs of a work line's code.
- **Large objects can be hidden in the hand** (ExpandedLib): `.exmod hidelarge on` hides every item longer than a long item, and every multi-cell block, in first and third person and clears its held animations, so no two-handed pose is taken, as a masonry structure is held; the slot and ground views stay. Off by default; the views are filled again at once on the client when the setting changes.
- **The placing preview rings every port a megablock opens.** The shape preview drew rings only for the principal's own connectors; it now rings each footprint cell's passive port, hosted network memberships and hosted mechanical-power ports, on the cell that carries them and turned as placed, and a face toward another cell of the footprint gets none. The recorder's preview entry names each ring's cell. The `port ring` law (`PortRingLaw`, run by `BlockLaws.Run`) holds the rings to the ports the standing block opens.
- **Piles fill their block** (ExpandedLib): `ExStorage.Classify` sizes a pile so a full one reaches the top of its block (128 pigs, where 64 stood half a block high) and marks it solid on top (`StorageSpec.UpSolid`), so a full pile carries a block or the next pile; `ExStorage.PileCap` is gone.
- **A crossed belt turns a half twist between its pulleys** (ExpandedLib.Industry): each straight run of `BeltMesh.Build` with `crossed: true` is built in twelve segments that turn the strap about the run's own line, flat on the rim at each end and at 90 degrees where the two runs cross, so they pass each other face to face, bowed apart by a half voxel, instead of cutting through each other edge-on. The narrowed return run and the sideways slab shift are gone; the rim wraps, the open belt and V round the loop are unchanged.
- **A ring of shafts that cannot turn fits and jams** (ExpandedLib.Industry): a crossing joint takes its sign from the senses at its two ends (`IMpEnergySense.SenseAt`), so a ring through bevels that turns against itself is seen as one, where its drive used to reverse the line. The piece that closes a ring whose ratios or senses cannot agree is no longer refused; on the rebuild the joint the store refuses (`MpShaftStore.Refuses`) marks the ring, which stands at rest with its angle kept (`MpShaftStore.Jammed`, `StopJammed`) until a piece is taken out. A belt or clutch that would close such a ring jams with it instead of slipping. `MpRingTrace`, the "mpshaft" run's placement check and `game:placefailure-exlib-mpshaft-jam` are removed.
- **A clutch thrown in onto a standing machine brings it up at once** (ExpandedLib.Industry): a slipping catch solves the share of its catch that meets its two sides where standing torque holds the driven side, so the machine starts within a step and the line keeps its speed, where the driven side crept up over seconds and the line braked to a stop.
- **A run with no inertia stops at once when nothing drives it.** A group whose nodes hold no inertia and no load now comes to rest when its drive does not exceed its resistance, zero included, where it kept its speed before.
- **Taking a cell out of a belted or meshed run no longer throws.** The run's link list and solved-edge count are cleared when its store is replaced, and a slipping link whose port left the run is skipped, so reading the drag before the next tick is safe.
- **The shaft line stops turning while the game is paused.** The run-angle advancer, the mounted piece and the scrolling meshes take their frame time from `ClientFrame.Dt`, which is 0 while a client is paused, so shafts, belts, couplings and what turns with them hold their pose on the frame the menu opens and go on from it.
- **A megablock can no longer be placed over a player or a creature.** Every filler cell of the footprint refuses the placement, as the principal's own cell does, when an entity that can be interacted with stands in the collision boxes the filler would have, with vanilla's "A creature or player is in the way" message; a dropped item does not refuse it.
- **Hand assembly keeps the chosen placement when the aim slips.** A move of the aim to another cell or joint keeps the shown placement while it is still offered there, or, where only its sides differ, the one that stands the same way to the new joint as the shown one stood to the old; otherwise it starts at the first as before. An aim that passes over nothing, no cell and no joint, for a refresh or more keeps it too, and it comes back when the aim returns to a cell that still offers it.
- **A structure moved by a world edit no longer crashes the game.** A filler cell saves its principal as an offset beside the absolute position, so a moved or pasted structure keeps its links; a filler whose principal's position holds another filler answers for itself instead of following it, which ended in a stack overflow when a player looked at it.
- **A mesh fitted to a turning run joins it** (ExpandedLib.Industry): `MpMesh.CatchTorque` brings two runs at different speeds together at the mesh's rating instead of its ultimate, and every catch, a coupling's too, is held under the rating of the meshes on its path, so a wheel fitted between a turning line and a standing flywheel strips neither itself nor the wheel that drives it.
- **A held fast-forward group takes no cursor share** (ExpandedLib): a listener call credits `min(dt, 2 s)` only to a group that is not frozen, not lagging and not past a skipped interval, so a sleep or time add no longer leaves part of its calendar covered by neither a live tick nor the replay.
- **A filler port no longer seeds a mechanical network** (ExpandedLib.Industry): `BEBehaviorMPFillerPort` declares no discovery face and couples by `tryConnect` on its face, so axles laid after it take their direction from the source, as beside a vanilla consumer. `AxisSigns` reads a port's `PortFacing` for its face.
- **A pipe's flow change no longer redraws its chunk** (ExpandedLib.Industry): `BlockEntityPipe.OnNetworkUpdate` syncs with `MarkDirty()`; the client still redraws on a cap change.
- **`DrawnCell` fails on an undeclared texture key** (ExpandedLib.Testing): a draw asking a block or item that declares textures for a key it does not declare throws, as the game draws that face white.
- **A machine tool's tool and chips slots sync** to the client when they change, as its work slot does.
- **A machine tool piece no longer blanks its chunk** (ExpandedLib.Industry): the mounted piece's item mesh is built through `ExChunkMesh.OfItem`, on the block atlas.
- **The test draw layer requeues a chunk like the engine** (ExpandedLib.Testing): `DrawnCell` and the client twin throw `RetryTesselationException` for a pooled mesh with a face off the block atlas, and an item's own textures answer on a stand-in item atlas.
- **A setup's `interact` leaves its cell as the player's looked-at block** in the harness and the live runner, so a
  later `call` of a block entity method that reads `CurrentBlockSelection` sees where the player clicked.
- **A `[Persist]` member whose key is missing from a saved tree keeps its initializer** instead of loading as
  null or zero, so a block entity saved before a member was added still loads.
- **A network node loaded from a tree without `networkType` keeps its declared network type** instead of
  losing it to null and joining no graph.
- **A filler cell's MP port answers vanilla's axle neighbour-change query** for the axle's own position, as `BlockAxle` and `BlockMPBase.tryConnect` ask it, so a free-standing axle placed after a filler MP port (a `BEBehaviorMPFillerPort` included) no longer breaks on its next neighbour change.
- **`StageWildcardsCheck` decides an item wildcard** from the source's item types' variant groups, rules (b) and (c) as for a block, instead of reporting every covered item wildcard undecidable.

### Added

- **`EmptyTreeSweep`** (ExpandedLib.Testing): loads every registered block entity type from an empty tree and
  initialises it on the server and the client side, on a plain block or on a block of the mod's loaded assets
  (`BlocksOf`), and reports what the world logs.

### Removed

- **Breaking against a build of `dev`:** `ControlContext`, `ControlRouter.On` and `ControlRouter.OnBody`. Use `StructureClick`, `ControlRouter.Verb` and `ControlRouter.Body`, whose handlers answer a `ClickAnswer`.
- The builds for game series 1.20 and 1.21 (`-p:Legacy=true`) and the `ExpandedLib.Legacy` shims they compiled; a package no longer links `LegacyUsings.cs` into a consumer.
- `ExRightClickConstructable.AppendConstructionHelp`, the construction prompt for those series.
- `DefinitionGoldens.OlderSeries`, `SeriesRoot` and `AbsentSuffix` (ExpandedLib.Testing), and the goldens of an older series.
- **Breaking:** `ExlibLang.PipeInfoFlow` and `PipeInfoStatus`, the keys of two lines a pipe no longer shows.
- **Breaking for binaries built against 0.8.4:** the constructor of `ConstructedAnimator`, and `ExRecipeCosts.EnsureScaledLevel`, take more optional parameters; a binary has to be rebuilt. ppex 0.7.1 and smex 0.10.1 call none of them.
- **Breaking:** the members obsolete since 0.8.0: `ExBlockDef.Raw`/`RawByType` and `ExItemDef.Raw`/`RawByType` (use `RootKey`/`RootKeyByType`), `ExLiquids.Load(ICoreAPI)` (use `LiquidCatalogueLoader.Load`) and `ExBlockDef.MineTool`, which did nothing (use `Material` and `MiningTier`). ppex 0.7.1 and smex 0.10.1 call none of them.
- **Breaking:** `ProcessJob`, `ProcessJobSet`, `ProcessJobRegistry` and `ProcessJobLoader`. A job is a file under `config/jobs/` naming its machine, or a `Job` given to `JobRegistry` from `JobRegistry.Contributors`; a stroke bench picks its job with `StrokeJobs.For`. A file still under `config/processjobs/` is not read and logs an error that names the wiki page Extending-Processes. Clashing jobs added from C# are reported by id. `ExlibChecks.Runs` covers route stopping points alone; a job waits on the first of its machine's `blocks`.
- **Breaking:** `ProcessExtensions.AddJobs` and `ProcessExtensions.Jobs` (use `JobRegistry.Contributors`); the constructor of `ProcessExtensions` takes the route registry alone.
- **Breaking:** `ItemDie` and the `machinejob` item attribute. A die is an item a job names in `needs.tool`, and `JobRegistry.ToolOf` gives the jobs it serves; write the die as a plain itemtype, or with `ExItemDef`. An item type that still carries `machinejob` logs an error that names the wiki page Extending-Processes.

## [0.8.4] - 2026-10-05

### Fixed

- **`TestWorld` reads** (ExpandedLib.Testing): the accessor's typed `GetBlockEntity<T>` answers as the
  untyped read does; a test player's `WorldData.EntityControls` is its entity's controls, so the keys
  `Interact` holds read the same either way; a block entity behaviour factory takes effect beside a real
  class registry and wins over a class of the same name.
- **`TestWorld` removal** (ExpandedLib.Testing): a block entity whose cell is set to air or replaced
  stops ticking, as the game's `OnBlockRemoved` unregisters its listeners.
- Looking at an unfinished structure no longer stalls a frame. The hint's matching items are worked
  out once per world for each material, a paid stage works out none, and exlib runs its own
  construction on 1.22 as on 1.20 and 1.21, half-built structures keeping their stage.
- The container law names the same item on every machine.
- The multiblock template's tests attach the core before raising its structure, so a scaffolded
  multiblock's tests pass.
- A leaking pipe run loses gas and water per open end and per second of the tick, and gas in
  proportion to the run's pressure: one open end at 1 atm still loses `GasLeakRate`, two lose twice
  that, and a run at two atmospheres loses twice that. A gas run no producer fed this tick empties
  once it has leaked down to ambient, 1 atm absolute plus 0.005. A fractured run sizes each fragment
  from the original's capacity, so no fragment holds more than the run did, and a pipe placed beside a
  standing run reads its medium and capacity at once.

### Added

- **`TestWorld.StartModSystem<T>()`** (ExpandedLib.Testing): builds a mod system, runs its `Start` and
  registers it with the world's mod loader, so a block behaviour that asks for a vanilla system (the
  lockable door's `ModSystemBlockReinforcement`) finds it. Its server, client and asset hooks do not run.
- **`PipeNetwork.HasDraught`** and **`IPipeDraught`**: a run has draught through a chimney its vent
  strategy classifies or a node whose block entity draws it up a stack. Open ends to air give none,
  so a fire can ask for a stack instead of judging its flue by back-pressure.
- **`PipeNetworkState.SettledPressure`**: a run's pressure as its last network tick left it, after
  its leaks and vents, standing until the next tick. Machines that read it in the same second read
  the same figure whatever order the game runs them in; a restored, merged or split run starts from
  its live pressure.
- **`TestWindow`, `TestPlayer.Interact` and `Scene.At`/`Every`** (ExpandedLib.Testing): a test
  player opens a block entity's window, puts, takes and presses its buttons through the packets the
  dialog sends and the engine's slot protocol, holds a right-click stepped every 0.1 s, and a scene
  runs a player's actions at a second or on a period, before that second's ticks.
  `TestPlayer.Mouse` is the cursor a put or a take passes through.
- **`TestWorld` fluid layer and mod-system ticks** (ExpandedLib.Testing): each cell holds a solid
  and a fluid layer, read and written per `BlockLayersAccess` as the game does
  (`TestWorld.GetBlock(pos, layer)`), and a tick listener a mod system registers through `World`
  runs beside the block entities'. A vanilla waterwheel in placed rapid water turns its line under
  a started `MechanicalPowerMod`; in still or slow water it stays at rest.

### Changed

- On 1.22 `ExRightClickConstructable` is no longer a `BEBehaviorRightClickConstructable`, so
  `GetBehavior` of the vanilla type no longer finds it. `OnAttemptConstruct` is a `System.Func`, and
  the `Stages` property and the protected `rcc` field, `brokenDropsRatio` and `updateShape` are gone.
- On 1.20 and 1.21 a paid stage plays its place sound, and `GetBlockInfo`'s stage line shows to
  creative players only.
- ppex 0.7.0 and smex 0.10.0 are named as outdated: their 1.22 builds do not work beside this
  version, and the log and the chat tell players on that line to keep exlib 0.8.3.
- The package pages and READMEs link to the wiki at exwiki.felled-stars.org; the GitHub wiki is no
  longer published.

## [0.8.3] - 2026-09-29

### Added

- **`InteractionLaw` and `ContainerLaw`** (ExpandedLib.Testing, `Laws/`), run by `BlockLaws.Run` as
  `interaction` and `container`: every cell of every block, clicked with an empty hand and with each
  item its right-click help names (keys held, the other items of the same action carried), throws
  nothing, logs nothing, keeps its block entity at its cell through a placement from a stack
  carrying `blockEntityAttributes` and a reload, and does something with each named item that the
  block or the held item takes; a stack a block entity accepts, by a click or into its inventory,
  is still held after a reload and dropped by the break. `BlockLaws.Run` takes item definitions
  beside block definitions for these laws' worlds. `RunFormed` asks the same of each cell of every
  multiblock stood up formed, one structure per combination of its variant groups other than its
  facing; a placement of the anchor or a filled cell that throws or logs is its finding, `Blocks`
  counts structures (`BlockLaws.Law.Unit`), and `BlockLaws.Law.Structures` names each one. The
  worlds load vanilla's ungraded ores, so a coke oven's hopper is offered the mined coals.
  `InteractionLaw` also names a right-click help line carrying both items and a `ShouldApply`, which
  the engine ignores on such a line.
- **`NeighbourLaw` and `NetworkLaw`** (ExpandedLib.Testing, `Laws/`), run by `BlockLaws.Run` as
  `neighbour` and `network`: every block, stood on a solid block, meets a solid block set and
  cleared on each free face of its cells, each change announced through
  `TestWorld.NotifyNeighbours`, and throws nothing, logs nothing and keeps each cell's code and
  entity tree, and a block without an entity places without a throw or a log; every pair of network
  members' connectors of one type, face to face, is walked through
  `BlockNetworkModSystem.GetConnectedNeighbors` from both sides, and joins from both or from
  neither; the network law's cases are the pairs joined from both sides. `NetworkLaw.RunPorts`, run
  as `network port`, stands each face a port (an `INetworkConnector` block the graph never holds)
  declares against every member connector facing it and counts the pairs whose walk reaches the
  port, so a guard floors them apart from the member pairs; a port face no member couples to is a
  finding.
- **`InfoLaw` and `ReloadLaw`** (ExpandedLib.Testing, `Laws/`), run by `BlockLaws.Run` as `info`
  and `reload`: every block entity's `GetBlockInfo`, read fresh, after 5 s of its own ticks and
  after `TestWorld.Reload`, throws nothing and logs nothing; the reload keeps the entity's class,
  its tree (by the reload tree comparison) and its info text.
- **`ExOmniRotatable` and `ExStairs`**: vanilla's slab behaviour (`OmniRotatable`) and stairs class
  (`BlockStairs`) for a block whose code has a dash, such as `slag-brickslab`. Vanilla builds the
  codes it places, rotates and flips to, and the stairs' drop and pick, from the code's first
  dash-segment, so its slab throws on placement and its stairs land nowhere; these build every code
  from the whole code and keep vanilla's groups, properties and rules. `GridOutputVariantCheck`
  reads `ExOmniRotatable`'s `rot` group.
- **`ExVariantCodes`**: `WithVariant` and `WithVariants`, a block's or item's code with variant
  groups replaced, built from the whole code where vanilla's `CodeWithVariant` and
  `CodeWithVariants` keep only the first dash-segment.
- **Block laws** (ExpandedLib.Testing, `Laws/`): `BlockLaws.Run` runs, over every block of a
  domain in every variant, `PlacementLaw` (a placement from every side and face lands a declared
  token), `BreakLaw` (`StructureBreaks`, plus no own-code drop beside a stage refund and no filler
  drop), `MultiblockLaw` (completes on the mods' registered blocks in every facing and reads its
  peripherals where it completes) and `MegablockLaw` (fillers stand exactly while the principal
  does, a world removal included).
- **`TestPlayer.Hotbar`, `GameMode` and `CtrlHeld`** (ExpandedLib.Testing): a real 12-slot hotbar
  that `GetHotbarInventory()` returns, the game mode `WorldData.CurrentGameMode` answers, and the
  entity's `CtrlKey` control. The world answers `PlayerByUid` for the player's uid with it, so the
  game's right-click construction pays from that hotbar. `TestWorld`'s `Collectibles` lists its
  registered items and blocks.
- **`StructureBreaks.Payment`** (ExpandedLib.Testing): `Survival`, `CreativeWithCtrl` and
  `Creative`, the three ways `StructureBreaks` pays a construction stage; `Spawn.Paid` names the one
  a break was built with.

- **`BlockSignalCensus`** (ExpandedLib.Testing) counts, per signal, the blocks of a domain that
  carry it: block class, entity class, behaviours, the groups placement writes, footprint, layout,
  nosnow cells, construction stages, network and mpenergy membership, a mechanical power
  connector, an inventory. `Run` reads a world's registered blocks, or stands a mod's code-first
  definitions up in one world first.
- **Five loaded checks** run from `/exmod verify`, never at load, over the new `ILoadedGame`
  (`AssetCheckSource` implements it; `LoadedOutput` is one stack a registry makes).
  `ObtainabilityCheck`: every recipe ingredient, job input, construction stage ingredient and creative-listed
  block of a domain is made, one step deep, by a loaded recipe, exlib's process catalogues, a
  smelted, crushed or ground stack, a beehive kiln firing, another block type's drop, a world source
  or a mod's declaration; a creative-listed block counts as made when a block differing from it
  only in groups its placement writes is (an orientation group, a network node's `orientation`).
  `VanillaGridCollisionCheck`: no grid recipe matches a vanilla one's input. `GameReferencesCheck`:
  every `game:` code a domain names is loaded. `LoadedStageWildcardsCheck`: a stored construction
  wildcard over `game:` codes spans only its key's variant group. `CollectibleCollectionsCheck`: no
  collectible carries a null `CreativeInventoryTabs`, and no block a null `Variant`.
  `ExlibChecks.Loaded`, `LoadedFor` and `Verify` run them; `/exmod verify` calls `Verify`. A mod may
  see new Error lines from `/exmod verify` and `exmod smoke`.
- **`ExlibChecks.Exempt(domain, rule, code, reason)`** takes a finding a mod ships knowingly out of
  a check's errors, at load and in verify, into `CheckResult.Exempted`; an exemption that takes no
  finding is reported. **`ExlibChecks.Produces(domain, code, source)`** declares a code a mod's
  machine makes, which `ObtainabilityCheck` counts as made; a declaration matching no loaded block
  or item is reported. Both are dropped when a world starts loading.
- **Three grid recipe checks** run with the shipped checks, at load and from `/exmod verify`.
  `GridRecipeShapeCheck`: every ingredient key appears in the pattern, every pattern letter has a
  key, the pattern fills its width and height, and the grid is at most 3x3. `GridRecipeCollisionCheck`: no two grid recipes of the domains
  checked match the same input, counted as the game's matcher counts trimmed patterns, offsets,
  shapeless recipes over the input merged into stacks, wildcards, `allowedVariants` and named
  wildcards, with a code without a domain in its recipe file's. `GridOutputVariantCheck`: a
  recipe crafting a block oriented by `ExOrientable`, `HorizontalOrientable`, `NWOrientable`,
  `Pillar`, `OmniRotatable` or the `BlockStairs` class names the orientation its
  `creativeinventory` lists. `GridRecipes`
  (ExpandedLib.Testing) runs the three over a suite's definitions.
- **`SourceLaws.UnreadTunables`** (ExpandedLib.Testing): a value of a manageable config store
  that no source reads is named at its declaration. `StaleOnExchange` also names a block entity
  that writes a `MeshData` field with no `OnExchanged` override, and each such field an override
  neither assigns nor clears; `CachedTunables` reads a `ModSystem`'s `Start*`, `AssetsLoaded` and
  `AssetsFinalize`; `ContainerDialogPackets` names a `*Dialog*` type it cannot resolve instead of
  reading it as no dialog; `Key` throws `ArgumentException` on a line that is no finding.
- **`SourceLaws`** (ExpandedLib.Testing): four more source laws. A value of a manageable config
  store is read where it is used, not copied into a member at load (`CachedTunables`); a config
  value is read by more than `Lang.Get` arguments (`DisplayOnlyTunables`); a `BlockEntityContainer`
  that opens a `GuiDialogBlockEntity` handles `OnReceivedClientPacket` itself or through a base
  (`ContainerDialogPackets`); `SimpleParticleProperties` is built only in `ExParticles`
  (`InlineParticles`).
- **`SourceLaws`** (ExpandedLib.Testing): four source laws. A block entity that builds an animator,
  a renderer or a cached mesh for its facing overrides `OnExchanged` and calls the base; a part
  beside a mechanical network takes its frame from the network angle; `BlockFacing.FromCode` on a
  side state falls back to `FromFirstLetter`; a `SearchBlocks` result is checked before it is read.
- **`AxisSigns`** (ExpandedLib.Testing): every mechanical-power behaviour type of an assembly,
  placed in the four facings, gives one `AxisSign` per world axis, a unit on its discovery face's
  axis.
- **`OpenLayoutCells`** (ExpandedLib.Testing): in every layout column open to the sky, the first
  solid cell below the open run and the open cell above it carry `CellRoles.NoSnow`.
- **`AnimatorClips`** (ExpandedLib.Testing): every clip in a shipped shape ends in `Repeat` or
  `Hold`; a clip that ends leaves a block drawn only through its animator without a mesh.
- **`StageWildcardsCheck`** runs with the shipped checks, at load and from `/exmod verify`: every
  `ExRightClickConstructable` stage ingredient whose code holds `*` carries `storeWildCard`, keyed
  `wood` or `metal` and naming the one variant group its `*` spans; a `{key}` placeholder names one
  of the block's own variant groups or a key an earlier paid stage stores; a key on stage 0 is
  stored by stage 1. Such a stage throws or refunds nothing when the structure breaks.
  `ICheckSource.BlockTypes(domain)` hands a check the JSON blocktypes a domain ships; it yields
  nothing unless implemented, and `AssetCheckSource` and `RepoCheckSource` implement it.
  `StageWildcards` (ExpandedLib.Testing) runs the rules over a suite's definitions.
- **`CommentStyle` and `ShapeTextures`** (ExpandedLib.Testing): the comment style rules and the
  shipped-shape editor-path rule, which exlib, iiex and siex each kept a copy of, are checks a
  suite's guard calls: `CommentStyle` takes the sources `CommentStyle.Sources` reads from a list of
  folders, `ShapeTextures.EditorPaths` a mod's shapes folder.
- **`IMoltenCell.FlowRules`** (ExpandedLib.Industry): a molten cell can return `MoltenFlowRules`,
  its own rate in units per tick, minimum gap, conveying and horizontal-only flags. A connection
  whose two cells both return rules takes the smaller rate and the larger gap; below the gap nothing
  moves except into a drain fitting; a receiver farther from the nearest flow source takes the whole
  difference when both cells convey, a drain fitting and a downhill edge take the whole difference,
  and any other pair moves half; a horizontal-only cell exchanges no metal through its up and down
  faces with a cell that returns rules. The member defaults to null, and a connection where either
  cell returns null flows as before.
- **`IPipeVentSource`** (ExpandedLib.Industry): a pipe node's block can supply its own
  `IPipeVentStrategy` through `CreateVentStrategy`. `PipeNetwork` classifies each open face with
  its node's strategy, falling back to the one the "pipe" factory registered, and vents each
  strategy's faces through that strategy, so one world holds runs venting at different rates. Each
  network creates a block's strategy once and keeps it; a null strategy falls back to the
  factory's.
- **`CellRoles.NoSnow`**: a layout cell marked with it takes no weather snow while the structure
  stands, neither a snow layer on top nor a snow-covered variant. The structure's server-side block
  entity lists its marked cells in the new `NoSnowCells` as soon as its facing is known, keeps
  them while its chunk is unloaded and drops them when the core is broken; the marks are saved with
  the world. `NoSnowCells.Mark`/`Unmark` serve any other owner, keyed by the owner's position.
- **`StructureBreaks`** (ExpandedLib.Testing): stands up every code-first definition with filler
  offsets or construction stages, in every variant, and breaks it as a survival player from every
  cell at every construction stage. A break fails when it
  throws, leaves a cell standing, or drops other than the definition's `drops` plus the paid stages
  at the salvage ratio. `TestWorld.BreakRunsBlockHooks` and `TestWorld.RunsRemovalHooks` run the
  engine's break and removal hooks through the accessor, `TestWorld.RegisterClasses`/`RegisterClass`
  hold a real class registry, and
  `TestWorld.DefineBlock` builds one variant of a definition the way the game registers it.
- **`StructureBreaks.Run(TestWorld, include)`** (ExpandedLib.Testing): breaks the JSON blocks
  `TestWorld.LoadAssets` loaded that carry `fillerOffsets` or `ExRightClickConstructable` stages,
  under the same pass rules, all in that world, a later run standing its structures past the
  earlier run's. `StructureBreaks.Result.Spawned` lists every break with the stacks it spawned, on
  both paths.
- **Machine-sound volume**: `.exmod sound [0-1]` sets a per-player multiplier, `ExSounds.MachineVolume`,
  on every sound the `ExSounds` helpers play. One-shots the server plays reach each client in range
  over the `exlibSound` channel and are scaled there; one-shots and loops play as the game's Sound
  type, as vanilla machines do.
- **`ExSoundLoop`**: one machine's looping sound, loaded once on the client, started and stopped with
  the machine, following `MachineVolume`, and released for good by `Dispose`.
- **`SoundUse`** (ExpandedLib.Testing): fails a `PlayThrottled`/`PlayLoop` call whose interval is
  shorter than its clip, a type holding an `ILoadedSound` itself, and an `ExSoundLoop` that
  `OnBlockRemoved()` or `OnBlockUnloaded()` never disposes; `DirectSounds` fails a `PlaySound*` or
  `LoadSound` call made past `ExSounds`.
- **`[assembly: ExPublishedSaveKeys]`**: marks a mod whose bare block-entity keys (`{Xxx}`,
  `{xxx}`) are in published saves. A bare key claimed by a marked and an unmarked assembly is
  registered to the marked one in either load order; the unmarked type keeps its prefixed keys and
  one Notification names both.
- **`EntityRegistry.AliasBlockEntity`**: registers a load-only key for a block entity type and
  leaves the type saved under its primary key.
- **`ExSounds.ClipLengthMs`**, **`ExSounds.CeramicBreak`**, **`ExSounds.GearboxTurn`**,
  **`ExSounds.HeavyMetalHit`**.
- **`FailOnWarningsAttribute`** (ExpandedLib.Testing): `[assembly: FailOnWarnings]` fails a test that
  leaves an unexpected Warning, Error or Fatal entry in any `RecordingLogger` it created, in its
  class constructor or its body. `RecordingLogger.Expect(type, fragment)` declares the entries a test
  means to log; an expectation nothing matched fails too. A logger that receives an entry after its
  check, through a static that still holds it, is checked again with the next test. `ReportOnly =
  true` lists the offenders on standard error without failing them. Every `ILogger` NSubstitute
  creates, by `Substitute.For` in any form or as the made-up `Logger` of an API or world substitute,
  logs into a `RecordingLogger` the check reads as well.
- **`HarnessUse`** (ExpandedLib.Testing): source rules over a suite's tests. It names a
  `StructureComplete` written by reflection, directly or through a `PropertyInfo` or `FieldInfo`
  local bound to it by name, or through its setter from a test subclass, a `BlockBehaviors`
  assignment without `CollectibleBehaviors` on the same receiver, a generic helper in a test
  file constrained on a game type, and a static field typed as a tuple holding a game type.
- **`ExMeasure.TemperatureDelta`**: a temperature difference in Celsius degrees, shown in Fahrenheit
  in imperial without the 32 degree offset: a 10 C difference reads 18 F.
- **`FindingLists`** (ExpandedLib.Testing): `Assert` holds a guard's findings against its allowed
  list, permanent exceptions with their reasons, and its known list, defects awaiting a fix. A
  finding on neither list fails, and so does a known entry the rule does not report.
- **`ReleasedHistory.Register(mod, version, added)`** (ExpandedLib.Testing) records one release and
  the blocktypes it shipped for the first time, an empty list when it added none; `Releases` lists
  the rows and `ReleasedVersions.Compare` orders versions. exlib's seed carries 0.8.0, 0.8.1 and
  0.8.2, which shipped no code beyond `exlib:structurefiller`, and a guard fails when the newest
  release tag has no row.
- **`PlantedDefects`**, **`[PlantedDefect]`** and **`[CheckHelper]`** (ExpandedLib.Testing): a check
  proves it can fail. `PlantedDefects.Survey` sorts the public static members of a folder's check
  types into those a `[PlantedDefect]` test proves, helpers marked `[CheckHelper]` with a reason, and
  the rest, every public type a file declares included; a file named after no type is reported with
  them. A skipped test proves nothing. exlib's suite fails on a check member that is neither.
- **`[GuardOf]`**, **`PlantedDefects.Unproven`** and **`HarnessUse.UncalledGuards`**
  (ExpandedLib.Testing): a guard class in a suite's `Invariants` folder names the checks it calls, or
  proves its own rule with a `[PlantedDefect]` test. `Unproven` lists the guards that do neither or
  name a `[CheckHelper]`, and `UncalledGuards` fails a guard file that never calls a check it names.
- **`HarnessUse.UncalledPlants`** (ExpandedLib.Testing): names every `[PlantedDefect]` test that
  never reaches the member it names, in its body or through the helpers of its file it calls.
- **`Premise`** and **`HarnessUse.Unpremised`** (ExpandedLib.Testing): `Premise.NotEmpty` fails a
  guard whose corpus is empty and `Premise.Covers` one that misses part of a census, such as a
  domain's golden blocktypes. `Unpremised` names every guard file that calls neither.
- **`HarnessUse.SubstituteLoggers`** (ExpandedLib.Testing): names every `Substitute.For<ILogger>` in
  a suite's tests, whose entries no `Expect` can declare. exlib's tests log into a
  `RecordingLogger` instead and declare the Warnings and Errors they drive with `Expect`; exlib's
  guard fails on a new substitute logger outside its allowed list.
- **`RegistrySubCommand<T>.CallerLanguage`**: the language of the caller a `Set` override is
  answering, the server's own for the console, for `Lang.GetL`. It is valid only while `Set` runs
  for a dispatched command and throws `InvalidOperationException` outside it.
- **`TestWorld.LoadAssets(modPaths, gamePath?)`** (ExpandedLib.Testing) loads several mods as one
  game does, the list order being the load order: one asset manager holds every listed mod's assets,
  every listed mod joins `Mods` before anything starts, each mod's systems start in list order, and
  the game's own `ModJsonPatchLoader` applies every listed mod's patches before the object loader
  runs once. A patch's `dependsOn` is met by exlib and the listed mods, its `condition` reads
  `Config.Tree`, and the loader's "JsonPatch Loader: ..." line lands in `Log`. Each `game:` file a
  listed mod's patch names without a wildcard is read from the install's `assets/survival` into the
  load, whatever the patch's conditions, and its types load and register beside the mods'; no other
  survival type loads, and a file the install lacks is logged by the loader as "File ... not found"
  while the load goes on. `LoadAssets(modPath, gamePath?)` is the list of
  one, so a mod's patches into its own files apply too. The ExpandedLib.Testing package now depends
  on Newtonsoft.Json 13.0.4, which replaces the 13.0.1 a test host brings in every consumer's test
  bin; the game's patch loader needs the newer one, and a consumer adds nothing.

### Changed

- **`RepoPaths` reads a docs root from `exmod.json`** (ExpandedLib.Testing). A `docs` entry, a path
  relative to the repository root, moves the wiki (`RepoPaths.Wiki`) and each mod's docs
  (`RepoPaths.Docs`, now `<root>/<modId>`) to that folder; `RepoPaths.DocsRoot` names it. An entry
  naming a folder that does not exist throws `DirectoryNotFoundException` with the path. A manifest
  without the entry keeps `<mod path>/docs` and `wiki/`.
- **exlib's design pages and wiki source moved to exdocs** (`exdocs/exlib/design`,
  `exdocs/exlib/wiki`), a repository cloned beside this one; the wiki guards and the Sync Wiki
  workflow read them from there.
- **The block laws see facings and coverage.** `MultiblockLaw` raises each variant at the angle its
  `side` token gives, plus the offset its blocktype's first variant turns by, and names a variant
  whose layout turns elsewhere, so a machine turning every facing to one angle is found.
  `MegablockLaw` holds a `BlockFilledMegastructure` to the fillers of its own `StructureAngle`.
  `PlacementLaw` names a declared token no placement lands, network nodes aside.

- **Game install lookup** (`build/ExpandedLib.targets`): `$(GamePath)` is the environment override,
  else the nearest `.game/<slug>` holding `VintagestoryAPI.dll` from the repository upward, else
  `.game/<slug>` beside an `exmod.workspace.json` above the repository, else the repository's own.
  Auto-provisioning passes that path as `-Dest`, and the build prints it.
- `ExRightClickConstructable` refuses a payment that would take a stored wildcard key in two
  variants inside the stage that stores it, such as iron plates with steel rods in a first metal
  stage, and shows the player `exlib:ingameerror-construction-onematerial`. A creative player
  holding Ctrl pays nothing and is not refused.
- `StructureBreaks` (ExpandedLib.Testing) pays each stage through the block's own interaction and
  the game's `RightClickConstruction`, in survival, in creative with Ctrl held and in creative
  without it, each wildcard stage in the next allowed variant, and compares the refund to what was
  paid; it offers a storing stage its key in two variants first and fails a stage that takes them.
  A code-first run's stages past 0 now break three times, and a mismatch reads `(expected: ...)`
  where it read `(definition: ...)`. A wildcard ingredient without `allowedVariants` fails as not
  stood up.
- `StructureRig` (ExpandedLib.Testing) raises the cells the anchor reports missing, and `Missing`,
  `MissingReport` and `Complete`'s message come from the anchor's report. `Around` throws
  `InvalidOperationException` when the anchor turns its layout to another angle than the one
  given, and a new `Around(world, anchor, angle)` rigs a block that carries its layout in JSON.
- `BlockEntityMultiblockStructure.IncompleteBlockCount` and `CompletionTickMs` are `protected
  internal`. A subclass that overrides `CompletionTickMs` from another assembly keeps writing
  `protected override`.
- `GridRecipeCollisionCheck` reads tags from a loaded game on 1.22 and later: an ingredient with
  tags and no code takes the collectibles its tags meet, not every item of its class. The harness's
  `ReferencedCodes` reads its references from `GameReferencesCheck`, which now holds the extraction.
  `ICheckSource` gains `ItemTypes(domain)`, which yields nothing unless implemented. The harness
  resolves a class or behaviour key no scanned assembly registers through the install's vanilla
  registrations, so `BlockStairs` orients a grid output test-side as it does in game.
- `NetworkNodeContractCheck` knows a network node by a `class` key that resolves to a
  `BlockNetworkNode` as well as by an `ExOrientable` declaration in `network` mode, and a membership
  by a key that resolves to a `BEBehaviorNetworkMember` subclass as well as by the bare key; it also
  reports a class-known node whose `ExOrientable` is missing or not in `network` mode. A mod may see
  new Error lines at load, one per such definition. `ICheckSource` gains `BlockClass` and
  `BlockEntityBehaviorClass`, which answer null unless implemented; `AssetCheckSource` answers from
  the game's class registry and `RepoCheckSource` by reflection. The harness's `NetworkNodeContract`
  runs the check: its type-group finding names the block class when one resolves, and its scheme
  finding names the block's code in place of its class key.
- `DefinitionCatalogue.ItemPatterns` (ExpandedLib.Testing) expands variant groups through the same
  code as `DefinitionCatalogueCheck`.
- `RecipeCodes`, `MultiblockCodes` and `PinnedNetworkNodes` (ExpandedLib.Testing) run
  `RecipeCodesCheck`, `MultiblockCodesCheck` and `PinnedNetworkNodesCheck`, so a suite and the game
  apply one rule. `RecipeCodesCheck` reports a block output holding a wildcard. `MultiblockCodes`
  matches a layout code against the states a block declares, segment by segment, and an item code
  no longer provides a cell. `PinnedNetworkNodes` names a finding by the pinning block's code, not
  its file. `MultiblockCodes` and `PinnedNetworkNodes` throw `ArgumentException` when two sources
  share a domain.
- `DefinitionGoldens.WriteAll` (ExpandedLib.Testing) throws `InvalidOperationException` naming the
  `EXLIB_WRITE_GOLDENS` value when one of its fragments matches none of the domain's goldens, and
  writes nothing; a fragment starting with another domain is skipped.
- `DefinitionGoldens` (ExpandedLib.Testing) keeps an older series' goldens under
  `goldens-{series}` (`SeriesRoot`, `OlderSeries`): a series golden overrides the shared one there,
  and satisfies completeness for a def only that series has. A marker, the shared golden's path
  there with `AbsentSuffix` (`.absent`) appended, excuses a shared golden whose def the series
  lacks; a stale marker is an orphan. A series write leaves the shared goldens alone, writes and
  deletes series goldens and markers, and runs after the current series' write.
- A `TestWorld` (ExpandedLib.Testing) follows the engine by default. `World.Side` answers Server, and
  `ClientApi.World` is a client world whose `Side` answers Client, reading the same block accessor,
  lookups and logger; code handed `Api` runs its server branch, code handed `ClientApi` its client
  branch. `BreakBlock` runs the block's own `OnBlockBroken`, `SetBlock` over another block runs the
  replaced block's `OnBlockRemoved`, and `RemoveBlockEntity` removes the entity and runs its hook; a
  test that wants less sets `BreakRunsBlockHooks` or `RunsRemovalHooks` false. In a world holding a
  class registry, `Place` logs a Warning when the block's `EntityClass` names a class other than the
  one the placed entity's type is registered under.
- A network walk asks both cells of a pair whether they join (`AcceptsNeighbour`): a refusal from
  either side keeps them apart whichever one the walk or placement starts from. Before, only the
  source was asked, so a one-sided refusal could merge or split the pair depending on order.
- The incompatible-mods guard refuses Pipes and Power Expanded below 0.7.0 and Steelmaking Expanded
  below 0.10.0 only, and its message names the version to install. A mod the loader has loaded is
  judged by that version; one that failed to load by the newest copy in the Mods folders.
- `EntityRegistry.RegisterAll` registers a block entity's aliases first and its primary key last, so
  saves written from now on name `{modid}.BlockEntityXxx` instead of the bare `{xxx}`. The aliases
  stay registered and older saves load as before.
- `ExSounds.PlayThrottled` and `PlayLoop` never repeat a sound before its clip has finished, whatever
  interval the caller asks for. The pipe ambience plays at most one clip at a time per pipe.
- `TestWorld.LoadAssets` (ExpandedLib.Testing) loads the base game as the game does. The vanilla
  mods' mod systems register their block, item and entity classes first, and on 1.22 the tag
  converters read this load's tag registries, so the base `game` domain loads without a Warning or
  Error; a block naming a class nothing registers still logs its Error. exlib's own mod systems start
  before the mod's, so a mod block naming an `exlib.*` class resolves. Every system a load starts,
  the mod's own included, is disposed when the load ends, whether a `Start` threw or not, so the
  Harmony holds they took are released. Each load drops the code-first definitions an earlier
  load registered. A mod whose `modinfo.json` declares
  `"type": "content"` loads without a compiled assembly.
- `RegistryLawScanner.ForEach` (ExpandedLib.Testing) throws when the base type has no concrete
  subclass loaded, instead of passing a law that checked nothing.
- `WikiParity.Check` (ExpandedLib.Testing) reports a page from which no symbol resolved against the
  assembly, since nothing on it was checked; new overloads taking a `symbolFree` list name pages that
  name no API on purpose, and the 0.8.2 overloads keep their signatures, so a test assembly built
  against 0.8.2 still runs.
- `LangCallSites` (ExpandedLib.Testing) also reads the key a `...Key =>` property returns, such as a
  registry sub-command's `ListHeaderKey`.

- **The load-time run of the checks moved to `GameReady`.** The server ran `ExlibChecks.All` at
  exlib's `AssetsFinalize`, before any mod's `StartServerSide`; it now runs at
  `EnumServerRunPhase.GameReady`, after every mod's, so a recipe a mod removes there is not read.
  The catalogues still load at `AssetsFinalize`, exemptions and `Produces` declared in `Start` still
  apply, and `RunChecksOnLoad` still turns the run off.

### Removed

- `ExSounds.MePostHit`: its file is not in the game; `HeavyMetalHit` replaces it.

### Fixed

- **A config migration's upgrade notice names only the fields it reset.** A name in
  `ExConfigMigration.ResetFields` that is not a property of the config still logs its Warning, and is
  no longer listed as reset; a row that resets nothing logs no notice.
- **A structure's `nosnow` cells take snow as its chunk loads again.** Vanilla's snow catch-up
  (`WeatherSimulationSnowAccum`) runs on the chunk thread as a column loads, before the structure's
  block entity marks its cells again. The marks are keyed by the structure's position, stay while its
  chunk is unloaded, are saved with the world (`exlib:nosnowcells`) and are read back at
  `SaveGameLoaded`, before any chunk loads; a saved mark whose structure is gone when its column
  loads is released then.
- **`/exmod` replies reach each caller in their own language**: the root's help, `heal`, `verify`,
  `recipes` and `config`, the server console in the server's. `config` no longer prints its bare
  lang key on the server console.
- **`TestWorld`**: the accessor's `SpawnBlockEntity`, which a block's `OnBlockPlaced` calls, runs the
  spawned entity's `OnBlockPlaced` with the placing stack, as the engine's does; `Register(Block)`
  gives a block without sounds empty ones, as the engine's registration does, so vanilla code
  playing a block's placement sound (the wrench) no longer throws; `RegisterClass` and
  `RegisterClasses` take item and collectible-behaviour classes; the api's `ObjectCache` is a real
  dictionary and the server world's `SearchItems` and `SearchBlocks` match wildcards over the
  registries.
- **`TestWorld.LoadAssets`** loads the install's survival world properties before the mod's assets,
  as the game does, so a variant group that reads them (`"loadFromProperties":
  "abstract/horizontalorientation"`) registers every variant; it registered one block without the
  group's variant.
- **`StructureBreaks`** expects a block's own drops as the game's `Block.GetDrops` makes them: each
  block behaviour's drops, then its `drops` unless a behaviour prevents them, so a structure with
  vanilla's `HorizontalOrientable` is expected to drop its `dropBlockFace` variant (`north` by
  default); it read only `drops` and failed every other facing. A block class that overrides
  `GetDrops` is still held to its `drops` alone. A construction stage wildcard with
  no `allowedVariants` is paid in a variant the world holds that it matches, less its
  `skipVariants`, as the game takes any; it could not stand such a stage up, and still names the
  stage and the wildcard when the world holds none.
- **`LangCoverageCheck`** reads a lang key with a `*` inside it (`block-toolmold-*-fired-plate`) as
  the game's lang does, a wildcard over the whole key; it read such a key as a literal and reported
  every block the key names.
- **`TestPlayer`**: the entity's `RightHandItemSlot` answers the active slot.
- **A wrench turns a structure from any of its cells.** Vanilla's wrench asks the clicked block for
  `IWrenchOrientable`, which a filler did not answer, so its principal's rotate help did nothing
  there; `BlockStructureFiller` now answers with the principal's rotation, run at the principal's
  cell.
- **An open mold draws the metal around it.** A pour sized to its molds left metal in the canals: it
  conveyed past the near molds, and its return levelled by half the difference rounded down, so a
  one-unit gap never closed. `IMoltenCell.IsOpenMold` (default false) marks a drain fitting whose mold
  is present, has room, has not solidified and is set to pour. Each cell within
  `MoltenMoldDrawRadius` canal hops of one (`ExlibConfig`, default 3) hands a neighbour nearer to it the
  whole difference, capped by the flow rate and the neighbour's room, with no gap floor, while it holds
  more, and moves nothing back across that connection. Farther out the network conveys and levels as
  before, so a mold set far out on a large network pulls nothing across it.
- **`TestWorld.Reload` builds the reloaded block entity from the block's entity class** through the
  class registry, with its behaviours, as the game does on load; without a registered factory it
  made one of the old instance's type with no behaviours. The harness's air is solid on no side,
  as the game's is.
- **A block with a `cover` group and a dash in its code takes snow.** Vanilla's `Block.OnLoaded`
  finds the free and snowed variants from the code's first dash-segment, so `slag-path-free` had
  none: weather never snowed it, and `BreakSnowFirst` broke a snowed one whole. A postfix on
  `Block.OnLoaded` finds them from the whole code.
- **`ExOrientable` places a block whose code has a dash.** The placed, dropped and picked codes
  were built from the code's first dash-segment, so `crafting-workbench` looked for
  `crafting-n` and every placement was refused with an error. A network node's fallback drop and
  its placed orientation had the same fault.
- **A network node of a type another provider defines places.** `AllowedOrientations` held only
  the types the node's own class declares, so a `BlockPipe` type declared elsewhere (a pipe
  indicator) was refused with `exlib-noorientation` from every side. A loaded node now adds its
  own type from the loaded blocks that differ from it only in `orientation`.
- **The placement law tells apart definitions that share a code.** Blocks sharing a code with
  other variant groups were judged as one blocktype, and a network node without an `orientation`
  group was taken to write one; it also names a stack that lands from nowhere with its refusal
  codes, and a placement that changes a group placement does not write.
- **`/exmod verify` reads code-first recipes and blocktypes.** The server unloads unpatched
  asset data once the world is up, and a code-first asset's origin loaded nothing back, so every
  check over them passed with nothing to read. The origin now keeps each asset's bytes.
- **`RecipeCodesCheck` accepts an output placeholder any state fills.** A `{name}` filled by a
  named ingredient with no `allowedVariants` takes whatever states the loaded game gives, and was
  reported as a code no block has. It now passes when some registered block matches it in any
  state.
- **`TestWorld.LoadAssets` gives each loaded block and item an id of its own.** Every one kept id 0,
  so the last block loaded replaced air in the world's id table. The load's classes now go into the
  world's own class registry, so a loaded block set in the world spawns its block entity with its
  declared behaviours.
- **Leaving a world and loading another no longer carries state over.** exlib's registries are
  process-wide, and the game keeps mod assemblies loaded between worlds, so a second world in the
  same client process met the first one's code-first definitions, catalogue contributors, pipe tier
  ratings, config, recipe-profile and preference registrations and a
  `MoltenMetal.TemperatureFormatter` a mod set, including those of a mod since disabled. Each is now
  returned to its fresh-process state when a world starts loading, at `StartPre` of exlib's own
  driver: on the server every time, on a client only when it joins a remote server
  (`ExWorldState.ResetsOnLoad`). A singleplayer client loads after its own server in the same
  process and keeps what that server loaded; its `AssetsFinalize` no longer empties and reloads the
  metal, liquid, material-role, process-route, process-job and bay-occupancy catalogues while that
  server ticks, and a mod enabled on the server alone keeps its entries for the session. At
  `Dispose` exlib now only releases its Harmony hold and, on the server, closes the sound channel: a
  singleplayer client's `Dispose` no longer removes exlib's Harmony patches, empties `NoSnowCells`
  or closes the server end of the sound channel while its server still runs. `ExHarmony.UnpatchAll`
  releases one `PatchOnce` hold on each assembly patched under the id, whoever took it, and removes
  the id's patches, categories included, only when none is left, so the patches come off with the
  last side's `Dispose`; `NoSnowCells` is emptied at the next world's load start; the channel closes
  from the Industry module instance that opened it. A `HarmonyFixture` disposed twice releases its
  hold once.
- **A `Dispose` releases only the Harmony hold its own `Start` took.** `ExpandedLibModSystem`,
  an `ExModSystem` with `PatchHarmony` and `ExModuleHost` release a hold only when their `Start`
  reached `ExHarmony.PatchOnce`, and only once: a singleplayer client whose `Start` threw before it
  patched, or a system disposed twice, no longer unpatches exlib or a mod under its server.
- **A side start that throws releases its Harmony hold.** The game drops a system whose
  `StartServerSide` or `StartClientSide` throws and never disposes it, so its hold stayed for the
  rest of the process. `ExpandedLibModSystem`, an `ExModSystem` (its own hold and its modules') and
  `ExModuleHost` now release the holds their `Start` took there, then pass the exception on
  unchanged.
- **`HarmonyFixture`'s category form releases no hold.** It applies through
  `PatchCategoryWhenLoaded`, which takes none, so its `Dispose` reverts the id's patches only when no
  `PatchOnce` hold is left on the id; beside a holder of the same id, its category stays until that
  holder's last `UnpatchAll`.
- **`TestWorld`'s `ExchangeBlock` runs the block entity's `OnExchanged`**, with the new block, after
  the cell holds it and keeping the entity, as the engine's does; a part that rebuilds on an exchange
  no longer needs its test to call `OnExchanged` itself.
- **`EntityRegistry.DomainOf` keeps the modid an assembly was registered with across world loads.**
  A world starting to load in the same process emptied the map, so `TestWorld.RegisterClasses` in one
  test, while another test's world loaded, keyed the assembly's classes under the assembly's name and
  their block entities came up without their behaviours. The map is safe to read while another
  thread registers.
- **`RecipeCodesCheck` expands a clayforming, knapping or smithing recipe's output.** It read the
  `{name}` holes of a grid recipe's `ingredients` only, so an output a recipe's single `ingredient`
  or listed `ingredients` binds through `allowedVariants` was reported unexpanded
  (`smex:toolmold-{color}-raw-plate`) although every variant is registered.
- **The checks leave out the stand-ins an old world's missing codes get.** On a save that maps a
  block or item no mod registers any more, the game fills in a stand-in marked `IsMissing`;
  `AssetCheckSource` handed those on as registered codes and collectibles, so `LangCoverageCheck`
  reported each as unnamed. They are no longer yielded, and no check reads them.
- **A block network type registered twice is logged with one `[exlib]`**, not two.
- **The checks leave out the recipes a mod removed after loading.** `AssetCheckSource` read every
  recipe file, so a recipe a mod takes out of the registries in its `StartServerSide` was still
  held against the rest: `GridRecipeCollisionCheck` reported it colliding, and
  `ObtainabilityCheck` asked for its ingredients. The server now notes which recipes its registries
  hold at exlib's `AssetsFinalize`, once the game's recipe loaders have run and before any mod's
  `StartServerSide`. A grid, smithing, clay forming, knapping or barrel recipe is left out when its
  registry held a recipe of the same `Name` (its JSON `name` in its file's domain, else its file)
  whose output its file's output code matches, a `{name}` standing for any text, and holds none
  now. A recipe the game refused at load is still read, so `RecipeCodesCheck`,
  `GridRecipeShapeCheck` and `GameReferencesCheck` name its file and its bad code. Other recipe
  folders, and the sources that read files with no game running, are read as before. A grid
  recipe's `#n` is its place in its file however many are left out.

## [0.8.2] - 2026-09-15

### Added

- **One-sided filler ports.** `through: false` in a `BEBehaviorMPFillerPort`'s filler properties
  couples an axle on the port face alone: the cell refuses the opposite face and the network ends
  at the port, as at a vanilla consumer, instead of passing out of the machine's far side. The
  default is unchanged, a row of ports still joins into one line an axle drives from either end.
- **`BEBehaviorMPFillerPort.DrivenAngleRad`**: the coupled axle's angle as a turn about the axis
  running from the port into the machine, in the sense vanilla draws the axle, so a shaft clip
  phase-locked to it turns with the axle on every side. `CurrentAngleRad` alone reads mirrored on an
  east or south port.

### Fixed

- **The filler port's axis sign is vanilla's per axis again** (`[-1, 0, 0]` on X, `[0, 0, -1]` on
  Z), as `BEBehaviorMPSubmachineBase` has it; 0.8.1 signed it from the port face.
- **The twin-tub blower sample**: the server resolves the construction behaviour too, so a finished
  blower blows (0.8.1's server never saw it complete); the crank follows the axle in every
  orientation; the port is one-sided, so an axle on the far side no longer turns.

## [0.8.1] - 2026-09-15

### Added

- **Two more samples** (`samples/PlatedPipes`, `samples/SmokeStack`): the network example, one pipe
  tier with its own burst pressure, throughput and joint registered from config, and the multiblock
  example, a 72-cell chimney that draws gas off the network it is plumbed into and vents it as a
  plume. With the blower and the burden maker they are the four mods the starter ships.

### Changed

- **`ItemDie.Itemtype` and `MachineTool.Itemtype`** take an optional asset path, so a mod can file
  its die and tool itemtypes under a sub-folder like every other item.

### Fixed

- **A network node picks its fallback stack whatever it drops** (`BlockNetworkNode.OnPickBlock`):
  the block-info HUD crashed on a raised mega-block's filler, whose principal drops nothing.
- **A filler port's axle sign follows its own face** (`BEBehaviorMPFillerPort`): a port facing east
  or south read the axle's angle mirrored, so a machine on that side spun against its axle.
- **Composed lang keys fall back to exlib's own**: the multiblock outline hint and the passthrough
  brick names are looked up in the block's domain first and then in `exlib:`, which now ships them,
  so a third-party mod no longer shows raw keys.
- **The twin-tub blower sample** is raised through five right-click construction stages like the
  burden maker, turns east and west by the repository's rotation convention, sounds its bellows
  whenever they move, locks its bellows to the axle every render frame, throttles the
  bellows note to the clip, vents air and joins a pipe only at its outlet filler (the orientation
  letter named the wrong face for east and west), keeps the facing the player gave it (north and south no longer come
  out alike), cannot be wrench-rotated, wears the aligned shape, and moves, sounds and vents air at
  its outlet while an axle drives it.
- **The burden maker sample** wears its polished shape with the game's textures, poses the lid on
  the client when the gate opens, draws the ore, flux and burden levels in its hoppers and basin,
  and drains the hoppers into the basin over `BurdenmakerDrainSeconds` instead of at once.
- **The smoke stack sample** stays silent while venting plain air.
- A `shape.selectiveElements` list now reaches every `shapebytype` entry that names none, so a block
  or item that keys its shape by variant renders only the elements its definition selects in the game,
  as it already did in the wiki.

### Changed

- **The twin-tub blower and burden maker samples** (`samples/TwinTubBlower`, `samples/BurdenMaker`)
  replace `HandMill` and `Grains`: a mechanically driven pair of bellows on the gas-pipe network,
  and a designed multiblock stock house with its own five-stage right-click construction.

## [0.8.0] - 2026-09-14

The first stable release of the 0.8 line: the content of the three previews below, unchanged
since 0.8.0-preview.3. Steelmaking Expanded 0.9.8 and Pipes and Power Expanded 0.6.8 stay on
exlib 0.7.2; the new family (Iron Industry Expanded, Steel Industry Expanded) builds on this.

## [0.8.0-preview.3] - 2026-09-14

### Added

- **The hand mill and grains samples** (`samples/HandMill`, `samples/Grains`) replace
  `HelloExpanded` and `HelloModule`: a crank and a shaft on the mechanical-power network, a
  flywheel, a designed multiblock mill core, a JSON-only quern stand, and the grain-catalogue
  module the mill reads from.
- `BlockNetworkModSystem.RegisteredNetworkTypes`: every network type a factory has been
  registered for.
- **The incompatible-mods guard** (`Registries/IncompatibleMods`): a published mod built against
  exlib 0.7 that cannot load beside 0.8 is named at `StartPre` and reported to every joining
  player, rather than surfacing as a missing type at load.
- Eleven `dotnet new` templates alongside the existing headless test project - block, item,
  recipe, megablock, multiblock, node, block behaviour, entity behaviour, config section,
  migration and command - and `exmod scaffold <kind> <Name>` to add one to an existing mod.

### Changed

- The template payload moves to `templates/content/<kind>`: `dotnet new install
  ./templates/exlib-tests` becomes `dotnet new install ./templates/content/exlib-tests`.

- `ExpandedLib.Industry` registers `pipe`, `molten` and `mpenergy` itself, each with its own
  defaults, in its own `Start`; `BlockNetworkModSystem.RegisterNetworkType` now returns whether it
  replaced an earlier factory for the same type, and logs the replacement.
- The samples move to the family layout: `samples/<Name>/{src,tests,assets}`.
- A JSON multiblock layout's declared empty `fillerOffsets` is honoured rather than replaced by
  the derived footprint.
- The repository uses the standard .NET container layout: `src/ExpandedLib` (the mod, with its
  assets), `src/ExpandedLib.Industry`, `src/ExpandedLib.Testing`, `src/ExpandedLib.Generators`,
  `tests/ExpandedLib.Tests` with the test settings and coverage floors beside it; `samples/`,
  `templates/`, `build/`, `docs/` and `wiki/` stay. Nothing in the packages, the namespaces or a
  save changes; a source-mode consumer's project references follow the new paths.

## [0.8.0-preview.2] - 2026-09-07

### Added

- **Three more registration kinds** on the attribute rung: `[EntityRegister]`,
  `[EntityBehaviorRegister]` and `[CropBehaviorRegister]`, handled by `EntityRegistry.RegisterAll`
  in `Start` beside the six existing kinds.
- **`ExRecipeRegistry`** registers a `RecipeRegistryGeneric<T>` for a mod's own recipe type on both
  sides in `Start`, with the recipe asset load server-side in `AssetsLoaded`.
- **`ExWorldData` and `ExChunkData`**: typed per-world (`ISaveGame`) and per-chunk (`IWorldChunk`
  moddata) side-band data, keyed `{domain}:{key}`. A `ChunkColumnSweeperModSystem` that declares a
  version sweeps each column once per version and marks it in chunk moddata; a sweeper without one
  keeps sweeping on every load.
- **`LateDefinitionCheck`**: a code-first block, item or recipe definition registered after the
  injection pass at `AssetsLoaded` 0.04 is reported by name, with the remedy, from `AssetsFinalize`
  and `/exmod verify`.
- A second type claiming a bare `{ShortId}`/`{shortid}` block-entity alias key is logged as an
  error naming both types; the aliases themselves stay.
- `ModSystemOrderTests`: every exlib ModSystem overriding `AssetsLoaded` or `AssetsFinalize`
  declares an `ExecuteOrder` below the 0.1 consumer default.
- **`[ExCheckRegister]` and `ExCheckRegistry`**: a mod's own content check, a class exposing
  `static CheckResult Run(ICheckSource, string)`, registers through the same assembly scan as
  the other attributes and runs after the shipped checks in `AssetsFinalize` and `/exmod verify`,
  each isolated so a throw is one reported error.
- **`[ExRecipeProfile]`** beside `[ExConfigRegister]` on a recipe-cost config class: the config
  generator emits the mod's `RecipeProfile` registration from the accessors it already emits.
- `ExBlockDef` gains `GuiTransform`, `GroundTransform` and `FpHandTransform` with the item
  builder's overloads, and `TpHandTransform` gains the ten-double and object overloads that emit
  an origin; the seven-double overload keeps emitting translation, rotation and scale.
- Generator diagnostics: `EXLIB0002` names a mis-shaped `[ExRecipeProfile]` config at the
  attribute (the `#error` stays, so the build cannot be silenced into a dead profile);
  `EXLIB0003` warns when `AssetDomain` is set but no lang file feeds `ExLangKeyGenerator`;
  `EXLIB0004` warns when two lang keys sanitise to one member name.
- `LangCoverageCheck.Run(source, domain, allLocales)`: the harness's `LangCoverage.MissingNames`
  runs the same loop over every locale instead of carrying its own copy.
- `VersionPinTests` binds the `ExpandedLib*` versions in `templates/` and the `exlib` floor in
  Getting-Started to `src/modinfo.json`.

### Changed

- `ExpandedLibModSystem` runs at `ExecuteOrder` 0.06 and `ExModSystem` at an explicit 0.1, so the
  framework's `AssetsFinalize` (its five catalogue loads and the content checks) precedes every
  consumer's by order rather than by the dependency tie-break the Lifecycle page used to assert.
  The module driver stays at 0.03 and definition injection at 0.04.
- The content-check pass runs after exlib's own catalogue loads in `AssetsFinalize`, and its
  errors are logged at Error.
- `DeclareState` is virtual on `ExBlockEntity` and `ExBlockEntityContainer`, as on the other
  state hosts; a subclass with only `[Persist]` members needs no override.
- `JsonMultiblockLayout` no longer keeps every resolved block alive across worlds.
- The wiki parity check in ExpandedLib.Testing also fails a snippet that declares a member
  `virtual` or `override` where the code declares it `abstract`, and examines the containers
  section of the block-entities page.
- The sample mods set `AssetDomain` instead of hand-rolling the asset glob and the lang
  generator's input; Getting-Started and Source-Generators say a mod project sets it to its modid.
- A release's assets include the symbol packages beside the nupkgs.

### Fixed

- A machine station's window is disposed when it closes; a refused open (a duplicate window)
  no longer leaves a dialog the station can never open again, and no longer opens the inventory
  or sends the open packet.
- `IExModule.AssetsLoaded` is documented as running at the host's order, ahead of the JSON patch
  loader at 0.05, so an asset read there sees unpatched JSON; a catalogue read belongs in
  `AssetsFinalize`. The Lifecycle, Modules and Extending-Processes pages say the same, and the
  metal catalogue's patch caveat sits beside the route caveat.

## [0.8.0-preview.1] - 2026-09-07

### Added

- **Modules**, exlib's extension mechanism: `[assembly: ExModule("<id>")]` marks an assembly as a
  module, driven through the lifecycle of the mod named in `Host` (default `exlib`) instead of
  carrying a `ModSystem` of its own, ordered against the rest of its host's modules by `Requires`.
  `ExModules.For(api, host)` discovers and orders a host's modules, keeping only the ones whose
  shipping mod (`Mod`) is enabled; `ExModuleHost` owns one driver instance's entry-point instances
  and runs them, and their assembly's registries, through the same phases and order of operations
  as `ExModSystem` runs for a main assembly. `PatchHarmony` opts a module into Harmony patching
  under its own `<host>.<id>` id. `ExModules.IsLoaded(api, id)` and the `exlib:module:<id>`
  world-config flag let another mod or a JSON patch condition gate on a module the way
  `ExMods`/`exlib:mod:<id>` already do for a mod. `IExDefinitionContributor` runs at
  `AssetsLoaded` 0.04, right before injection, regardless of host order, so a module (or a main
  assembly) can register code-first definitions built from assets that are only readable once
  every mod's `Start` has run - Industry's metal-family emission moved here from its own
  `AssetsLoaded`. `ExpandedLib.Industry` is the first module, shipped inside the exlib mod folder
  (`exlib.industry.dll`); `samples/HelloModule` proves the third-party form, a module shipped as
  its own mod depending on exlib. See the wiki's [Modules](wiki/Modules.md) page.
- `Catalogues/AssetCatalogueLoader.cs` is public. It reads every domain's
  `config/<yours>/*.json` under a path prefix into a typed object and reports what failed to
  parse - the primitive `ContributedCatalogueLoader<TSet, TRegistry>` is built on. Both of those
  were already supported API while the loader under them was not, so a mod could derive the
  contributor base but not read a catalogue of its own.
- `ExBlockNames.AddVariantQualifier(variantGroup, langPrefix)`: the block-name decorator handles
  `material`, `rock` and `brick` itself, and any other variant group is now registered by the mod
  that owns it rather than hardcoded. `ExBlockNames` moved from the family layer to
  `ExpandedLib.Helpers` with it - nothing about it was family-specific except the one clause.
- `Registries/ExModSystem.cs`: an abstract `ModSystem` base that runs `ExConfig.LoadAll`,
  `EntityRegistry.RegisterAll`, `CommandRegistry.RegisterAll` and `PreferenceRegistry.RegisterAll`
  in the right phase and order for you (preferences before commands on the client), with an
  overridable, empty-by-default hook after each; `PatchHarmony` folds `ExHarmony.PatchOnce`/
  `UnpatchAll` in too. `Config/ExConfig.cs`'s `LoadAll(api, assembly)` finds every generated config
  accessor in an assembly by the new `Config/ExConfigAccessorAttribute.cs`, which
  `ExConfigGenerator` now stamps on every accessor it emits. `samples/HelloExpanded`'s mod system
  is now an empty class deriving `ExModSystem`.
- `TestWorld.LoadAssets(modPath, gamePath?)`: drives the game's own `AssetManager` and
  `ModRegistryObjectTypeLoader` against a mod's real assets and compiled classes, registering the
  resulting `Block`/`Item` instances (real, variant-resolved) into the `TestWorld`. Covers JSON and
  code-first mods alike, base `game` domain assets excepted (see
  `docs/internal/research/2026-09-06-asset-loading-spike.md`); one test on the HelloExpanded sample
  in `mods/exlib/tests/Harness/AssetLoadingTests.cs`, wiki section "Real assets" in
  `mods/exlib/wiki/Testing-Harness.md`.
- `exlib-verify` (`infra/tools/ExlibVerify`, packed as the `ExpandedLib.Verify` .NET tool): checks
  a JSON-only mod folder or zip without the game running - every asset under `assets/` parses,
  every `patches/*.json` op applies against its real target (run through the game's own
  `Tavis.JsonPatch` engine), every `config/handbook/*.json` lang key resolves, every recipe
  ingredient/output code resolves against the mod, the game, and any `--mods`. Never a false
  error: a `dependsOn`/`condition` this run cannot evaluate, a `loadFromProperties` variant group
  it cannot expand, or a code in an unloaded domain is reported informationally instead. See
  `mods/exlib/wiki/Checks.md`, "Without the game: exlib-verify".
- `Blocks/ExBlockEntityBehavior.cs` and `Blocks/ExBlockEntityContainer.cs`: the `ExBlockEntity`
  `[Persist]`/`Persisted` convenience for a `BlockEntityBehavior` and a `BlockEntityContainer`
  respectively, for a block entity whose base slot is already spent. `ExpandedLib.Testing.TreeKeys`
  gains `AssertDeclaresBaseKeys`, a guard for a subclass `DeclareState` override that skips its own
  `base.DeclareState(state)` call - a golden alone does not catch it, since `PersistScan`'s
  `[Persist]` scan always contributes its keys regardless of what the override chain does.
- `dotnet new exlib-tests` (`templates/exlib-tests/`, identity `ExpandedLib.Templates.Tests`): a
  headless test project scaffold - one `TestWorld` block test, one code-first-definition golden
  fact, one shipped-JSON-parses fact, all passing vacuously until the mod they're generated
  alongside has content for them to check.
- `.github/workflows/release.yml`: on a `v*` tag, runs the test gate, the Cake `Package` and
  `PackageTesting` tasks, and `dotnet pack` for `ExpandedLib` and `ExpandedLib.Testing`, then
  uploads the mod zips, the dev bundle and both nupkgs as GitHub release assets. `templates/ci/tests.yml`
  joins the existing `templates/ci/smoke.yml` for a third-party repository.
- `ExpandedLib.csproj` and `ExpandedLib.Testing.csproj` are packable: `PackageId`, `Version` read
  from `modinfo.json`, `Authors`, `Description`, `RepositoryUrl`, `PackageReadmeFile`,
  `PackageLicenseExpression`. Nothing is pushed to NuGet.org by this repo yet - see `release.yml`'s
  commented push step.
- `LICENSE`: the repository is MIT licensed. `PackageLicenseExpression` is set to MIT on
  `ExpandedLib`, `ExpandedLib.Testing` and `ExpandedLib.Verify`, and every packaged mod zip and
  the developer bundle now carry a copy as `LICENSE.txt`.
- The testing docs are rewritten as a whole for the current shape (four test projects, the
  template, the release workflow): `docs/internal/testing.md`, the wiki's `Testing-Harness.md` and
  `Testing-API-Reference.md`, and a new source-tree guard, `HarnessSurfaceTests`, that fails when a
  public harness type or a `Testing-API-Reference.md` table entry drifts from the other.
- `exlib.testing`-adjacent internal test seams (not part of the public API - iiex's and siex's own
  suites are the only callers): `DriveProductionTick`/`DriveIdleTick` on
  `BlockEntityProductionMachine`/`BEBehaviorProductionMachine`, `DriveMonitorTick`/
  `ApplyStructureRotation` on `BlockEntityMultiblockStructure`, and `SetNetworkTypeForTest`/
  `ApplyOrientationForTest` on `BlockNetworkNode`, replacing a `ReflectionHelpers` call at each of the
  family's own call sites with a compile-checked one.
- `samples/HelloExpanded`: a buildable, bootable, tested third-party mod using the convenience
  layer end to end (a code-first block, `[Persist]` state, `ExInteraction`/`ExInfo`, a config value,
  a command, two headless tests). The wiki's [Getting Started](wiki/Getting-Started.md) walk is
  rewritten from section 4 onward to read alongside it, copying every snippet from the sample so it
  compiles.
- `exlib.testing` gains `Rigs.MachineRig` (drive one machine to a condition: `RunUntil`, `RunLive`,
  `RunWhile`), `Rigs.RegistryLawScanner` (a law that must hold across every concrete subclass of a
  base type, in the whole loaded assembly closure), `Rigs.ResourceInvariant<TState>` (a randomised-
  operation invariant, reporting the failing sequence and seed), and `Rigs.StaticStateCollection`
  (`EveryCollectionNameHasADefinition` catches a bare xUnit `[Collection("...")]` name with no
  `[CollectionDefinition(...)]`, which otherwise silently stops serializing anything). See
  [Testing Harness](wiki/Testing-Harness.md).
- `exlib.testing` gains six supported doubles wired straight into `TestWorld`, so a first inventory,
  config or logging test needs no NSubstitute knowledge: `Doubles.TestPlayer` (a real hotbar slot
  behind a substituted `IPlayer`/`IServerPlayer`), `Doubles.TestInventory` (a real multi-slot
  `InventoryGeneric`), `Doubles.TestModLoader` (`Api.ModLoader`, with `IsModEnabled` and the
  `IsModLoaded`/`HasMod`/`HasModId` aliases some mods probe by reflection), `Doubles.WorldConfigBag`
  (`World.Config`'s real tree), `Doubles.ModConfigFiles` (real files under a temp directory backing
  `Api.LoadModConfig`/`StoreModConfig`), `Doubles.RecordingLogger` (`Api.Logger`/`World.Logger`,
  queryable as `Entries`/`Errors`/`Warnings` instead of NSubstitute's `Received()`). `TestWorld` gains
  `Player()`, `Log`, `Config`, `Mods`, `ConfigFiles` and is now `IDisposable`. See
  [Testing Harness](wiki/Testing-Harness.md) "Doubles".
- `exlib.testing` gains `Rigs.HarmonyFixture` (applies a mod's Harmony patches once and reverts them
  on dispose, built on `ExHarmony` so the fixture and the library agree on idempotence) and
  `Doubles.TestChannels` (a client/server channel pair that round-trips a packet through the real
  `SerializerUtil` and delivers it synchronously to the other side's handler; `TestWorld.Channels`
  memoises one per name and is what `Api.Network.RegisterChannel`/`ClientApi.Network.RegisterChannel`
  now hand out, so a `ModSystem` that registers a channel needs no test-only wiring). `TestWorld`
  gains `ClientApi` for exercising `StartClientSide`. See [Testing Harness](wiki/Testing-Harness.md)
  "Testing Harmony patches" and "Testing packets".
- `RepoPaths.Register(domain, modFolder)`: a domain whose zip ships from a different mod's folder
  can now be declared instead of hand-edited into the harness; an unregistered domain falls back to
  `mods/<domain>` rather than throwing. `Repo.ReleasedHistory`: the released-code/version/debt
  registry each mod's own test `ModuleInit` now feeds, so the harness itself carries no mod's
  shipping history; `ReleasedCodes`/`ReleasedVersions`/`ReleasedCodeDebt` are unchanged forwarders
  onto it. See [Testing Harness](wiki/Testing-Harness.md) "Repo paths and released-code history".
- `exmod codes <mod>`: regenerates `{Mod}Blocks.g.cs` through the standalone
  `infra/tools/BlockCodeEmitter` console tool - builds the mod, writes the table, rebuilds.
- `exmod smoke [-Version <x.y>] [-Mods <dir>[,<dir>...]] [-Timeout 180] [-KeepData]`: the smoke lane
  - boots the real dedicated server against every built mod (or the given ones), runs
  `/exmod verify`, and fails on a boot timeout, an `[Error]`/`[Fatal]` log line or a non-clean verify
  summary, printing the offending lines. Runs on an unusual fixed port (42499) so it never disturbs a
  game already running on the same machine. CI runs it in its own job after the test job; see
  `templates/ci/smoke.yml` for a mod outside this repo. `exmod provision game -Kind server` on Linux
  and macOS now redirects to `.game/<slug>-server` instead of overwriting a client install left over
  at `.game/<slug>` for another platform, and `-Dest <absolute path>` is used as given instead of
  being joined onto the repo root. See [Testing Harness](wiki/Testing-Harness.md) "The smoke lane".
- `exlib.testing`'s soft untested-public-surface report (`PublicSurfaceTests`) fell from 64 to 42:
  behaviour tests for the command registry and its sub-commands, preferences, recipe/config profiles,
  the right-click-construction wiring, block/item code migrations and removals, the legacy shims, and
  the handbook unit-conversion patch. See [Testing Harness](wiki/Testing-Harness.md) "Examples".

- **Breaking (`exlib.testing`, the dev-only harness bundle): `BlockCodeEmitter` no longer writes
  from inside a test run.** `EXLIB_WRITE_BLOCKCODES=1 dotnet test <project>` is gone; regenerate a
  mod's `{Mod}Blocks.g.cs` with `exmod codes <mod>` instead. `CheckOrWrite` only compares now.

- `ExpandedLib.Testing.TreeKeys`: golden-checks a block entity's `ToTreeAttributes` key set, the
  save-format proof behind converting a hand-written pair to `[Persist]`/`Persisted` (see
  [Block Entities](wiki/Block-Entities.md) section Converting a hand-written pair).
- `ExpandedLib.Checks`: the seven content guards that used to run only in the xUnit harness
  (dangling recipe/multiblock codes, missing lang coverage, pinned network nodes, a network node or
  membership missing part of its contract, a base-code prefix collision), now runnable against the
  live game through `ExlibChecks.All(ICoreAPI)`/`AssetCheckSource`, or against a custom
  `ICheckSource`. `ExpandedLibModSystem.AssetsFinalize` runs them after the catalogues load and logs
  the results (`ExlibConfig.RunChecksOnLoad`, default on); `/exmod verify [mod]` runs them on
  demand. See [Checks](wiki/Checks.md).
- `IExConfigAccess` gains `ExportJson`/`ImportJson`, and `ExConfigSyncModSystem` carries every
  `Manageable` config's live values from the host to each joining client and after a live
  `/exmod config set`, so a client's display, handbook and predictions agree with the server's
  tunables instead of its own local file. An import never writes to the client's config file. See
  [Config-System](wiki/Config-System.md) "What the client sees".
- `Registries.ExMods`: `IsLoaded`, `Version`, `AtLeast` (game-standard semver compare) and
  `WhenLoaded` for reacting to another mod being installed, plus `FlagKey(modId)` - the
  `"exlib:mod:<modid>"` world-config flag `ExModsModSystem` sets for every enabled mod, so a JSON
  patch's `condition` can gate on another mod with no C# code. `Registries.ExHarmony`:
  `PatchOnce(mod, assembly)` applies an assembly's uncategorised `[HarmonyPatch]` classes once per
  process, `PatchCategoryWhenLoaded` applies a `[HarmonyPatchCategory]` group only when a required
  mod is loaded, and `UnpatchAll(mod)` tears down both. Replaces the copied Harmony bootstrap in
  exlib, iiex and siex. See [Registries](wiki/Registries.md) "Other mods" and "Harmony".
- `BlockEntityProductionMachine`, `BlockEntityMultiblockStructure`, `BlockEntityNetworkNode` and
  `BlockEntityMachineStation` each gain the `Persisted`/`DeclareState` pair `ExBlockEntity` already
  had, layered on top of whatever keys they already write by hand - a machine, multiblock, network
  node or station now declares extra saved fields the same way. `ExBlockState` gains `Tree(key,
  write, read)` for a value that manages its own multi-attribute or nested-tree serialization (a
  `MoltenCharge`, for instance) against the same tree every other field writes into.
- `[Persist]` (`ExpandedLib.Blocks.PersistAttribute`): mark a field or auto-property of a block
  entity and it is saved with no `DeclareState` entry at all. Supports `bool`, `int`, `long`,
  `float`, `double`, `string`, an enum (stored as its underlying `int`), `BlockPos`, `ItemStack`,
  and `IPersistable` - a value type that writes itself into a nested tree. `Legacy` names an older
  key, read only when the new one is absent and never written back. See
  [Block-Entities](wiki/Block-Entities.md).
- `ExRightClickConstructable` publishes `IProductionReadiness`: `IsReadyToProduce` is `IsComplete`
  and `StopsProductionWhenNotReady` is `true`, so a machine that carries the behaviour and hosts a
  production tick waits for construction with no gate to write by hand. `GatesProduction`
  (JSON `gatesProduction`, default `true`) opts a machine that must keep ticking while unfinished
  out of the gate; the definition builder's `Construction(...)` DSL gains a matching
  `GatesProduction(bool)` step. See [Construction](wiki/Construction.md) "Construction gates
  production".

- Every catalogue loader's `Load(ICoreAPI)` (metals, liquids, material roles, process routes,
  process jobs, bay occupancy) now returns a `Catalogues.CatalogueLoadReport`: files read,
  entries accepted, and the errors, each naming its asset. `AssetsFinalize` logs one summary
  line per catalogue plus one `Error` line per failure, instead of the bare per-error loop it
  had before. See [Extending-Processes](wiki/Extending-Processes.md) "What the log tells you".
- Every catalogue registry exposes a static `Contributors` (`Catalogues.CatalogueContributors`):
  register a code contribution once from `Start` and it is re-applied after every JSON read, so
  it survives the clear that precedes each `AssetsFinalize`. `MaterialRoleRegistry.RegisterContributor`
  /`ClearContributors` now forward to it. See [Extending-Processes](wiki/Extending-Processes.md)
  "From C#, and surviving the next load".
- `Definitions.KnownRootKeys`: the top-level keys the game's object loader reads for a block or
  item type, taken by reflection from the loader's own types. `ExDefinitionModSystem` now logs a
  Warning for every registered def's root key that is not one of them, naming the def and the key,
  instead of writing a mistyped key into the JSON with nothing to say it is never read.
- `MultiblockLayoutBuilder.Core(char)` marks the anchor glyph; `Build()` then throws naming the
  layout, the declared `Origin` and where the anchor actually landed when `Origin` is not its
  negation, instead of building a structure silently offset from the block the player placed.
  Optional - a layout that never calls `Core` is unchecked, as before.
- `ExDefinitions` gains a static `Logger`; re-registering an asset location from a different
  assembly than last time now logs a Notification naming the location and both assemblies, instead
  of replacing silently.
- `StructureFillers.CanPlace`/`PlaceFillers`/`RemoveFillers` log an Error, once per process, naming
  `FillerCode` when it fails to resolve to a registered block, instead of quietly refusing to place
  or remove anything.
- `EntityRegistry`'s cross-mod `Class<T>()`/`Behavior<T>()` domain fallback (an assembly with no
  `[assembly: ExDomain]` that was never registered) now logs a Warning naming the assembly, instead
  of silently resolving into the caller's own domain.
- `Structures.CellGrid`/`GridPlane`/`GridOptions` and `Structures.SymbolLegend<T>`: the grid-and-legend
  core the multiblock, filler and scene-diagram ASCII DSLs now all draw over. `MultiblockLayoutBuilder`
  gains `Slice(int x, string grid)` and `Face(int z, string grid)`, matching the elevation grids the
  filler layout already had; a layout may mix `Layer`/`Slice`/`Face` freely. See
  [Multiblock-Structures](wiki/Multiblock-Structures.md) "One grid, three uses".
- `exlib.testing` gains `Checks.LayoutTable.From(ExBlockDef)`/`.Rotated(def, angle)`, reading a
  code-first multiblock layout's emitted table back into a per-cell block code, and `Scenes.SceneGrid`,
  the grid-core derivation `SceneDiagram` now forwards to.
- A JSON-only megablock, no C# required: `BlockFilledMegastructure` is now registered as
  `ExFilledMegastructure` (previously an abstract base only), and `Structures.BlockEntityMultiblock`
  (registered `ExMultiblock`) is a concrete `BlockEntityMultiblockStructure` reading orientation from
  the block's own `side`/`orientation` variant and its incomplete/complete messages from
  `<domain>:multiblock-<blockpath>-incomplete`/`-complete`, falling back to the new
  `exlib:multiblock-incomplete`/`-complete` lang keys. `Structures.JsonMultiblockLayout` resolves a
  block's `attributes.multiblockLayout` ASCII grid - the JSON twin of `MultiblockLayoutBuilder` - into
  the same `multiblockStructure` and, absent an explicit `fillerOffsets`, the same derived footprint a
  code-first definition would emit. See [Multiblock-Structures](wiki/Multiblock-Structures.md)
  "From JSON only".
- `ExItemDef` gains every `ExBlockDef` method whose JSON key also exists on an itemtype:
  `Behavior`/`Behavior(name, props)`/`Behavior<T>()`, `Handbook`/`HandbookExclude`, `SkipVariants`,
  `ShapeByType`, `TextureByType`, `AttributeByType`, `RootKeyByType`/`RawByType`, the codeless
  `VariantGroupFromProperties(path)` overload, and positional `GuiTransform`/`FpHandTransform`/
  `TpHandTransform`/`GroundTransform` overloads taking translation, rotation, origin and scale
  directly. `ExBlockDef.RenderPass`/`DrawType` also take `EnumChunkRenderPass`/`EnumDrawType`
  directly, and `FaceCullMode` takes `EnumFaceCullMode` - all three write the same string the
  existing string overload does. See [Code-First-Definitions](wiki/Code-First-Definitions.md).
- `Registries.ReflectionScan` gains `GetCandidateTypes(IEnumerable<Assembly>)` (a deterministic,
  cross-assembly candidate scan) and `ForEachAttributed<TAttr, TInstance>` (the shared
  find-attribute/activate/register loop); `CommandRegistry`, `PreferenceRegistry` and
  `BlockMigrationModSystem`'s discovery now route through them instead of each keeping its own copy.
- `Helpers.ExOrientation.SegmentedCode`: splits a block code's path on `-` so a caller can index,
  rewrite and rejoin one dash-segment at a time. `MultiblockLayoutBuilder`'s orientation-segment scan
  and `MultiblockFacings`' rotation now share it.
- `Helpers.ExMeshCache` gains `GetOrCreateRef`/`DisposeGroup` for a cache of uploaded GPU
  `MultiTextureMeshRef`s grouped for disposal together, and `Helpers.ExHighlightSlots.Reserve(key)`
  hands out a stable, distinct `world.HighlightBlocks` slot id per key instead of a hand-picked
  literal.
- `Registries.RegistrySubCommand<T>`: derive once for a `/exmod <name>` sub-command over a keyed
  registry (list every code, show one, hand the rest to your own `Set`). `ConfigSubCommand` and
  `RecipesSubCommand` now derive from it instead of each keeping its own list/show/set command
  loop. See [Commands](wiki/Commands.md) "Your own /exmod sub-command for a registry".
- `Catalogues.ContributedCatalogueLoader<TSet, TRegistry>`: derive once for a hand-parsed JSON
  catalogue with C# contributors (one asset path, an unknown-key audit, a merge that reports its
  clashes, contributors re-run after every reload). `ProcessRouteLoader`, `ProcessJobLoader` and
  `BayOccupancyLoader` are now this base with their own schema; each file is parsed exactly once
  (the report used to parse twice, once to count and once to merge) and a clash is always named
  after the file it actually came from, never the family/machine/store name a mismatched count used
  to fall back to once any earlier file in the batch failed to parse. See
  [Extending-Processes](wiki/Extending-Processes.md) "Adding a catalogue of your own".
- `docs/design/conventions.md` "Catalogue registry verbs": the naming law every catalogue registry
  follows (`Register`/`Contribute`/`Load`/`Clear`/`Contributors`), guarded by
  `CatalogueNamingTests`.
- `ExBlockAccess`: `BlockEntity<T>`/`TryGetBlockEntity<T>` for the `GetBlockEntity(pos) is X be`
  null-guard every machine wrote by hand, plus `Neighbour<T>`/`Neighbours<T>` for the one-step and
  around-a-position walks. See [Helpers-and-Renderers](wiki/Helpers-and-Renderers.md) "Finding
  block entities".
- `ExSide`: `IsServer`/`IsClient` over `ICoreAPI` and `IWorldAccessor`, for the
  `Api.Side == EnumAppSide.X` check every machine wrote by hand. See
  [Helpers-and-Renderers](wiki/Helpers-and-Renderers.md) "Which side".
- `ExInteraction.Of`/`Interaction`: reads what a click carried - held stack, tool, sneak, clicked
  face, side - without deciding which side acts on it. See
  [Helpers-and-Renderers](wiki/Helpers-and-Renderers.md) "Reading a click".
- `ExInfo`: `Lang`/`LangIf`/`Measure` extension methods on `StringBuilder` for a `GetBlockInfo`
  body's `Lang.Get` lines, including one that folds a value through `ExMeasure` for both display
  systems. See [Helpers-and-Renderers](wiki/Helpers-and-Renderers.md) "Block info lines".

### Changed

- The `ExpandedLib` package now carries the config and lang source generators (packed as analyzers
  under `analyzers/dotnet/cs/`) and the MSBuild plumbing behind `GamePath` resolution, provisioning,
  asset globs and version stamping (packed under `build/`), so a consumer references one package and
  needs no props of its own beyond a `TargetFramework`. Package versions for `ExpandedLib`,
  `ExpandedLib.Industry` and `ExpandedLib.Testing` are central, in `Directory.Packages.props` at the
  repo root, read once from `modinfo.json`.
- The framework no longer names its consumers' test assemblies: `InternalsVisibleTo` on `exlib.dll`
  grants only `ExpandedLib.Tests` and `ExpandedLib.Testing`. The internal seams `IronIndustryExpanded.Tests`
  and `SteelIndustryExpanded.Tests` reached directly now go through harness hooks
  (`MachineTestHooks`, `StructureTestHooks`, `NetworkNodeTestHooks` - see
  [Testing API Reference](wiki/Testing-API-Reference.md)) instead.
- **Breaking: `ExpandedLib.Industry` is its own assembly and its own NuGet package.** The
  family's content layer - pipes, molten metal, mechanical power, metals, heat - now builds as
  `exlib.industry.dll` from `mods/exlib/industry/`, and ships beside `exlib.dll` inside the same
  exlib mod folder, so nothing changes for a player: one mod, one modinfo, one download. A mod
  that uses those types adds a reference to `ExpandedLib.Industry` alongside `ExpandedLib`; no
  namespace, type name or registered class key moved, so a save and a shipped blocktype JSON are
  unaffected. The framework assembly no longer references the domain layer in either direction,
  which the compiler now enforces and `IndustryBoundaryTests` proves.
- The metal catalogue and the generated metal item family are loaded by the domain layer's own
  `IndustryModule` rather than by exlib's mod systems calling into it, through the new companion
  assembly mechanism below. Its driver runs at ExecuteOrder 0.03, under `ExDefinitionModSystem`'s
  0.04 so the emitted items are registered before that system injects them, and under
  `ExpandedLibModSystem`'s default 0.1 so metals still load before liquids and material roles.
- `scripts/exmod.ps1` is split from one 900-line file into a dispatcher plus one file per
  lifecycle stage under `scripts/exmod/` (`provision.ps1`, `src.ps1`, `run.ps1`, `dist.ps1`,
  `windows.ps1`); each command registers itself next to its own implementation, so `exmod`
  prints a grouped command list and `exmod help <command>` prints one command in detail.
  `scripts/exmod.sh` is unchanged.
- **Breaking: construction now gates production by default.** A machine whose blocktype carries
  `ExRightClickConstructable` and hosts a production tick used to tick through its own unfinished
  construction unless it named the gate itself; the behaviour's new `IProductionReadiness` answer
  now waits for it on every such machine. A machine that must keep ticking while unfinished sets
  `gatesProduction: false` in its `entityBehaviors` properties (or `.GatesProduction(false)` in the
  `Construction(...)` builder).
- `FillerLayoutBuilder` no longer refuses a footprint that mixes `Layer`/`Slice`/`Face` grids; the
  grid core tracks every drawn cell regardless of which call drew it, so mixing is simply supported.
- **Breaking: `ExBlockDef.Raw`/`RawByType` and `ExItemDef.Raw` are renamed `RootKey`/`RootKeyByType`.**
  The old names are kept as `[Obsolete]` forwarders for one release (see
  [Supported API](wiki/Supported-API.md) "Obsolete members"). `Raw` writes a top-level key the
  object loader reads only when it is a real blocktype/itemtype key; the new name says so.
- **Breaking: `ExLiquids.Load(ICoreAPI)` moves to `LiquidCatalogueLoader.Load(ICoreAPI)`.** A
  registry does not read assets under the catalogue naming law; `ExLiquids.Load` is kept as an
  `[Obsolete]` forwarder for one release (see [Supported API](wiki/Supported-API.md) "Obsolete
  members"). `ProcessRouteRegistry` now stores its families in an `ExKeyedRegistry<ProcessRoute>`
  instead of a hand-rolled dictionary, with no visible change; `ProcessJobRegistry`,
  `BayOccupancyRegistry` and `MaterialRoleRegistry` keep their own dictionaries because each key
  holds a list of entries, which `ExKeyedRegistry<T>`'s one-value-per-key shape does not fit.

- **Breaking: an unrecognised JSON key is now a load error, not a silently dropped field.**
  Every catalogue asset (`config/metals/*.json`, `config/liquids.json`,
  `config/materialroles.json`, `config/processroutes/*.json`, `config/processjobs/*.json`,
  `config/bayoccupancy/*.json`) is bound strictly: a misspelt or retired key fails that one
  file, named with the file and the key, rather than loading with the field quietly ignored.
  Every warning and error also now names the asset it came from.
- **Breaking: the family half of exlib moved to `ExpandedLib.Industry.*`.** Pipe, molten and
  mechanical-power networks, the metal, heat and molten-material catalogues, and their shared
  helpers now live under `ExpandedLib.Industry.Pipes`, `.Molten`, `.MechanicalPower`, `.Metals`,
  `.Heat`, `.Helpers` and `.Materials`. Type names and registered codes are unchanged - only the
  namespace moved - so a `using` fix is the whole cost of the update. `ExpandedLib.Industry.*` is
  public and reusable but carries no stability promise: it is the family's content layer, not
  the framework contract.
- `CellRole` is now a string-keyed `readonly record struct` (`CellRole.Of(key)`) instead of an
  exlib-declared enum; a machine's roles are declared by the mod that owns it (see iiex's
  `FurnaceCellRoles`). exlib itself declares no roles.
- **Breaking: `mods/exlib/src` is reorganised so one top-level folder is one namespace** (see
  [Supported-API](wiki/Supported-API.md)). Type names, members and registered codes are unchanged - only folders,
  namespaces and `using`s moved:
  `ExpandedLib.Registries.{Entities,Commands,Preferences,Recipes}` and `ExpandedLib.{Commands,Preferences}`
  -> `ExpandedLib.Registries`; `ExpandedLib.Registries.Config` -> `ExpandedLib.Config`;
  `ExpandedLib.{Processes,Materials,Fluids,Storage}` and the catalogue loader/report classes that
  stayed in `ExpandedLib.Registries` -> `ExpandedLib.Catalogues`;
  `ExpandedLib.Blocks.{Behaviors,Construction}` -> `ExpandedLib.Blocks`;
  `ExpandedLib.Blocks.{Migrations,Healing}` -> `ExpandedLib.Migrations`;
  `ExpandedLib.Blocks.Structures` -> `ExpandedLib.Structures`;
  `ExpandedLib.Blocks.Machines` -> `ExpandedLib.Machines`;
  `ExpandedLib.Blocks.Networks` -> `ExpandedLib.Networks`; `ExpandedLib.Renderers` and
  `ExpandedLib.Patches` -> `ExpandedLib.Helpers`.
- **Breaking (`exlib.testing`, the dev-only harness bundle): `ExpandedLib.Testing.Doubles` is
  folded into `ExpandedLib.Testing`.** The test doubles (`StubNetwork`, `TestNetworkBlock`,
  `CapturingNode`, `SeverableNode` and the rest) move from `Doubles/` namespace into the harness's
  single namespace; the folder stays, only the `using` goes. `using ExpandedLib.Testing;` is the
  whole cost of the update.
- `MetalRegistry.DefaultRecoveryFallback` replaces the removed `ExlibConfig.MetalRecoveryFallback`:
  the drop-item fallback for an unresolved molten solid drop is content knowledge, not a
  framework default, so a dependent mod now owns its own fallback (iiex's `IiexConfig`).
- The published API boundary is enforced: every public type of `exlib.dll` outside
  `ExpandedLib.Industry` is now either listed on the new [Supported
  API](wiki/Supported-API.md) page or marked `[EditorBrowsable(EditorBrowsableState.Never)]`
  (public because the engine instantiates it by reflection, not because a mod should call it).
  A guard test keeps the two in step. Going forward, a public member on the supported surface is
  removed only after one full release spent marked `[Obsolete]` naming its replacement.
- `AssetCatalogueLoader`, `ExConfigFiles`, `ExDefinitionOrigin`, `ExJson`, `ExPreferencesConfig`,
  `ExSyntheticAsset`, `FillerSlab` and `NetworkHighlightRequest` are `internal` on the framework
  surface this page covers.
- A tuned `MetalRecoveryFallback` under the `exlib` section of `ex_values.json` is not carried into
  the new `iiex` key - the field moved mods, not just section, so it must be set again there.
- `ExpandedLibModSystem`, `ExDefinitionModSystem`, `ChunkColumnSweeperModSystem`,
  `NetworkHighlightModSystem`, `ExmodCommand`, `ConfigSubCommand`, `HealSubCommand`,
  `MeasureSubCommand`, `NetworkSubCommand`, `RecipesSubCommand`, `HandbookUnitPatch`,
  `ExlibConfig`, `MeasurePreference` and the generated `ExlibBlocks` / `Structurefiller` types
  are marked `[EditorBrowsable(EditorBrowsableState.Never)]`: public because the engine has to
  see them, not part of the supported surface.
- New wiki pages: [Supported API](wiki/Supported-API.md) (the published boundary),
  [Code-First Definitions](wiki/Code-First-Definitions.md) and [Lifecycle](wiki/Lifecycle.md).

### Fixed

- `exlib-verify` reported a patch aimed at a code-first definition as a missing target. exlib
  injects one synthetic blocktype/item/recipe asset per definition before the patch loader runs,
  so those files exist in a running game and never on disk - siex's iiex refractory-pipe compat
  patch alone produced 27 errors for patches that apply correctly. A target missing from a domain
  whose mod ships an assembly is now an informational finding naming why it cannot be checked
  headlessly; a target missing from a JSON-only domain is still an error.
- **Breaking: `AssetCheckSource.Domains` now covers only exlib and the mods that depend on it.**
  It used to answer every loaded mod, vanilla's own `game`/`survival`/`creative` included, whose own
  incomplete non-English locales alone produced on the order of 164,000 findings on a full-tree
  smoke run. `/exmod verify <domain>` still checks any domain named explicitly, in or out of scope.
- **Breaking: `LangCoverageCheck` now guards the `en` locale only.** An unresolved `en` key is
  what renders raw on screen; a gap in some other shipped locale falls back to English instead, and
  tracking parity across a mod's other locales moved to `ExpandedLib.Testing.LangCoverage` and each
  mod's own `LangParityTests` (a repository-time concern the running game never needs to fail over).
- `MultiblockCodesCheck` matches a layout's wanted code against the registry segment by `-`
  rather than only trimming a trailing `*`, so a wildcard in the middle of a reference
  (`furnace-blastcore-*-n`, any tier) or more than one in one reference
  (`furnace-firebox-*-*`) resolves against the concrete variant it means instead of reporting a
  false dangling code.
- `ExBlockDef.MineTool`/`ExItemDef.MineTool` are now a no-op, `[Obsolete]`: `mineTool` was never a
  key the loader reads, and the mining-tool preference the callers wanted is already carried by
  `Material` (the per-material mining-speed table) and `MiningTier`; the three iiex call sites and
  the sample drop the dead call. `HandbookExclude` now sets `attributes.handbook.exclude`, matching
  the handbook system's own read, instead of a top-level `handbook` key nothing reads. Two dead
  `RootKey("temperatureDamage", ...)` calls on the wrought-ball and stock items are removed for the
  same reason - no vanilla key by that name exists. Found by the sample's smoke run and fixed as
  Task E2's boundary re-check.
- `KnownRootKeys` walked only public instance members, missing several loader fields the vanilla
  types declare `private` with a `[JsonProperty]` (`CollisionBox`/`SelectionBox`, the deprecated
  `heldTpIdleAnimation`); it now walks every type in the hierarchy with `DeclaredOnly` to see them
  too. The known-key audit also stopped flagging any `*ByType` root key as unknown - vanilla's own
  loader (`RegistryObjectType.solveByType`) resolves that suffix generically for any field name
  before binding, so the un-suffixed name need not itself be a member KnownRootKeys can see. Between
  the two, the smoke lane's `root key '...' is not a ... key the game reads` warnings drop from
  several hundred to zero.

### Repository

- exlib is now its own repository, `ringavirda/exlib`, extracted with full history from the
  `modding-vsexpanded` monorepo and flattened to the root (`src/`, `industry/`, `testing/`,
  `generators/`, `tests/`, `build/`, `assets/`, `wiki/`, `docs/` beside it; `samples/` and
  `templates/exlib-tests/` unchanged). The family mods (iiex, siex) stay in `modding-vsexpanded`,
  now `exmods`, and reference this repository by NuGet package or, inside a workspace checking out
  both, by project.

## [0.7.3] - 2026-08-13

Six public subsystems landed between 0.7.0 and 0.7.2 without a changelog entry; they are
recorded here together with 0.7.3's own packaging work.

### Added

- **Code-first definitions** (`ExBlockDef` / `ExItemDef` / `ExRecipeDef`). Blocks, items
  and recipes are authored in C# and injected as synthetic assets at `ExecuteOrder 0.04` -
  above the base index, below the JSON patch loader (0.05) and the object loader (0.2) - so
  vanilla variant expansion, the atlas, block-id assignment and other mods' JSON patches all
  still apply. Fluent builders with derived codes, an ASCII multiblock layout DSL validated
  at load, and type-safe class binding.
- **Process extension contract** (`StageLadderRegistry`, `ProcessJobRegistry`, `SpecSchema`,
  `ProcessExtensions`, `ItemDie`). Merged catalogues read from `config/stageladders/*.json`
  and `config/processjobs/*.json`, load-order-independent, with a versioned spec format:
  an absent `schema` reads as 1, an older one falls back, and a **newer one is refused** with
  an error naming both versions.
- **Metal, material-role, liquid and heat catalogues** (`MetalRegistry`, `MaterialRoleRegistry`,
  `ExLiquids`, `HeatBalance`), each backed by a JSON catalogue a dependent mod contributes to.
- **XML documentation now ships** (`exlib.xml`, beside the dll in every zip), so a consumer
  gets IntelliSense over the public surface instead of bare signatures.
- **Source generators are distributed** in the `exlib-testing` bundle under `analyzers/`.
  The config-accessor recipe in the wiki previously could not compile outside this repository.
- **`[assembly: ExDomain]`** declares the domain an assembly's registered classes are keyed
  under, so `Class<T>()` / `Behavior<T>()` resolve correctly across assemblies.
- **`[ExDefDomain]`** lets one assembly emit definitions into more than one domain.
- **`BlockPipe.Tier`** - a pipe's family, read from its `tier` variant, with
  `PlatedTier` / `CastTier` / `RolledTier` naming the three this project ships. A pipe that
  declares no tier takes the default rating, throughput and joint, which is what every
  fitting does.

### Changed

- **Breaking: a pipe's tier is a variant, not its domain.** `RegisterBurst`,
  `RegisterThroughput` and `RegisterJoint` are keyed on the tier name rather than the mod id,
  and `BlockPipe.Segments` takes the tier as a second argument
  (`Segments(domain, tier)`; pass `null` for an untiered family). A mod may now ship several
  tiers under one domain, which one domain per tier made impossible. Callers registering with
  `Mod.Info.ModID` must pass their tier name instead - the registration is otherwise silently
  unused and every segment falls back to the defaults.
- **Breaking: `BlockPipePassthrough.Passthroughs` takes the tier too**
  (`Passthroughs(domain, tier)`, `null` for an untiered family). Two tiers shipping a passthrough
  apiece carried one code between them, so under a single domain the later registration replaced
  the earlier with no error; the tier is what keeps both. The sheet texture is now selected by tier
  rather than by domain.
- **Assembly identity is real.** Every release previously shipped `AssemblyVersion` and
  `FileVersion` `1.0.0.0`; both are now read from the mod's own `modinfo.json`.
  `AssemblyVersion` stays `major.minor.0.0` so a patch does not break a dependent's binding.
- **Type-safe class binding works across assemblies.** `EntityRegistry.KeyFor` resolves the
  domain from the *type's* assembly rather than the caller's. Naming a class from a dependency
  previously produced a key nobody had registered - which compiles, fails at world load, and on
  the block half is not logged.

### Fixed

- **An unregistered network type no longer takes a world down.** `AddNode` runs inside chunk
  load; a mistyped `networkType` threw out of it. It now logs an error naming the block, the
  position, the requested type and the registered types, and adds no node.
- **The test harness runs outside this repository.** Its path helpers probed upward for a file
  literally named `VintageStory.sln` and threw everywhere else, which disabled the goldens, the
  block-code table and the handbook sync for any outside consumer. Any `.sln`/`.slnx`/`.git`
  now marks a root, overridable with `EXLIB_REPO_ROOT`.
- Nineteen XML doc references that pointed at nothing, surfaced by enabling the doc file.

## [0.7.0] - 2026-06-21

### Added

- **Orphaned block-entity healer.** A server-side system that recreates a block
  entity when a block is left in the world without one - e.g. a block entity
  discarded on chunk load (a load exception) or lost to a server desync, which
  otherwise leaves an inert, often unbreakable block. It runs automatically as
  chunks load (and once over already-loaded chunks at startup), scoped to block
  entities registered through the mod's attribute system so vanilla/other-mod
  entities are never touched.
- **`/exmod heal` command.** Sweeps the loaded chunks and recreates orphaned block
  entities on demand, for an operator who does not want to wait for the automatic
  on-load pass. Server-side, gated behind the `/exmod` root's `controlserver`.
- **Config framework.** A generic, versioned per-mod config store with
  source-generated value accessors, version-reset migrations, and legacy file-name
  renaming. Values can be marked manageable and edited live via
  `/exmod config <mod> [value] [new]` - applied immediately, no world reload.
- **Min/max range gates** on config values: out-of-range edits are rejected with a
  clear message.
- **Recipe-cost profiles.** A per-mod catalogue framework that rebalances grid and
  right-click-construction ingredient quantities, switchable with
  `/exmod recipes <mod> <level>`.
- **Content-gating helper** (`ExContentGate`) for hiding a block/item from creative
  and the handbook and removing its recipes - the framework behind smex's mold
  toggle.
- **Command framework.** Attribute-driven `[CommandRegister]` / `[SubCommandRegister]`
  registration under a shared `/exmod` (server) and `.exmod` (client) root, so
  dependent mods hang their own sub-commands off one root.
- **Production-machine base** (`BlockEntityProductionMachine`) and machine-port
  helpers, shared by engines, furnaces, converters and sub-machines.
- **Legacy support framework.** Shims and polyfills that let the family build and run
  against Vintage Story 1.21 and 1.20 alongside 1.22.
- **Russian and Ukrainian** translations.

### Changed

- **Internal reorganization** into `Blocks/{Networks,Structures,Machines,Migrations,Construction,Healing}`,
  `Registries/{Entities,Commands,Config,Preferences,Recipes}`, `Helpers`,
  `Renderers` and `Legacy`.
- **Registration attributes split.** The single `[EntityRegister]` became
  kind-specific `[BlockRegister]`, `[ItemRegister]`, `[BlockEntityRegister]`,
  `[BlockBehaviorRegister]`, `[BlockEntityBehaviorRegister]` and
  `[CollectibleBehaviorRegister]`, each validating that the class derives from the
  expected base type.
- **Right-click-construction salvage:** the ratio of materials dropped when a
  partially-built or finished structure is broken is now configurable.
- **Multiblock structures read live config changes** without a world reload.

### Fixed

- Right-click-constructable blocks ignored their last construction stage when
  computing dropped materials.
- Non-pipe network blocks could incorrectly burst.
- Block display-name ordering and assorted localization issues.
- `/exmod config` value display formatting.

## [0.6.0] - 2026-06-16

### Added

- **Command framework.** A shared `/exmod` (server) and `.exmod` (client) command
  root, with a server-side version and privilege handling, so dependent mods hang
  their sub-commands off one root.
- **Measurement helpers** (metric/imperial) and a **per-player preference registry**,
  with a handbook patch that converts displayed measurements to the player's units.
- **Network-highlight** subcommand and a **base surface renderer**.
- **Source generators** that bake block/item JSON attributes into generated class
  members.
- **Config migrations** from older versions.

### Changed

- The **structure filler** mirrors the principal block's block-info.

## [0.5.1] - 2026-06-14

### Changed

- The **migration system** now also covers items held in inventories, not just placed
  blocks.

### Fixed

- **Right-click-constructable** wildcard handling and the names shown for missing
  materials.

## [0.5.0] - 2026-06-13

The first standalone release of the shared library, extracted from Steelmaking
Expanded (internal `0.1.0` groundwork promoted to `0.5.0`).

### Added

- **Block-network framework** (nodes, connectors, graph) backing gas pipes and molten
  canals.
- **Multiblock structure framework** with right-click construction.
- **Attribute-driven registration** for blocks, items and behaviors.
- **World-migration system** for updating old blocks.
- Shared **particle, sound and orientation** catalogues and helpers.
