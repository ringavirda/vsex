// Reads the design pages of a source's docs folder: only a page whose
// frontmatter says `public: true` is built, and only when it passes the gate
// every public text passes.
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import { figureMarkup, tableCell } from "./figureMarkup.js";
import { gateText, noteLinkResolver, type Note } from "./library.js";
import { route } from "./naming.js";
import type { Section } from "./sources.js";
import { STRINGS } from "./strings.js";

export const COMPARE_MARKS = ["same", "changed", "left out"] as const;
export type CompareMark = (typeof COMPARE_MARKS)[number];

// One row of the game beside the book; `book` and `game` are markdown and may hold citations.
export interface CompareRow {
  mark: CompareMark;
  what: string;
  book: string;
  game: string;
}

// The main plate: `image` is an `images/` path of the key's wiki; `caption` is markdown.
export interface DesignPlate {
  image: string;
  alt: string;
  caption: string;
}

export const PERIOD_BASIS = /^## Period basis, and what is the game's own$/m;
const LEAD_LINES = 4;

export interface DesignPage {
  // Posix path below the design folder, without `.md`.
  path: string;
  title: string;
  // The markdown after the frontmatter and the leading `# Title` line.
  body: string;
  // The keys the page is built under.
  mods: string[];
  covers: string[];
  order: number | null;
  // The roadmap stage the Design sidebar files the page under; null for a page filed by its folder.
  stage?: string | null;
  // Up to four short lines shown beside the plate; markdown.
  lead?: string[];
  plate?: DesignPlate;
  // The game beside the book. A page holding it has no Period basis section.
  compare?: CompareRow[];
  // Lines of the file before `body`.
  offset: number;
}

const DEFERRED = "deferred";
const FRONTMATTER = /^---\r?\n([\s\S]*?)\r?\n---\r?\n?/;
const TITLE = /^\s*#\s+(.+)\n?/;

export async function markdownFiles(dir: string, below = ""): Promise<string[]> {
  const files: string[] = [];
  for (const entry of (await readdir(path.join(dir, below), { withFileTypes: true })).sort((a, b) =>
    a.name.localeCompare(b.name)
  )) {
    const at = below === "" ? entry.name : `${below}/${entry.name}`;
    if (entry.isDirectory()) files.push(...(await markdownFiles(dir, at)));
    else if (entry.name.endsWith(".md")) files.push(at);
  }
  return files;
}

function strings(value: unknown): string[] {
  return Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === "string") : [];
}

function trimmed(value: unknown): string | null {
  return typeof value === "string" && value.trim() !== "" ? value.trim() : null;
}

interface Top {
  lead?: string[];
  plate?: DesignPlate;
  compare?: CompareRow[];
}

// The `lead:`, `plate:` and `compare:` fields of a page's frontmatter. A field
// that is present and wrong is an error and left out; an absent one is left out.
function readTop(data: Record<string, unknown>, at: string, errors: string[]): Top {
  const top: Top = {};
  const lead = data["lead"];
  if (lead !== undefined) {
    const lines = Array.isArray(lead) ? lead.map(trimmed) : [];
    if (lines.length === 0 || lines.length > LEAD_LINES || lines.some((line) => line === null)) {
      errors.push(`${at}: lead is one to ${LEAD_LINES} lines of text`);
    } else top.lead = lines as string[];
  }
  const plate = data["plate"];
  if (plate !== undefined) {
    const fields = plate !== null && typeof plate === "object" ? (plate as Record<string, unknown>) : {};
    const image = trimmed(fields["image"]);
    if (image === null || !image.startsWith("images/")) {
      errors.push(`${at}: plate needs an image path under images/`);
    } else {
      top.plate = { image, alt: trimmed(fields["alt"]) ?? "", caption: trimmed(fields["caption"]) ?? "" };
    }
  }
  const compare = data["compare"];
  if (compare !== undefined) {
    const rows: CompareRow[] = [];
    for (const [index, entry] of (Array.isArray(compare) ? compare : []).entries()) {
      const fields = entry !== null && typeof entry === "object" ? (entry as Record<string, unknown>) : {};
      const mark = COMPARE_MARKS.find((candidate) => candidate === fields["mark"]);
      const [what, book, game] = [trimmed(fields["what"]), trimmed(fields["book"]), trimmed(fields["game"])];
      if (mark === undefined || what === null || book === null || game === null) {
        errors.push(`${at}: compare row ${index + 1} needs mark (${COMPARE_MARKS.join(", ")}), what, book and game`);
      } else rows.push({ mark, what, book, game });
    }
    if (rows.length === 0) errors.push(`${at}: compare holds no row`);
    else if (rows.length === (compare as unknown[]).length) top.compare = rows;
  }
  return top;
}

