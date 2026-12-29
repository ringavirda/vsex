import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  checkRowLinks,
  gateText,
  libraryNav,
  noteLinkResolver,
  planLibrary,
  readLibrary,
  type Library,
  NOTE_TERMS
} from "../src/library.js";
import type { ResolvedLibrarySource } from "../src/sources.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureDocs = path.resolve(here, "fixtures/workspace/wiki/pages/library");

let docs: string;
let source: ResolvedLibrarySource;

beforeEach(async () => {
  docs = await mkdtemp(path.join(os.tmpdir(), "exwiki-library-"));
  await cp(path.join(fixtureDocs, "books"), path.join(docs, "books"), { recursive: true });
  await cp(path.join(fixtureDocs, "notes"), path.join(docs, "notes"), { recursive: true });
  source = {
    booksDir: path.join(docs, "books"),
    researchDir: path.join(docs, "notes"),
    booksRel: "wiki/pages/library/books",
    researchRel: "wiki/pages/library/notes"
  };
});

afterEach(async () => {
  await rm(docs, { recursive: true, force: true });
});

async function edit(file: string, change: (text: string) => string): Promise<void> {
  const at = path.join(docs, file);
  await writeFile(at, change(await readFile(at, "utf8")));
}

async function read(): Promise<{ library: Library; errors: string[] }> {
  const errors: string[] = [];
  const library = await readLibrary(source, errors);
  return { library, errors };
}

describe("readLibrary", () => {
  it("reads the books in the table's order, the notes by file name and the other sources", async () => {
    const { library, errors } = await read();

    expect(errors).toEqual([]);
    expect(library.books.map((book) => [book.id, book.author, book.title, book.year, book.sizeMB])).toEqual([
      ["cupolafurnace01kirk", "E. Kirk", "The Cupola Furnace", "1899", 24.3],
      ["ironmanuf00trurrich", "W. Truran", "The Iron Manufacture of Great Britain", "1862", 12]
    ]);
    expect(library.notes.map((note) => [note.slug, note.title, note.books.length])).toEqual([
      ["kirk-book", "Kirk, The Cupola Furnace (1899)", 1],
      ["truran-blast", "Truran on blast and pigs", 2],
      ["weights", "Weights across the sources", 0],
      ["blank-lead", "Blank line after the frontmatter", 0]
    ]);
    expect(library.sources).toEqual([{ name: "Tredgold", line: "T. Tredgold, The Steam Engine (1838)." }]);
  });

  // Fails if the header check is dropped.
  it("reports a README whose columns are not id, Author, Title, Year, Covers", async () => {
    await edit("books/README.md", (text) => text.replace("| Year |", "| Date |"));

    const { errors } = await read();

    expect(errors[0]).toContain('columns are "id | Author | Title | Date | Covers"');
  });

  // Fails if the SHA256SUMS lookup is dropped.
  it("reports a README row that has no line in SHA256SUMS", async () => {
    await edit("books/SHA256SUMS", (text) => text.split("\n").filter((line) => !line.includes("ironmanuf")).join("\n"));

    const { errors } = await read();

    expect(errors).toEqual(["wiki/pages/library/books/README.md: ironmanuf00trurrich has no line in SHA256SUMS"]);
  });

  // Fails if the citations lookup is dropped.
  it("reports a README row that citations.yaml holds no size for", async () => {
    await edit("books/citations.yaml", (text) => text.replace("    sizeMB: 12.0\n", ""));

    const { errors } = await read();

    expect(errors).toEqual(["wiki/pages/library/books/citations.yaml: ironmanuf00trurrich has no sizeMB"]);
  });

  // Fails if a note's books are not checked against the table.
  it("reports a note that names a book the table lacks", async () => {
    await edit("notes/2026-09-24-kirk-book.md", (text) => text.replace("[cupolafurnace01kirk]", "[nosuchbook]"));

    const { errors } = await read();

    expect(errors).toEqual([expect.stringContaining("books names nosuchbook")]);
  });

  // Fails if the list of note terms is emptied: only that list holds exmods/.
  it("reports a note that holds a path of the code", async () => {
    await edit("notes/2026-11-02-weights.md", (text) => text + "\nSee exmods/design/pig.md.\n");

    const { errors } = await read();

    expect(errors).toEqual(["wiki/pages/library/notes/2026-11-02-weights.md:8: holds exmods\\/"]);
  });

  // Fails if the heading is matched on the text before its leading blank lines are dropped.
  it("titles a note whose heading follows a blank line and keeps the heading out of its body", async () => {
    const { library } = await read();
    const note = library.notes.find((entry) => entry.slug === "blank-lead");

    expect(note?.title).toBe("Blank line after the frontmatter");
    expect(note?.body).toBe("The heading follows an empty line.\n");
  });

  // Fails if the dated-name term is removed from NOTE_TERMS.
  it("reports a dated file name outside a link and accepts it as a link target", async () => {
    await edit("notes/2026-11-02-weights.md", (text) => text + "\nSee 2026-09-24-kirk-book.md.\n");
    const bare = await read();

    expect(bare.errors).toEqual(["wiki/pages/library/notes/2026-11-02-weights.md:8: holds " + NOTE_TERMS[6]?.source]);

    await edit("notes/2026-11-02-weights.md", (text) => text.replace("See 2026-09-24-kirk-book.md.", "See [Kirk](2026-09-24-kirk-book.md)."));

    expect((await read()).errors).toEqual([]);
  });

  // Fails if the raw term list is emptied: no note term matches this.
  it("reports a note that holds a workspace path", async () => {
    await edit("notes/2026-11-02-weights.md", (text) => text + "\nRead in work/modding-vsex/x.\n");

    const { errors } = await read();

    expect(errors).toEqual([expect.stringContaining("holds work\\/modding-vsex")]);
  });

  it("reports a note with no books list", async () => {
    await edit("notes/2026-11-02-weights.md", (text) => text.replace("books: []\n", ""));

    const { errors } = await read();

    expect(errors).toEqual([expect.stringContaining("frontmatter has no books list")]);
  });
});

