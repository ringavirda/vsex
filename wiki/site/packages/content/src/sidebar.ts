// Turns a GitHub-wiki `_Sidebar.md` into a nav tree, and groups a key's own
// pages by kind and by the order their mechanics put them in. The shape a
// sidebar file has in practice (exlib's own) is a run of ATX headings or
// bold-only paragraphs as group titles, each followed by a markdown list of
// `[Title](Page)` links, possibly nested for sub-groups. A key with no
// sidebar file falls back to `defaultNav`: Home first, then the rest
// alphabetically.
import { unified } from "unified";
import remarkParse from "remark-parse";
import { toString } from "mdast-util-to-string";
import type { List, ListItem, Root, RootContent } from "mdast";
import type { KeyTab, PageKind } from "./pages.js";
import { STRINGS } from "./strings.js";

export interface NavNode {
  title: string;
  slug?: string;
  // The whole path, for an entry that lies outside the key.
  route?: string;
  children: NavNode[];
}

// A key's own index route is the one canonical Home, so a sidebar entry
// points there rather than at a second copy of the page.
export const HOME_SLUG = "";

// The slug a hand-written sidebar link carries: its own url, except that a
// link to the key's `Home` page is the index route, which is the only one
// built.
function slugFromUrl(url: string): string {
  const bare = url.replace(/^\.\//, "").replace(/\.md$/, "").replace(/\/$/, "");
  return bare === "Home" ? HOME_SLUG : url;
}

function linkFromItem(item: ListItem): { title: string; slug: string } | null {
  for (const child of item.children) {
    if (child.type !== "paragraph") continue;
    for (const inline of child.children) {
      if (inline.type === "link") return { title: toString(inline), slug: slugFromUrl(inline.url) };
    }
  }
  return null;
}

function nestedList(item: ListItem): List | null {
  return item.children.find((child): child is List => child.type === "list") ?? null;
}

function nodesFromList(list: List): NavNode[] {
  const nodes: NavNode[] = [];
  for (const item of list.children) {
    const link = linkFromItem(item);
    if (link === null) continue;
    const nested = nestedList(item);
    nodes.push({
      title: link.title,
      slug: link.slug,
      children: nested !== null ? nodesFromList(nested) : []
    });
  }
  return nodes;
}

// A heading, or a paragraph whose only content is bold text - both name a
// group in the sidebars this pipeline reads.
function groupTitle(node: RootContent): string | null {
  if (node.type === "heading") return toString(node);
  if (node.type === "paragraph" && node.children.length === 1 && node.children[0]?.type === "strong") {
    return toString(node);
  }
  return null;
}

export function parseSidebar(markdown: string): NavNode[] {
  const tree: Root = unified().use(remarkParse).parse(markdown);
  const nav: NavNode[] = [];
  let current: NavNode | null = null;

  for (const node of tree.children) {
    const title = groupTitle(node);
    if (title !== null) {
      current = { title, children: [] };
      nav.push(current);
      continue;
    }
    if (node.type === "list") {
      const items = nodesFromList(node);
      if (current !== null) current.children.push(...items);
      else nav.push(...items);
    }
  }

  return nav;
}

export function defaultNav(pages: { slug: string; title: string }[]): NavNode[] {
  const home = pages.find((page) => page.slug === "Home");
  const rest = pages
    .filter((page) => page.slug !== "Home")
    .sort((a, b) => a.title.localeCompare(b.title));
  const nav = rest.map((page) => ({ title: page.title, slug: page.slug, children: [] }));
  if (home !== undefined) nav.unshift({ title: home.title, slug: HOME_SLUG, children: [] });
  return nav;
}

interface GroupedPage {
  slug: string;
  title: string;
  kind: PageKind;
  // The lowest order of a mechanic covering the page; a page no ordered
  // mechanic covers sorts after every page one does.
  order?: number | null;
  // Where the page stands in that mechanic's own `covers` list, which the
  // writers keep in build order.
  coverIndex?: number | null;
  // The roadmap stage a Design page is filed under, when it names one.
  stage?: string | null;
  // On a page of the page table: the group it stands in and its place in the table.
  group?: string | null;
  tablePos?: number | null;
}

// What the writers say about a key's folders: the title each carries and the
// order they place them in.
export interface FolderGroups {
  labels: Record<string, string>;
  order: string[];
}

function leaf(page: GroupedPage): NavNode {
  return { title: page.title, slug: page.slug, children: [] };
}

function byTitle(a: GroupedPage, b: GroupedPage): number {
  return a.title.localeCompare(b.title);
}

// A page no mechanic places sorts last, whatever its title.
const UNPLACED = Number.MAX_SAFE_INTEGER;

function orderOf(page: GroupedPage): number {
  return page.order ?? UNPLACED;
}

function coverIndexOf(page: GroupedPage): number {
  return page.coverIndex ?? UNPLACED;
}

// The order a group reads in: the covering mechanic first, then the place the
// mechanic's own `covers` list gives the page, then the title.
function byPlace(a: GroupedPage, b: GroupedPage): number {
  return orderOf(a) - orderOf(b) || coverIndexOf(a) - coverIndexOf(b) || byTitle(a, b);
}

// The folder a page is grouped under: the first one below `blocks/` or
// `items/`, so a deep tree still reads as a handful of groups. Null for a
// file directly in the tree's root.
function folderOf(slug: string): string | null {
  const parts = slug.split("/");
  return parts.length > 2 ? (parts[1] ?? null) : null;
}

interface FolderEntry {
  // Where the writers placed the folder by hand, else UNPLACED.
  placed: number;
  order: number;
  coverIndex: number;
  label: string;
  node: NavNode;
}

// A folder with no title of its own, as the sidebar shows it: the directory
// name with its dashes opened out and its first letter capitalised, never the
// bare lowercase code.
function prettyFolder(folder: string): string {
  const words = folder.replace(/[-_]/g, " ").trim();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

// Blocks and items are grouped by the folder their definition file sits in,
// always: a folder is titled from the key's own `_groups.md` and placed where
// that file puts it, else after its earliest-placed member; its members read
// in the order their mechanics build them; a file with no folder stands as an
// entry of its own. Two folders that `_groups.md` titles alike are one
// category, placed by the earlier of the two.
function folderGrouped(pages: GroupedPage[], groups: FolderGroups): NavNode[] {
  const entries: FolderEntry[] = pages
    .filter((page) => folderOf(page.slug) === null)
    .map((page) => ({
      placed: UNPLACED,
      order: orderOf(page),
      coverIndex: coverIndexOf(page),
      label: page.title,
      node: leaf(page)
    }));

  const folders = new Map<string, GroupedPage[]>();
  for (const page of pages) {
    const folder = folderOf(page.slug);
    if (folder === null) continue;
    folders.set(folder, [...(folders.get(folder) ?? []), page]);
  }
  const byLabel = new Map<string, { folders: string[]; members: GroupedPage[] }>();
  for (const [folder, members] of folders) {
    const label = groups.labels[folder] ?? prettyFolder(folder);
    const bucket = byLabel.get(label) ?? { folders: [], members: [] };
    bucket.folders.push(folder);
    bucket.members.push(...members);
    byLabel.set(label, bucket);
  }
  for (const [label, bucket] of byLabel) {
    const placements = bucket.folders.map((folder) => groups.order.indexOf(folder)).filter((i) => i >= 0);
    entries.push({
      placed: placements.length === 0 ? UNPLACED : Math.min(...placements),
      order: Math.min(...bucket.members.map(orderOf)),
      coverIndex: Math.min(...bucket.members.map(coverIndexOf)),
      label,
      node: { title: label, children: [...bucket.members].sort(byPlace).map(leaf) }
    });
  }

  return entries
    .sort(
      (a, b) =>
        a.placed - b.placed ||
        a.order - b.order ||
        a.coverIndex - b.coverIndex ||
        a.label.localeCompare(b.label)
    )
    .map((entry) => entry.node);
}

// Megablocks and blocks share one top-level group: a folder can hold both
// kinds (a megablock and the plain block it is built from, say), and splitting
// them across two top-level groups left that folder half-full in each.
const GROUPS: { title: string; kinds: PageKind[] }[] = [
  { title: STRINGS.groups.mechanics, kinds: ["mechanic"] },
  { title: STRINGS.groups.structures, kinds: ["structure"] },
  { title: STRINGS.groups.blocks, kinds: ["megablock", "block"] },
  { title: STRINGS.groups.items, kinds: ["item"] }
];

// Blocks, megablocks and items are read through their folders; the other
// kinds are short enough to read straight.
const FOLDERED: PageKind[] = ["megablock", "block", "item"];

// The nav of one key: the pages of the parsed `_Sidebar.md` first, or a Start
// group of Home and the other wiki pages, then one group per row of `GROUPS`,
// each only when it has entries.
export function groupedNav(
  pages: GroupedPage[],
  parsed: NavNode[],
  groups: FolderGroups = { labels: {}, order: [] }
): NavNode[] {
  const nav: NavNode[] = [];
  const wiki = pages.filter((page) => page.kind === "wiki");
  if (parsed.length > 0) nav.push(...parsed);
  else if (wiki.length > 0) nav.push({ title: STRINGS.groups.start, children: defaultNav(wiki) });

  for (const group of GROUPS) {
    const members = pages.filter((page) => group.kinds.includes(page.kind));
    if (members.length === 0) continue;
    const children = group.kinds.some((kind) => FOLDERED.includes(kind))
      ? folderGrouped(members, groups)
      : [...members].sort(byPlace).map(leaf);
    nav.push({ title: group.title, children });
  }
  return nav;
}

// The groups of the Design tab in the order they read; a folder none of them
// names follows, titled from its name.
const DESIGN_GROUPS: { folder: string | null; title: string }[] = [
  { folder: "foundations", title: STRINGS.groups.foundations },
  { folder: null, title: STRINGS.groups.overview },
  { folder: "processes", title: STRINGS.groups.processes },
  { folder: "machines", title: STRINGS.groups.machines },
  { folder: "mechanics", title: STRINGS.groups.mechanics },
  { folder: "items", title: STRINGS.groups.items }
];

function designFolder(slug: string): string | null {
  const parts = slug.replace(/^design\//, "").split("/");
  return parts.length > 1 ? (parts[0] ?? null) : null;
}

// The nav of the Design tab: one group per folder of the design tree, the
// files at its top level as Overview, then a group per `stage` the pages name,
// the stages by their lowest `order`; each group by `order` then title. A stage
// titled as one of the folders' groups adds its pages to that group.
export function designNav(pages: GroupedPage[]): NavNode[] {
  const byOrder = (a: GroupedPage, b: GroupedPage): number => orderOf(a) - orderOf(b) || byTitle(a, b);
  const filed = pages.filter((page) => !page.stage);
  const folders = new Set(filed.map((page) => designFolder(page.slug)));
  const named = new Set(DESIGN_GROUPS.map((group) => group.folder));
  const others = [...folders].filter((folder): folder is string => folder !== null && !named.has(folder)).sort();
  const groups = [...DESIGN_GROUPS, ...others.map((folder) => ({ folder, title: prettyFolder(folder) }))];
  const nav: NavNode[] = [];
  const shown = new Set<string>();
  for (const group of groups) {
    const members = filed.filter((page) => designFolder(page.slug) === group.folder);
    if (members.length === 0) continue;
    const joined = pages.filter((page) => page.stage === group.title);
    shown.add(group.title);
    nav.push({ title: group.title, children: [...[...members].sort(byOrder), ...joined.sort(byOrder)].map(leaf) });
  }
  const staged = pages.filter((page) => page.stage && !shown.has(page.stage));
  const stages = [...new Set(staged.map((page) => page.stage as string))].map((title) => ({
    title,
    members: staged.filter((page) => page.stage === title).sort(byOrder)
  }));
  stages.sort((a, b) => orderOf(a.members[0] as GroupedPage) - orderOf(b.members[0] as GroupedPage));
  for (const stage of stages) nav.push({ title: stage.title, children: stage.members.map(leaf) });
  return nav;
}

export type TabId = "wiki" | "guides" | "design";

// The tab a page of a key with design docs belongs to: Home and the catalogue
// kinds are the Wiki, mechanics and the other wiki pages the Guides.
export function tabOf(page: { slug: string; kind: PageKind }): TabId {
  if (page.slug === "Home") return "wiki";
  switch (page.kind) {
    case "block":
    case "megablock":
    case "structure":
    case "item":
      return "wiki";
    case "design":
      return "design";
    default:
      return "guides";
  }
}

function firstSlug(nav: NavNode[]): string | null {
  for (const node of nav) {
    if (node.slug !== undefined) return node.slug;
    const inner = firstSlug(node.children);
    if (inner !== null) return inner;
  }
  return null;
}

// The tabs of a key with design docs: each the nav of its own pages (the
// Design's by `designNav`), the Wiki opening at the key's home and the others at their first page. A tab with no
// entry is left out.
export function keyTabs(
  pages: GroupedPage[],
  parsed: NavNode[],
  groups: FolderGroups = { labels: {}, order: [] }
): KeyTab[] {
  const tabs: KeyTab[] = [];
  for (const id of ["wiki", "guides", "design"] as const) {
    const members = pages.filter((page) => tabOf(page) === id);
    const nav = id === "design" ? designNav(members) : groupedNav(members, id === "wiki" ? parsed : [], groups);
    const slug = id === "wiki" ? HOME_SLUG : firstSlug(nav);
    if (slug === null || nav.length === 0) continue;
    tabs.push({ id, title: STRINGS.tabs[id], slug, nav });
  }
  return tabs;
}

// The tabs of a key with a page table, in the order they stand: the Guide (the guide pages), one tab for each kind of the table with its groups in
// table order, Mechanics, then Design. A tab with no page is left out; each opens at its first page.
export const TABLE_TABS = ["guide", "machines", "stations", "parts", "materials", "mechanics", "design"] as const;
export type TableTabId = (typeof TABLE_TABS)[number];

const TABLE_TAB_OF: Partial<Record<PageKind, TableTabId>> = {
  guide: "guide",
  machine: "machines",
  station: "stations",
  part: "parts",
  material: "materials",
  mechanic: "mechanics",
  design: "design"
};

function byTablePos(a: GroupedPage, b: GroupedPage): number {
  return (a.tablePos ?? UNPLACED) - (b.tablePos ?? UNPLACED);
}

function tableTabNav(id: TableTabId, members: GroupedPage[]): NavNode[] {
  if (id === "design") return designNav(members);
  if (id === "guide" || id === "mechanics") return [...members].sort(byPlace).map(leaf);
  const groups = new Map<string, GroupedPage[]>();
  for (const page of [...members].sort(byTablePos)) {
    const title = page.group ?? "";
    groups.set(title, [...(groups.get(title) ?? []), page]);
  }
  return [...groups].map(([title, pages]) => ({ title, children: pages.map(leaf) }));
}

export function tableTabs(pages: GroupedPage[]): KeyTab[] {
  const tabs: KeyTab[] = [];
  for (const id of TABLE_TABS) {
    const members = pages.filter((page) => page.slug !== "Home" && TABLE_TAB_OF[page.kind] === id);
    const nav = tableTabNav(id, members);
    const slug = firstSlug(nav);
    if (slug === null) continue;
    tabs.push({ id, title: STRINGS.pageTable.tabs[id], slug, nav });
  }
  return tabs;
}
