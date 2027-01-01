# exwiki

The wiki site for the Expanded family: a static, prerendered, searchable wiki built from the
family's source tree, in three sections ("For modders", "Current mods", "Coming next") behind a
landing page that leads into the current mod's guide and tiles the other mods.

## Commands

- `pnpm install` - install the workspace.
- `pnpm dev` - run every app's dev server through turbo.
- `pnpm content` - run the content pipeline, writing `apps/site/src/content/<section>/<key>/index.json`.
- `pnpm build` - build every package and app.
- `pnpm typecheck` / `pnpm test` / `pnpm lint` - run across the workspace.
- `pnpm dist` - content, build, prerender and search index in one pass (`scripts/dist.sh`).
- `pnpm e2e` - check the built site (`apps/site/dist`, or `E2E_DIST`) as the production nginx serves it (`infra/nginx/exwiki.conf`): the click tests in every installed Playwright browser (`E2E_BROWSERS=chromium,firefox,webkit` to name them; search, navigation, tabs, Library, sidebar, lightbox, keyboard, a hit-test of every control; `E2E_ADD_CSS` injects CSS into every page), every URL in `apps/site/e2e/live-urls.txt` still answering (`live-urls.allowed.txt` lists the deliberate removals), caching, the 404 page, the search index and a size budget on the first load, and a crawl of every page at 1440 and 390 px for dead links and anchors, broken images, console errors, failed requests, overflow, a picture taller than 80% of the window at 1440 px, and missing title, description or h1.
- `pnpm e2e:live` - a read-only smoke of the site at `E2E_BASE_URL` (under 30 requests; with none set it serves `E2E_DIST` locally). `infra/scripts/ship.sh` runs it against `EXWIKI_URL` once the stack is up.
- `scripts/prerender.mts` is run by `scripts/dist.sh`; `scripts/exlib-shapes.sh` is the content build's default schematic tool.
- `scripts/pictures.py [TREE]` renders the iiex wiki's machine, stage and scene pictures into `wiki/pages/iiex/images` from the tree's sources, and the Bagge Blowing Machine's into `wiki/pages/bbm/images`, its scratch under the tree's `.exmod/` (`PICS_WORK` moves it; see its docstring; a shaft end is drawn with the one lip half the game shows, by the rule of `packages/content/src/fittedKeys.ts`; `python -m pytest scripts/test_pictures.py`).

`EXWIKI_SITE_URL` (`https://host`, no trailing slash) makes the prerender write absolute canonical,
`og:url` and `og:image` URLs; unset, they are root-relative.

The prerender renders pages in `EXWIKI_PRERENDER_WORKERS` browser tabs at once (default: half the
CPU threads, at most 16) and files each page's HTML under `~/.cache/exwiki/prerender`
(`EXWIKI_PRERENDER_CACHE` moves it), keyed on the built bundle, the page's content files, the
prerender script and `EXWIKI_SITE_URL`. A page whose key is filed is written from the cache without
opening it; any change to the bundle redraws every page, since the page texts are part of it.

`EXWIKI_WORKSPACE` overrides the tree root the content pipeline reads from; it defaults to the
nearest ancestor of `packages/content` that holds `vsex.slnx`, and to five directories above
`packages/content/src` when no ancestor has one. The 0.7 reference is not in the tree: `EXWIKI_LEGACY`
names a checkout of the previous mods' repository (`exmods-legacy`), which every `legacy/` path below is read from; unset,
its section is empty. The shape tool is built from the tree's `tools/shapes`, and
`infra/scripts/ship.sh --workspace PATH` ships a build of another tree. `pnpm dist` ends by rewriting
the build machine's paths in the site's records and fails when a file still names a home directory
(`scripts/site-paths.mjs`).

The content build refuses public text that holds a term of its gate. `WIKI_PRIVATE_TERMS` names a
file of further terms, one regular expression a line, matched on the raw line (an absolute path);
unset, there are none, and a file that does not read fails the build.

