# Iron Industry Expanded (`iiex`)

A [Vintage Story](https://www.vintagestory.at/) mod: a 19th century ironworks, from the ore to finished iron. It adds
a cold blast furnace, sand casting, a puddling furnace and a machine shop driven by water, on top of
[Expanded Library](../../lib/README.md).

It is an alpha. The iron line plays from start to finish; costs and numbers may still change. The
[roadmap](https://exwiki.felled-stars.org/current/iiex/Roadmap/) lists what comes next: steam is planned for Alpha 2.

It is a new mod, not an update of the published Pipes and Power Expanded (`ppex`) or Steelmaking Expanded (`smex`). A
world that has `iiex` closes both: machines already built keep working, nothing new can be built from the two, and their
items are removed from inventories and chests.

## What it adds

- **Ore preparation**: iron ore and lime are crushed, and laid in beds on the bedding floor to be dug as burden.
- **Cold blast furnace**: charged by the box from the top, blown through its tuyeres by a blowing machine, tapped for
  iron and slag at the bottom.
- **Molten metal**: brick canals and taps, pig beds and ladles.
- **Foundry**: the cupola melts pig iron and scrap; parts are drawn at the drawing table, moulded in sand with wooden
  patterns and poured. Most machines of the mod are built from these castings.
- **Wrought iron**: the puddling furnace, the belly helve that shingles its balls, and the hollow fire that
  reheats the iron between workings.
- **Water power**: an iron breast wheel, iron shafts, gears, belts and a flywheel.
- **Machine shop**: a rolling mill for bar, rod and plate, a shear, a lathe, drilling and shaping machines, and machines
  for rivets, bolts and nails.
- **Pipes**: riveted and cast, with valves and passthroughs.

The [wiki](https://exwiki.felled-stars.org/current/iiex/) has a guide with pictures and a page for each machine.

In-game **handbook articles** cover build costs, operating steps and failure modes; all
gameplay numbers live in the `iiex` section of `ModConfig/ex_values.json` (see `IiexConfig.cs`).

## Known incompatibilities

- **SheydersMod** - machines look flatter and differently coloured than the vanilla blocks around them. The
  mod's own textures have no specular maps, and machine bodies that animate are lit as animated meshes, not as
  terrain.

## Code layout

- `BlockNetworkPipe/` - the riveted and cast tiers and the fittings of the pipe network. The base
  `BlockPipe`/`BlockEntityPipe` live in `exlib`.
- `BlockNetworkMolten/` - the molten-metal network, canals, taps, ladles.
- `BlockNetworkEnergy/` - shafting, flywheels, gears and belts.
- `BlockStructures/` - the machines and furnaces of many blocks, by kind. `Boiler/`, `Engine/` and `ManualPump/` are
  Alpha 2 work: `IiexReleases` keeps their blocks and items out of the current release.
- `Recipes/` - code-first grid and smithing recipes.
- `Items/` - the mod's items.
- `Patches/` - Harmony patches into vanilla (anvil pig breaking, filled-mold rack spill,
  tool-mold heat gate, chimney look-at info).
- `Compat/` - other mods' iron-ore registrations for the furnace hoppers.
- `../assets/iiex/` - shapes, textures, lang, handbook pages (blocktypes/items/recipes are
  authored in C# as code-first definitions). This mod is also the one that ships the shared
  `../assets/game/` vanilla lang override.
- `../assets/iiex/sounds/` - the mod's own sound clips; `credits.tsv` beside them names the author, source and
  licence of each.
- `../moddb/` - the mod database page and its logos.
- `../history/` - the codes and saved keys of each version handed out. A test checks the tree against them.

Depends on [Expanded Library](../../lib/README.md) (`exlib`) for the block-network,
multiblock-structure, config, command and recipe-cost frameworks.

## Building

Requires only the .NET SDK - provision the game binaries into the repo first (see the
[root README](../../README.md#building)), then build:

```sh
scripts/exmod.sh provision game   # or scripts/exmod.ps1 on Windows
dotnet build mods/iiex/src/IronIndustryExpanded.csproj
```
