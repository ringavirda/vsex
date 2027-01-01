# Fast-Forward

A furnace burns while the player sleeps. The calendar moves on a sleep, on `/time add`, and while a
chunk is unloaded, but a machine's tick does not: it runs on real time, a fixed interval of seconds,
and only while its chunk is loaded. A machine that ignores the difference stops dead for the night,
and a group of machines that does not keep step drifts apart, a boiler a night ahead of the engine it
feeds.

exlib closes the gap. Every production machine is a **member** of a **group**: the machines and the
block networks (pipes, molten metal, mechanical power) that are joined by what they read and write
through. The group keeps one **cursor**, the calendar time it is simulated up to. When the calendar is
at least one machine second ahead of the cursor, the group replays the missing time in whole machine
seconds, 120 to a game hour, running every member's tick and the networks' steps in a fixed order, as
the live ticks would have. While a group replays, its live ticks and its networks' live steps stand
aside, so no second is simulated twice; a live tick that finds the calendar exactly one machine second
ahead runs, since that second is the one it covers. A gap longer than twelve game hours is stepped for twelve and
the rest is skipped.
A member that joins a group with its own cursor ahead of the group's is skipped by the replay until the group's cursor reaches it.

## Zero config

A block entity that extends `BlockEntityProductionMachine` or `BlockEntityMultiblockMachine` is a
member and needs nothing. Its couplings come from the networks: the one at its own cell when it is a
network node, every network it looks up during a live tick, and, for a multiblock machine, whatever
stands in its layout's cells. The rest is in [Production Machines](Production-Machines).

A group with no member, a pipe run with only pipes, is no group; its networks step live as ever.

## Declarative

A block's `fastForward` attribute is `"replay"`, `"off"` or `"loaded"`. With none, a production machine is
`"replay"`, or `"loaded"` when its mod was compiled against an exlib older than 0.9.0. An `off` block is no member
and no vertex of any group: it keeps its own span of calendar time, `TickGameHours`.
A `"loaded"` block is no member either and works only while it is loaded: each tick covers its own
seconds at the calendar's speed, so a sleep speeds it and an unload or a `/time add` gives it nothing.

A block entity that registers a tick of its own joins by declaring `exlib.FastForward` and implementing
`IFastForwardMember`: `FastForwardStep(dt)` is the tick, `FastForwardIntervalMs` its interval,
`FastForwardCouplings` the positions it reads straight from the world, and `FastForwardSettled` is
`false` while a grace or delay timer runs (`true` by default).

## Explicit

A block entity that registers its own tick adds `BEBehaviorFastForward` in its constructor, in place of
`RegisterGameTickListener`:

```csharp
public MyBlockEntity() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnTick, 1000));
}
```

The behaviour registers the tick, holds it while the group replays, steps it in the replay, and saves
`ff_cursor`, `ff_portsOff` and `ff_peersOff` with the block entity, the positions as offsets from its cell. The
`dt` of a live tick is at most twice the interval, so a server that stalled hands no long step; the time a chunk
was unloaded or a night was slept is replayed in full, up to the twelve hours. A direct block entity lookup inside a
tick goes through `MachinePorts.BlockEntityAt<T>`, which records the position as a coupling.

## A group with a member away

A group with a member in an unloaded chunk is **frozen**: its loaded members' live ticks and its
networks' steps stand aside, its cursor stops, and nothing is replayed. When the last absent member
loads, the whole gap replays together. This is the rule vanilla's mechanical networks follow.

A member leaves its group's registry as absent on `OnBlockUnloaded` and for good on `OnBlockRemoved`.
After a restart the group is remembered from `ff_peersOff`, the positions of the other members when the
machine was saved: a peer whose chunk has not loaded holds the group frozen, and a peer whose chunk
loads and holds no member is dropped.

`FastForward.IsFrozen(world, pos)` is true while the block entity at `pos` is in a frozen group, false for a
position in no group and on the client. A block entity that hosts `BEBehaviorProductionMachine` directly gets
its `ff_portsOff` and `ff_peersOff` saved by the behaviour; the two machine base classes save their own.

## Testing

`TestWorld.Tick` drives the replay through `BlockNetworkModSystem.ListenerTick`. `AdvanceHours` moves
the calendar. `UnloadChunkAt(pos, unloadEntities: true)` and `LoadChunkAt` model a member leaving and
returning; see [Testing API Reference](Testing-API-Reference). `FastForwardGroupOf(pos)` reads the member
positions of the group holding `pos`, and `ReplayedSteps(pos)` the steps its replay has run.

## Related pages

- [Production Machines](Production-Machines) - the cursor, `FastForwardMode` and `TickGameHours`.
- [Block Networks](Block-Networks) - the networks a group sits on.
- [Helpers & Renderers](Helpers-and-Renderers) - `GameTime` and `FastForward`.
