import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import sharp from "sharp";
import { build } from "../src/build.js";
import { byproductsOf, isBuilt, kindLabel, makesRows, readFront, staticShapes, stageNames, stepsOfMachine, takeBlocks } from "../src/kinds/machine.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { AllowedPage } from "../src/pageCheck.js";
import type { PageIndex } from "../src/pages.js";
import type { RouteStep } from "../src/routes.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;

const TABLE = `---
kinds:
  machines:
    - group: Power
      pages:
        - slug: engines
          blocks: ["iiex:beamengine-*"]
        - slug: pump
          blocks: ["iiex:fluidpump-*"]
        - slug: furnace
          blocks: ["iiex:furnacecore-*"]
  stations:
    - group: Mills
      pages:
        - slug: mill
          blocks: ["iiex:handmill-*"]
  parts:
    - group: Parts
      pages:
        - slug: gear
          blocks: ["iiex:gear-*"]
        - slug: fastening
          states:
            rivet: ["iiex:rivet-*"]
            fastener: ["iiex:fastener-*"]
        - slug: canal
          blocks: ["iiex:canalbend*"]
        - slug: tackle
          blocks: ["iiex:pattern-*", "iiex:diagram-*"]
---
`;

const ROUTES = JSON.stringify({
  steps: [
    {
      id: "rivet-from-gear",
      makes: { code: "iiex:rivet-iron-round", count: 4 },
      takes: [
        { code: "iiex:gear-iron", count: 1 },
        { code: "iiex:pattern-plate", count: 1, kept: true }
      ],
      mode: "machine",
      station: "iiex:handmill-stone",
      work: [{ tool: "game:wrench-iron", seconds: 6 }],
      heat: 900
    }
  ]
});

const HAND = `---
stages:
  beamengine: [Bed and beam, Rod]
numbers:
  - label: Rated flow
    value: BeamFlow
    unit: L/s
---

Turns a shaft from steam.

:::run
1. **Light.** Open the valve.

   > Valve
   >
   > Starved for air
:::
`;

const step = (id: string, makes: string, count: number, station?: string): object => ({
  id,
  makes: { code: makes, count: 1 },
  takes: [{ code: "iiex:gear-iron", count }],
  mode: "hand",
  ...(station === undefined ? {} : { station })
});

const WAYS = JSON.stringify({
  steps: [
    step("mill-by-hand", "iiex:handmill-stone", 2),
    step("mill-at-mill", "iiex:handmill-stone", 3, "iiex:handmill-*"),
    step("sheet-ground", "game:sheet-iron", 4, "iiex:handmill-*"),
    step("sheet-rolled", "game:sheet-iron", 5, "iiex:handmill-*")
  ]
});

const BENCH = JSON.stringify({ steps: [step("mill-at-mill", "iiex:handmill-stone", 3, "iiex:handmill-*"), step("pump-poured", "iiex:fluidpump-*", 7, "iiex:handmill-*")] });

// The recipe makes the mill facing south, the export names it facing north, and the pump is only dried.
const FACED = JSON.stringify({
  steps: [
    step("mill-at-mill", "iiex:handmill-stone-n", 3, "iiex:handmill-*"),
    { id: "pump-dried", makes: { code: "iiex:fluidpump-*", count: 1 }, takes: [{ code: "iiex:fluidpump-*", count: 1 }], mode: "hand" }
  ]
});

const SUMMED = JSON.stringify({
  steps: [
    step("engine-frame", "iiex:beamengine-*", 1),
    step("engine-other-frame", "iiex:beamengine-*", 4),
    {
      id: "engine-whole",
      makes: { code: "iiex:beamengine-*", count: 1 },
      takes: [
        { code: "game:metalplate-*", count: 13 },
        { code: "iiex:gear-iron", count: 3 },
        { code: "game:wrench-*", count: 1, kept: true }
      ],
      mode: "hand"
    }
  ]
});

const SCRAP = JSON.stringify({
  steps: [
    { ...step("turn", "iiex:gear-iron", 1, "iiex:handmill-stone"), byproducts: [{ code: "game:cuttings-iron", count: 1 }, { code: "iiex:rivet-iron-round", count: 1 }, { code: "game:slag", count: 1 }] },
    step("chips", "game:cuttings-iron", 1, "iiex:handmill-stone"),
    step("shavings", "game:cuttings-brass", 1, "iiex:handmill-stone"),
    step("scale", "game:millscale", 1, "iiex:handmill-stone")
  ]
});

// The mill in two colours, built in one stage: each frame takes 3 bricks and the stage 4.
const COLOURED = JSON.stringify({
  code: "handmill",
  variantgroups: [{ code: "colour", states: ["black", "brown"] }],
  entityBehaviors: [
    { name: "ExRightClickConstructable", properties: { stages: [{ name: "frame" }, { name: "walls", requireStacks: [{ type: "item", code: "game:claybrick-*", quantity: 4 }] }] } }
  ]
});

