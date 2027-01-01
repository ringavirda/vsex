# Changelog - Steelmaking Expanded (`smex`)

All notable changes to this mod are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/), and the project follows
[Semantic Versioning](https://semver.org/). For changes before this file existed,
see the git history.

## [0.10.2] - 2027-01-01

Requires Expanded Library 0.10.0 and Pipes and Power Expanded 0.7.2: update the three together. This version does
not load on older ones, while exlib 0.10.0 also runs smex 0.10.1 and ppex 0.7.1. Make a copy of the world before
updating.

**Do not add Iron Industry Expanded (`iiex`) to a world with ppex or smex.** It closes both mods there. What is
built keeps working, but nothing new can be built from them and their blocks drop none of their own items when
broken. Every ppex and smex item is deleted: from a player's inventories when they join, from chests, tool
racks, ground storage and other containers as their chunks load, and from the ground. What lies inside a ppex
or smex block stays, and the metal in a smex mold or barrel is given back as ingots and bits. Taking iiex out
again opens the two mods, but the items do not come back.

This version is for game 1.22 only. The last builds for 1.20 and 1.21 are those of 0.10.1.

### Fixed

- **Burden, slag, the tuyere, the slag tap and the reinforced hopper are no longer silent.** Burden placed as fuel,
  slag and the tuyere and tap made no sound when placed or mined. The reinforced hopper now also sounds like a
  vanilla hopper when you open it and when the bell hopper below takes its feed.
- **A padlocked blast furnace door stays shut for a stranger.** Anyone could open it in spite of the padlock.
- **A converter, blast furnace or hot blast stove no longer loses its blast to the air it uses itself.** The air a
  machine takes lowers the pressure in its main a little, and sometimes that dip was counted against it, so it could
  lose its blast for a moment although your blowers still gave enough. Now each of them goes by the pressure the
  blowers bring the main to. A converter or a furnace still needs its full pressure to start, but once it works, it
  goes on until the main falls below that by the little its own air takes off.
- **With Iron Industry Expanded installed, a converter full of frozen metal can be saved.** A charge over a fifth
  of the vessel could only be cleared by breaking the converter, and there you cannot build a new one. Now you can
  chisel any amount out of the upper hatch once it is hard. Without Iron Industry Expanded nothing changes.
- **With Iron Industry Expanded installed, the metal in an old mold or barrel is not lost.** When the mold or barrel
  is taken away, you get its metal as ingots and bits in the same place, or on the ground if there is no room.
- **A reinforced converter, canal or blower loses nothing until it really breaks.** When someone mines a block you
  have reinforced with the plumb and square, only the reinforcement should wear down. The block did stay, but the
  first try already emptied it: a converter threw out its cold metal and scrap and lost its liquid charge, and a
  canal tap or mold pedestal gave its barrel or mold away with the metal in it. A canal was also cut off from its
  line, and a converter or blower lost its unseen solid cells, so you could walk through it. Now all of this stays
  as it is until the reinforcement is gone, and an explosion that a reinforcement stops does no harm either. If
  your converter or blower has already lost its solid cells, you need to take it down and build it again.
- **You can reinforce a finished converter, its control, a twin-tub blower or a reinforced hopper with a plain right
  click.** With the plumb and square in hand the machine took the click for itself: the hopper opened, the control
  worked the converter, and the converter and blower did nothing. It only worked with Shift held. A padlock now goes on
  the hopper with a plain right click too, and with Ctrl held neither item opens or shuts a canal tap or mold pedestal
  any more. The blast furnace door still opens on a plain right click, so hold Shift to reinforce or lock it.
- **A schematic keeps the metal in your barrels, taps, mold pedestals and converters.** When you pasted one into
  another world, the metal or the mold inside could turn into some other item, because every world numbers its items
  in its own way. Now they stay what they were, and what the other world does not have is left out. A schematic
  saved before this version does not name what is inside a tap, a pedestal or a converter, so these come out empty:
  save it again to keep the contents.
- **A server that stalls puts out no blast furnace.** A furnace whose blast was missing for the one tick after a
  stall went out at once, and a running one melted ahead of its air. Furnaces, stoves, converters and blowers now
  work at most two seconds in a tick.
- **A mold or barrel goes into a canal tap or mold pedestal from any side.** With sneak held, a click on
  the side stood it on the ground beside the block. Other blocks are still laid against a tap or pedestal
  with sneak.
- **A cowper stove takes only the exhaust its back outlet can let go.** What the outlet refused was lost, and
  the stove charged all the same. It now charges by the exhaust that passes, at the full rate from 24 L/s,
  and reads `Spent exhaust has nowhere to go` when none does. **Check the plants you have built:** a stove
  whose back outlet is blocked or leads to a dead end no longer charges, and the exhaust backs up and chokes
  the furnace until the outlet leads to a smoke stack, a chimney or the open air. A smoke stack takes the
  full 24 L/s. One chimney takes 16 L/s and one open pipe end 8 L/s, and the stove charges slower by as much.
- **A furnace with a full reservoir no longer heats stoves for nothing.** It used no burden, yet its exhaust
  stayed as hot as in a melt, so one left untapped charged cowper stoves for ever. It keeps its fire and its
  charge as before, but the exhaust now runs cold, and the furnace door says so. The heat is back as soon as a tap
  makes room for the melt to go on.
- **Only a burning coal pile speeds a cowper stove.** Any pile under the intake counted, lit or not, burden
  included, and was never used up. Light the pile and refill it as it burns down; an unlit one now charges as
  slowly as an empty cell. The rates are the same.
- **Air no longer turns into steam.** Air blown into a line that held any steam became steam, so one
  Watt engine could keep others running with no fire. The twin-tub blower and the engine air blower
  now give nothing to a line that holds steam, and say so when looked at. A plant that ran on blown
  air needs its boiler again.
- **Burden no longer burns for ever outside a blast furnace.** Burning never uses burden up, so a
  pile lit again and again was a fire without end. A burden pile that is not in a
  blast furnace's hearth now refuses to light, whether lit by hand, with a firestarter or by a
  burning neighbour pile, so it gives no heat and a kiln of burden piles can no longer keep itself
  fired. A pile already burning in a saved world goes out on its next check. Hearth piles light and
  burn as before, and burden is still never used up by burning. The `BurdenBurnTime` setting is
  gone, since nothing burns outside a furnace to time.
- **A hearth goes out when its furnace is broken.** With the charge loaded and the furnace unlit, taking
  a wall block or the door left the piles lightable, and once lit they burned for ever and used
  nothing. They now go out and refuse to light, and a pile left burning this way in a saved world goes
  out within ten seconds.
- **Burden is a poor firepit fuel.** One burden burned for 1500 seconds, so a batch burned 300 times as
  long as the coke in it. It now burns 5 seconds, as long as its share of the coke.
- **A furnace that goes out keeps its burden and its slag.** The two blocks of frozen iron replaced two
  piles, and up to 32 burden and all the slag were lost. Mining the blocks now gives the burden and the
  slag with the iron bits. A block that would hold no iron is no longer set, and one with none in a
  saved world gives nothing instead of itself. With too little iron for a block, the slag falls out as
  items.
- **A blower names what stops it.** It read `Blowing` into a line that was full or held water. It now
  reads that the line holds water, or is at its full pressure.
- **A twin-tub blower that is blown up leaves nothing behind.** Its hidden cells stayed solid until
  the chunk was loaded again.
- **A twin-tub blower and a converter's vessel keep off another player's land.** Each is refused when any of its
  cells is on land you may not build on.
- **A cowper stove heats from exhaust only.** Air or steam led to the intake stays in its pipe, where it
  used to heat the stove and leave as exhaust.
- **Water no longer runs through a cowper stove.** It left the hot outlet while none was taken from the
  passthrough.
- **Exhaust that meets air in a cowper stove leaves by the back outlet** instead of being lost.
- **A broken cowper stove cools down.** It kept its heat for ever and its heat sinks glowed on. It now
  loses heat to the room at the usual rate until it is whole again, and with the intake gone the sinks
  are cold.
- **The cowper stove's status is in your own language**, not the server's.
- **The cheap recipe level covers the twin-tub blower.** Its frame and its building stages always cost
  the full price.
- **Only a server admin can turn molds off or on.** Any player could use `/exmod molds`. It now asks
  for the server control right, to look as well as to change.
- **Turning a mold type off no longer destroys molds.** Molds of the type on a pedestal, in the world
  and in inventories were deleted with their metal, and a finished casting could not be taken out.
  They now stay and take no more metal, and looking at one says its type is off. A finished casting
  comes out by hand, and a broken mold gives what it always gave.
- **An anvil mold is used up again.** A click took the anvil and left the mold to be filled again. A
  mold that breaks for its casting now has to be broken for it, as in the base game.
- **A crucible pours into a placed mold without sneaking.** A click with an item in hand picked the
  mold up. It now does so only with an empty hand or a mold in hand; a finished casting still comes
  out whatever you hold.
- **A locked mold stays shut.** Anyone could take a padlocked mold or its casting with a click.
- **A padlock holds on canals, barrels, taps, pedestals and the Reinforced Hopper.** Anyone could open,
  chisel, empty or carry off a locked one. It now answers only its owner, the owner's group and those
  granted use.
- **A crucible no longer pours into a stranger's locked block.** Sneaking got past the lock of a barrel,
  a canal start or a mold.
- **Too much scrap no longer freezes the charge while the blast is on.** The blow stalls and the metal
  stays liquid at its melting point, also over a save, so harder blast can still finish it. It sets once
  the air stops.
- **Breaking the converter's control no longer loses the metal.** A solid charge and unmelted scrap
  drop as they do when the vessel is broken, by hand or in an explosion.
- **A full barrel of hardened metal drops its metal.** Breaking one now gives metal bits, like a
  part-filled barrel.
- **An explosion no longer destroys what stands on a tap or pedestal.** The barrel or mold drops with
  its metal.
- **A blown-up converter leaves no unseen blocks behind.**
- **Under 5 units of set metal gives nothing.** It gave a whole bit, so a crucible poured thin along
  a canal came back as up to three times its metal. What is left under one bit is now lost, in a
  canal, a barrel and the converter alike.
- **Late iron or scrap takes its share of the blow.** A splash of iron at 99% set the blow back to the
  start, and scrap thrown in at 99% was steel seconds later. The progress now falls by the share the
  new metal has in the vessel: 200 units on 1,000 at 90% leaves 75%.
- **Hot metal mixes with cold by weight.** The whole content took the temperature of the last metal run
  in, so one hot unit melted a barrel of 799. This holds for barrels, for molds at a tap or on a
  pedestal, and for the converter.
- **A barrel of hardened metal takes no more.** It has to be chiselled out first.
- **A crucible pours into a molten barrel.** The barrel's hint showed it, but the barrel refused every
  crucible.
- **The last melt before a full reservoir is no longer lost in part.** Up to 102 units of iron and 17 of
  slag were poured away when the reservoir filled. The furnace now waits, keeps the burden and shows
  `Reservoir full` until you have tapped enough for a whole melt.
- **Steam and water no longer pass for air at a tuyere.** A furnace went on melting on steam while its
  other tuyere had blast. It now draws only air, and steam or water at a tuyere puts it out as exhaust
  does. A blast main that took in steam or exhaust keeps it: stop the blower,
  take a pipe out, and put it back once the main is empty.
- **A furnace across a chunk border no longer goes out as you walk away.** With a part of it unloaded it
  read its tuyeres as empty. It now stands still until all of it is loaded, and goes on from there.
- **The door says why the fire is going out.** The countdown names too little burden, no blast, something
  other than air at a tuyere, a pile out of the fire's reach, an open door or a choked exhaust, in place
  of `Extinguishing in`.
- **An open pipe end lets a furnace's exhaust go again.** Since exlib 0.9.0 a flue with one open pipe end
  read as choked although all of the exhaust left by it: the furnace choked on and off and made about a
  third of the iron on cold blast. One open end on each gas outlet now keeps the furnace going, as it did
  before, on hot blast too.
- **Burden that can not start the furnace goes out.** Lit under blast with less than a full charge, with
  a pile that touches no other, with the door open or with the exhaust choked, it burned for ever and the
  furnace never started. It now goes out in ten seconds and stays in the hearth. Burden loaded in those
  seconds counts, and a hearth that went out lights again.
- **A pouring converter no longer heats a plug.** Set metal in the canal start under the vessel, or another
  metal than the vessel's, was kept at the vessel's heat and never cooled enough to chisel out.
- **The Bell Hopper no longer loses burden at a chunk border.** It dropped burden into the part of the
  shaft that was not loaded. Burden now leaves the hopper only into a pile that takes it.
- **Roasted ore alone pays for all of its burden.** One ore in 14 was free when the hopper held no nuggets.
- **A count of 0 in the settings no longer breaks a hopper, a mold or a canal.** The amounts of the hopper
  recipe other than lime, the magazine and the drop, the units in a bit, and the capacities of canals,
  molds, barrels and the converter take 1 or more; a lower figure reads as the default.
- **The handbook says what air a hot blast needs.** It called one geared twin-tub blower enough for the
  furnace, which holds on cold air only. On hot blast the furnace asks for up to 80 L/s against the blower's
  60, so the main falls to the 0.5 atm gate and the furnace can go out. Put a second geared blower or a
  steam one on the main before the first hot stove.

### Changed

- **Pressures are shown above the outside air.** Every blast reading is one atmosphere lower than
  before: the blast furnace asks for 50.7 kPa and the converter for 1.5. The machines work at the same
  points as they did, and the handbook gives the new figures.
- **The controls of a half-built converter read `Structure incomplete!`.** They read
  `Converter vessel not yet constructed.` before. The line goes once the vessel has its last stage, and
  nothing built so far is lost.
- **A newly built hot blast stove takes up its work from the start**, as it did after a world was
  loaded, so a new plant makes a little less iron at first than on 0.10.1.

## [0.10.1] - 2026-10-05

Requires Expanded Library 0.8.4 or later and Pipes and Power Expanded 0.7.1. exlib 0.8.4 names
0.10.0 in the log and in chat, since its 1.22 build does not work beside the new library. A
part-built structure keeps its stage.

### Fixed

- **Looking at an unfinished blower or converter no longer stalls a frame.** Rebuilt for
  Expanded Library 0.8.4, whose construction hint searches every item in the game once a world for
  each material rather than each time the look moves to another part.
- **Canals, taps, mold pedestals, tuyeres and the smoke stack intake turn under the wrench.**
  The wrench sounded and nothing moved. A dropped or middle-clicked block is the same item as before.
- **A broken converter always drops its solid charge as bits.** A charge that went cold while the
  converter stood with a part missing or out of line was lost when the vessel was broken, and could
  not be chiselled out; a converter blown up dropped nothing of its charge. Each 5 units (the
  default) come back as one bit, less up to two bits lost in the break; a charge still molten is
  lost as before.
- **A mold filled on a mold pedestal or under a canal tap hardens about as fast as one filled by
  hand.** It cooled at the canal rate, 24 degrees a game hour, instead of vanilla's 300 for a tool
  mold, and a mold lifted off the pedestal carried that rate with it. The cast in a pedestal or tap
  mold now cools at 300 times `MoldPedestalCooldownCoefficient` or `TapMoldCooldownCoefficient`
  (both 1 by default), and the lifted mold keeps it. Metal in the canals, including the cell under
  the tap or pedestal, and in barrels and the converter keeps `MoltenCooldownSpeed`.
- **A lit blast furnace no longer loses burden while it is not melting.** Each burning pile in
  the hearth burned one burden off its stack every two in-game hours, whether the furnace was
  melting, stalled on a full reservoir or a blocked flue, or still climbing to iron's melting point.
  Only a melt cycle takes burden out of the hearth now, and a pile lit outside a furnace goes cold
  with all its burden. This holds on game versions 1.20, 1.21 and 1.22.
- **What the blast furnace, the converter, the Cowper stove, the blower and the smoke stack read
  from a blast or exhaust line no longer depends on the order the game runs its machines in.** Each
  reads the line's pressure as it stood after the line's last second, so a machine that fed or drew
  the line earlier in the same second changes nothing the others see: a furnace or a converter on a
  shared blast main gets its blast, a stove passes it on and a blower's shaft is loaded at one
  pressure whichever runs first.
- **A blowing converter, a burning blast furnace and a charging Cowper stove judge their blast
  without the dip their own draw makes, so none of them stops and starts on its own steam of
  air.**
- **A blowing Cowper stove no longer makes air.** It took one rated intake, 24 L/s, from its cold
  air passthrough and passed on as much of the passthrough's standing air as the hot-blast main took, so a
  furnace drawing 40 L/s through it got 16 L/s from nowhere; a passthrough holding less than
  24 L passed on a full 24 L. The stove now takes from the passthrough exactly what the hot main
  accepts, so the blowers carry the furnace's whole draw. A second in which the hot main takes
  nothing costs the core no heat.

### Changed

- **A built smoke stack gives a boiler's fire draught.** A Pipes and Power Expanded 0.7.1 boiler
  needs a chimney or a smoke stack on its exhaust run, since open pipe ends give no draught; piping
  its exhaust to a smoke stack is enough.
- **An unblown blast furnace climbs only on a chimney or smoke stack's draught.** In the seconds a
  furnace runs without blast, its hearth climbs 2 C a second only while a chimney or a smoke stack
  stands on one of its exhaust runs. Open pipe ends give no draught.

## [0.10.0] - 2026-09-29

Requires Expanded Library 0.8.3 or later and Pipes and Power Expanded 0.7.0; it no longer loads with
exlib 0.7.2. Back up your world before updating: a world saved on this version cannot go back to
0.9.9 or earlier. Its config would be back at its defaults, and its pipes and canals might not
read their facing.

### Changed

- **Built on Expanded Library 0.8.** Canals run on exlib's shared molten network with this mod's own
  flow rules, so metal moves along a run as before. A world from 0.9.8 or 0.9.9 loads with every
  canal's metal, temperature and solid plugs. exlib 0.8.3 names this mod in the log and in chat
  when a version below 0.10.0 is installed beside it.
- **Exhaust cools in its pipes.** Gas in a pipe run now loses 2 C a second (Pipes and Power Expanded
  0.7.0), so a cowper stove charged through a long exhaust run heats a little slower.
- **The config moves into the shared files:** the tunables into the `smex` section of
  `ModConfig/ex_values.json`, the recipe costs into the `smex` section of
  `ModConfig/ex_recipes.json`. On first load `smex_values.json` (or the older `smex.json`) and
  `smex_recipes.json` are folded in with their values kept, and renamed to `.migrated`.
- **A turned part stops its structure.** Each part of the blast furnace, the cowper stove and the
  Bessemer converter has to face the way its layout sets: the furnace's taps, tuyeres and gas
  outlets, the stove's heat sinks, coke oven door, outlets and passthrough, and the converter's
  transmission, gas intake and canal pieces. A part turned in place leaves the structure incomplete
  and stops it until it is turned back; ctrl+shift+right-click lists it in chat and marks it red in
  the build outline. This applies to structures already standing in a world.
- **A construction stage takes one kind of material.** The twin-tub blower's beam stage takes four
  beams of one wood: two oak and two pine are refused. Machines already part-built follow the same
  rule.
- **Machine sounds.** The fire of the blast furnace, the cowper stove and the smoke stack, and the
  converter's fire and embers, are one loop per machine that starts and stops with the fire, where
  copies used to pile up. Pouring and sizzling metal no longer repeat over themselves. Every sound
  of this mod follows `.exmod sound` and the game's volume sliders, and a change reaches a burning
  machine at once.
- **Parts that close a wall close a room.** These blocks are now solid on the faces their shape
  closes: the blast furnace tap on every face, the smoke stack intake around its pipe ends, the
  hopper bell's four sides, the converter transmission's top, and a canal's floor and the sides its
  run does not pass through.
- **Runs never join across the two lines.** With Iron Industry Expanded installed, its canals and
  these canals placed side by side form two networks.

### Added

- **A wrench turns the blast furnace tap, the cowper heat sink and the converter's gas intake and
  transmission** a quarter turn, left click one way and right click the other, keeping what the part
  holds: an open tap stays open, a hot heat sink keeps its heat, and the transmission couples to the
  axle it now faces.
- With Iron Industry Expanded or Steel Industry Expanded in the same world, this mod and Pipes and
  Power Expanded close: nothing new can be built from them and their items are removed, while what
  is built keeps working. See the Pipes and Power Expanded 0.7.0 changelog for what is and is not
  covered. With them installed, a broken Bessemer converter no longer returns its large gear.

### Fixed

- **Snow no longer settles in the smoke stack intake's open shaft** or on the refractory floor under
  it, also after the chunk unloads or the world is reloaded.
- **On game 1.20 and 1.21, metal in a canal cools.** It held its pour temperature for good there;
  now it falls about 24 C each game hour (`MoltenCooldownSpeed`) and plugs the cell once it drops
  below its melting point, as on 1.22. Metal in a mold on a pedestal or under a tap, in a molten
  barrel and in the converter cools on those versions too.
- On game 1.20 the mod stopped with an error while starting, at the patch that adds the furnace
  yield to a held iron feed's tooltip. The patch finds its target there now.
- **The blower shows only its base as an item**, in hand, in the inventory and dropped, as the
  engines and boilers do. It showed the whole blower.

## [0.9.9] - 2026-09-23

Requires Pipes and Power Expanded 0.6.9, which fixes the same crash on its mechanical fluid pump.

### Fixed

- **Breaking a part-built twin-tub blower crashed the game.** Its support beam, plank and pipe
  stages were refunded as codes the game could not resolve. The beams and planks now come back as
  the wood they were, and the pipe stage takes a straight pipe of the same metal as the plates, rods
  and nails before it (iron or steel). A blower records one wood and one metal: one paid in more
  than one of either gives its wooden parts back in the last wood paid and its metal parts in the
  last metal paid. A blower built before this release breaks cleanly too, and gives its beams and
  planks back as oak, since it never recorded which wood they were. A blower built in creative mode
  with Ctrl held records neither, and broken in survival gives back oak and iron.
- The Twin-Tub Blower recipe and the blower's beam stage take wooden support beams only.

### Changed

- The English description of the canal mold pedestals (`blockdesc-moltencanal-moldpedestal*`)
  reads "Fills a mold from the canal network." in place of "Fills a mold it from the canal
  network."
- The unused `blockhelp-pressurevalve-cycle` text is removed from the English, Russian and
  Ukrainian lang files.

## [0.9.8] - 2026-08-13

Requires Expanded Library 0.7.2, which stops the blast furnace parts and the cowper heat sink losing
their state when an update renames them. If a furnace has been going out since the last update, or a
heat sink stopped reporting a temperature, that is the fix.

### Changed

- **Roasted iron ore is worth more in the burden than raw ore.** Roasting is a heat step in its own
  right, so the furnace pays for it: a roasted piece counts 14 ore units against raw ore's 12, about
  1.98x what the same ore returns down the bloomery route against 1.70x. Set `HopperRoastedOreBonus`
  to 0 to price the two the same.
- **The furnace no longer takes vanilla crushed iron when Industrial Story is installed.** That mod
  routes every ore and nugget to its own crushed items and leaves iron bits as the only thing that
  pulverizes into `crushed-iron` - and bits are what the furnace itself drops, so feeding them back
  returned more iron than they were cast from. Industrial Story's own crushed and roasted ores are
  taken as before; nothing changes without it installed.
- **Iron feed is matched on the whole item code rather than a prefix**, so another mod's item cannot
  be accepted as full-value iron ore by sharing the first few letters of one.

### Fixed

- **The molten metal tap dropped an unknown item when broken.** It handed back a code that stopped
  existing when the taps gained refractory tiers. A world that had placed one before then still
  resolves that code - to the placeholder the game keeps for it - so the fallback never ran and the
  tap dropped something unusable. Only ever affected worlds carried across that change, which is why
  the handbook looked right. It now drops its own tier, facing north.
- **A roasted iron nugget is accepted by the reinforced hopper.** Industrial Story roasts limonite
  and siderite rather than crushing them, so on that route the roasted nugget is the first solid form
  the ore takes - and the hopper refused it with nothing on screen to say why.
- **Two patch errors on every server start with Industrial Story installed.** Our nugget crushing
  patch fought that mod's ore overhaul, which removes limonite and galena crushing outright because
  those ores must be roasted first. The patch now stands aside for any mod that owns nugget crushing,
  as it already did for Expanded Matter, and stops rewriting values those mods had set deliberately.
- **A molten canal or barrel no longer swallows metal it cannot hand back.** Pouring a metal with no
  bit item of its own - another mod's ingot, say - left the cell empty and dropped nothing at all.
  It comes back as slag now, the same as the converter already did.

## [0.9.7] - 2026-08-09

The furnace rebalance. Three long-standing complaints and one exploit, plus the machine retune they
pull in.

### Added

- **The blast furnace takes raw iron nuggets.** Limonite, hematite and magnetite go into the iron
  slot alongside crushed ore, counted by ore content rather than by the piece the way the fuel slot
  counts carbon - and worth the same as crushed ore, so 12 of either makes a batch and the two mix
  freely. The furnace takes its iron however it comes; running it through a pulverizer first is a
  convenience on this route rather than a requirement.
- **Crushed ore and iron nuggets state what they are worth in the furnace.** Their tooltips now
  carry the units of iron one piece finally yields, next to the bloomery figure vanilla already
  shows.

### Changed

- **Melting is a rate now, not a gate.** The furnace no longer sits at a ceiling waiting for a
  condition you cannot see. How fast it melts is set by two things at once - how far the hearth is
  over iron's melting point, and how much of the blast it asked for actually arrived - and both are
  on the block info, along with the multiplier it is running at.
- **Cold blast melts iron.** A furnace blown with plain air reaches 1543 C, comfortably over the
  1482 C melting point. Regenerator stoves are an improvement - a higher ceiling, faster heating,
  faster melting, up to about 3.3x - and no longer a requirement. A part-charged stove is worth a
  proportional share of that, rather than nothing until it crosses a threshold.
- **The blast furnace out-yields a bloomery.** 102 units of iron per melt cycle against 60, roughly
  1.7x what a bloomery returns for the same ore.
- **Burden is never destroyed.** It no longer turns to slag when a furnace goes out. A lit pile
  with no furnace drawing air through it simply burns down and goes cold, still burden, ready to
  be lit again.
- **No more 20-minute campaign clock.** A fed furnace runs until you stop it. A full reservoir and a
  blocked flue now stall production instead of ending the run - tap the vessel or reopen the exhaust
  and it picks straight back up.
- **The converter remelts scrap.** Right-click it holding iron or steel bits. There is no fixed
  limit: cold scrap drags the bath's temperature down, and the blow stalls if it falls under the
  refining floor - so more blast pressure buys you more scrap. Pressure also decides how fast the
  blow runs.
- **The steam air blower is worth building.** It now feeds several furnaces, or one driven hard,
  where the mechanical blower covers exactly one at baseline. The engine-driven water pump moves
  three times what a mechanical pump does on the same engine.
- **Canals reach.** A run used to deliver nothing from about eight blocks out. Canal capacity and
  throughput are both doubled, and the flow rule no longer costs a chunk of head at every block.
- **Gearing up the twin-tub blower is now the intended build, and pays a falling return.** Output
  follows a saturating curve rather than a straight proportion - worked harder the tubs have less
  time to refill - so one large gear turns the bellows 5.5x faster for 3x the air: about 20 L/s from
  a bare waterwheel against 60 L/s geared. One geared wheel runs one blast furnace with headroom
  where it used to run four, and no gear train reaches what a steam air blower makes.
- **The blast furnace breathes while it is being lit.** It drew nothing through its tuyeres until
  the whole charge had caught, so a furnace could be lit at leisure and blown afterwards. Piles
  catching one by one now need the blast from the first one, and an unblown hearth goes out.
- **Blast at working pressure is a requirement, not just the melt's throttle.** Losing it stops
  production at once and puts the furnace out on the usual disruption grace - long enough for a
  deliberate cowper swap, not long enough for stopped blowers.
- **Blast mix is now called burden**, which is what a blast furnace charge of ore, fuel and flux is
  actually called - and what the Russian and Ukrainian translations already called it. Existing
  stacks are converted on world load.
- Cowper stoves cool when idle and drain faster under a heavy blast, so alternating two of them is a
  real decision rather than a formality.
- **Cold scrap costs the converter's bath its heat, and blast pressure buys it back.** There is no
  fixed scrap limit: scrap is cold mass on the heat balance, and the limit is wherever it drags the
  bath under the refining temperature. On the minimum blast that is about 15% of the vessel; at 6
  atm, as hard as a Cornish engine driving an air blower can blow, it is 40%. The return falls away
  as you push - the first atmosphere over the gate is worth far more than the fourth - so half a
  vessel of scrap is out of reach at any pressure. A full stack of 128 bits is 27% of capacity and
  wants about 3 atm behind it.
- **The blow's air draw and speed climb across the same band.** They used to reach full rate at 4
  atm, so pressure above that bought scrap tolerance for nothing. A converter now draws 12 L/s at
  the gate and 48 L/s at 6 atm, and refines proportionally faster for it.
- **Scrap returns as steel unit for unit.** The 3% burn-off is gone; material loss on a remelt is not
  this mod's idea.
- The converter's look-at panel is three lines instead of five: one charge line carrying the fill,
  the split between molten metal and scrap, and what the scrap is costing; then blast supplied
  against blast needed; then pressure against the gate. Nothing is stated twice.

### Removed

- **Iron bits no longer crush into crushed iron.** That loop was break-even at the old furnace yield
  and would have printed iron at the new one. Scrap goes to the converter instead, which is where
  remelting belongs.

### Fixed

- **The blast furnace build projection ignored the door's facing**, showing the outline as if the
  door faced north. It now follows the door, and keeps up if the door is rotated after placement.
- **The blast furnace door, tuyeres and molten metal taps have refractory tier variants.** All three
  always showed tier-3 brick whatever you built with; their recipes now hand back the tier you spent.
  Existing placements become tier 3.
- **Refractory tiers are named.** The door, tuyere, tap, heat sink and smoke stack intake all read as
  one block in the inventory; each now carries its tier in its name, the way the pipe blocks do.
- The heat sink used a brick texture that does not cover a full face.
- The Bessemer converter is raised from tier-2 refractory brick but was drawn in tier-3. It now
  looks like what it is built from.
- Engine sub-machines - the air blower, the water pump and the mechanical generator - now report what
  they are producing. The generator also says when the shaft is loaded past what the engine can hold.
- Charging scrap into the converter moved from the control panel to the vessel's upper hatch, next to
  the chisel-out.
- A clogged mold pedestal could not be chiselled clear. The interaction hint advertised it and the
  click did nothing.
- A barrel parked under a canal tap cooled roughly twelve times faster than a barrel anywhere else.
- Chiselling a barrel returned half the metal that chiselling anything else did.
- A cowper stove held its charge forever while idle.
- A furnace with less than a full cycle's charge in the hearth produced a whole cycle's iron.
- **Machines behind a gear train read the wrong shaft speed.** The mechanical port ignored its own
  gear ratio, so the twin-tub blower, the water pump and the mechanical generator reported the
  drive's speed or their own depending on which end of the network loaded first - gearing appeared
  to do nothing, or to multiply output, run to run.
- A burden batch mixing crushed ore and nuggets could quietly cost up to 8 ore units more than the
  batch was worth, because the last nugget cannot be split. The surplus is now banked against the
  next batch, so a long run pays exactly the advertised rate per item.
- **The handbook sent players to the wrong block to charge scrap.** It said to right-click the
  control; the vessel takes scrap at its upper hatch, the same cell a frozen heat is chiselled out
  of. It also now says that one click charges the whole stack in hand.
- **The handbook promised a five-minute blow.** The blow's length follows the blast now - about ten
  minutes on the 2.5 atm gate, two and a half at 6 atm - and the article said five regardless.
- **The cowper stove's four gas ports are documented.** Which one takes exhaust, which gives hot
  blast, which takes air and which vents was left to be worked out by trial.
- **Cowper stoves discharged far too fast.** The heat a stove gave up was scaled by the gas standing
  in the whole cold main rather than by the air passing through the stove, so the length of your
  blast main set the discharge rate: a modest run emptied a full stove in about half a minute
  instead of seven.
- **The converter reported 0 atm with blast standing at its intake.** The panel is drawn on the
  client, where the pipe network it was asking cannot be reached. The blast figures are measured
  during the blow now and sent with the rest of the machine's state.
- **The converter's fill figure ignored charged scrap**, though scrap takes up the same room, so a
  vessel reading half full could refuse to take more.
- **Charging scrap took every matching stack off the hotbar** instead of the one in hand. Holding
  iron bits also swallowed your steel. It now takes only what you are holding.
- **Iron and steel scrap are tracked apart and come back apart.** Breaking or chiselling a vessel
  mid-charge returned one lump of whatever the molten charge happened to be; each kind now returns
  as itself. Scrap charged into an empty vessel - the order the converter expects - was destroyed
  outright when the vessel was broken.

### Configuration

Every process constant above is a config key, live-editable with `/exmod config smex`. Existing
configs pick up the rebalanced defaults automatically; anything you tuned outside that set is kept.

## [0.9.6] - 2026-08-09

Covers the 0.9.3 through 0.9.5 development bumps, which were never published separately.

### Added

- **Twin-Tub Blower** - axle-driven bellows, and the only air source that needs no steam.
  A waterwheel or windmill will now run a blast furnace, so the iron chain no longer waits
  on a boiler. It raises its run to 2.0 atm, which
  clears the furnace's blast gate and never reaches the converter's - mechanical power
  makes iron, steam is still required for steel. Right-click constructed: the grid recipe
  gives a wooden frame, and the beam, axle, tubs and pipe connection follow.
- **The blast furnace burns charcoal as well as coke.** Charcoal carries about half the
  carbon, so a batch takes four charcoal where two coke would do, and the two mix freely
  in one batch. The coke oven is still the efficient route, not the only one.
- **Every refractory structure accepts any brick tier.** Only the Bessemer converter still
  asks for a specific tier.

### Changed

- **The blast furnace's blast gate is separate from the converter's,** and lower: the
  furnace fires at 1.5 atm, the converter still needs 2.5. Iron is reachable with
  mechanical power; steel is not.
- **The heat sink is built from refractory brick** rather than iron sheet, which is what a
  regenerator is actually made of. It comes in three tiers, its recipe takes any of them,
  and existing heat sinks are converted on load.
- **The blast furnace takes coke whole; crushed coke is retired.** The intermediate existed
  only to be fed to the furnace, and producing it meant bolting a crushing recipe onto
  vanilla coke - which put this mod in the middle of every other mod's crushing economy.
  Leftover crushed coke converts to coke one-for-one as chunks load. The per-batch cost is
  restated in whole coke.
- **The blast furnace pushes its exhaust at 2 atm.** At the old implicit 1 atm the
  pressure-relief valve in the setup diagrams could never open.

### Fixed

- **A blocked flue stalls the blast furnace instead of extinguishing it.** Shutting the hot
  exhaust off to a cowper stove is exactly what the handbook's regenerator swap requires,
  but it counted as a disruption, so thirty seconds later the furnace died - dumping the
  molten iron, slagging every hearth pile and ending the campaign. A choked furnace now
  falls back to its natural draught ceiling and resumes when the exhaust reopens.
  The choke test itself was also wrong: it read "any outlet refused" where it meant "no
  outlet accepted", so piping one gas outlet and leaving the other bare choked the furnace
  permanently, and the message naming the reason never appeared.
- **The reinforced hopper's contents no longer go stale on the client.** The bell hopper
  marked itself after draining the hopper above, but the client reads those slots from the
  hopper's own block entity - so the contents looked right until the dialog was reopened,
  and relogging cleared it. It now syncs on every inventory change, including a chute
  feeding it.
- **Molten canals settle instead of sloshing.** Levelling moved the whole difference
  between two cells, so an adjacent pair inverted every tick. Taps and mold pedestals still
  take everything offered, so a run can still empty.
- **The smoke stack accepts clinker brick and every brick course colour.** The masonry
  legend enumerated seven of the eight colours and omitted clinker, so a chimney built from
  them never completed and the only feedback was the outline.
- **Slag paths and the heat sink no longer render near-black** under lighting mods; they
  declared the light absorption vanilla reserves for solid opaque cubes.
- **A rotated blast furnace no longer scans the wrong cells** for the first few ticks after
  loading.
- **Nothing is patched into another mod's crushing recipes.** The compatibility patch that
  disabled a crushing recipe by index is gone along with crushed coke itself.

## [0.9.2] - 2026-06-21

### Added

- **Bell hopper drops by default.** A freshly built blast furnace now feeds itself
  without the player first discovering the Ctrl + right-click toggle.
- **Chisel residue out of the Bessemer converter** when only a little hardened metal
  remains, instead of having to break the whole vessel; the cooldown coefficient is
  configurable.
- **Chisel molten canal taps and pedestals**, matching the canals and barrels.
- **Cooldown coefficients** for taps, barrels and pedestals (how fast their metal
  cools), and the cooldown speed now **syncs to the client** so the glow matches the
  server.
- **`/exmod molds <plate|ingot|rod|all> <on|off>`** to enable/disable the mod's tool
  molds (hidden from creative + handbook and their recipes removed when off).
- **Recipe-cost switching** for the steam/steel chains via the shared `/exmod recipes`
  command.
- **Orphaned machine blocks now self-heal** - a furnace door/tap/tuyere left without
  its block entity (a load failure or desync) gets a fresh one recreated on load
  (via the exlib healer), so it is interactable and breakable again rather than an
  inert ghost.
- **Russian and Ukrainian** translations.

### Changed

- **Molten chiselling generalized** into one shared behaviour across canals, barrels
  and the converter (consistent tool, sound, wear and recovery).
- **Converter (and boilers) no longer drop their base block when broken** - they
  scatter their build materials instead of dropping the whole mega-block.
- **Raised mining-tier / break-tool requirements** for mega-blocks.
- **Converter status strings** are more descriptive.
- Structures **read live config changes** without a world reload.

### Fixed

- The **Bessemer converter dropped itself** when broken.
- Corrected the **converter chisel cell position**.
- Fixed **engine animation direction** when powering mechanical power.
- The **molten canal tap** allowed placing barrels on structure filler blocks.
- Fixed **broken cowper-stove behaviour**.
- Fixed the **bell-hopper client/server inventory handshake** desync (grid clicks
  silently desyncing).
- Fixed **recipe item variants** and the **vanilla crushed-ore ratio** (EM compat).
- Fixed the **converter transmission recipe** rod requirements.
- Assorted localization issues.

## [0.9.1] - 2026-06-14

### Changed

- **Source-generator refactor:** block and item JSON attributes are now baked into
  generated class members instead of hand-written accessors.
- Block-info lines display measurements in the player's chosen unit system.
- The **structure filler** mirrors the block-info of the principal block it belongs to.
- Updated several block descriptions.

### Fixed

- Corrected the **Bessemer converter's mechanical resistance**.

## [0.9.0] - 2026-06-13

The **Steam Mechanics** release - steelmaking integrated with the new steam-power
system (split out into Pipes and Power Expanded; see its 0.5.0). Steel can now be
produced via the steam chain.

### Added

- **Slag and slag-path** blocks - waste output from the new processes - with several
  variants.
- **Brick variants** for the molten canals.
- **Tool molds became proper `smex` items**, and the migration system now also
  migrates items held in inventories (not just placed blocks).

### Changed

- **Rebalanced recipes** and added world migrations for older saves.

### Fixed

- Right-click construction now handles **wildcard ingredients** correctly and shows
  the **correct names for missing materials** while building.
- Quad-rod tool-mold fixes.

## [0.8.7] - 2026-06-08

### Fixed

- Mold recipes were missing their **domain**.
- Several **uncraftable recipes** and **recipe conflicts**.
- Valves **constantly rotating** in some situations.
- Possible **client crash** from the unsafe vanilla incomplete-structure highlight,
  resolved by reimplementing it safely.
- The molten network **ignored input temperature** on repeated pouring.
- Canals containing metal or solidified metal can **no longer be wrench-rotated**.
- **Blast furnace:** retains its internal state when melting stops, and no longer
  pours when not melting.
- Could incorrectly **seal solidified canals**.
- Assorted renderer issues.

## [0.8.6] - 2026-06-04

### Added

- **World-migration system** for updating old blocks to new variants (moved into the
  compiled library).
- **Brick variants** for the full-pipe blocks, with migration of existing blocks.
- More **cowper-stove and smoke-stack** variants; the bottom of the smoke stack now
  requires **refractory bricks**.

### Fixed

- Full-network blocks could not be rotated into all orientations.
- The valve animator ignored the **X component** of the rotation matrix.
- Added overlays to prevent **transparent-texture rendering** artifacts.

## [0.8.5] - 2026-06-04

### Added

- **Passthrough bend** variant.

### Fixed

- Crash from the **blast door** not dropping the correct block entity (duplicated
  vanilla `Block.GetDrops`).
- Some recipes did not return the correct **default block variants**.

## [0.8.4] - 2026-06-03

### Added

- **Lighting** for canals and barrels that hold molten contents.

### Changed

- Raised the default **Bessemer process temperature** so the melt does not solidify
  too fast.
- Removed the ability to **chisel out non-hardened metal**.

### Fixed

- The **Bessemer converter** now respects the global melting config.
- Rendered **molten surfaces** now re-render to reflect temperature changes.
- **Taps and pedestals** now actually sever the network connection when closed.
- The converter now respects the **input tap state**.
- Valve animation for **rotated valves**; valves used the wrong **interaction sound**.

## [0.8.3] - 2026-06-03

### Added

- **Rewrote the molten network** to simulate molten-iron flow between cells, with
  tuned default flow values.
- **Extensible iron-ore compat system**.

### Changed

- Updated **Bessemer converter** animation and sound.
- More forgiving **cowper-stove** defaults.

### Fixed

- Handbook formatting.

## [0.8.2] - 2026-06-02

### Changed

- **Centralized the mod config** into a single JSON file.

### Fixed

- Cowper-stove issues.

## [0.8.1] - 2026-06-02

### Added

- **Construction costs** shown in the handbook.
- **Specific interaction sounds** for all blocks.
- Multiblock structures now **log the missing block** in chat while building.

### Changed

- The **Bessemer converter** can be placed without cost in creative.
- Corrected the **iron hatch door's** name.

### Fixed

- Crash when **breaking a solidified Bessemer converter** (JSON wildcard issue).
- **Blast-furnace** solidified-drop amount.
- **Bessemer-converter and blast-furnace** global-position translation.

## [0.8.0] - 2026-06-01

### Added

- **First public release.** The Steelmaking Expanded mod: blast furnace, Bessemer
  converter, cowper stove, smoke stack, molten canals and tool molds, with their gas
  and molten block networks.