`infra/scripts/ship.sh` reads its `EXWIKI_*` variables from the environment, else from `infra/.env`
(see `infra/.env.example`): `EXWIKI_SSH_HOST` (the ssh target, required), `EXWIKI_REMOTE_DIR` (default
`~/stacks/exwiki`), `EXWIKI_BOOKS` (the folder of the book PDFs; unset, no books are synced),
`EXWIKI_URL` (the site the smoke reads after shipping), `EXWIKI_WORKSPACE` and `EXWIKI_LEGACY`.
`--dry-run` prints every command and runs none.

## Content sources

| Section | Key | Markdown | Sidebar | Lang | Blocks, items, recipes | Design docs |
|---|---|---|---|---|---|---|
| modders | 0.9 | `wiki/pages/exlib` | `wiki/pages/exlib/_Sidebar.md` | none | none | none |
| modders | 0.7 | `legacy/docs/wiki` | its `_Sidebar.md` | none | none | none |
| current | smex | `wiki/pages/smex` | optional | `mods/smex/assets/smex/lang/en.json` | `mods/smex/assets/smex` | none |
| current | ppex | `wiki/pages/ppex` | optional | `mods/ppex/assets/ppex/lang/en.json` | `mods/ppex/assets/ppex` | none |
| current | exlib | `wiki/pages/current/exlib` | optional | none | none | none |
| current | iiex | `wiki/pages/iiex` | optional | `mods/iiex/assets/iiex/lang/en.json` | `mods/iiex/assets/iiex` | `wiki/pages/iiex/design` |

The Library is built from the books table and citations in `wiki/pages/library/books` and the notes in `wiki/pages/library/notes`. `wiki/pages/iiex/_generated/releases.json` (`{ "later": [code wildcards] }`) lists the codes the release withholds: the iiex row leaves their families, recipes, build stages and routes out, and shows a family withheld in part with its released variants alone. What a later release brings is on the Roadmap page, whose items link to a page of the key, a design page included. The preview section (Coming next) holds the planned mods: each `wiki/pages/planned/*.md` with `public: true`, `planned: <key>` and `order:` is built at `/preview/planned/<key>/`, listed on the front page and the section home by `order` with the first sentence of its first paragraph that opens with no bold label. Its relative `.md` links reach another planned page or a page of a mod's wiki, and it passes the gate of every public page. A row's `_redirects.md` answers the addresses whose page is gone: frontmatter `redirects` maps an old slug of the key to a whole route, and `former` an old slug under the row's `former` route (`/preview/iiex/`, where iiex answered before). Every page of the key, every family address its page table moved and every `redirects` slug answers under the former route too; the build writes them to `former.json` beside the key's index and the prerender turns each into a stub. A target must be a page, never another redirect. Any other address under `/preview/iiex/` is sent to the Roadmap by `infra/nginx/exwiki.conf`.

A current source-based mod with a `_pages.md` at the root of its wiki directory builds its pages from that table: frontmatter `kinds` (`machines`, `stations`, `parts`, `materials`), each a list of `{ group, pages }`, each page a `slug`, an optional `title`, and `blocks` (selectors) or `states` (state id to selectors). A page is built at `<kind>/<slug>`; the file's order is the order of the sidebar and of Previous and Next. Every current family must be on exactly one page, and a selector that reaches no family or a page with no family fails the build, each error naming `_pages.md`. A key with the table shows one tab for each kind, then Mechanics and Design, and a link to the Library (strings block `pageTable`); the family and structure addresses under the former route redirect to the page and state of the table, and the rows of `_drawings.md` (a page, or `<page>#<state>` for one of its states, then the drawing's path and, to draw only some of its elements, `selective=<pattern>,<pattern>` in the game's `selectiveElements` form) and the targets of `_redirects.md` name pages by that address (`parts/shaft`).

A page of the `parts` or `materials` kind opens with `<wiki>/<kind>/<slug>.md`, or, without that file, with the text of its first panel's item. Each panel shows its own item's text (`<wiki>/items/...` or `<wiki>/blocks/...`, named after the definition file) under its name, with the headings lowered and any `:::wrong` block of it under What goes wrong. A paragraph the page's opening already holds is left out of a panel. One that two panels hold is printed in both, since the browser shows one panel at a time; text that all the items share belongs in the page's own file. An item text that no page shows (its item is on a machine, station or tackle page) is a build warning naming the file and the page.

