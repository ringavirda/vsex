// Page citations in a public page's prose: a book's name and a page token
// (`Kirk p. 57`, `Overman pp. 414-415`) become a link to that page of the
// book's PDF, a source with no PDF a link to its row of the sources page.
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkGfm from "remark-gfm";
import { visit } from "unist-util-visit";
import type { Link, Parent, PhrasingContent, Root, Text } from "mdast";
import { pdfRoute, SOURCES_ROUTE } from "./library.js";
import type { Section } from "./sources.js";

// A PDF page is `folio + add` of the last piece whose `from` is not past the
// folio.
export interface OffsetPiece {
  from: number;
  add: number;
}

export interface BookRow {
  id: string;
  // PDF page count.
  pages: number;
  // The last folio of the numbering the offsets describe; Infinity when the book has one run to its end.
  lastFolio: number;
  offsets: OffsetPiece[];
}

export interface CitationTable {
  // Every name a book is cited by, to its row.
  books: Map<string, BookRow>;
  // A name that fits several books, with the names that tell them apart.
  ambiguous: Map<string, string[]>;
  // Sources that have no PDF.
  sources: Set<string>;
  // Capitalised words that stand before a token and are not a source's name.
  notNames: Set<string>;
}

export interface CitationFile {
  // `pdf` is the id of the PDF when the entry is a second numbering run of the book at that id.
  books?: Record<
    string,
    { names?: string[]; pages?: number; offset?: number; offsets?: OffsetPiece[]; lastFolio?: number; pdf?: string }
  >;
  ambiguous?: Record<string, string[]>;
  sources?: Record<string, string>;
  notNames?: string[];
}

// The table of a parsed `citations.yaml`. A book with a single `offset` has one
// piece from folio 1.
export function citationTable(file: CitationFile): CitationTable {
  const books = new Map<string, BookRow>();
  for (const [id, entry] of Object.entries(file.books ?? {})) {
    const offsets = entry.offsets ?? [{ from: 1, add: entry.offset ?? 0 }];
    const row: BookRow = {
      id: entry.pdf ?? id,
      pages: entry.pages ?? Infinity,
      lastFolio: entry.lastFolio ?? Infinity,
      offsets: [...offsets].sort((a, b) => a.from - b.from)
    };
    for (const name of entry.names ?? []) books.set(name, row);
  }
  return {
    books,
    ambiguous: new Map(Object.entries(file.ambiguous ?? {})),
    sources: new Set(Object.keys(file.sources ?? {})),
    notNames: new Set(file.notNames ?? [])
  };
}

// The PDF page that prints `folio`. A folio before the first piece takes the
// first piece's offset.
export function pdfPage(row: BookRow, folio: number): number {
  let add = row.offsets[0]?.add ?? 0;
  for (const piece of row.offsets) if (piece.from <= folio) add = piece.add;
  return folio + add;
}

export interface Cite {
  // A book id, or a source name.
  target: { book: string } | { source: string };
  // The folio each entry of the token starts at, in order.
  folios: number[];
  line: number;
}

export interface CiteError {
  kind: "unknown" | "ambiguous" | "noname" | "past";
  line: number;
  message: string;
}

export interface CiteResult {
  cites: Cite[];
  errors: CiteError[];
}

