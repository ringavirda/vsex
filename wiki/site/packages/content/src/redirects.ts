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
 * key folded into another; and one for every route of `former`.
 *
 * @param distDir The site's output directory.
 * @param indexes The keys' indexes.
 * @param former Old whole route to whole route, for the keys that moved.
 * @returns The routes written, in index order, those of `former` last.
 */
export async function writeMovedStubs(
  distDir: string,
  indexes: (Pick<PageIndex, "section" | "key" | "title" | "redirects"> & {
    pages: Pick<PageIndex["pages"][number], "slug" | "title">[];
  })[],
  former: Record<string, string> = {}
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
  for (const [from, to] of Object.entries(former)) await write(from, to, titleAt(to) ?? to);
  return written;
}

/**
 * Reads a key's hand-written redirects from the frontmatter of its
 * `_redirects.md`: an old slug to the whole route that answers now.
 *
 * @param file Absolute path of the file.
 * @param field The map to read: `redirects` for the key's own route, `former` for the route it had before.
 * @returns The map; empty when the file is missing or names none.
 */
export async function readHandRedirects(
  file: string,
  field: "redirects" | "former" = "redirects"
): Promise<Record<string, string>> {
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return {};
  }
  const block = /^---\r?\n([\s\S]*?)\r?\n---/.exec(raw)?.[1];
  const data: unknown = block === undefined ? null : parseYaml(block);
  const map = data !== null && typeof data === "object" ? (data as Record<string, unknown>)[field] : null;
  if (map === null || typeof map !== "object") return {};
  return Object.fromEntries(Object.entries(map).filter((entry): entry is [string, string] => typeof entry[1] === "string"));
}

/** The file beside a moved key's index that holds its {@link formerRedirects}. */
export const FORMER_FILE = "former.json";

/**
 * The redirects of the route a key's pages answered at before: every page of the key, at the same slug, and the
 * old slugs in `moved`, which win over a page. `Home` goes to the key's index.
 *
 * @param former The former route, ending in `/`.
 * @param index The key's index.
 * @param moved Old slug to whole route, optionally ending in `#id`.
 * @returns Old whole route to whole route, in route order; the former route itself goes where `Home` goes.
 */
export function formerRedirects(
  former: string,
  index: Pick<PageIndex, "section" | "key"> & { pages: { slug: string }[] },
  moved: Record<string, string>
): Record<string, string> {
  const home = `/${index.section}/${index.key}/`;
  const slugs = {
    Home: home,
    ...Object.fromEntries(index.pages.filter((page) => page.slug !== "Home").map((page) => [page.slug, `${home}${page.slug}/`])),
    ...moved
  };
  return Object.fromEntries(
    [["", slugs.Home] as const, ...Object.entries(slugs).sort(([a], [b]) => a.localeCompare(b))].map(([slug, to]) => [
      slug === "" ? former : `${former}${slug}/`,
      to
    ])
  );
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
