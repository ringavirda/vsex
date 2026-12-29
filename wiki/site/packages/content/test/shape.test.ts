import { describe, expect, it, beforeEach, afterEach } from "vitest";
import { link, mkdir, mkdtemp, readdir, readFile, rm, symlink, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { renderMarkdown } from "../src/markdown.js";
import { resetArtDigestsForTest } from "../src/cache.js";
import sharp from "sharp";
import { recordRenders } from "../src/renderPool.js";
import {
  findClip,
  parseFrameCount,
  resetShapeCacheForTest,
  sampleFrames,
  type ShapeOptions
} from "../src/shape.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const links = { section: "preview" as const, key: "iiex", validSlugs: new Set<string>(), warnings: [] as string[] };

let root: string;
let drawings: string;
let stubLog: string;
let shape: ShapeOptions;

async function calls(): Promise<string[]> {
  return (await readFile(stubLog, "utf8")).trim().split("\n").filter((line) => line.startsWith("render "));
}

async function render(source: string, options: ShapeOptions = shape): Promise<string> {
  return (await renderMarkdown(source, links, undefined, undefined, options)).html;
}

beforeEach(async () => {
  resetShapeCacheForTest();
  resetArtDigestsForTest();
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-shape-"));
  drawings = path.join(root, "wiki/drawings");
  await mkdir(path.join(drawings, "shapes-finished"), { recursive: true });
  await writeFile(path.join(drawings, "shapes-finished", "valve.json"), '{"textures":{"a":"block/metal/iron"}}');
  stubLog = path.join(root, "calls.log");
  await writeFile(stubLog, "");
  process.env["STUB_LOG"] = stubLog;
  links.warnings.length = 0;
  shape = { shapeDirs: [drawings], treeRoot: root, publicDir: path.join(root, "renders"), shapesCommand: stub, gameInstall: "/games/1.22", warnings: links.warnings };
});

afterEach(async () => {
  delete process.env["STUB_LOG"];
  delete process.env["STUB_INPUT_LOG"];
  delete process.env["STUB_FAIL"];
  delete process.env["STUB_MISSING_TEXTURES"];
  await rm(root, { recursive: true, force: true });
});

describe("shapeDirective", () => {
  // Fails if the views default is anything but "iso", or the file is not resolved against the shape folders.
  it("renders the iso view of a shape file by default, and the title is the caption", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json" title="Gate valve"}\n');

    expect(html).toMatch(/<img class="schematic-iso" src="\/renders\/[0-9a-f]{12}\/valve-iso\.[0-9a-f]{8}\.png" alt="Gate valve, iso">/);
    expect((html.match(/<img/g) ?? []).length).toBe(1);
    expect(html).toContain("<figcaption>Gate valve</figcaption>");
    expect(links.warnings).toEqual([]);
    expect((await calls())[0]).toMatch(/^render .*valve\.json --out .* --views iso --ppu 24 --game \/games\/1\.22 --repo \S+\/exwiki-shape-\w+$/);
  });

  // Fails if the views attribute is ignored, or the figure shows only the first image.
  it("draws one image per view asked for, in order, and no caption without a title", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json" views="iso,south"}\n');

    expect(html.search(/valve-iso\./)).toBeGreaterThan(-1);
    expect(html.search(/valve-iso\./)).toBeLessThan(html.search(/valve-south\./));
    expect((html.match(/<img/g) ?? []).length).toBe(2);
    expect(html).not.toContain("figcaption");
    expect((await calls())[0]).toContain("--views iso,south");
  });

  // Fails if a missing file is rendered anyway or the warning is dropped.
  it("warns and prints nothing for a file that does not exist", async () => {
    const html = await render('::shape{file="shapes-finished/none.json"}\n');

    expect(links.warnings).toEqual(['shape file "shapes-finished/none.json" does not exist']);
    expect(html.trim()).toBe("");
    expect(await calls()).toEqual([]);
  });

  // Fails if a refused directive reaches the page as its source text, or the error sink is not told the page and the
  // directive.
  it("prints nothing and reports an error naming the page and the directive when the run requires pictures", async () => {
    const errors: string[] = [];
    const html = await render('::shape{file="shapes-finished/none.json"}\n', { ...shape, errors });

    expect(html).not.toContain("::shape");
    expect(html).not.toContain("none.json");
    expect(errors).toEqual([
      'preview/iiex: page: ::shape{file="shapes-finished/none.json"}: shape file "shapes-finished/none.json" does not exist'
    ]);
  });

  // Fails if the tool-failure path warns without reaching the error sink.
  it("reports a tool failure as an error when the run requires pictures", async () => {
    process.env["STUB_FAIL"] = "1";
    const errors: string[] = [];
    const html = await render('::shape{file="shapes-finished/valve.json"}\n', { ...shape, errors });

    expect(html.trim()).toBe("");
    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain('shape tool failed for "shapes-finished/valve.json"');
  });

  // Fails if the lexical containment check is removed: the file does not exist, so only that check says "outside".
  it("warns for a path that leaves the shape folders", async () => {
    const html = await render('::shape{file="../outside.json"}\n');

    expect(links.warnings).toEqual(['shape file "../outside.json" is outside the shape folders']);
    expect(html.trim()).toBe("");
    expect(await calls()).toEqual([]);
  });

  // Fails if only the lexical check is kept: the link looks inside the folder.
  it("warns for a symlink inside a shape folder that points out of it", async () => {
    await writeFile(path.join(root, "wiki", "outside.json"), "{}");
    await symlink(path.join(root, "wiki", "outside.json"), path.join(drawings, "link.json"));
    await render('::shape{file="link.json"}\n');

    expect(links.warnings).toEqual(['shape file "link.json" is outside the shape folders']);
  });

  // Fails if a section with no shape folders is allowed to render.
  it("warns in a section whose sources name no shape folders", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json"}\n', { ...shape, shapeDirs: null });

    expect(links.warnings).toHaveLength(1);
    expect(links.warnings[0]).toContain("a section with no shape folders");
    expect(html.trim()).toBe("");
    expect(await calls()).toEqual([]);
  });

  // Fails if a tool failure is thrown out of the build or leaves a cache directory.
  it("warns and prints nothing when the tool fails", async () => {
    process.env["STUB_FAIL"] = "1";
    const html = await render('::shape{file="shapes-finished/valve.json"}\n');

    expect(links.warnings[0]).toContain('shape tool failed for "shapes-finished/valve.json"');
    expect(html.trim()).toBe("");
    expect(await readdir(path.join(root, "renders"))).toEqual([]);
  });

  // Fails if the folders are searched out of order, or only the first is searched.
  it("reads a file from the first shape folder that holds it", async () => {
    const own = path.join(root, "mods/iiex/assets/iiex/shapes");
    await mkdir(own, { recursive: true });
    await writeFile(path.join(own, "both.json"), "{}");
    await writeFile(path.join(drawings, "both.json"), "{}");
    await writeFile(path.join(drawings, "drawn.json"), "{}");
    const options = { ...shape, shapeDirs: [own, drawings] };

    await render('::shape{file="both.json"}\n', options);
    await render('::shape{file="drawn.json"}\n', options);

    expect((await calls()).map((line) => line.split(" ")[1])).toEqual([
      path.join(own, "both.json"),
      path.join(drawings, "drawn.json")
    ]);
  });

  // Fails if the tool is handed a `wiki:` reference, or the texture's bytes stay out of the cache key.
  it("hands the tool each wiki: texture as its file under the drawings", async () => {
    const texture = path.join(drawings, "textures", "steel.png");
    await mkdir(path.dirname(texture), { recursive: true });
    await writeFile(texture, "one");
    await writeFile(path.join(drawings, "painted.json"), '{"textures":{"a":"wiki:steel.png"}}');
    const inputs = path.join(root, "inputs.log");
    process.env["STUB_INPUT_LOG"] = inputs;

    await render('::shape{file="painted.json"}\n');

    expect(JSON.parse(await readFile(inputs, "utf8"))).toEqual({ textures: { a: texture } });
    await writeFile(texture, "two");
    resetShapeCacheForTest();
    await render('::shape{file="painted.json"}\n');
    expect(await calls()).toHaveLength(2);
  });

  // Fails if the directive's selective list is not handed to the tool, or two lists share one cached picture.
  it("draws only the elements the selective attribute names", async () => {
    await render('::shape{file="shapes-finished/valve.json" selective="Shaft/*,Hub/*"}\n');
    await render('::shape{file="shapes-finished/valve.json"}\n');

    const drawn = await calls();
    expect(drawn).toHaveLength(2);
    expect(drawn[0]).toContain("--selective Shaft/*,Hub/*");
    expect(drawn[1]).not.toContain("--selective");
  });

  // Fails if a drawing's lap-joint keys are drawn, or a list the directive names is replaced by the key-free one.
  it("leaves the keys of a drawing's lap joints out unless the directive names the elements", async () => {
    const group = (name: string, children: unknown[] = []): unknown => ({ name, children });
    await writeFile(
      path.join(drawings, "shapes-finished", "shaft.json"),
      JSON.stringify({ elements: [group("Shaft1", [group("Barrel"), group("JointN"), group("KeyN")])] })
    );
    await render('::shape{file="shapes-finished/shaft.json"}\n');
    await render('::shape{file="shapes-finished/shaft.json" selective="Shaft1/*"}\n');

    const drawn = await calls();
    expect(drawn).toHaveLength(2);
    expect(drawn[0]).toContain("--selective Shaft1,Shaft1/Barrel/*,Shaft1/JointN/*");
    expect(drawn[1]).toContain("--selective Shaft1/*");
  });

  // Fails if the tool's missing-textures line is not carried into a warning.
  it("turns the tool's missing textures into a warning", async () => {
    process.env["STUB_MISSING_TEXTURES"] = "a, b";
    await render('::shape{file="shapes-finished/valve.json"}\n');

    expect(links.warnings).toEqual(['shape "shapes-finished/valve.json": missing textures a, b']);
  });

  // Fails if renderShape serves a picture whose manifest names missing textures as a cache hit.
  it("draws a picture again when it was drawn short of textures", async () => {
    process.env["STUB_MISSING_TEXTURES"] = "a";
    await render('::shape{file="shapes-finished/valve.json"}\n');
    delete process.env["STUB_MISSING_TEXTURES"];
    resetShapeCacheForTest();

    await render('::shape{file="shapes-finished/valve.json"}\n');

    expect(await calls()).toHaveLength(2);
  });

  // Fails if a redraw writes over the old files instead of unlinking them, which corrupts a hardlinked cache.
  it("leaves a hardlinked copy of the manifest alone when it draws again", async () => {
    process.env["STUB_MISSING_TEXTURES"] = "a";
    await render('::shape{file="shapes-finished/valve.json"}\n');
    delete process.env["STUB_MISSING_TEXTURES"];
    resetShapeCacheForTest();
    const publicDir = path.join(root, "renders");
    const [hash] = await readdir(publicDir);
    const manifest = path.join(publicDir, hash!, "valve.json");
    const copy = path.join(root, "copy.json");
    await link(manifest, copy);

    await render('::shape{file="shapes-finished/valve.json"}\n');

    expect(JSON.parse(await readFile(copy, "utf8"))).toMatchObject({ missingTextures: ["a"] });
    expect(JSON.parse(await readFile(manifest, "utf8"))).toMatchObject({ missingTextures: [] });
  });

  // Fails if the render is not handed the game install and the tree the tool resolves textures under.
  it("hands the tool the game install and the tree", async () => {
    await render('::shape{file="shapes-finished/valve.json"}\n');

    expect((await calls())[0]).toMatch(/--ppu 24 --game \/games\/1\.22 --repo \S+\/exwiki-shape-\w+$/);
  });

  // Fails if the cache key ignores the install: a different install would be served the first one's pictures.
  it("renders again when the game install changes", async () => {
    const source = '::shape{file="shapes-finished/valve.json"}\n';
    await render(source);
    resetShapeCacheForTest();
    await render(source, { ...shape, gameInstall: "/games/1.23" });

    expect(await calls()).toHaveLength(2);
  });

  // Fails if the key leaves out the file's bytes: the second render would hit the first one's cache.
  it("renders again when the file's bytes change, and not when they do not", async () => {
    const source = '::shape{file="shapes-finished/valve.json"}\n';
    const first = await render(source);
    resetShapeCacheForTest();
    await render(source);
    expect(await calls()).toHaveLength(1);

    await writeFile(path.join(drawings, "shapes-finished", "valve.json"), '{"textures":{"a":"block/metal/iron"},"elements":[]}');
    resetShapeCacheForTest();
    const changed = await render(source);

    expect(await calls()).toHaveLength(2);
    expect(/renders\/([0-9a-f]{12})\//.exec(changed)?.[1]).not.toBe(/renders\/([0-9a-f]{12})\//.exec(first)?.[1]);
  });

  // Fails if the key leaves out the bytes of a texture the shape names by file.
  it("renders again when a texture the shape reads changes", async () => {
    const texture = path.join(root, "tex.png");
    await writeFile(texture, "one");
    await writeFile(path.join(drawings, "shapes-finished", "valve.json"), JSON.stringify({ textures: { a: texture } }));
    const source = '::shape{file="shapes-finished/valve.json"}\n';
    await render(source);
    await writeFile(texture, "two");
    resetShapeCacheForTest();
    await render(source);

    expect(await calls()).toHaveLength(2);
  });
});