// The public design pages of `docsDir`, in path order. Every other page is
// left out without a word. Errors: a `public: true` page under `deferred/`, a
// public page with no `mods:` or one naming a key that has no design docs
// (`keys`), a frontmatter that does not parse, and each line of a public page
// that holds a term of the gate, a `lead`, `plate` or `compare` that does not
// read, and a page with `compare` that keeps a Period basis section. A folder that does not exist holds none.
export async function readDesign(docsDir: string, keys: Set<string>, errors: string[]): Promise<DesignPage[]> {
  let files: string[];
  try {
    files = await markdownFiles(docsDir);
  } catch {
    return [];
  }
  const pages: DesignPage[] = [];
  for (const file of files) {
    const raw = await readFile(path.join(docsDir, file), "utf8");
    const match = FRONTMATTER.exec(raw);
    if (match?.[1] === undefined) continue;
    const at = `design/${file}`;
    let data: Record<string, unknown>;
    try {
      const parsed: unknown = parseYaml(match[1]);
      data = parsed !== null && typeof parsed === "object" ? (parsed as Record<string, unknown>) : {};
    } catch (error) {
      errors.push(`${at}: malformed frontmatter: ${error instanceof Error ? error.message : String(error)}`);
      continue;
    }
    if (data["public"] !== true) continue;
    if (file.startsWith(`${DEFERRED}/`)) {
      errors.push(`${at}: a page under ${DEFERRED}/ is never public`);
      continue;
    }
    const mods = strings(data["mods"]);
    if (mods.length === 0) {
      errors.push(`${at}: a public page needs a mods list`);
      continue;
    }
    for (const mod of mods) if (!keys.has(mod)) errors.push(`${at}: mods names ${mod}, which has no design docs`);

    const text = raw.slice(match[0].length);
    const skipped = match[0].split("\n").length - 1;
    const terms = new Map<number, string[]>();
    for (const { line, term } of gateText(text, [])) terms.set(line, [...(terms.get(line) ?? []), term]);
    for (const [line, held] of terms) errors.push(`${at}:${skipped + line}: holds ${[...new Set(held)].join(", ")}`);

    const top = readTop(data, at, errors);
    const front = [...(top.lead ?? []), top.plate?.caption ?? "", ...(top.compare ?? []).flatMap((row) => [row.what, row.book, row.game])];
    for (const { term } of gateText(front.join("\n"), [])) errors.push(`${at}: lead, plate or compare holds ${term}`);
    if (top.compare !== undefined && PERIOD_BASIS.test(text)) {
      errors.push(`${at}: a page with compare has no Period basis section`);
    }

    const heading = TITLE.exec(text);
    const name = file.slice(0, -3);
    pages.push({
      path: name,
      title: heading?.[1]?.replace(/`/g, "").trim() ?? name.split("/").pop() ?? name,
      body: heading === null ? text : text.slice(heading[0].length),
      mods,
      covers: strings(data["covers"]),
      order: typeof data["order"] === "number" ? data["order"] : null,
      ...top,
      ...(typeof data["stage"] === "string" ? { stage: data["stage"] } : {}),
      offset: skipped + (heading?.[0].split("\n").length ?? 1) - 1
    });
  }
  return pages;
}

// The blocks a page's `lead`, `plate` and `compare` write above its text, as
// markdown with the HTML wrappers the style sheet reads; "" for a page with none.
export function designTop(page: DesignPage): string {
  const parts: string[] = [];
  const { plate, lead, compare } = page;
  if (plate !== undefined || lead !== undefined) {
    const both = plate !== undefined && lead !== undefined;
    parts.push(`<div class="design-top${both ? " both" : ""}">`);
    if (plate !== undefined) parts.push(figureMarkup("design-plate", plate.image, plate.alt, plate.caption));
    if (lead !== undefined) {
      parts.push('<div class="design-lead">', `## ${STRINGS.designPage.lead}`, lead.map((line) => `- ${line}`).join("\n"), "</div>");
    }
    parts.push("</div>");
  }
  if (compare !== undefined) {
    const marks: Record<CompareMark, string> = {
      same: STRINGS.designPage.same,
      changed: STRINGS.designPage.changed,
      "left out": STRINGS.designPage.leftOut
    };
    const { point, book, game } = STRINGS.designPage;
    const rows = compare.map(
      (row) =>
        `| ${tableCell(row.what)}<br><span class="mark ${row.mark.replace(" ", "-")}">${marks[row.mark]}</span> | ${tableCell(row.book)} | ${tableCell(row.game)} |`
    );
    parts.push(
      '<div class="design-compare">',
      `## ${STRINGS.designPage.compare}`,
      [`| ${point} | ${book} | ${game} |`, "| --- | --- | --- |", ...rows].join("\n"),
      "</div>"
    );
  }
  return parts.length === 0 ? "" : `${parts.join("\n\n")}\n\n`;
}

// The markdown of `designTop`'s fields that can hold a citation, for the check
// that every citation names a page of a book.
export function designCiteText(page: DesignPage): string {
  return [page.plate?.caption ?? "", ...(page.lead ?? []), ...(page.compare ?? []).flatMap((row) => [row.book, row.game])].join("\n\n");
}

export const designSlug = (page: DesignPage): string => `design/${page.path}`;

// Answers a design page's relative link: a `.md` file that is a public design
// page with its route, a Library note with its Library page, and anything
// else (a page that is not public, a folder, a file of another kind) with null,
// which renders as its text. A page built under several keys answers under the
// current one when it is built there. A page of another key is linked in that
// key's section, `sectionOf` naming it; without it every key is taken to be
// in `section`.
export function designLinkResolver(
  page: DesignPage,
  pages: DesignPage[],
  notes: Note[],
  section: Section,
  key: string,
  sectionOf: (key: string) => Section = () => section
): (url: string) => string | null {
  const byPath = new Map(pages.map((entry) => [entry.path, entry]));
  const noteRoute = noteLinkResolver(notes);
  return (url) => {
    const hashAt = url.indexOf("#");
    const file = hashAt === -1 ? url : url.slice(0, hashAt);
    const hash = hashAt === -1 ? "" : url.slice(hashAt);
    if (!file.endsWith(".md")) return null;
    const target = path.posix.normalize(path.posix.join(path.posix.dirname(page.path), file));
    const note = /^\.\.\/\.\.\/library\/notes\/(.+)$/.exec(target)?.[1];
    if (note !== undefined) return noteRoute(note + hash);
    const linked = byPath.get(target.slice(0, -3));
    if (linked === undefined) return null;
    const owner = linked.mods.includes(key) ? key : (linked.mods[0] ?? key);
    return route(owner === key ? section : sectionOf(owner), owner, designSlug(linked)) + hash;
  };
}
