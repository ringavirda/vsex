---
groups:
  ore: Ore handling
  furnace: Furnaces
  hopper: Hoppers
  pipe: Piping
  molten: Molten canals
  casting: Casting
  slag: Slag
  boiler: Boilers
  engine: Engines
  mpenergy: Shaft power
  forming: Crafting
  storage: Storage
  crafting: Crafting
  castiron: Cast Iron
  pigiron: Pig Iron
  cruciblesteel: Crucible Steel
  workitems: Work items
  tools: Tools
  machined: Machined parts
  stock: Rolled stock
order:
  [
    ore,
    workitems,
    tools,
    furnace,
    hopper,
    pipe,
    molten,
    casting,
    slag,
    boiler,
    engine,
    mpenergy,
    machined,
    stock,
    storage,
    crafting,
    forming,
  ]
nolink: [Firebox, Vice Bench, Flywheel, Rivets]
hidden:
  - "iiex:steamcondenser-*"
  - "iiex:boilercornish-*"
  - "iiex:safetyvalve"
  - "iiex:enginefluidpump-*"
  - "iiex:enginehorizontal-*"
  - "iiex:enginejetcondenser-*"
  - "iiex:enginempgenerator-*"
  - "iiex:enginewatt-*"
  - "iiex:manualfluidpump-*"
  - "iiex:injector-*"
  - "iiex:pipe-cast-indicator-*"
  - "iiex:pipe-fluidintake-*"
  - "iiex:forming-bendingmachine-*"
  - "iiex:forming-horizontalboring-*"
  - "iiex:forming-planer-*"
  - "iiex:forming-steamhammer-*"
  - "iiex:furnace-chargedoor-*"
  - "iiex:furnace-chargelid-*"
  - "iiex:furnace-cokechargedoor-*"
  - "iiex:furnace-cokeovencore-*"
  - "iiex:hopper-top-*"
  - "iiex:furnace-cruciblecore-*"
  - "iiex:furnace-cruciblehearth-*"
  - "iiex:furnace-heatingcore-*"
  - "iiex:furnace-heatinghearth-*"
  - "iiex:furnace-kilncone"
  - "iiex:furnace-kilncore-*"
  - "iiex:furnace-kilneye-*"
  - "iiex:furnace-kilnhead"
  - "iiex:steelcrucible-*"
  - "iiex:casting-mold-*"
  - "iiex:storage-rack-*"
  - "iiex:flowprobe"
  - "iiex:mpenergy-breastwheel-large-*"
  - "iiex:mpenergy-flywheel-large-*"
  - "iiex:*-cruciblesteel"
  - "iiex:blisterchunk"
  - "iiex:blisterworkitem-*"
  - "iiex:cast-breastwheellarge-*"
  - "iiex:cast-flywheellarge-*"
  - "iiex:cast-kiln-*"
  - "iiex:cast-kilneye-*"
  - "iiex:breastwheellarge-*"
  - "iiex:flywheellarge-boss"
  - "iiex:gearblanklarge-drilled"
  - "iiex:largegear-*"
  - "iiex:slidebar-iron"
  - "iiex:cylinderblank"
  - "iiex:castcountercase"
  - "iiex:countermovement"
  - "iiex:strokecounter"
  - "iiex:kilncharge"
  - "iiex:oreclinker"
  - "iiex:roasted-ironstone"
---

Writer's notes, not read by the build.

The folder order follows a player's iron tier: ore prep and the work items that come straight off
it, the puddling tools that make them, the furnaces themselves and their charging and blast
plumbing, the molten canal and casting line the furnaces feed, then slag as their byproduct; then
the steam tier (boilers, engines); then shaft power and the machined parts it is built from;
rolled stock, storage for the forming line's own stock, and crafting last, since it is a support
tool used throughout rather than a stage of the process. `forming` and `crafting` are two folders
under one label: the drawing table, the vice bench and every forming machine (the mill, the shear,
the steam hammer and the rest) all read as one Crafting category in the sidebar, filed at
`crafting`'s place in this order.

`nolink` holds the one-word page titles that are also common nouns or words used in plain prose
about other blocks, so they do not turn into surprise links every time they come up generically
rather than as the specific block being named.

`hidden` holds asset-path globs for families that get no page and no sidebar entry; a `[[...]]`
link to one renders as plain text instead of breaking. The steam condenser is retired in favour of
the jet condenser but its assets still ship, so it is hidden rather than deleted.