const COLOURS = JSON.stringify({
  steps: ["black", "brown"].flatMap((colour) => [
    { ...step(`frame-${colour}`, `iiex:handmill-${colour}`, 3, "game:bench"), takes: [{ code: `game:claybrick-${colour}`, count: 3 }] },
    { ...step(`whole-${colour}`, `iiex:handmill-${colour}`, 7), takes: [{ code: `game:claybrick-${colour}`, count: 7 }] }
  ])
});

const LOST = JSON.stringify({ steps: [step("lost-a", "game:lost", 1), step("lost-b", "game:lost", 2)] });

async function writePicture(wiki: string, name: string): Promise<void> {
  await mkdir(path.join(wiki, "images"), { recursive: true });
  await sharp({ create: { width: 8, height: 8, channels: 3, background: "#888" } }).webp().toFile(path.join(wiki, "images", `${name}.webp`));
}

interface Built {
  pages: Map<string, string>;
  errors: string[];
  warnings: string[];
}

const workspaceOf = (wiki: string): string => path.resolve(wiki, "../../..");

async function buildWith(name: string, extra: (wiki: string) => Promise<void>, allowedPages?: AllowedPage[]): Promise<Built> {
  const workspace = path.join(temp, name);
  await cp(fixtureWorkspace, workspace, { recursive: true });
  const wiki = path.join(workspace, "wiki/pages/iiex");
  await mkdir(path.join(wiki, "_generated"), { recursive: true });
  await mkdir(path.join(wiki, "machines"), { recursive: true });
  await writeFile(path.join(wiki, "_pages.md"), TABLE);
  await writeFile(path.join(wiki, "_generated/releases.json"), JSON.stringify({ later: [] }));
  await writeFile(path.join(wiki, "_generated/values.json"), JSON.stringify({ values: { BeamFlow: 24 } }));
  for (const slug of ["engines", "pump", "furnace", "mill"]) await writePicture(wiki, slug);
  await extra(wiki);
  resetRenderCacheForTest();
  const outDir = path.join(temp, `out-${name}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${name}`),
    imagesDir: path.join(temp, `images-${name}`),
    shapesCommand: stub,
    ...(allowedPages === undefined ? {} : { allowedPages })
  });
  resetRenderCacheForTest();
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  return {
    pages: new Map(index.pages.map((page) => [page.slug, page.html ?? ""])),
    errors: result.errors,
    warnings: result.warnings
  };
}

