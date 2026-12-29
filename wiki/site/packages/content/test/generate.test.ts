import { describe, expect, it, beforeAll, afterAll } from "vitest";
import { cp, mkdir, mkdtemp, readdir, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { disambiguate, splitLead } from "../src/generate.js";
import { ingredientNameHtml, totalsHtml } from "../src/recipes.js";
import type { Recipe, RecipeIngredient } from "../src/catalogue.js";
import { nameForCode, sharedBase, takePrettifiedGameNames, variantLabels, type RenderContext } from "../src/naming.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { CardLink, Page, PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];

let temp: string;
let stubLog: string;
let index: PageIndex;
let warnings: string[];

// One line per stub invocation, in the order the build made them.
async function calls(): Promise<string[]> {
  return (await readFile(stubLog, "utf8")).trim().split("\n").filter(Boolean);
}

async function buildWorkspace(workspace: string): Promise<PageIndex> {
  const outDir = path.join(temp, `out-${path.basename(workspace)}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${path.basename(workspace)}`),
    shapesCommand: stub
  });
  warnings = result.warnings;
  return (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
}

function page(slug: string): Page {
  const found = index.pages.find((entry) => entry.slug === slug);
  if (found === undefined) throw new Error(`no page at ${slug}`);
  return found;
}

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-generate-"));
  stubLog = path.join(temp, "calls.log");
  await writeFile(stubLog, "");
  process.env["STUB_LOG"] = stubLog;
  index = await buildWorkspace(fixtureWorkspace);
});

