// The page table of a current source-based mod: `_pages.md` at the root of its
// wiki directory says which page each family is on, and the page's kind and
// group. The order of the file is the order of the sidebar, the home's cards
// and Previous and Next.
import { readFile } from "node:fs/promises";
import { parse as parseYaml } from "yaml";
import type { Family } from "./catalogue.js";
import { matchesFamily } from "./naming.js";
import type { PageKind } from "./pages.js";

// The kinds a family can be on; `guide`, `mechanics` and `design` pages come from
// their own files.
export const TABLE_KINDS = ["machines", "stations", "parts", "materials"] as const;
export type TableKind = (typeof TABLE_KINDS)[number];

export const TABLE_PAGE_KIND: Record<TableKind, PageKind> = {
  machines: "machine",
  stations: "station",
  parts: "part",
  materials: "material"
};

export interface TableState {
  // The state's id as its address carries it: `<page>/#<id>`.
  id: string;
  selectors: string[];
}

export interface TablePage {
  kind: TableKind;
  group: string;
  slug: string;
  // Absent: the page takes the name of its last state, else of its first block.
  title: string | null;
  blocks: string[];
  states: TableState[];
  // A page of tackle: one row for each code of its families, linking to what the code is for.
  tackle: boolean;
}

export interface PageTable {
  pages: TablePage[];
}

// A page of the table with the families its selectors reach.
export interface ResolvedPage {
  page: TablePage;
  // The page's slug in the key: `<kind>/<slug>`.
  address: string;
  // The blocks' families, then each state's, each family once.
  families: Family[];
  // The state a family stands for, for the families a state's selectors reach.
  stateOf: Map<Family, string>;
  // The family a title is taken from: the first of the last state, else of the first block.
  titleFamily: Family;
}

const SLUG = /^[a-z0-9][a-z0-9-]*$/;

function record(value: unknown): Record<string, unknown> | null {
  return value !== null && typeof value === "object" && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
}

function strings(value: unknown): string[] | null {
  return Array.isArray(value) && value.every((entry) => typeof entry === "string") ? (value) : null;
}

function readPage(kind: TableKind, group: string, raw: unknown, rel: string, errors: string[]): TablePage | null {
  const entry = record(raw);
  const slug = entry?.["slug"];
  if (entry === null || typeof slug !== "string" || !SLUG.test(slug)) {
    errors.push(`${rel}: a page of ${kind}/${group} has no slug of lowercase letters, digits and dashes`);
    return null;
  }
  const where = `${rel}: ${kind}/${slug}`;
  const title = entry["title"];
  if (title !== undefined && typeof title !== "string") errors.push(`${where}: title is not text`);
  const tackle = entry["tackle"];
  if (tackle !== undefined && typeof tackle !== "boolean") errors.push(`${where}: tackle is not true or false`);
  const blocks = entry["blocks"] === undefined ? [] : strings(entry["blocks"]);
  if (blocks === null) errors.push(`${where}: blocks is not a list of selectors`);
  const states: TableState[] = [];
  if (entry["states"] !== undefined) {
    const map = record(entry["states"]);
    if (map === null) errors.push(`${where}: states is not a map of id to selectors`);
    for (const [id, value] of Object.entries(map ?? {})) {
      const selectors = strings(value);
      if (selectors === null) errors.push(`${where}: state ${id} is not a list of selectors`);
      else states.push({ id, selectors });
    }
  }
  return { kind, group, slug, title: typeof title === "string" ? title : null, blocks: blocks ?? [], states, tackle: tackle === true };
}

/**
 * Reads a key's page table.
 *
 * @param file Absolute path of `_pages.md`.
 * @param rel Its path from the workspace, for the error messages.
 * @param errors Receives one message for each fault of the file's shape: an unknown kind, a
 *   page without a valid slug, a slug used twice in a kind, a selector list that is no list.
 * @returns The pages in file order, kind by kind as the file lists them; null when the file is missing.
 */
