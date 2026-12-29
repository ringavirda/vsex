# Definition files

A definition file describes a block, an item or a set of recipes in less text than the vanilla JSON. It stands
in the `defs/` folder beside a mod's `assets/`, and the build writes the vanilla file it stands for to
`assets/<domain>/blocktypes`, `itemtypes` or `recipes`, at the same path below that folder as the definition has
below `defs/`. The step runs for a mod with an `AssetDomain`, in a build against an exlib
checkout; the package does not carry it. The other way to write a definition is C#, see
[Code-First Definitions](Code-First-Definitions).

The file is schema 1 (`build/schemas/def.1.json`). A file with another `schema`, or one that breaks the schema,
fails the build with the file, the line and the field.

A key this page does not name is written to the output as it stands, so every vanilla blocktype and itemtype key
(`maxstacksize`, `drops`, `sidesolid`) can be used. The output keeps the order of the keys.

## The file

| field | type | what it does |
|---|---|---|
| `schema` | `1` | required |
| `kind` | `"block"`, `"item"` or `"recipe"` | required; picks `blocktypes`, `itemtypes` or `recipes` |
| `code` | string | the block's or item's code; required unless the file is a recipe file or an archetype |
| `archetype` | `"<domain>:<name>"` | the archetype whose rows the definition takes |
| `rows` | object, at least one key | archetype files only: the shared keys; such a file has no `code`, `archetype` or `recipes` |
| `recipes` | array, at least one | recipe files only, and required there |

## Blocks and items

Each of these may also be `null`, which takes the archetype's row of that name.

| field | type | written as |
|---|---|---|
| `class` | string | `class` |
| `entityClass` | string | `entityClass` |
| `variants` | object of group to a list of states or a worldproperty name | `variantgroups`, in order, with `states` or `loadFromProperties` |
| `shape` | path, or an object (below) | `shape`; a path is its `base` |
| `textures` | object of texture code to a path or an object | `textures`; a path is its `base` |
| `layout` | string | `attributes.layout`, see [Multiblock Structures](Multiblock-Structures) |
| `material` | string | `blockmaterial` |
| `sounds` | object of sound to path | `sounds` |
| `tab` | pattern, or an object of tab to a pattern or a list | `creativeinventory`; a pattern alone is listed in `general` and in the tab of the mod's domain |
| `attributes` | object | `attributes`, merged with `layout` |
| `behaviors` | array | `behaviors`; a string `"X"` is `{ "name": "X" }` |
| `entityBehaviors` | array | `entityBehaviors`, the same way |
| `stages` | array | the `ExRightClickConstructable` entity behaviour, added to `entityBehaviors` |

An entry of `behaviors` or `entityBehaviors` written as an object needs a `name`; its other keys are kept.

The keys of a `shape` object:

| field | type | what it does |
|---|---|---|
| `base` | path | required |
| `spun` | `"sides"` | adds `rotateYByType` for the four side states: `n` 0, `e` 270, `s` 180, `w` 90 |
| `selective` | object with `stage` | adds `selectiveElements`: the elements of that stage, `/*` appended |
| `selective.stage` | integer, 0 or more | the index in `stages`, the first being 0 |

## Stages and bills

A stage is one object of `stages`. Its other keys, such as `name`, are kept.

| field | type | written as |
|---|---|---|
| `bill` | array of payments | `requireStacks` |
| `tool` | string | `tool`, a code pattern |
| `elements` | array of element paths | `addElements` |
| `hide` | array of element paths | `removeElements` |

A payment with a `code`:

| field | type | what it does |
|---|---|---|
| `code` | string | required |
| `type` | `"item"` or `"block"` | default `item` |
| `quantity` | integer, 1 or more | default 1 |
| `name` | string | the ingredient's name; one without a domain becomes `<domain>:rcc-ingredient-<name>` |

A payment without a `code` has one key, which calls a generator: `{ "rod": 2 }` and `{ "plate": 3 }` are that
many iron rods or plates, and `{ "bolt": { "drawn": 8 } }` is one `<domain>:bolt` for each eight drawn, rounded up.

## Recipe files

Each entry of `recipes` is a vanilla recipe (a grid recipe in `defs/grid/`); these two keys take the short form, and the rest is kept.

| field | type | what it does |
|---|---|---|
| `output` | ingredient | what the recipe makes |
| `ingredients` | object of pattern letter to ingredient | what each letter of `ingredientPattern` stands for |

An ingredient is a code, or an object with `code`, `type` and `quantity` as in a payment. A `name` here is not
written out; any other key is.

## Archetypes

A file in `defs/archetypes/` holds `rows` that definitions share. It is named `<domain>:<file name>` after the
mod's domain, and a definition names it with `archetype`; both must be of one `kind`. A key of the definition
whose value is `null` takes the row of that name at its own place. The `archetype` key marks the place of every
row the definition does not name. Any other value replaces the row.

The iiex crushed hematite takes its shared keys from `iiex:looseheap`. The archetype, shortened to three rows:

```json
{
  "schema": 1,
  "kind": "item",
  "rows": {
    "shape": "game:item/resource/crushed/normal",
    "maxstacksize": 128,
    "tab": "*"
  }
}
```

and the definition, shortened:

```json
{
  "schema": 1,
  "kind": "item",
  "code": "hematite-massive-crushed",
  "shape": null,
  "textures": { "quartz": "iiex:item/resource/hematite-massive-crushed" },
  "maxstacksize": null,
  "archetype": "iiex:looseheap"
}
```

`shape` and `maxstacksize` come from the rows where they stand, and `tab` is added where `archetype` is.

`DefTree` expands a mod's whole `defs/` folder and compares it with the files on disk, for a test that fails on
an expanded file that is out of date; see [Goldens](Code-First-Definitions#goldens).
