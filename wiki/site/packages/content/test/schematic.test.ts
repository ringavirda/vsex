import { describe, expect, it, beforeEach, afterEach } from "vitest";
import { mkdir, mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { renderMarkdown } from "../src/markdown.js";
import { resetSchematicCacheForTest, type LegendRow, type SchematicOptions } from "../src/schematic.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");
const fixtureWorkspace = path.resolve(here, "fixtures/schematic-workspace");

const links = { section: "preview" as const, key: "iiex", validSlugs: new Set<string>(), warnings: [] as string[] };

let publicDir: string;
let stubLog: string;
let schematic: SchematicOptions;

async function calls(): Promise<string[]> {
  return (await readFile(stubLog, "utf8")).trim().split("\n").filter(Boolean);
}

beforeEach(async () => {
  resetSchematicCacheForTest();
  publicDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-schematics-"));
  stubLog = path.join(publicDir, "calls.log");
  await writeFile(stubLog, "");
  process.env["STUB_LOG"] = stubLog;
  schematic = { workspaceRoot: fixtureWorkspace, publicDir, shapesCommand: stub, warnings: links.warnings };
});

afterEach(async () => {
  delete process.env["STUB_LOG"];
  delete process.env["STUB_LAYERS"];
  delete process.env["STUB_WARNINGS"];
  delete process.env["STUB_FAIL"];
  delete process.env["STUB_SAME_PLANS"];
  delete process.env["STUB_FRONT"];
  delete process.env["STUB_NO_DISPLAY"];
  delete process.env["STUB_PLAN_NUMBERS"];
  delete process.env["STUB_BASE"];
  await rm(publicDir, { recursive: true, force: true });
});