let written: Built;
let bare: Built;
let short: Built;
let unknown: Built;
let kinds: Built;
let noPicture: Built;
let noKindPicture: Built;
let strayKind: Built;
let staticShape: Built;
let ways: Built;
let lost: Built;
let bench: Built;
let faced: Built;
let summed: Built;
let marked: Built;
let scrap: Built;
let laid: Built;
let unlike: Built;
let boxed: Built;
let coloured: Built;
let checked: Built;

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-machines-"));
  checked = await buildWith(
    "checked",
    async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES);
      await writeFile(path.join(wiki, "machines/pump.md"), "Takes `iiex:gear-iron`.\n\n## Planned\n\nMore.\n");
      const older = path.join(workspaceOf(wiki), "legacy/wiki/smex/mechanics");
      await mkdir(older, { recursive: true });
      await writeFile(path.join(older, "heat.md"), "# Heat\n\nTakes `smex:gear`.\n");
    },
    [{ page: "iiex/machines/engines", since: "2026-12-23", why: "no text" }]
  );
  written = await buildWith("written", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES);
    await writeFile(path.join(wiki, "machines/engines.md"), HAND);
  });
  bare = await buildWith("bare", async (wiki) => {
    const definitions = path.join(wiki, "../../../mods/iiex/assets/iiex/blocktypes/engine");
    const beam = await readFile(path.join(definitions, "beam.json"), "utf8");
    await writeFile(path.join(definitions, "pump.json"), beam.replace("beamengine", "fluidpump"));
  });
  short = await buildWith("short", async (wiki) => {
    await writeFile(path.join(wiki, "machines/engines.md"), HAND.replace("[Bed and beam, Rod]", "[Bed and beam]"));
  });
  unknown = await buildWith("unknown", async (wiki) => {
    await writeFile(path.join(wiki, "machines/engines.md"), HAND.replace("BeamFlow", "NoSuchValue"));
  });
  const kindsHand = HAND.replace("numbers:", "pictures:\n  beamengine: [early, late]\nnumbers:");
  kinds = await buildWith("kinds", async (wiki) => {
    await writeFile(path.join(wiki, "machines/engines.md"), kindsHand);
    await writePicture(wiki, "engines-early");
    await writePicture(wiki, "engines-late");
  });
  noPicture = await buildWith("nopicture", async (wiki) => {
    await rm(path.join(wiki, "images/pump.webp"));
  });
  noKindPicture = await buildWith("nokindpicture", async (wiki) => {
    await writeFile(path.join(wiki, "machines/engines.md"), kindsHand);
    await writePicture(wiki, "engines-early");
  });
  staticShape = await buildWith("staticshape", async (wiki) => {
    await writeFile(
      path.join(wiki, "machines/engines.md"),
      'Turns a shaft.\n\n::shape{file="a/engine.json" views="iso" title="The engine"}\n\n::shape{file="a/valve.json" views="iso" anim="open" title="The valve"}\n'
    );
  });
  ways = await buildWith("ways", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), WAYS);
  });
  bench = await buildWith("bench", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), BENCH);
  });
  faced = await buildWith("faced", async (wiki) => {
    const definitions = path.join(workspaceOf(wiki), "mods/iiex/assets/iiex");
    const type = path.join(definitions, "blocktypes/mill/handmill.json");
    const recipe = path.join(definitions, "recipes/grid/handmill.json");
    await writeFile(type, (await readFile(type, "utf8")).replace("variantgroups: [", 'variantgroups: [ { code: "side", states: ["n", "s"] },').replace(/(\{ code: "side"[^}]*\},)\s*(\{ code: "material"[^}]*\},)/, "$2 $1"));
    await writeFile(recipe, (await readFile(recipe, "utf8")).replace("iiex:handmill-stone", "iiex:handmill-stone-s"));
    await writeFile(path.join(wiki, "_generated/routes.json"), FACED);
  });
  summed = await buildWith("summed", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), SUMMED);
  });
  marked = await buildWith("marked", async (wiki) => {
    const names = { "game:metalplate-*": "Refractory bricks", "iiex:gear-iron": "Refractory brick" };
    await writeFile(path.join(wiki, "_generated/routes.json"), JSON.stringify({ ...(JSON.parse(SUMMED) as object), names }));
  });
  scrap = await buildWith("scrap", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), SCRAP);
  });
  lost = await buildWith("lost", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), LOST);
  });
  laid = await buildWith("laid", async (wiki) => {
    const golden = path.join(wiki, "../../../mods/iiex/assets/iiex/blocktypes/mill/handmill.json");
    await writeFile(golden, (await readFile(golden, "utf8")).replace("{", '{ attributes: { layout: "iiex:mill" },'));
  });
  const layOut = async (wiki: string, attributes: string, layouts: Record<string, number[][]>): Promise<void> => {
    const golden = path.join(workspaceOf(wiki), "mods/iiex/assets/iiex/blocktypes/mill/handmill.json");
    await writeFile(golden, (await readFile(golden, "utf8")).replace("{", `{ ${attributes},`));
    const dir = path.join(workspaceOf(wiki), "mods/iiex/assets/iiex/layouts");
    await mkdir(dir, { recursive: true });
    for (const [name, cells] of Object.entries(layouts)) await writeFile(path.join(dir, `${name}.json`), JSON.stringify({ cells: cells.map((at) => ({ at })) }));
  };
  const long = [[0, 0, 0], [4, 1, 2]];
  boxed = await buildWith("boxed", (wiki) => layOut(wiki, 'attributes: { layout: "iiex:mill", fillerOffsets: [{ x: 1, y: 0, z: 0 }] }', { mill: long }));
  unlike = await buildWith("unlike", (wiki) =>
    layOut(wiki, 'attributesByType: { "*-stone": { layout: "iiex:mill" }, "*-wood": { layout: "iiex:low" } }', { mill: long, low: [[0, 0, 0]] })
  );
  coloured = await buildWith("coloured", async (wiki) => {
    await writeFile(path.join(workspaceOf(wiki), "mods/iiex/assets/iiex/blocktypes/mill/handmill.json"), COLOURED);
    await writeFile(path.join(wiki, "_generated/routes.json"), COLOURS);
  });
  strayKind = await buildWith("straykind", async (wiki) => {
    await writeFile(path.join(wiki, "machines/engines.md"), HAND.replace("numbers:", "pictures:\n  nothing: [early]\nnumbers:"));
    await writePicture(wiki, "engines-early");
  });
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

const page = (built: Built, slug: string): string => built.pages.get(slug) ?? "";

