import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, readdir, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { resetArtDigestsForTest } from "../src/cache.js";
import { BLOCK_PPU, BLOCK_VIEWS, renderBlock, resetRenderCacheForTest } from "../src/renders.js";
import { resetSchematicCacheForTest, schematicLegend } from "../src/schematic.js";
import { renderShape, renderShapeAnimation, resetShapeCacheForTest, type ShapeOptions } from "../src/shape.js";

const stub = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "fixtures/stub-exlib-shapes.mjs");

let root: string;
let publicDir: string;

beforeEach(async () => {
  resetArtDigestsForTest();
  resetRenderCacheForTest();
  resetSchematicCacheForTest();
  resetShapeCacheForTest();
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-stem-"));
  publicDir = path.join(root, "renders");
  process.env["STUB_LOG"] = path.join(root, "calls.log");
});

afterEach(async () => {
  delete process.env["STUB_LOG"];
  await rm(root, { recursive: true, force: true });
});

// Two files of the same bytes, named `one` and `two`.
async function twins(content: string): Promise<[string, string]> {
  const files: [string, string] = [path.join(root, "one.json"), path.join(root, "two.json")];
  for (const file of files) await writeFile(file, content);
  return files;
}

// The manifests under the render directories, by name: one for each shape that kept its own.
async function manifests(): Promise<string[]> {
  const found: string[] = [];
  for (const dir of await readdir(publicDir)) {
    found.push(...(await readdir(path.join(publicDir, dir))).filter((name) => name === "one.json" || name === "two.json"));
  }
  return found.sort();
}

function shapeOptions(): ShapeOptions {
  return { shapeDirs: null, treeRoot: root, publicDir, shapesCommand: stub, gameInstall: "/games/1.22", warnings: [] };
}

describe("shapes of the same bytes under two names", () => {
  it("each keep their own still pictures", async () => {
    const [one, two] = await twins('{"textures":{}}');

    await renderShape(one, "iso", shapeOptions());
    await renderShape(two, "iso", shapeOptions());

    expect(await manifests()).toEqual(["one.json", "two.json"]);
  });

  it("each keep their own animation", async () => {
    const [one, two] = await twins('{"textures":{}}');

    await renderShapeAnimation(one, "cycle", [0, 1], 2, shapeOptions());
    await renderShapeAnimation(two, "cycle", [0, 1], 2, shapeOptions());

    expect(await manifests()).toEqual(["one.json", "two.json"]);
  });

  it("each keep their own block render", async () => {
    const [one, two] = await twins('{"code":"thing"}');
    const options = { publicDir, shapesCommand: stub, views: BLOCK_VIEWS, ppu: BLOCK_PPU };

    await renderBlock(one, null, options);
    await renderBlock(two, null, options);

    expect(await manifests()).toEqual(["one.json", "two.json"]);
  });

  it("each keep their own schematic", async () => {
    for (const name of ["one", "two"]) {
      const workspaceRoot = path.join(root, `ws-${name}`);
      const blocktypes = path.join(workspaceRoot, "mods", "iiex", "assets", "iiex", "blocktypes");
      await mkdir(blocktypes, { recursive: true });
      await writeFile(path.join(blocktypes, `${name}.json`), '{"code":"thing"}');
      await schematicLegend("iiex:thing", "plan", undefined, { workspaceRoot, publicDir, shapesCommand: stub, warnings: [] });
    }

    expect(await manifests()).toEqual(["one.json", "two.json"]);
  });
});
