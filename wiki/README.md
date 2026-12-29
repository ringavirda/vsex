# Editing the wiki

The wiki at [exwiki.felled-stars.org](https://exwiki.felled-stars.org/) is built from the files here. A correction, a
clearer sentence or a missing step is welcome, and needs nothing installed.

## The short way

1. Open the page on the wiki and follow **Edit this page** at its foot. It leads to the file the text comes from.
2. Press the pencil on GitHub, change the text and propose the change. GitHub makes your own copy of the repository.
3. Open the pull request against the `dev` branch.

No GitHub account? Write what is wrong in the mod's comments, or to fallenstar1975 on Discord.

## Where the text is

| Page | File |
| --- | --- |
| Guides of Iron Industry Expanded | `wiki/pages/iiex/guide/` |
| Machines and stations | `wiki/pages/iiex/machines/` and `wiki/pages/iiex/stations/` |
| Blocks and items | `wiki/pages/iiex/blocks/` and `wiki/pages/iiex/items/`, where a page has a text of its own |
| How things work | `wiki/pages/iiex/mechanics/` |
| Bagge Blowing Machine | `wiki/pages/bbm/` |
| Pages for modders | `wiki/pages/exlib/` |
| Name and description of a block or item | the mod's `lang/en.json` |

The wiki is in English. To translate the mods, read
[Translating the Expanded mods](../mods/iiex/assets/iiex/lang/TRANSLATORS.md).

## Rules

- A page is Markdown. `:item[iiex:cast-tuyere]` shows an item with its name, and `[[Belly Helve]]` links to the page of
  that name.
- The block between the `---` lines at the top names the page and what it shows. Leave it as it is.
- Lines that start with `::` or `:::` draw a picture, a plan or a box. Leave them, and change the text between them.
- Costs, recipes and most numbers are filled in from the mod itself. If one is wrong on the page, it is wrong in the
  mod: report it.
- Write what the player does and sees, in short sentences.
- `_generated/` and `images/` are made by tools and are not edited by hand.

Building the site on your own computer is in [site/README.md](site/README.md).