const ANIMATED = JSON.stringify({
  textures: { a: "block/metal/iron" },
  animations: [
    { code: "cycle", name: "Cycle", quantityframes: 60 },
    { code: "idle", name: "idle", quantityframes: 1 },
    { name: "open", quantityframes: 30 }
  ]
});

describe("the shape's clips", () => {
  // Fails if the clip is matched by code alone, or a miss does not list what the shape carries.
  it("finds a clip by its code or its name and lists the codes on a miss", () => {
    expect(findClip(ANIMATED, "cycle")).toEqual({ quantityFrames: 60 });
    expect(findClip(ANIMATED, "Cycle")).toEqual({ quantityFrames: 60 });
    expect(findClip(ANIMATED, "open")).toEqual({ quantityFrames: 30 });
    expect(findClip(ANIMATED, "run")).toEqual({ available: ["cycle", "idle", "open"] });
    expect(findClip("{}", "cycle")).toEqual({ available: [] });
  });

  // Fails if the default stops sampling at the clip's own length or the step does not span the clip.
  it("samples every frame up to 30 by default, evenly across the clip", () => {
    expect(sampleFrames(10, null)).toEqual([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
    const long = sampleFrames(60, null);
    expect(long).toHaveLength(30);
    expect(long.slice(0, 3)).toEqual([0, 2, 4]);
    expect(long.at(-1)).toBe(58);
    expect(sampleFrames(60, 4)).toEqual([0, 15, 30, 45]);
    expect(sampleFrames(10, 3)).toEqual([0, 3.333, 6.667]);
  });

  // Fails if either bound of the frames attribute moves or a non-number is let through.
  it("takes a whole frame count from 2 to 120", () => {
    expect(parseFrameCount(undefined)).toBeNull();
    expect(parseFrameCount("2")).toBe(2);
    expect(parseFrameCount("120")).toBe(120);
    expect(parseFrameCount("1")).toBeNaN();
    expect(parseFrameCount("121")).toBeNaN();
    expect(parseFrameCount("12.5")).toBeNaN();
    expect(parseFrameCount("")).toBeNaN();
  });
});

describe("shapeDirective with a clip", () => {
  beforeEach(async () => {
    await writeFile(path.join(drawings, "shapes-finished", "valve.json"), ANIMATED);
  });

  const animCalls = async (): Promise<string[]> => (await calls()).filter((line) => line.includes("--anim"));
  const stillCalls = async (): Promise<string[]> => (await calls()).filter((line) => !line.includes("--anim"));
  const animDir = (html: string): string | undefined => /\/renders\/([0-9a-f]{12})\/valve-iso-cycle\./.exec(html)?.[1];

  // Fails if the animation is not paired with the still iso, or the reduced-motion source is dropped.
  it("shows the looping clip beside the still iso, and its first frame under reduced motion", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4" title="Valve"}\n');

    expect(links.warnings).toEqual([]);
    expect(html).toMatch(
      new RegExp(
        '<figure class="schematic shape"><div class="shape-motion">' +
          '<img class="schematic-iso" src="/renders/[0-9a-f]{12}/valve-iso\\.[0-9a-f]{8}\\.png" alt="Valve, iso">' +
          '<picture class="shape-anim">' +
          '<source media="\\(prefers-reduced-motion: reduce\\)" srcset="/renders/([0-9a-f]{12})/valve-iso-cycle-first\\.[0-9a-f]{8}\\.png">' +
          '<img src="/renders/\\1/valve-iso-cycle\\.[0-9a-f]{8}\\.webp" alt="Valve, cycle cycle" width="\\d+" height="\\d+" loading="lazy" decoding="async">' +
          "</picture></div><figcaption>Valve</figcaption></figure>"
      )
    );
    expect(await animCalls()).toHaveLength(1);
    expect((await animCalls())[0]).toMatch(/--views iso --ppu 24 --anim cycle --frames 0,15,30,45 --game \/games\/1\.22 --repo \S+exwiki-shape-\w+$/);
  });

  // Fails if the clip is asked for only once the still picture is drawn, so a dry pass never records it.
  it("records the still picture and the clip in one dry pass", async () => {
    const jobs = await recordRenders(async () => {
      await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');
    });

    expect(jobs).toHaveLength(2);
  });

  // Fails if the frames are not encoded as one animation, or each frame's time is not its share of the clip at 30 fps.
  it("encodes one frame per pose, each held for its share of the clip", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');
    const webp = /src="\/renders\/([0-9a-f]{12}\/valve-iso-cycle\.[0-9a-f]{8}\.webp)"/.exec(html)?.[1] ?? "";
    const meta = await sharp(path.join(root, "renders", webp)).metadata();

    expect(meta.format).toBe("webp");
    expect(meta.pages).toBe(4);
    expect(meta.loop).toBe(0);
    expect(meta.delay).toEqual([500, 500, 500, 500]);
    const files = await readdir(path.join(root, "renders", animDir(html) ?? ""));
    expect(files.filter((name) => name !== "valve.json").sort()).toEqual([
      expect.stringMatching(/^valve-iso-cycle-first\.[0-9a-f]{8}\.png$/),
      expect.stringMatching(/^valve-iso-cycle\.[0-9a-f]{8}\.webp$/)
    ]);
  });

  // Fails if the default frame count is not taken from the clip's length.
  it("samples the clip evenly when no frames are named", async () => {
    await render('::shape{file="shapes-finished/valve.json" anim="open"}\n');

    const frames = /--frames (\S+)/.exec((await animCalls())[0] ?? "")?.[1]?.split(",");
    expect(frames).toHaveLength(30);
    expect(frames?.[1]).toBe("1");
  });

  // Fails if the clip goes unchecked, or the warning leaves out the file or the clip.
  it("warns with the file and the clip when the shape has no such clip", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json" anim="run"}\n');

    expect(links.warnings).toEqual(['shape "shapes-finished/valve.json" has no clip "run"; it has cycle, idle, open']);
    expect(html.trim()).toBe("");
    expect(await calls()).toEqual([]);
  });

  // Fails if a shape with no clips at all is reported with an empty list.
  it("says none for a shape that carries no clip", async () => {
    await writeFile(path.join(drawings, "shapes-finished", "valve.json"), "{}");
    await render('::shape{file="shapes-finished/valve.json" anim="cycle"}\n');

    expect(links.warnings).toEqual(['shape "shapes-finished/valve.json" has no clip "cycle"; it has none']);
  });

  // Fails if a bad frames attribute is rendered anyway.
  it("warns for a frame count it cannot use", async () => {
    const html = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="1"}\n');

    expect(links.warnings).toEqual(['shape "shapes-finished/valve.json": frames must be a whole number from 2 to 120']);
    expect(html.trim()).toBe("");
    expect(await calls()).toEqual([]);
  });

  // Fails if a short frame set is encoded anyway or leaves its cache directory behind.
  it("fails the figure when the tool writes fewer frames than asked", async () => {
    process.env["STUB_DROP_FRAME"] = "1";
    try {
      const html = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');

      expect(links.warnings).toEqual(['shape tool failed for "shapes-finished/valve.json": the tool wrote 3 frames of 4']);
      expect(html.trim()).toBe("");
      const left = await readdir(path.join(root, "renders"));
      expect(left).toHaveLength(1);
      expect(await readdir(path.join(root, "renders", left[0] ?? ""))).not.toContain("frames");
    } finally {
      delete process.env["STUB_DROP_FRAME"];
    }
  });

  // Fails if the key leaves out the clip, the frame list or the shape's bytes, or the still's key takes the clip.
  it("draws the clip again when the clip, the frames or the shape change, and not otherwise", async () => {
    const first = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');
    resetShapeCacheForTest();
    await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');
    expect(await animCalls()).toHaveLength(1);

    resetShapeCacheForTest();
    const frames = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="5"}\n');
    expect(await animCalls()).toHaveLength(2);
    expect(animDir(frames)).not.toBe(animDir(first));

    resetShapeCacheForTest();
    await render('::shape{file="shapes-finished/valve.json" anim="Cycle" frames="4"}\n');
    expect(await animCalls()).toHaveLength(3);
    expect(await stillCalls()).toHaveLength(1);

    await writeFile(path.join(drawings, "shapes-finished", "valve.json"), ANIMATED.replace("{", '{"elements":[],'));
    resetShapeCacheForTest();
    await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');
    expect(await animCalls()).toHaveLength(4);
  });

  // Fails if the still's cache key changes when a clip is added to the figure.
  it("keeps the still's render when a clip is added", async () => {
    const still = await render('::shape{file="shapes-finished/valve.json"}\n');
    resetShapeCacheForTest();
    const both = await render('::shape{file="shapes-finished/valve.json" anim="cycle" frames="4"}\n');

    expect(await stillCalls()).toHaveLength(1);
    const isoOf = (html: string): string | undefined => /src="(\/renders\/[^"]*valve-iso\.[0-9a-f]{8}\.png)"/.exec(html)?.[1];
    expect(isoOf(both)).toBe(isoOf(still));
  });

  // Fails if the animation is paired with a side view, or dropped when the figure draws no iso.
  it("pairs the clip with the iso wherever it stands, and leads with it when no iso is drawn", async () => {
    const ordered = await render('::shape{file="shapes-finished/valve.json" views="south,iso" anim="cycle" frames="4"}\n');
    expect(ordered).toMatch(/valve-south\.[0-9a-f]{8}\.png" alt="valve, south"><div class="shape-motion"><img class="schematic-iso" [^>]*valve-iso\./);

    resetShapeCacheForTest();
    const side = await render('::shape{file="shapes-finished/valve.json" views="south" anim="cycle" frames="4"}\n');
    expect(side).toMatch(/<figure class="schematic shape"><div class="shape-motion"><picture class="shape-anim">.*<\/picture><\/div><img class="schematic-iso" [^>]*valve-south\./);
  });
});
