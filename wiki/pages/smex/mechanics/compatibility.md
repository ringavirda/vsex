---
title: Compatibility
covers:
  - "smex:hopperreinforced"
  - "smex:burden"
order: 8
version: 0.10.2
---

What this mod is built to run beside. Every line below is in the 0.10.2 code. A mod not named here
has no adaptation and no guard, which says nothing either way about whether the pair works.

## The other Expanded mods

| mod | version this needs | note |
|---|---|---|
| Expanded Library (exlib) | 0.10.0 or later | a hard dependency. With this mod below 0.10.1 or ppex below 0.7.1 beside it, your world does not open |
| Pipes and Power Expanded (ppex) | 0.7.2 or later | a hard dependency. The furnace, the stoves and the converter all breathe through its pipes |
| game | 1.22 | do not edit `modinfo.json` to run it on another version |

Update the three mods together. Versions that have drifted apart are the usual cause of blocks
missing after an update. This version does not load on an older exlib or ppex. The other way round
works: exlib 0.10.0 runs this mod's 0.10.1 and ppex 0.7.1, so the library can be updated first. Make a
copy of the world before moving it to this version: a world saved on 0.10.1 or later cannot go back to
0.9.9 or earlier.

If you update the library and leave this mod or ppex too old for it, the game stops before it loads your
world, because your machines would lose what is in them. Nothing in the world changes. In single player you
get a window that says which version you have and which one you need, and a server shuts down with the same message in
its log. Update the mod it names and the world opens again. If you'd rather stay on your old versions,
[Pipes and Power Expanded's compatibility page](/current/ppex/mechanics/compatibility/) says which
library to install for them, and what happens when you update the game to another series.

This version is for game 1.22. There are no more builds for 1.20 and 1.21; the last ones, 0.10.1,
stay on the [releases page](https://github.com/ringavirda/exmods-legacy/releases).

## Iron Industry Expanded and Steel Industry Expanded

These are the successors. Do not add either one to a world you go on playing with this mod: this mod
and Pipes and Power Expanded close there. The machines already built keep working, nothing new can be
built from the two mods, and their items are deleted, those in chests too. The full list,
and where items are not swept, is on
[Pipes and Power Expanded's compatibility page](/current/ppex/mechanics/compatibility/). The two
lines' canals never join: a canal of this mod beside a canal of Iron Industry Expanded forms two
networks.

## What this mod patches

Collisions come from shared recipes, so this is the list to check another mod against.

- **Vanilla nugget crushing.** Limonite, magnetite, hematite and galena nuggets crush one for one
  instead of the vanilla average of 0.33. The patch is skipped entirely when Expanded Matter or
  IndustrialStory is loaded, because each owns nugget crushing outright.
- **Vanilla crushed ore.** Crushed iron smelts to an iron bloom at 20 to 1, and crushed stacks go to
  128 instead of 64. Crushed coke from old versions turns back into coke, one for one; its item is still
  declared, but nothing makes it and it is hidden from the handbook.
- **The vanilla tool mold, mold rack and coal pile** are extended by Harmony patch rather than
  replaced, so another mod that touches the same blocks can coexist.
- **ppex's pipe passthroughs and outlets** gain refractory tier variants and their recipes.

Two mods that both rewrite how a nugget crushes do not merely duplicate each other; they can
produce a loop where iron makes more iron. That is the collision to look for in any ore mod.

## Mods the code adapts to

| mod | what the code does |
|---|---|
| Expanded Matter (`em`) | its crushed ores (`crushed-ore-hematite`, `-limonite`, `-magnetite`) are accepted as furnace feed, and this mod stands back from vanilla nugget crushing while it is loaded |
| IndustrialStory | the furnace accepts `crushed-hematite` and `crushed-magnetite`, and `roasted-nugget-iron` and `roasted-crushed-iron` at the roasted premium, and stops accepting vanilla `crushed-iron`, because that mod crushes iron bits into it and the pair would otherwise pay out more iron than went in. This mod stands back from vanilla nugget crushing while it is loaded |
| any mod adding tool molds | any vanilla-style `toolmold-*` block works on a mold pedestal. Anvil and helve hammer molds are cast under a canal tap instead |

## Reporting a conflict

Name the other mod and its version, say whether the game was single player or a server, and attach
the save file or `server-main.log`. A screenshot of a red message is not enough.
