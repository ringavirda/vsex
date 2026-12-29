import { describe, expect, it, beforeAll, afterAll } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const groupWorkspace = path.resolve(here, "fixtures/gallery-group-workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;
let stubLog: string;

async function calls(): Promise<string[]> {
  return (await readFile(stubLog, "utf8")).trim().split("\n").filter(Boolean);
}

async function buildWorkspace(workspace: string): Promise<{ index: PageIndex; warnings: string[] }> {
  const outDir = path.join(temp, `out-${path.basename(workspace)}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${path.basename(workspace)}`),
    shapesCommand: stub
  });
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  return { index, warnings: result.warnings };
}

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-galleries-"));
  stubLog = path.join(temp, "calls.log");
  await writeFile(stubLog, "");
  process.env["STUB_LOG"] = stubLog;
});

afterAll(async () => {
  delete process.env["STUB_LOG"];
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

describe("gallery: variants", () => {
  it("draws every variant of the family, with what makes it and what it feeds", async () => {
    const workspace = path.join(temp, "gallery-variants");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/items/pattern.md");
    await mkdir(path.dirname(body), { recursive: true });
    await writeFile(body, "---\ngallery: variants\n---\n\nCast one part per pattern.\n");
    resetRenderCacheForTest();

    try {
      const { index, warnings } = await buildWorkspace(workspace);
      const html = index.pages.find((page) => page.slug === "items/pattern")?.html ?? "";

      expect(html).toContain('<table class="gallery">');
      expect(html).toContain("Plate Pattern");
      expect(html).toContain("Rod Pattern");
      // Each variant is made by its own recipe (a diagram plus a gear).
      const rows = html.slice(html.indexOf('<table class="gallery">'));
      expect(rows).toContain("Plate Diagram");
      expect(rows).toContain("Rod Diagram");
      expect(warnings.some((warning) => warning.includes("gallery render"))).toBe(false);

      // One render call per variant, not just the family's representative.
      const items = (await calls()).filter((line) => line.includes("itemtypes/pattern.json"));
      expect(items.some((line) => line.includes("--variant pattern-plate"))).toBe(true);
      expect(items.some((line) => line.includes("--variant pattern-rod"))).toBe(true);
    } finally {
      resetRenderCacheForTest();
    }
  });
});

describe("gallery_group and gallery_made_by", () => {
  it("collapses to one row per state of the group, filling Made by and Used in for what recipes cannot", async () => {
    const workspace = path.join(temp, "gallery-group");
    await cp(groupWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/items/castmold.md");
    await mkdir(path.dirname(body), { recursive: true });
    await writeFile(
      body,
      [
        "---",
        "gallery: variants",
        "gallery_group: type",
        'gallery_made_by: "It is made at the [[Fastener]]."',
        "---",
        "",
        "Cast one part per mold."
      ].join("\n")
    );
    resetRenderCacheForTest();

    try {
      const { index, warnings } = await buildWorkspace(workspace);
      const html = index.pages.find((page) => page.slug === "items/castmold")?.html ?? "";
      const gallery = html.slice(html.indexOf('<table class="gallery">'));

      // One row per type, the representative wood (birch) kept through both,
      // not one row per type times wood.
      expect(gallery.match(/<td><figure/g)).toHaveLength(2);
      expect(gallery).toContain("Heavy Mold");
      expect(gallery).toContain("Light Mold");

      // The heavy mold answers to its own grid recipe; the light one answers
      // to none, and the gallery_made_by line fills its cell instead, its own
      // wiki link resolved rather than left as bracket text.
      expect(gallery).toContain('<table class="recipe">');
      expect(gallery).toContain('<a href="/current/iiex/items/fastener/">Fastener</a>');
      expect(gallery).not.toContain("[[Fastener]]");

      // The light mold casts a gear, at the cell its size names.
      expect(gallery).toContain('Casts <a href="/current/iiex/items/gear/">Gear</a> at the sand casting cell.');

      expect(
        warnings.some((warning) => warning.includes("gallery_made_by") || warning.includes("gallery_group"))
      ).toBe(false);
    } finally {
      resetRenderCacheForTest();
    }
  });

  it("warns and leaves the gallery uncollapsed when gallery_group names no variant group", async () => {
    const workspace = path.join(temp, "gallery-group-unknown");
    await cp(groupWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/items/castmold.md");
    await mkdir(path.dirname(body), { recursive: true });
    await writeFile(body, "---\ngallery: variants\ngallery_group: color\n---\n\nCast one part per mold.\n");
    resetRenderCacheForTest();

    try {
      const { index, warnings } = await buildWorkspace(workspace);
      const html = index.pages.find((page) => page.slug === "items/castmold")?.html ?? "";
      const gallery = html.slice(html.indexOf('<table class="gallery">'));

      // No group answers "color", so every one of the four variants keeps
      // its own row.
      expect(gallery.match(/<td><figure/g)).toHaveLength(4);
      expect(warnings.some((warning) => warning.includes('gallery_group "color"'))).toBe(true);
    } finally {
      resetRenderCacheForTest();
    }
  });
});

describe("gallery: elements", () => {
  it("draws the family once per entry with only its own shape elements, beside its product", async () => {
    const workspace = path.join(temp, "gallery-elements");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const body = path.join(workspace, "wiki/pages/iiex/blocks/engine/beam.md");
    await mkdir(path.dirname(body), { recursive: true });
    await writeFile(
      body,
      [
        "---",
        "gallery: elements",
        "gallery_elements:",
        '  - label: "Bed"',
        '    elements: ["Root/Bed/*"]',
        '    product: ""',
        '  - label: "Beam"',
        '    elements: ["Root/Beam/*"]',
        '    product: "iiex:gear-iron"',
        "---",
        ""
      ].join("\n")
    );
    resetRenderCacheForTest();

    try {
      const { index, warnings } = await buildWorkspace(workspace);
      const html = index.pages.find((page) => page.slug === "blocks/engine/beam")?.html ?? "";

      expect(html).toContain('<table class="gallery">');
      expect(html).toContain("Bed");
      expect(html).toContain("Beam");
      expect(html).toContain('<a href="/current/iiex/items/gear/">Gear</a>');
      expect(warnings.some((warning) => warning.includes("gallery render"))).toBe(false);

      const lines = (await calls()).filter((line) => line.includes("engine/beam.json"));
      expect(lines.some((line) => line.includes("--selective Root/Bed/*"))).toBe(true);
      expect(lines.some((line) => line.includes("--selective Root/Beam/*"))).toBe(true);
    } finally {
      resetRenderCacheForTest();
    }
  });
});
