import { describe, expect, it, beforeEach, afterEach } from "vitest";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { build, type PageIndex } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { renderMarkdown } from "../src/markdown.js";
import { checkRoadmapPages, parseRoadmap, type Roadmap, type RoadmapOptions } from "../src/roadmap.js";

const WIKI = "wiki/pages/iiex";
const SOURCE = `${WIKI}/roadmap.json`;

// Stage 1 is done; stage 2 has nothing planned left but one item in
// progress, so it is the earliest unfinished stage; stage 3 is all ahead.
// Stage 2 ships in alpha but for its Files, which wait for beta.
const FIXTURE = {
  releases: [
    { id: "alpha", title: "Alpha", line: "The first fires." },
    { id: "beta", title: "Beta", line: "The rest of the shop." }
  ],
  stages: [
    {
      title: "First fire",
      summary: "Clay, charcoal and the first bloom.",
      release: "alpha",
      items: [
        { name: "Charcoal pit", state: "done" },
        { name: "Bloomery", state: "done" }
      ]
    },
    {
      title: "The bench",
      summary: "A workbench and its tools.",
      release: "alpha",
      items: [
        { name: "Workbench", state: "done" },
        { name: "Hand drill", state: "done" },
        { name: "Vice", state: "done" },
        { name: "Files", state: "progress", release: "beta" }
      ]
    },
    {
      title: "Cast iron",
      summary: "A cupola and its moulds.",
      release: "beta",
      items: [
        { name: "Cupola", state: "planned" },
        { name: "Floor flask", state: "progress" },
        { name: "Shank ladle", state: "planned" }
      ]
    }
  ]
};

let root: string;
let outDir: string;

beforeEach(async () => {
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-stages-"));
  outDir = path.join(root, "out");
  await mkdir(path.join(root, WIKI), { recursive: true });
});

afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

async function writeWiki(files: Record<string, string>): Promise<void> {
  for (const [name, text] of Object.entries(files))
    await writeFile(path.join(root, WIKI, name), text);
}

async function buildIiex(): Promise<{ warnings: string[]; errors: string[]; index: PageIndex }> {
  const result = await build({
    workspace: root,
    outDir,
    brandDir: path.join(root, "brand"),
    schematicsDir: path.join(root, "schematics"),
    rendersDir: path.join(root, "renders"),
    plantsDir: path.join(root, "plants")
  });
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  return { warnings: result.warnings, errors: result.errors, index };
}

function html(index: PageIndex, slug: string): string {
  return index.pages.find((page) => page.slug === slug)?.html ?? "";
}

async function render(
  source: string,
  roadmap: Partial<RoadmapOptions>
): Promise<{ html: string; warnings: string[]; errors: string[] }> {
  const warnings: string[] = [];
  const errors: string[] = [];
  const links = {
    section: "preview" as const,
    key: "iiex",
    validSlugs: new Set<string>(),
    warnings
  };
  const { html } = await renderMarkdown(source, links, undefined, undefined, undefined, {
    file: null,
    source: SOURCE,
    page: null,
    warnings,
    errors,
    ...roadmap
  });
  return { html, warnings, errors };
}

async function fixtureFile(stages: unknown): Promise<string> {
  const file = path.join(root, WIKI, "roadmap.json");
  await writeFile(file, JSON.stringify(stages));
  return file;
}

