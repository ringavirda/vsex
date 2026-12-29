import type { Section } from "@exwiki/content";

// Where a page of a key answers. A key's own index route is the one canonical
// Home, so the nav entry for it carries an empty slug and links there.
export function pageHref(section: Section, key: string, slug: string): string {
  return slug === "" ? `/${section}/${key}/` : `/${section}/${key}/${slug}/`;
}

// Where a kind's index page of tiles answers: `kind` is the id of its tab (`parts`).
export function kindHref(section: Section, key: string, kind: string): string {
  return `/${section}/${key}/${kind}/`;
}

const INDEXED_KINDS: readonly string[] = ["machines", "stations", "parts", "materials"];

// Where a tab of a key leads: a kind of thing opens its picture index, any other tab its first page.
export function tabHref(section: Section, key: string, tab: { id: string; slug: string }): string {
  return INDEXED_KINDS.includes(tab.id) ? kindHref(section, key, tab.id) : pageHref(section, key, tab.slug);
}

// Where a key's library inside the mod's frame answers, or one of its books.
export function libraryHref(section: Section, key: string, book?: string): string {
  return book === undefined ? `/${section}/${key}/library/` : `/${section}/${key}/library/${book}/`;
}

// The anchor of a group's tiles on its kind's index page.
export function groupId(title: string): string {
  return `group-${title.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "")}`;
}
