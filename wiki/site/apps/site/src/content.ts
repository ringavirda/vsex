// Loads every content index the pipeline wrote under
// apps/site/src/content/<section>/<key>/index.json, and every section's own
// pages from <section>/section.json, at build time, eagerly. The indexes carry
// no page text: each page's html is its own file under text/ beside the index,
// loaded on demand by `loadText`. `setIndexesForTest`, `setSectionPagesForTest`
// and `setTextsForTest` are the seams tests use to render against a fixture
// instead of the real (possibly empty) generated content; a fixture page may
// carry its html inline.
import type { NavNode, Page, PageCounts, PageIndex, Section, SectionIndex } from "@exwiki/content";

const modules = import.meta.glob<{ default: PageIndex }>("./content/*/*/index.json", {
  eager: true
});

let indexes: PageIndex[] = Object.values(modules).map((module) => module.default);

export function setIndexesForTest(next: PageIndex[]): void {
  indexes = next;
}

const sectionModules = import.meta.glob<{ default: SectionIndex }>("./content/*/section.json", {
  eager: true
});

let sectionIndexes: SectionIndex[] = Object.values(sectionModules).map((module) => module.default);

export function setSectionPagesForTest(next: SectionIndex[]): void {
  sectionIndexes = next;
}

let texts: Record<string, () => Promise<string>> = import.meta.glob<string>("./content/**/text/**/*.html", {
  query: "?raw",
  import: "default"
});

const loadedTexts = new Map<string, string>();

export function setTextsForTest(next: Record<string, () => Promise<string>>): void {
  texts = next;
  loadedTexts.clear();
}

// `key` is null for a page of the section itself.
function textPath(section: Section, key: string | null, slug: string): string {
  return key === null ? `./content/${section}/text/${slug}.html` : `./content/${section}/${key}/text/${slug}.html`;
}

// Fetches a page's text so `pageHtml` can answer for it. Rejects when the
// text cannot be loaded; a page already loaded resolves at once.
export async function loadText(section: Section, key: string | null, slug: string): Promise<void> {
  const path = textPath(section, key, slug);
  if (loadedTexts.has(path)) return;
  const load = texts[path];
  if (load === undefined) throw new Error(`no text for ${path}`);
  loadedTexts.set(path, await load());
}

// A page's html: its own when a fixture carries it inline, else the text
// `loadText` fetched; empty when neither is there.
export function pageHtml(page: Page, section: Section, key: string | null): string {
  const inline = (page as Partial<Page>).html;
  return inline ?? loadedTexts.get(textPath(section, key, page.slug)) ?? "";
}

// A section's own pages in the order the build wrote them; empty for a
// section that has none.
export function sectionPages(section: Section): Page[] {
  return sectionIndexes.find((entry) => entry.section === section)?.pages ?? [];
}

// The planned mods' pages in the order they are to be built; only the preview section holds any.
export function plannedMods(section: Section): Page[] {
  return sectionPages(section).filter((page) => page.kind === "planned");
}

// A section's own sidebar groups, when its build wrote them (the Library);
// undefined for a section whose pages are a flat list.
export function sectionNav(section: Section): NavNode[] | undefined {
  return sectionIndexes.find((entry) => entry.section === section)?.nav;
}

const SECTION_ORDER: Section[] = ["modders", "current", "preview"];

// The order a section's keys are offered in: 0.9 before 0.7, the current
// mods with the released one first, the preview mods alphabetically.
const KEY_ORDER: Record<Section, string[]> = {
  modders: ["0.9", "0.7"],
  current: ["iiex", "bbm", "smex", "ppex", "exlib"],
  preview: ["iiex"],
  library: []
};

export function sections(): Section[] {
  const present = new Set(indexes.map((entry) => entry.section));
  return SECTION_ORDER.filter((section) => present.has(section));
}

export function keys(section: Section): string[] {
  const present = new Set(
    indexes.filter((entry) => entry.section === section).map((entry) => entry.key)
  );
  const ordered = KEY_ORDER[section].filter((key) => present.has(key));
  const rest = [...present].filter((key) => !ordered.includes(key)).sort();
  return [...ordered, ...rest];
}

export function index(section: Section, key: string): PageIndex | undefined {
  return indexes.find((entry) => entry.section === section && entry.key === key);
}

export function page(section: Section, key: string, slug: string) {
  return index(section, key)?.pages.find((candidate) => candidate.slug === slug);
}

// The `<section>/<key>` of every mod whose library holds `book`.
export function citing(book: string): string[] {
  return indexes.filter((entry) => entry.books?.includes(book)).map((entry) => `${entry.section}/${entry.key}`);
}

const TERMS: { field: keyof PageCounts; one: string; many: string }[] = [
  { field: "machines", one: "machine", many: "machines" },
  { field: "stations", one: "station", many: "stations" },
  { field: "parts", one: "part", many: "parts" },
  { field: "materials", one: "material", many: "materials" },
  { field: "mechanics", one: "mechanic", many: "mechanics" },
  { field: "structures", one: "structure", many: "structures" },
  { field: "megablocks", one: "megablock", many: "megablocks" },
  { field: "blocks", one: "block", many: "blocks" },
  { field: "items", one: "item", many: "items" },
  { field: "pages", one: "page", many: "pages" }
];

// The counts line under a card: every non-zero term, versions first when given, so a section
// with no blocks of its own never reads "0 blocks"; empty when nothing is counted.
export function formatCounts(counts: PageCounts, versions?: number): string {
  const parts: string[] = [];
  if (versions !== undefined && versions > 0) parts.push(`${versions} version${versions === 1 ? "" : "s"}`);
  for (const term of TERMS) {
    const count = counts[term.field] ?? 0;
    if (count > 0) parts.push(`${count} ${count === 1 ? term.one : term.many}`);
  }
  return parts.join(", ");
}
