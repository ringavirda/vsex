import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkDirective from "remark-directive";
import remarkGfm from "remark-gfm";
import remarkRehype from "remark-rehype";
import rehypeRaw from "rehype-raw";
import rehypeStringify from "rehype-stringify";
import { handbookHash } from "../src/handbook.js";
import { guideDirectives, guideFrame, guideStages, keysHtml, planGuide, readDescriptors, readGoals, type Descriptor } from "../src/kinds/guide.js";

let temp: string;
const SOURCE_ONE = "Open the <hk>ctrl</hk> menu.";
const SOURCE_TWO = "Then <a href=\\\"handbook://iiex-two\\\">go on</a>.";

const lang = { "handbook-one": "One", "handbook-two": "Two" };

async function write(file: string, text: string): Promise<void> {
  await mkdir(path.dirname(file), { recursive: true });
  await writeFile(file, text);
}

async function setup(name: string, goalsText: string, guide: Record<string, string>) {
  const root = path.join(temp, name);
  const descriptors = path.join(root, "descriptors");
  const handbook = path.join(root, "handbook");
  const wiki = path.join(root, "wiki");
  await write(path.join(descriptors, "01-one.json"), JSON.stringify({ pageCode: "iiex-one", title: "iiex:handbook-one" }));
  await write(path.join(descriptors, "02-two.json"), JSON.stringify({ pageCode: "iiex-two", title: "iiex:handbook-two" }));
  await write(path.join(handbook, "01-one.vtml"), SOURCE_ONE);
  await write(path.join(handbook, "02-two.vtml"), SOURCE_TWO);
  await write(path.join(wiki, "guide/_goals.md"), goalsText);
  for (const [file, text] of Object.entries(guide)) await write(path.join(wiki, "guide", file), text);
  const errors: string[] = [];
  const warnings: string[] = [];
  const read = await readDescriptors(descriptors, handbook, lang, errors);
  const goals = (await readGoals(wiki, read, errors)) ?? [];
  const pages = await planGuide({
    section: "current",
    key: "iiex",
    markdownDir: wiki,
    markdownRel: "iiex/wiki",
    descriptors: read,
    goals,
    context: { code: () => null },
    errors,
    warnings
  });
  return { pages, errors, warnings, read, goals };
}

const GOALS = "---\ngoals:\n  - title: First\n    pages: [one]\n  - title: Second\n    pages: [two]\n---\n";

beforeAll(async () => {
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-guide-"));
});

afterAll(async () => {
  await rm(temp, { recursive: true, force: true });
});

describe("the guide's pages", () => {
  // Fails if a page with no guide file is dropped, or shown without its warning.
  it("shows the handbook's text in the frame where no guide file exists", async () => {
    const { pages, errors, warnings } = await setup("fallback", GOALS, {});
    expect(errors).toEqual([]);
    expect(pages.map((page) => [page.slug, page.title, page.order, page.directives])).toEqual([
      ["guide/one", "One", 1, false],
      ["guide/two", "Two", 2, false]
    ]);
    expect(pages[0]?.body).toContain("<kbd>Sprint</kbd>");
    expect(pages[0]?.body).not.toContain('class="strip"');
    expect(pages.map((page) => page.goal)).toEqual(["First", "Second"]);
    expect(pages[1]?.body).toContain('<a href="/current/iiex/guide/two/"');
    expect(warnings).toEqual([
      "iiex/wiki/guide/one: no guide file; the handbook page 01-one is shown",
      "iiex/wiki/guide/two: no guide file; the handbook page 02-two is shown"
    ]);
  });

  // Fails if a guide file does not replace the handbook's text, or its hash is not accepted.
  it("takes a hand page whose hash is the handbook page's now", async () => {
    const hand = `---\nhandbook: 01-one\nread: ${handbookHash(SOURCE_ONE)}\n---\nOur own words.\n`;
    const { pages, errors, warnings } = await setup("hand", GOALS, { "one.md": hand });
    expect(errors).toEqual([]);
    expect(pages[0]?.body).toContain("Our own words.");
    expect(pages[0]?.body).not.toContain("<kbd>");
    expect(pages[0]?.directives).toBe(true);
    expect(pages[0]?.source).toBe("iiex/wiki/guide/one.md");
    expect(warnings).toHaveLength(1);
  });

  // Fails if the read hash is compared with anything but the handbook source as it is now.
  it("names the guide page when the handbook page changed since it was read", async () => {
    const hand = "---\nhandbook: 01-one\nread: 0000000000\n---\nOur own words.\n";
    const { errors } = await setup("stale", GOALS, { "one.md": hand });
    expect(errors).toEqual([
      `iiex/wiki/guide/one.md: the handbook page 01-one changed since it was read (read: ${handbookHash(SOURCE_ONE)})`
    ]);
  });

  // Fails if a guide file that names another handbook page is accepted.
  it("rejects a guide file that names another handbook page", async () => {
    const hand = `---\nhandbook: 02-two\nread: ${handbookHash(SOURCE_TWO)}\n---\nWords.\n`;
    const { errors } = await setup("wrongstem", GOALS, { "one.md": hand });
    expect(errors).toEqual(["iiex/wiki/guide/one.md: handbook: is 02-two, the page is 01-one"]);
  });
});

