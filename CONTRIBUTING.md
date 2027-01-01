# Contributing

## Branches

Day-to-day work lands on `dev`, and pull requests are opened against it. `main` moves by fast-forward
to a commit whose checks passed on `dev`, and tags are cut from `main`.

## Translations and the wiki

[Translating the Expanded mods](mods/iiex/assets/iiex/lang/TRANSLATORS.md) and [Editing the wiki](wiki/README.md) name
the files and the rules.

## Running things

Every task goes through one entry point, `exmod`: `bash scripts/exmod.sh <command>`, or
`pwsh scripts/exmod.ps1 <command>` on Windows. `help` lists the commands and `help <command>`
describes one; [tools/exmod/README.md](tools/exmod/README.md) is the overview.

| Command | What it does |
| --- | --- |
| `build -Tests` | compile the mods and the test projects |
| `test -Filter <expr>` | run the tests the `dotnet test` filter selects; without it, every suite |
| `format` | rewrite with CSharpier, then `dotnet format` |
| `verify` | check the shipped assets with no game running |
| `smoke` | boot a server with the mods and another with the samples, and verify both |
| `check` | format check, build, verify, test and smoke in one pass |

The other suites:

```sh
python3 -m unittest discover -s tools/exmod/tools -p 'test_*.py'        # exmod
python3 -m unittest discover -s tools/workspace/tests                   # lane scripts
(cd tools/vsshape && uv run --extra views --with pytest python -m pytest -q)
(cd wiki/site && pnpm install && pnpm -r test)                          # wiki
```

## CI and releases

The workflows in `.github/workflows` run on pull requests, and on pushes to `dev`, that touch
their paths: `lib.yml` (the framework and its samples), `mods.yml` (`iiex`, `bbm`, `ppex` and `smex`), `tools.yml` (the
command line and the .NET tools) and `wiki.yml` (the site). Game and .NET versions come from
`versions.json`.

A pushed tag releases one product:

| Tag | Publishes |
| --- | --- |
| `lib/v<version>` | the `exlib` zip, the developer bundle and the four packages |
| `iiex/v<version>` | the `iiex` zip |
| `bbm/v<version>` | the `bbm` zip |
| `ppex/v<version>` | the `ppex` zip |
| `smex/v<version>` | the `smex` zip |
| `tools/v<version>` | the `ExpandedLib.Verify` package |

NuGet.org pushes happen only while the repository variable `NUGET_USER` is set.

Before a mod build is handed out it is packed with `exmod pack`, which records it: the codes go into the
files `exmod.json` `shippedCodes` names, and a snapshot of codes and saved keys goes into
`mods/iiex/history/`. Commit both. `bbm`, `ppex` and `smex` are each recorded apart, in the files their own entries of `mods` name. The pack is refused while the version before is in no history, and
`exmod release` fails a mod whose history lacks a released or packed version (`exmod help pack`,
`exmod help release`).

## Versions and the manifest

`versions.json` is the one place that names the game version; a test fails on a copy in code or build
files, and on a mod whose `game` dependency is not the series' `.0`.

`exmod.json` names what the repository holds: the solution, `mods` (in build order), `samples`,
`tests`, `packages`, the live-test mod, test memory and partitions, the coverage floors file and the release
history.

Package versions are central, in `Directory.Packages.props`; a `PackageReference` carries none.

## The API patch

`provision game` makes `IPlayer.IsInInteractionRangeOf` public in the downloaded
`VintagestoryAPI.dll`, so tests can implement `IPlayer`. Only that copy changes; the mods run against
the player's own install. See `tools/exmod/tools/patch-api.cs`.

## Formatting

Braces go on the same line, indentation is two spaces, lines wrap at 80 columns. CSharpier wraps the
lines but only writes braces on their own line, so `format` runs it first and `dotnet format` second.
Use the command, not CSharpier alone. `format -Check` formats and then fails if anything changed; it
needs a clean tree. Keep `max_line_length` in `.editorconfig` equal to `printWidth` in
`.csharpierrc`.

## Comments

Write what a caller needs: what a type or member is and does, units, ranges, defaults, invariants,
constraints on the caller, and a mechanism the code cannot show for itself.

Leave out history, arguments for the design, restatements of the code and remarks about the tests or
the process. In `Migrations/` and `ReleasedCodes*` files, facts about released versions belong.

Plain declarative prose, present tense, third person, plain ASCII, no emphasis tags, no filler
openers.

| Kind | Target |
| --- | --- |
| Class or interface doc | 3 lines |
| Method or property doc | one sentence, 2 lines, plus what the signature does not answer |
| Each `<param>` or `<returns>` | 1-2 lines |
| `//` comment | 1 line |

`CommentStyleGuards` (in `lib/tests` and `mods/iiex/tests`) fails a doc block over 16 lines or 3
paragraphs, a summary over 5 lines and a run of `//` lines over 2.

## C# structure

- File-scoped namespaces; `using` directives outside the namespace, `System` first.
- One public type per file, named after the file.
- `#region` blocks group members by role in long types.
- Tests live with the top mod they touch.
- Definitions are written in C# or in `defs/`, not as hand-written JSON. The build writes iiex's into
  `mods/iiex/assets/iiex/`; commit those files with the change that moves them.
- Vanilla behavior is extended with Harmony patches, never by registering a vanilla class name again.

## License

A contribution is licensed under MIT, the same as the tree; see [LICENSE](LICENSE). What the tree
holds and does not own is listed in [NOTICE](NOTICE).
