// The check over the built pages: a player's page prints no selector, no raw code, no section of planned things and
// no stage without a name. A page that waits for its text stands in the allowlist, which holds no page that passes.
import type { PageIndex, PageKind } from "./pages.js";
import { STRINGS } from "./strings.js";

const CHECKED: ReadonlySet<PageKind> = new Set<PageKind>(["guide", "machine", "station", "part", "material", "mechanic"]);

export interface AllowedPage {
  // The page as `<key>/<slug>`.
  page: string;
  // The day the entry was written, `YYYY-MM-DD`.
  since: string;
  // What the page waits for.
  why: string;
}

const CODE = /\b(?:iiex|siex|exlib|smex|ppex|game):[a-z@(*][^\s,;]*/g;
const STAGE = new RegExp(`<b>\\d+\\. (${STRINGS.machinePage.stage.replace("{n}", "\\d+")})</b>`);

// The text a reader sees, a line for each run between tags, without drawn text (`pre`) and without the cells that
// show an item's code as the fact itself.
function textOf(html: string): string {
  return html
    .replace(/<pre\b[\s\S]*?<\/pre>/g, "")
    .replace(/<dd><code>[^<]*<\/code><\/dd>/g, "")
    .replace(/<table class="tackle">[\s\S]*?<\/table>/g, (table) => table.replace(/<td><code>[^<]*<\/code><\/td>/g, ""))
    .replace(/<[^>]+>/g, "\n")
    .replace(/&#x7c;|&#124;/gi, "|");
}

/**
 * What a built page prints that no player's page may.
 *
 * @param html The page's built markup.
 * @returns One line for each rule the page breaks, naming the first thing that breaks it: a `|` in the text, a
 *   `domain:code` in the text, a heading "Planned" and a stage card that has only its number. Empty for a clean page.
 */
export function pageFaults(html: string): string[] {
  const faults: string[] = [];
  const text = textOf(html);
  const piped = text.split("\n").find((line) => line.includes("|"));
  if (piped !== undefined) faults.push(`prints a selector: ${piped.trim().slice(0, 80)}`);
  const codes = text.match(CODE) ?? [];
  if (codes.length > 0) faults.push(`prints ${codes.length} raw codes, the first ${codes[0]}`);
  const headings = [...html.matchAll(/<h[1-6]\b[^>]*>([\s\S]*?)<\/h[1-6]>/g)].map((match) => (match[1] ?? "").replace(/<[^>]+>/g, "").trim());
  if (headings.includes("Planned")) faults.push('has a section "Planned"');
  const stage = STAGE.exec(html);
  if (stage !== null) faults.push(`names a stage only "${stage[1]}"`);
  return faults;
}

/**
 * Checks the guide, machine, station, part, material and mechanic pages of the built keys.
 *
 * @param indexes The keys to check, with their pages' markup.
 * @param allowed The pages let off.
 * @returns One line for each fault of a page not allowed, for each allowed page that has no fault or is not among the
 *   checked pages, and for each entry with no `YYYY-MM-DD` day.
 */
export function checkPages(indexes: readonly PageIndex[], allowed: readonly AllowedPage[]): string[] {
  const errors: string[] = [];
  const faultsOf = new Map<string, string[]>();
  for (const index of indexes) {
    for (const page of index.pages) if (CHECKED.has(page.kind)) faultsOf.set(`${index.key}/${page.slug}`, pageFaults(page.html));
  }
  const excused = new Set(allowed.map((entry) => entry.page));
  for (const [page, faults] of faultsOf) if (!excused.has(page)) errors.push(...faults.map((fault) => `page ${page} ${fault}`));
  for (const entry of allowed) {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(entry.since)) errors.push(`pageAllowlist.json: ${entry.page} has no day`);
    const faults = faultsOf.get(entry.page);
    if (faults === undefined) errors.push(`pageAllowlist.json: ${entry.page} is no checked page`);
    else if (faults.length === 0) errors.push(`pageAllowlist.json: ${entry.page} is clean, take its entry out`);
  }
  return errors;
}