describe("gateText", () => {
  const terms = (text: string, list: RegExp[] = []): string[] => gateText(text, list).map((hit) => hit.term);

  async function privateList(text: string): Promise<void> {
    const file = path.join(docs, "terms.txt");
    await writeFile(file, text);
    vi.stubEnv("WIKI_PRIVATE_TERMS", file);
  }

  afterEach(() => {
    vi.unstubAllEnvs();
  });

  // Fails with the file's terms left out of the raw ones, or blank lines kept.
  it("refuses each line's expression of the WIKI_PRIVATE_TERMS file", async () => {
    await privateList("quince-(shed|barn)\r\n\nmedlar\n");

    expect(gateText("Clean.\nsee `quince-barn` and medlar", [])).toEqual([
      { line: 2, term: "quince-(shed|barn)" },
      { line: 2, term: "medlar" }
    ]);
  });

  // Fails with a default list read when the variable is unset.
  it("adds no term with WIKI_PRIVATE_TERMS unset", async () => {
    await privateList("medlar\n");
    vi.stubEnv("WIKI_PRIVATE_TERMS", undefined);

    expect(terms("medlar")).toEqual([]);
  });

  // Fails with the read error swallowed: the gate passes with no list.
  it("throws when the WIKI_PRIVATE_TERMS file does not read", () => {
    vi.stubEnv("WIKI_PRIVATE_TERMS", path.join(docs, "absent.txt"));

    expect(() => gateText("Clean.", [])).toThrow(/ENOENT.*absent\.txt/);
  });

  // Fails if the exemption words are dropped, or the quote skip is.
  it("flags an agent or a builder in prose and passes the period uses and quotes", () => {
    expect(terms("The agent wrote it.")).toEqual(["agent or builder"]);
    expect(terms("Two builders agreed.")).toEqual(["agent or builder"]);
    expect(terms("A reducing agent and the engine builders.")).toEqual([]);
    expect(terms('Overman writes "the agent of the blast" here.')).toEqual([]);
  });

  // Fails if a quotation is closed at the end of its line.
  it("passes an agent inside a quotation that runs over a line, and ends it at a blank line", () => {
    expect(terms('He wrote "the open-hearth is\nthe agent for steel" and stopped.')).toEqual([]);
    expect(gateText('A stray " quote\n\nthe agent here', [])).toEqual([{ line: 3, term: "agent or builder" }]);
  });

  // Fails with the inch mark treated as a quote: the agent after it passes.
  it("takes a mark after a digit for an inch sign", () => {
    expect(gateText('A 3" pipe. The agent did it.', [])).toEqual([{ line: 1, term: "agent or builder" }]);
  });

  // Fails with a quotation carried past a table row or a sentence end.
  it("ends a stray quotation at its table row or sentence", () => {
    expect(gateText('| a " b |\n| the agent |', [])).toEqual([{ line: 2, term: "agent or builder" }]);
    expect(gateText('He said " it.\nThe agent did it.', [])).toEqual([{ line: 2, term: "agent or builder" }]);
  });

  it("flags the owner's name in a name form only", () => {
    expect(terms("fallen ruled that.")).toEqual([]);
    expect(terms("As ruled by fallen.")).toEqual([expect.stringContaining("fallen")]);
    expect(terms("The cinders had fallen through the sieve.")).toEqual([]);
  });

  // Fails with the dated and capitalised forms removed from the name form.
  it("flags the owner's name with a date or a capital", () => {
    for (const text of ["fallen 2026-10-29 chose it", "(fallen 10-14)", "Fallen, 2026-10-21, chose it", "Fallen's Q4"]) {
      expect(terms(text), text).toEqual([expect.stringContaining("fallen")]);
    }
  });

  // Fails with the session terms case-sensitive again.
  it("flags a session term at a sentence start", () => {
    expect(terms("Code session chose it.")).toEqual([expect.stringContaining("session")]);
    expect(terms("Shape session chose it.")).toEqual([expect.stringContaining("session")]);
  });

  it("keeps the note terms out of a page's own terms", () => {
    expect(terms("see exmods/design")).toEqual([]);
    expect(terms("see exmods/design", NOTE_TERMS)).toHaveLength(1);
  });
});

