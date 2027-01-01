---
title: Compatibility
covers:
  - "ppex:boilercornish-*"
  - "ppex:boilerlancashire-*"
order: 7
version: 0.7.2
---

What this mod is built to run beside. Every line below is in the 0.7.2 code. A mod not named here
has no adaptation and no guard, which says nothing either way about whether the pair works.

## What it needs

| requirement | value |
|---|---|
| Expanded Library | 0.10.0 or later |
| Steelmaking Expanded, if you run it | 0.10.2 |
| game | 1.22 |

Run the three Expanded mods as one set. Versions that have drifted apart are the usual cause of
blocks that vanish or refuse to place after an update. This version does not load on an exlib older
than 0.10.0. The other way round works: exlib 0.10.0 runs Pipes and Power Expanded 0.7.1 and
Steelmaking Expanded 0.10.1, so the library can be updated first.

This version is for game 1.22. There are no more builds for 1.20 and 1.21; the last ones, 0.7.1,
stay on the [releases page](https://github.com/ringavirda/exmods-legacy/releases).
Do not edit `modinfo.json` to run a build on another game version: it produces a half-working
install with items missing.

If you update the library and leave an older mod beside it, your world won't open. Expanded Library
0.10.0 needs Pipes and Power Expanded 0.7.1 or later and Steelmaking Expanded 0.10.1 or later, and with an older
one your machines would lose what is in them. That's why the game stops before it loads the world, so
everything in it stays as you left it. In single player you get a window that names the mod that is behind, the
version you have and the one you need. A server shuts down and writes the same message to its log.

To get back in, update the mod it names. If you'd rather stay on your old versions, install an older Expanded
Library instead: 0.8.3 when you have Pipes and Power Expanded 0.7.0 or Steelmaking Expanded 0.10.0, and 0.7.2 when
either of them is older than that. The message tells you which one, unless another of your mods needs a newer library,
because then you can only update. A mod you've switched off doesn't stop the world from opening.

The same happens when you update the game itself to another series, for example to 1.23, before there is a
library for it. Your world isn't opened, so everything you built in it is still there. You can
install the version of the library for that series, or go back to 1.22.

Make a copy of the world before moving it to this version. A world saved on 0.7.1 or later cannot go
back to 0.6.9 or earlier: its pipes would lose their contents, its config would be back at the defaults, and
some pipes might not read their facing.

## Iron Industry Expanded and Steel Industry Expanded

These are the successors, new mods on the same library. Do not add either one to a world you go on
playing with this mod: it deletes this mod's items, those in chests too. Keep a copy of the world if
you try it. With either one installed, this mod and Steelmaking Expanded close in that world. The
machines already built keep working, and nothing new can be built from the two mods:

- their recipes are gone, and their blocks and items leave the creative inventory and the
  handbook, the guide pages included;
- their blocks drop none of their own items when broken; fuel, metal and the vanilla materials of
  a part-built machine still drop;
- their items are deleted from each player's inventories on joining, from chests, racks, ground
  storage and other containers as their chunks load, and from the ground;
- a mechanical fluid pump, twin-tub blower or Bessemer converter already part-built can be
  finished: its pipe stage takes the new line's straight pipe;
- each player sees one chat notice the first time they join.

Some places are not swept, so an item left there stays: blocks of these two mods that hold items;
the inventories of boats, pack animals, armour stands and traders; storage of other mods that is not
a container block; items inside another item, such as a bag in a chest; chunks that never load
again. An item a machine hands out later goes at the next sweep of the place it lands. Remove both
new mods and the line opens again, but the deleted items do not come back.

The two lines' pipes never join: a pipe of this mod beside a pipe of Iron Industry Expanded forms
two runs. A machine's port takes either line's pipe.

## Other mods

Nothing else in this mod adapts to or guards against another mod. There is no electricity anywhere
in the Expanded mods, so nothing here can be wired to another mod's grid. The ore-mod adaptations
(Expanded Matter, IndustrialStory) belong to Steelmaking Expanded and are listed on [its
compatibility page](/current/smex/mechanics/compatibility/).

## Reporting a conflict

A report that gets answered names the other mod and its version, says whether the game was single
player or a server, and carries the crash log or `server-main.log` rather than a video. For broken
audio, name the sound that is looping.
