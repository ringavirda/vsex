# Translating the Expanded mods

Thank you for translating! This page covers **Iron Industry Expanded**, **Expanded Library** and the **Bagge Blower**.
English is the source. Russian and Ukrainian are kept with it; every other language is welcome, a part of one too:
whatever is not translated shows in English.

## The files

| What | Where |
| --- | --- |
| Iron Industry Expanded: names, messages, tooltips | `mods/iiex/assets/iiex/lang/en.json` |
| Iron Industry Expanded: handbook articles | `mods/iiex/assets/iiex/handbook/en/` |
| Iron Industry Expanded: world settings | `mods/iiex/assets/game/lang/worldconfig-en.json` |
| Expanded Library: units, commands, shared messages | `lib/src/ExpandedLib/assets/exlib/lang/en.json` |
| Bagge Blower: names and messages | `lib/samples/BaggeBlower/assets/bbm/lang/en.json` |
| Bagge Blower: handbook article | `lib/samples/BaggeBlower/assets/bbm/handbook/en/` |

Copy the English file or folder and name the copy by the game's code of your language: `de.json`, `handbook/de/`,
`worldconfig-de.json`. Start with Expanded Library, which is short and holds the units, then the names of Iron Industry
Expanded, then its handbook.

The wiki is a text of its own, in English only: [Editing the wiki](../../../../../wiki/README.md).

## Rules

- **Translate values, never keys.** `"item-hammer": "Hammer"` keeps `item-hammer`. That goes for keys that end in `*` or
  start with `game:` too.
- Keep every placeholder, in the order your language needs: `{0}`, `{1:0.#}`, `{2:F0}`. The part after the colon stays
  as it is.
- `{p0:no steps|# step|# steps}` picks a form by a number, and `#` is the number. Translate the words and use the forms
  your language has, parted by `|`.
- Keep commands as they are typed: `.exmod network hi`, `/exmod config iiex`.
- Save the files as UTF-8.

## Handbook articles

- An article is one `.vtml` file. Keep its file name. Its title is in the lang file, under `handbook-<name>-title`.
- Keep the markup: `<strong>`, `<i>`, `<br>` and `<a href="...">`. Translate the text between the tags.
- Never change what stands in `href="..."`, neither `handbook://` nor `handbooksearch://`.
- `<hk>rightmouse</hk>`, `<hk>ctrl</hk>` and `<hk>shift</hk>` show the player's own keys. Do not translate what is
  inside: the game would draw a question mark.

## Units

The units are the `unit-*` keys of Expanded Library, and you may translate them. Messages take a value with its unit
already in it, so `{0}` may stand for `2 atm`.

Handbook articles are written in metric. For a player who chose imperial units the mod finds each number with a unit in
the text and converts it, so write the unit exactly as in your `unit-*` keys: if `unit-litres` is `л`, write
`30 л`. A range has its unit once, at the end: `2-4 atm`. A unit written another way stays metric.

## Trying it

Unpack the mod's zip in the game's `Mods` folder as a folder of its own, take the zip away, put your files in the same
place under `assets/`, and start the game in your language. A mistake in a `.json` file, such as a missing comma or
quote, shows in the game's log.

## Sending it

Open a pull request against the `dev` branch of [ringavirda/vsex](https://github.com/ringavirda/vsex), or send the files
to fallenstar1975 on Discord. Both ways are fine, and so is an unfinished translation.
