# Pipes and Power Expanded (`ppex`)

A [Vintage Story](https://www.vintagestory.at/) mod adding pipe networks and modular
steam power machinery. It is the infrastructure layer of the *Expanded* mod family and
a hard dependency of [Steelmaking Expanded](../smex/README.md).

## What it adds

- **Pipe networks** - iron and steel piping (straights, bends, T/X junctions) carrying
  one medium per network: a gas (air, blast, exhaust, steam) or water. Networks track
  volume, pressure, and a shared temperature; iron pipes burst above 4 atm, steel above
  9 atm; open ends leak.
- **Fittings** - hand valves (sever the line), directional pressure valves (overflow
  above a configurable gate), brick passthroughs/outlets (build structure walls across
  a pipe run; cap an outlet with a vanilla chimney to vent gas), fluid intakes
  (draw fresh water from a pond), and a steam condenser (the only place steam turns
  back into water).
- **Boilers** - the compact **Cornish** boiler (32 L/s steam, 4 atm) and the heavy
  **Lancashire** boiler (48 L/s, 11 atm). Both are raised through right-click
  construction stages over a fire-brick firebox, burn coal piles, and explode if left
  over-pressured.
- **Steam engines** - the low-pressure **Watt** engine (1-3 atm) and high-pressure
  **Cornish** engine (three throttle settings, which start at 4, 5 and 6 atm; above
  7 atm it wears toward a breakdown). Each engine drives one
  attached sub-machine:
  - **MP Generator** - constant-power axle drive for vanilla machines,
  - **Fluid Pump** - moves water into a pressurised output line (boiler feed),
  - **Air Blower** (from Steelmaking Expanded) - makes Blast for the furnace.
- **Pumps that need no engine** - the hand-cranked **Manual Fluid Pump** (2 L/s, without
  pressure) and the axle-driven walking-beam **Mechanical Fluid Pump** (20 L/s per unit
  of axle speed at a fixed 0.5 atm, since the beam lifts the same column at any speed). Both are transfer
  devices over a fluid intake, and both fill a boiler whose fire is out.

In-game **handbook articles** (`Steam Power: ...`) cover build costs, operating steps and
failure modes; all gameplay numbers live in the `ppex` section of `ModConfig/ex_values.json` (see
`PpexConfig.cs`), with recipe and construction costs in the `ppex` section of
`ModConfig/ex_recipes.json`.

## Updating

ppex 0.7.2 needs exlib 0.10.0 and does not load on an older one. Update Steelmaking Expanded to 0.10.2 with it.
Make a copy of the world first. This version is for game 1.22 only.

Do not add [Iron Industry Expanded](../iiex/README.md) to a world with ppex or smex. It closes both mods there: what is
built keeps working, nothing new can be built, and their items are deleted from inventories, from containers and
from the ground.

## Code layout

- `BlockNetworkPipe/` - pipe/valve/intake/condenser blocks and block entities on exlib.Industry's
  pipe network (`PipeNetwork`), with ppex's burst ratings and a joint of their own.
- `BlockStructures/` - boiler, engine, manual-pump and mechanical-pump mega-block
  machines (multiblock structure + right-click construction + animation).
- `ClosedLine/` - closes ppex and smex in a world that has a successor mod.
- `Patches/` - Harmony patches into vanilla (chimney look-at info, waterwheel gearing).
- `BlockMigrations/` - save migrations for renamed block codes.
- `assets/ppex/` - blocktypes, shapes, recipes, lang, handbook pages.

Depends on [Expanded Library](../../lib/README.md) (`exlib`) for the block-network,
multiblock-structure, config, command and recipe-cost frameworks.

## Building

Requires only the .NET SDK - provision the game binaries into the repo first (see the
[root README](../../README.md#building)), then build:

```sh
scripts/exmod.sh provision game   # or scripts/exmod.ps1 on Windows
dotnet build mods/ppex/src/PipesAndPowerExpanded.csproj
```