afterAll(async () => {
  delete process.env["STUB_LOG"];
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

describe("generated pages", () => {
  it("gives each kind its own page, title and card", () => {
    expect(page("structures/core").kind).toBe("structure");
    expect(page("structures/core").title).toBe("Furnace Core structure");
    expect(page("blocks/furnace/core").kind).toBe("block");
    expect(page("blocks/furnace/core").title).toBe("Furnace Core");
    expect(page("blocks/engine/beam").kind).toBe("megablock");
    expect(page("blocks/mill/handmill").kind).toBe("block");
    expect(page("items/gear").kind).toBe("item");
    // The wildcard the page covers, never the file's declared code.
    expect(page("items/gear").card?.facts?.id).toBe("iiex:gear-*");
    expect(page("items/fastener").card?.facts?.id).toBe("iiex:fastener-bolt-*");
    expect(page("items/gear").card?.facts?.stack).toBe(64);
    expect(page("blocks/mill/handmill").card?.facts?.material).toBe("Stone");
    expect(page("blocks/mill/handmill").card?.facts?.miningTier).toBe(1);
    expect(page("blocks/mill/handmill").card?.facts?.variants).toEqual([
      { name: "Stone Hand Mill", codes: ["handmill-stone"] },
      { name: "Wooden Hand Mill", codes: ["handmill-wood"] }
    ]);
    expect(page("blocks/mill/handmill").card?.facts?.variantSummary).toBe(
      "stone or wood, in 4 orientations chosen as you place it"
    );
    // The structure page names no block of its own, only the box it claims.
    expect(page("structures/core").card?.facts).toEqual({ size: "3 x 3 x 3" });
  });

  it("takes a structure's title from the frontmatter of its hand-written body", async () => {
    const workspace = path.join(temp, "structure-title");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/structures/core.md");
    await writeFile(body, `---\ntitle: Fixture furnace\n---\n\n${await readFile(body, "utf8")}`);

    const built = await buildWorkspace(workspace);
    const structure = built.pages.find((entry) => entry.slug === "structures/core");
    expect(structure?.title).toBe("Fixture furnace");
    expect(structure?.html).not.toContain("title: Fixture furnace");
  });

  it("opens the starter block's page by linking the structure it starts", () => {
    expect(page("blocks/furnace/core").html).toContain(
      'Starts the <a href="/current/iiex/structures/core/">Furnace Core structure</a>.'
    );
    expect(page("blocks/mill/handmill").html).not.toContain("Starts the");
  });

  it("links the structure by route where a block of the key carries its title", async () => {
    const workspace = path.join(temp, "title-clash");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/structures/core.md");
    await writeFile(body, `---\ntitle: Furnace Core\n---\n\n${await readFile(body, "utf8")}`);

    const built = await buildWorkspace(workspace);
    const core = built.pages.find((entry) => entry.slug === "blocks/furnace/core");

    expect(core?.html).toContain('Starts the <a href="/current/iiex/structures/core/">Furnace Core</a>.');
    expect(warnings.some((warning) => warning.includes("ambiguous wiki link"))).toBe(false);

    // The structure keeps the bare name its owner gave it; the block says
    // which of the two it is, wherever it is named.
    expect(built.pages.find((entry) => entry.slug === "structures/core")?.title).toBe("Furnace Core");
    expect(core?.title).toBe("Furnace Core (block)");
    expect(
      built.nav.find((group) => group.title === "Blocks")?.children.find((child) => child.title === "Furnace")
        ?.children
    ).toEqual([{ title: "Furnace Core (block)", slug: "blocks/furnace/core", children: [] }]);
    expect(
      built.pages
        .find((entry) => entry.slug === "structures/core")
        ?.card?.groups.find((entry) => entry.title === "Starter block")?.links
    ).toEqual([{ slug: "blocks/furnace/core", title: "Furnace Core (block)" }]);
  });

  it("names the structure by its route even where another page answers its title", async () => {
    const workspace = path.join(temp, "title-is-a-slug");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/structures/core.md");
    await writeFile(body, `---\ntitle: Home\n---\n\n${await readFile(body, "utf8")}`);

    const built = await buildWorkspace(workspace);
    const core = built.pages.find((entry) => entry.slug === "blocks/furnace/core");

    expect(core?.html).toContain('Starts the <a href="/current/iiex/structures/core/">Home</a>.');
  });

  it("puts a block body's lead under the description and the rest under the generated sections", () => {
    const html = page("blocks/furnace/core").html;
    const at = (text: string): number => html.indexOf(text);

    expect(at("Starts the")).toBeLessThan(at("The core of the fixture furnace."));
    expect(at("The core of the fixture furnace.")).toBeLessThan(at("Cast in one piece"));
    expect(at("Cast in one piece")).toBeLessThan(at('id="interaction"'));
    expect(at('id="interaction"')).toBeLessThan(at("block-render"));
    expect(at("block-render")).toBeLessThan(at("Chisel the slag off"));
  });

  it("opens a block page with the family's description and its interaction hints", () => {
    expect(page("blocks/furnace/core").html).toContain("The core of the fixture furnace.");
    // The lang carries the words; the page prints the key the game shows.
    expect(page("blocks/furnace/core").html).toContain("Right-click to light the furnace");
    expect(page("blocks/mill/handmill").html).toContain("Hold right-click to grind the charge");
    expect(page("blocks/mill/handmill").html).toContain("Grinds ore by hand.");

    // The description belongs to the block, not to the build page.
    expect(page("structures/core").html).not.toContain("The core of the fixture furnace.");
  });
});

describe("block renders", () => {
  it("carries the tool's views on a block page, the iso first and the sides after it", () => {
    const html = page("blocks/mill/handmill").html;

    expect(html).toContain('<figure class="block-render">');
    expect(html).toMatch(/class="render-iso" src="\/renders\/[0-9a-f]{12}\/handmill-iso\.[0-9a-f]{8}\.png"/);
    for (const view of ["north", "east", "south", "west", "up"]) {
      expect(html).toMatch(new RegExp(`handmill-${view}\\.[0-9a-f]{8}\\.png`));
    }
    expect(html.search(/handmill-iso\./)).toBeLessThan(html.search(/handmill-south\./));
  });

  // Fails if a block's views carry no width and height, or not the sizes the tool drew.
  it("gives each view the size the tool drew it at", () => {
    const html = page("blocks/mill/handmill").html;

    expect(html).toMatch(/class="render-iso" src="[^"]*" alt="[^"]*" width="192" height="192"/);
    expect(html).toMatch(/handmill-south\.[0-9a-f]{8}\.png" alt="[^"]*" width="192" height="192"/);
  });

  it("labels the views from the front the tool recorded, front first, the compass in the alt", () => {
    const html = page("blocks/mill/handmill").html;
    const labels = [...html.matchAll(/<span class="render-label">([a-z]+)<\/span>/g)].map((match) => match[1]);

    // The drawn variant faces north, so its front is the south face; right,
    // back and left follow from it.
    expect(labels).toEqual(["front", "right", "back", "left", "top"]);
    expect(html).toContain('alt="Hand Mill, the front (south)"');
    expect(html).toContain('alt="Hand Mill, the right (east)"');
    expect(html.search(/handmill-south\./)).toBeLessThan(html.search(/handmill-north\./));
  });

  it("captions a block figure in words, naming the side the front faces", () => {
    expect(page("blocks/mill/handmill").html).toContain(
      "<figcaption>Hand Mill, drawn from the front, which faces south.</figcaption>"
    );
    // The raw variant code belongs in the card's Id row, not the caption.
    expect(page("blocks/mill/handmill").html).not.toContain("<code>handmill-stone-north</code>");
  });

  it("leaves out a view the model draws a few pixels of, and says which are shown", async () => {
    const workspace = path.join(temp, "thin-views");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["STUB_THIN"] = "east,west";
    resetRenderCacheForTest();
    try {
      const built = await buildWorkspace(workspace);
      const html = built.pages.find((entry) => entry.slug === "blocks/mill/handmill")?.html ?? "";
      const labels = [...html.matchAll(/<span class="render-label">([a-z]+)<\/span>/g)].map((match) => match[1]);

      expect(labels).toEqual(["front", "back", "top"]);
      expect(html).toContain("Shown: front, back and top.");
    } finally {
      delete process.env["STUB_THIN"];
      resetRenderCacheForTest();
    }
  });

  it("draws every view at the scale the page paints", async () => {
    const block = (await calls()).filter((line) => line.startsWith("block "));

    expect(block.length).toBeGreaterThan(0);
    for (const line of block) expect(line).toContain("--ppu 12");
  });

  it("leaves the facing of an oriented family to the tool and shows the footprint", async () => {
    const html = page("blocks/engine/beam").html;

    expect(html).toMatch(/class="render-footprint" src="\/renders\/[0-9a-f]{12}\/beam-footprint\.[0-9a-f]{8}\.svg"/);
    // A figure with a footprint says so, since that is what gives it a second
    // column; one without keeps the article's whole width for the iso.
    expect(html).toContain('<figure class="block-render has-footprint">');
    expect(page("blocks/mill/handmill").html).toContain('<figure class="block-render">');
    expect(page("blocks/mill/handmill").html).not.toContain("render-footprint");

    const lines = await calls();
    // An oriented family is asked for no variant at all: which way it faces is
    // the picture's to decide. A family of tiers is asked for one.
    expect(lines.some((line) => line.includes("engine/beam.json") && line.includes("--variant"))).toBe(false);
    expect(lines.some((line) => line.includes("furnace/core.json") && line.includes("--variant furnacecore-tier1"))).toBe(
      true
    );
  });

  it("renders a family whose facing sits in a group the game fills and this catalogue cannot name", async () => {
    const workspace = path.join(temp, "codeless-group");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const dir = path.join(workspace, "mods/iiex/assets/iiex/blocktypes/slag");
    await mkdir(dir, { recursive: true });
    await writeFile(
      path.join(dir, "pathstairs.json"),
      JSON.stringify({
        code: "pathstairs",
        variantgroups: [
          { code: "updown", states: ["up", "down"] },
          { loadFromProperties: "game:abstract/horizontalorientation" },
          { code: "cover", states: ["free", "snow"] }
        ],
        maxstacksize: 64
      })
    );
    resetRenderCacheForTest();
    try {
      const built = await buildWorkspace(workspace);
      const stairs = built.pages.find((entry) => entry.slug === "blocks/slag/pathstairs");

      // "pathstairs-up-free", the code this catalogue expands, is no variant
      // of the family: the game's own codes carry the facing in the middle.
      expect(stairs?.html).toContain('<figure class="block-render">');
      // The tool drew its own north-facing choice, so the figure names a front.
      expect(stairs?.html).toContain("drawn from the front, which faces south");
      expect(warnings.some((warning) => warning.includes("block render failed"))).toBe(false);
    } finally {
      resetRenderCacheForTest();
    }
  });

  it("falls back to the tool's own choice when the variant it asked for names none, and leaves no directory behind", async () => {
    const workspace = path.join(temp, "rejected-variant");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["STUB_REJECT_VARIANT"] = "furnacecore-tier1";
    resetRenderCacheForTest();
    try {
      const built = await buildWorkspace(workspace);
      const core = built.pages.find((entry) => entry.slug === "blocks/furnace/core");

      expect(core?.html).toContain('<figure class="block-render has-footprint">');
      expect(warnings.some((warning) => warning.includes("block render failed"))).toBe(false);

      const attempts = (await calls()).filter((line) => line.includes(path.join(workspace, "")) && line.includes("furnace/core.json"));
      expect(attempts).toHaveLength(2);
      expect(attempts[1]).not.toContain("--variant");

      // The refused run's directory is gone, not left empty for the site to
      // copy into dist.
      const rendersDir = path.join(temp, "renders-rejected-variant");
      for (const entry of await readdir(rendersDir)) {
        expect(await readdir(path.join(rendersDir, entry))).not.toHaveLength(0);
      }
    } finally {
      delete process.env["STUB_REJECT_VARIANT"];
      resetRenderCacheForTest();
    }
  });

  it("gives an item page its own picture and a structure page none", () => {
    const gear = page("items/gear").html;

    expect(gear).toContain('<figure class="item-render">');
    expect(gear).toMatch(/class="render-icon" src="\/renders\/[0-9a-f]{12}\/gear-icon\.[0-9a-f]{8}\.png"/);
    expect(gear).not.toContain("render-side");
    expect(page("structures/core").html).not.toContain("block-render");
  });

  it("asks the item subcommand for an item and the block subcommand for a block", async () => {
    const lines = await calls();

    expect(lines.some((line) => line.startsWith("item ") && line.includes("itemtypes"))).toBe(true);
    expect(lines.some((line) => line.startsWith("block ") && line.includes("itemtypes"))).toBe(false);
  });

  it("warns once per key and still builds when the tool has no item command", async () => {
    const workspace = path.join(temp, "no-item-command");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["STUB_NO_ITEM"] = "1";
    resetRenderCacheForTest();
    try {
      const built = await buildWorkspace(workspace);
      expect(built.pages.some((entry) => entry.slug === "items/gear")).toBe(true);
      expect(built.pages.some((entry) => entry.html.includes("item-render"))).toBe(false);
      expect(warnings.filter((warning) => warning.includes('has no "item" command'))).toEqual([
        'no item renders for iiex: the shape tool has no "item" command'
      ]);
    } finally {
      delete process.env["STUB_NO_ITEM"];
      resetRenderCacheForTest();
    }
  });

  it("warns once per key and still builds when the tool has no block command", async () => {
    const workspace = path.join(temp, "no-block-command");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["STUB_NO_BLOCK"] = "1";
    resetRenderCacheForTest();
    try {
      const built = await buildWorkspace(workspace);
      expect(built.pages.some((entry) => entry.slug === "blocks/mill/handmill")).toBe(true);
      expect(built.pages.some((entry) => entry.html.includes("block-render"))).toBe(false);
      // The item command is a different one and still answers.
      expect(built.pages.some((entry) => entry.html.includes("item-render"))).toBe(true);
      expect(warnings.filter((warning) => warning.includes('has no "block" command'))).toEqual([
        'no block renders for smex: the shape tool has no "block" command',
        'no block renders for iiex: the shape tool has no "block" command'
      ]);
    } finally {
      delete process.env["STUB_NO_BLOCK"];
      resetRenderCacheForTest();
    }
  });
});

describe("a structure page", () => {
  it("counts the cells of each selector and leaves air and monolithic cells out", () => {
    const html = page("structures/core").html;
    const rows = [...html.matchAll(/<tr><td>(.*?)<\/td><td>(\d+)<\/td><\/tr>/g)].map((match) => [
      match[1],
      match[2]
    ]);

    expect(rows).toHaveLength(7);
    // Three tiers of one brick: the row says so once, and the card carries
    // the blocks themselves.
    expect(rows).toContainEqual([
      '<a class="recipe-any" href="/current/iiex/notation/">any Refractory bricks</a>',
      "4"
    ]);
    expect(rows).toContainEqual([
      '<a href="/current/iiex/blocks/mill/handmill/">Hand Mill</a>',
      "2"
    ]);
    const materials = html.slice(html.indexOf('<table class="materials"'));
    expect(materials).not.toContain("multiblock-monolithic");
    expect(materials).not.toContain("coalpile");
    // The framework's filler stands for a cell the game fills itself.
    expect(materials).not.toContain("Structurefiller");
    expect(warnings.some((warning) => warning.includes("structurefiller"))).toBe(false);
  });

  it("names every legend row, the cells nobody places in words", () => {
    const html = page("structures/core").html;
    const legend = html.slice(html.indexOf('<table class="schematic-legend"'));

    expect(legend).toContain('<td><a href="/current/iiex/blocks/mill/handmill/">Hand Mill</a></td>');
    expect(legend).toContain("<td>Empty (air)</td>");
    // A branch nothing names reads as its own literal head, never as the
    // pattern the layout was written with, and says so in a warning: no
    // materials row repeats an "air or X" cell.
    expect(legend).toContain("<td>Empty (air, or a coalpile, or hearthmetal)</td>");
    expect(
      warnings.filter((warning) => warning.startsWith('materials row "*:@(hearthmetal-.*)" of iiex'))
    ).toHaveLength(1);
    expect(legend).toContain("<td>Reserved space (kept clear)</td>");
    // The selector stays, demoted to the last column.
    expect(legend).toContain('<code class="schematic-matches">exlib:structurefiller</code>');
  });

  it("resolves a row that names another key of the run against that key's pages", () => {
    const html = page("structures/core").html;

    expect(html).toContain('<tr><td><a href="/current/smex/blocks/pipes/outlet/">Pipe Outlet</a></td><td>1</td></tr>');
    expect(warnings.some((warning) => warning.includes('materials row "smex:pipeoutlet-*"'))).toBe(false);

    // No key of the run ships ppex, so the row keeps the prettified code.
    expect(html).toContain("<tr><td>Pipe outlet</td><td>1</td></tr>");
    expect(warnings.some((warning) => warning.includes('materials row "ppex:pipe-outlet*"'))).toBe(true);
  });

  it("reads a selector that stands for two blocks as a choice between them", () => {
    expect(page("structures/core").html).toContain(
      '<a href="/current/iiex/blocks/furnace/core/">Furnace Core</a> or ' +
        '<a href="/current/iiex/blocks/mill/handmill/">Hand Mill</a>'
    );
  });

  it("names a row no family and no game lang answer after the legend's representative, and warns", () => {
    const html = page("structures/core").html;

    expect(html).toContain("<tr><td>Cokebrick hard</td><td>1</td></tr>");
    expect(warnings.some((warning) => warning.includes('materials row "game:cokebrick-*"'))).toBe(true);
  });

  it("carries the schematic figure, the facings and the connectors", () => {
    const html = page("structures/core").html;
    expect(html).toContain('<figure class="schematic">');
    // A facings line names its block by its page, this key's or another's.
    expect(html).toContain(
      '<a href="/current/iiex/blocks/furnace/core/">Furnace Core</a>' +
        " turns with the structure; segment 2 of its code names the face."
    );
    expect(html).toContain(
      '<a href="/current/smex/blocks/pipes/outlet/">Pipe Outlet</a>' +
        " turns with the structure; segment 3 of its code names the face."
    );
    expect(html).toContain("Connectors on the north face: cell 0,2,-2.");
  });

  it("opens with the body's lead and appends the rest under the generated part", () => {
    const html = page("structures/core").html;

    expect(html).toContain("Lay the bricks, then set the core on top.");
    expect(html.indexOf("A build of two tiers")).toBeLessThan(html.indexOf('<figure class="schematic">'));
    expect(html.indexOf('<table class="materials"')).toBeLessThan(html.indexOf("Lay the bricks"));
  });

  it("says a layout that records no facings is drawn in default orientations", async () => {
    expect(page("structures/core").html).not.toContain("figure-note");

    const workspace = path.join(temp, "no-facings");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const file = path.join(workspace, "mods/iiex/assets/iiex/blocktypes/furnace/core.json");
    await writeFile(file, (await readFile(file, "utf8")).replace(/^.*multiblockFacings.*\n/m, ""));

    const built = await buildWorkspace(workspace);
    const html = built.pages.find((entry) => entry.slug === "structures/core")?.html ?? "";

    expect(html).toContain('<p class="figure-note">Every block is drawn in its default orientation');
    expect(html.indexOf("</figure>")).toBeLessThan(html.indexOf("figure-note"));
  });

  it("still renders when no hand-written body exists", async () => {
    const workspace = path.join(temp, "no-body");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await rm(path.join(workspace, "wiki/pages/iiex/structures/core.md"));

    const built = await buildWorkspace(workspace);
    const structure = built.pages.find((entry) => entry.slug === "structures/core");
    expect(structure?.title).toBe("Furnace Core structure");
    expect(structure?.html).toContain('<figure class="schematic">');
    expect(structure?.html).toContain('<table class="materials"');
    expect(structure?.html).not.toContain("Lay the bricks");
  });
});

describe("a family page's Made by and Used in", () => {
  it("renders a grid recipe as its grid and a smithing recipe as one line, at article width", () => {
    const grid = page("blocks/mill/handmill").html;
    expect(grid).toContain('<h2 id="made-by">Made by');
    // One recipe on the page, so the heading names it and the table carries
    // no caption; the mod's own name for the recipe reaches no reader.
    expect(grid).toContain('<table class="recipe"><tbody>');
    expect(grid).not.toContain("Hand mill");
    expect(grid).toContain('<span class="recipe-tool">(tool, not consumed)</span>');

    const smithing = page("items/gear").html;
    // The station opens the line, not the surface it is worked on.
    expect(smithing).toContain("<strong>Smithing</strong>: ");
    expect(smithing).toContain("makes Gear x 2");
    // The output's own code, its placeholder filled, never "Gear {metal}".
    expect(smithing).not.toContain("{metal}");
  });

  it("names a page's own output as plain text and never links a page to itself", () => {
    const gear = page("items/gear").html;
    const rivet = page("items/rivet").html;

    expect(gear).not.toContain('<a href="/current/iiex/items/gear/"');
    expect(rivet).not.toContain('<a href="/current/iiex/items/rivet/"');
    // Another page's name is still a link.
    expect(page("blocks/mill/handmill").html).toContain('<a href="/current/iiex/items/gear/">Gear</a>');
  });

  it("renders a barrel recipe with its sealing time, and lists a generic ingredient's variants", () => {
    const barrel = page("items/fastener").html;

    expect(barrel).toContain("in a barrel, sealed 6 hours");
    expect(barrel).toContain('Plank <span class="recipe-variants">(Oak or Birch)</span> x 2');
    expect(barrel).toContain("10L");
  });

  it("makes a family whose codes carry a wildcard by the recipe that names one variant", () => {
    const rivet = page("items/rivet").html;

    expect(rivet).toContain("<strong>Smithing</strong>: Iron ingot makes Rivet x 8");
  });

  it("renders an alloy recipe as its ratio list", () => {
    const gear = page("items/gear").html;

    expect(gear).toContain("Iron ingot 70-90%, Steel ingot 10-30%: Gear");
  });

  it("adds a grid recipe up, an ingredient counted once per cell that holds it", () => {
    // The rivet box lays 4 stone in each of two cells and yields a stack of 8.
    expect(page("items/rivet").html).toContain(
      '<p class="recipe-total">Needs: 8 <a class="recipe-any" href="/current/iiex/notation/">any Stone</a>, ' +
        "1 Rivet; makes 8 Rivet</p>"
    );
  });

  it("names a tool in the totals as the one of it the recipe hands back", () => {
    expect(page("blocks/mill/handmill").html).toContain(
      '<p class="recipe-total">Needs: 2 Plate <span class="recipe-variants">(Iron or Steel)</span>, ' +
        '1 <a href="/current/iiex/items/gear/">Gear</a>, an Iron hammer (kept), ' +
        '1 <a class="recipe-any" href="/current/iiex/notation/">any Refractory bricks</a>; ' +
        "makes 1 Stone Hand Mill</p>"
    );
  });

  it("totals a barrel recipe's litres and leaves an alloy's shares uncounted", () => {
    expect(page("items/fastener").html).toContain(
      'Needs: 2 Plank <span class="recipe-variants">(Oak or Birch)</span>, 10L Waterportion; makes 4 '
    );
    // The alloy declares ratios, not counts; its own line carries the shares.
    expect(page("items/gear").html).toContain('<p class="recipe-total">Needs: Iron ingot, Steel ingot; makes 1 ');
  });

  it("draws a Used-in recipe in the body only when its output has no page of its own", () => {
    const gear = page("items/gear").html;

    // The card names the handmill, so the body does not repeat it; the alloy
    // that pours a vanilla ingot has no page, so its recipe is drawn.
    expect(gear).toContain('<h2 id="used-in">Used in');
    expect(gear).toContain("Iron ingot");
    const usedIn = gear.slice(gear.indexOf('id="used-in"'));
    expect(usedIn).not.toContain("Handmill");

    expect(page("blocks/mill/handmill").html).not.toContain('id="used-in"');
  });

  it("draws recipes that differ only in the variant they make as one table", () => {
    const html = page("items/pattern").html;

    // One table, not two: the diagram cell stands for the family and the
    // output row says which of them decides.
    expect((html.match(/<table class="recipe"/g) ?? []).length).toBe(1);
    // The cell keeps every mark the ingredient carries: the family stands in
    // for the variants, and the diagram is still handed back.
    expect(html).toContain(
      '<a href="/current/iiex/items/diagram/">any Plate Diagram and Rod Diagram</a> ' +
        '<span class="recipe-tool">(tool, not consumed)</span></td>'
    );
    // The totals line names the same family, not one variant of the eight.
    expect(html).toContain(
      '<p class="recipe-total">Needs: ' +
        '<a href="/current/iiex/items/diagram/">any Plate Diagram and Rod Diagram</a> (kept),'
    );
    expect(html).toContain(
      '<a class="recipe-any" href="/current/iiex/notation/">any Plate Pattern and Rod Pattern</a>; ' +
        'the <a href="/current/iiex/items/diagram/">Plate Diagram and Rod Diagram</a> decides which'
    );
    // The recipe JSON's own name is a config key and never reaches a reader.
    expect(html).not.toContain("from diagram");
  });

  it("names a concrete variant of a family by its own name, linked to the family", () => {
    // Each recipe takes one diagram; drawn on its own, the cell says which.
    expect(page("items/diagram").card?.groups.find((entry) => entry.title === "Used in")?.links).toEqual([
      { slug: "items/pattern", title: "Plate Pattern and Rod Pattern" }
    ]);
  });

  it("reads a clay-forming recipe as its station, its clays and what it makes", () => {
    const html = page("items/fastener").html;

    expect(html).toContain("<strong>Clay forming</strong>: ");
    expect(html).toContain("makes Fastener");
    expect(html).not.toContain("on the clay");
    expect(
      page("items/fastener").card?.groups.find((entry) => entry.title === "Made by")?.links.map((l) => l.title)
    ).toEqual(["Clay forming", "Barrel recipe"]);
  });

  it("leaves out either heading when its list is empty", () => {
    expect(page("blocks/furnace/core").html).not.toContain('id="made-by"');
    expect(page("blocks/furnace/core").html).not.toContain('id="used-in"');
  });
});

function groupOf(slug: string, title: string): CardLink[] | undefined {
  return page(slug).card?.groups.find((entry) => entry.title === title)?.links;
}

describe("the card's short lists", () => {
  it("names every structure a family is part of with the cells it fills", () => {
    // Two cells are the handmill's own; the third is one alternative of a
    // cell the layout leaves open, and is not counted against it.
    expect(groupOf("blocks/mill/handmill", "Part of")).toEqual([
      { slug: "structures/core", title: "Furnace Core structure", count: 2 }
    ]);
    expect(groupOf("items/gear", "Part of")).toBeUndefined();
  });

  it("says a block one alternative of a cell stands in the structure, without a count", () => {
    // The fixture's coke brick fills no cell of its own; the furnace core
    // does, so it is counted.
    expect(groupOf("blocks/furnace/core", "Part of")).toEqual([
      { slug: "structures/core", title: "Furnace Core structure", count: 1 }
    ]);
  });

  it("gives an item its own numbers and a megablock its box and drive cell", () => {
    const beam = page("blocks/engine/beam").card?.facts;

    expect(beam?.size).toBe("1 x 1 x 3");
    expect(beam?.driveCell).toBe("0,0,1");
    expect(page("items/gear").card?.facts?.durability).toBe(240);
    expect(page("items/gear").card?.facts?.toolTier).toBe(3);
    expect(page("items/gear").card?.facts?.attackPower).toBe(1.5);
    expect(page("items/gear").card?.facts?.miningSpeed).toEqual([{ material: "wood", speed: 4 }]);
  });

  it("pairs a machine with the sub-machines of its own folder", () => {
    expect(groupOf("blocks/engine/beam", "Drives")).toEqual([
      { slug: "blocks/engine/pump", title: "Fluid Pump" }
    ]);
    expect(groupOf("blocks/engine/pump", "Driven by")).toEqual([
      { slug: "blocks/engine/beam", title: "Beam Engine" }
    ]);
  });

  it("names one station per kind of recipe under Made by, never the same caption twice", () => {
    expect(groupOf("blocks/mill/handmill", "Made by")).toEqual([
      { slug: "", title: "Grid recipe", anchor: "#made-by" }
    ]);
    expect(groupOf("items/fastener", "Made by")).toEqual([
      { slug: "", title: "Clay forming", anchor: "#made-by" },
      { slug: "", title: "Barrel recipe", anchor: "#made-by" }
    ]);
    // A smithing recipe and an alloy recipe, one line each, where the two
    // used to read "Gear, Gear".
    expect(groupOf("items/gear", "Made by")?.map((link) => link.title)).toEqual([
      "Smithing recipe",
      "Alloy recipe"
    ]);
    // A block raised in place says so beside its grid recipe.
    expect(groupOf("blocks/engine/beam", "Made by")?.map((link) => link.title)).toContain("Built in place");
  });

  it("points used-in at the output's page, and names a vanilla output without one", () => {
    expect(groupOf("items/gear", "Used in")).toEqual([
      { slug: "blocks/mill/handmill", title: "Hand Mill" },
      { slug: "items/pattern", title: "Plate Pattern and Rod Pattern" },
      { slug: "", title: "Iron ingot" }
    ]);
    expect(groupOf("blocks/mill/handmill", "Used in")).toBeUndefined();
  });

  it("links the mechanics whose covers name the family", () => {
    expect(groupOf("items/gear", "Guides")).toEqual([
      { slug: "mechanics/hot-blast", title: "Hot blast" }
    ]);
    expect(groupOf("blocks/mill/handmill", "Guides")).toBeUndefined();
  });
});

describe("a structure page's card", () => {
  it("names the starter block, the mechanics and the block families of its materials", () => {
    expect(groupOf("structures/core", "Starter block")).toEqual([
      { slug: "blocks/furnace/core", title: "Furnace Core" }
    ]);
    expect(groupOf("structures/core", "Guides")).toEqual([
      { slug: "mechanics/hot-blast", title: "Hot blast" }
    ]);
    // The starter block stands in its own group, not among the materials.
    // A row standing for a whole family of vanilla bricks is listed too,
    // linked to the page that explains "any".
    expect(groupOf("structures/core", "Materials")).toEqual([
      { slug: "notation", title: "any Refractory bricks" },
      { slug: "blocks/mill/handmill", title: "Hand Mill" },
      { slug: "blocks/pipes/outlet", title: "Pipe Outlet", route: "/current/smex/blocks/pipes/outlet/" }
    ]);
  });
});

describe("page order and titles", () => {
  it("tells two pages of one kind apart by their folder", () => {
    expect(page("blocks/canal/brick/bend").title).toBe("Canal (Bend), brick");
    expect(page("blocks/canal/cobblestone/bend").title).toBe("Canal (Bend), cobblestone");
    // The title a page carries is the title every link to it uses.
    expect(index.nav.find((group) => group.title === "Blocks")?.children.map((child) => child.title)).toContain(
      "Canal"
    );
  });

  it("falls back to the file's own stem, then to its whole path", () => {
    expect(
      disambiguate([
        { kind: "block", title: "Toolmold", relPath: "molds/plate" },
        { kind: "block", title: "Toolmold", relPath: "molds/rod" }
      ])
    ).toEqual(["Toolmold, plate", "Toolmold, rod"]);
    expect(
      disambiguate([
        { kind: "block", title: "Pipe", relPath: "iron/pipe" },
        { kind: "item", title: "Pipe", relPath: "steel/pipe" }
      ])
    ).toEqual(["Pipe", "Pipe"]);
    expect(
      disambiguate([
        { kind: "block", title: "Pipe", relPath: "a/iron/pipe" },
        { kind: "block", title: "Pipe", relPath: "b/iron/pipe" }
      ])
    ).toEqual(["Pipe, a/iron/pipe", "Pipe, b/iron/pipe"]);
  });

  it("titles and places a folder from the key's own _groups.md, and denies a link", async () => {
    const workspace = path.join(temp, "wiki-groups");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await writeFile(
      path.join(workspace, "wiki/pages/iiex/_groups.md"),
      "---\ngroups:\n  mill: Milling\n  furnace: Furnaces\norder: [mill, furnace]\nnolink: [Gear]\n---\n\nNotes.\n"
    );

    const built = await buildWorkspace(workspace);
    const blocks = built.nav.find((group) => group.title === "Blocks");

    expect(blocks?.children.map((child) => child.title)).toEqual(["Milling", "Furnaces", "Canal", "Engine"]);
    // A denied title is an ordinary word in prose wherever it appears.
    const core = built.pages.find((entry) => entry.slug === "blocks/furnace/core");
    expect(core?.html).not.toContain('class="auto-link">Gear');
  });

  it("places a structure by the order its own body gives it", async () => {
    const workspace = path.join(temp, "structure-order");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/structures/core.md");
    await writeFile(body, `---\norder: 3\n---\n\n${await readFile(body, "utf8")}`);

    const built = await buildWorkspace(workspace);
    expect(built.pages.find((entry) => entry.slug === "structures/core")?.title).toBe("Furnace Core structure");
    // The order reaches the sidebar, which is the only place it shows.
    expect(built.nav.find((group) => group.title === "Structures")?.children).toHaveLength(1);
  });

  it("points the sidebar's Home entry at the key's own index route", () => {
    const start = index.nav.find((group) => group.title === "Start");

    expect(start?.children[0]).toEqual({ title: "Home", slug: "", children: [] });
    expect(start?.children.some((child) => child.slug === "Home")).toBe(false);
  });

  it("marks a block, a megablock or an item a structure or a mechanic is named after", () => {
    expect(
      disambiguate(
        [
          { kind: "structure", title: "Bessemer converter", relPath: "converter/control" },
          { kind: "megablock", title: "Bessemer Converter", relPath: "converter/bessemer" },
          { kind: "item", title: "Hot blast", relPath: "blast" },
          { kind: "block", title: "Tuyere", relPath: "furnace/tuyere" }
        ],
        ["Hot blast"]
      )
    ).toEqual(["Bessemer converter", "Bessemer Converter (block)", "Hot blast (item)", "Tuyere"]);
  });

  it("orders the sidebar's groups by the mechanic that covers them, then by title", () => {
    const blocks = index.nav.find((group) => group.title === "Blocks");

    // The furnace core is covered by the ordered mechanic; nothing else is.
    expect(blocks?.children.map((child) => child.title)).toEqual(["Furnace", "Canal", "Engine", "Mill"]);
    expect(index.nav.map((group) => group.title)).toEqual(["Start", "Mechanics", "Structures", "Blocks", "Items"]);
  });
});

describe("a mechanic page", () => {
  it("takes its title and version from the frontmatter and never renders it", () => {
    expect(page("mechanics/hot-blast").title).toBe("Hot blast");
    expect(page("mechanics/hot-blast").version).toBe("0.9.8");
    expect(page("mechanics/hot-blast").html).not.toContain("covers:");
  });

  it("lists what it covers in its card, grouped by kind, and no longer in the body", () => {
    expect(page("mechanics/hot-blast").card?.groups).toEqual([
      { title: "Structures", links: [{ slug: "structures/core", title: "Furnace Core structure" }] },
      { title: "Blocks", links: [{ slug: "blocks/furnace/core", title: "Furnace Core" }] },
      { title: "Items", links: [{ slug: "items/gear", title: "Gear" }] }
    ]);
    expect(page("mechanics/hot-blast").html).not.toContain("Covers");
  });
});

describe("a block built in place", () => {
  it("gives one row per stage, numbered in build order, the free stage included", () => {
    const html = page("blocks/engine/beam").html;

    expect(html).toContain('<h2 id="built-in-place">Built in place');
    // The first stage rises with the block and takes nothing; the writers'
    // own stage tables count it, so the rows are the declared stages.
    expect(html).toContain("<tr><td>1</td><td>none</td></tr>");
    expect(html).toContain(
      '<tr><td>2</td><td>Plate <span class="recipe-variants">(Iron or Steel)</span> x 4, ' +
        '<a href="/current/iiex/items/gear/">Gear</a> x 2</td></tr>'
    );
    expect(html).toContain(
      '<tr><td>3</td><td>Plate <span class="recipe-variants">(Iron or Steel)</span> x 6</td></tr>'
    );
    expect(html).not.toContain("<td>4</td>");
  });

  it("adds every stage up, a stack that names a stored wildcard included", () => {
    // The third stage's `game:metalplate-{metal}` is the first stage's own
    // metal, so the two spellings are one line of 10.
    expect(page("blocks/engine/beam").html).toContain(
      '<p class="recipe-total">Needs: 10 Plate <span class="recipe-variants">(Iron or Steel)</span>, ' +
        '2 <a href="/current/iiex/items/gear/">Gear</a></p>'
    );
  });

  it("leaves a block that is not raised in place without the section", () => {
    expect(page("blocks/mill/handmill").html).not.toContain("built-in-place");
  });
});

describe("the note that amounts are defaults", () => {
  it("sends a key with no commands page to the notation page's cost levels", () => {
    const note =
      "<p class=\"recipe-note\">Amounts are the mod's defaults; the recipe-cost level changes them " +
      '(see <a href="/current/iiex/notation/#recipe-cost-levels">recipe cost levels</a>).</p>';

    expect(page("blocks/mill/handmill").html).toContain(note);
    expect(page("blocks/engine/beam").html).toContain(note);
    expect(page("notation").html).toContain('<h2 id="recipe-cost-levels">Recipe cost levels');
    expect(page("notation").html).toContain("/exmod recipes");
  });

  it("sends a key that writes one to its own commands page", async () => {
    const workspace = path.join(temp, "commands-page");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await writeFile(
      path.join(workspace, "wiki/pages/iiex/mechanics/commands.md"),
      "---\ntitle: Commands and config\norder: 9\n---\n\nEvery number is a config value.\n"
    );

    const built = await buildWorkspace(workspace);
    const handmill = built.pages.find((entry) => entry.slug === "blocks/mill/handmill");

    expect(handmill?.html).toContain(
      '(see <a href="/current/iiex/mechanics/commands/">Commands and config</a>)'
    );
  });

  it("leaves a key with no recipes without the note", async () => {
    const workspace = path.join(temp, "no-recipes-note");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await rm(path.join(workspace, "mods/iiex/assets/iiex/recipes"), { recursive: true });

    const bare = await buildWorkspace(workspace);
    const beam = bare.pages.find((entry) => entry.slug === "blocks/engine/beam");

    expect(beam?.html).toContain('<h2 id="built-in-place">Built in place');
    expect(beam?.html).not.toContain("recipe-note");
  });
});

describe("the recipe notation", () => {
  it("marks a wildcard ingredient any and links the word to the notation page", () => {
    const grid = page("blocks/mill/handmill").html;

    expect(grid).toContain('<a class="recipe-any" href="/current/iiex/notation/">any Iron hammer</a>');
    expect(page("notation").title).toBe("Reading this wiki");
    expect(page("notation").kind).toBe("wiki");
    expect(page("notation").html).toContain("any");
  });

  it("keeps a shared base's brackets balanced", () => {
    expect(sharedBase(["Refractory brick (Tier 1)", "Refractory brick (Tier 2)"])).toBe("Refractory brick");
    expect(sharedBase(["Iron plate", "Steel plate"])).toBe("Plate");
    expect(sharedBase(["Gear", "Gear wheel"])).toBe(null);
  });

  // Fails if the trailing comma of a shared prefix is kept, which reads "Cast iron anvil," as a title.
  it("strikes a trailing comma from a shared prefix", () => {
    expect(sharedBase(["Cast iron anvil, unfaced", "Cast iron anvil, steel"])).toBe("Cast iron anvil");
  });

  // Fails if two needs that read alike stay two entries, or a tool two codes name is listed twice.
  it("totals needs that read alike as one entry and a kept tool once", () => {
    const ingredient = (code: string, quantity: number, isTool = false): RecipeIngredient => ({
      symbol: null,
      type: "item",
      code,
      variantName: null,
      allowedVariants: [],
      quantity,
      litres: null,
      isTool,
      minRatio: null,
      maxRatio: null
    });
    const lang = { "item-stone-a": "Stone", "item-stone-b": "Stone", "item-tong-a": "Tongs", "item-tong-b": "Tongs", "item-bolt": "Bolt" };
    const context = {
      section: "current",
      key: "iiex",
      catalogue: { domain: "iiex", families: [], recipes: [], lang, gameLang: {} },
      slugs: new Map(),
      titles: new Map(),
      foreign: new Map(),
      notationSlug: null,
      costLevels: null
    } as unknown as RenderContext;
    const recipe = {
      kind: "smithing",
      ingredients: [
        ingredient("iiex:stone-a", 2),
        ingredient("iiex:stone-b", 3),
        ingredient("iiex:tong-a", 1, true),
        ingredient("iiex:tong-b", 1, true)
      ],
      pattern: null,
      outputCode: "iiex:bolt",
      outputCodes: ["iiex:bolt"],
      outputQuantity: 1
    } as unknown as Recipe;
    expect(totalsHtml(context, recipe)).toBe('<p class="recipe-total">Needs: 5 Stone, a Tongs (kept); makes 1 Bolt</p>');
  });

  it("strikes a separator word from a shared base and from each variant's label", () => {
    const names = ["Ratchet Brace - Iron", "Ratchet Brace - Steel"];
    expect(sharedBase(names)).toBe("Ratchet Brace");
    const lang = { "item-handdrill-iron": names[0], "item-handdrill-steel": names[1] };
    const context = { catalogue: { domain: "iiex", lang, gameLang: {} } } as unknown as RenderContext;
    expect(variantLabels(context, "iiex:handdrill-*", ["iron", "steel"], "Ratchet Brace")).toEqual([
      "Iron",
      "Steel"
    ]);
  });

  // Fails if a lang key that is itself a wildcard stops naming the codes it overlaps.
  it("names a vanilla wildcard from the wildcard lang keys it overlaps, with no spelling fallback", () => {
    const gameLang = { "block-planks-oak-*": "Oak planks", "block-planks-birch-*": "Birch planks" };
    const context = { catalogue: { domain: "iiex", lang: {}, gameLang, families: [] }, section: "current", key: "iiex", foreign: new Map(), selfSlug: "parts/x" } as unknown as RenderContext;
    takePrettifiedGameNames();
    expect(nameForCode(context, "game:planks-*-ud").text).toBe("Planks");
    expect(takePrettifiedGameNames()).toEqual([]);
  });

  // Fails if a wildcard whose variants the lang names but that share no base is recorded as unnamed.
  it("spells a vanilla wildcard whose variants share no base without recording it unnamed", () => {
    const gameLang = { "item-ingot-iron": "Iron ingot", "item-ingot-blistersteel": "Blister steel" };
    const context = { catalogue: { domain: "iiex", lang: {}, gameLang, families: [] }, section: "current", key: "iiex", foreign: new Map(), selfSlug: "parts/x" } as unknown as RenderContext;
    takePrettifiedGameNames();
    expect(nameForCode(context, "game:ingot-*").text).toBe("Ingot");
    expect(takePrettifiedGameNames()).toEqual([]);
    expect(nameForCode(context, "game:nothing-*").text).toBe("Nothing");
    expect(takePrettifiedGameNames()).toEqual(['game:nothing-* shows as "Nothing" on parts/x']);
  });

  // Fails if a vanilla code the game lang does not name stops reading the mod lang's `game:` entries.
  it("names a vanilla code from the mod lang's game: entry when the game lang lacks it", () => {
    const lang = { "game:item-workitem-cruciblesteel": "Work item (Crucible steel)" };
    const context = { catalogue: { domain: "iiex", lang, gameLang: {}, families: [] }, section: "current", key: "iiex", foreign: new Map(), selfSlug: "parts/x" } as unknown as RenderContext;
    takePrettifiedGameNames();
    expect(nameForCode(context, "game:workitem-cruciblesteel").text).toBe("Work item (Crucible steel)");
    expect(takePrettifiedGameNames()).toEqual([]);
  });

  // Fails if an ingredient that names a tag shows an empty name.
  it("names a tag ingredient by its tag", () => {
    expect(ingredientNameHtml({} as RenderContext, "tag:tool-chisel", [])).toBe("Chisel");
  });

  it("names an ingredient with allowed variants by the base the names share and the variants by theirs", () => {
    // "Iron plate" and "Steel plate", two of the metals the family has.
    expect(page("blocks/mill/handmill").html).toContain(
      'Plate <span class="recipe-variants">(Iron or Steel)</span> x 2'
    );
    expect(page("items/gear").html).toContain(
      '<strong>Smithing</strong>: Ingot <span class="recipe-variants">(Iron or Steel)</span> makes'
    );
  });

  it("reads an ingredient that takes every variant of its family as any, however few", () => {
    // Three tiers, and the recipe takes all three: the cell says so once.
    expect(page("blocks/mill/handmill").html).toContain(
      '<a class="recipe-any" href="/current/iiex/notation/">any Refractory bricks</a>'
    );
    expect(page("blocks/mill/handmill").html).not.toContain("Tier 1 or Tier 2");
  });

  it("reads an ingredient of more variants than a cell names as any of the family", () => {
    const html = page("items/rivet").html;

    expect(html).toContain('<a class="recipe-any" href="/current/iiex/notation/">any Stone</a> x 4');
    expect(html).not.toContain("andesite");
    expect(page("notation").html).toContain("more than three variants");
  });

  it("leaves a key with no recipes without a notation page", async () => {
    const built = await buildWorkspace(fixtureWorkspace);
    expect(built.pages.some((entry) => entry.slug === "notation")).toBe(true);

    const workspace = path.join(temp, "no-recipes");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await rm(path.join(workspace, "mods/iiex/assets/iiex/recipes"), { recursive: true });

    const bare = await buildWorkspace(workspace);
    expect(bare.pages.some((entry) => entry.slug === "notation")).toBe(false);
  });
});

describe("a hand-written body", () => {
  it("splits at its first heading, a fenced block's hashes aside", () => {
    expect(splitLead("Lead text.\n\n```sh\n# not a heading\n```\n\n## Real\n\nBody.\n")).toEqual({
      lead: "Lead text.\n\n```sh\n# not a heading\n```",
      rest: "## Real\n\nBody."
    });
    expect(splitLead("All lead.\n")).toEqual({ lead: "All lead.", rest: "" });
  });

  it("warns when its name is no page's slug", async () => {
    const workspace = path.join(temp, "orphan-body");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const dir = path.join(workspace, "wiki/pages/iiex/blocks");
    await mkdir(dir, { recursive: true });
    await writeFile(path.join(dir, "typo.md"), "Notes for a block of no such name.\n");

    await buildWorkspace(workspace);

    expect(
      warnings.filter((warning) => warning.startsWith("hand-written body matches no block or item"))
    ).toHaveLength(1);
    expect(warnings.some((warning) => warning.endsWith("blocks/typo.md"))).toBe(true);
  });

  it("is silent when it names a page", async () => {
    const built = await buildWorkspace(fixtureWorkspace);

    expect(built.pages.some((entry) => entry.slug === "structures/core")).toBe(true);
    expect(warnings.some((warning) => warning.startsWith("hand-written body"))).toBe(false);
  });
});

describe("interaction hints", () => {
  it("prints the keys a body claims first, then the ones the family's code names", async () => {
    const workspace = path.join(temp, "claimed-hints");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/blocks/furnace/core.md");
    await writeFile(
      body,
      `---\nhints: [blockhelp-furnace-check, blockhelp-furnace-vent]\n---\n\n${await readFile(body, "utf8")}`
    );

    const built = await buildWorkspace(workspace);
    const html = built.pages.find((entry) => entry.slug === "blocks/furnace/core")?.html ?? "";

    expect(html.indexOf("Right-click to check the charge")).toBeGreaterThan(-1);
    expect(html.indexOf("Right-click to check the charge")).toBeLessThan(
      html.indexOf("Right-click to light the furnace")
    );
    // A key the mod's lang carries no line for names the body that claims it.
    expect(
      warnings.some(
        (warning) =>
          warning.startsWith("hand-written body blocks/furnace/core.md") &&
          warning.includes("blockhelp-furnace-vent")
      )
    ).toBe(true);
    // The claimed key has left the orphan list; the one an item's code names
    // and no block's does is still on it.
    const orphans = warnings.filter((warning) => warning.startsWith("interaction hints"));
    expect(orphans).toHaveLength(1);
    expect(orphans[0]).toContain("blockhelp-plate-press");
    expect(orphans[0]).toContain("blockhelp-tap-toggle");
    expect(orphans[0]).not.toContain("blockhelp-furnace-check");
  });
});

describe("the card's variants row", () => {
  it("lists one code per choice and counts the facings in the summary", async () => {
    const workspace = path.join(temp, "oriented-choices");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await writeFile(
      path.join(workspace, "mods/iiex/assets/iiex/blocktypes/engine/pump.json"),
      JSON.stringify({
        code: "fluidpump",
        variantgroups: [
          { code: "material", states: ["iron", "steel"] },
          { code: "side", loadFromProperties: "abstract/horizontalorientation" }
        ],
        maxstacksize: 1,
        blockmaterial: "Metal"
      })
    );

    const built = await buildWorkspace(workspace);
    const facts = built.pages.find((entry) => entry.slug === "blocks/engine/pump")?.card?.facts;

    expect(facts?.variants).toEqual([{ name: "Fluid Pump", codes: ["fluidpump-iron", "fluidpump-steel"] }]);
    // The side group's states are the game's own, so the catalogue counts the
    // two codes it can expand and the summary counts the facings.
    expect(facts?.variantCount).toBe(2);
    expect(facts?.variantSummary).toBe("iron or steel, in 4 orientations chosen as you place it");
  });
});

describe("a block laid by a layout", () => {
  // Fails if the card's size is read from the fillers of a block that a layout lays.
  it("gives the card the layout's box", async () => {
    const workspace = path.join(temp, "laid-card");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const assets = path.join(workspace, "mods/iiex/assets/iiex");
    await writeFile(
      path.join(assets, "blocktypes/engine/pump.json"),
      JSON.stringify({
        code: "fluidpump",
        maxstacksize: 1,
        attributes: { layout: "iiex:pump", fillerOffsets: [{ x: 1, y: 0, z: 0 }] }
      })
    );
    await mkdir(path.join(assets, "layouts"), { recursive: true });
    await writeFile(path.join(assets, "layouts/pump.json"), JSON.stringify({ cells: [{ at: [0, 0, 0] }, { at: [4, 1, 2] }] }));

    const built = await buildWorkspace(workspace);

    expect(built.pages.find((entry) => entry.slug === "blocks/engine/pump")?.card?.facts?.size).toBe("5 x 3 x 2");
  });
});

describe("a recipe whose output the family's codes do not spell out", () => {
  it("makes the family the game's own segment names, and links it from both sides", async () => {
    const workspace = path.join(temp, "patterned-output");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const blocks = path.join(workspace, "mods/iiex/assets/iiex/blocktypes/slag");
    await mkdir(blocks, { recursive: true });
    await writeFile(
      path.join(blocks, "pathstairs.json"),
      JSON.stringify({
        code: "pathstairs",
        variantgroups: [
          { code: "updown", states: ["up"] },
          { loadFromProperties: "game:abstract/horizontalorientation" },
          { code: "cover", states: ["free", "snow"] }
        ],
        maxstacksize: 64
      })
    );
    await writeFile(
      path.join(workspace, "mods/iiex/assets/iiex/recipes/grid/pathstairs.json"),
      JSON.stringify([
        {
          ingredientPattern: "G",
          ingredients: { G: { type: "item", code: "iiex:gear-iron", quantity: 1 } },
          width: 1,
          height: 1,
          // The game's own code, the facing in the middle of it: no variant
          // this catalogue expands is spelled that way.
          output: { type: "block", code: "iiex:pathstairs-up-north-free", quantity: 1 }
        }
      ])
    );

    const built = await buildWorkspace(workspace);
    const stairs = built.pages.find((entry) => entry.slug === "blocks/slag/pathstairs");
    const gear = built.pages.find((entry) => entry.slug === "items/gear");

    expect(stairs?.html).toContain('<h2 id="made-by">Made by');
    // The card entry links the page the recipe's own output row links.
    expect(gear?.card?.groups.find((group) => group.title === "Used in")?.links).toContainEqual({
      slug: "blocks/slag/pathstairs",
      title: "Pathstairs"
    });
    expect(warnings.some((warning) => warning.startsWith("recipe output"))).toBe(false);
  });

  it("warns when a recipe of the mod's own domain makes no page at all", async () => {
    const workspace = path.join(temp, "unpaged-output");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    await writeFile(
      path.join(workspace, "mods/iiex/assets/iiex/recipes/grid/ghost.json"),
      JSON.stringify([
        {
          ingredientPattern: "G",
          ingredients: { G: { type: "item", code: "iiex:gear-iron", quantity: 1 } },
          width: 1,
          height: 1,
          output: { type: "item", code: "iiex:nosuchthing", quantity: 1 }
        }
      ])
    );

    await buildWorkspace(workspace);

    expect(
      warnings.some(
        (warning) => warning.startsWith('recipe output "iiex:nosuchthing"') && warning.includes("no page of iiex")
      )
    ).toBe(true);
  });
});

describe("two recipes that draw the same table", () => {
  it("draws one of them, and captions the rest by a cell the reader sees", async () => {
    const workspace = path.join(temp, "twin-recipes");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const plate = (metal: string) => ({ type: "item", code: `game:metalplate-${metal}`, quantity: 2 });
    const gear = { type: "item", code: "iiex:gear-iron", quantity: 1 };
    // Declared and never placed: the pattern names no cell for it.
    const spare = { type: "item", code: "game:stick", quantity: 4 };
    const recipe = (ingredients: unknown): unknown => ({
      ingredientPattern: "PG",
      ingredients,
      width: 2,
      height: 1,
      output: { type: "block", code: "iiex:fluidpump-north", quantity: 1 }
    });
    await writeFile(
      path.join(workspace, "mods/iiex/assets/iiex/recipes/grid/pump.json"),
      JSON.stringify([
        recipe({ P: plate("iron"), G: gear }),
        recipe({ S: spare, P: plate("iron"), G: gear }),
        recipe({ S: spare, P: plate("steel"), G: gear })
      ])
    );

    const built = await buildWorkspace(workspace);
    const pump = built.pages.find((entry) => entry.slug === "blocks/engine/pump");
    const html = pump?.html ?? "";

    // Three recipes, two drawings: the twin that only declares a spare
    // symbol renders identically and is drawn once.
    expect((html.match(/<table class="recipe"/g) ?? []).length).toBe(2);
    expect(html).toContain("<caption>Fluid Pump, with iron plates</caption>");
    expect(html).toContain("<caption>Fluid Pump, with steel plates</caption>");
    // The caption never names a symbol the grid leaves out.
    expect(html).not.toContain("stick");
    expect(pump?.card?.groups.find((group) => group.title === "Made by")?.links).toEqual([
      { slug: "", title: "Two grid recipes", anchor: "#made-by" }
    ]);
  });
});

describe("a page's source", () => {
  it("names the markdown file behind a wiki or a mechanic page", () => {
    expect(page("Home").source).toBe("wiki/pages/iiex/Home.md");
    expect(page("mechanics/hot-blast").source).toBe("wiki/pages/iiex/mechanics/hot-blast.md");
  });

  it("names the mod's lang file behind a structure, block, megablock or item page", () => {
    expect(page("structures/core").source).toBe("mods/iiex/assets/iiex/lang/en.json");
    expect(page("blocks/furnace/core").source).toBe("mods/iiex/assets/iiex/lang/en.json");
    expect(page("blocks/engine/beam").source).toBe("mods/iiex/assets/iiex/lang/en.json");
    expect(page("items/gear").source).toBe("mods/iiex/assets/iiex/lang/en.json");
  });

  it("carries no source for a page the build generates whole, like the notation page", () => {
    expect(page("notation").source).toBeUndefined();
  });
});