describe("schematicDirective", () => {
  // Fails if a figure image carries no width and height, or not its file's own.
  it("gives the iso drawing and every plan the size its file declares", async () => {
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan,iso" title="Fixture furnace"}\n',
      links,
      schematic
    );

    expect(html).toMatch(/thing-iso\.[0-9a-f]{8}\.png" alt="Fixture furnace, cutaway" width="640" height="480"/);
    expect(html).toMatch(/thing-plan-y0\.[0-9a-f]{8}\.svg" alt="Fixture furnace, course 1" width="272" height="302"/);
    expect(html.match(/ width="272" height="302"/g)).toHaveLength(3);
  });

  it("renders a figure with the iso image first, one image per plan layer, and the legend table", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan,iso" title="Fixture furnace"}\n',
      links,
      schematic
    );

    expect(html).toContain('<figure class="schematic">');
    expect(html).toContain('src="/schematics/');
    // Each image name carries its own content hash, not the bare view name.
    expect(html).toMatch(/thing-iso\.[0-9a-f]{8}\.png/);
    expect(html).toMatch(/thing-plan-y0\.[0-9a-f]{8}\.svg/);
    expect(html).toMatch(/thing-plan-y1\.[0-9a-f]{8}\.svg/);
    expect(html).toMatch(/thing-plan-y2\.[0-9a-f]{8}\.svg/);
    // The iso comes before every plan grid, not after them.
    expect(html.search(/thing-iso\.[0-9a-f]{8}\.png/)).toBeLessThan(html.search(/thing-plan-y0\.[0-9a-f]{8}\.svg/));
    // One <img> per file in the manifest: iso plus three layers, not just the first.
    expect((html.match(/<img/g) ?? []).length).toBe(4);
    // Every image is named by the page's own title and the layer it draws,
    // never by the variant code.
    expect(html).toMatch(/thing-plan-y0\.[0-9a-f]{8}\.svg" alt="Fixture furnace, course 1"/);
    expect(html).toMatch(/thing-plan-y2\.[0-9a-f]{8}\.svg" alt="Fixture furnace, course 3"/);
    expect(html).toMatch(/thing-iso\.[0-9a-f]{8}\.png" alt="Fixture furnace, cutaway"/);
    expect(html).not.toContain("iiex:thing-n schematic");
    expect(html).toContain('<table class="schematic-legend">');
    expect(html).toContain("<th>Name</th><th>Matches</th>");
    expect(html).toContain('<code class="schematic-matches">game:cobble</code>');
    // The colour is the swatch alone; the hex string is not read out.
    expect(html).toContain('style="background:#111111"');
    expect(html).not.toContain(">#111111<");
  });

  it("says where the drawing is seen from and which way the front faces", async () => {
    links.warnings.length = 0;
    process.env["STUB_FRONT"] = "south";
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan,iso" title="Fixture furnace"}\n',
      links,
      schematic
    );

    expect(html).toContain(
      "<figcaption>Seen from the south-east; the front faces south; north is up in the plans.</figcaption>"
    );
  });

  it("leaves the facing out of the caption for a layout that records none", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(html).toContain("<figcaption>Seen from the south-east; north is up in the plans.</figcaption>");
  });

  it("shows a run of layers drawn alike once, saying which layers it stands for", async () => {
    links.warnings.length = 0;
    process.env["STUB_SAME_PLANS"] = "1";
    process.env["STUB_LAYERS"] = "4";

    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan,iso" title="Fixture furnace"}\n',
      links,
      schematic
    );

    // The iso and one plan for the four identical courses.
    expect((html.match(/<img/g) ?? []).length).toBe(2);
    expect(html).toContain('<span class="schematic-plan-label">Courses 1 to 4, all alike</span>');
    expect(html).toContain('alt="Fixture furnace, courses 1 to 4"');
  });

  it("shows only the layers a page asks for", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan" layers="1-2" title="Fixture furnace"}\n',
      links,
      schematic
    );

    expect(html).not.toMatch(/thing-plan-y0\./);
    expect(html).toMatch(/thing-plan-y1\./);
    expect(html).toMatch(/thing-plan-y2\./);
  });

  it("words the legend and the caption as the page does, with no code", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan" names="1=refractory brick" caption="The walls."}\n',
      links,
      schematic
    );

    expect(html).toContain("<figcaption>The walls.</figcaption>");
    expect(html).toContain("<td>refractory brick</td>");
    expect(html).not.toContain("Matches");
  });

  async function plansOf(html: string): Promise<string[]> {
    const srcs = [...html.matchAll(/src="\/schematics\/([^"]+\.svg)"/g)].map((match) => match[1] ?? "");
    return Promise.all(srcs.map((src) => readFile(path.join(publicDir, src), "utf8")));
  }

  // Fails when rows worded alike stay apart, when the numbers keep the tool's gaps, or when an optional cell keeps
  // its number and colour.
  it("merges rows worded alike, numbers them from 1 and draws an open cell blank", async () => {
    process.env["STUB_PLAN_NUMBERS"] = "[[1,2,3]]";
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan" names="1=brick; 3=brick"}\n',
      links,
      schematic
    );

    expect(html.match(/<tr><td>/g)).toHaveLength(1);
    expect(html).toContain('<tr><td>1</td><td><span class="schematic-swatch" style="background:#111111">');
    const [plan] = await plansOf(html);
    expect([...(plan ?? "").matchAll(/class="number"[^>]*>(\d+)</g)].map((match) => match[1])).toEqual(["1", "1"]);
    expect([...(plan ?? "").matchAll(/<rect class="cell"[^>]*fill="([^"]*)"/g)].map((match) => match[1])).toEqual([
      "#111111",
      "none",
      "#111111"
    ]);
  });

  // Fails when a row the page words differently keeps the tool's number, 3, instead of the next one.
  it("closes the gap an open cell leaves in the numbering", async () => {
    process.env["STUB_PLAN_NUMBERS"] = "[[1,2,3]]";
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan" names="1=brick; 3=plate"}\n',
      links,
      schematic
    );

    expect([...html.matchAll(/<tr><td>(\d+)<\/td>/g)].map((match) => match[1])).toEqual(["1", "2"]);
  });

  // Fails when a course is counted from layer 0 or from the first plan shown, or the plan keeps the tool's caption.
  it("captions each plan with its course counted from the build's lowest layer", async () => {
    process.env["STUB_BASE"] = "-1";
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan" layers="0-1" title="Fixture furnace"}\n',
      links,
      schematic
    );

    expect(html).toContain('alt="Fixture furnace, course 2"');
    expect((await plansOf(html)).map((svg) => /<text>([^<]*)<\/text>/.exec(svg)?.[1])).toEqual([
      "Course 2",
      "Course 3"
    ]);
  });

  // Fails when a one-course plan under the page's own caption keeps the tool's compass letter or a course number,
  // or a taller build or an uncaptioned figure loses them.
  it("words a one-course plan the page captions by where the reader stands", async () => {
    // The angle keeps each build's drawing apart on disk.
    const plan = async (layers: string, angle: number, caption: string): Promise<string> => {
      resetSchematicCacheForTest();
      process.env["STUB_LAYERS"] = layers;
      const { html } = await renderMarkdown(`::schematic{code="iiex:thing-n" views="plan" angle="${angle}"${caption}}\n`, links, schematic);
      return (await plansOf(html))[0] ?? "";
    };

    const flat = await plan("1", 0, ' caption="The pit."');
    expect(flat).toContain(">far side</text>");
    expect(flat).toContain("<text>From above</text>");
    for (const svg of [await plan("2", 90, ' caption="The pit."'), await plan("1", 180, "")]) {
      expect(svg).toContain(">north</text>");
      expect(svg).toContain("<text>Course 1</text>");
    }
  });

  // Fails when a run keeps one course's caption inside its picture.
  it("leaves the caption inside a run's picture to the label under it", async () => {
    process.env["STUB_SAME_PLANS"] = "1";
    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan"}\n', links, schematic);

    expect((await plansOf(html))[0]).toContain("<text></text>");
  });

  it("refuses a figure whose names miss a number the plans show, or whose layers name no plan", async () => {
    for (const attribute of ['names="99=nothing"', 'layers="40"', 'layers="top"']) {
      const errors: string[] = [];
      const { html } = await renderMarkdown(`::schematic{code="iiex:thing-n" views="plan" ${attribute}}\n`, links, {
        ...schematic,
        errors
      });
      expect(errors).toHaveLength(1);
      expect(html).not.toContain("<figure");
    }
  });

  it("keys the legend by its colour where the tool numbers no plan cell", async () => {
    links.warnings.length = 0;
    process.env["STUB_NO_DISPLAY"] = "1";
    try {
      const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

      expect(html).toContain('<table class="schematic-legend"><thead><tr><th>Colour</th>');
      expect(html).not.toContain("<th>#</th>");
    } finally {
      delete process.env["STUB_NO_DISPLAY"];
  delete process.env["STUB_PLAN_NUMBERS"];
  delete process.env["STUB_BASE"];
    }
  });

  it("carries the number the tool prints in the cells when it prints one", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(html).toContain('<table class="schematic-legend"><thead><tr><th>#</th><th>Colour</th>');
  });

  it("names a legend row through the namer the key supplies", async () => {
    links.warnings.length = 0;
    const named = {
      ...schematic,
      legendName: (row: LegendRow): string => `<a href="/x/">${row.selector}!</a>`
    };
    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, named);

    expect(html).toContain('<td><a href="/x/">game:cobble!</a></td>');
  });

  it("invokes the CLI's schematic subcommand with the file, --out and --views", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    const [invocation] = await calls();
    expect(invocation).toBeDefined();
    const args = invocation?.split(" ") ?? [];
    expect(args[0]).toBe("schematic");
    expect(args).toContain("--out");
    expect(args).toContain("--views");
  });

  it("warns and prints nothing when no blocktype matches", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown('::schematic{code="nope:thing-n" views="plan,iso"}\n', links, schematic);

    expect(html.trim()).toBe("");
    expect(links.warnings.some((w) => w.includes("nope:thing-n"))).toBe(true);
  });

  // Fails if a refused directive reaches the page as its source text, or the error sink is not told the page and the
  // directive.
  it("reports an error naming the page and the directive when the run requires pictures", async () => {
    const errors: string[] = [];
    const { html } = await renderMarkdown('::schematic{code="nope:thing-n"}\n', links, { ...schematic, errors });

    expect(html).not.toContain("nope:thing-n");
    expect(errors).toEqual([
      'preview/iiex: page: ::schematic{code="nope:thing-n"}: no blocktype found for schematic code "nope:thing-n"'
    ]);
  });

  it("picks the file named after the variant when several share one code field", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:furnace-blastcore-tier1-n" views="plan,iso"}\n',
      links,
      schematic
    );

    expect(html).toMatch(/blastcore-iso\.[0-9a-f]{8}\.png/);
    expect(html).not.toContain("cruciblecore");
    expect(links.warnings).toEqual([]);
  });

  // Fails when the file whose name merely begins the code is taken before the one that has the variant.
  it("picks the file that has the code as a variant over one named like its start", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(
      '::schematic{code="iiex:energy-wheel-large-n" views="plan,iso"}\n',
      links,
      schematic
    );

    expect(html).toMatch(/wheellarge-iso\.[0-9a-f]{8}\.png/);
    expect(links.warnings).toEqual([]);
  });

  // Fails when a code that no file has falls back to any file of the family.
  it("refuses a code that several files share and none has", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:energy-nothing-n" views="plan,iso"}\n', links, schematic);

    expect(links.warnings.join("\n")).toContain('no blocktype found for schematic code "iiex:energy-nothing-n"');
  });

  it("renders the tool once for two pages naming the same code", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(await calls()).toHaveLength(1);
  });

  it("names an image after its own content hash, unchanged and un-rerendered on a second run", async () => {
    links.warnings.length = 0;
    const { html: first } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan,iso"}\n',
      links,
      schematic
    );
    const match = first.match(/thing-iso\.([0-9a-f]{8})\.png/);
    expect(match).not.toBeNull();

    resetSchematicCacheForTest();
    const { html: second } = await renderMarkdown(
      '::schematic{code="iiex:thing-n" views="plan,iso"}\n',
      links,
      schematic
    );

    expect(second).toContain(`thing-iso.${match?.[1]}.png`);
    expect(await calls()).toHaveLength(1);
  });

  it("reuses a rendered figure already on disk, independent of the in-process cache", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);
    // A later `pnpm content` run starts with an empty in-process cache; the
    // manifest already on disk is what stops the second invocation.
    resetSchematicCacheForTest();
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(await calls()).toHaveLength(1);
  });

  it("renders again over a manifest on disk whose files were never published", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);
    const hashDir = (await readdir(publicDir, { withFileTypes: true })).find((entry) => entry.isDirectory());
    const folder = path.join(publicDir, hashDir?.name ?? "");
    const manifestPath = path.join(folder, (await readdir(folder)).find((name) => name.endsWith(".json")) ?? "");
    const manifest = JSON.parse(await readFile(manifestPath, "utf8")) as { published?: string[] };
    delete manifest.published;
    await writeFile(manifestPath, JSON.stringify(manifest));

    resetSchematicCacheForTest();
    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(html).toContain("thing-iso.");
    expect(await calls()).toHaveLength(2);
  });

  it("renders again when the angle differs, and passes it to the tool", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso" angle="0"}\n', links, schematic);
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso" angle="45"}\n', links, schematic);

    const invocations = await calls();
    expect(invocations).toHaveLength(2);
    expect(invocations[0]).toContain("--angle 0");
    expect(invocations[1]).toContain("--angle 45");
  });

  it("renders again when the views differ, and passes them to the tool", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan"}\n', links, schematic);

    const invocations = await calls();
    expect(invocations).toHaveLength(2);
    expect(invocations[0]).toContain("--views plan,iso");
    expect(invocations[1]).toContain("--views plan");
  });

  it("renders once for two codes that resolve to one blocktype file", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);
    await renderMarkdown('::schematic{code="iiex:thing" views="plan,iso"}\n', links, schematic);

    expect(await calls()).toHaveLength(1);
  });

  it("renders again when the blocktype's own content changes, same code and angle", async () => {
    links.warnings.length = 0;
    const workspace = await mkdtemp(path.join(os.tmpdir(), "exwiki-schematic-content-"));
    const blocktypes = path.join(workspace, "mods/iiex/tests/goldens/iiex/blocktypes");
    await mkdir(blocktypes, { recursive: true });
    const file = path.join(blocktypes, "thing.json");
    await writeFile(file, JSON.stringify({ code: "thing", shape: { base: "a" } }));
    const local = { ...schematic, workspaceRoot: workspace };

    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, local);
    await writeFile(file, JSON.stringify({ code: "thing", shape: { base: "b" } }));
    await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, local);

    expect(await calls()).toHaveLength(2);
    await rm(workspace, { recursive: true, force: true });
  });

  it("finds a blocktype under the mod's shipped assets when there is no golden", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(
      '::schematic{code="smex:door-n" views="plan,iso"}\n',
      links,
      schematic
    );

    expect(html).toContain('<figure class="schematic">');
    expect(links.warnings).toEqual([]);
  });

  it("finds exlib's filler in the framework's test goldens", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="exlib:structurefiller" views="plan,iso"}\n', links, schematic);

    const [invocation] = await calls();
    expect(invocation?.split(" ")[1]).toBe(
      path.join(
        fixtureWorkspace,
        "lib/tests/ExpandedLib.Tests/Data/goldens/exlib/blocktypes/structurefiller.json"
      )
    );
    expect(links.warnings).toEqual([]);
  });

  it("prefers the mod's golden over a shipped blocktype of the same code", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{code="iiex:twofold-n" views="plan,iso"}\n', links, schematic);

    const [invocation] = await calls();
    expect(invocation?.split(" ")[1]).toBe(
      path.join(fixtureWorkspace, "mods/iiex/tests/Data/goldens/iiex/blocktypes/twofold.json")
    );
    expect(links.warnings).toEqual([]);
  });

  it("surfaces the tool's own manifest warnings instead of reporting a complete figure", async () => {
    links.warnings.length = 0;
    process.env["STUB_WARNINGS"] = JSON.stringify(["unresolved selectors: ['iiex:thing-missing-*']"]);

    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(html).toContain('<figure class="schematic">');
    expect(links.warnings.some((w) => w.includes("unresolved selectors"))).toBe(true);
  });

  it("prints nothing and warns when the tool fails", async () => {
    links.warnings.length = 0;
    process.env["STUB_FAIL"] = "1";

    const { html } = await renderMarkdown('::schematic{code="iiex:thing-n" views="plan,iso"}\n', links, schematic);

    expect(html.trim()).toBe("");
    expect(links.warnings.some((w) => w.includes("iiex:thing-n"))).toBe(true);
  });
});