describe("a machine page", () => {
  it("builds clean", () => {
    expect(written.errors).toEqual([]);
  });

  // Fails if the total is not the sum of the golden's stages: 4 + 6 plates and 2 gears.
  it("adds up the golden's stages", () => {
    const html = page(written, "machines/engines");
    expect(html).toMatch(/<p class="recipe-total">Needs: 10 Plate /);
    expect(html).toMatch(/, 2 <a[^>]*>Gear/);
  });

  // Fails if a stage card loses its writer's name, its number or its tool.
  it("names each built stage and its tool", () => {
    const html = page(written, "machines/engines");
    expect(html).toContain("<b>1. Bed and beam</b>");
    expect(html).toContain("<b>2. Rod</b>");
    expect(html).toContain('<span class="tool">');
    expect(html.match(/class="tool"/g)).toHaveLength(1);
  });

  // Fails if the jump bar names a block the page lacks or leaves one out.
  it("lists in the jump bar the blocks the page has", () => {
    const html = page(written, "machines/engines");
    const bar = /<nav class="jump">(.*?)<\/nav>/.exec(html)?.[1] ?? "";
    expect([...bar.matchAll(/href="#([a-z]+)"/g)].map((match) => match[1])).toEqual(["build", "run", "numbers"]);
    expect(html).not.toContain('id="wrong"');
    expect(html).not.toContain('id="before"');
  });

  // Fails if a run step's quote is not set in the hud.
  it("sets what the game shows beside a run step", () => {
    const html = page(written, "machines/engines");
    expect(html).toMatch(/<div class="hud">\s*<span>Valve<\/span>\s*<p>Starved for air<\/p>/);
  });

  // Fails if the value is typed rather than read from values.json.
  it("prints a number by its value name", () => {
    expect(page(written, "machines/engines")).toContain("<dt>Rated flow</dt><dd>24 L/s</dd>");
  });

  // Fails if the route steps of the machine are not listed, or the kept input is not marked.
  it("lists what a station makes from the route export", () => {
    const html = page(written, "stations/mill");
    expect(html).toContain('<table class="makes">');
    expect(html).toMatch(/4 <a[^>]*>[^<]*Rivet/);
    expect(html).toContain("(kept)");
    expect(html).toContain("6 s");
    expect(html).toContain("at 900 C");
  });

  // Fails if a page with no :::before leaves its picture bare outside the opening tile, where nothing caps its height,
  // or the lead leaves the tile's side.
  it("stands the lead picture in the opening tile whether or not the page has a before block", () => {
    for (const html of [page(written, "machines/engines"), page(bare, "machines/engines")]) {
      const opening = /<section class="opening">([\s\S]*?)<\/section>/.exec(html)?.[1] ?? "";
      expect(opening).toMatch(/<(img|span class="pic")/);
      expect(html.indexOf('class="opening"')).toBeLessThan(html.indexOf('<ol class="stages">'));
      expect(html.slice(0, html.indexOf('class="opening"'))).not.toMatch(/<img/);
    }
    expect(/<section class="opening">([\s\S]*?)<\/section>/.exec(page(written, "machines/engines"))?.[1]).toContain("Turns a shaft from steam.");
  });

  // Fails if a family with no stage and no recipe is printed as a heading over nothing.
  it("prints a heading under Build it only over something", () => {
    const html = page(bare, "machines/engines");
    const build = /<section id="build">([\s\S]*?)<\/section>/.exec(html)?.[1] ?? "";
    for (const heading of build.matchAll(/<h3[^>]*>[^<]*<\/h3>\s*(?=<(h3|h4|\/section))/g)) expect(heading[0]).toBe("");
    expect(build).not.toMatch(/<h3[^>]*>[^<]*<\/h3>\s*<h3/);
  });

  // Fails if a recipe is printed without its own heading, or the right-click intro is shown for a page with no stage.
  it("puts a recipe under Craft it and shows the right-click intro only over stages", () => {
    const mill = /<section id="build">([\s\S]*?)<\/section>/.exec(page(written, "stations/mill"))?.[1] ?? "";
    expect(mill.indexOf("Craft it")).toBeGreaterThan(-1);
    expect(mill.indexOf('<table class="recipe"')).toBeGreaterThan(mill.indexOf("Craft it"));
    expect(mill).not.toContain("Put the materials of a stage");
    expect(page(written, "machines/engines")).toContain("Put the materials of a stage");
  });

  // Fails if a block with nothing to say is written as an empty heading.
  it("leaves out the blocks a page without hand text has no content for", () => {
    const html = page(bare, "machines/engines");
    for (const id of ["before", "run", "wrong", "makes"]) expect(html).not.toContain(`id="${id}"`);
    const bar = /<nav class="jump">(.*?)<\/nav>/.exec(html)?.[1] ?? "";
    expect([...bar.matchAll(/href="#([a-z]+)"/g)].map((match) => match[1])).toEqual(["build", "numbers"]);
    expect(html).toContain('<ol class="stages">');
    expect(html).toContain("<b>1. Stage 1</b>");
  });

  // Fails if a page with no text of its own takes a hand body filed under blocks/.
  it("shows the description alone on a page with no text of its own", () => {
    const html = page(bare, "machines/furnace");
    expect(html).toContain("The core of the fixture furnace.");
    expect(html).not.toContain("Cast in one piece");
    expect(html).not.toContain("Chisel the slag off");
  });

  // Fails if the waiting pages are not listed, or a written one is.
  it("warns once of the pages with no text of their own", () => {
    const lines = written.warnings.filter((line) => line.includes("have no text of their own"));
    expect(lines).toEqual(["wiki/pages/iiex: 3 machine and station pages have no text of their own: machines/pump, machines/furnace, stations/mill"]);
  });

  // Fails if the size is left out, swaps depth and height, or ignores the block's own cell.
  it("gives the size from the golden's cells, one block where it declares none", () => {
    const size = (slug: string): string => /<dt>Size [^<]*<\/dt><dd>([^<]*)<\/dd>/.exec(page(written, slug))?.[1] ?? "";
    expect(size("machines/engines")).toBe("1 x 1 x 3 blocks");
    expect(size("stations/mill")).toBe("1 x 1 x 1 blocks");
  });

  // Fails if the filler cells are read in place of the structure's.
  it("takes a structure's box over its fillers", () => {
    const size = /<dt>Size [^<]*<\/dt><dd>([^<]*)<\/dd>/.exec(page(written, "machines/furnace"))?.[1];
    expect(size).toBe("3 x 3 x 3 blocks");
  });

  // Fails if a block's fillers are read in place of its layout's cells.
  it("takes the box of the layout a block is laid by", () => {
    expect(page(boxed, "stations/mill")).toMatch(/<dt>Size [^<]*<\/dt><dd>5 x 3 x 2 blocks<\/dd>/);
  });

  // Fails if a block whose layout has no file, or whose layouts give two boxes, is given a size.
  it("gives no size where the layouts do not tell it", () => {
    expect(page(laid, "stations/mill")).not.toContain("<dt>Size");
    expect(page(unlike, "stations/mill")).not.toContain("<dt>Size");
  });

  // Fails if a missing stage-name list is an error, or is a line for each page rather than one for the build.
  it("warns of missing stage names and shows Stage N", () => {
    expect(bare.errors).toEqual([]);
    expect(bare.warnings.filter((line) => line.includes("machine pages have no stage names"))).toHaveLength(1);
    const line = bare.warnings.find((one) => one.includes("machine pages have no stage names")) ?? "";
    expect(line).toContain("2 machine pages");
    expect(line).toContain("machines/engines");
    expect(line).toContain("machines/pump");
  });

  // Fails if a list of the wrong length is accepted.
  it("fails a stage-name list of the wrong length", () => {
    expect(short.errors.some((line) => line.includes("lists 1 names, the block has 2 built stages"))).toBe(true);
  });

  // Fails if a value name that is not in values.json is printed or passed.
  it("fails a number that names no value", () => {
    expect(unknown.errors.some((line) => line.includes("numbers names no value NoSuchValue"))).toBe(true);
    expect(page(unknown, "machines/engines")).not.toContain("Rated flow");
  });
});