export async function readPageTable(file: string, rel: string, errors: string[]): Promise<PageTable | null> {
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return null;
  }
  const block = /^---\r?\n([\s\S]*?)\r?\n---/.exec(raw)?.[1];
  let data: unknown = null;
  try {
    data = block === undefined ? null : parseYaml(block);
  } catch (error) {
    errors.push(`${rel}: ${error instanceof Error ? error.message : String(error)}`);
  }
  const kinds = record(record(data)?.["kinds"]);
  if (kinds === null) {
    errors.push(`${rel}: the frontmatter has no kinds map`);
    return { pages: [] };
  }
  const pages: TablePage[] = [];
  for (const [name, groups] of Object.entries(kinds)) {
    if (!(TABLE_KINDS as readonly string[]).includes(name)) {
      errors.push(`${rel}: ${name} is no kind of page (${TABLE_KINDS.join(", ")})`);
      continue;
    }
    const kind = name as TableKind;
    const seen = new Set<string>();
    for (const entry of Array.isArray(groups) ? (groups as unknown[]) : []) {
      const group = record(entry);
      const title = group?.["group"];
      if (group === null || typeof title !== "string" || !Array.isArray(group["pages"])) {
        errors.push(`${rel}: a group of ${kind} has no name and list of pages`);
        continue;
      }
      for (const item of group["pages"] as unknown[]) {
        const page = readPage(kind, title, item, rel, errors);
        if (page === null) continue;
        if (seen.has(page.slug)) errors.push(`${rel}: ${kind}/${page.slug} is listed twice`);
        else pages.push(page);
        seen.add(page.slug);
      }
    }
  }
  return { pages };
}

function familyName(family: Family): string {
  return `${family.kind === "block" ? "blocks" : "items"}/${family.relPath}`;
}

/**
 * Settles which family is on which page.
 *
 * @param table The page table.
 * @param families The families that take a page: the key's, hidden ones left out.
 * @param rel The table's path from the workspace, for the error messages.
 * @param errors Receives one message for each selector that reaches no family, each page with no
 *   family, each family on two pages and each family on none.
 * @returns The pages with their families, in table order; a faulty page is kept with what it reaches.
 */
export function resolvePageTable(table: PageTable, families: Family[], rel: string, errors: string[]): ResolvedPage[] {
  const owner = new Map<Family, string>();
  const resolved: ResolvedPage[] = [];
  for (const page of table.pages) {
    const address = `${page.kind}/${page.slug}`;
    const found: Family[] = [];
    const stateOf = new Map<Family, string>();
    const reach = (selector: string): Family[] => {
      const reached = families.filter((family) => matchesFamily(selector, family));
      if (reached.length === 0) errors.push(`${rel}: ${address}: ${selector} reaches no family`);
      return reached;
    };
    for (const selector of page.blocks) {
      for (const family of reach(selector)) if (!found.includes(family)) found.push(family);
    }
    let last: Family | undefined;
    for (const state of page.states) {
      const reached = state.selectors.flatMap(reach);
      last = reached[0] ?? last;
      for (const family of reached) {
        if (!stateOf.has(family)) stateOf.set(family, state.id);
        if (!found.includes(family)) found.push(family);
      }
    }
    for (const family of found) {
      const other = owner.get(family);
      if (other !== undefined && other !== address) {
        errors.push(`${rel}: ${familyName(family)} is on two pages, ${other} and ${address}`);
      } else owner.set(family, address);
    }
    const titleFamily = last ?? found[0];
    if (titleFamily === undefined) {
      errors.push(`${rel}: ${address} has no family`);
      continue;
    }
    resolved.push({ page, address, families: found, stateOf, titleFamily });
  }
  for (const family of families) {
    if (!owner.has(family)) errors.push(`${rel}: ${familyName(family)} is on no page`);
  }
  return resolved;
}

// One panel of a part or material page: a family, the state it is shown under, and the panel's anchor.
export interface PagePanel {
  family: Family;
  state: string;
  id: string;
}

/**
 * The panels of a page of parts or materials: one for each family, in the order of the page's states.
 *
 * @param entry The resolved page.
 * @returns A family with a state of its own follows that state, a family with none follows the
 *   last state (the page's slug where the page has no states), after the families that name it.
 *   The first panel of a state is anchored by the state's id, each later one by the state's id and
 *   its family's code (and a number where two families share the code).
 */
export function panelsOf(entry: ResolvedPage): PagePanel[] {
  const ids = entry.page.states.map((state) => state.id);
  if (ids.length === 0) ids.push(entry.page.slug);
  const finished = ids[ids.length - 1] as string;
  const panels: PagePanel[] = [];
  for (const state of ids) {
    const named = entry.families.filter((family) => entry.stateOf.get(family) === state);
    const loose = state === finished ? entry.families.filter((family) => !entry.stateOf.has(family)) : [];
    [...named, ...loose].forEach((family, at) => {
      let id = at === 0 ? state : `${state}-${family.code}`;
      for (let n = 2; panels.some((panel) => panel.id === id); n++) id = `${state}-${family.code}-${n}`;
      panels.push({ family, state, id });
    });
  }
  return panels;
}
