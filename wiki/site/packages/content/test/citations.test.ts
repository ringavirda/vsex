import { describe, expect, it } from "vitest";
import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { parse as parseYaml } from "yaml";
import { renderMarkdown } from "../src/markdown.js";
import {
  citationsOf,
  citationTable,
  collectCited,
  pdfPage,
  type CitationFile,
  type CitationTable,
  type CitedBy
} from "../src/citations.js";

const table: CitationTable = citationTable({
  books: {
    cupolafurnace01kirk: { names: ["Kirk"], pages: 432, offset: 24 },
    fairbairnironbook: {
      names: ["Fairbairn Iron"],
      pages: 300,
      offsets: [
        { from: 1, add: 20 },
        { from: 100, add: 26 }
      ]
    },
    johnson1917book: { names: ["Johnson 1917", "Johnson Principles"], pages: 200, offset: 17 },
    johnson1890book: { names: ["Johnson Construction"], pages: 200, offset: 5 },
    treatiseonmills: { names: ["Treatise on Mills pt. II", "Mills II"], pages: 400, offset: 9 },
    encyclopaedia: { names: ["Encyclopedia"], pages: 300, offset: 3 },
    boilermaker: { names: ["Courtney"], pages: 164, offset: 10, lastFolio: 106 },
    "boilermaker-2": { pdf: "boilermaker", names: ["Courtney 2nd"], pages: 164, offset: 134 }
  },
  ambiguous: { Johnson: ["Johnson Construction", "Johnson Principles"], Fairbairn: ["Fairbairn Iron"] },
  sources: { Tredgold: "T. Tredgold (1838).", "Scientific American": "Scientific American, the 1858 volume." },
  notNames: ["Silesian"]
});

const cite = (markdown: string, offset = 0) => citationsOf(markdown, table, offset);

const links = { section: "preview" as const, key: "iiex", validSlugs: new Set<string>(), warnings: [] };

// The page's HTML with each link written `[text](href)` and block tags dropped.
async function render(markdown: string, cited: boolean = true): Promise<string> {
  const { html } = await renderMarkdown(markdown, links, undefined, undefined, undefined, undefined, undefined, cited ? { table } : null);
  return html
    .replace(/<a href="([^"]*)"[^>]*>([^<]*)<\/a>/g, "[$2]($1)")
    .replace(/<\/?(?:p|table|thead|tbody|tr|th|td)>/g, "")
    .trim();
}

describe("pdfPage", () => {
  // Fails with the piece lookup removed: every folio takes the first offset.
  it("takes the add of the last piece that starts at or before the folio", () => {
    const row = table.books.get("Fairbairn Iron");
    if (row === undefined) throw new Error("fixture");

    expect(pdfPage(row, 99)).toBe(119);
    expect(pdfPage(row, 100)).toBe(126);
    expect(pdfPage(row, 250)).toBe(276);
  });
});