describe("roadmapDirective", () => {
  it("counts each stage's done items over its items in the chips and the full list", async () => {
    const file = await fixtureFile(FIXTURE);
    const compact = await render("::roadmap{compact}\n", { file });
    const counts = [...compact.html.matchAll(/roadmap-chip-count">([^<]+)</g)].map(
      (match) => match[1]
    );
    expect(counts).toEqual(["2/2", "3/4", "0/3"]);
    const done = [...compact.html.matchAll(/roadmap-bar-done" style="width:([^"]+)"/g)].map(
      (match) => match[1]
    );
    expect(done).toEqual(["100%", "75%", "0%"]);
    const progress = [...compact.html.matchAll(/roadmap-bar-progress" style="width:([^"]+)"/g)].map(
      (match) => match[1]
    );
    expect(progress).toEqual(["0%", "25%", "33.3%"]);

    const full = await render("::roadmap\n", { file });
    const lines = [...full.html.matchAll(/roadmap-stage-count">([^<]+)</g)].map(
      (match) => match[1]
    );
    expect(lines).toEqual(["2 of 2 done", "3 of 3 done", "0 of 1 done", "0 of 3 done"]);
    expect(full.html).toContain(
      '<li class="roadmap-item roadmap-progress"><span class="roadmap-item-name">Files</span>'
    );
    expect(full.html).toContain('<h3 id="cast-iron">Cast iron');
    expect(full.warnings).toEqual([]);
    expect(full.errors).toEqual([]);
  });

  it("marks the earliest stage with an item not done as the current one, once", async () => {
    const file = await fixtureFile(FIXTURE);
    const { html } = await render("::roadmap{compact}\n", { file, page: "/current/iiex/Roadmap/" });
    const classes = [...html.matchAll(/<li class="roadmap-chip ([^"]+)">/g)].map(
      (match) => match[1]
    );
    expect(classes).toEqual(["roadmap-finished", "roadmap-current", "roadmap-ahead"]);
    expect(html.match(/class="roadmap-now"/g)).toHaveLength(1);
    expect(html).toContain("Now: stage 2 of 3, The bench.");
    expect(html).toContain('href="/current/iiex/Roadmap/#stage-2"');
  });

  it("marks no stage when every item is done", async () => {
    const file = await fixtureFile({ releases: FIXTURE.releases, stages: [FIXTURE.stages[0]] });
    const { html } = await render("::roadmap{compact}\n", { file });
    expect(html).not.toContain("roadmap-current");
    expect(html).toContain("Every stage is done.");
  });

  it("draws nothing and warns, naming the file, when the roadmap file is missing", async () => {
    const { html, warnings, errors } = await render("Before.\n\n::roadmap{compact}\n\nAfter.\n", {
      file: path.join(root, WIKI, "roadmap.json")
    });
    expect(html).not.toContain("roadmap");
    expect(html).not.toContain("<figure");
    expect(html).toContain("Before.");
    expect(html).toContain("After.");
    expect(warnings).toEqual([`no roadmap file at ${SOURCE}: the roadmap directive draws nothing`]);
    expect(errors).toEqual([]);
  });

  it("is an error naming the file for an item state outside done, progress and planned", async () => {
    const stages = structuredClone(FIXTURE);
    (stages.stages[1]?.items[3] as { state: string }).state = "started";
    const { html, errors } = await render("::roadmap\n", { file: await fixtureFile(stages) });
    expect(errors).toEqual([
      `roadmap ${SOURCE}: stage 2 "The bench", item "Files" has unknown state "started" (done, progress or planned)`
    ]);
    expect(html).not.toContain("<figure");
  });

  it("is an error naming the file for a stage with no items", async () => {
    const stages = structuredClone(FIXTURE);
    (stages.stages[2] as { items: unknown[] }).items = [];
    const { html, errors } = await render("::roadmap\n", { file: await fixtureFile(stages) });
    expect(errors).toEqual([`roadmap ${SOURCE}: stage 3 "Cast iron" has no items`]);
    expect(html).not.toContain("<figure");
  });

  it("is an error naming the file for a file with no stages", async () => {
    const { errors } = await render("::roadmap\n", { file: await fixtureFile({ releases: FIXTURE.releases, stages: [] }) });
    expect(errors).toEqual([`roadmap ${SOURCE} has no stages`]);
  });
  it("is an error naming the file for a stage with no title or summary and an item with no name", async () => {
    const stages = {
      releases: FIXTURE.releases,
      stages: [{ title: " ", release: "alpha", items: [{ state: "done" }] }]
    };
    const { errors } = await render("::roadmap\n", { file: await fixtureFile(stages) });
    expect(errors).toEqual([
      `roadmap ${SOURCE}: stage 1 has no title`,
      `roadmap ${SOURCE}: stage 1 has no summary`,
      `roadmap ${SOURCE}: stage 1 has an item with no name`
    ]);
  });

  it("is an error naming the file for a file that is not JSON", async () => {
    const file = path.join(root, WIKI, "roadmap.json");
    await writeFile(file, "{ stages: ");
    const { errors } = await render("::roadmap\n", { file });
    expect(errors).toHaveLength(1);
    expect(errors[0]).toMatch(new RegExp(`^roadmap ${SOURCE} is not valid JSON: `));
  });

  it("warns and draws nothing on a page with no roadmap file behind it", async () => {
    const warnings: string[] = [];
    const links = {
      section: "preview" as const,
      key: "iiex",
      validSlugs: new Set<string>(),
      warnings
    };
    const { html } = await renderMarkdown("::roadmap\n", links);
    expect(html).toBe("");
    expect(warnings).toEqual(["roadmap directive on a page with no roadmap file behind it"]);
  });
});

describe("roadmap in the build", () => {
  it("reads the key's roadmap.json, links the compact chips to the Roadmap page and keeps Home's summary", async () => {
    await fixtureFile(FIXTURE);
    await writeWiki({
      "Home.md": "# Home\n\n::roadmap{compact}\n\nIron in the age of steam. More later.\n",
      "Roadmap.md": "# Roadmap\n\nWhere the mod stands.\n\n::roadmap\n"
    });
    const { warnings, errors, index } = await buildIiex();

    expect(errors).toEqual([]);
    expect(warnings.filter((w) => w.includes("roadmap"))).toEqual([]);
    expect(index.summary).toBe("Iron in the age of steam.");
    expect(html(index, "Home")).toContain('<figure class="roadmap roadmap-compact">');
    expect(html(index, "Home")).toContain('href="/current/iiex/Roadmap/#stage-2"');
    expect(html(index, "Roadmap")).toContain('<figure class="roadmap roadmap-full">');
    expect(html(index, "Roadmap")).toContain('id="stage-2"');
    // The full form's stage titles are the page's headings.
    expect(
      index.pages.find((page) => page.slug === "Roadmap")?.headings.map((h) => h.text)
    ).toEqual(["Alpha", "First fire", "The bench", "Beta", "The bench", "Cast iron"]);
  });

  // Fails if an item's page is not linked, or an item with none is.
  it("links an item to its page on the full list only where it names one", async () => {
    const [first, ...rest] = FIXTURE.stages;
    const items = [{ name: "Charcoal pit", state: "done", page: "pit" }, { name: "Bloomery", state: "done" }];
    await fixtureFile({ ...FIXTURE, stages: [{ ...first, items }, ...rest] });
    await writeWiki({
      "Home.md": "# Home\n\nIron in the age of steam.\n",
      "Roadmap.md": "# Roadmap\n\n::roadmap\n",
      "pit.md": "---\ntitle: Pit\n---\n\nA pit.\n"
    });
    const { errors, index } = await buildIiex();

    expect(errors).toEqual([]);
    const names = [...html(index, "Roadmap").matchAll(/<span class="roadmap-item-name">(.*?)<\/span>/g)].map((match) => match[1]);
    expect(names.slice(0, 2)).toEqual(['<a href="/current/iiex/pit/">Charcoal pit</a>', "Bloomery"]);
  });

  it("warns once and draws no figure when the key has no roadmap.json", async () => {
    await writeWiki({
      "Home.md": "# Home\n\n::roadmap{compact}\n\nIron in the age of steam.\n",
      "Roadmap.md": "# Roadmap\n\n::roadmap\n"
    });
    const { warnings, errors, index } = await buildIiex();

    expect(errors).toEqual([]);
    expect(warnings.filter((w) => w.includes("roadmap"))).toEqual([
      `no roadmap file at ${SOURCE}: the roadmap directive draws nothing`
    ]);
    expect(html(index, "Home")).not.toContain("<figure");
    expect(html(index, "Roadmap")).not.toContain("<figure");
  });

  it("fails the build, naming the file, on an unknown state", async () => {
    const stages = structuredClone(FIXTURE);
    (stages.stages[0]?.items[0] as { state: string }).state = "Done";
    await fixtureFile(stages);
    await writeWiki({ "Home.md": "# Home\n\n::roadmap{compact}\n\nIron.\n" });
    const { errors } = await buildIiex();

    expect(errors).toEqual([
      `roadmap ${SOURCE}: stage 1 "First fire", item "Charcoal pit" has unknown state "Done" (done, progress or planned)`
    ]);
  });
});

describe("roadmap by release", () => {
  function names(html: string, pattern: RegExp): string[] {
    return [...html.matchAll(pattern)].map((match) => match[1] ?? "");
  }

  // Fails if the releases are not drawn in the file's order, a release loses its line, or a release's
  // stages leave playthrough order.
  it("groups the stages under their releases in the file's order, each with its line", async () => {
    const file = await fixtureFile({
      ...FIXTURE,
      releases: [...FIXTURE.releases].reverse()
    });
    const { html } = await render("::roadmap\n", { file });
    expect(names(html, /<h2 id="[^"]*">([^<]+)</g)).toEqual(["Beta", "Alpha"]);
    expect(names(html, /roadmap-release-line">([^<]+)</g)).toEqual([
      "The rest of the shop.",
      "The first fires."
    ]);
    const beta = html.slice(html.indexOf('id="release-beta"'), html.indexOf('id="release-alpha"'));
    expect(names(beta, /<h3 id="[^"]*">([^<]+)</g)).toEqual(["The bench", "Cast iron"]);
  });

  // Fails if a stage with items in two releases is drawn once, shows all its items under both, repeats
  // an anchor, or is marked Now twice.
  it("shows a stage under each release it ships in, with that release's items only", async () => {
    const file = await fixtureFile(FIXTURE);
    const { html } = await render("::roadmap\n", { file });
    const alpha = html.slice(html.indexOf('id="release-alpha"'), html.indexOf('id="release-beta"'));
    const beta = html.slice(html.indexOf('id="release-beta"'));
    expect(names(alpha, /<h3 id="[^"]*">([^<]+)</g)).toEqual(["First fire", "The bench"]);
    expect(names(beta, /<h3 id="[^"]*">([^<]+)</g)).toEqual(["The bench", "Cast iron"]);
    expect(alpha).not.toContain("Files");
    expect(beta).toContain("Files");
    expect(beta).not.toContain("Workbench");
    expect(names(html, /<li class="roadmap-stage [^"]*" id="([^"]+)"/g)).toEqual([
      "stage-1",
      "stage-2",
      "stage-2-beta",
      "stage-3"
    ]);
    expect(html.match(/<p class="roadmap-now">/g)).toHaveLength(1);
    expect(beta.indexOf("roadmap-now")).toBeGreaterThan(-1);
    expect(alpha).not.toContain("roadmap-now");
  });

  // Fails if a stage's number is its place under the release rather than its place in the file, so a
  // split stage changes number or the next stage repeats one, or if Now lands on a later stage than the
  // earliest one with work left, or on both shares of a split stage.
  it("numbers each stage once, keeps a split stage's number, and marks Now on the earliest unfinished stage", async () => {
    const releases = [
      { id: "alpha", title: "Alpha", line: "A." },
      { id: "alpha2", title: "Alpha 2", line: "B." }
    ];
    const done = (name: string, release?: string) => ({ name, state: "done", release });
    const stages = [
      { title: "One", summary: "s", release: "alpha", items: [done("a")] },
      {
        title: "Two",
        summary: "s",
        release: "alpha2",
        items: [done("b", "alpha"), { name: "c", state: "progress" }, { name: "d", state: "planned" }]
      },
      { title: "Three", summary: "s", release: "alpha", items: [done("e")] },
      { title: "Four", summary: "s", release: "alpha2", items: [{ name: "f", state: "planned" }] }
    ];
    const { html } = await render("::roadmap\n", { file: await fixtureFile({ releases, stages }) });
    const alpha = html.slice(html.indexOf('id="release-alpha"'), html.indexOf('id="release-alpha2"'));
    const alpha2 = html.slice(html.indexOf('id="release-alpha2"'));
    const markers = (part: string) => names(part, /roadmap-marker" aria-hidden="true">(\d+)</g);
    expect(markers(alpha)).toEqual(["1", "2", "3"]);
    expect(markers(alpha2)).toEqual(["2", "4"]);
    expect(html.match(/<p class="roadmap-now">/g)).toHaveLength(1);
    expect(alpha).not.toContain("roadmap-now");
    expect(alpha2.indexOf("roadmap-now")).toBeLessThan(alpha2.indexOf(">Four<"));
    expect(alpha2.indexOf("roadmap-now")).toBeGreaterThan(alpha2.indexOf(">Two<"));
  });

  it("draws a release that holds no stage as its heading and line", async () => {
    const releases = [...FIXTURE.releases, { id: "full", title: "Full release", line: "Fixes." }];
    const { html, errors } = await render("::roadmap\n", {
      file: await fixtureFile({ ...FIXTURE, releases })
    });
    expect(errors).toEqual([]);
    expect(html).toMatch(/id="release-full"><h2 id="full-release">Full release<[^]*<p class="roadmap-release-line">Fixes\.<\/p><\/section>/);
  });

  // Fails if a stage or an item naming a release outside the list, or a stage naming none, is accepted.
  it("is an error naming the file for an unknown or missing release", async () => {
    const stages = structuredClone(FIXTURE);
    (stages.stages[0] as { release: string }).release = "gamma";
    (stages.stages[1]?.items[0] as { release?: string }).release = "delta";
    delete (stages.stages[2] as { release?: string }).release;
    const { html, errors } = await render("::roadmap\n", { file: await fixtureFile(stages) });
    expect(errors).toEqual([
      `roadmap ${SOURCE}: stage 1 "First fire" has unknown release "gamma" (alpha, beta)`,
      `roadmap ${SOURCE}: stage 2 "The bench", item "Workbench" has unknown release "delta" (alpha, beta)`,
      `roadmap ${SOURCE}: stage 3 "Cast iron" has no release (alpha, beta)`
    ]);
    expect(html).not.toContain("<figure");
  });

  it("is an error for a file with no releases, or a release repeated or left blank", async () => {
    const none = await render("::roadmap\n", { file: await fixtureFile({ stages: FIXTURE.stages }) });
    expect(none.errors).toEqual([`roadmap ${SOURCE} has no releases`]);
    const releases = [
      { id: "alpha", title: "Alpha", line: "One." },
      { id: "alpha", title: " ", line: "" }
    ];
    const bad = await render("::roadmap\n", { file: await fixtureFile({ ...FIXTURE, releases }) });
    expect(bad.errors).toEqual([
      `roadmap ${SOURCE}: release 2 "alpha" repeats an id`,
      `roadmap ${SOURCE}: release 2 "alpha" has no title`,
      `roadmap ${SOURCE}: release 2 "alpha" has no line`,
      `roadmap ${SOURCE}: stage 2 "The bench", item "Files" has unknown release "beta" (alpha)`,
      `roadmap ${SOURCE}: stage 3 "Cast iron" has unknown release "beta" (alpha)`
    ]);
  });
});

describe("roadmap item pages", () => {
  function roadmapOf(pages: Record<string, string | undefined>, release = "alpha"): Roadmap {
    const errors: string[] = [];
    const parsed = parseRoadmap(
      JSON.stringify({
        releases: FIXTURE.releases,
        stages: [
          {
            title: "The shop",
            summary: "Machines.",
            release,
            items: Object.entries(pages).map(([name, page]) => ({ name, state: "planned", page }))
          }
        ]
      }),
      SOURCE,
      errors
    );
    expect(errors).toEqual([]);
    return parsed as Roadmap;
  }

  // Fails if an alpha item's page on the Coming next side goes unreported, or a beta item's is reported.
  it("is an error for an alpha item whose page is on the Coming next side only", () => {
    const errors: string[] = [];
    checkRoadmapPages(
      roadmapOf({ Lathe: "machines/lathe", Planer: "blocks/forming/planer" }),
      SOURCE,
      new Set(["machines/lathe"]),
      new Set(["blocks/forming/planer"]),
      errors
    );
    expect(errors).toEqual([
      `roadmap ${SOURCE}: stage 1 "The shop", item "Planer" is alpha but its page "blocks/forming/planer" is on the Coming next side`
    ]);
    const later: string[] = [];
    checkRoadmapPages(
      roadmapOf({ Planer: "blocks/forming/planer" }, "beta"),
      SOURCE,
      new Set(),
      new Set(["blocks/forming/planer"]),
      later
    );
    expect(later).toEqual([]);
  });

  // Fails if a page that no side answers is accepted, or an item with no page is reported.
  it("is an error for a page that neither side answers, and not for an item with no page", () => {
    const errors: string[] = [];
    checkRoadmapPages(
      roadmapOf({ Gone: "machines/gone", Plain: undefined }),
      SOURCE,
      new Set(["machines/lathe"]),
      new Set(),
      errors
    );
    expect(errors).toEqual([
      `roadmap ${SOURCE}: stage 1 "The shop", item "Gone" names page "machines/gone", which no page answers`
    ]);
  });

  // Fails if the build does not run the page check over the key's current and Coming next indexes.
  it("fails the build for an alpha item whose page only the Coming next side has", async () => {
    await mkdir(path.join(root, "wiki/pages/iiex/_generated"), { recursive: true });
    await writeFile(
      path.join(root, "wiki/pages/iiex/_generated/releases.json"),
      JSON.stringify({ later: [] })
    );
    await mkdir(path.join(root, "wiki/pages/iiex-later"), { recursive: true });
    await writeFile(path.join(root, "wiki/pages/iiex-later/Home.md"), "# Coming next\n\nLater.\n");
    await writeFile(path.join(root, "wiki/pages/iiex-later/Planer.md"), "# Planer\n\nA planer.\n");
    const stages = structuredClone(FIXTURE);
    (stages.stages[0]?.items[0] as { page?: string }).page = "Planer";
    (stages.stages[2]?.items[0] as { page?: string }).page = "Planer";
    await fixtureFile(stages);
    await writeWiki({ "Home.md": "# Home\n\nIron.\n", "Roadmap.md": "# Roadmap\n\n::roadmap\n" });
    const { errors } = await buildIiex();
    expect(errors.filter((error) => error.includes("roadmap"))).toEqual([
      `roadmap wiki/pages/iiex/roadmap.json: stage 1 "First fire", item "Charcoal pit" is alpha but its page "Planer" is on the Coming next side`
    ]);
  });
});
