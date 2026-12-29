import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build, type PageIndex } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { designCiteText, designLinkResolver, designTop, readDesign, type DesignPage } from "../src/design.js";
import { designNav } from "../src/sidebar.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");
const KEYS = new Set(["iiex", "siex"]);

let dir: string;

beforeEach(async () => {
  dir = await mkdtemp(path.join(os.tmpdir(), "exwiki-design-"));
});

afterEach(async () => {
  await rm(dir, { recursive: true, force: true });
});

async function put(file: string, front: string, body: string): Promise<void> {
  const at = path.join(dir, file);
  await mkdir(path.dirname(at), { recursive: true });
  await writeFile(at, `---\n${front}\n---\n${body}`);
}

const PUBLIC = "public: true\nmods: [iiex]";

async function read(): Promise<{ pages: DesignPage[]; errors: string[] }> {
  const errors: string[] = [];
  const pages = await readDesign(dir, KEYS, errors);
  return { pages, errors };
}

describe("readDesign", () => {
  it("reads a public page with its title, order and covers and leaves the others out", async () => {
    await put("machines/a.md", `${PUBLIC}\norder: 3\ncovers: ["iiex:a-*"]`, "# Page A\n\nText.\n");
    await put("machines/b.md", "public: false", "# B\n");
    await writeFile(path.join(dir, "machines", "c.md"), "# No frontmatter\n");

    const { pages, errors } = await read();

    expect(errors).toEqual([]);
    expect(pages).toEqual([
      { path: "machines/a", title: "Page A", body: "\nText.\n", mods: ["iiex"], covers: ["iiex:a-*"], order: 3, offset: 7 }
    ]);
  });

  // Fails with the deferred check removed: the page is built.
  it("reports a public page under deferred/", async () => {
    await put("deferred/x.md", PUBLIC, "# X\n");

    const { pages, errors } = await read();

    expect(pages).toEqual([]);
    expect(errors).toEqual(["design/deferred/x.md: a page under deferred/ is never public"]);
  });

  // Fails with the mods check removed: the page is built under no key.
  it("reports a public page with no mods list", async () => {
    await put("a.md", "public: true", "# A\n");

    expect((await read()).errors).toEqual(["design/a.md: a public page needs a mods list"]);
  });

  // Fails with the key check removed: the page is built under nothing.
  it("reports a mods entry that is not a key with design docs", async () => {
    await put("a.md", "public: true\nmods: [smex]", "# A\n");

    expect((await read()).errors).toEqual(["design/a.md: mods names smex, which has no design docs"]);
  });

  it("returns nothing for a folder that does not exist", async () => {
    expect(await readDesign(path.join(dir, "none"), KEYS, [])).toEqual([]);
  });

  // Each row fails with its term deleted from the raw terms or the name form.
  it.each([
    ["work/modding-vsex", "see work/modding-vsex/x"],
    ["docs/superpowers", "see docs/superpowers/plans"],
    ["(Recommended)", "chosen: Hoops (Recommended)"],
    ["fallen", "ruled by fallen on it"],
    ["code session", "the code session built it"],
    ["shape session", "the shape session drew it"]
  ])("reports %s on a public page, naming the line", async (_term, line) => {
    await put("a.md", PUBLIC, `# A\n\nClean.\n${line}\n`);

    const { errors } = await read();

    expect(errors).toHaveLength(1);
    expect(errors[0]).toMatch(/^design\/a\.md:8: holds /);
  });

  // Fails with the per-line grouping removed: two errors for the line.
  it("reports one error for a line that holds two terms", async () => {
    await put("a.md", PUBLIC, "# A\n\nwork/modding-vsex and docs/superpowers\n");

    expect((await read()).errors).toEqual(["design/a.md:7: holds work\\/modding-vsex, docs\\/superpowers"]);
  });

  it("counts lines from the top of the file, frontmatter included", async () => {
    await put("a.md", `${PUBLIC}\norder: 1`, "# A\ndocs/superpowers\n");

    expect((await read()).errors).toEqual(["design/a.md:7: holds docs\\/superpowers"]);
  });

  // Fails with the prose scan removed from the gate: the agent passes.
  it("reports an unquoted agent", async () => {
    await put("a.md", PUBLIC, "# A\n\nThe agent did it.\n");

    expect((await read()).errors).toEqual(["design/a.md:7: holds agent or builder"]);
  });

  // Fails with the quote skip removed from the prose scan: the quoted agent is reported.
  it("passes an agent inside a quotation", async () => {
    await put("a.md", PUBLIC, 'The text says "the agent did it".\n');

    expect((await read()).errors).toEqual([]);
  });

  // Fails with the period exemptions removed: both uses are reported.
  it("passes the period uses of agent and builder", async () => {
    await put("a.md", PUBLIC, "The reducing agent and the engine builders.\n");

    expect((await read()).errors).toEqual([]);
  });
});