describe("schematicDirective with a planned layout", () => {
  let workspace: string;
  let layoutFile: string;
  let copyFile: string;
  let local: SchematicOptions;

  beforeEach(async () => {
    workspace = await mkdtemp(path.join(os.tmpdir(), "exwiki-schematic-layout-"));
    const folder = path.join(workspace, "wiki/drawings/layouts/forming");
    await mkdir(folder, { recursive: true });
    await mkdir(path.join(workspace, "wiki/drawings/forming"), {
      recursive: true
    });
    layoutFile = path.join(folder, "mill.json");
    copyFile = path.join(workspace, "wiki/drawings/forming/mill.json");
    await writeFile(
      layoutFile,
      JSON.stringify({
        schema: "layout-recap/1",
        planned: { copy: { path: "wiki/drawings/forming/mill.json" } }
      })
    );
    await writeFile(copyFile, JSON.stringify({ elements: [] }));
    local = { ...schematic, workspaceRoot: workspace, gameInstall: "/games/1.22.7" };
  });

  afterEach(async () => {
    await rm(workspace, { recursive: true, force: true });
  });

  const directive = '::schematic{layout="forming/mill" views="plan,iso" title="Mill"}\n';

  it("draws the planned file per layer and writes its glyphs as the legend", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown(directive, links, local);

    expect(html).toMatch(/mill-plan-y0\.[0-9a-f]{8}\.svg/);
    expect(html).toMatch(/mill-plan-y2\.[0-9a-f]{8}\.svg/);
    expect(html).toMatch(/mill-iso\.[0-9a-f]{8}\.png/);
    expect(html).toContain("<th>Glyph</th>");
    expect(html).toContain("<td>cell with boxes</td>");
    expect(html).not.toContain("<th>Colour</th>");
    expect(links.warnings).toEqual([]);
  });

  // Fails if a mod's layout file of the same name is looked up.
  it("hands the tool the planned file and the game install", async () => {
    links.warnings.length = 0;
    const shipped = path.join(workspace, "mods/iiex/assets/iiex/layouts/forming");
    await mkdir(shipped, { recursive: true });
    await writeFile(path.join(shipped, "mill.json"), JSON.stringify({ schema: 1, cells: [] }));
    await renderMarkdown(directive, links, local);

    const args = (await calls())[0]?.split(" ") ?? [];
    expect(args[1]).toBe(layoutFile);
    expect(args.slice(args.indexOf("--game"), args.indexOf("--game") + 2)).toEqual(["--game", "/games/1.22.7"]);
  });

  it("warns and prints nothing when the planned file is missing", async () => {
    links.warnings.length = 0;
    const { html } = await renderMarkdown('::schematic{layout="forming/none"}\n', links, local);

    expect(links.warnings.some((w) => w.includes('no planned layout found for schematic layout "forming/none"'))).toBe(
      true
    );
    expect(html.trim()).toBe("");
    expect(await calls()).toHaveLength(0);
  });

  it("refuses a layout name that climbs out of the planned folder", async () => {
    links.warnings.length = 0;
    await renderMarkdown('::schematic{layout="../layouts/forming/mill"}\n', links, local);

    expect(links.warnings.some((w) => w.includes("no planned layout found"))).toBe(true);
    expect(await calls()).toHaveLength(0);
  });

  it("renders again when the planned file changes", async () => {
    links.warnings.length = 0;
    await renderMarkdown(directive, links, local);
    await writeFile(
      layoutFile,
      JSON.stringify({
        planned: {
          copy: { path: "wiki/drawings/forming/mill.json" },
          note: "re-measured"
        }
      })
    );
    await renderMarkdown(directive, links, local);

    expect(await calls()).toHaveLength(2);
  });

  it("renders again when the copy it names is redrawn", async () => {
    links.warnings.length = 0;
    await renderMarkdown(directive, links, local);
    await writeFile(copyFile, JSON.stringify({ elements: [{ name: "redrawn" }] }));
    await renderMarkdown(directive, links, local);

    expect(await calls()).toHaveLength(2);
  });

  it("renders once for an unchanged planned file and copy", async () => {
    links.warnings.length = 0;
    await renderMarkdown(directive, links, local);
    await renderMarkdown(directive, links, local);

    expect(await calls()).toHaveLength(1);
  });
});
