// The Library: one page per book of `books/README.md`, one per note of
// `notes/`, and a page of the sources that are not books. The set is shared
// by the whole site; each tabbed key shows it as a tab.
import { existsSync, readFileSync } from "node:fs";
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkGfm from "remark-gfm";
import { toString as mdastToString } from "mdast-util-to-string";
import type { Table } from "mdast";
import { parse as parseYaml } from "yaml";
import type { PlannedPage } from "./generate.js";
import { citationTable, type CitationFile, type CitationTable, type CitedBy } from "./citations.js";
import { figureMarkup, tableCell } from "./figureMarkup.js";
import { route } from "./naming.js";
import type { NavNode } from "./sidebar.js";
import type { ResolvedLibrarySource } from "./sources.js";
import { STRINGS } from "./strings.js";

// A picture from the book: `image` is a path under `images/` of the books' `pages/` folder; `caption` is markdown.
export interface BookFigure {
  image: string;
  alt: string;
  caption: string;
}

// One row of what a book explains in the game. `page` is free text ("p. 80", "pp. 232, 262"); `says` and `does` are
// markdown. `link` is a site route of a page that shows it, with `name` its text.
export interface BookUse {
  page: string;
  says: string;
  does: string;
  link?: string;
  name?: string;
}

export interface Book {
  id: string;
  author: string;
  title: string;
  // Free text: "1899", "c. 1900", "undated, listed 1890-1923".
  year: string;
  covers: string;
  sizeMB: number;
  // The group the Library lists the book under; from `pages/<id>.md`.
  subject?: string;
  figures?: BookFigure[];
  rows?: BookUse[];
}

export interface Note {
  // The file name less its date prefix and extension.
  slug: string;
  file: string;
  title: string;
  body: string;
  books: string[];
}

export interface Library {
  // The folder holding `<id>.md` of a book's own fields and the `images/` they name.
  pagesDir: string;
  books: Book[];
  notes: Note[];
  // Bibliographic lines of the cited sources that have no PDF, by short name.
  sources: { name: string; line: string }[];
  citations: CitationTable;
}

const PAGES = "pages";
const COLUMNS = ["id", "Author", "Title", "Year", "Covers"];

export const SOURCES_SLUG = "sources";

export const pdfRoute = (id: string): string => `/books/${id}.pdf`;
export const bookRoute = (id: string): string => `/library/${id}/`;
export const noteRoute = (slug: string): string => `/library/notes/${slug}/`;
export const SOURCES_ROUTE = `/library/${SOURCES_SLUG}/`;

const archiveRoute = (id: string): string => `https://archive.org/details/${id}`;

// Terms no public page may hold, matched on the raw line.
export const RAW_TERMS: RegExp[] = [
  /work\/modding-vsex/,
  /docs\/superpowers/,
  /\(Recommended\)/,
  /code session/i,
  /shape session/i
];

// The owner's name in a name form, in any case, matched with double-quoted text removed.
export const NAME_FORM = /fallen.s |fallen[,:;)]|fallen [(\d]|(by|to|from|with|asked|ruled) fallen/i;

// Terms only a note may not hold: a path or a name from the code, or a dated
// file name outside a link target.
export const NOTE_TERMS: RegExp[] = [
  /exmods\//,
  /exlib\//,
  /mods\/(iiex|siex)/,
  /\.cs\b/,
  /BlockEntity/,
  /docread/,
  /(?<!\]\([^)\s]*)\d{4}-\d{2}-\d{2}-[a-z0-9-]+\.md/
];

const AGENT = /(?:^|[^\w-])(?:(\w+)\s+)?(agents?|builders?)\b/gi;
const AGENT_EXEMPT = /^(?:reducing|oxidising|oxidizing|fluxing)$/i;
const BUILDER_EXEMPT = /^(?:engine|boiler|machine|mill|ship)$/i;