describe("the goals", () => {
  // Fails if goals may list pages against the handbook's numbering.
  it("reports goals out of the handbook's order", async () => {
    const goals = "---\ngoals:\n  - title: A\n    pages: [two]\n  - title: B\n    pages: [one]\n---\n";
    const { errors } = await setup("order", goals, {});
    expect(errors).toEqual(["guide/_goals.md: one is out of the handbook's order"]);
  });

  // Fails if a page of no handbook, or a page listed twice, passes.
  it("reports a page twice and a page the handbook has not", async () => {
    const goals = "---\ngoals:\n  - title: A\n    pages: [one, one, three]\n---\n";
    const { errors } = await setup("twice", goals, {});
    expect(errors).toEqual(["guide/_goals.md: one is listed twice", "guide/_goals.md: three is no handbook page"]);
  });

  // Fails if a descriptor with no lang title is read as a page.
  it("reports a descriptor with no lang title", async () => {
    const errors: string[] = [];
    const found: Descriptor[] = await readDescriptors(path.join(temp, "fallback/descriptors"), path.join(temp, "fallback/handbook"), {}, errors);
    expect(found).toEqual([]);
    expect(errors).toHaveLength(2);
    expect(errors[0]).toContain("is in no lang file");
  });

  // Fails if a page's neighbours are linked from the wrong side, a first or last page gets a link past its end, or the
  // frame brings back a strip above the text.
  it("links the neighbours below the page and puts nothing above it", () => {
    const pages = [
      { name: "a", title: "Ay" },
      { name: "b", title: "Bee" },
      { name: "c", title: "Sea" }
    ];
    const href = (index: number): string => `/${index}/`;
    const middle = guideFrame(pages, 1, href);
    expect(middle).not.toHaveProperty("top");
    expect(middle.bottom).toContain('<a href="/0/"><span>Page 1</span><b>Ay</b></a>');
    expect(middle.bottom).toContain('<a class="next" href="/2/"><span>Next, page 3</span><b>Sea</b></a>');
    expect(guideFrame(pages, 0, href).bottom).not.toContain("Page 0");
    expect(guideFrame(pages, 0, href).bottom.match(/<a /g)).toHaveLength(1);
    expect(guideFrame(pages, 2, href).bottom).not.toContain('class="next"');
  });

  // Fails if a goal with one page loses its stage, a page of another kind joins a stage, or the stages leave the plan's order.
  it("groups the guide pages of a plan into stages in order", () => {
    const page = (slug: string, kind: "guide" | "wiki", goal?: string) => ({ slug, title: slug, kind, body: "", order: null, ...(goal === undefined ? {} : { goal }) });
    const planned = [page("guide/a", "guide", "One"), page("Home", "wiki"), page("guide/b", "guide", "One"), page("guide/c", "guide", "Two"), page("guide/d", "guide", "One")];
    expect(guideStages(planned)).toEqual([
      { title: "One", slugs: ["guide/a", "guide/b"] },
      { title: "Two", slugs: ["guide/c"] },
      { title: "One", slugs: ["guide/d"] }
    ]);
    expect(guideStages([page("Home", "wiki")])).toEqual([]);
  });

  // Fails if a picture is taken for a name the handbook has not, or a page's picture is lost on its way to the goal.
  it("gives each goal the pictures of its pages and names a picture of no page", async () => {
    const goals = `${GOALS.slice(0, -4)}pictures:\n  one: a.webp\n  three: c.webp\n---\n`;
    const { goals: read, errors } = await setup("pictures", goals, {});
    expect(read.map((goal) => goal.pictures)).toEqual([{ one: "a.webp" }, undefined]);
    expect(errors).toEqual(["guide/_goals.md: pictures names three, no handbook page"]);
  });
});