describe("the page check of a build", () => {
  // Fails if the build checks no page, checks one of a key with no page table, or fails a page the list lets off.
  it("fails the pages that break a rule and are not let off", () => {
    expect(checked.errors.filter((line) => line.startsWith("page "))).toEqual([
      "page iiex/machines/pump prints 1 raw codes, the first iiex:gear-iron",
      'page iiex/machines/pump has a section "Planned"'
    ]);
  });

  // Fails if a build given no list checks its pages.
  it("checks nothing without a list", () => {
    expect(bare.pages.get("machines/engines")).toContain("Stage 1</b>");
    expect(bare.errors.filter((line) => line.startsWith("page "))).toEqual([]);
  });
});

describe("a machine page's ways", () => {
  // Fails if a block of the page with two ways in the route export lists one of them, or none.
  it("lists every way to make a block under Craft it", () => {
    const build = /<section id="build">([\s\S]*?)<\/section>/.exec(page(ways, "stations/mill"))?.[1] ?? "";
    expect(ways.errors).toEqual([]);
    expect(build).toContain("Every way to make it");
    expect(build).toMatch(/<li>By hand: 2 <a[^>]*>Gear<\/a><\/li><li>By hand, Hand Mill: 3 <a[^>]*>Gear<\/a><\/li>/);
  });

  // Fails if scrap has a row of its own, is missing from its piece's row, or the line names scrap a row shows.
  it("puts scrap in its piece's row, and in a line under the table only when no row has it", () => {
    const makes = /<section id="makes">([\s\S]*?)<\/section>/.exec(page(scrap, "stations/mill"))?.[1] ?? "";
    expect(makes.match(/<tr[^>]*><td>/g)).toHaveLength(1);
    expect(makes).toMatch(/<tr[^>]*><td>1 <a[^>]*>[^<]*<\/a><br>By-product: 1 Cuttings iron, 1 Slag<\/td>/);
    expect(makes).toMatch(/<\/table>\s*<p class="byproducts">By-products: Cuttings brass, Millscale<\/p>/);
  });

  // Fails if a block made only at a bench draws its game recipe with no bench named, or a block with no bench way gets the caption.
  it("names the bench over the one recipe of a block made at a bench", () => {
    const build = (built: Built): string => /<section id="build">([\s\S]*?)<\/section>/.exec(page(built, "stations/mill"))?.[1] ?? "";
    expect(build(bench)).toMatch(/<table class="recipe"><caption>Worked at the Hand Mill<\/caption>/);
    expect(build(written)).not.toContain("Worked at the");
  });

  // Fails if a block whose ways are listed also draws its game recipe under Craft it, or a block with one way loses it.
  it("shows each way once: the game recipe goes where the list holds the block's ways", () => {
    const build = (built: Built): string => /<section id="build">([\s\S]*?)<\/section>/.exec(page(built, "stations/mill"))?.[1] ?? "";
    expect(build(ways)).toContain("Every way to make it");
    expect(build(ways)).not.toContain('class="recipe"');
    expect(build(written)).toContain('class="recipe"');
  });

  // Fails if a thing with two ways that the machine makes and no page holds is left out of the machine's page, or the
  // station written with a star does not reach the machine.
  it("lists the ways to make what the machine makes where no page holds it", () => {
    const makes = /<section id="makes">([\s\S]*?)<\/section>/.exec(page(ways, "stations/mill"))?.[1] ?? "";
    expect(makes).toContain("Other ways to make what it makes");
    expect(makes.match(/<li>/g)).toHaveLength(3);
    expect(makes).toContain("<li><b>Sheet iron</b>");
    expect(makes).toMatch(/<li>By hand, Hand Mill: 4 <a[^>]*>Gear<\/a><\/li><li>By hand, Hand Mill: 5 <a[^>]*>Gear<\/a><\/li>/);
    expect(ways.errors).toEqual([]);
  });

  // Fails if a block with one way is given a list of ways.
  it("lists no ways for a block with one", () => {
    expect(page(written, "stations/mill")).not.toContain("Every way to make it");
  });

  // Fails if a pour that is the only way to a block is left out of its page, which has no game recipe to show instead
  // (mutant: no lone way is asked for).
  it("lists a lone pour of a block no recipe makes", () => {
    const build = /<section id="build">([\s\S]*?)<\/section>/.exec(page(bench, "machines/pump"))?.[1] ?? "";
    expect(build).toContain("Every way to make it");
    expect(build).toMatch(/Hand ?mill[\s\S]*: 7 /i);
  });

  // Fails if a recipe that names another facing of the block than the export is shown a second time as a way, or a
  // step that only dries a block is listed as a way to make it.
  it("lists no lone way beside its recipe, nor a change of state", () => {
    const build = (slug: string): string => /<section id="build">([\s\S]*?)<\/section>/.exec(page(faced, slug))?.[1] ?? "";
    expect(build("stations/mill")).toContain('class="recipe"');
    expect(build("stations/mill")).not.toContain("Every way to make it");
    expect(build("machines/pump")).not.toContain("Every way to make it");
  });

  // Fails if a made code with two ways that no page shows passes the build, or the error leaves out the code or a way.
  it("fails a made code with two ways that no page shows", () => {
    const line = lost.errors.find((entry) => entry.includes("game:lost")) ?? "";
    expect(line).toContain("2 ways (lost-a, lost-b)");
    expect(ways.errors.some((entry) => entry.includes("ways"))).toBe(false);
  });
});

