import type { KeyTab, NavNode, PageIndex } from "@exwiki/content";

function holds(nodes: NavNode[], slug: string): boolean {
  return nodes.some((node) => node.slug === slug || holds(node.children, slug));
}

// The tab of a tabbed key that holds `slug`; the Wiki tab when `slug` is
// absent (the key's home). Undefined on a key without tabs, or when no tab
// holds the slug.
export function activeTab(index: PageIndex, slug?: string): KeyTab | undefined {
  if (index.tabs === undefined) return undefined;
  if (slug === undefined) return index.tabs.find((tab) => tab.id === "wiki");
  return index.tabs.find((tab) => holds(tab.nav, slug));
}

// The order Sidebar displays a key's pages in, and Wiki's prev/next walks: the
// nav of the tab holding `slug` on a tabbed key, else the grouped nav the
// content build wrote into the index (Start or the parsed `_Sidebar.md`, then
// Mechanics, Structures, Blocks, Items).
export function sidebarOrder(index: PageIndex, slug?: string): NavNode[] {
  return activeTab(index, slug)?.nav ?? index.nav;
}

// The plant page stands in no tab; the guide's sidebar lists it under the goal of the step that builds its furnace.
export const PLANT_SLUG = "Blast-furnace-plant";
const PLANT_STEP = "guide/blastfurnace";

// The guide's sidebar: a group for each goal, each step numbered by its place in the whole guide. Undefined for a
// key whose guide names no goals.
export function guideOrder(index: PageIndex): NavNode[] | undefined {
  if (index.guide === undefined) return undefined;
  const titleOf = (slug: string): string => index.pages.find((page) => page.slug === slug)?.title ?? slug;
  const plant = index.pages.some((page) => page.slug === PLANT_SLUG);
  let step = 0;
  return index.guide.map((stage) => {
    const children: NavNode[] = stage.slugs.map((slug) => {
      step += 1;
      return { slug, title: `${step}. ${titleOf(slug)}`, children: [] };
    });
    if (plant && stage.slugs.includes(PLANT_STEP)) children.push({ slug: PLANT_SLUG, title: titleOf(PLANT_SLUG), children: [] });
    return { title: stage.title, children };
  });
}

const LEGACY_TABS: string[] = ["wiki", "guides", "design"];

// Whether the key's tabs are the kinds of its page table; false on a key without tabs
// or with the Wiki, Guides and Design tabs.
export function hasKindTabs(index: PageIndex): boolean {
  return index.tabs?.some((tab) => !LEGACY_TABS.includes(tab.id)) ?? false;
}