describe("planLibrary", () => {
  it("writes a book page with its PDF, its source and the notes that use it", async () => {
    const { library } = await read();
    const pages = planLibrary(library);
    const kirk = pages.find((page) => page.slug === "cupolafurnace01kirk");

    expect(pages.map((page) => [page.slug, page.kind])).toEqual([
      ["cupolafurnace01kirk", "book"],
      ["ironmanuf00trurrich", "book"],
      ["notes/kirk-book", "note"],
      ["notes/truran-blast", "note"],
      ["notes/weights", "note"],
      ["notes/blank-lead", "note"],
      ["sources", "library"]
    ]);
    expect(kirk?.body).toContain("(/books/cupolafurnace01kirk.pdf) (24.3 MB)");
    expect(kirk?.body).toContain("(https://archive.org/details/cupolafurnace01kirk)");
    expect(kirk?.body).toContain("- [Kirk, The Cupola Furnace (1899)](/library/notes/kirk-book/)");
    expect(kirk?.body).toContain("- [Truran on blast and pigs](/library/notes/truran-blast/)");
  });

  it("heads a note with its books and leaves a note of none without a head", async () => {
    const { library } = await read();
    const pages = planLibrary(library);

    expect(pages.find((page) => page.slug === "notes/truran-blast")?.body).toMatch(
      /^\*\*Books\*\* \[The Iron Manufacture of Great Britain\]\(\/library\/ironmanuf00trurrich\/\), \[The Cupola Furnace\]/
    );
    expect(pages.find((page) => page.slug === "notes/weights")?.body).toMatch(/^No single book/);
  });
});

describe("noteLinkResolver", () => {
  // Fails if a link is passed through unresolved.
  it("sends a link to another note to its page and every other link to nothing", async () => {
    const { library } = await read();
    const resolve = noteLinkResolver(library.notes);

    expect(resolve("2026-11-01-truran-blast.md#pigs")).toBe("/library/notes/truran-blast/#pigs");
    expect(resolve("../research/2026-09-24-kirk-book.md")).toBe("/library/notes/kirk-book/");
    expect(resolve("../books/README.md")).toBeNull();
    expect(resolve("2026-01-01-gone.md")).toBeNull();
  });
});