// A block's lines with their double-quoted text and code spans taken out: what
// the writer says in their own voice. A quote left open at the end of a line
// runs on into the next one unless the line is a table row or ends a sentence;
// a blank line ends it. A mark right after a digit is an inch sign, not a quote.
function proseLines(lines: string[]): string[] {
  let quoted = false;
  return lines.map((line) => {
    if (line.trim() === "") quoted = false;
    const text = line.replace(/`[^`]*`/g, "");
    let prose = "";
    let before = "";
    for (const char of text) {
      if (char === '"' && (quoted || !/\d/.test(before))) quoted = !quoted;
      else if (!quoted) prose += char;
      before = char;
    }
    if (quoted && (/^\s*\|/.test(line) || /[.!?]\s*$/.test(text))) quoted = false;
    return prose;
  });
}

// The further raw terms of the file WIKI_PRIVATE_TERMS names, one regular
// expression a line, blank lines skipped. Unset, there are none.
function privateTerms(): RegExp[] {
  const file = process.env["WIKI_PRIVATE_TERMS"];
  if (file === undefined) return [];
  const lines = readFileSync(file, "utf8").split(/\r?\n/);
  return lines.filter((line) => line.trim() !== "").map((line) => new RegExp(line));
}

// The terms of the gate that `text` holds, each with its 1-based line: `terms`,
// the raw ones and those of WIKI_PRIVATE_TERMS on the raw line, the name form
// and agent or builder in the prose. Throws when that file does not read.
export function gateText(text: string, terms: RegExp[]): { line: number; term: string }[] {
  const lines = text.split("\n");
  const prose = proseLines(lines);
  const found: { line: number; term: string }[] = [];
  const raws = [...RAW_TERMS, ...privateTerms(), ...terms];
  lines.forEach((raw, at) => {
    const line = at + 1;
    for (const term of raws) if (term.test(raw)) found.push({ line, term: term.source });
    if (NAME_FORM.test(prose[at] ?? "")) found.push({ line, term: NAME_FORM.source });
    for (const match of (prose[at] ?? "").matchAll(AGENT)) {
      const exempt = /^agent/i.test(match[2] ?? "") ? AGENT_EXEMPT : BUILDER_EXEMPT;
      if (match[1] === undefined || !exempt.test(match[1])) found.push({ line, term: "agent or builder" });
    }
  });
  return found;
}

function splitFrontmatter(raw: string): { front: string | null; body: string } {
  const match = /^---\n([\s\S]*?)\n---\n?/.exec(raw);
  if (match === null) return { front: null, body: raw };
  return { front: match[1] ?? "", body: raw.slice(match[0].length) };
}

function readTable(readme: string, rel: string, errors: string[]): Omit<Book, "sizeMB">[] {
  const tree = unified().use(remarkParse).use(remarkGfm).parse(readme);
  const table = tree.children.find((node): node is Table => node.type === "table");
  const cells = (table?.children ?? []).map((row) => row.children.map((cell) => mdastToString(cell).trim()));
  const header = cells[0] ?? [];
  if (header.length !== COLUMNS.length || header.some((name, at) => name !== COLUMNS[at])) {
    errors.push(`${rel}/README.md: columns are "${header.join(" | ")}", not "${COLUMNS.join(" | ")}"`);
    return [];
  }
  const books: Omit<Book, "sizeMB">[] = [];
  for (const [at, row] of cells.slice(1).entries()) {
    const [id = "", author = "", title = "", year = "", covers = ""] = row;
    if (id === "" || row.length !== COLUMNS.length) {
      errors.push(`${rel}/README.md: row ${at + 1} has no id or a missing column`);
      continue;
    }
    books.push({ id, author, title, year, covers });
  }
  return books;
}

interface Citations extends CitationFile {
  books?: Record<string, NonNullable<CitationFile["books"]>[string] & { sizeMB?: number }>;
}

async function readNotes(dir: string, rel: string, ids: Set<string>, errors: string[]): Promise<Note[]> {
  const files = (await readdir(dir)).filter((file) => file.endsWith(".md")).sort();
  const notes: Note[] = [];
  const taken = new Set<string>();
  for (const file of files) {
    const at = `${rel}/${file}`;
    const slug = file.slice(0, -3).replace(/^\d{4}-\d{2}-\d{2}-/, "");
    if (taken.has(slug)) errors.push(`${at}: slug ${slug} is taken by another note`);
    taken.add(slug);
    const raw = await readFile(path.join(dir, file), "utf8");
    const { front, body: text } = splitFrontmatter(raw);
    const skipped = raw.slice(0, raw.length - text.length).split("\n").length - 1;
    const parsed = (front === null ? null : parseYaml(front)) as { books?: unknown } | null;
    const books = parsed?.books;
    if (!Array.isArray(books)) {
      errors.push(`${at}: frontmatter has no books list`);
      continue;
    }
    for (const id of books as string[]) {
      if (!ids.has(id)) errors.push(`${at}: books names ${id}, which is not a row of the books table`);
    }
    for (const { line, term } of gateText(text, NOTE_TERMS)) errors.push(`${at}:${skipped + line}: holds ${term}`);
    const trimmed = text.replace(/^\n+/, "");
    const heading = /^#\s+(.+)\n?/.exec(trimmed);
    notes.push({
      slug,
      file,
      title: heading?.[1]?.replace(/`/g, "").trim() ?? slug,
      body: (heading === null ? trimmed : trimmed.slice(heading[0].length)).replace(/^\n+/, ""),
      books: books as string[]
    });
  }
  return notes;
}