const RANGE = "\\d+(?:\\s*[-\u2013]\\s*\\d+)?";
// A list entry after the first is refused when a unit, a `/`, an `x` or a range's
// start follows it: `p. 57, 3 tons`, `p. 592, 1/24`, `p. 5, 2 x 3`.
const NOT_FOLIO = "(?!\\d)(?!\\s*(?:\\/|x\\s*\\d|[-\u2013]\\s*\\d)|\\s+(?!(?:and|or|ff?)\\b)[a-z])";
const TOKEN = new RegExp(`\\bpp?\\.\\s*(${RANGE}(?:\\s*,\\s*${RANGE}${NOT_FOLIO})*)`, "g");
const ENTRY = /\d+(?:\s*[-\u2013]\s*\d+)?/g;
const MONTH = "(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\\.?";
const SKIPPABLE = new RegExp(
  `(?:\\b\\d{4}|\\b\\d{1,2}|\\b${MONTH}|['\u2019]s|` +
    `\\b(?:Vol|Part|Pt|Art|Fig|Plate|Pl|Pls|Ch|Table|Entry|vol|pt|ch)\\.?\\s*(?:\\d+|[IVXLC]+)(?:\\s*[-\u2013]\\s*(?:\\d+|[IVXLC]+))?|` +
    `\\bentry\\s+\\p{Lu}[\\p{L}-]*)$`,
  "u"
);
// Longest italic run, in characters, that reads as a title and not as a
// sentence set in italics.
const ITALIC_TITLE_MAX = 60;
const TRAILING_JOINERS = /[\s,()]+$/;
const CAPITAL_RUN = /((?:\p{Lu}[\p{L}'.-]*\s+)*\p{Lu}[\p{L}'.-]*)\s*$/u;

interface Segment {
  from: number;
  to: number;
  node: Text;
}

interface Replacement {
  from: number;
  to: number;
  href: string;
}

interface Flat {
  text: string;
  italic: boolean[];
  segments: Segment[];
}

// A block's phrasing content as one string: text as written, emphasis and
// other inline wrappers by their text, anything else (code, images) as a
// character that is part of no name. Text inside a link is read but gets no
// segment, so it is never linked again.
function flatten(block: Parent): Flat {
  let text = "";
  const italic: boolean[] = [];
  const segments: Segment[] = [];
  const add = (value: string, isItalic: boolean): void => {
    for (let i = 0; i < value.length; i++) italic.push(isItalic);
    text += value;
  };
  const walk = (parent: Parent, isItalic: boolean, linkable: boolean): void => {
    for (const child of parent.children as PhrasingContent[]) {
      if (child.type === "text") {
        if (linkable) segments.push({ from: text.length, to: text.length + child.value.length, node: child });
        add(child.value, isItalic);
      } else if (child.type === "emphasis") walk(child, true, linkable);
      else if (child.type === "strong" || child.type === "delete") walk(child, isItalic, linkable);
      else if (child.type === "link") walk(child, false, false);
      else if (child.type === "break") add("\n", false);
      else add("\u0001", false);
    }
  };
  walk(block, false, true);
  return { text, italic, segments };
}

function sourceRoute(name: string): string {
  const slug = name
    .toLowerCase()
    .replace(/[^\p{L}\p{N}\s_-]/gu, "")
    .replace(/\s/g, "-");
  return `${SOURCES_ROUTE}#${slug}`;
}

// The text before a token with its trailing joiners and then any trailing
// year, day or month, or volume, part, article, figure or plate number taken
// off, one at a time: the ends the name may stand at.
function ends(left: string): string[] {
  const heads: string[] = [];
  let end = left.length;
  for (;;) {
    const head = left.slice(0, end).replace(TRAILING_JOINERS, "");
    heads.push(head);
    const skip = SKIPPABLE.exec(head);
    if (skip === null || head === "") return heads;
    end = head.length - skip[0].length;
  }
}

const endings = new Map<string, RegExp>();

// A name matches with any run of white space, a line break included, between
// its words.
function ending(name: string): RegExp {
  let pattern = endings.get(name);
  if (pattern === undefined) {
    pattern = new RegExp(`${name.split(/\s+/).map((word) => word.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")).join("\\s+")}$`);
    endings.set(name, pattern);
  }
  return pattern;
}

// The longest name of the table that the text before a token ends with.
function nameBefore(heads: string[], table: CitationTable): string | null {
  const known = [...table.books.keys(), ...table.ambiguous.keys(), ...table.sources];
  let best: string | null = null;
  for (const head of heads) {
    for (const name of known) {
      if (best !== null && name.length <= best.length) continue;
      const found = ending(name).exec(head);
      if (found !== null && !/\w/.test(head.charAt(found.index - 1))) best = name;
    }
  }
  return best;
}

// The text directly left of a token that reads as a name (capitalised words,
// or an italic title) and is none of the table's, nor in its `notNames`; null
// when it does not. `base` is the index of `left` in the block's string.
function unknownBefore(heads: string[], italic: boolean[], base: number, table: CitationTable): string | null {
  const head = heads[heads.length - 1] ?? "";
  if (head === "") return null;
  const run = CAPITAL_RUN.exec(head)?.[1];
  if (run !== undefined) return table.notNames.has(run) ? null : run;
  const stop = base + head.length;
  if (italic[stop - 1] !== true) return null;
  let start = stop;
  while (start > 0 && italic[start - 1] === true) start--;
  const title = head.slice(Math.max(start - base, 0));
  return stop - start <= ITALIC_TITLE_MAX && /^\p{Lu}/u.test(title) && !table.notNames.has(title) ? title : null;
}

type Resolved = { book: BookRow } | { source: string };

function lineOf(segment: Segment, at: number, offset: number): number {
  const start = segment.node.position?.start.line ?? 1;
  const before = segment.node.value.slice(0, at - segment.from);
  return start + (before.match(/\n/g)?.length ?? 0) + offset;
}

function analyseBlock(
  block: Parent,
  table: CitationTable,
  offset: number,
  result: CiteResult,
  replace: Map<Text, Replacement[]>
): void {
  const flat = flatten(block);
  let bound = 0;
  let last: Resolved | null = null;
  for (const match of flat.text.matchAll(TOKEN)) {
    const at = match.index;
    const group = match[1] ?? "";
    const groupAt = at + match[0].length - group.length;
    const segment = flat.segments.find((entry) => entry.from <= at && groupAt + group.length <= entry.to);
    const line = segment === undefined ? (block.position?.start.line ?? 1) + offset : lineOf(segment, at, offset);
    const base = bound;
    const left = flat.text.slice(base, at);
    const heads = ends(left);
    bound = at + match[0].length;
    const token = match[0].trim();

    const name = nameBefore(heads, table);
    const unknown = name === null ? unknownBefore(heads, flat.italic, base, table) : null;
    if (unknown !== null) {
      result.errors.push({ kind: "unknown", line, message: `unknown name "${unknown}" before ${token}` });
      continue;
    }
    if (name !== null && table.ambiguous.has(name)) {
      const options = table.ambiguous.get(name) ?? [];
      result.errors.push({ kind: "ambiguous", line, message: `"${name}" is ambiguous before ${token}; write one of ${options.join(", ")}` });
      continue;
    }
    let resolved: Resolved | null = last;
    if (name !== null) {
      const row = table.books.get(name);
      resolved = row === undefined ? { source: name } : { book: row };
    }
    if (resolved === null) {
      result.errors.push({ kind: "noname", line, message: `${token} has no name in its block` });
      continue;
    }
    last = resolved;

    const folios: number[] = [];
    let broken = false;
    for (const entry of group.matchAll(ENTRY)) {
      const folio = Number.parseInt(entry[0], 10);
      folios.push(folio);
      let href = sourceRoute("source" in resolved ? resolved.source : "");
      if ("book" in resolved) {
        const page = pdfPage(resolved.book, folio);
        if (folio > resolved.book.lastFolio) {
          result.errors.push({
            kind: "past",
            line,
            message: `p. ${folio} is past the last folio ${resolved.book.lastFolio} of its numbering of ${resolved.book.id}`
          });
          broken = true;
          continue;
        }
        if (page < 1 || page > resolved.book.pages) {
          result.errors.push({
            kind: "past",
            line,
            message: `p. ${folio} is PDF page ${page}, past the ${resolved.book.pages} pages of ${resolved.book.id}`
          });
          broken = true;
          continue;
        }
        href = `${pdfRoute(resolved.book.id)}#page=${page}`;
      }
      if (segment !== undefined) {
        const from = groupAt + entry.index - segment.from;
        const list = replace.get(segment.node) ?? [];
        list.push({ from, to: from + entry[0].length, href });
        replace.set(segment.node, list);
      }
    }
    if (!broken) {
      result.cites.push({ target: "book" in resolved ? { book: resolved.book.id } : resolved, folios, line });
    }
  }
}

function analyse(tree: Root, table: CitationTable, offset: number, replace: Map<Text, Replacement[]>): CiteResult {
  const result: CiteResult = { cites: [], errors: [] };
  visit(tree, (node) => {
    if (node.type === "paragraph" || node.type === "tableCell") analyseBlock(node, table, offset, result, replace);
  });
  return result;
}

// The citations and the citation errors of a page's markdown. `offset` is the
// number of lines before the markdown in its file; lines in the result are the
// file's. Code is never read; a heading is not a block. A page token is an
// error when the name left of it is none of the table's, is ambiguous, or the
// page is past the book's last, and when it has no name at all in its block.
export function citationsOf(markdown: string, table: CitationTable, offset: number): CiteResult {
  const tree = unified().use(remarkParse).use(remarkGfm).parse(markdown);
  return analyse(tree, table, offset, new Map());
}

export interface CiteOptions {
  table: CitationTable;
}

// Turns each entry of a page token into a link (a range links its first page);
// a link to a PDF opens in a new tab through the `/books/` rule. A token that
// is an error is left as written. `null` options leave the tree alone.
export function remarkCite(options: CiteOptions | null) {
  return (tree: Root): void => {
    if (options === null) return;
    const replace = new Map<Text, Replacement[]>();
    analyse(tree, options.table, 0, replace);
    visit(tree, (node) => {
      if (node.type !== "paragraph" && node.type !== "tableCell" && node.type !== "emphasis" && node.type !== "strong" && node.type !== "delete") return;
      const children: PhrasingContent[] = [];
      for (const child of node.children) {
        const found = child.type === "text" ? replace.get(child) : undefined;
        if (child.type !== "text" || found === undefined) {
          children.push(child);
          continue;
        }
        let from = 0;
        for (const part of [...found].sort((a, b) => a.from - b.from)) {
          if (part.from > from) children.push({ type: "text", value: child.value.slice(from, part.from) });
          const link: Link = {
            type: "link",
            url: part.href,
            children: [{ type: "text", value: child.value.slice(part.from, part.to) }]
          };
          children.push(link);
          from = part.to;
        }
        if (from < child.value.length) children.push({ type: "text", value: child.value.slice(from) });
      }
      node.children = children;
    });
  };
}

export interface CitedEntry {
  section: Section;
  key: string;
  slug: string;
  title: string;
  // Folios cited on the page, in first-cited order.
  folios: number[];
}

// A book id to the pages that cite it, one entry per page and key.
export type CitedBy = Map<string, CitedEntry[]>;

// Adds the book citations of one page to `into`.
export function collectCited(into: CitedBy, page: Omit<CitedEntry, "folios">, cites: Cite[]): void {
  for (const cite of cites) {
    if (!("book" in cite.target)) continue;
    const list = into.get(cite.target.book) ?? [];
    let entry = list.find((candidate) => candidate.key === page.key && candidate.slug === page.slug);
    if (entry === undefined) {
      entry = { ...page, folios: [] };
      list.push(entry);
    }
    for (const folio of cite.folios) if (!entry.folios.includes(folio)) entry.folios.push(folio);
    into.set(cite.target.book, list);
  }
}
