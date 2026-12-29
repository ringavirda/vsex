# Handbook Pages

A text page of the survival handbook written as two files: a descriptor that names the page, and its text in a
file of its own for each language. It takes no code and no lang entry for the text. The mod needs exlib.

## The files

| file | what it holds |
|---|---|
| `assets/<domain>/config/handbook/<page>.json` | the descriptor, as the survival mod reads it |
| `assets/<domain>/handbook/<language>/<page>.vtml` | the text, under the descriptor's file name |

The descriptor names the page and the lang key of its title. iiex's `config/handbook/09-sandcasting.json`:

```json
{
  "pageCode": "iiex-sandcasting",
  "title": "iiex:handbook-sandcasting-title"
}
```

| field | type | what it does |
|---|---|---|
| `pageCode` | string | the page's code, the target of a `handbook://` link |
| `title` | lang key | the title, translated in the mod's lang files |

The text is the game's VTML markup, written as it is, with no escaping. The start of
`handbook/en/09-sandcasting.vtml`:

```html
In <strong>sand casting</strong>, iron runs into a hollow in damp sand and sets there. It gives you pigs, the bars that
the cupola and the puddling furnace work up, and the cast parts of machines. Before it you need <a
href="handbook://iiex-blastfurnace">The Cold Blast Furnace</a> for the iron and a canal to bring it, from <a
href="handbook://iiex-moltencanals">Molten Metal: Canals, Taps and Ladles</a>.
```

## What is read

- The page shows the file of the player's language, else the `en` file. A descriptor with neither keeps the
  text the game built from it.
- A run of line breaks, tabs and spaces is one space, so only the markup breaks a line: write `<br><br>`
  between paragraphs. A non-breaking space is kept.
- Pages are listed in the order of the descriptors' asset locations; a number at the start of the file name,
  as in `09-sandcasting`, orders one mod's pages.
- A page code belongs to one domain. When two domains give the same code, the page of the first in asset
  location order is kept and the other is logged as an error.

The other handbook sections are made from a mod's jobs, stages and recipes and take no file. The Operating
section of a machine is code, `IHandbookOperatingHelp.GetHandbookOperatingHelp`, see [Extending](Extending#operating-help-in-the-handbook).