describe("a machine page's sum of its build", () => {
  // Fails if the step that sums the build is listed as a way to make the block, or is not printed as the sum.
  it("prints the sum under its own heading and not among the ways", () => {
    const html = /<section id="build">([\s\S]*?)<\/section>/.exec(page(summed, "machines/engines"))?.[1] ?? "";
    expect(summed.errors).toEqual([]);
    expect(html).toContain("Everything the finished ");
    expect(html).toMatch(/<p class="recipe-total">13 [^<]*, 3 <a[^>]*>Gear<\/a>, [^<]* \(kept\)<\/p>/);
    expect(html).toContain("Every way to make it");
    expect(html.match(/<li>By hand: /g)).toHaveLength(2);
  });
});

describe("a block beside its item in a machine page's sum", () => {
  // Fails if the sum of the build is printed unmarked.
  it("says it is the block", () => {
    expect(page(marked, "machines/engines")).toMatch(/<p class="recipe-total">13 Refractory bricks \(blocks\), 3 /);
  });
});

describe("a machine page's one total", () => {
  // Fails if the sum of each colour has a paragraph, or the sum names one colour.
  it("sums the colours of a block once", () => {
    const html = page(coloured, "stations/mill");
    expect(html.match(/<h3[^>]*>Everything the finished/g)).toHaveLength(1);
    expect(html).toMatch(/<p class="recipe-total">7 [^<]* of one colour<\/p>/);
  });

  // Fails if the stages' line stands over a sum that adds only the frame, or goes where the sum adds more.
  it("leaves the stages' line out where the sum adds only the frame", () => {
    expect(page(coloured, "stations/mill")).not.toContain("Needs: 4 ");
    expect(page(summed, "machines/engines")).toContain("Needs: 10 ");
  });
});