A page of the `machines` or `stations` kind is the machine template: its build comes from the golden's construction stages, what it makes from `_generated/routes.json`, and its numbers from `_generated/values.json`. An optional `<wiki>/<kind>/<slug>.md` adds the writer's text: a lead, frontmatter `stages` (a block code, with or without its domain, to one name for each built stage, in order) and `numbers` (rows of `label`, `value` naming an entry of `values.json`, and an optional `unit`), and the blocks `:::before`, `:::build`, `:::run` and `:::wrong` (each opened and closed by a `:::` line; a run step may quote what the game prints as a blockquote). A block with nothing to show is left out and the jump bar names the ones that remain. A stage list of the wrong length and a `numbers` row naming no value fail the build; blocks with built stages and no list show "Stage N" and give one warning a build. The lead picture stands in the opening tile beside the lead, whether or not the page has a `:::before`; under Build it, the recipes that make the thing have their own heading (Craft it) and a family with neither stage nor recipe has none. A block of the page with two or more ways to make it in the route export (`waysOf`) lists them all under "Every way to make it" in its Craft it, and a thing the machine makes that no page holds does so under What it makes; a tackle page lists them under its table. The content build fails, naming the code and its steps, for a made code with two or more ways that no page draws or lists. The What it makes table names the scrap of a step in its piece's row and leaves the machine itself out; the line under it holds only scrap no row has. A process job and a machining job that ends on strokes print no seconds, since their machines read none. A picture at `<wiki>/images/<slug>.webp` stands in the opening, and a stage's at `images/<last segment of its stages key>-<stage index>.webp`.

The content build checks the guide, machine, station, part, material and mechanic pages of a key with a page table: it fails for a `|` or a `domain:code` in the text, a heading `Planned`, or a stage card named only "Stage N". The Code fact of a part and the Code column of a tackle page are let through. A page that waits for its text has an entry in `packages/content/src/pageAllowlist.json` (`page`, `since`, `why`); an entry whose page is clean or gone fails the build too.

`pnpm content` requires its pictures: it refuses to start when the shape tool (`scripts/exlib-shapes.sh`) does not answer `fingerprint` or the game lang is not found, and a `::shape` or `::schematic` that cannot be drawn (it prints nothing on the page), a render the tool fails, a vanilla code the game lang does not name, and a vanilla code beside a picture slot (a graph node, a `::grid` cell, `:item[...]{pic}`) that the game's blocktypes and itemtypes give no picture are errors naming the page. `EXWIKI_NO_PICTURES=1` turns those into warnings for tests and writers. The run records its outcome in `apps/site/src/content/build-status.json`; `pnpm dist` refuses to start with `EXWIKI_NO_PICTURES=1` or an unusable tool or lang, and `scripts/dist.sh` and the prerender refuse content whose run had no pictures or ended with errors.

A missing source directory is a build warning and an empty section, never a failure. Vanilla
names come from the game install's `assets/game/lang/en.json`: `VINTAGE_STORY`, else the highest
`<workspace>/.game/<version>` that holds one.

## Editing the wiki

A section's own Markdown tree is the table above: a mod's guide pages live under
`wiki/pages/<mod>`, the framework's under `wiki/pages/exlib`, the current section's own
pages under `wiki/pages/current`, and the 0.7 reference's in the `exmods-legacy` checkout. Every rendered page carries an "Edit this page" link to the file its text
came from, at the bottom of the article.

A block or item page's text comes from the mod's lang file, not from a wiki page: the family's
displayed name and description are the `blockdesc-*` and `itemdesc-*` keys of the lang file the
table names, and its card's facts (id, variants, stack size, material, mining tier) come from the
goldens or the shipped assets in the "Blocks, items, recipes" column. A structure, block,
megablock or item page's edit link points at that lang file for this reason; a writer's own
paragraphs under `<wiki>/structures/<stem>.md`, `<wiki>/blocks/<path/stem>.md` or
`<wiki>/items/<path/stem>.md` are appended to the generated body but are not what the link
reaches.

