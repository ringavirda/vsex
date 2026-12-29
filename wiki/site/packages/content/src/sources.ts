// The content table as data: which section and key reads which markdown tree,
// sidebar, lang file and asset tree. Paths are relative to the tree root, which
// EXWIKI_WORKSPACE overrides. A path leading `legacy/` lies under the checkout
// of the previous mods that EXWIKI_LEGACY names; unset, those rows find nothing
// and their sections are empty.
import { existsSync, readdirSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

export type Section = "modders" | "current" | "preview" | "library";

interface SourceRow {
  section: Section;
  key: string;
  markdown: string;
  // The folder whose `images/` the pages' image paths read, when it is not `markdown`.
  images?: string;
  sidebar: string | null;
  // The mod's `lang/en.json`: the names and descriptions of every block and
  // item the catalogue reads.
  lang: string | null;
  // The asset tree holding `blocktypes/`, `itemtypes/` and `recipes/`.
  dataDir: string | null;
  // Where the public design pages are read from; a key with a folder shows the Wiki, Guides and Design tabs.
  docs?: string;
  logo: string | null;
  // The mod's `modinfo.json`, whose version and dependencies the mod's home states; absent on a row whose home
  // states none.
  modinfo?: string;
  // Where the release is downloaded from; null while it is not released.
  download?: string | null;
  // The side of a release the row shows and the file listing the withheld code
  // wildcards; null for a row that shows everything it ships.
  release: { side: "current" | "later"; file: string } | null;
  // The folders of the game's handbook: its sources (`<stem>.vtml`) and its page descriptors.
  handbook: { sources: string; descriptors: string } | null;
  // The draw.io file, the setup files folder and the recordings folder the
  // section's `::plant` directives read; null for a section with no live setups.
  plants: { drawio: string | null; setups: string | null; recordings: string } | null;
}

const CURRENT_PLANTS = {
  drawio: "legacy/docs/steelmaking.drawio",
  setups: null,
  recordings: "legacy/tests/Integration.Tests/Setups/Recordings/1.22"
};

const DRAWINGS = "wiki/drawings";

const DESIGN = "wiki/pages/iiex/design";

const LIBRARY = { books: "wiki/pages/library/books", research: "wiki/pages/library/notes" };

const RELEASES = "wiki/pages/iiex/_generated/releases.json";

const TABLE: SourceRow[] = [
  {
    section: "modders",
    key: "0.9",
    markdown: "wiki/pages/exlib",
    sidebar: "wiki/pages/exlib/_Sidebar.md",
    lang: null,
    dataDir: null,
    logo: "lib/moddb/exlib_logo_mini.jpg",
    release: null,
    handbook: null,
    plants: null
  },
  {
    section: "modders",
    key: "0.7",
    markdown: "legacy/docs/wiki",
    sidebar: "legacy/docs/wiki/_Sidebar.md",
    lang: null,
    dataDir: null,
    logo: "lib/moddb/exlib_logo_mini.jpg",
    release: null,
    handbook: null,
    plants: null
  },
  {
    section: "current",
    key: "smex",
    markdown: "legacy/wiki/smex",
    sidebar: null,
    lang: "legacy/smex/assets/smex/lang/en.json",
    dataDir: "legacy/smex/assets/smex",
    logo: "legacy/docs/smex/smex_logo_mini.jpg",
    release: null,
    handbook: null,
    plants: CURRENT_PLANTS
  },
  {
    section: "current",
    key: "ppex",
    markdown: "legacy/wiki/ppex",
    sidebar: null,
    lang: "legacy/ppex/assets/ppex/lang/en.json",
    dataDir: "legacy/ppex/assets/ppex",
    logo: "legacy/docs/ppex/ppex_logo_mini.jpg",
    release: null,
    handbook: null,
    plants: CURRENT_PLANTS
  },
  {
    section: "current",
    key: "exlib",
    markdown: "legacy/wiki/exlib",
    sidebar: null,
    lang: null,
    dataDir: null,
    logo: "lib/moddb/exlib_logo_mini.jpg",
    release: null,
    handbook: null,
    plants: CURRENT_PLANTS
  },
  {
    section: "current",
    key: "bbm",
    markdown: "wiki/pages/bbm",
    sidebar: null,
    lang: "mods/bbm/assets/bbm/lang/en.json",
    dataDir: "mods/bbm/assets/bbm",
    logo: "mods/bbm/moddb/bbm_logo_mini.jpg",
    modinfo: "mods/bbm/src/modinfo.json",
    download: "https://mods.vintagestory.at/bbm",
    release: null,
    handbook: {
      sources: "mods/bbm/assets/bbm/handbook/en",
      descriptors: "mods/bbm/assets/bbm/config/handbook"
    },
    plants: null
  },
  {
    section: "current",
    key: "iiex",
    markdown: "wiki/pages/iiex",
    sidebar: null,
    lang: "mods/iiex/assets/iiex/lang/en.json",
    dataDir: "mods/iiex/assets/iiex",
    docs: DESIGN,
    logo: "mods/iiex/moddb/iiex_logo_mini.jpg",
    modinfo: "mods/iiex/src/modinfo.json",
    download: "https://mods.vintagestory.at/iiex",
    release: { side: "current", file: RELEASES },
    handbook: { sources: "mods/iiex/assets/iiex/handbook/en", descriptors: "mods/iiex/assets/iiex/config/handbook" },
    plants: {
      drawio: null,
      setups: "mods/iiex/tests/EndToEnd/live/setups",
      recordings: "mods/iiex/tests/EndToEnd/Recordings/1.22"
    }
  },
  {
    section: "preview",
    key: "iiex",
    markdown: "wiki/pages/iiex-later",
    images: "wiki/pages/iiex",
    sidebar: null,
    lang: "mods/iiex/assets/iiex/lang/en.json",
    dataDir: "mods/iiex/assets/iiex",
    docs: DESIGN,
    logo: "mods/iiex/moddb/iiex_logo_mini.jpg",
    release: { side: "later", file: RELEASES },
    handbook: null,
    plants: {
      drawio: null,
      setups: "mods/iiex/tests/EndToEnd/live/setups",
      recordings: "mods/iiex/tests/EndToEnd/Recordings/1.22"
    }
  }
];

// The pages a section carries beside its keys: each top-level `.md` file of
// `markdown` but Home.md and the underscore files, answering at
// `/<section>/<slug>/`. A section with no row has none. A `planned` row holds
// the planned mod pages instead (planned.ts), at `/<section>/planned/<key>/`.
interface SectionRow {
  section: Section;
  markdown: string;
  planned?: true;
  plants: { drawio: string | null; setups: string | null; recordings: string } | null;
}

const SECTION_TABLE: SectionRow[] = [
  { section: "current", markdown: "legacy/wiki", plants: CURRENT_PLANTS },
  { section: "preview", markdown: "wiki/pages/planned", planned: true, plants: null }
];

// Where a domain's blocktype JSON lives, for the schematic directive
// (schematic.ts). A mod folder is searched for a golden under
// `<folder>/tests/Data/goldens/<domain>/blocktypes/**`, then under
// `<folder>/tests/goldens/<domain>/blocktypes/**`, then for a shipped block
// under `<folder>/assets/<domain>/blocktypes/**`; an entry naming its
// blocktype folders is searched in those, in order. `exlib` is the framework,
// whose filler is a golden of its test project.
const DOMAIN_OWNERS: Record<string, string | { blocktypes: string[] }> = {
  iiex: "mods/iiex",
  bbm: "mods/bbm",
  smex: "legacy/smex",
  ppex: "legacy/ppex",
  exlib: {
    blocktypes: [
      "lib/tests/ExpandedLib.Tests/Data/goldens/exlib/blocktypes",
      "lib/src/ExpandedLib/assets/exlib/blocktypes"
    ]
  }
};

// The folders to search for a domain's blocktype JSON, as absolute paths in
// search order; empty for a domain no mod owns.
export function domainBlocktypeDirs(domain: string, root: string = workspaceRoot()): string[] {
  const owner = DOMAIN_OWNERS[domain];
  if (owner === undefined) return [];
  if (typeof owner !== "string") return owner.blocktypes.map((dir) => absolute(root, dir));
  return [
    absolute(root, `${owner}/tests/Data/goldens/${domain}/blocktypes`),
    absolute(root, `${owner}/tests/goldens/${domain}/blocktypes`),
    absolute(root, `${owner}/assets/${domain}/blocktypes`)
  ];
}

export interface ResolvedSource {
  section: Section;
  key: string;
  markdownDir: string;
  // The folder whose `images/` the pages' image paths read.
  imagesDir: string;
  sidebarPath: string | null;
  langPath: string | null;
  // Absolute path of the asset tree, or null for a key that ships no blocks
  // (a framework version, a mod with no assets of its own).
  dataDir: string | null;
  // Absolute path of the design pages folder, or null.
  docsDir: string | null;
  logoPath: string | null;
  // Absolute path of the mod's `modinfo.json`, or null.
  modinfoPath: string | null;
  download: string | null;
  // The side of a release the key shows and the absolute path of the withheld
  // code list, or null for a key that shows all it ships.
  release: { side: "current" | "later"; file: string } | null;
  // Absolute paths of the handbook's sources and page descriptors, or null for a key with no guide.
  handbook: { sources: string; descriptors: string } | null;
  // Absolute paths of the draw.io file and recordings folder, or null.
  plants: { drawio: string | null; setups: string | null; recordings: string } | null;
  // Absolute paths of the folders a `::shape` file and a `_drawings.md` row are looked up in, in order: the
  // mod's shapes, then the drawings only the wiki shows; null for a key of no mod of the tree.
  shapeDirs: string[] | null;
  // The root-relative form of markdownDir and langPath, for the edit
  // link a page carries into its GitHub source: an absolute path would name
  // this machine's checkout, not the repository.
  markdownRel: string;
  langRel: string | null;
}

// EXWIKI_WORKSPACE, else the nearest ancestor of this module that holds
// `vsex.slnx`; with no marker, five directories above this module
// (packages/content/{src,dist} sit at the same depth).
export function workspaceRoot(): string {
  const fromEnv = process.env["EXWIKI_WORKSPACE"];
  if (fromEnv !== undefined && fromEnv !== "") return path.resolve(fromEnv);
  const here = path.dirname(fileURLToPath(import.meta.url));
  for (let dir = here; ; dir = path.dirname(dir)) {
    if (existsSync(path.join(dir, "vsex.slnx"))) return dir;
    if (path.dirname(dir) === dir) break;
  }
  return path.resolve(here, "../../../../..");
}

const GAME_LANG = path.join("assets", "game", "lang", "en.json");
const GAME_BLOCKTYPES = path.join("assets", "survival", "blocktypes");
const GAME_TEXTURES = path.join("assets", "survival", "textures");

// `rel` under the install `VINTAGE_STORY` points at, else under the highest
// `<root>/.game/<version>` that holds it and whose name `named` admits; null
// when neither does.
function gamePath(root: string, rel: string, named: (entry: string) => boolean = () => true): string | null {
  const install = process.env["VINTAGE_STORY"];
  if (install !== undefined && install !== "") {
    const candidate = path.resolve(install, rel);
    if (existsSync(candidate)) return candidate;
  }
  const gameDir = path.resolve(root, ".game");
  let entries: string[];
  try {
    entries = readdirSync(gameDir);
  } catch {
    return null;
  }
  const holding = entries
    .filter((entry) => named(entry) && existsSync(path.join(gameDir, entry, rel)))
    .sort((a, b) => a.localeCompare(b, undefined, { numeric: true }));
  const latest = holding[holding.length - 1];
  return latest !== undefined ? path.join(gameDir, latest, rel) : null;
}

// The vanilla `en.json`, which names every block and item a mod's recipes and
// structures borrow: the install `VINTAGE_STORY` points at, else the highest
// `<root>/.game/<version>` that holds one. Null when no install is present,
// which leaves vanilla codes to be shown prettified.
export function resolveGameLangPath(root: string = workspaceRoot()): string | null {
  return gamePath(root, GAME_LANG);
}

// exlib's own `en.json`, which the guide's `:msg[exlib:key]` reads. The path whether or not the file is there.
export function resolveExlibLangPath(root: string = workspaceRoot()): string {
  return path.resolve(root, "lib", "src", "ExpandedLib", "assets", "exlib", "lang", "en.json");
}

// The vanilla `assets/survival/blocktypes` folder, found as the lang file is
// but only under a `.game` folder named a plain dotted version (`1.22`, not
// `1.22-server`), the install the shape tool draws game blocks from; null when
// no install is present.
export function resolveGameBlocktypesDir(root: string = workspaceRoot()): string | null {
  return gamePath(root, GAME_BLOCKTYPES, (entry) => /^\d+(\.\d+)*$/.test(entry));
}

// The game install the shape tool paints vanilla textures from: the install
// `VINTAGE_STORY` points at when it holds `assets/survival/textures`, else the
// highest `<root>/.game/<version>` that does, named a plain dotted version.
// The dedicated-server archive ships almost none of them, so it never
// qualifies. Null when no client install is present.
export function resolveGameInstall(root: string = workspaceRoot()): string | null {
  const textures = gamePath(root, GAME_TEXTURES, (entry) => /^\d+(\.\d+)*$/.test(entry));
  return textures === null ? null : path.resolve(textures, "..", "..", "..");
}

const LEGACY_PREFIX = "legacy/";

// A table path as an absolute one: under `root`, except that with EXWIKI_LEGACY
// set a path leading `legacy/` lies under that directory instead.
function absolute(root: string, rel: string): string {
  const legacy = process.env["EXWIKI_LEGACY"];
  if (legacy !== undefined && legacy !== "" && rel.startsWith(LEGACY_PREFIX)) {
    return path.resolve(legacy, rel.slice(LEGACY_PREFIX.length));
  }
  return path.resolve(root, rel);
}

// The folders a planned layout `<family>/<machine>.json` is looked up in, in order. A mod's `assets/*/layouts`
// files are another format the schematic tool does not draw.
export function layoutDirs(root: string = workspaceRoot()): string[] {
  return [path.resolve(root, DRAWINGS, "layouts")];
}

// The folder a shape's `wiki:<name>` texture is read from.
export function wikiTexturesDir(root: string = workspaceRoot()): string {
  return path.resolve(root, DRAWINGS, "textures");
}

const isTreeMod = (row: SourceRow): boolean =>
  row.dataDir?.startsWith("mods/") === true || row.dataDir?.startsWith("lib/samples/") === true;

export function resolveSources(root: string = workspaceRoot()): ResolvedSource[] {
  return TABLE.map((row) => ({
    section: row.section,
    key: row.key,
    markdownDir: absolute(root, row.markdown),
    imagesDir: absolute(root, row.images ?? row.markdown),
    sidebarPath: row.sidebar !== null ? absolute(root, row.sidebar) : null,
    langPath: row.lang !== null ? absolute(root, row.lang) : null,
    dataDir: row.dataDir !== null ? absolute(root, row.dataDir) : null,
    docsDir: row.docs !== undefined ? absolute(root, row.docs) : null,
    logoPath: row.logo !== null ? absolute(root, row.logo) : null,
    modinfoPath: row.modinfo !== undefined ? absolute(root, row.modinfo) : null,
    download: row.download ?? null,
    release: row.release !== null ? { side: row.release.side, file: absolute(root, row.release.file) } : null,
    handbook:
      row.handbook !== null
        ? { sources: absolute(root, row.handbook.sources), descriptors: absolute(root, row.handbook.descriptors) }
        : null,
    plants:
      row.plants !== null
        ? {
            drawio: row.plants.drawio !== null ? absolute(root, row.plants.drawio) : null,
            setups: row.plants.setups !== null ? absolute(root, row.plants.setups) : null,
            recordings: absolute(root, row.plants.recordings)
          }
        : null,
    shapeDirs: isTreeMod(row)
      ? [absolute(root, `${row.dataDir}/shapes`), path.resolve(root, DRAWINGS)]
      : null,
    markdownRel: row.markdown,
    langRel: row.lang
  }));
}

export interface ResolvedLibrarySource {
  // The folder of the books table and its citations.
  booksDir: string;
  // The folder of the notes.
  researchDir: string;
  // The root-relative form of both, for messages.
  booksRel: string;
  researchRel: string;
}

// Where the Library reads its books table and its notes.
export function resolveLibrarySource(root: string = workspaceRoot()): ResolvedLibrarySource {
  return {
    booksDir: absolute(root, LIBRARY.books),
    researchDir: absolute(root, LIBRARY.research),
    booksRel: LIBRARY.books,
    researchRel: LIBRARY.research
  };
}

export interface ResolvedSectionSource {
  section: Section;
  planned?: true;
  markdownDir: string;
  plants: { drawio: string | null; setups: string | null; recordings: string } | null;
  // The root-relative form of markdownDir, for the edit link.
  markdownRel: string;
}

export function resolveSectionSources(root: string = workspaceRoot()): ResolvedSectionSource[] {
  return SECTION_TABLE.map((row) => ({
    section: row.section,
    ...(row.planned ? { planned: row.planned } : {}),
    markdownDir: absolute(root, row.markdown),
    plants:
      row.plants !== null
        ? {
            drawio: row.plants.drawio !== null ? absolute(root, row.plants.drawio) : null,
            setups: row.plants.setups !== null ? absolute(root, row.plants.setups) : null,
            recordings: absolute(root, row.plants.recordings)
          }
        : null,
    markdownRel: row.markdown
  }));
}
