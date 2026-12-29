import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, readdir, readFile, rm, stat, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { resetArtDigestsForTest } from "../src/cache.js";
import { renderShape, resetShapeCacheForTest, type ShapeOptions } from "../src/shape.js";
import { adoptShared, publishShared, sharedRenderRoot } from "../src/sharedCache.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

let root: string;
let shapeFile: string;
let stubLog: string;

function lane(name: string): ShapeOptions {
  return { shapeDirs: [path.join(root, "wiki/drawings")], treeRoot: root, publicDir: path.join(root, name), shapesCommand: stub, gameInstall: "/games/1.22", warnings: [] };
}

async function renderCalls(): Promise<number> {
  return (await readFile(stubLog, "utf8")).split("\n").filter((line) => line.startsWith("render ")).length;
}

beforeEach(async () => {
  resetShapeCacheForTest();
  resetArtDigestsForTest();
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-sharedcache-"));
  await mkdir(path.join(root, "wiki/drawings"), { recursive: true });
  shapeFile = path.join(root, "wiki/drawings", "valve.json");
  await writeFile(shapeFile, '{"textures":{"a":"block/metal/iron"}}');
  stubLog = path.join(root, "calls.log");
  await writeFile(stubLog, "");
  process.env["STUB_LOG"] = stubLog;
});

afterEach(async () => {
  delete process.env["STUB_LOG"];
  delete process.env["STUB_MISSING_TEXTURES"];
  await rm(root, { recursive: true, force: true });
});

describe("sharedRenderRoot", () => {
  // Fails if the override is ignored or an empty value is believed.
  it("is EXWIKI_RENDER_CACHE, else the home cache", () => {
    expect(sharedRenderRoot({ EXWIKI_RENDER_CACHE: "/x/y" })).toBe("/x/y");
    expect(sharedRenderRoot({ EXWIKI_RENDER_CACHE: "" })).toBe(path.join(os.homedir(), ".cache", "exwiki", "renders"));
    expect(sharedRenderRoot({})).toBe(path.join(os.homedir(), ".cache", "exwiki", "renders"));
  });
});

describe("shared render cache", () => {
  // Fails if a lane with an empty publicDir draws what the shared cache holds, or the files are copied instead of linked.
  it("serves a hit from another lane without calling the renderer, hard-linked", async () => {
    const first = await renderShape(shapeFile, "iso", lane("a"));
    expect(await renderCalls()).toBe(1);
    resetShapeCacheForTest();
    const second = await renderShape(shapeFile, "iso", lane("b"));

    expect(await renderCalls()).toBe(1);
    expect(second.manifest).toEqual(first.manifest);
    const name = second.manifest.published[0]!;
    const [a, b] = [await stat(path.join(first.dir, name)), await stat(path.join(second.dir, name))];
    expect(b.ino).toBe(a.ino);
    expect(b.size).toBeGreaterThan(0);
  });

  // Fails if the key ignores the shape's bytes or the views: a changed input must draw again.
  it("misses when the shape or the views change", async () => {
    await renderShape(shapeFile, "iso", lane("a"));
    resetShapeCacheForTest();
    await writeFile(shapeFile, '{"textures":{"a":"block/metal/steel"}}');
    await renderShape(shapeFile, "iso", lane("b"));
    expect(await renderCalls()).toBe(2);
    resetShapeCacheForTest();
    await renderShape(shapeFile, "iso,south", lane("c"));
    expect(await renderCalls()).toBe(3);
  });

  // Fails if a texture's bytes stay out of the key: a repainted texture would serve the old picture.
  it("misses when a texture the shape names changes", async () => {
    const texture = path.join(root, "mods", "m", "assets", "d", "textures", "t.png");
    await mkdir(path.dirname(texture), { recursive: true });
    await writeFile(shapeFile, '{"textures":{"a":"d:t"}}');
    await writeFile(texture, "one");
    await renderShape(shapeFile, "iso", lane("a"));
    resetShapeCacheForTest();
    await writeFile(texture, "two");
    await renderShape(shapeFile, "iso", lane("b"));

    expect(await renderCalls()).toBe(2);
  });

  // Fails if a picture drawn short of textures is filed: another lane would be served it though they may exist there.
  it("does not file a render drawn without textures", async () => {
    process.env["STUB_MISSING_TEXTURES"] = "a";
    await renderShape(shapeFile, "iso", lane("a"));

    expect(await readdir(sharedRenderRoot()).catch(() => [])).toEqual([]);
  });

  // Fails if two runs filing one hash can leave a half directory, mix their files, or leave a temporary one behind.
  it("leaves one complete directory when two renders of a hash finish together", async () => {
    const dirs = ["a", "b"].map((name) => path.join(root, name));
    for (const dir of dirs) {
      await mkdir(dir, { recursive: true });
      await writeFile(path.join(dir, "valve.json"), '{"missingTextures":[]}');
      await writeFile(path.join(dir, "valve-iso.png"), path.basename(dir).repeat(10000));
    }
    await Promise.all(dirs.map((dir) => publishShared("h1", dir, "valve")));

    const shared = sharedRenderRoot();
    expect(await readdir(shared)).toEqual(["h1"]);
    const png = await readFile(path.join(shared, "h1", "valve-iso.png"), "utf8");
    expect(["a".repeat(10000), "b".repeat(10000)]).toContain(png);
    expect(await readdir(path.join(shared, "h1"))).toEqual(["valve-iso.png", "valve.json"]);
  });

  // Fails if a lane's own finished directory is replaced by the shared one, or an absent hash reports a hit.
  it("adopts only a hash the shared root holds, and keeps a finished local directory", async () => {
    const dir = path.join(root, "lane", "h2");
    expect(await adoptShared("h2", dir, "valve")).toBe(false);

    await mkdir(dir, { recursive: true });
    await writeFile(path.join(dir, "valve.json"), '{"missingTextures":[]}');
    await writeFile(path.join(dir, "mine.txt"), "mine");
    expect(await adoptShared("h2", dir, "valve")).toBe(true);
    expect(await readdir(dir)).toContain("mine.txt");
  });
});