describe("book pages", () => {
  const KIRK = [
    "subject: Foundry and casting",
    "figure:",
    "  - image: images/section.png",
    "    alt: A section",
    "    caption: The shell and its lining (Kirk p. 23).",
    "rows:",
    "  - page: p. 80",
    "    says: Fuel and iron in turn.",
    "    does: The door names the box that is due.",
    "    link: /current/iiex/structures/core/",
    "    name: Core",
    "  - page: p. 54",
    "    says: Two tuyeres.",
    "    does: Two air ports."
  ].join("\n");

  async function page(file: string, front: string): Promise<void> {
    await mkdir(path.join(docs, "books/pages/images"), { recursive: true });
    await writeFile(path.join(docs, "books/pages/images/section.png"), "x");
    await writeFile(path.join(docs, "books/pages", file), `---\n${front}\n---\n`);
  }

  it("reads a book's subject, figures and rows and leaves a book without a file as it was", async () => {
    await page("cupolafurnace01kirk.md", KIRK);

    const { library, errors } = await read();

    expect(errors).toEqual([]);
    expect(library.books[0]).toMatchObject({
      subject: "Foundry and casting",
      figures: [{ image: "images/section.png", alt: "A section", caption: "The shell and its lining (Kirk p. 23)." }],
      rows: [
        { page: "p. 80", says: "Fuel and iron in turn.", does: "The door names the box that is due.", link: "/current/iiex/structures/core/", name: "Core" },
        { page: "p. 54", says: "Two tuyeres.", does: "Two air ports." }
      ]
    });
    expect(Object.keys(library.books[1]!).sort()).toEqual(["author", "covers", "id", "sizeMB", "title", "year"]);
  });

  // Fails with the table lookup removed: a file of no book passes.
  it("reports a file that is no book of the table", async () => {
    await page("nosuchbook.md", "subject: X");

    expect((await read()).errors).toEqual(["wiki/pages/library/books/pages/nosuchbook.md: nosuchbook is not a row of the books table"]);
  });

  // Fails with the file check removed: the page would build with a broken image.
  it("reports a figure whose image is not a file of pages/", async () => {
    await page("cupolafurnace01kirk.md", "figure:\n  - image: images/none.png");

    expect((await read()).errors).toEqual([
      "wiki/pages/library/books/pages/cupolafurnace01kirk.md: figure 1 names images/none.png, which is not a file of pages/"
    ]);
  });

  // Fails with the pairing check removed: a link with no text is read.
  it("reports a row with no says or a link with no name", async () => {
    await page("cupolafurnace01kirk.md", "rows:\n  - {page: p. 1, does: d}\n  - {page: p. 2, says: s, does: d, link: /a/}");

    expect((await read()).errors).toEqual([
      "wiki/pages/library/books/pages/cupolafurnace01kirk.md: row 1 needs page, says and does",
      "wiki/pages/library/books/pages/cupolafurnace01kirk.md: row 2 needs link (a route starting with /) and name together"
    ]);
  });

  // Fails with the gate left off the file: the term passes.
  it("holds the file to the gate", async () => {
    await page("cupolafurnace01kirk.md", "subject: docs/superpowers");

    expect((await read()).errors).toEqual(["wiki/pages/library/books/pages/cupolafurnace01kirk.md:2: holds docs\\/superpowers"]);
  });

  // Fails with the grouping removed: one Books group as before.
  it("lists the books under their subjects, unsubjected books under Books", async () => {
    await page("cupolafurnace01kirk.md", "subject: Foundry and casting");
    const { library } = await read();

    expect(libraryNav(library).map((node) => [node.title, node.children.map((leaf) => leaf.slug)])).toEqual([
      ["Foundry and casting", ["cupolafurnace01kirk"]],
      ["Books", ["ironmanuf00trurrich"]],
      ["Notes", expect.any(Array)],
      ["Other sources", ["sources"]]
    ]);
  });

  it("keeps one Books group while no book has a subject", async () => {
    const { library } = await read();

    expect(libraryNav(library)[0]).toMatchObject({ title: "Books" });
    expect(libraryNav(library)[0]?.children).toHaveLength(2);
  });

  // Fails with the figure and rows blocks left out of the page.
  it("plans the figures and rows after the PDF line, with the row's link", async () => {
    await page("cupolafurnace01kirk.md", KIRK);
    const { library } = await read();
    const body = planLibrary(library)[0]!;

    expect(body.imagesFrom).toBe(path.join(docs, "books/pages"));
    expect(body.body.indexOf("The PDF")).toBeLessThan(body.body.indexOf("library-figures"));
    expect(body.body.indexOf("library-figures")).toBeLessThan(body.body.indexOf("library-rows"));
    expect(body.body).toContain("| p. 80 | Fuel and iron in turn. | The door names the box that is due. [Core](/current/iiex/structures/core/) |");
    expect(body.body).toContain("| p. 54 | Two tuyeres. | Two air ports. |");
    expect(planLibrary(library)[1]).not.toHaveProperty("imagesFrom");
    expect(planLibrary(library)[1]?.body).not.toContain("library-");
  });

  // Fails with the route lookup removed: the dead link passes.
  it("reports a row link no route answers and one whose hash no id holds", async () => {
    await page("cupolafurnace01kirk.md", KIRK.replace("/current/iiex/structures/core/", "/current/iiex/structures/core/#x"));
    const { library } = await read();
    const errors: string[] = [];

    checkRowLinks(library, new Map([["/current/iiex/structures/core/", new Set(["y"])]]), "wiki/pages/library/books", errors);
    checkRowLinks(library, new Map(), "wiki/pages/library/books", errors);
    checkRowLinks(library, new Map([["/current/iiex/structures/core/", null]]), "wiki/pages/library/books", errors);

    expect(errors).toEqual([
      "wiki/pages/library/books/pages/cupolafurnace01kirk.md: row 1 links to /current/iiex/structures/core/#x, which no page answers",
      "wiki/pages/library/books/pages/cupolafurnace01kirk.md: row 1 links to /current/iiex/structures/core/#x, which no page answers"
    ]);
  });
});
