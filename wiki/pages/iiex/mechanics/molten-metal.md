---
title: Molten metal and casting
covers: ["iiex:molten-canal-*", "iiex:molten-shankladle-*", "iiex:casting-*", "iiex:greensand", "iiex:pattern-*", "iiex:slag*", "iiex:powderedslag"]
order: 4
---

You can't carry liquid iron in a bucket. It runs out of the furnace tap into a canal, along the canal from block to block, and into a mold, a casting bed or a ladle at the end. It stays liquid for hours. So if it stops on the way, the cause is nearly always a gap, a full block or old metal that has gone solid.

For how to lay a canal, see [molten canals](/current/iiex/guide/moltencanals/), and for how to cast, see [sand casting](/current/iiex/guide/sandcasting/).

## How metal runs

| Holder | It holds |
|---|---|
| canal piece | 110 units |
| canal start | 220 units |
| canal tap | 55 units |
| shank ladle | 600 units |
| ladle on its standards | 28,400 units |

Metal moves from each canal block to the next one that holds less, up to 100 units a second. On a level canal it runs all the way to the end. When you stop pouring, 10 units stay behind in every block.

You can't turn a canal on or off, and at a branch the metal goes both ways. When the end is full, the canal fills up behind it, all the way back to the canal start.

If you want the metal to go only one way, close the other branch with a canal plate. Hold the plate, with a hammer in your off hand. Aim at a canal piece near the joint, then sneak and right click. You see the plate at the joint before you place it. If it can't go there, it shows red and tells you why. To take it out again, use tongs. You can put a plate in while the metal is running, and you don't lose any. You can't put one in or take it out once the metal round it has gone solid.

A level canal can't take metal down to a lower level. For that you need the slope runner. It's ten blocks long and drops one block, and it empties by itself when you stop pouring. You can't put a plate in it, so close the level piece in front of it.

You can't mix two metals. If there's still copper in a canal, iron won't go in until the copper is out.

## How long it stays liquid

Metal loses heat through its surface, so a deep pool stays hot longer than a thin one. Iron that leaves the furnace at 1500 C stays liquid for about this long:

| Where it stands | Hours of game time |
|---|---|
| in a canal | 5 |
| in a full shank ladle | 18 |
| in a full ladle on its standards | 60 |

If you put a piece of charcoal or coke on a shank ladle, or two on the standing ladle, the metal stays liquid twice as long. In sand and on the ground, metal cools faster.

Pig iron goes solid under about 860 C and cast iron under 900 C. While metal is still liquid, you can push it along with a puddler's paddle. Once it's solid, hold right click on it with a crowbar to break it out. You can also use a chisel, with a hammer in your off hand, but only when the metal is hard, under about 350 C. You get the metal back as bits, one for every 5 units. If there are fewer than 5 units left, you get nothing.

## Molds and burns

You can't pour metal hotter than 1340 C into a small tool mold of fired clay, and you can't pour pig iron or cast iron into it at any heat. Metal from a vanilla crucible never gets that hot, but iron straight from a furnace does. Use an iron mold for that. The large clay molds for the anvil and the helve hammer can take any metal.

You can pick up an iron mold while it's full, but be careful:

- It burns you while the metal in it is over 200 C. Heavy leather gloves protect you, but tongs don't.
- It spills if you put it away while the metal is liquid. Take it with an empty hand and keep it in your hand until you set it down.

You can't pick up a full vanilla clay mold, just as in vanilla, unless the server has turned that on. See [[Settings for server owners]].

## Spilled metal

If metal misses its mold, it makes a puddle on the floor. When it's hard, break it out in the same way as in a canal. How much you get back depends on the floor:

| Floor | You get back |
|---|---|
| cast iron, sand | all of it |
| stone, brick | three quarters |
| soil, gravel, wood | one quarter |

A wooden floor also catches fire. If you spill metal over water or a deep drop, you lose it. When there's no more room on the floor under a canal tap or a ladle, the metal stops running and the rest stays where it was.

## Casting in sand

Everything depends on the pattern. Its tooltip tells you which flask it fits, which metals you can pour and how hot the metal has to be. A casting comes out as bits when:

- the metal was colder than the pattern needs,
- you poured a metal that the pattern doesn't take,
- you poured a hollow part without its core.

If you stop pouring for more than 6 seconds, the piece that was filling comes out as scrap. The game calls this a cold shut. If you run out of metal, you get the pieces that were already full, and bits for the rest.

## What goes wrong

**Nothing comes out of the furnace tap.** There's no canal start, ladle or ladle support under its spout, or the canal is full all the way back to the start.

**The metal stops halfway.** There's a gap in the canal, a plate in a joint or a block of solid metal. Look at each block to see what's in it.

**The chisel doesn't work.** The metal is solid but still hot. Use a crowbar, or wait.

**The metal goes into the wrong branch.** A canal always fills both. Put a plate in the joint of the branch that should stay empty.

**You can't pour into the clay mold.** The metal is hotter than 1340 C, or it's pig iron or cast iron. Use an iron mold.

**The mold is empty.** Somebody put it away while the metal was liquid, and the metal ran out onto the floor.
