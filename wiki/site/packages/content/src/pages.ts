// The shape of one built page and of a key's index, shared by the generator,
// the build and the site.
import type { Heading } from "./markdown.js";
import type { NavNode, TabId, TableTabId } from "./sidebar.js";
import type { Section } from "./sources.js";

export type PageKind =
  | "wiki"
  | "mechanic"
  | "structure"
  | "megablock"
  | "block"
  | "item"
  | "guide"
  | "machine"
  | "station"
  | "part"
  | "material"
  | "design"
  | "library"
  | "book"
  | "note"
  | "planned";

export interface CardLink {
  // Empty when no page answers the entry: a vanilla output the site renders
  // as plain text.
  slug: string;
  title: string;
  // The whole route, set when the page belongs to another key of the run;
  // the site builds the route from the slug without it.
  route?: string;
  // Cells this family fills in the structure, on a "Part of" entry only.
  count?: number;
  // What the entry says of the page beside naming it, on a "Part of" entry
  // whose block is one alternative of a cell rather than the cell's own block.
  note?: string;
  // A place in this page instead of a page of its own: the recipes under
  // "Made by" render in the article, so the card points at the heading.
  anchor?: string;
}

// One titled list in a card. The generator decides the groups and their
// order; the site renders them as they come.
export interface CardGroup {
  title: string;
  links: CardLink[];
}

// The facts a card shows above its lists. A structure names no block of its
// own and carries only the box it claims; a block, megablock or item carries
// what its definition file declares and nothing more.
export interface CardFacts {
  // The wildcard the page covers, absent on a structure.
  id?: string;
  // The variants grouped by the name they carry, each name once with the
  // codes it covers. Empty where the summary says all there is to say.
  variants?: { name: string; codes: string[] }[];
  // How many variants the family has, listed or not.
  variantCount?: number;
  // The choices the family offers in words, its placement facings counted
  // rather than listed. Null for a family that offers none.
  variantSummary?: string | null;
  stack?: number | null;
  material?: string | null;
  miningTier?: number | null;
  durability?: number | null;
  toolTier?: number | null;
  attackPower?: number | null;
  // How fast a tool works each block material.
  miningSpeed?: { material: string; speed: number }[];
  // The box the build or the megablock claims, as "w x l x h".
  size?: string | null;
  // The cell a megablock keeps for the sub-machine it drives, as "x,y,z".
  driveCell?: string | null;
}

// The infobox beside a page's article. A mechanic's and a structure's card
// name no family of their own and carry groups alone.
export interface Card {
  facts?: CardFacts;
  groups: CardGroup[];
}

export interface Page {
  slug: string;
  title: string;
  html: string;
  headings: Heading[];
  kind: PageKind;
  // Present on every page that carries an infobox.
  card?: Card;
  // The mod version a mechanic page's facts hold for.
  version?: string;
  // The workspace-relative markdown or lang file the page's text comes from
  // ("wiki/pages/exlib/Home.md"), for the edit link; absent when the build knows
  // none (a fully generated page, or a key with no lang file).
  source?: string;
  // One line of the page's own text for a list of pages; on a planned mod's page only.
  summary?: string;
  // The public path of the page's first picture, or of the page the guide's
  // strip gives it; absent when it shows none.
  picture?: string;
}

// A page as the link resolver and the auto-linker see it, before its body is
// rendered.
export interface PageRef {
  slug: string;
  title: string;
  kind: PageKind;
  // Other names a `[[...]]` link may call the page by: the lang names of a
  // family's variants where the page is titled otherwise.
  aliases?: string[];
}

export interface PageCounts {
  pages: number;
  mechanics: number;
  structures: number;
  megablocks: number;
  blocks: number;
  items: number;
  // The pages of a key with a page table, by kind.
  machines?: number;
  stations?: number;
  parts?: number;
  materials?: number;
}

export interface KeyTab {
  id: TabId | TableTabId;
  title: string;
  // The page the tab opens: "" for the key's home.
  slug: string;
  nav: NavNode[];
}

// The guide's pages under one goal.
export interface GuideStage {
  title: string;
  // Slugs of the guide pages in the guide's order; a page's step number is its place in the whole of `PageIndex.guide`.
  slugs: string[];
}

export interface PageIndex {
  section: Section;
  key: string;
  title: string;
  pages: Page[];
  nav: NavNode[];
  // The slug of a page that was folded into another, or that the key's other
  // side answers for, to where it now answers: a slug of this key, or a whole
  // route that may lie in another section and end in `#id`. Absent when the
  // key moved none. These slugs are not in `pages`.
  redirects?: Record<string, string>;
  // The tabs of a key with design docs, each with its own nav; absent on a
  // key without them. A tab with no pages is not listed.
  tabs?: KeyTab[];
  // The guide's pages grouped under their goals, in the guide's order; absent on a key with no guide.
  guide?: GuideStage[];
  // The first sentence of the Home page's first paragraph, for a section
  // card's blurb; null when the source has no Home page.
  summary: string | null;
  counts: PageCounts;
  // The ids of the books the key's pages cite, in the order the build met
  // them; absent on a key whose pages cite none.
  books?: string[];
  // The releases of the key's roadmap in order, for the home's line; absent
  // on a key with no roadmap.
  releases?: { id: string; title: string; line: string }[];
  // What the mod's modinfo states of the release, for the home; absent on a key with none. `needs` are the
  // dependencies besides the game, `download` null while the mod is not released.
  status?: { version: string; game: string; needs: { mod: string; version: string }[]; download: string | null };
  // Public path under apps/site/public/brand/, or null when the source's
  // logo file is missing (the card falls back to a text tile).
  logo: string | null;
}

// The pages a section carries beside its keys, written to
// apps/site/src/content/<section>/section.json. Each is a wiki page whose
// slug is its file name, routed at `/<section>/<slug>/`.
export interface SectionIndex {
  section: Section;
  pages: Page[];
  // The section's own sidebar, for a section whose pages are not a flat list
  // of wiki pages (the Library).
  nav?: NavNode[];
}