const TOP = [
  "lead:",
  "  - Pig, scrap and old castings go in.",
  "  - Liquid iron comes out (Kirk p. 77).",
  "plate:",
  "  image: images/plate.png",
  "  alt: A cupola in section",
  "  caption: Ireland's cupola (Kirk p. 160).",
  "compare:",
  "  - mark: same",
  "    what: Air",
  "    book: Two tuyeres (Kirk p. 54).",
  "    game: The same, 1038 L/s.",
  "  - mark: left out",
  "    what: Wear",
  "    book: The lining wore | and bridged.",
  "    game: It does not wear."
].join("\n");

describe("design page top fields", () => {
  it("reads lead, plate and compare and leaves them off a page that has none", async () => {
    await put("a.md", `${PUBLIC}\n${TOP}`, "# A\n\nText.\n");
    await put("b.md", PUBLIC, "# B\n\nText.\n");

    const { pages, errors } = await read();

    expect(errors).toEqual([]);
    expect(pages[0]?.lead).toEqual(["Pig, scrap and old castings go in.", "Liquid iron comes out (Kirk p. 77)."]);
    expect(pages[0]?.plate).toEqual({ image: "images/plate.png", alt: "A cupola in section", caption: "Ireland's cupola (Kirk p. 160)." });
    expect(pages[0]?.compare?.map((row) => [row.mark, row.what])).toEqual([["same", "Air"], ["left out", "Wear"]]);
    expect(pages[1] && ["lead", "plate", "compare"].some((key) => key in pages[1]!)).toBe(false);
    expect(designTop(pages[1]!)).toBe("");
  });

  // Fails with the length check removed: five lines read.
  it("reports a lead of more than four lines or a line that is not text", async () => {
    await put("a.md", `${PUBLIC}\nlead: [a, b, c, d, e]`, "# A\n");
    await put("b.md", `${PUBLIC}\nlead: [a, 3]`, "# B\n");

    expect((await read()).errors).toEqual([
      "design/a.md: lead is one to 4 lines of text",
      "design/b.md: lead is one to 4 lines of text"
    ]);
  });

  // Fails with the images/ prefix check removed: the image step would skip the path unseen.
  it("reports a plate whose image is not under images/", async () => {
    await put("a.md", `${PUBLIC}\nplate:\n  image: ../x.png`, "# A\n");

    expect((await read()).errors).toEqual(["design/a.md: plate needs an image path under images/"]);
  });

  // Fails with the mark check removed: the row with the unknown mark is read.
  it("reports a compare row with an unknown mark or a missing cell, and drops the whole table", async () => {
    await put("a.md", `${PUBLIC}\ncompare:\n  - {mark: same, what: A, book: b, game: g}\n  - {mark: kept, what: B, book: b, game: g}\n  - {mark: same, what: C, book: b}`, "# A\n");

    const { pages, errors } = await read();

    expect(errors).toEqual([
      "design/a.md: compare row 2 needs mark (same, changed, left out), what, book and game",
      "design/a.md: compare row 3 needs mark (same, changed, left out), what, book and game"
    ]);
    expect(pages[0]?.compare).toBeUndefined();
  });

  // Fails with the Period check removed: both comparisons stand on one page.
  it("reports a page with compare that keeps a Period basis section", async () => {
    await put("a.md", `${PUBLIC}\ncompare:\n  - {mark: same, what: A, book: b, game: g}`, "# A\n\n## Period basis, and what is the game's own\n\nText.\n");

    expect((await read()).errors).toEqual(["design/a.md: a page with compare has no Period basis section"]);
  });

  // Fails with the gate skipped over the fields: the term passes.
  it("holds the fields to the gate", async () => {
    await put("a.md", `${PUBLIC}\nlead: [see docs/superpowers]`, "# A\n");

    expect((await read()).errors).toEqual(["design/a.md: lead, plate or compare holds docs\\/superpowers"]);
  });

  // Fails with the marks written in the wrong column or an unescaped pipe: the table breaks.
  it("writes the plate, the lead and the table above the text, one block each", async () => {
    await put("a.md", `${PUBLIC}\n${TOP}`, "# A\n");
    const page = (await read()).pages[0]!;
    const top = designTop(page);

    expect(top.indexOf("design-plate")).toBeLessThan(top.indexOf("design-lead"));
    expect(top.indexOf("design-lead")).toBeLessThan(top.indexOf("design-compare"));
    expect(top).toContain('<div class="design-top both">');
    expect(top).toContain("- Liquid iron comes out (Kirk p. 77).");
    expect(top).toContain('| Air<br><span class="mark same">same</span> | Two tuyeres (Kirk p. 54). | The same, 1038 L/s. |');
    expect(top).toContain('| Wear<br><span class="mark left-out">left out</span> | The lining wore \\| and bridged. | It does not wear. |');
    expect(designCiteText(page)).toContain("Kirk p. 54");
  });
});