function field(value: unknown): string | null {
  return typeof value === "string" && value.trim() !== "" ? value.trim() : null;
}

type PageFields = Pick<Book, "subject" | "figures" | "rows">;

function readFigures(value: unknown, dir: string, at: string, errors: string[]): BookFigure[] | undefined {
  const entries = Array.isArray(value) ? value : [value];
  const figures: BookFigure[] = [];
  for (const [index, entry] of entries.entries()) {
    const fields = entry !== null && typeof entry === "object" ? (entry as Record<string, unknown>) : {};
    const image = field(fields["image"]);
    if (image === null || !image.startsWith("images/")) {
      errors.push(`${at}: figure ${index + 1} needs an image path under images/`);
    } else if (!existsSync(path.join(dir, image))) {
      errors.push(`${at}: figure ${index + 1} names ${image}, which is not a file of ${PAGES}/`);
    } else figures.push({ image, alt: field(fields["alt"]) ?? "", caption: field(fields["caption"]) ?? "" });
  }
  return figures.length === entries.length ? figures : undefined;
}

function readRows(value: unknown, at: string, errors: string[]): BookUse[] | undefined {
  const entries = Array.isArray(value) ? value : [];
  const rows: BookUse[] = [];
  for (const [index, entry] of entries.entries()) {
    const fields = entry !== null && typeof entry === "object" ? (entry as Record<string, unknown>) : {};
    const [page, says, does] = [field(fields["page"]), field(fields["says"]), field(fields["does"])];
    const [link, name] = [field(fields["link"]), field(fields["name"])];
    if (page === null || says === null || does === null) {
      errors.push(`${at}: row ${index + 1} needs page, says and does`);
    } else if ((link === null) !== (name === null) || (link !== null && !link.startsWith("/"))) {
      errors.push(`${at}: row ${index + 1} needs link (a route starting with /) and name together`);
    } else rows.push({ page, says, does, ...(link !== null && name !== null ? { link, name } : {}) });
  }
  return rows.length === entries.length ? rows : undefined;
}

// The own fields of each book from `<booksDir>/pages/<id>.md`'s frontmatter:
// `subject`, `figure` (one entry or a list) and `rows`. A folder that does not
// exist holds none. A file of no book, a frontmatter that does not read, a
// field that is wrong and a term of the gate are errors.
async function readBookPages(
  dir: string,
  rel: string,
  ids: Set<string>,
  errors: string[]
): Promise<Map<string, PageFields>> {
  const found = new Map<string, PageFields>();
  if (!existsSync(dir)) return found;
  for (const file of (await readdir(dir)).filter((name) => name.endsWith(".md")).sort()) {
    const at = `${rel}/${PAGES}/${file}`;
    const id = file.slice(0, -3);
    if (!ids.has(id)) {
      errors.push(`${at}: ${id} is not a row of the books table`);
      continue;
    }
    const raw = await readFile(path.join(dir, file), "utf8");
    for (const { line, term } of gateText(raw, [])) errors.push(`${at}:${line}: holds ${term}`);
    const { front } = splitFrontmatter(raw);
    let data: Record<string, unknown> = {};
    try {
      const parsed: unknown = front === null ? null : parseYaml(front);
      if (parsed !== null && typeof parsed === "object") data = parsed as Record<string, unknown>;
    } catch (error) {
      errors.push(`${at}: malformed frontmatter: ${error instanceof Error ? error.message : String(error)}`);
      continue;
    }
    const fields: PageFields = {};
    const subject = field(data["subject"]);
    if (data["subject"] !== undefined && subject === null) errors.push(`${at}: subject is a line of text`);
    if (subject !== null) fields.subject = subject;
    if (data["figure"] !== undefined) {
      const figures = readFigures(data["figure"], dir, at, errors);
      if (figures !== undefined) fields.figures = figures;
    }
    if (data["rows"] !== undefined) {
      const list = data["rows"];
      if (!Array.isArray(list) || list.length === 0) errors.push(`${at}: rows is a list of rows`);
      else {
        const rows = readRows(list, at, errors);
        if (rows !== undefined) fields.rows = rows;
      }
    }
    found.set(id, fields);
  }
  return found;
}

