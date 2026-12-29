// The planned mods: one page each, written whole in wiki/pages/planned, built
// into the section that row of the sources table names at `planned/<key>`.
// Only a page whose frontmatter says `public: true` is built, and only when it
// passes the gate every public text passes.
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import { gateText } from "./library.js";
import { route } from "./naming.js";
import type { PageIndex } from "./pages.js";

const FRONTMATTER = /^---\r?\n([\s\S]*?)\r?\n---\r?\n?/;
const TITLE = /^\s*#\s+(.+)\n?/;

export interface PlannedMod {
  // The file's name, the form another planned page links it by.
  file: string;
  // The mod's key, from `planned:`.
  key: string;
  title: string;
  // The markdown after the frontmatter and the `# Title` line.
  body: string;
  // What the mod adds, in a line or two, from `summary:`.
  summary: string;
}

/**
 * Reads the planned mod pages of a folder.
 *
 * @param dir Absolute path of the folder; one that does not exist holds none.
 * @param rel Its root-relative form, for the errors.
 * @param errors Receives one line for each public page without `planned:`, a whole-number `order:`, a
 *   `summary:` or a `# Title`, for a key two pages name, and for each line that holds a term of the public-page gate.
 * @returns The public pages by `order`; a page with an error of its own fields is left out.
 */
export async function readPlanned(dir: string, rel: string, errors: string[]): Promise<PlannedMod[]> {
  let files: string[];
  try {
    files = (await readdir(dir)).filter((name) => name.endsWith(".md") && !name.startsWith("_")).sort();
  } catch {
    return [];
  }
  const found: (PlannedMod & { order: number })[] = [];
  for (const file of files) {
    const raw = await readFile(path.join(dir, file), "utf8");
    const match = FRONTMATTER.exec(raw);
    if (match?.[1] === undefined) continue;
    const at = `${rel}/${file}`;
    let data: Record<string, unknown>;
    try {
      const parsed: unknown = parseYaml(match[1]);
      data = parsed !== null && typeof parsed === "object" ? (parsed as Record<string, unknown>) : {};
    } catch (error) {
      errors.push(`${at}: malformed frontmatter: ${error instanceof Error ? error.message : String(error)}`);
      continue;
    }
    if (data["public"] !== true) continue;
    const text = raw.slice(match[0].length);
    for (const { line, term } of gateText(raw, [])) errors.push(`${at}:${line}: holds ${term}`);
    const { planned: key, order, summary } = data;
    const heading = TITLE.exec(text);
    if (typeof key !== "string" || !/^[a-z0-9-]+$/.test(key)) {
      errors.push(`${at}: a planned page needs planned: <key>`);
    } else if (typeof order !== "number" || !Number.isInteger(order)) {
      errors.push(`${at}: a planned page needs a whole-number order`);
    } else if (typeof summary !== "string" || summary.trim() === "") {
      errors.push(`${at}: a planned page needs a summary`);
    } else if (heading?.[1] === undefined) {
      errors.push(`${at}: a planned page opens with its "# Title"`);
    } else if (found.some((other) => other.key === key)) {
      errors.push(`${at}: planned: ${key} is taken by another page`);
    } else {
      const body = text.slice(heading[0].length);
      found.push({ file, key, order, title: heading[1].trim(), body, summary: summary.trim() });
    }
  }
  return found.sort((a, b) => a.order - b.order);
}

export function plannedSlug(key: string): string {
  return `planned/${key}`;
}

// A key's built index with the root-relative folder its wiki is written in.
export interface LinkedWiki {
  markdownRel: string;
  index: PageIndex;
}

/**
 * Answers a planned page's relative link to a `.md` file: another planned page, or a page of a key's wiki,
 * followed through the redirects of the keys that share its mod.
 *
 * @param rel Root-relative folder of the planned pages.
 * @param pages The planned pages built.
 * @param wikis The keys' indexes in the order of the sources table.
 * @param routes Every route of the run with its element ids, null where unknown.
 * @returns A resolver from a link's url to its route, null when nothing answers the file or its heading.
 */
export function plannedLinkResolver(
  section: string,
  rel: string,
  pages: PlannedMod[],
  wikis: LinkedWiki[],
  routes: Map<string, Set<string> | null>
): (url: string) => string | null {
  const target = (file: string): string | null => {
    if (path.posix.dirname(file) === rel) {
      const page = pages.find((entry) => entry.file === path.posix.basename(file));
      return page === undefined ? null : `/${section}/${plannedSlug(page.key)}/`;
    }
    const home = wikis.find((wiki) => file.startsWith(`${wiki.markdownRel}/`));
    if (home === undefined) return null;
    const slug = file.slice(home.markdownRel.length + 1, -3);
    const sides = [home, ...wikis.filter((wiki) => wiki !== home && wiki.index.key === home.index.key)];
    if (slug === "Home") return `/${home.index.section}/${home.index.key}/`;
    for (const { index } of sides) {
      if (index.pages.some((page) => page.slug === slug)) return route(index.section, index.key, slug);
    }
    for (const { index } of sides) {
      const moved = index.redirects?.[slug];
      if (moved !== undefined) return moved.startsWith("/") ? moved : route(index.section, index.key, moved);
    }
    return null;
  };
  return (url) => {
    const [file = "", hash] = url.split("#");
    if (!file.endsWith(".md")) return null;
    const found = target(path.posix.normalize(path.posix.join(rel, file)));
    if (found === null) return null;
    const [at = "", own] = found.split("#");
    const ids = routes.get(at);
    const wanted = hash ?? own;
    if (ids === undefined || (wanted !== undefined && ids !== null && !ids.has(wanted))) return null;
    return wanted === undefined ? at : `${at}#${wanted}`;
  };
}