Every label the site itself shows - section titles and blurbs, the sidebar's group titles, a
card's group headings, "Edit this page", "Show all" and the rest of the fixed text - lives in
`packages/content/src/strings.json`. Changing wording there changes it everywhere the label is
used; the site rebuilds from that file with no other edit.

The sidebar of the modders section comes from `wiki/pages/exlib/_Sidebar.md`: its headings and
lists name the groups and the order pages fall in. A key with no `_Sidebar.md` gets a generated nav
instead (Home first, then its other pages, then one group per kind of generated page).

`apps/site/src/content` is generated output, written by the content pipeline (`pnpm content`);
nothing under it is ever edited by hand, since the next build overwrites it whole.

## The content model

Every key has pages of these kinds, each with its own slug and its own group in the sidebar:

| Kind | Source | Slug |
|---|---|---|
| `wiki` | a markdown file in the key's wiki directory | the file name |
| `mechanic` | `<wiki>/mechanics/<slug>.md`, YAML frontmatter `title`, `covers`, `order`, `version` | `mechanics/<slug>` |
| `structure` | a blocktype with `attributes.multiblockStructure` | `structures/<stem>` |
| `megablock` | a blocktype with `attributes.fillerOffsets` and no structure | `blocks/<path/stem>` |
| `block` | every other blocktype, the block that starts a structure included | `blocks/<path/stem>` |
| `item` | an itemtype | `items/<path/stem>` |

`<path/stem>` keeps the folder under `blocktypes/` or `itemtypes/`; a structure uses the file's
stem alone, and the folder-qualified form (`structures/cowperstove-intake`) when two files of one
key share a stem. A page's title is the lang name of the family, so `[[Blast furnace door]]` and
`[[blocks/blastfurnace/door]]` both reach it; two pages of one kind that would share a title take
the folder their file sits in, else its stem ("Molten Canal (Bend), brick"). A key with recipes
also gets a generated `notation` page, "Reading a recipe", which every wildcard ingredient's
"any" links to.

A structure is a page of its own, named after the structure (the `title` in the frontmatter of
`<wiki>/structures/<stem>.md`, else "<block name> structure"): its card names the starter block,
the mechanics and the materials, and its body carries the schematic figure, the materials table
computed from the layout, the facings and connectors, then the hand-written body. The block that
starts it keeps its own page, opening "Starts the [[<structure>]]."

Every other page carries a card: the family's facts (id, variants, stack size, material, mining
tier) and then titled lists - the structures it is part of with the cells it fills there, the
recipes that make it, the recipes it is used in, the mechanics that cover it. A mechanic page's
card lists what it covers, grouped Structures, Megablocks, Blocks and Items. Whatever a writer
puts in `<wiki>/structures/<stem>.md`, `<wiki>/blocks/<path/stem>.md` or
`<wiki>/items/<path/stem>.md` is appended to the generated body.

The sidebar orders mechanics by their frontmatter `order`, structures and megablocks by the
lowest order of a mechanic covering them, and blocks and items by folder, each folder placed by
its earliest-placed member; anything no ordered mechanic covers sorts last.

Links: `[[Page]]` resolves by slug or by title (case-insensitive, spaces and hyphens equal); the
first occurrence per section of any block, megablock, item, structure or mechanic name becomes a
link to that page, outside headings, code, tables, existing links and the page's own name.

## The fact directives

A guide page names a fact instead of typing it; a name the source does not know is a build error naming the page and the name.