describe("a machine page's pictures", () => {
  // Fails if a page with a picture file is reported, or one without is not: the build ends in an error naming the file.
  it("fails a page with no picture of its own", () => {
    expect(written.errors).toEqual([]);
    expect(noPicture.errors).toContain("wiki/pages/iiex/machines/pump: no picture images/pump.webp");
    expect(noPicture.errors).toHaveLength(1);
  });

  // Fails if a kind of a block gets no picture under its build heading, or loses its label.
  it("shows a picture for each kind a block is made in", () => {
    const html = page(kinds, "machines/engines");
    expect(kinds.errors).toEqual([]);
    expect(html).toContain('<div class="kinds">');
    expect(html).toMatch(/src="\/images\/engines-early\.[0-9a-f]+\.webp" alt="Early"/);
    expect(html).toContain("<figcaption>Late</figcaption>");
    expect(html.indexOf('class="kinds"')).toBeGreaterThan(html.indexOf("<h3>"));
    expect(page(written, "machines/engines")).not.toContain('class="kinds"');
  });

  // Fails if a listed kind whose file is missing builds without a word.
  it("fails a kind whose picture is not there", () => {
    expect(noKindPicture.errors).toHaveLength(1);
    expect(noKindPicture.errors[0]).toContain("image images/engines-late.webp");
  });

  // Fails if a pictures entry that names no block of the page is dropped without a word.
  it("fails a pictures entry that names no block", () => {
    expect(strayKind.errors.some((line) => line.includes("pictures names no block of the page: nothing"))).toBe(true);
  });
});

describe("a machine page's drawings", () => {
  // Fails if a static ::shape on a machine page builds clean, or an animated one is refused.
  it("fails a static shape and keeps an animated one", () => {
    expect(staticShape.errors).toEqual([expect.stringContaining("machines/engines: a static ::shape draws the page's own thing: a/engine.json")]);
  });
});

