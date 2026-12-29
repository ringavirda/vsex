# exmod

The command line for this repository: provision .NET and the game, build, test, format, check assets,
render shapes, run a client or a server, and package. `exlib-verify` (`../verify`) is the asset checker
it runs.

```sh
bash scripts/exmod.sh help              # every command, grouped
bash scripts/exmod.sh help <command>    # one command and its flags
```

`scripts/exmod.sh` and `scripts/exmod.ps1` start `exmod.ps1` here with the repository as its root.
`exmod.sh` uses `$PWSH`, else `pwsh` on `PATH`, else installs one into `.dotnet/tools`.

## Commands

| Command | What it does |
| --- | --- |
| `setup`, `provision` | fetch .NET, the game and dependency mods |
| `build` | compile the mods, `-Tests` the test projects too |
| `test`, `results` | run the suites; print a recorded run's verdict |
| `format`, `verify`, `check`, `clean` | rewrite; check assets; the whole gate; delete build output |
| `smoke`, `scenario`, `worlds` | boot a server and verify it; run live scenarios; load saved worlds |
| `client`, `server`, `stage`, `logs` | run the game with the mods; copy them into a Mods folder; follow a log |
| `render`, `schematic`, `scene`, `block`, `item`, `item-views`, `shapes-build`, `shapetool` | the shape tool |
| `pack`, `bundle`, `nuget`, `codes`, `release` | mod zips (`pack -Playtest` adds the live mod, `pack -Sample <id>` zips one sample alone), the developer bundle, packages, shipped codes, release checks |

The mods and the samples are two sets, because the samples collide with the mods they copy. `client`,
`server`, `stage`, `scenario` and `worlds` take the mods; `-Samples` takes the samples. `smoke` boots
both, each on its own server.

## Formatting

`format` skips a C# file that an earlier run left with the content it has now and prints how many it skipped;
`-Since <ref>` narrows it to the files changed since `<ref>`. The record is `~/.cache/exmod/formatted`
(`EXMOD_FORMAT_CACHE`), shared by every checkout. It holds for the versions of CSharpier and the .NET SDK and
for the `.editorconfig`, `.csharpierrc` and ignore files in reach of the file. `-Check` and `-NoCache` skip
nothing.

## Packing

`pack` zips each mod's publish output. For a mod that declares releases (`[assembly: ExShips]`) it then
leaves out of the zip the asset files and lang lines that only withheld content uses, and cuts withheld
variants from the block and item files the build wrote; the tree, dev runs, tests and setups keep
everything. What goes is worked out from what reaches a file: the definitions, the asset files and the C#
string literals. A file in doubt stays and is printed. A shape, texture, sound or layout that nothing reaches
stays too: their count is printed. `-Verbose` lists what was left out and what nothing reaches.
`EXLIB_RELEASE=all` or `*` keeps everything. The dll is packed whole. A mod that declares no release, and a
repository without exlib's sources, are packed untrimmed.

`pack -Sample <id>` builds and zips that one sample the same way into `dist/Samples/<gameVersion>/`, for a
sample released as a mod of its own. It packs no mod and no other sample, records no shipped codes, and is
refused when the sample's modinfo names another version of a mod here than that mod's own.

## Launching and debugging

`client` runs the game from the user store (`%LOCALAPPDATA%\exmod` on Windows,
`~/Library/Application Support/exmod` on macOS, `~/.local/share/exmod` on Linux), with its data in
the store's `data/default`. `provision game -Version 1.22 -Kind client` installs one. In WSL with
interop it is the Windows client; `-Linux` keeps the Linux one.

The configurations in `.vscode/launch.json` run it under the debugger.

## Layout

```
exmod.ps1   the dispatcher, the manifest readers and help
exmod/      one file per stage
pack/       the packaging build (Cake Frosting)
tools/      the API patch, the coverage gates and the Python tests
```

What the repository holds is read from `exmod.json` at its root.
