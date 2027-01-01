# Fallenstar's Expanded mods

[Vintage Story](https://www.vintagestory.at/) mods of the Expanded family, the framework they are
built on and the tools that build them, in one tree.

| Path | What it holds | Its own page |
| --- | --- | --- |
| `lib/` | Expanded Library (`exlib`): the framework mod, its NuGet packages, templates and samples | [lib/README.md](lib/README.md) |
| `mods/iiex/` | Iron Industry Expanded (`iiex`): a 19th century ironworks, in alpha | [mods/iiex/README.md](mods/iiex/README.md) |
| `mods/bbm/` | Bagge Blower (`bbm`): a blowing machine for iiex, and the example mod of the library | [mods/bbm/README.md](mods/bbm/README.md) |
| `mods/ppex/` | Pipes and Power Expanded (`ppex`): pipes, boilers and steam engines | [mods/ppex/README.md](mods/ppex/README.md) |
| `mods/smex/` | Steelmaking Expanded (`smex`): the hot blast furnace and the Bessemer converter, on ppex | [mods/smex/README.md](mods/smex/README.md) |
| `tools/exmod/` | `exmod`, the one command line for this repository | [tools/exmod/README.md](tools/exmod/README.md) |
| `tools/shapes/` | the shape tool: renders shapes and layouts with no game running | [tools/shapes/README.md](tools/shapes/README.md) |
| `tools/verify/`, `tools/assets/` | `exlib-verify`, the asset checker, and the asset store it reads | |
| `tools/vsshape/`, `tools/workspace/`, `tools/family/` | shape geometry and lints, worktree lane scripts, content helpers | |
| `wiki/` | the wiki's pages, drawings and site | [wiki/site/README.md](wiki/site/README.md) |
| `versions.json` | the game version, the .NET target and each product's version | |

The wiki is served at [exwiki.felled-stars.org](https://exwiki.felled-stars.org/).

To translate the mods, read [Translating the Expanded mods](mods/iiex/assets/iiex/lang/TRANSLATORS.md). To
change a wiki page, read [Editing the wiki](wiki/README.md).

## Building

The mods are built for Vintage Story 1.22; `versions.json` names the exact version. You need Git and
the .NET 10 SDK (`global.json`). The launcher installs PowerShell 7 through `dotnet` when the machine
has none, and the game's server files are downloaded on first use, with no game licence. The shape
tool's tests also need the client's textures:
`bash scripts/exmod.sh provision game -Version 1.22 -Kind client -Dest .game/1.22`.

```sh
bash scripts/exmod.sh setup      # .NET, the game files, restore
bash scripts/exmod.sh build      # compile the mods
```

On Windows, `pwsh scripts/exmod.ps1` takes the same commands.

## Testing and running

```sh
bash scripts/exmod.sh test -Filter FullyQualifiedName~VersionTableGuards   # some tests
bash scripts/exmod.sh test       # every .NET suite
bash scripts/exmod.sh smoke      # boot a dedicated server with the mods and verify it
bash scripts/exmod.sh server     # a server to play on
bash scripts/exmod.sh client     # the game client with the mods (needs the game)
bash scripts/exmod.sh help       # every command
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

MIT, see [LICENSE](LICENSE). It covers the whole tree: code, assets, wiki text and art.
[NOTICE](NOTICE) lists what the tree holds and does not own.