describe("the guide's blocks", () => {
  async function render(text: string, wrong?: string): Promise<{ html: string; errors: string[] }> {
    const errors: string[] = [];
    const file = await unified()
      .use(remarkParse)
      .use(remarkGfm)
      .use(remarkDirective)
      .use(guideDirectives, { errors, page: "guide/x", ...(wrong === undefined ? {} : { wrong }) })
      .use(remarkRehype, { allowDangerousHtml: true })
      .use(rehypeRaw)
      .use(rehypeStringify)
      .process(text);
    return { html: String(file), errors };
  }

  // Fails if a fault that does not open with a message passes.
  it("makes a :::wrong fault without :msg an error", async () => {
    const result = await render(":::wrong\n- It stops.\n:::\n");
    expect(result.errors).toEqual(["guide/x: a fault in :::wrong does not open with :msg[key]"]);
  });

  // Fails if every :::wrong of a page prints the heading, or a title does not replace the words.
  it("prints one heading for a page's several :::wrong sections", async () => {
    const text = ":::wrong{title=\"Hot work\"}\n- :msg[x] It stops.\n:::\n\n:::wrong\n- :msg[y] It jams.\n:::\n";
    const html = (await render(text, "What goes wrong")).html;
    expect(html.match(/<h2>/g)).toHaveLength(1);
    expect(html).toContain("<h2>Hot work</h2>");
    expect(html.match(/id="wrong"/g)).toHaveLength(1);
    expect((await render(":::wrong\n- :msg[x] a\n:::\n", "What goes wrong")).html).toContain("<h2>What goes wrong</h2>");
  });

  // Fails if a later :::wrong with a title loses it, or is given the page's h2.
  it("gives a later :::wrong with a title an h3", async () => {
    const html = (await render(":::wrong\n- :msg[x] a\n:::\n\n:::wrong{title=Cold}\n- :msg[y] b\n:::\n")).html;
    expect(html.match(/<h2>/g)).toHaveLength(1);
    expect(html).toContain("<h3>Cold</h3>");
  });

  // Fails if a step of a tight list loses its paragraph, so its words fall into the picture's column.
  it("keeps the words of a tight step in a paragraph", async () => {
    const result = await render(":::steps\n1. **Lay it.** Words.\n2. **Cut it.** More.\n:::\n");
    expect(result.html).toContain("<li>\n<p><strong>Lay it.</strong> Words.</p>\n</li>");
  });

  // Fails if a machine page's :::wrong section has no id for the jump bar's link, or a guide page's gets one.
  it("gives a machine page's wrong section the id its jump link names", async () => {
    const text = ":::wrong\n- :msg[x] It stops.\n:::\n";
    expect((await render(text, "What goes wrong")).html).toContain('<section class="wrong" id="wrong">');
    expect((await render(text)).html).not.toContain('id="wrong"');
  });

  // Fails if a fault that opens with a message is not made a term and its cause.
  it("sets a fault as a message and its cause", async () => {
    const result = await render(":::wrong\n- :msg[x] It stops.\n:::\n");
    expect(result.errors).toEqual([]);
    expect(result.html).toContain('<dl class="faults">');
    expect(result.html).toContain('<dt class="game-msg">');
    expect(result.html).toContain("<dd>");
  });

  // Fails if need and have do not stand in one box.
  it("joins :::need and :::have in one box", async () => {
    const result = await render(":::need\n- a\n:::\n\n:::have\n- b\n:::\n");
    expect(result.html.match(/class="need"/g)).toHaveLength(1);
    expect(result.html).toContain('class="pair"');
  });

  const TABLE = "| Part | How many | Where made | What for |\n|---|---|---|---|\n| Plate | 93 | Floor flask | |\n";

  // Fails if a table in :::need stays a prose table, a group stays a heading of the page or the box stays two columns.
  it("sets a table in :::need as the rows of a list with its groups and remarks", async () => {
    const result = await render(`:::need\n### Hearth\n\n${TABLE}\nStart early.\n\n### Roof\n\n${TABLE}:::\n\n:::have\n- b\n:::\n`);
    expect(result.errors).toEqual([]);
    expect(result.html).toContain('<div class="need tabled">');
    expect(result.html).toContain('<p class="need-group">Hearth</p>');
    expect(result.html).toContain('<p class="need-note">Start early.</p>');
    expect(result.html.match(/<table class="need-list">/g)).toHaveLength(1);
    expect(result.html.match(/<table class="need-list unnamed">/g)).toHaveLength(1);
    expect(result.html).not.toContain("<h3");
  });

  // Fails if a plain list in :::need takes the table's box.
  it("keeps a plain :::need as a list", async () => {
    const result = await render(":::need\n- a\n:::\n");
    expect(result.html).toContain('<div class="need">');
    expect(result.html).not.toContain("need-list");
  });

  // Fails if a cell loses the column name a narrow screen shows, or an empty one gets it.
  it("names the column of each filled cell after the number", async () => {
    const result = await render(`:::need\n${TABLE}:::\n`);
    expect(result.html).toContain('<td data-label="Where made">Floor flask</td>');
    expect(result.html).not.toContain('data-label="What for"');
    expect(result.html).not.toContain('data-label="How many"');
  });

  // Fails if a group cannot leave out what for.
  it("takes a :::need table without its last column", async () => {
    const result = await render(":::need\n| Part | How many | Where made |\n|---|---|---|\n| Plate | 93 | Floor flask |\n:::\n");
    expect(result.errors).toEqual([]);
  });

  // Fails if a table in :::need with a column too few, too many, of another name or short in one row passes.
  it.each([
    "| Part | How many |\n|---|---|\n| Plate | 93 |",
    "| Part | How many | Where made | What for | Note |\n|---|---|---|---|---|\n| Plate | 93 | Anvil | Roof | - |",
    "| Part | How many | What for |\n|---|---|---|\n| Plate | 93 | Roof |",
    "| Part | How many | Where made | What for |\n|---|---|---|---|\n| Plate | 93 | Anvil |"
  ])("makes a :::need table of other columns an error: %s", async (table) => {
    const result = await render(`:::need\n${table}\n:::\n`);
    expect(result.errors).toEqual(["guide/x: a table in :::need has the columns Part, How many, Where made, What for, the last one if needed"]);
  });

  // Fails if a step list loses its own first number, so a second list counts on from the first.
  it("keeps the number a step list starts at", async () => {
    const result = await render(":::steps\n8. **Smith.** One.\n9. **Cut.** Two.\n:::\n");
    expect(result.html).toContain('<ol start="8" class="steps" style="counter-reset: step 7">');
  });

  // Fails if a mouse button is drawn with the wrong button lit, or a key cap and a mouse are not joined.
  it("draws a gesture as a mouse with its button lit and key caps", async () => {
    const result = await render("Hold :key[ctrl+rightmouse].\n");
    expect(result.errors).toEqual([]);
    expect(result.html).toContain('<kbd>Sprint</kbd><span class="plus">+</span>');
    expect(result.html).toContain('aria-label="right mouse button"');
    expect(result.html.match(/class="lit"/g)).toHaveLength(1);
    expect(result.html).toContain('<path d="M8 1h3a4 4 0 0 1 4 4v4H8z" class="lit"></path>');
  });

  // Fails if a key the strings do not name passes.
  it("makes a :key the site does not name an error", async () => {
    const result = await render(":key[ctrl+f9]\n");
    expect(result.errors).toEqual(["guide/x: :key[ctrl+f9] names no key the site names"]);
    expect(keysHtml("f9")).toBeNull();
  });

  // Fails if a step's paragraph of gestures is not the row of icons beside its text.
  it("sets a step's paragraph of gestures as its own row", async () => {
    const result = await render(":::steps\n1. **Lay it.** Right click.\n\n   :key[rightmouse]\n:::\n");
    expect(result.html).toContain('<p class="gesture"><span class="keys"');
    expect(result.html).not.toContain('<p><strong>Lay it.</strong> Right click.</p>\n<p><span');
  });

  // Fails if the lead of a step takes the gesture class because it holds a key.
  it("leaves a paragraph of words and a key as it is", async () => {
    const result = await render(":::steps\n1. **Lay it.** Press :key[ctrl].\n:::\n");
    expect(result.html).not.toContain("gesture");
  });

  // Fails if a step's grids and pictures stay separate children of the step instead of one side column.
  it("gathers a step's grids and pictures into one side column", async () => {
    const result = await render(":::steps\n1. **Make.** Words.\n\n   ::grid{recipe=a}\n\n   ::grid{recipe=b pick=2}\n\n   ::pic{name=x.png}\n\n2. **Cut.** More.\n:::\n");
    const first = result.html.slice(0, result.html.indexOf("Cut."));
    expect(first).toContain('<div class="side"><div></div><div></div><div></div></div>');
    expect(result.html.slice(result.html.indexOf("Cut."))).not.toContain('class="side"');
  });
});
