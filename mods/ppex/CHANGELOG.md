# Changelog - Pipes and Power Expanded (`ppex`)

All notable changes to this mod are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/), and the project follows
[Semantic Versioning](https://semver.org/). For changes before this file existed,
see the git history.

## [0.7.2] - 2027-01-01

Requires Expanded Library 0.10.0: update the two together. This version does not load on an older exlib, while
exlib 0.10.0 also runs ppex 0.7.1 and smex 0.10.1. If you play with Steelmaking Expanded, update it to 0.10.2 at
the same time: it needs this version, and the furnace, stove and converter blocks of 0.10.1 still shut a pipe
end. Make a copy of the world before updating.

**Do not add Iron Industry Expanded (`iiex`) to a world with ppex or smex.** It closes both mods there. What is
built keeps working, but nothing new can be built from them and their blocks drop none of their own items when
broken. Every ppex and smex item is deleted: from a player's inventories when they join, from chests, tool
racks, ground storage and other containers as their chunks load, and from the ground. What lies inside a ppex
or smex block stays, and the metal in a smex mold or barrel is given back as ingots and bits. Taking iiex out
again opens the two mods, but the items do not come back.

This version is for game 1.22 only. The last builds for 1.20 and 1.21 are those of 0.7.1.

### Changed

- **Pressures are shown above the outside air.** Every reading is one atmosphere lower than before: an
  iron pipe bursts at 4 atm and a steel one at 9, and a Watt engine runs on 1 to 3. Pipes and machines
  fail at the same points as they did, and the handbook gives the new figures.
- **An open pipe end empties the run.** Gas escapes faster the higher the pressure, and a run nothing
  feeds loses all its gas. It used to stop at a full run at rest.
- **Grass, snow, water or a torch no longer shuts a pipe end.** Only a block with a full solid face
  toward the pipe does, or a machine, or the port of a valve. A line that ended in anything else starts
  to leak: cap it with a solid block.
- **A pressure valve's gate stops one step under the burst of its metal, and has one step below the outside air.**
  At the burst it never opened. The step below 0 atm reads `Gate: open` and lets everything through. A gate
  saved at the burst or between the two steps keeps its setting until it is turned.
- **A valve no longer opens between water and gas.** It stays shut and says so; opening it destroyed the
  smaller content.

### Fixed

- **A padlock now keeps a stranger off your valves.** Anyone could turn a padlocked valve, or change the
  pressure set on a padlocked pressure valve.
- **A steam engine no longer stops and starts while its boiler holds enough pressure.** An engine's own steam lowers
  the pressure in its main a little, and sometimes that dip was counted against it, so it could stop although the
  boiler still gave the 1 atm a Watt engine needs, and start again a second later. Now an engine is judged by the
  pressure the boiler brings the main to. It still needs its full pressure to start, but once it runs, it goes on
  until the boiler falls below that by the little the engine's own steam takes off the main. A second engine on the
  same main or a long pipe to the boiler no longer changes this, and an engine still stops within seconds when its
  main is opened to air.
- **With Iron Industry Expanded installed, the metal in an old Steelmaking Expanded mold or barrel is not lost.**
  When the mold or barrel is taken away, you get its metal as ingots and bits in the same place, or on the ground if
  there is no room.
- **A reinforced machine or pipe stays whole until it really breaks.** When someone mines a block you have
  reinforced with the plumb and square, only the reinforcement should wear down. The block did stay, but the first
  try already cut a pipe or valve off from its line, and a boiler, engine or pump lost its unseen solid cells, so
  you could walk through it. Now nothing changes until the reinforcement is gone. If your machine has already lost
  its solid cells, you need to take it down and build it again.
- **You can reinforce a finished boiler, engine or mechanical fluid pump with a plain right click.** With the plumb and
  square in hand nothing happened, because the machine took the click, and a broken engine asked for a wrench instead.
  It only worked with Shift held. While a machine is still being built, a right click goes on building it as before.
- **A boiler, engine or pump blown up leaves no unseen solid cells behind.**
- **A pressure valve shows what it lets through.** The line never reached the player, and called water gas.
- The handbook names the key that lowers a pressure valve's gate, Shift.
- **The handbook puts the Watt engine's pressure valve on a branch of its steam line.** It used to say between
  the boiler and the engine, where the valve lets the engine's side climb toward the boiler's pressure and the
  engine can burst. If you built it that way, move the valve to a T-junction with its far side open.
  It also says that an engine with an empty slot bursts even so, for it draws no steam.
- **The log names a pipe setting left in ppex's config once.** With exlib 0.9.0 the line came at every
  start. It now names the section the pipes read, `exlib.industry`.
- **An engine drives only the machine in its slot.** A pump, blower or generator set two cells from
  the cylinder on another side ran at full power for free; it now reads `No engine attached`. A
  machine left standing finds an engine built anew on another side at once, not after a reload.
- **A broken-down engine taken apart gives its parts back less the repair bill,** 4 plates and 2
  rods. Mining it and building it again used to mend it for nothing.
- **Only fresh water goes into a boiler by hand.** Salt, lime and boiling water went in and came out
  fresh; they are now refused.
- **A boiler waits for its whole steam line to load.** With the chunk of its relief valve still unloaded, after
  a restart or at the edge of the loaded land, it went on making steam that nothing let out, and burst. It now
  stands still, its water, steam and fire kept, until every pipe of the line is loaded.
- **A server that stalls bursts no boiler and stops no engine.** A machine worked the whole stall off in one
  tick: 40 seconds of it burst a boiler and drew an engine's steam line empty, which stopped the engine. An
  engine on too much pressure also had the whole stall counted at once, and broke before you could shut the
  steam off. Boilers, engines, pumps and condensers now work at most two seconds in a tick.
- **A boiler at the edge of the loaded chunks stands still.** With its steam pipe, a part of its exhaust
  run, its fire or its own body unloaded it blew its steam off or lost its fire; it now keeps its water,
  steam and fire until the rest is loaded again.
- **A pump gives no water to a line that holds gas.** The hand pump, the mechanical pump and the
  engine's pump drew the water and it was lost.
- **A steam condenser with a full outlet leaves the steam in its line.** It takes only the steam whose
  water has room. A plant that used a full condenser to get rid of steam now builds up pressure and
  needs a relief valve.
- **A steam condenser no longer sends the water back and forth between its two lines.** It took the
  line with more litres for the inlet, not the fuller one, so a short full line on the pump's side
  could not feed a longer one, and a hand pump behind it lost half of its 2 L/s.
- **A pressure valve passes no air into a run that holds steam.** The air became steam and drove
  engines.
- **A mechanical pump puts no load on its axle until it is built.**
- **A boiler, an engine and the hand and mechanical pumps keep off another player's land.** Each is refused when
  any of its cells is on land you may not build on.
- **A machine that stands still names the cause.** The three pumps read `No delivery pipe`, `The line
  holds gas` or `The delivery line is full`, and a cranked hand pump also a missing fluid intake. An
  engine names air, flue gas or water in its steam pipe and an empty slot, a condenser its full
  water outlet, a boiler water in its steam line. A boiler tells a full exhaust line from one with
  no draught, and its boiling line gives the steam made in the last second.
- **A standing engine shows its steam pressure as it changes.** `Not enough pressure` could stay
  `Idle` until the engine first ran.
- **The engine's repair bill and its messages are in each player's language.**
- **The cheap recipe level covers the mechanical pump.** Its frame and its building stages always cost
  the full price.
- **The handbook gives the engines, pumps and air blower at their real rates.** A Watt holds near five helve
  hammers, not two, and a Cornish on High about twelve; an engine's pump gives 20 to 80 L/s, not 5; an
  overloaded generator slows and does not stop at twice its load.
- **A mechanical pump with no fluid intake no longer reads `Pumping` as well,** and a running engine no longer
  reads `Not enough pressure`.

## [0.7.1] - 2026-10-05

Requires Expanded Library 0.8.4 or later. exlib 0.8.4 names 0.7.0 in the log and in chat, since
its 1.22 build does not work beside the new library. A part-built machine keeps its stage.

### Fixed

- **Looking at an unfinished boiler, engine or pump no longer stalls a frame.** The construction
  hint searched every item in the game again each time the look moved to another part; with
  Expanded Library 0.8.4 it searches once a world for each material, and not at all for a paid
  stage.
- **Pipes, valves, outlets and the other pipe blocks turn under the wrench.** The wrench
  sounded and nothing moved. A dropped or middle-clicked pipe is the same item as before.
- **A boiler with an open steam line blows down instead of sitting at its limit.** An unpiped
  steam outlet, or a steam run with an open end anywhere, takes at least what the boiler makes, so
  it settles at about 1 atm. Two boilers on one leaking run, or a charged main that sprang a leak,
  could burst a boiler; they no longer can.
- **Whether a boiler's feed flashes to steam no longer depends on the order the game runs its
  machines in.** Whenever anything feeding a water line left it brim-full in the last second, the
  engine's condensate included, the line is held at the highest head that fed it in that second; a
  steam condenser feeds its outlet at the pressure of the line feeding it. A relief valve opens on
  the line's held pressure; while it spills it holds the line down to its gate for every machine
  drawing from it and feeds its overflow at no more than its gate, so of a 0.5 and a 1.5 atm valve
  on one main only the 0.5 one spills. The starter plant's 0.5 atm water relief valve now keeps the
  feed from flashing in every session; before, the boiler caught the main full at the pump's head
  whenever the pump ran after both the engine and the valve. A line that gains or loses a pipe
  reads its fill until the machines on it run again.
- **What an engine, a boiler's fire and a pressure valve read from a steam or exhaust line no
  longer depends on the order the game runs its machines in.** Each reads the line's pressure as it
  stood after the line's last second, its leaks and chimneys taken, so a machine that fed or drew the
  line earlier in the same second changes nothing the others see. An engine reads its inlet, and
  pushes its fluid pump, at one pressure whichever of it, the boiler and the steam main's relief valve
  runs first; a relief valve spills what stood above its gate; a boiler sharing a flue with another
  is not put out by the other filling it earlier in the second.
- **A running engine judges its engage pressure without the dip its own draw makes, so it no
  longer stops and starts while a plant warms up.**
- **The engine's beam turns with the Mechanical Power Generator's axle in every facing.** A Watt
  or Cornish engine facing north or east drove its rod round the crank against the axle beside it.
  Engines facing south or west already turned with it and are unchanged.

### Changed

- **Open pipe ends leak per end.** With Expanded Library 0.8.4 a run loses 8 L/s of gas for each
  open end at 1 atm, in proportion to its pressure, and 10 L/s of water for each open end.
- **A boiler's fire needs a chimney or a smoke stack.** Open pipe ends carry exhaust away but give
  no draught, so a boiler whose exhaust run has neither is choked and its fire goes out.

## [0.7.0] - 2026-09-29

Requires Expanded Library 0.8.3 or later; it no longer loads with exlib 0.7.2. Back up your world
before updating: a world saved on this version cannot go back to 0.6.9 or earlier. Its pipes would
lose their contents, the config would be back at its defaults, and some pipes might not read their
facing.

### Changed

- **Built on Expanded Library 0.8.** Pipes run on exlib's shared pipe network. A world from 0.6.8 or
  0.6.9 loads with every pipe's contents and pressure, and the limits are the same: iron pipe bursts
  at 5 atm, steel at 10 atm, and a run has no throughput cap. exlib 0.8.3 names this mod in the log
  and in chat when a version below 0.7.0 is installed beside it.
- **Gas in a pipe run cools.** Steam, air and exhaust lose 2 C a second toward 20 C, whether or not
  anything draws from the run: steam left standing a minute in a ten-pipe run drops from 150 C to
  30 C. Pressure is unchanged, and engines run as before. The rate is `PipeGasCoolPerSecond` and
  the floor `PipeAmbientTemperature`, in the `exlib` section of `ModConfig/ex_values.json`.
- **The config moves into the shared files:** the tunables into the `ppex` section of
  `ModConfig/ex_values.json`, the recipe costs into the `ppex` section of
  `ModConfig/ex_recipes.json`. On first load `ppex_values.json` (or the older `ppex.json`) and
  `ppex_recipes.json` are folded in with their values kept, and renamed to `.migrated`.
- **A turned boiler part stops the boiler.** The coke oven door of a Cornish or Lancashire boiler
  has to face out, and the flue passthroughs and the passthrough bend have to run along the flue. A
  part turned in place leaves the boiler incomplete until it is turned back: the look-at line counts
  it as missing, and the build outline (ctrl+shift+right-click) marks it red. This applies to
  boilers already standing in a world.
- **A construction stage takes one kind of material.** A stage that needs four planks takes four of
  one wood: two oak and two pine are refused. Machines already part-built follow the same rule.
- **Machine sounds follow the machine volume.** `.exmod sound` and the game's volume sliders set the
  engine's gear hum, the pumps' water and the Mechanical Power Generator's grind. The grind is now
  the gearbox sound and quieter. A burning boiler's firebox sound is one loop per boiler that starts
  and stops with the fire, where copies used to pile up. A pipe's bubbling and trickle no longer
  overlap themselves.
- **Runs never join across the two lines.** With Iron Industry Expanded installed, its pipes and
  these pipes placed side by side form two runs. Machine ports take either line's pipe.

### Added

- **With Iron Industry Expanded or Steel Industry Expanded in the same world, this mod and
  Steelmaking Expanded close.** Machines already built keep working, but nothing new can be built
  from the two mods:
  - their recipes are gone, and their blocks and items leave the creative inventory and the
    handbook, the guide pages included;
  - their blocks drop none of their own items when broken; fuel, metal and the vanilla materials of
    a part-built machine still drop;
  - their items are removed from each player's inventories on joining, from chests, racks, ground
    storage and other containers as their chunks load, and from the ground;
  - a pump, twin-tub blower or Bessemer converter already part-built can be finished: its pipe
    stage takes the new line's straight pipe;
  - each player sees one chat notice the first time they join, and the server log says so once at
    start.

  Not covered, so an item left there stays: the inventories of boats, pack animals, armour stands
  and traders; storage of other mods that is not a container block (a carried block, say); items
  inside another item, such as a bag in a chest; chunks that never load again; and an item a
  machine hands out later, which goes at the next sweep of the place it lands. Removing both new
  mods opens the line again.

### Removed

- The pipe tunables `LitresPerPipe`, `GasLeakRate`, `LiquidLeakRate`, `EvaporationLitresPerDay` and
  `PipeOverpressureSeconds`. The pipe network reads them from the `exlib` section of
  `ModConfig/ex_values.json`, with the same defaults. A value tuned in the old file is logged once
  at load, naming the key.

### Fixed

- **The log no longer warns about the old refractory gas pipes at every start.** With Steelmaking
  Expanded installed, 57 lines said a `smex:gaspipe-...-refractorytier...` code was "already mapped
  elsewhere". An old refractory gas pipe still becomes the pipe of the same brick, and a fire brick
  pipe only when Steelmaking Expanded is not installed.
- **The mechanical fluid pump shows only its base as an item**, in hand, in the inventory and dropped, as
  the engines and boilers do. It showed the whole pump.

## [0.6.9] - 2026-09-23

### Fixed

- **Breaking a part-built mechanical fluid pump crashed the game.** Its plank and pipe stages were
  refunded as codes the game could not resolve. The planks now come back as the wood they were, and
  the pipe stage takes a straight pipe of the same metal as the plates and rods before it (iron or
  steel). A pump records one wood and one metal: one paid in more than one of either gives its
  wooden parts back in the last wood paid and its metal parts in the last metal paid. A pump built
  before this release breaks cleanly too, and gives its planks back as oak, since it never recorded
  which wood they were. A pump built in creative mode with Ctrl held records neither, and broken
  in survival gives back oak and iron.
- The Mechanical Fluid Pump and the Manual Fluid Pump recipes take wooden support beams only.
- **The Watt engine recipe did not cost its gears.** Both recipes listed two gears and left them out
  of the grid. The gears now go in the top-left slot, beside the hammer.
- The Cornish boiler recipe listed a pipe its grid never used. The entry is gone; what the recipe
  costs is unchanged.

### Changed

- The English description of the pipe bend (`blockdesc-pipe-bend*`) reads "A 90 degree bend in a
  pipe run." without the degree sign.

## [0.6.8] - 2026-08-13

No changes to this mod. It requires Expanded Library 0.7.2, which stops a pipe losing what it knows
about its network when an update renames it - the fix lives there, and this release is what makes
sure you have it.

## [0.6.7] - 2026-08-09

### Changed

- **The engine fluid pump's configured rate is the rate you get.** It was quietly multiplied by three
  in code, so the number in the config meant nothing on its own. That factor is folded into the
  default and the pump now moves exactly what it says: 30 L/s on a Watt, 20/40/80 on a Cornish.
  Sized at three mechanical pumps to one engine pump on the same engine.
- The hand pump's delivery head is a config key rather than a fixed value.

### Fixed

- Engine sub-machines showed nothing when looked at. The water pump now reports its flow and delivery
  pressure - and says so when it has no intake on the source line - and the mechanical generator
  reports shaft speed against the engine's rating, including when the shaft is labouring.
- **A water wheel drove its whole network at the wrong speed after a world reload**, until you broke
  and replaced any axle. This is a bug in the game's own water wheel: its periodic water check
  overwrites the wheel's gearing with a fixed value, and the check always fires once on load. A
  network is only ever as fast as its gearing says, so every machine on the shaft ran wrong with it -
  a geared blower fed a blast furnace a fraction of the air it should have, and the furnace went out.
  Patched here, since nothing downstream can work around it.
- **Steam engines sprayed water at the outlet even with a pipe connected.** A condensate line that is
  full - which is what a closed water loop always is - reads the same as no line at all to the code
  that decided this. Only an outlet with nothing plumbed onto it, or one plumbed into a line carrying
  gas, sprays now; a line that is merely backed up takes what it can and the rest is lost quietly.
- **The mechanical fluid pump read the raw network speed**, ignoring its own gear ratio. A network's
  speed is held in the frame of whichever machine started it, so a geared pump's stroke rate changed
  between one world load and the next.
- **The Engines article recommended a build that bursts the engine.** It said a single Cornish
  boiler can safely power a Watt engine; the boiler holds up to 5 atm and the Watt wears toward a
  burst above 4. The article now sends you to a pressure valve between the two.
- **A temperature difference was converted like a temperature.** The imperial conversion added the
  freezing-point offset to a delta, so any figure that is a number of degrees gained or lost - the
  converter's scrap heat cost - read 32 °F too high. Absolute temperatures were always right.
- The Fluid Intake link in the starter walkthrough went to an empty handbook search in English.
- **A pipe carrying its whole load reported "Empty"** (player-reported, of blast furnace tuyeres). A
  run drained as fast as it is fed holds nothing, and its medium label clears with the last litre -
  and the throughput line was shown only when that label was set, so the pipes working hardest were
  the ones that looked dead. Throughput is now reported whenever gas is moving, named when the run
  still knows what it carries.

## [0.6.6] - 2026-08-09

Covers the 0.6.4 and 0.6.5 development bumps, which were never published separately.

### Added

- **Mechanical Fluid Pump** - a walking-beam pump driven from the mechanical power
  network instead of by steam, so it can fill a boiler whose fire is out. It sits between
  the hand crank and the engine pump: 8 L/s at full axle speed against a fixed 1.5 atm
  head, scaling down to nothing below half speed. Right-click constructed - the grid
  recipe gives a wooden frame, and the axle, piston, pipework and reservoir follow. The
  axle couples on the east face; water is drawn from beneath the far cell and delivered
  from its top.

### Changed

- **The mechanical-power overstress ceiling scales with the shaft.** It judged a shared
  network's whole resistance against a single engine's rating, so adding engines could not
  raise it and a bank stalled well below what it should carry. The load an engine holds
  per unit of power was raised from 0.875 to 1.37 to match, which puts three Cornish
  engines on one shaft at roughly 500 W where they previously reached about 320 W.
- **The engine pump's `x3` throughput factor is now a named constant.** It is playtest
  calibration rather than a stray coefficient: the quoted rates are what the pump actually
  delivers once the intake draw and the output main's free capacity bite. Both the pump's and
  the blower's rates are now pinned by tests.

### Fixed

- **Engine stroke sounds no longer fire on a backward step.** The cycle predicate read a
  decreasing frame as "the animation wrapped", but a backward-running cycle arrives the
  same way - so a single engine emitted roughly twenty plays a second per keyframe instead
  of two a revolution. A handful of machines then exhausted the game's concurrent-sound
  cap, at which point all audio starts being dropped, the game's own included.
- **Pipe bends no longer pop out of the world** when a neighbour changes beside a
  connector that faces a solid wall.
- **A blocked or over-pressured line no longer bursts from one long server tick.**

## [0.6.3] - 2026-06-21

### Added

- **Manual boiler draining with buckets** - take water back out of a boiler by hand.
- **Localizable measurement units.** `.exmod measure` reports your display units and
  `.exmod measure metric` / `imperial` switches them (L/atm/°C vs gal/psi/°F); a
  display-only change, the simulation stays metric.
- **Recipe-cost levels** for ppex's construction recipes, switchable via the shared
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

The first release of **Pipes and Power Expanded**, split out from Steelmaking
Expanded as the home of the new steam-power system.

### Added

- **Unified pipe network** carrying gas, steam or water, with network-wide pressure
  and temperature.
- **Boilers** and **steam engines** (Watt and Cornish).
- **Sub-machines** driven by the engines: a water pump and an air blower.
- **Gas/pressure valves**, a directional **pressure-relief valve**, and a **condenser**.
- **Mechanical-power integration** so engines can drive vanilla MP machines.