describe("designLinkResolver", () => {
  const page = (path: string, mods: string[] = ["iiex"]): DesignPage => ({
    path,
    title: path,
    body: "",
    offset: 0,
    mods,
    covers: [],
    order: null
  });
  const notes = [{ slug: "kirk", file: "2026-09-24-kirk-book.md", title: "Kirk", body: "", books: [] }];

  // Fails with the lookup relative to the page's folder removed.
  it("sends a link to a public page to its route and keeps the hash", () => {
    const from = page("machines/a");
    const resolve = designLinkResolver(from, [from, page("mechanics/m")], notes, "current", "iiex");

    expect(resolve("../mechanics/m.md#x")).toBe("/current/iiex/design/mechanics/m/#x");
  });

  // Fails with the preference for the current key removed.
  it("prefers the current key for a page built under several", () => {
    const from = page("a", ["iiex", "siex"]);
    const other = page("b", ["iiex", "siex"]);

    expect(designLinkResolver(from, [from, other], notes, "preview", "siex")("b.md")).toBe(
      "/preview/siex/design/b/"
    );
    expect(designLinkResolver(from, [from, page("c", ["siex"])], notes, "preview", "iiex")("c.md")).toBe(
      "/preview/siex/design/c/"
    );
  });

  // Fails with the note branch removed: the note renders as text.
  it("sends a link into library/notes/ to the note's page", () => {
    const from = page("machines/a");
    const resolve = designLinkResolver(from, [from], notes, "current", "iiex");

    expect(resolve("../../../library/notes/2026-09-24-kirk-book.md#p")).toBe("/library/notes/kirk/#p");
  });

  // Fails with the not-public case returning the file: the link is kept.
  it("renders anything else as text", () => {
    const from = page("machines/a");
    const resolve = designLinkResolver(from, [from], notes, "current", "iiex");

    expect(resolve("../mechanics/private.md")).toBeNull();
    expect(resolve("../deferred/x.md")).toBeNull();
    expect(resolve("../../../drawings/machines.txt")).toBeNull();
    expect(resolve("../machines/")).toBeNull();
    expect(resolve("../../../../lib/design/x.md")).toBeNull();
  });
});

describe("designNav", () => {
  const leaf = (slug: string, order: number | null = null) => ({ slug, title: slug, kind: "design" as const, order });

  // Fails with the Overview group keyed on a folder: the top-level files drop out.
  it("groups by folder in the Design order, then by order and title", () => {
    const nav = designNav([
      leaf("design/machines/b"),
      leaf("design/machines/a", 2),
      leaf("design/overview"),
      leaf("design/foundations/scale"),
      leaf("design/zeta/z"),
      leaf("design/processes/p")
    ]);

    expect(nav.map((group) => group.title)).toEqual([
      "Foundations",
      "Overview",
      "Processes",
      "Machines",
      "Zeta"
    ]);
    expect(nav[3]?.children.map((node) => node.slug)).toEqual(["design/machines/a", "design/machines/b"]);
  });

  // Fails with the Foundations entry moved after Overview in DESIGN_GROUPS.
  it("opens with Foundations ahead of every other group, its pages by order then title", () => {
    const nav = designNav([
      leaf("design/overview"),
      leaf("design/foundations/vanilla", 2),
      leaf("design/foundations/scale", 1),
      leaf("design/foundations/ratios", 2)
    ]);

    expect(nav.map((group) => group.title)).toEqual(["Foundations", "Overview"]);
    expect(nav[0]?.children.map((node) => node.slug)).toEqual([
      "design/foundations/scale",
      "design/foundations/ratios",
      "design/foundations/vanilla"
    ]);
  });

  // Fails with the group pushed for every entry of DESIGN_GROUPS, members or not.
  it("shows no Foundations group for a mod with no pages under foundations/", () => {
    const nav = designNav([leaf("design/overview"), leaf("design/machines/a")]);

    expect(nav.map((group) => group.title)).toEqual(["Overview", "Machines"]);
  });
});