// Reports each row link of the books that no route answers, or whose `#hash`
// no id of the page holds. `routes` maps a site route to the ids on its page,
// null when the page's ids are not known.
export function checkRowLinks(
  library: Library,
  routes: Map<string, Set<string> | null>,
  rel: string,
  errors: string[]
): void {
  for (const book of library.books) {
    for (const [index, row] of (book.rows ?? []).entries()) {
      if (row.link === undefined) continue;
      const hashAt = row.link.indexOf("#");
      const target = hashAt === -1 ? row.link : row.link.slice(0, hashAt);
      const fragment = hashAt === -1 ? "" : row.link.slice(hashAt + 1);
      const ids = routes.get(target);
      if (ids === undefined || (fragment !== "" && ids !== null && !ids.has(fragment))) {
        errors.push(`${rel}/${PAGES}/${book.id}.md: row ${index + 1} links to ${row.link}, which no page answers`);
      }
    }
  }
}

// The books table, the notes and the non-book sources. A README whose columns
// differ, a row with no `SHA256SUMS` line or no entry in `citations.yaml`, a
// note naming a book the table lacks, and a note holding a term of the gate
// are errors; the Library read up to that point is returned all the same.
export async function readLibrary(
  source: ResolvedLibrarySource,
  errors: string[]
): Promise<Library> {
  const read = (name: string): Promise<string> => readFile(path.join(source.booksDir, name), "utf8");
  const rows = readTable(await read("README.md"), source.booksRel, errors);
  const sums = new Set(
    (await read("SHA256SUMS")).split("\n").map((line) => line.trim().split(/\s+/)[1] ?? "")
  );
  const citations = (parseYaml(await read("citations.yaml")) ?? {}) as Citations;
  const own = await readBookPages(path.join(source.booksDir, PAGES), source.booksRel, new Set(rows.map((row) => row.id)), errors);
  const books: Book[] = [];
  for (const row of rows) {
    if (!sums.has(`${row.id}.pdf`)) errors.push(`${source.booksRel}/README.md: ${row.id} has no line in SHA256SUMS`);
    const sizeMB = citations.books?.[row.id]?.sizeMB;
    if (sizeMB === undefined) errors.push(`${source.booksRel}/citations.yaml: ${row.id} has no sizeMB`);
    books.push({ ...row, sizeMB: sizeMB ?? 0, ...own.get(row.id) });
  }
  const notes = await readNotes(source.researchDir, source.researchRel, new Set(rows.map((row) => row.id)), errors);
  const sources = Object.entries(citations.sources ?? {}).map(([name, line]) => ({ name, line }));
  return { pagesDir: path.join(source.booksDir, PAGES), books, notes, sources, citations: citationTable(citations) };
}

const bookLink = (book: Book): string => `[${book.title}](${bookRoute(book.id)})`;

const pagesCited = (folios: number[]): string => `${folios.length === 1 ? "p." : "pp."} ${folios.join(", ")}`;

function figuresBlock(book: Book): string[] {
  if (book.figures === undefined) return [];
  return [
    '<div class="library-figures">',
    `## ${STRINGS.libraryPage.figures}`,
    ...book.figures.map((figure) => figureMarkup("library-figure", figure.image, figure.alt, figure.caption)),
    "</div>"
  ];
}

function rowsBlock(book: Book): string[] {
  if (book.rows === undefined) return [];
  const { page, says, does } = STRINGS.libraryPage;
  const rows = book.rows.map(
    (row) =>
      `| ${tableCell(row.page)} | ${tableCell(row.says)} | ${tableCell(row.does)}${
        row.link !== undefined && row.name !== undefined ? ` [${tableCell(row.name)}](${row.link})` : ""
      } |`
  );
  return [
    '<div class="library-rows">',
    `## ${STRINGS.libraryPage.uses}`,
    [`| ${page} | ${says} | ${does} |`, "| --- | --- | --- |", ...rows].join("\n"),
    "</div>"
  ];
}

