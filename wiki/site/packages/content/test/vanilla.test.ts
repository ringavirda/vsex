import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, readFile, rm, symlink, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import type { Recipe, RecipeIngredient } from "../src/catalogue.js";
import { factSources } from "../src/facts.js";
import type { RenderContext } from "../src/naming.js";
import { vanillaPictures } from "../src/vanilla.js";
import { BLOCK_VIEWS, resetRenderCacheForTest, type RenderOptions } from "../src/renders.js";

const stub = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "fixtures/stub-exlib-shapes.mjs");

describe("vanilla pictures", () => {
  let temp: string;
  let blocktypes: string;
  let renders: RenderOptions;
  let log: string;
  const savedLog = process.env["STUB_LOG"];

  beforeAll(async () => {
    temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-vanilla-"));
    blocktypes = path.join(temp, "assets/survival/blocktypes");
    const items = path.join(temp, "assets/survival/itemtypes");
    await mkdir(blocktypes, { recursive: true });
    await mkdir(items, { recursive: true });
    await writeFile(path.join(blocktypes, "cobble.json"), '{ code: "cobble", variantgroups: [{ code: "rock", states: ["granite"] }], shape: { base: "x" } }');
    await writeFile(path.join(items, "ingot.json"), '{ code: "ingot", variantgroups: [{ code: "metal", states: ["iron"] }], shape: { base: "x" } }');
    await writeFile(path.join(items, "plank.json"), '{ code: "plank", variantgroups: [{ code: "wood", states: ["aged"], loadFromProperties: "block/wood" }], shape: { base: "x" } }');
    await writeFile(path.join(items, "book.json"), '{ code: "book", variantgroups: [{ code: "color", states: ["normal-red", "aged-red"] }], shape: { base: "x" } }');
    await writeFile(path.join(blocktypes, "gravel.json"), '{ code: "gravel", variantgroups: [{ code: "rock", loadFromProperties: "block/rock" }], shape: { base: "x" } }');
    renders = { publicDir: path.join(temp, "renders"), shapesCommand: stub, views: BLOCK_VIEWS, ppu: 12 };
    log = path.join(temp, "stub.log");
    process.env["STUB_LOG"] = log;
    resetRenderCacheForTest();
  });

  afterAll(async () => {
    if (savedLog === undefined) delete process.env["STUB_LOG"];
    else process.env["STUB_LOG"] = savedLog;
    await rm(temp, { recursive: true, force: true });
  });

  // Fails if a game item is not drawn from its itemtype by its bare code, or a block not by the block command.
  it("draws an item from the itemtypes and a block from the blocktypes, each once", async () => {
    const warnings: string[] = [];
    const pictures = vanillaPictures(renders, blocktypes, warnings);
    const ingot = await pictures.of("game:ingot-iron", "a");
    const again = await pictures.of("ingot-iron", "b");
    const cobble = await pictures.of("game:cobble-granite", "a");
    expect(ingot?.src).toMatch(/^\/renders\/[0-9a-f]+\/ingot-(icon|iso)\.[0-9a-f]+\.png$/);
    expect(ingot?.html).toContain(`<span class="pic"><img class="render-view" src="${ingot?.src}"`);
    expect(again?.src).toBe(ingot?.src);
    expect(cobble?.src).toMatch(/cobble-iso\.[0-9a-f]+\.png$/);
    const lines = (await readFile(log, "utf8")).split("\n").filter(Boolean);
    expect(lines.filter((line) => line.startsWith("item "))).toHaveLength(1);
    expect(lines.find((line) => line.startsWith("item "))).toContain("--variant ingot-iron");
    expect(lines.find((line) => line.startsWith("block "))).toContain("--variant game:cobble-granite");
    expect(warnings).toEqual([]);
  });

  // Fails if a group that lists states and loads more from a properties file admits only the listed states.
  it("draws a variant a properties file adds to a group's listed states", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    expect(await pictures.of("game:plank-oak", "x")).not.toBeNull();
    expect(await pictures.of("game:plank-aged", "x")).not.toBeNull();
  });

  // Fails if a draw leaves the install to the tool's own discovery, which finds a checkout's copy of it twice.
  it("names the install to the tool", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    await pictures.of("game:ingot-iron", "x");
    await pictures.of("game:cobble-granite", "x");
    const lines = (await readFile(log, "utf8")).split("\n").filter((line) => /(ingot|cobble)\.json/.test(line));
    expect(lines.length).toBeGreaterThan(1);
    for (const line of lines) expect(line).toContain(`--game ${temp}`);
  });

  // Fails if an install reached through a link is handed to the tool by the link, which it takes for no install.
  it("names the install and its files by their real paths", async () => {
    const link = `${temp}-link`;
    await symlink(temp, link);
    try {
      const pictures = vanillaPictures(renders, path.join(link, "assets/survival/blocktypes"), []);
      await pictures.of("game:cobble-granite", "via link");
      const line = (await readFile(log, "utf8")).split("\n").filter((entry) => entry.includes("cobble.json")).pop() ?? "";
      expect(line).toContain(`--game ${temp}`);
      expect(line).not.toContain(link);
    } finally {
      await rm(link, { force: true });
    }
  });

  // Fails if a pattern over a group whose states a properties file supplies asks the tool for a variant named x.
  it("leaves the variant to the tool where a pattern spans a properties group", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    expect(await pictures.of("game:gravel-*", "x")).not.toBeNull();
    expect(await pictures.of("game:plank-*", "x")).not.toBeNull();
    const lines = (await readFile(log, "utf8")).split("\n");
    expect(lines.filter((line) => /(gravel|plank)\.json/.test(line) && !line.includes("--variant")).length).toBeGreaterThanOrEqual(2);
    expect(lines.some((line) => /--variant (game:)?(gravel|plank)-x/.test(line))).toBe(false);
  });

  // Fails if a code written as a regex fragment is looked up as a literal.
  it("draws a code written as a regex fragment from its first match", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    expect(await pictures.of("game:book-normal-.*", "x")).not.toBeNull();
    expect(await readFile(log, "utf8")).toContain("--variant book-normal-red");
  });

  // Fails if a game code no type declares, or a shown code that got no picture, is not reported with the places that asked.
  it("reports a game code shown with no picture", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    await pictures.of("game:ingot-iron", "guide");
    expect(await pictures.of("game:unobtainium", "graph of x")).toBeNull();
    expect(await pictures.of("game:unobtainium", "the guide")).toBeNull();
    expect(pictures.count()).toEqual({
      shown: ["game:ingot-iron", "game:unobtainium"],
      drawn: 1,
      missing: ["game:unobtainium is shown on graph of x, the guide with no picture"]
    });
  });

  // Fails if a code of another domain is counted as a game code shown.
  it("asks nothing for a mod code", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    expect(await pictures.of("iiex:ingot-iron", "x")).toBeNull();
    expect(pictures.count()).toEqual({ shown: [], drawn: 0, missing: [] });
  });

  // Fails if a run with no install draws anything.
  it("draws nothing without an install", async () => {
    const pictures = vanillaPictures(renders, null, []);
    expect(await pictures.of("game:ingot-iron", "x")).toBeNull();
    expect(pictures.count().missing).toHaveLength(1);
  });

  // Fails if a vanilla code in a fact or a grid cell shows no picture, or is not asked of the game's pictures.
  it("puts the game's picture in an item fact and a grid slot", async () => {
    const pictures = vanillaPictures(renders, blocktypes, []);
    const ingredient: RecipeIngredient = {
      symbol: "I", type: "item", code: "game:ingot-iron", variantName: null, allowedVariants: [], quantity: 2,
      litres: null, isTool: false, minRatio: null, maxRatio: null
    };
    const recipe = {
      kind: "grid", file: "plate.json", name: null, pattern: ["II"], width: 2, ingredients: [ingredient],
      outputCode: "game:cobble-granite", outputCodes: ["game:cobble-granite"], outputQuantity: 1
    } as unknown as Recipe;
    const context = {
      section: "current",
      key: "iiex",
      slugs: new Map(),
      titles: new Map(),
      foreign: new Map(),
      notationSlug: null,
      catalogue: {
        domain: "iiex",
        lang: {},
        gameLang: { "item-ingot-iron": "Iron ingot", "block-cobble-granite": "Cobblestone" },
        families: [],
        recipes: [recipe]
      }
    } as unknown as RenderContext;
    const sources = factSources({ context, values: {}, renders, exlibLang: {}, imagesDir: temp, vanilla: pictures });
    expect(await sources.item("game:ingot-iron", true)).toMatch(/<span class="item"><span class="pic"><img [^>]*ingot-icon[^>]*\/?>.*Iron ingot/);
    expect(await sources.item("game:ingot-iron", false)).not.toContain("<img");
    const grid = await sources.grid("plate", undefined);
    expect(typeof grid === "string" ? grid.match(/<span class="pic">/g) : grid).toHaveLength(3);
    expect(pictures.count().shown).toEqual(["game:cobble-granite", "game:ingot-iron"]);
  });
});
