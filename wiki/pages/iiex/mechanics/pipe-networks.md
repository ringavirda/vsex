---
title: Pipe networks and pressure
covers: ["iiex:pipe-*"]
order: 7
---

Pipes carry air, flue gas, steam and water between machines. All pipes that touch and fit make one run, and the whole
run has one pressure, one temperature and one thing in it. It does not matter how long it is or which way it turns. What
matters is the ends: a run holds pressure only when each end stands at a machine, a valve or a cap.

How to lay a pipe is in [air supply](/current/iiex/guide/airsupply/), and how to cast one is in
[cast pipes](/current/iiex/guide/castpipes/).

## Pressure

Look at any pipe to read the pressure of the run. The reading is over the open air, so 0 is the same as the air outside.

Each pipe holds 30 L of gas at the pressure of the open air. A machine that blows more in raises the pressure, and a
longer run takes longer to fill. A blower stops raising it at its own limit: the [[Tub Blast Machine]] gives at most 5.2 kPa.
Water cannot be pressed together, so a water run is either filling or full.

A run holds one thing at a time. Two gases mix. Gas and water do not, and a run keeps what it has until it is empty.
If you join two runs that hold different things, the larger one keeps its contents and the other loses them.

Hot gas in a run cools by 2 C a second, and faster when it leaks.

## Riveted and cast

| Pipe | Bursts at | Most air | Most steam or water |
|---|---|---|---|
| riveted | 2.5 atm | 944 L/s | 50 L/s |
| cast | 4.5 atm | 944 L/s | 120 L/s |

Riveted pipe is plate and rivets, and it is enough for the air of any furnace. Cast pipe is for higher pressure. The two
join each other, but the run is only as good as its weakest pipe: one riveted length in a cast run bursts at 2.5 atm.

At its limit a run holds for 30 seconds. Then a pipe bursts and the run is open. Valves and passthroughs never burst.

## Open ends

A pipe that ends in the open leaks, and the block info of the run reads Leaking.

- Gas: 8 L/s at each open end. However hard the machine blows, the pressure does not rise above 0.
- Water: 10 L/s at each open end.

Fit a cap on an end that leads nowhere. Two pipes that do not fit each other do not leak: they stay two runs, and nothing
goes across.

A closed run of water still dries out by about 50 L a day.

## Valves and passthroughs

**Valve.** An empty-hand click on its gate opens or shuts it. A new one is shut. Shut, it parts the run in two, and
each side keeps its own pressure. Open, the pressure evens out over both, so it drops if one side was empty.

**Passthrough.** A length of pipe in a block of brick. It takes the run through a furnace wall without a hole in the
wall. A vanilla chimney on the open top of one draws 16 L/s out of the run and is not a leak.

## What goes wrong

**The pressure stays at 0.** An end is open somewhere in the run. Walk along it and cap the end.

**The pipe reads Empty and the machine runs.** The run is broken between the two, or a valve is shut.

**The pressure rises and the furnace is still short of air.** The blower is at its limit. Turn it faster or set a second
one on the same run. See [[Furnaces and heat]].

**The pressure fell when a valve was opened.** The other side was empty. It comes back as the machine fills both.

**The run carries the wrong thing.** Let it empty first. A run takes something new only when nothing is left in it.
