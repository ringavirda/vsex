# Commands

A chat command is how a player or a server admin reaches into a mod while the game runs: a line
typed into chat that your code answers. The game lets any mod claim any top-level name, and that is
the problem. Install six technical mods and a player has six roots to learn, each spelled to its
author's taste, and the seventh mod that wants `/config` finds the name taken.

exlib claims one root for the whole family and hands it out: **`/exmod`** on the server and
**`.exmod`** on the client. The game keeps a separate command table per side, and by its convention
a leading slash goes to the server while a dot stays in the player's own client. Any mod can hang a
sub-command off that root, not only the family ones. The root is created on demand by whichever mod
registers first, so load order between mods does not matter.

Two of the built-in sub-commands need no code from you at all. Declare a
[manageable config](Config-System) or a [recipe profile](Recipe-Costs) and it shows up under
`/exmod config` or `/exmod recipes`, listed by your mod id. This page covers what ships, how to add
a sub-command of your own, and the shortcut for the shape most of them take.

## The `exmod` root

`ExmodCommand` builds the root itself, on both sides: its `[CommandRegister(Side = Universal)]` tag
is what tells exlib to register it on each. Typed on its own the root prints help, because all the
behaviour lives in sub-commands. exlib ships these:

| Command | Side | What it does |
| --- | --- | --- |
| `/exmod config [<mod> [<value> [<new>]]]` | server | Edit any [manageable config](Config-System) value live. |
| `/exmod recipes [<mod> [<level>]]` | server | Switch a mod's [recipe-cost level](Recipe-Costs). |
| `/exmod verify [<mod>]` | server | Run the [content checks](Checks) - dangling codes, missing lang, pinned network nodes - for one mod or all. |
| `/exmod heal` | server | Sweep loaded chunks and recreate orphaned block entities ([healing](Migrations-and-Healing)). |
| `/exmod molten <metal> <units> [temperature]` | server | Fill the held vessel (an `IMoltenFillable`, such as iiex's shank ladle), or else the `ILiquidMetalSink` you look at (a cell of a multi-block flask pours into the flask, at the spot you look at), with molten metal; for a creative or op player. `<metal>` is a metal token such as `iron` or a full ingot code, the temperature defaults to the melting point plus 100 C, slag to 1500 C, and the reply says how many units went in. |
| `/exmod record start [touched]`, `/exmod record mark [<note>]`, `/exmod record stop` | server | Needs the dev tools mod (`exlibdev`), a file of every exlib release on GitHub. Record a play session of both sides to a zip in `PlayRecordings` in the player's data folder: their actions, the blocks and machines within 16 blocks, chat, log lines and the mod list, with a screenshot at each mark. `touched` keeps only the blocks they touch. After `/exmod config exlibdev AllowPlayRecorder false` only a player with `controlserver` can start it. |
| `.exmod record start`, `.exmod record mark [<note>]`, `.exmod record stop` | client | Needs the dev tools mod. The same for the player's own client alone; needs no server setting. A recording is stopped by the form that started it. |
| `.exmod network hi` / `.exmod network unhi` | client | Toggle the transparent per-network colour highlight ([block networks](Block-Networks)); requires `controlserver`. |
| `.exmod measure [metric\|imperial]` | client | Switch the display unit system ([preference](Registries)). |
| `.exmod motionpause [0\|16\|32\|48\|64\|96\|128]` | client | Show or set how many blocks away the moving parts of machines stand still; 0, which is never, at first ([preference](Registries)). |
| `.exmod sound [0-3]` | client | Show or set the volume of the Expanded machine sounds, in tenths; 1 is normal and up to 3 is louder than recorded ([preference](Registries)). |

Both roots require only `chat`, so any player can read the help. Each server sub-command states its
own privilege: `config`, `recipes`, `verify`, `heal` and `scenario` require `controlserver`, so an
ordinary player on a multiplayer server cannot reach them, while `molten` is open to a creative
player and checks creative or `controlserver` itself. `record` is open to every player unless the server keeps it to `controlserver`; a survival player without `controlserver` is first shown what it keeps and asked to choose. Of the client sub-commands, `network` requires
`controlserver` and the server drops a highlight request from any other player, since the view shows
every network in the world; the others change nothing outside
the player's own client.

`scenario` and `probe` come with the dev tools mod and are registered only on a server whose environment
holds `EXMOD_LIVE=1`, which the `exmod` launcher sets on every client and server it starts.
With `EXMOD_HAND=client` beside it, `scenario` acts through the first joined player, in survival at the default reach, moved by the
`IScenarioHand` a client mod registered in `ScenarioHands.Registered`; with none registered the run fails.
An `ignite` step holds a lit torch, or the stack of its `with`, on the block with its `keys` down; its `control` or
`face` names where on the cell of `at` the flame is held, and a block that lights inside the ask, refusing the hold
while its block or saved state changes, counts as lit.

A scenario named `<name>@<step>` runs only up to that top-level step and the `expect`s right after it. The server does the steps before the
last `place` at or before the step, and ends their waits of fixed seconds once the `expect`s after them come to hold.

`/exmod config` and `/exmod recipes` are mod-agnostic. They list mods, not commands: any mod that
registers a manageable config or a recipe profile appears in them by its mod id, and there is no
per-mod command code anywhere.

## Adding your own sub-command

A sub-command is a class, not a call you make from somewhere. Implement `IExSubCommand`, tag it
with the side it belongs on, and point `ParentName` at `"exmod"`. exlib finds the class, resolves
the parent and hands it to you to build onto:

```csharp
[SubCommandRegister(Side = EnumAppSide.Server)]
public sealed class StatusSubCommand : IExSubCommand
{
    public string ParentName => "exmod";
    public void Register(ICoreAPI api, Mod mod, IChatCommand parent) =>
        parent.BeginSubCommand("status").HandleWith(args => TextCommandResult.Success("ok")).EndSubCommand();
}
```

Two more calls chain onto `BeginSubCommand` the same way.
`.WithDescription(Lang.Get(mod.Info.ModID + ":command-status-desc"))` is the line a player reads in
the help listing, pulled from your lang file so it translates. It is worded once, when the command
registers, so a server-side description is in the server's language.
`.RequiresPrivilege(Privilege.controlserver)` gates a sub-command that changes server state; the root
asks only for `chat`, so a server sub-command without it is open to every player.

A reply is worded per call, in the caller's language: `Lang.GetL(args.LanguageCode, key, ...)`.
The game sets `args.LanguageCode` to the player's language, or to the server's own for the server
console. `Lang.Get` words the reply in the server's language for every player. A bare key left in
`StatusMessage` with its arguments in `MessageParams` reaches a player worded only when it is one
line, and the server console prints the key as it stands.

A client-side sub-command carries `[SubCommandRegister(Side = EnumAppSide.Client)]` instead and
casts `api` to `ICoreClientAPI` for the client-only API. Put it on the client when it changes only
what this one player sees, such as a rendering toggle or a display unit.

Nothing registers itself: something has to scan your assembly for the tagged classes. A mod system
derived from `ExModSystem` already does, in its `StartServerSide` and `StartClientSide`. Keep an
entry point of your own and you make the call yourself, once per side:
`CommandRegistry.RegisterAll(api, Mod, GetType().Assembly)` - see **[Registries](Registries)**.

## Your own /exmod sub-command for a registry

A sub-command that manages a set of things nearly always has the same three moves: list every code,
show one, set something on it. `/exmod config` and `/exmod recipes` are both exactly that, over an
`ExKeyedRegistry` - the framework's string-keyed lookup, one entry per mod. Derive
`RegistrySubCommand<T>` instead of implementing `IExSubCommand` and the three moves, their argument
parsing and their messages come with it; you write only what differs:

```csharp
public sealed class MyThingsSubCommand() : RegistrySubCommand<MyThing>(
    "mythings", "mymod:command-mythings-desc",
    () => MyThings.Codes, code => MyThings.TryGet(code, out var t) ? t : null) {
    protected override string Describe(MyThing t) => t.Code;
    protected override TextCommandResult Set(MyThing t, string[] args) => /* ... */;
    // NoneRegisteredKey, ListHeaderKey, UnknownCodeKey: three more lang-key overrides, same shape.
}
```

`Set` sees the words typed after the code - none of them means "show this entry", so a command that
needs no separate show step can treat that case as the read. While it runs, `CallerLanguage` names
the caller's language (the server's own for the console): word the reply with
`Lang.GetL(CallerLanguage, ...)`, as the list, the empty list and the unknown-code line are worded.
Read outside `Set`, `CallerLanguage` throws `InvalidOperationException`. `.exmod measure` is not built this way:
it edits one preference chosen at registration, not an entry picked from a registry by code, so it
stays a plain `IExSubCommand` alongside `verify`, `heal`, `molten` and `network`.

## VTML pitfall in command output

Chat output is rendered as **VTML**, the game's own markup for chat and handbook text. A literal
`<` opens a tag and silently eats the rest of the message, so a usage string like
`Usage: /exmod config <mod>` truncates at `<mod>` and the player sees half a sentence, with no error
anywhere to explain it. Use square brackets instead - `Usage: /exmod config [mod]` - in any
command-result or usage text. Vanilla's `<hk>` is a hotkey-code tag and renders `?` for command
strings, so do not reach for it to wrap a command; `<strong>` is the one you want.

## Related pages

- [Registries](Registries) - `IExCommand` / `IExSubCommand` and `CommandRegistry`.
- [Config System](Config-System) - what `/exmod config` edits.
- [Recipe Costs](Recipe-Costs) - what `/exmod recipes` switches.
