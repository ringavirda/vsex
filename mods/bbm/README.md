# Bagge Blower

A blowing machine for the ironworks of Iron Industry Expanded: three air cylinders over one crank, on a brick bed six
blocks long, three wide and five high.

You cast its frames, barrels and working parts from your own patterns and machine the ones that need it. Its bed is
made at the workbench from the machine's diagram, bricks and mortar, and you build it up in stages on the spot. Turn it with an iron shaft at one end and lead a pipe from the top of the other: it blows the
blast main as fast as you drive it, about 390 litres of air a second at 30 turns a minute, up to 6.9 kPa.

The handbook page **Bagge Blowing Machine** takes you through the build, the drive and the air. Its drive shaft, crank,
rods and pistons move with the shaft that turns it.

Needs Expanded Library (`exlib` 0.9.0) and Iron Industry Expanded (`iiex` 0.7.0).

The idea of the machine is RozeDoyanawa's.

## For modders

The mod is built on the public API of [Expanded Library](https://github.com/ringavirda/vsex/tree/main/lib) alone. It
takes flasks, pinion, trowel and machine tools from Iron Industry Expanded through its assets, not its code.

| To see how to | Read |
| --- | --- |
| build a large machine in stages | `assets/bbm/blocktypes/blower.json` and `assets/bbm/layouts` |
| take a shaft's power and blow a pipe main | `src/BlockEntities/BlockEntityBaggeBlower.cs` |
| draw the moving parts at the shaft's angle | `src/BlockEntities/BlockEntityBaggeBlower.cs` and [Motion](https://github.com/ringavirda/vsex/blob/main/wiki/pages/exlib/Motion.md) |
| add diagrams, patterns, castings and machining | `assets/bbm/itemtypes`, `recipes` and `config/jobs` |
| draw the castings and their fillings | `castings` and [Casting Tool](https://github.com/ringavirda/vsex/blob/main/wiki/pages/exlib/Casting-Tool.md) |
| hold a job back for a later release | `src/BaggeBlowerModSystem.cs` |
| add a creative tab and a handbook page | `src/BaggeBlowerModSystem.cs`, `assets/bbm/config/handbook` and `handbook` |
| test all of it | `tests` and [Testing Harness](https://github.com/ringavirda/vsex/blob/main/wiki/pages/exlib/Testing-Harness.md) |