describe("the machine's helpers", () => {
  // Fails if an animated directive counts as static, or a static one is missed.
  it("finds the static shapes of a body", () => {
    const body = '::shape{file="a.json" views="iso"}\n::shape{file="b.json" views="iso" anim=open}\nText ::shape{file="c.json"}\n::shape{file="d.json" title="D"}';
    expect(staticShapes(body)).toEqual(["a.json", "d.json"]);
  });


  // Fails if the pictures map is read as the stages are, or a wrong shape passes.
  it("reads the pictures of a page's frontmatter", () => {
    const errors: string[] = [];
    expect(readFront({ pictures: { "a-b": ["x", "y"] } }, "p", errors).pictures.get("a-b")).toEqual(["x", "y"]);
    readFront({ pictures: ["x"] }, "p", errors);
    readFront({ pictures: { c: "x" } }, "p", errors);
    expect(errors).toEqual(["p: pictures is not a map of block code to a list of names", "p: pictures of c is not a list of names"]);
    expect(kindLabel("timber")).toBe("Timber");
  });


  // Fails if the blocks are not taken out of the body or the later one does not win.
  it("takes the named blocks out of a body", () => {
    const taken = takeBlocks("Lead\n\n:::run\none\n:::\n\n:::run\ntwo\n:::\n\n## Notes");
    expect(taken.blocks.get("run")).toBe("two");
    expect(taken.rest).not.toContain(":::");
    expect(taken.rest).toContain("## Notes");
  });

  // Fails if a free first stage counts as built, or a stage that only asks for a tool does not.
  it("counts a stage that takes something or asks for a tool", () => {
    expect(isBuilt({ stacks: [] })).toBe(false);
    expect(isBuilt({ stacks: [], tool: "game:hammer-*" })).toBe(true);
  });

  // Fails if the names are used when the count differs.
  it("falls back to Stage N for a list of the wrong length", () => {
    const report = { errors: [] as string[], missing: [] as string[] };
    expect(stageNames(["A"], 2, "b", "p", report)).toEqual(["Stage 1", "Stage 2"]);
    expect(stageNames(["A", "B"], 2, "b", "p", report)).toEqual(["A", "B"]);
    expect(report.errors).toHaveLength(1);
  });

  // Fails if a block with no built stages reports a missing list, or one with stages and no list does not.
  it("reports the page of a block with stages and no names", () => {
    const report = { errors: [] as string[], missing: [] as string[] };
    stageNames(undefined, 0, "b", "none", report);
    stageNames(undefined, 2, "b", "some", report);
    expect(report.missing).toEqual(["some"]);
  });

  // Fails if a station matches by prefix, or a step with no station matches.
  it("matches a step's station to a block by whole segments", () => {
    const steps = [
      { id: "a", station: "iiex:lathe", makes: { code: "x", count: 1 }, takes: [], mode: "machine" },
      { id: "b", station: "iiex:lath", makes: { code: "x", count: 1 }, takes: [], mode: "machine" },
      { id: "c", makes: { code: "x", count: 1 }, takes: [], mode: "hand" }
    ] as RouteStep[];
    expect(stepsOfMachine(steps, ["iiex:forming-lathe-north"]).map((step) => step.id)).toEqual(["a"]);
  });

  // Fails if a station that ends in "-*" matches no block, or matches one of another code or domain.
  it("matches a station with a star to every variant of its block", () => {
    const steps = [
      { id: "mill", station: "iiex:forming-mill-*", makes: { code: "x", count: 1 }, takes: [], mode: "machine" },
      { id: "anvil", station: "game:anvil-*", makes: { code: "x", count: 1 }, takes: [], mode: "hand" }
    ] as RouteStep[];
    expect(stepsOfMachine(steps, ["iiex:forming-mill-n"]).map((step) => step.id)).toEqual(["mill"]);
    expect(stepsOfMachine(steps, ["iiex:forming-millstone-n", "iiex:anvil-n"])).toEqual([]);
  });

  // Fails if a row names the machine of its own page as kept, or leaves out another kept thing or a used machine.
  it("leaves the machine itself out of its rows", () => {
    const kept = (code: string): object => ({ code, count: 1, kept: true });
    const steps = [
      { id: "a", makes: { code: "m", count: 1 }, takes: [{ code: "t", count: 1 }, kept("iiex:mill-n"), kept("iiex:mill-*"), kept("iiex:die"), { code: "iiex:mill-n", count: 2 }], mode: "machine" }
    ] as RouteStep[];
    const [row] = makesRows(steps, ["iiex:mill-n"], { item: (code) => code, tool: (code) => code });
    expect(row?.from).toBe("1 t, iiex:die (kept), 2 iiex:mill-n");
  });

  // Fails if a piece among the by-products of another piece's step is printed as scrap.
  it("names only scrap as a by-product", () => {
    const steps = [
      { id: "a", makes: { code: "iiex:gear", count: 1 }, takes: [], byproducts: [{ code: "iiex:cuttings-iron", count: 8 }, { code: "iiex:pin", count: 1 }], mode: "machine" },
      { id: "b", makes: { code: "iiex:cuttings-iron", count: 8 }, takes: [], byproducts: [{ code: "iiex:gear", count: 1 }], mode: "machine" }
    ] as RouteStep[];
    expect(makesRows(steps, [], { item: (code) => code, tool: (code) => code }).map((row) => row.makes)).toEqual(["1 iiex:gear<br>By-product: 8 iiex:cuttings-iron"]);
    expect(byproductsOf(steps)).toEqual([]);
  });

  // Fails if what stands in the furnace reads as spent on the charge (mutant: a bed is one of the takes).
  it("puts a charge over the bed it is worked on", () => {
    const steps = [
      { id: "a", makes: { code: "m", count: 720 }, takes: [{ code: "pig", count: 10 }, { code: "coke", count: 12, bed: true }], mode: "machine" }
    ] as RouteStep[];
    const [row] = makesRows(steps, [], { item: (code) => code, tool: (code) => code });
    expect(row?.from).toBe("10 pig, over a bed of 12 coke");
  });

  // Fails if passes or heat are dropped from the work cell.
  it("writes the work of a step", () => {
    const steps = [
      { id: "a", makes: { code: "m", count: 2 }, takes: [{ code: "t", count: 3, unit: "u" }], mode: "machine", work: [{ tool: "r", passes: [1.5, 1] }], heat: 1300 }
    ] as RouteStep[];
    const [row] = makesRows(steps, [], { item: (code) => code.toUpperCase(), tool: (code) => code });
    expect(row).toEqual({ code: "m", makes: "2 M", from: "3 u T", work: "r, passes at 1.5, 1; at 1300 C" });
  });
});

describe("a kept take in what a machine makes", () => {
  // Fails if one kept tool is printed with a count, or two lose it.
  it("has a count only when more than one is held", () => {
    const step: RouteStep = {
      id: "a",
      makes: { code: "a:x", count: 1 },
      takes: [{ code: "a:file", count: 1, kept: true }, { code: "a:hammer", count: 2, kept: true }],
      mode: "hand",
      station: "a:bench"
    };
    const [row] = makesRows([step], ["a:bench"], { item: (code) => code, tool: (code) => code });
    expect(row!.from).toBe("a:file (kept), 2 a:hammer (kept)");
  });
});