describe("build design", () => {
  let workspace: string;
  let outDir: string;
  let brandDir: string;
  const savedInstall = process.env["VINTAGE_STORY"];

  beforeEach(async () => {
    workspace = await mkdtemp(path.join(os.tmpdir(), "exwiki-designws-"));
    outDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-content-"));
    brandDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-brand-"));
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["VINTAGE_STORY"] = path.join(workspace, ".game/1.22");
  });

  afterEach(async () => {
    if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
    else process.env["VINTAGE_STORY"] = savedInstall;
    for (const at of [workspace, outDir, brandDir]) await rm(at, { recursive: true, force: true });
  });

  async function iiex(): Promise<PageIndex> {
    return (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  }

  async function design(file: string, front: string, body: string): Promise<void> {
    const at = path.join(workspace, "wiki/pages/iiex/design", file);
    await mkdir(path.dirname(at), { recursive: true });
    await writeFile(at, `---\n${front}\n---\n${body}`);
  }

  const run = () => build({ workspace, outDir, brandDir, shapesCommand: stub, rendersDir: path.join(workspace, "renders-out"), schematicsDir: path.join(workspace, "schematics-out"), imagesDir: path.join(workspace, "images-out") });

  // Fails with the page's `covers` dropped from its design entry: no family card lists it.
  // Fails with the design pages left out of the plan: no tab, no page.
  it("builds a public page under its key with a Design tab, a cover card and its links resolved", async () => {
    await design("machines/core.md", `${PUBLIC}\ncovers: ["iiex:furnacecore-*"]`, "# Core\n\nSee [a](../mechanics/open.md), [b](../mechanics/shut.md).\n");
    await design("mechanics/open.md", PUBLIC, "# Open\n");
    await design("mechanics/shut.md", "public: false", "# Shut\n");

    const result = await run();
    const index = await iiex();
    const core = index.pages.find((page) => page.slug === "design/machines/core");

    expect(result.errors).toEqual([]);
    expect(index.tabs?.map((tab) => tab.id)).toEqual(["wiki", "guides", "design"]);
    expect(core?.kind).toBe("design");
    expect(core?.source).toBeUndefined();
    expect(core?.html).toContain('href="/current/iiex/design/mechanics/open/"');
    expect(core?.html).not.toContain("shut.md");
    expect(core?.html).toContain("b.</p>");
    expect(index.pages.some((page) => page.slug === "design/mechanics/shut")).toBe(false);
    const family = index.pages.find((page) => page.card?.groups.some((group) => group.title === "Design"));
    expect(family?.slug).toBe("structures/core");
    expect(family?.card?.groups.map((group) => group.title)).toContain("Guides");
    expect(family?.card?.groups.find((group) => group.title === "Design")?.links).toEqual([
      { slug: "design/machines/core", title: "Core" }
    ]);
  });

  // Fails with the gate result dropped: the build succeeds.
  it("fails the build on a public page that holds a term of the gate", async () => {
    await design("a.md", PUBLIC, "# A\n\ndocs/superpowers\n");

    expect((await run()).errors).toEqual(["design/a.md:7: holds docs\\/superpowers"]);
  });

  // Fails with the public check removed: every page is built.
  it("shows no Design tab while no page is public", async () => {
    await design("a.md", "public: false", "# A\n");

    expect((await iiexAfter()).tabs?.map((tab) => tab.id)).not.toContain("design");
  });

  // Fails with the citation errors dropped from the build: it succeeds.
  it("fails the build on an unknown name before a page token of a public page", async () => {
    await design("a.md", PUBLIC, "# A\n\nKirk p. 5 and Smith p. 6.\n");

    expect((await run()).errors).toEqual(['design/a.md:7: unknown name "Smith" before p. 6']);
  });

  it("lists the citing pages on a book", async () => {
    await design("machines/core.md", PUBLIC, "# Core\n\nThe bed is deep (Kirk pp. 57, 61).\n");
    const result = await run();
    const section = (await readBuilt(path.join(outDir, "library", "section.json"))) as {
      pages: { slug: string; html: string }[];
    };
    const kirk = section.pages.find((page) => page.slug === "cupolafurnace01kirk")?.html ?? "";

    expect(result.errors).toEqual([]);
    expect(kirk).toContain("Cited by");
    expect(kirk).toContain('href="/current/iiex/design/machines/core/"');
    expect(kirk).toContain("iiex, pp. 57, 61");
    expect(section.pages.find((page) => page.slug === "ironmanuf00trurrich")?.html).not.toContain("Cited by");
    expect((await iiex()).pages.find((page) => page.slug === "design/machines/core")?.html).toContain(
      'href="/books/cupolafurnace01kirk.pdf#page=81"'
    );
  });


  const PIXEL = Buffer.from(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==",
    "base64"
  );

  // Fails with designTop left out of the render: no block, no mark, no linked citation.
  it("builds a page with lead, plate and compare, its citations linked and counted on the book", async () => {
    await mkdir(path.join(workspace, "wiki/pages/iiex/images"), { recursive: true });
    await writeFile(path.join(workspace, "wiki/pages/iiex/images/plate.png"), PIXEL);
    await design("a.md", `${PUBLIC}\n${TOP}`, "# A\n\nText.\n");

    const result = await run();
    const html = (await iiex()).pages.find((page) => page.slug === "design/a")?.html ?? "";
    const kirk = ((await readBuilt(path.join(outDir, "library", "section.json"))) as { pages: { slug: string; html: string }[] }).pages.find(
      (page) => page.slug === "cupolafurnace01kirk"
    )?.html;

    expect(result.errors).toEqual([]);
    expect(html).toMatch(/<img src="\/images\/plate\.[0-9a-f]{8}\.png" alt="A cupola in section"/);
    expect(html).toContain('<span class="mark left-out">left out</span>');
    expect(html).toContain('href="/books/cupolafurnace01kirk.pdf#page=78"');
    expect(kirk).toContain("iiex, pp. 160, 77, 54");
  });

  // Fails with the field citations left out of the check: an unknown name builds.
  it("fails the build on a citation naming no book inside a compare row", async () => {
    await design("a.md", `${PUBLIC}\ncompare:\n  - {mark: same, what: A, book: "Smith p. 6", game: g}`, "# A\n");

    expect((await run()).errors).toEqual(['design/a.md: lead, plate or compare: unknown name "Smith" before p. 6']);
  });

  async function bookPage(front: string): Promise<void> {
    await mkdir(path.join(workspace, "wiki/pages/library/books/pages/images"), { recursive: true });
    await writeFile(path.join(workspace, "wiki/pages/library/books/pages/images/section.png"), PIXEL);
    await writeFile(path.join(workspace, "wiki/pages/library/books/pages/cupolafurnace01kirk.md"), `---\n${front}\n---\n`);
  }

  // Fails with imagesFrom ignored: the figure is looked for in the research folder and the build errors.
  it("builds a book page with its figure and a row linked to a built page", async () => {
    await design("a.md", PUBLIC, "# A\n");
    await bookPage(
      "figure:\n  - {image: images/section.png, alt: Section, caption: The shell}\nrows:\n  - {page: p. 80, says: Fuel in turn., does: Door., link: /current/iiex/design/a/, name: A}"
    );

    const result = await run();
    const html = ((await readBuilt(path.join(outDir, "library", "section.json"))) as { pages: { slug: string; html: string }[] }).pages.find(
      (page) => page.slug === "cupolafurnace01kirk"
    )?.html;

    expect(result.errors).toEqual([]);
    expect(html).toMatch(/<img src="\/images\/section\.[0-9a-f]{8}\.png" alt="Section"/);
    expect(html).toContain('<td>Door. <a href="/current/iiex/design/a/">A</a></td>');
  });

  // Fails with checkRowLinks left out of the build: the page builds with the link as plain text.
  it("fails the build on a book row that links to no page", async () => {
    await design("a.md", PUBLIC, "# A\n");
    await bookPage("rows:\n  - {page: p. 80, says: s, does: d, link: /current/iiex/design/none/, name: N}");

    expect((await run()).errors).toEqual([
      "wiki/pages/library/books/pages/cupolafurnace01kirk.md: row 1 links to /current/iiex/design/none/, which no page answers"
    ]);
  });

  async function iiexAfter(): Promise<PageIndex> {
    await run();
    return iiex();
  }
});