- `:item[iiex:ingot]` - a block or item's linked name; `{pic}` puts its picture before it.
- `:value[Name]` - a number of the mod's `_generated/values.json`; `:value[RccBrokenDropsRatio]{as=percent}` prints it times 100 with a `%` (0.8 as `80%`), and any other `as` is an error.
- `:msg[key]` - a message of a lang file. A bare key or `iiex:key` reads the mod's `en.json`, `exlib:key` exlib's `en.json` (`lib/src/ExpandedLib/assets/exlib/lang`), `game:key` the game's, else the `game:` key the mod's own `en.json` or exlib's adds (`game:ingameerror-iiex-ledger-full`). Only `en` is read. A message with `{0}`, `{1}` takes its arguments as numbered attributes, `:msg[iiex:limit]{0=30 1=999}` (quote a value with a space, `{0="the lathe"}`); a placeholder with no argument is a build error.
- `::grid{recipe=<file> pick=<n or output code>}` - the crafting grid of a recipe file under `recipes/grid`. A file with one recipe needs no `pick`; a file with several needs it (the 1-based place in the file, or the code the recipe makes, with or without its domain), and without it, or with a pick that names none or two, the build error names the codes the file holds.
- `::takes{block=<code> stage=<n>}` - what a construction stage takes; `::pic{...}` - a picture.
- `:::need` holds a plain list, or for a long one tables of the columns `| Part | How many | Where made | What for |`: `:item[code]{pic}` or `:pic{item=code}` and words give the thing its picture, a `###` heading names a group and a paragraph is a remark. With a table, `:::have` stands below it. A group may leave out What for; any other columns are a build error.
- `:::wrong` takes the page's first heading; a later `:::wrong` on the same page prints none, so several fault sections sit under one heading. `:::wrong{title="Words"}` replaces the heading of the first, and on a later one prints `Words` as a sub-heading. Each item opens with `:msg[...]`, an iiex, exlib or game message.

## The schematic directive

A wiki page renders a blocktype's structure as a figure with
`::schematic{code="iiex:furnace-blastcore-tier1-n" views="plan,iso"}` on its own line. `code` is
the block's domain and code, variants aside; a variant suffix such as `-tier1-n` picks the file
named after that variant when several blocktypes share one `code` (iiex's furnace cores are all
filed as "furnace"). The directive finds the blocktype JSON under the owning mod's
`tests/Data/goldens/<domain>/blocktypes/**` or `tests/goldens/<domain>/blocktypes/**`, or else its
`assets/<domain>/blocktypes/**`; exlib's own blocks are read from the framework's test project,
`lib/tests/ExpandedLib.Tests/Data/goldens/exlib/blocktypes`, and then its assets. It runs
`exlib-shapes schematic` (the tree's shape tool, behind `exmod schematic`) once per code, angle and the
JSON's own content, and writes the result under `apps/site/public/schematics/<hash>/`. Each image
is then renamed to carry its own content hash (`thing-iso.a1b2c3d4.png`), so a tool change that
alters the bytes changes the URL too, and a CDN caching the old name stops serving it stale; the
manifest keeps its plain name, since it is the cache key, not something served. A code with
no matching blocktype is a build warning, an error in a run that requires its pictures, and the directive
prints nothing; the tool's own
warnings (an unresolved selector, a texture it cannot find) are build warnings too. `scripts/exlib-shapes.sh`
runs the Release build of the tree's `tools/shapes` (`dotnet build ExlibShapes -c Release` there, with
`VINTAGE_STORY` naming a client install). While it runs, the content build holds `exlib-shapes batch` processes open, one for each render at
work, and sends each picture to one of them; a tool that answers no batch is started once per picture. Every picture's
cache key carries `exlib-shapes fingerprint`, so a change to what the tool draws with draws them all again. The content build hands the tool `--game` (that install, else the highest `<workspace>/.game/<version>` holding `assets/survival/textures`) and `--repo` (the tree root), as `exmod render` does.

`::schematic{layout="<family>/<machine>" views="plan,iso" title="Caption"}` draws a planned layout
instead of a blocktype: `<family>/<machine>.json` of `wiki/drawings/layouts`.
The shape copy such a file names (`planned.copy.path`) is a path from the tree root. A file there may also be a
small blocktype with a `multiblockStructure`, for a figure no block of the mod carries.

A page a player reads words its own figure: `layers="0-9"` shows those plans only, `names="2=refractory brick; 3=..."`
names each number the plans show and leaves the codes out of the legend, and `caption="..."` replaces the line under
the drawing. A number left unnamed, or a range with no plan in it, is an error.

## The shape directive