function bookPage(book: Book, library: Library, cited: CitedBy): PlannedPage {
  const notes = library.notes.filter((note) => note.books.includes(book.id));
  const lines = [
    `${book.author}, ${book.year}.`,
    `**Covers** ${book.covers}`,
    `[The PDF](${pdfRoute(book.id)}) (${book.sizeMB.toFixed(1)} MB), kept on this site. ` +
      `Source and credit: the scan on [archive.org](${archiveRoute(book.id)}).`
  ];
  lines.push(...figuresBlock(book), ...rowsBlock(book));
  if (notes.length > 0) {
    lines.push("## Notes", notes.map((note) => `- [${note.title}](${noteRoute(note.slug)})`).join("\n"));
  }
  const citing = cited.get(book.id) ?? [];
  if (citing.length > 0) {
    lines.push(
      `## ${STRINGS.groups.citedBy}`,
      citing
        .map((entry) => `- [${entry.title}](${route(entry.section, entry.key, entry.slug)}), ${entry.key}, ${pagesCited(entry.folios)}`)
        .join("\n")
    );
  }
  return {
    slug: book.id,
    title: book.title,
    kind: "book",
    order: null,
    body: lines.join("\n\n") + "\n",
    ...(book.figures !== undefined ? { imagesFrom: library.pagesDir } : {})
  };
}

function notePage(note: Note, library: Library): PlannedPage {
  const titles = note.books.map((id) => library.books.find((book) => book.id === id)).filter((book) => book !== undefined);
  const head = titles.length === 0 ? "" : `**Books** ${titles.map(bookLink).join(", ")}\n\n`;
  return { slug: `notes/${note.slug}`, title: note.title, kind: "note", order: null, body: head + note.body };
}

function sourcesPage(library: Library): PlannedPage {
  const intro =
    "Sources the pages cite that are not among the books, so no PDF is kept for them.\n\n";
  const entries = library.sources.map((entry) => `## ${entry.name}\n\n${entry.line}\n`).join("\n");
  return { slug: SOURCES_SLUG, title: STRINGS.groups.otherSources, kind: "library", order: null, body: intro + entries };
}

// The pages of the Library section: the books in the table's order, the notes
// by file name, then the other sources. A book page lists the public pages in
// `cited` that cite it.
export function planLibrary(library: Library, cited: CitedBy = new Map()): PlannedPage[] {
  return [
    ...library.books.map((book) => bookPage(book, library, cited)),
    ...library.notes.map((note) => notePage(note, library)),
    sourcesPage(library)
  ];
}

const group = (title: string, children: NavNode[]): NavNode => ({ title, children });

// The Library section's own sidebar, by slug. The books stand under their
// subjects in the order the subjects first appear; a book with none is under
// "Books".
export function libraryNav(library: Library): NavNode[] {
  const leaf = (title: string, slug: string): NavNode => ({ title, slug, children: [] });
  const subjects = new Map<string, Book[]>();
  for (const book of library.books) {
    const name = book.subject ?? STRINGS.groups.books;
    subjects.set(name, [...(subjects.get(name) ?? []), book]);
  }
  return [
    ...[...subjects].map(([name, books]) => group(name, books.map((book) => leaf(book.title, book.id)))),
    group(STRINGS.groups.notes, library.notes.map((note) => leaf(note.title, `notes/${note.slug}`))),
    group(STRINGS.groups.otherSources, [leaf(STRINGS.groups.otherSources, SOURCES_SLUG)])
  ];
}

// Resolves a link relative to the notes folder: another note to its page
// (with any `#hash`), anything else to null, so it renders as its text.
export function noteLinkResolver(notes: Note[]): (url: string) => string | null {
  const byFile = new Map(notes.map((note) => [`research/${note.file}`, note.slug]));
  return (url) => {
    const hashAt = url.indexOf("#");
    const file = hashAt === -1 ? url : url.slice(0, hashAt);
    const hash = hashAt === -1 ? "" : url.slice(hashAt);
    const slug = byFile.get(path.posix.join("research", file));
    return slug === undefined ? null : noteRoute(slug) + hash;
  };
}
