# Expanded Library (`exlib`)

A framework for building [Vintage Story](https://www.vintagestory.at/) mods: block networks,
multiblock structures with completion monitoring and a build outline, a production-machine tick
lifecycle, code-first block, item and recipe definitions, attribute-driven registration, a
source-generated live config system, a headless xUnit test harness that needs no game launch, and a
module system for extending the framework without carrying a `ModSystem` of your own. It adds no
gameplay of its own and is the shared framework of the Expanded mods.

The wiki's [modder pages](https://exwiki.felled-stars.org/modders/) document it.

## What it provides

- **Block networks** (`Networks/`): a generic connected-graph framework with nodes, membership,
  merging, splitting and per-tick dispatch. `ExpandedLib.Industry` registers the pipe, molten-metal
  and mechanical-power networks on it.
- **Multiblock structures** (`Structures/`): completion monitoring, the build outline, highlighting of
  missing parts, and the invisible `structurefiller` block that gives a large machine collision in
  every cell.
- **Production machines** (`Machines/`): the `BlockEntityProductionMachine` base and `MachinePorts`.
- **Registries** (`Registries/`): `[BlockRegister]`, `[ItemRegister]`, `[BlockEntityRegister]` and the
  behavior attributes, the `/exmod` and `.exmod` command root, recipe-cost profiles and per-player
  preferences.
- **Config** (`Config/`): a versioned config store with generated accessors, ranged values,
  migrations and live `/exmod config` editing.
- **Migrations and healing** (`Migrations/`): renamed block and item codes are rewritten as chunks
  load, and a lost block entity is recreated, also through `/exmod heal`.
- **Catalogues** (`Catalogues/`): shared process, material, liquid and storage data, its loaders and
  the load report.
- **Helpers** (`Helpers/`): rotation math, particles and sounds, inventories, variant names and units.
- **Modules** (`[assembly: ExModule]`): an assembly joins a host mod's lifecycle without its own
  `ModSystem`. `ExpandedLib.Industry` is one; see
  [Modules](https://exwiki.felled-stars.org/modders/0.9/Modules/).

## Samples

Each folder of [samples/](https://github.com/ringavirda/vsex/tree/main/lib/samples) is a mod written
against the library, with its own tests.

| Sample | Shows |
| --- | --- |
| `TwinTubBlower` | a mega-block with a mechanical-power port and a gas-pipe node |
| `BurdenMaker` | a mega-block raised through staged construction |
| `RivetedPipes` | a pipe tier of its own |
| `SmokeStack` | a multiblock chimney on the pipe network |
| `SashWeights` | a casting added in JSON |
| `WasherPunch` | machine jobs from job files and from C# |
| `LeverShear` | a machine built in stages on a wooden axle, which works while a player feeds it and loads the axle more then |
| `BrassSconce` | a casting, its pattern and a job on another mod's machine, in JSON alone |

[Bagge Blower](https://github.com/ringavirda/vsex/tree/main/mods/bbm) is a whole published mod built on the
library and on iiex: a blowing machine raised in stages, with its castings and their patterns.

## Supported surface

The public types of `ExpandedLib.*` outside `ExpandedLib.Industry` are the supported contract, listed
on [Supported API](https://exwiki.felled-stars.org/modders/0.9/Supported-API/). `ExpandedLib.Industry`
is public too, but it is the family's content layer and changes without notice.

## Packages

The mod is one download holding `exlib.dll` and `exlib.industry.dll`. For modders:

| Package | What it is |
| --- | --- |
| `ExpandedLib` | the framework, the config and lang source generators and the build plumbing: the game path, provisioning, asset globs |
| `ExpandedLib.Industry` | the content layer |
| `ExpandedLib.Testing` | the headless xUnit harness, for a test project |
| `ExpandedLib.Templates` | `dotnet new` templates for blocks, items, recipes, structures, network nodes, config, migrations, commands and a test project |

The packages are built for the current game version only and carry none of the game's assemblies: a
project references those from its own install.

## Working on it

```
src/        the mod, the Industry layer, the harnesses, the build task and the source generators
tests/      the framework's own suite
build/      the MSBuild files the package ships
samples/    the mods above
templates/  the dotnet new templates
moddb/      the mod database page and its logos
```

Build and test from the repository root; see the
[README](https://github.com/ringavirda/vsex/blob/main/README.md) and
[CONTRIBUTING.md](https://github.com/ringavirda/vsex/blob/main/CONTRIBUTING.md).

MIT licensed.