`::shape{file="fittings/valves/NAME.json" views="iso,south" title="Caption"}` on its own line draws a
shape file, so a page can show a machine shape no block of the mod draws. `file` is relative to the
key's shape folders, searched in order: `mods/<mod>/assets/<mod>/shapes`, then `wiki/drawings`, the
drawings only the wiki shows. A texture written `wiki:<name>` is the file
`wiki/drawings/textures/<name>`. `views` defaults to `iso` and takes the shape tool's view names;
`title` is the caption. It runs `exlib-shapes render FILE --out DIR --views V --ppu 24` once per tool
fingerprint, file content, views and set of textures read, and writes the images under
`apps/site/public/renders/<hash>/`. Only the keys of a mod of the tree (iiex) can use it. A file that
is missing, outside the shape folders or refused by the tool is a build warning, and in a run that
requires its pictures an error; the directive prints nothing on the page, and so for a texture the
tool could not find. `_drawings.md` rows are looked up in the same folders.

`anim="CLIP"` adds the shape's clip, named by its `code` or `name` (`vsshape anim FILE --clip CLIP`
shows one; the shape's `animations` list holds them all), as a looping animated WebP beside the
still iso. `frames="N"` (2 to 120) is how many poses are sampled evenly across the clip; it
defaults to every frame of the clip up to 30. Each pose is shown for its share of the clip at the
game's 30 frames a second. The tool renders the poses in the iso view at the figure's scale on one
canvas sized to the whole clip, and the build scales them to 640 px wide and encodes them with
sharp at quality 80, with the first frame beside them as a PNG. The figure's `<picture>` shows that
first frame to a reader who asks for reduced motion. The cache keys the clip, the frame list and
everything the still is keyed by; the still keeps its own key. A clip the shape does not carry, or
a frame count outside 2 to 120, is a build warning naming the file and the clip, and the directive
prints nothing.

## The roadmap directive

`::roadmap` on its own line draws the key's stages in playthrough order, each with its sentence, a
bar of its done items over its items and every item with its state; `::roadmap{compact}` draws the
stage chips in rows, as many to a row as keep a chip 6.5rem wide (5.5rem on a phone), each with its
number, the count of done items over its items, the same bar and its title on at most two lines,
the earliest stage with an item not done outlined and marked "Now"; the caption names that stage. When the key has a `Roadmap.md`, each
chip links to its stage there (`#stage-N`) and the caption links the page. Both read
`roadmap.json` beside the key's wiki markdown (a section page reads the one beside the section's):

```json
{ "stages": [ { "title": "The bench", "summary": "One sentence.", "items": [ { "name": "Vice", "state": "done" } ] } ] }
```

`state` is `done`, `progress` or `planned`; the bar fills the done share solid and the share in
progress hatched. A missing file is a build warning naming it and the directive draws nothing; a
file that is not JSON, has no stages, or has a stage with no title, summary or items, or an item
with no name or with another state, is a build error naming the file, and the directive draws
nothing. The markup is static HTML styled in `apps/site/src/styles/base.css`; nothing hydrates it.

## Page images

A markdown image on a wiki page, `![Caption](images/vice-work-iso.png)`, whose path resolves from the wiki's
markdown directory to a file under that wiki's `images/` folder is copied to
`apps/site/public/images/<name>.<hash8>.<ext>`, the hash being the file's content, and the page's `src` becomes
`/images/<that name>`. A path under `images/` that names no file is a build error naming the page; a path
anywhere else, and any URL, is left as written. The images are committed beside the wiki pages, and made again when what they show changes. An image alone in its paragraph is a figure captioned
by its alt text; several images on consecutive lines, with no blank line between, are a grid of such figures,
two to a row and one on a phone.

## Block renders

Every block and megablock page opens with the shape tool's views of the family: the isometric
drawing large, the four sides and the top small under it, and the footprint plan of the cells a
megablock claims. A family that turns with the player is asked for no variant at all, so the tool
turns it to the facing a picture shows; a family of materials or tiers is asked for its first.
The generator runs `exlib-shapes block FILE --out DIR --views iso,north,east,south,west,up
--ppu 12 [--variant CODE]` once per blocktype content, scale and variant, writes the result under
`apps/site/public/renders/<hash>/` and renames each image to carry its own content hash, the same
way the schematic figures are cached. A tool that does not know the `block` command warns once
per key and the build completes without the figures.