describe("remarkCite", () => {
  it("links a page token to the page of the book's PDF", async () => {
    expect(await render("The cupola is hot (Kirk p. 57).")).toBe(
      "The cupola is hot (Kirk p. [57](/books/cupolafurnace01kirk.pdf#page=81))."
    );
  });

  // Fails with the piece lookup replaced by the first offset.
  it("gives a folio on each side of a piece boundary its own offset", async () => {
    const text = await render("Fairbairn Iron p. 99 and Fairbairn Iron p. 100.");

    expect(text).toContain("(/books/fairbairnironbook.pdf#page=119)");
    expect(text).toContain("(/books/fairbairnironbook.pdf#page=126)");
  });

  it("links each entry of a token and a range by its first page, and a bare token takes the earlier name", async () => {
    expect(await render("Kirk pp. 10-12, 30 and later (pp. 40, 41).")).toBe(
      "Kirk pp. [10-12](/books/cupolafurnace01kirk.pdf#page=34), [30](/books/cupolafurnace01kirk.pdf#page=54) and later (pp. [40](/books/cupolafurnace01kirk.pdf#page=64), [41](/books/cupolafurnace01kirk.pdf#page=65))."
    );
  });

  // Fails with the longest name taken as the shortest: "Johnson" alone is chosen and is ambiguous.
  it("links the book a year or title tells from the ambiguous name", async () => {
    expect(await render("Johnson 1917 p. 5")).toBe("Johnson 1917 p. [5](/books/johnson1917book.pdf#page=22)");
    expect(cite("Johnson 1917 p. 5").errors).toEqual([]);
  });

  // Fails with text inside emphasis given no segment: the token is counted and left as written.
  it("links a citation inside emphasis and inside bold", async () => {
    expect(await render("*Kirk p. 57*")).toBe("<em>Kirk p. [57](/books/cupolafurnace01kirk.pdf#page=81)</em>");
    expect(await render("**Kirk p. 57**")).toBe("<strong>Kirk p. [57](/books/cupolafurnace01kirk.pdf#page=81)</strong>");
  });

  it("links a source with no PDF to its row of the sources page", async () => {
    expect(await render("Tredgold 1838 pp. 254-255")).toBe("Tredgold 1838 pp. [254-255](/library/sources/#tredgold)");
    expect(await render("Scientific American, 4 June 1853, p. 299")).toContain("(/library/sources/#scientific-american)");
  });

  it("reaches a name over a part number and an italic title", async () => {
    expect(await render("Treatise on Mills pt. II p. 81")).toContain("(/books/treatiseonmills.pdf#page=90)");
    expect(await render("*Mills II*, pp. 3")).toContain("(/books/treatiseonmills.pdf#page=12)");
  });

  it("leaves code and headings alone and reads table cells", async () => {
    expect(await render("`Kirk p. 57`")).not.toContain("/books/");
    expect(await render("# Kirk p. 57")).not.toContain("/books/");
    expect(await render("| a |\n| - |\n| Kirk p. 1 |")).toContain("(/books/cupolafurnace01kirk.pdf#page=25)");
  });

  it("leaves a token that is an error as written and leaves a null option alone", async () => {
    expect(await render("Smith p. 5")).toBe("Smith p. 5");
    expect(await render("Kirk p. 1", false)).toBe("Kirk p. 1");
  });
});

