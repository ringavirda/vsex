import { describe, expect, it, beforeAll, afterAll, beforeEach } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import { resetShapeCacheForTest } from "../src/shape.js";
import type { PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;
let workspace: string;
let stubLog: string;

async function calls(): Promise<string[]> {
  return (await readFile(stubLog, "utf8")).trim().split("\n").filter(Boolean);
}

async function listDrawings(rows: string): Promise<void> {
  const file = path.join(workspace, "wiki/pages/iiex/_drawings.md");
  await writeFile(file, `---\ndrawings:\n${rows}---\n\nNotes.\n`);
}

async function buildWorkspace(): Promise<{ index: PageIndex; errors: string[] }> {
  const outDir = path.join(temp, "out");
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, "renders"),
    shapesCommand: stub
  });
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  return { index, errors: result.errors };
}

function html(index: PageIndex, slug: string): string {
  return index.pages.find((page) => page.slug === slug)?.html ?? "";
}

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-drawings-"));
  stubLog = path.join(temp, "calls.log");
  process.env["STUB_LOG"] = stubLog;
});

afterAll(async () => {
  delete process.env["STUB_LOG"];
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

beforeEach(async () => {
  resetRenderCacheForTest();
  resetShapeCacheForTest();
  await rm(path.join(temp, "renders"), { recursive: true, force: true });
  await writeFile(stubLog, "");
  workspace = path.join(temp, "workspace");
  await rm(workspace, { recursive: true, force: true });
  await cp(fixtureWorkspace, workspace, { recursive: true });
  await mkdir(path.join(workspace, "wiki/drawings/furnaces"), { recursive: true });
  await writeFile(path.join(workspace, "wiki/drawings/furnaces/core-proposed.json"), "{}");
});

describe("_drawings.md", () => {
  // Fails if a listed page is still drawn from the mod's own definition, or the drawing is not drawn in every main view.
  it("draws a listed page from its drawing in the block figure's markup", async () => {
    await listDrawings("  blocks/furnace/core: furnaces/core-proposed.json\n");
    const { index, errors } = await buildWorkspace();
    const page = html(index, "blocks/furnace/core");

    expect(errors).toEqual([]);
    expect(page).toContain('<figure class="block-render">');
    expect(page).toMatch(/src="\/renders\/[0-9a-f]{12}\/core-proposed-iso\.[0-9a-f]{8}\.png"/);
    expect(page).toContain("core-proposed-up.");
    const lines = await calls();
    expect(lines.filter((line) => line.startsWith("render ") && line.includes("core-proposed.json"))).toHaveLength(1);
    expect(lines.some((line) => line.startsWith("block ") && line.includes("furnace/core.json"))).toBe(false);
  });

  // Fails if a row's own selective list is not what the tool is asked to draw, or the blocktype's list replaces it.
  it("draws a row by the patterns it lists", async () => {
    await listDrawings("  blocks/furnace/core: furnaces/core-proposed.json selective=Bed/*,Rim/*,RimLow\n");
    const { errors } = await buildWorkspace();

    expect(errors).toEqual([]);
    const line = (await calls()).find((entry) => entry.startsWith("render ") && entry.includes("core-proposed.json"));
    expect(line).toContain("--selective Bed/*,Rim/*,RimLow");
  });

  // Fails if a row with a word that is not selective= is drawn anyway.
  it("fails the build naming a row with a word it does not know", async () => {
    await listDrawings("  blocks/furnace/core: furnaces/core-proposed.json whole\n");
    const { errors } = await buildWorkspace();

    expect(errors).toEqual([expect.stringContaining("a row is a path and at most selective=")]);
  });

  // Fails if every page is drawn from the table, whatever its slug.
  it("draws an unlisted page from the mod's own definition", async () => {
    await listDrawings("  blocks/furnace/core: furnaces/core-proposed.json\n");
    const { index } = await buildWorkspace();
    const page = html(index, "blocks/engine/pump");

    expect(page).toContain('<figure class="block-render');
    expect(page).not.toContain("core-proposed");
    expect((await calls()).some((line) => line.startsWith("block ") && line.includes("engine/pump.json"))).toBe(true);
  });

  // Fails if a row whose drawing is not a file is skipped or only warned.
  it("fails the build naming a row whose drawing is missing", async () => {
    await listDrawings("  blocks/furnace/core: furnaces/none-proposed.json\n");
    const { errors } = await buildWorkspace();

    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain("_drawings.md: blocks/furnace/core: furnaces/none-proposed.json");
    expect(errors[0]).toContain("drawing is missing");
  });

  // Fails if a row naming no page of the key is ignored.
  it("fails the build naming a row whose slug is no page of the key", async () => {
    await listDrawings("  blocks/furnace/nothing: furnaces/core-proposed.json\n");
    const { errors } = await buildWorkspace();

    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain("_drawings.md: blocks/furnace/nothing: furnaces/core-proposed.json");
    expect(errors[0]).toContain('no page "blocks/furnace/nothing"');
  });

  // Fails if a structure page's slug is rejected as unknown.
  it("accepts the slug of a structure page", async () => {
    await listDrawings("  structures/core: furnaces/core-proposed.json\n");
    const { errors } = await buildWorkspace();

    expect(errors).toEqual([]);
  });

  // Fails if a drawing of a single block is drawn whole, with every alternative part of its file, instead of by the
  // block's own selectiveElements.
  it("draws a single block's drawing by the selectiveElements of its blocktype", async () => {
    const pump = path.join(workspace, "mods/iiex/assets/iiex/blocktypes/engine/pump.json");
    await writeFile(
      pump,
      `{ code: "fluidpump", variantgroups: [{ code: "side", states: ["n", "e"] }],
        shapeByType: { "*-n": { base: "iiex:x", selectiveElements: ["Shaft/*", "Hub/*"] }, "*-e": { base: "iiex:x", selectiveElements: ["Other/*"] } } }`
    );
    await writeFile(path.join(workspace, "wiki/drawings/furnaces/pump-proposed.json"), "{}");
    await listDrawings("  blocks/engine/pump: furnaces/pump-proposed.json\n");
    await buildWorkspace();

    const drawn = (await calls()).filter((line) => line.startsWith("render ") && line.includes("pump-proposed.json"));
    expect(drawn).toHaveLength(1);
    expect(drawn[0]).toContain("--selective Shaft/*,Hub/*");
  });

  // Fails if a machine block's drawing is narrowed to the one block's list, dropping the parts other blocks draw.
  it("draws a block that claims filler cells whole", async () => {
    const core = path.join(workspace, "mods/iiex/assets/iiex/blocktypes/furnace/core.json");
    const text = await readFile(core, "utf8");
    await writeFile(core, text.replace("maxstacksize: 1,", 'maxstacksize: 1, shape: { base: "iiex:x", selectiveElements: ["Base/*"] },'));
    await listDrawings("  blocks/furnace/core: furnaces/core-proposed.json\n");
    await buildWorkspace();

    const drawn = (await calls()).filter((line) => line.startsWith("render ") && line.includes("core-proposed.json"));
    expect(drawn).toHaveLength(1);
    expect(drawn[0]).not.toContain("--selective");
  });
});
