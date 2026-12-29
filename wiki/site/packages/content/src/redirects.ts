import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import type { PageIndex } from "./pages.js";

// A page folded into another: the route it used to answer at and the route
// that answers now.
export interface MovedRoute {
  from: string;
  to: string;
  // The slug of the page of the same key that answers now; null when the
  // target is a whole route, which may lie in another key or section.
  page: string | null;
}

const WHOLE_ROUTE = /^\//;

/**
 * The routes of a key's folded pages, none of them in its `pages`. A value of
 * `redirects` is the slug of a page of the key, or a whole route (leading
 * `/`, optionally ending in `#id`) that may lie in another key or section.
 *
 * @param index The key's index.
 * @returns One entry per folded page, in slug order; empty when the key folded none.
 */
export function movedRoutes(index: Pick<PageIndex, "section" | "key" | "redirects">): MovedRoute[] {
  return Object.entries(index.redirects ?? {})
    .sort(([a], [b]) => a.localeCompare(b))
    .map(([from, to]) => ({
      from: `/${index.section}/${index.key}/${from}/`,
      to: WHOLE_ROUTE.test(to) ? to : `/${index.section}/${index.key}/${to}/`,
      page: WHOLE_ROUTE.test(to) ? null : to
    }));
}

/**
 * The HTML of a page that has moved: the new route as canonical, a refresh to
 * it, and a mark that keeps the search index from reading the page.
 *
 * @param target Root-relative route of the page that answers now.
 * @param title Title of that page, for the head and the link.
 * @returns A complete document ending in a newline.
 */
export function movedStub(target: string, title: string): string {
  return [
    "<!doctype html>",
    '<html lang="en" data-pagefind-ignore>',
    "<head>",
    '<meta charset="utf-8"/>',
    `<title>${title}</title>`,
    `<link rel="canonical" href="${target}"/>`,
    `<meta http-equiv="refresh" content="0; url=${target}"/>`,
    "</head>",
    `<body><p>This page has moved to <a href="${target}">${title}</a>.</p></body>`,
    "</html>",
    ""
  ].join("\n");
}

/**
 * Writes the stub of every old route a key still answers for under `distDir`:
 * `/<section>/<key>/Home/`, which sends to the key's index, and each page the
 * key folded into another.
 *
 * @param distDir The site's output directory.
 * @param indexes The keys' indexes.
 * @returns The routes written, in index order.
 */
export async function writeMovedStubs(
  distDir: string,
  indexes: (Pick<PageIndex, "section" | "key" | "title" | "redirects"> & {
    pages: Pick<PageIndex["pages"][number], "slug" | "title">[];
  })[]
): Promise<string[]> {
  const written: string[] = [];
  const titleAt = (to: string): string | null => {
    const at = to.split("#")[0] ?? to;
    for (const index of indexes) {
      const home = `/${index.section}/${index.key}/`;
      if (!at.startsWith(home)) continue;
      const slug = at.slice(home.length).replace(/\/$/, "");
      return slug === "" ? index.title : (index.pages.find((candidate) => candidate.slug === slug)?.title ?? null);
    }
    return null;
  };
  const write = async (from: string, to: string, title: string): Promise<void> => {
    const file = path.join(distDir, from, "index.html");
    await mkdir(path.dirname(file), { recursive: true });
    await writeFile(file, movedStub(to, title));
    written.push(from);
  };
  for (const index of indexes) {
    if (index.pages.some((page) => page.slug === "Home")) {
      await write(`/${index.section}/${index.key}/Home/`, `/${index.section}/${index.key}/`, index.title);
    }
    for (const { from, to, page } of movedRoutes(index)) {
      const title = page === null ? titleAt(to) : (index.pages.find((candidate) => candidate.slug === page)?.title ?? null);
      await write(from, to, title ?? index.title);
    }
  }
  return written;
}

/**
 * Reads a key's hand-written redirects: the frontmatter `redirects` map of its
 * `_redirects.md`, an old slug to the whole route that answers now.
 *
 * @param file Absolute path of the file.
 * @returns The map; empty when the file is missing or names none.
 */
export async function readHandRedirects(file: string): Promise<Record<string, string>> {
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return {};
  }
  const block = /^---\r?\n([\s\S]*?)\r?\n---/.exec(raw)?.[1];
  const data: unknown = block === undefined ? null : parseYaml(block);
  const map = data !== null && typeof data === "object" ? (data as Record<string, unknown>)["redirects"] : null;
  if (map === null || typeof map !== "object") return {};
  return Object.fromEntries(Object.entries(map).filter((entry): entry is [string, string] => typeof entry[1] === "string"));
}

/**
 * The redirects of a key's later side to its current side: every page the
 * current index has that the later index has not, at the same slug, the old
 * slugs the current side's page table moved, and the hand-written ones, which
 * win over a generated one.
 *
 * @param later The later key's index; its `pages` hold what it answers for itself.
 * @param current The current key's index of the same mod.
 * @param hand The key's hand-written redirects, old slug to whole route.
 * @param moved The old slug of each family page to the whole route of the page of the
 *   table that holds it, optionally ending in `#state`; a slug the later side has a page for is left out.
 * @returns Old slug to whole route, in slug order.
 */
export function laterRedirects(
  later: { pages: { slug: string }[] },
  current: Pick<PageIndex, "section" | "key"> & { pages: { slug: string }[] },
  hand: Record<string, string>,
  moved: Record<string, string> = {}
): Record<string, string> {
  const own = new Set(later.pages.map((page) => page.slug));
  const found: Record<string, string> = Object.fromEntries(Object.entries(moved).filter(([slug]) => !own.has(slug)));
  for (const page of current.pages) {
    if (page.slug === "Home" || own.has(page.slug)) continue;
    found[page.slug] = `/${current.section}/${current.key}/${page.slug}/`;
  }
  return Object.fromEntries(Object.entries({ ...found, ...hand }).sort(([a], [b]) => a.localeCompare(b)));
}

/**
 * What is wrong with a hand-written redirect: its old slug is a page of the key,
 * or its target answers nowhere.
 *
 * @param from The old slug.
 * @param to The whole route it names, optionally ending in `#id`.
 * @param pages The slugs the key answers for itself.
 * @param ids The element ids of each route the run answers, by route; a route
 *   whose ids are unknown maps to null.
 * @returns The problem in words, or null when the redirect holds.
 */
export function handRedirectProblem(
  from: string,
  to: string,
  pages: ReadonlySet<string>,
  ids: ReadonlyMap<string, ReadonlySet<string> | null>
): string | null {
  if (pages.has(from)) return `${from} is a page of the key and cannot be redirected`;
  const [at = "", hash] = to.split("#");
  if (!WHOLE_ROUTE.test(at)) return `${from} -> ${to} is not a whole route`;
  const found = ids.get(at);
  if (found === undefined) return `${from} -> ${to} names no page`;
  if (hash !== undefined && found !== null && !found.has(hash)) return `${from} -> ${to} names no element ${hash}`;
  return null;
}
