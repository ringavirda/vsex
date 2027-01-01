---
title: Pipe networks and pressure
covers: ["iiex:pipe-*"]
order: 7
---

Pipes carry air from your blower to your furnaces. All the pipes that are joined together make one run, and the whole run has the same pressure and temperature. It doesn't matter how long it is or how often it turns. What matters is the ends. A run only holds pressure if every end is at a machine, a valve or a cap.

In this version of the mod you only use pipes for air. The pipes can also carry steam and water, but nothing you can build yet makes or uses them.

For how to lay a pipe, see [air supply](/current/iiex/guide/airsupply/), and for how to cast one, see [cast pipes](/current/iiex/guide/castpipes/).

## Pressure

Look at any pipe to see the pressure of the run. It's measured against the air outside, so 0 means the same pressure as outside.

A machine that blows air into the run raises the pressure. A longer run takes longer to fill, because each pipe holds 30 L of air at normal pressure. Every blower has a limit. The [[Tub Blast Machine]] can't raise the pressure above 5.2 kPa.

Hot gas in a pipe cools by 2 C a second, and faster if the pipe leaks.

## Riveted and cast

Riveted pipe is made from iron plates and rivets, and it's enough for the air of every furnace. Cast pipe carries air just as well, but it's meant for steam, which comes in a later version. You can join the two kinds in one run.

Neither kind can burst in this version, and there's no limit to how much air a pipe lets through. What you get at the furnace depends on your blower and on whether the run leaks.

## Open ends

If a pipe ends in the open, it leaks, and the block info says Leaking. Each open end loses 8 L of air a second, and the pressure doesn't rise above 0, however hard the machine blows. Put a cap on every end that leads nowhere.

If two pipes don't fit each other, they don't leak. They're simply two separate runs, and no air goes across.

## Valves and passthroughs

**Valve.** Right click its gate with an empty hand to open or shut it. A new valve is shut. When it's shut, it splits the run in two, and each side keeps its own pressure. When you open it, the pressure evens out, so it drops if one side was empty.

**Passthrough.** This is a pipe inside a block of brick. You use it to take the pipe through a furnace wall without leaving a hole. If you put a vanilla chimney on the open top of a passthrough, the chimney pulls 16 L/s out of the run. That doesn't count as a leak.

## What goes wrong

**The pressure stays at 0.** One end of the run is open. Walk along it and cap the end.

**The pipe says Empty, but the machine is running.** There's a gap between the two, or a valve is shut.

**The pressure is up, but the furnace still doesn't get enough air.** If the pipe is below 5.2 kPa, turn the blower faster or add a second one to the run. At 5.2 kPa neither helps, because that's the most a tub blast machine can do. This happens on coke. The furnace still works, only slower and cooler. See [[Furnaces and heat]].

**The pressure dropped when you opened a valve.** The other side was empty. The pressure comes back as the machine fills both.

## Steam and water

You don't need this section yet. It describes what the pipes already do with steam and water.

A run holds one thing at a time. Two gases mix, but gas and water don't. If you join two runs that hold different things, the larger one keeps what it has and the other loses it. A run only takes something new when it's empty.

You can't press water together, so a water run is either filling or full. It loses 10 L/s at each open end, and even a closed run dries out by about 50 L a day.