describe("citationsOf", () => {
  // Fails with the ambiguous check removed: the token is read as no error.
  it("reports a bare ambiguous name", () => {
    expect(cite("Johnson p. 5").errors).toEqual([
      { kind: "ambiguous", line: 1, message: '"Johnson" is ambiguous before p. 5; write one of Johnson Construction, Johnson Principles' }
    ]);
  });

  // Fails with the unknown-name error dropped: Smith takes Kirk.
  it("reports a name that is in no table, also after a known one in the block", () => {
    expect(cite("Kirk p. 57 and then Smith p. 5").errors).toEqual([
      { kind: "unknown", line: 1, message: 'unknown name "Smith" before p. 5' }
    ]);
    expect(cite("Smith p. 5").errors.map((error) => error.kind)).toEqual(["unknown"]);
  });

  // Fails with the bracket carve-out restored: Smith takes Kirk and nothing is reported.
  it("reports an unknown name before a bracket and leaves a listed name alone", () => {
    expect(cite("Kirk p. 57 and Smith (p. 5).").errors).toEqual([
      { kind: "unknown", line: 1, message: 'unknown name "Smith" before p. 5' }
    ]);
    expect(cite("Kirk p. 57 and the Silesian (p. 5).").errors).toEqual([]);
  });

  // Fails with the `entry` skip removed: Crucible is an unknown name.
  it("reaches a name over an entry heading", () => {
    const { errors, cites } = cite("Encyclopedia, entry Crucible, pp. 125-126");

    expect(errors).toEqual([]);
    expect(cites[0]?.target).toEqual({ book: "encyclopaedia" });
  });

  // Fails with the last-folio bound removed: folio 130 is read as PDF page 140.
  it("reports a folio past the last of a numbering run and reads the second run by its own name", () => {
    expect(cite("Courtney p. 130").errors.map((error) => error.kind)).toEqual(["past"]);
    expect(cite("Courtney p. 106").errors).toEqual([]);
    const second = cite("Courtney 2nd p. 11");
    expect(second.errors).toEqual([]);
    expect(second.cites[0]?.target).toEqual({ book: "boilermaker" });
  });

  // Fails with any of the six sources, or Steam Engine alone as Rankine's name, back out of the file.
  it("reads the real table: the missing sources are known and a bare short name is not a book", () => {
    const here = path.dirname(fileURLToPath(import.meta.url));
    const real = citationTable(parseYaml(readFileSync(path.resolve(here, "../../../../pages/library/books/citations.yaml"), "utf8")) as CitationFile);
    const text = [
      "Roe p. 34",
      "Stimpson and Gray, *Foundry Work*, pp. 118-120",
      "West, *American Foundry Practice*, pp. 104-105",
      "Rankine, *A Manual of Applied Mechanics*, p. 626",
      "Denton, Jacobus and Rice pp. 1-2"
    ];

    for (const line of text) expect(citationsOf(line, real, 0).errors).toEqual([]);
    expect(citationsOf("Rankine, *A Manual of Applied Mechanics*, p. 626", real, 0).cites[0]?.target).toEqual({ source: "Applied Mechanics" });
    expect(real.books.has("Steam Engine")).toBe(false);
    expect(real.books.has("Supplement")).toBe(false);
  });

  // Fails with the not-a-folio lookahead removed: the 3, the 1 and the 5 are read as folios.
  it("does not read a list entry followed by a unit, a slash, an x or a lowercase word as a folio", () => {
    expect(cite("Kirk p. 57, 3 tons of iron").cites[0]?.folios).toEqual([57]);
    expect(cite("Kirk p. 92, 1/24 of the cylinder").cites[0]?.folios).toEqual([92]);
    expect(cite("Kirk p. 5, 2 x 3 in").cites[0]?.folios).toEqual([5]);
    expect(cite("Kirk p. 5, 2x3").cites[0]?.folios).toEqual([5]);
    expect(cite("Kirk p. 189-190, 1 sq in").cites[0]?.folios).toEqual([189]);
    expect(cite("Kirk pp. 10, 12 and 14, 30.").cites[0]?.folios).toEqual([10, 12]);
  });

  // Fails with the page bound removed: the page is accepted.
  it("reports a page past the book's last", () => {
    const { errors, cites } = cite("Kirk p. 409");

    expect(errors.map((error) => error.kind)).toEqual(["past"]);
    expect(errors[0]?.message).toBe("p. 409 is PDF page 433, past the 432 pages of cupolafurnace01kirk");
    expect(cites).toEqual([]);
  });

  // Fails with the no-name error dropped: the token is skipped.
  it("reports a token with no name in its block and takes the earlier name for a bare one", () => {
    expect(cite("The bed is deep (pp. 3, 4).").errors).toEqual([
      { kind: "noname", line: 1, message: "pp. 3, 4 has no name in its block" }
    ]);
    expect(cite("Kirk p. 5, then (pp. 3, 4).").cites.map((one) => one.folios)).toEqual([[5], [3, 4]]);
  });

  it("numbers lines from the file, across lines of one paragraph", () => {
    expect(cite("a\n\nKirk\nwrote Smith p. 5", 10).errors.map((error) => error.line)).toEqual([14]);
  });

  it("does not link a name across the previous token", () => {
    expect(cite("Kirk p. 5; p. 6").cites.map((one) => one.folios)).toEqual([[5], [6]]);
  });
});

describe("collectCited", () => {
  it("lists each page once per key with its folios, books only", () => {
    const into: CitedBy = new Map();
    const page = { section: "preview" as const, key: "iiex", slug: "design/a", title: "A" };

    collectCited(into, page, cite("Kirk pp. 5, 6 and Kirk p. 5 and Tredgold p. 2").cites);

    expect(into.get("cupolafurnace01kirk")).toEqual([{ ...page, folios: [5, 6] }]);
    expect([...into.keys()]).toEqual(["cupolafurnace01kirk"]);
  });
});
