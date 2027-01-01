import { afterAll, afterEach, beforeAll, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import sharp from "sharp";
import { fileURLToPath } from "node:url";
import { variantFor } from "../src/generate.js";
import { layoutCards, layoutRates, portLabel, portLine, portMark, reachMarks, stateLine, type Card } from "../src/plant/Plant.js";
import type { PlantBox, PlantEdge, PlantPage, PlantPicture, PlantPort, PlantRecording, PlantRun, PlantText, RecordedMachine } from "../src/plant/model.js";
import { keyOutGround, plantPictures, plantStructures } from "../src/plant/pictures.js";
import { BLOCK_VIEWS, renderBlock, resetRenderCacheForTest, type RenderOptions } from "../src/renders.js";
import { fixtureTargets } from "./plant-fixture.js";

const stub = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "fixtures/stub-exlib-shapes.mjs");

const LABEL_HEIGHT = 23 * 1.2;

function box(id: string, x: number, y: number, width: number, height: number): PlantBox {
  return { id, x, y, width, height, lines: [id], fontSize: 12, bold: false, italic: false, align: "center", verticalAlign: "middle" };
}

function text(id: string, x: number, y: number, width: number, height: number): PlantText {
  return { ...box(id, x, y, width, height) };
}

function pipe(id: string, ...points: [number, number][]): PlantEdge {
  return { id, points: points.map(([x, y]) => ({ x, y })), startArrow: false, endArrow: false, dashed: false };
}

function page(boxes: PlantBox[], edges: PlantEdge[] = [], texts: PlantText[] = []): PlantPage {
  return {
    name: "cards",
    boxes,
    runs: edges.length === 0 ? [] : [{ kind: "run", id: "r", edges }],
    decorative: [],
    texts,
    warnings: [],
    counts: { vertices: 0, edges: 0 },
    layers: []
  };
}

const WIDE = { src: "/renders/a/wide-iso.png", width: 200, height: 100, block: 192 };
const SQUARE = { src: "/renders/a/square-iso.png", width: 192, height: 192, block: 192 };

// A render `wide` by `high` blocks drawn at 192 px per block.
function blocks(wide: number, high: number): PlantPicture {
  return { src: `/renders/a/${wide}x${high}-iso.png`, width: wide * 192, height: high * 192, block: 192 };
}

function expectFrame(actual: object | undefined, expected: Record<"x" | "y" | "width" | "height", number>): void {
  expect(actual).toBeDefined();
  for (const [key, value] of Object.entries(expected)) expect((actual as Record<string, number>)[key]).toBeCloseTo(value, 6);
}

describe("card layout", () => {
  // Fails if a clear place below the box is passed over, or the render loses its aspect or its centre.
  it("sets the lines below a box with nothing there and fits the render to the box", () => {
    const a = box("a", 0, 0, 100, 100);
    const cards = layoutCards(page([a]), [a], { a: WIDE }, { a: 50 });
    expect(cards["a"]).toEqual({
      image: { x: 0, y: 25, width: 100, height: 50 },
      label: { x: 25, y: 103, width: 50, height: LABEL_HEIGHT },
      anchor: "middle"
    });
  });

  // Fails if a pipe leaving the box's bottom does not move the lines, or the render keeps the whole box under them.
  it("sets the lines inside along the bottom when a pipe leaves below", () => {
    const a = box("a", 0, 0, 100, 100);
    const cards = layoutCards(page([a], [pipe("down", [50, 100], [50, 200])]), [a], { a: WIDE }, { a: 50 });
    const area = 100 - LABEL_HEIGHT - 4;
    expect(cards["a"]!.label).toEqual({ x: 25, y: area, width: 50, height: LABEL_HEIGHT });
    expect(cards["a"]!.image).toEqual({ x: 0, y: (area - 50) / 2, width: 100, height: 50 });
  });

  // Fails if a pipe's dots, which reach past its line, may run under the lines.
  it("keeps the lines clear of a pipe's dots as well as its line", () => {
    const a = box("a", 0, 0, 100, 100);
    const cards = layoutCards(page([a], [pipe("under", [-50, 133], [150, 133])]), [a], { a: WIDE }, { a: 50 });
    expect(cards["a"]!.label.y).toBeCloseTo(100 - 4 - LABEL_HEIGHT, 6);
  });

  // Fails if the lines go inside a box too short to keep half its height for the render.
  it("sets the lines above a short box rather than crowd its render", () => {
    const a = box("a", 0, 0, 80, 40);
    const cards = layoutCards(page([a], [pipe("down", [40, 40], [40, 100])]), [a], { a: WIDE }, { a: 50 });
    expectFrame(cards["a"]!.label, { x: 15, y: -3 - LABEL_HEIGHT, width: 50, height: LABEL_HEIGHT });
    expectFrame(cards["a"]!.image, { x: -2, y: -2, width: 84, height: 42 });
  });

  // Fails if lines wider than the box are set inside it.
  it("sets lines wider than the box above it rather than inside", () => {
    const a = box("a", 0, 0, 100, 100);
    const cards = layoutCards(page([a], [pipe("down", [50, 100], [50, 200])]), [a], { a: WIDE }, { a: 120 });
    expect(cards["a"]!.label.y).toBeCloseTo(-3 - LABEL_HEIGHT, 6);
  });

  // Fails if lines that would sit over the render are tried inside before the places outside the box.
  it("sets the lines above a box when below and inside both crowd them", () => {
    const a = box("a", 0, 0, 80, 40);
    const texts = [
      text("under", 0, 45, 80, 20),
      text("lower", 0, 60, 80, 20),
      text("over", 0, -20, 80, 10),
      text("right", 85, 0, 60, 40),
      text("left", -65, 0, 60, 40)
    ];
    const cards = layoutCards(page([a], [], texts), [a], { a: WIDE }, { a: 50 });
    expect(cards["a"]!.label.y).toBeCloseTo(-3 - LABEL_HEIGHT, 6);
  });

  // Fails if a card's lines may land on the lines of a card placed before it.
  it("keeps clear of the lines placed before it", () => {
    const a = box("a", 0, 0, 100, 100);
    const b = box("b", 0, 140, 100, 40);
    const cards = layoutCards(page([a, b], [pipe("down", [50, 180], [50, 240])]), [a, b], { a: WIDE, b: WIDE }, { a: 50, b: 50 });
    expect(cards["a"]!.label.y).toBe(103);
    expect(cards["b"]!.label).toEqual({ x: 103, y: 160 - LABEL_HEIGHT / 2, width: 50, height: LABEL_HEIGHT });
    expect(cards["b"]!.anchor).toBe("start");
  });

  // Fails if, with every place taken, the first is chosen rather than the one meeting fewest.
  it("takes the place that meets fewest when none is clear", () => {
    const a = box("a", 0, 0, 100, 100);
    const texts = [text("over", -100, -100, 300, 300), text("under", 0, 50, 100, 90)];
    const cards = layoutCards(page([a], [], texts), [a], { a: WIDE }, { a: 50 });
    expect(cards["a"]!.label.y).toBe(-3 - LABEL_HEIGHT);
  });

  // Fails if a render is never grown past its box, or grown into its own lines.
  it("grows a small box's render past the box away from its lines", () => {
    const a = box("a", 0, 0, 60, 60);
    const cards = layoutCards(page([a]), [a], { a: SQUARE }, { a: 50 });
    expect(cards["a"]!.label.y).toBe(63);
    expectFrame(cards["a"]!.image, { x: -18, y: -36, width: 96, height: 96 });
  });

  // Fails if a render may grow across a pipe outside its box, or if the pipe's end inside the box stops it growing.
  it("grows a render only where no pipe runs outside its box", () => {
    const a = box("a", 0, 0, 60, 60);
    const cards = layoutCards(page([a], [pipe("in", [-50, 30], [0, 30])]), [a], { a: SQUARE }, { a: 50 });
    expectFrame(cards["a"]!.image, { x: 0, y: -36, width: 96, height: 96 });
  });

  // Fails if a render may grow over one grown before it.
  it("grows a render clear of the renders grown before it", () => {
    const a = box("a", 0, 0, 60, 60);
    const b = box("b", -80, 0, 60, 60);
    const cards = layoutCards(page([a, b]), [a, b], { a: SQUARE, b: SQUARE }, { a: 50, b: 50 });
    expectFrame(cards["a"]!.image, { x: -18, y: -36, width: 96, height: 96 });
    expectFrame(cards["b"]!.image, { x: -116, y: -36, width: 96, height: 96 });
  });

  // Fails if each render is fitted to its own box rather than drawn at the figure's one scale.
  it("draws two machines in the ratio of their sizes in blocks", () => {
    const a = box("a", 0, 0, 120, 120);
    const b = box("b", 300, 0, 120, 120);
    const cards = layoutCards(page([a, b]), [a, b], { a: blocks(2, 2), b: blocks(1, 1) }, { a: 50, b: 50 });
    expectFrame(cards["a"]!.image, { x: 0, y: 0, width: 120, height: 120 });
    expectFrame(cards["b"]!.image, { x: 330, y: 30, width: 60, height: 60 });
  });

  // Fails if, of two machines the same size in blocks, the one in the larger box sets the scale.
  it("fits the tighter box among machines of the same size", () => {
    const a = box("a", 0, 0, 120, 120);
    const b = box("b", 300, 0, 60, 60);
    const cards = layoutCards(page([a, b]), [a, b], { a: blocks(2, 2), b: blocks(2, 2) }, { a: 50, b: 50 });
    expect(cards["a"]!.image!.width).toBeCloseTo(96, 6);
    expect(cards["b"]!.image!.width).toBeCloseTo(96, 6);
  });

  // Fails if a render's size in blocks is read at one px per block rather than the one it was drawn at.
  it("reads each render's blocks at the px per block it was drawn at", () => {
    const a = box("a", 0, 0, 120, 120);
    const b = box("b", 300, 0, 120, 120);
    const finer = { src: "/renders/a/finer-iso.png", width: 384, height: 384, block: 384 };
    const cards = layoutCards(page([a, b]), [a, b], { a: blocks(2, 2), b: finer }, { a: 50, b: 50 });
    expectFrame(cards["b"]!.image, { x: 330, y: 30, width: 60, height: 60 });
  });

  // Fails if the page's scale is ignored for the fit of the figure's largest render, or the growth still runs with it set.
  it("draws every render at the page's px per block, whatever its box", () => {
    const a = box("a", 0, 0, 120, 120);
    const b = box("b", 300, 0, 120, 120);
    const pictures = { a: blocks(4, 4), b: blocks(2, 2) };
    const cards = layoutCards({ ...page([a, b]), scale: 20 }, [a, b], pictures, { a: 50, b: 50 });
    expectFrame(cards["a"]!.image, { x: 20, y: 20, width: 80, height: 80 });
    expectFrame(cards["b"]!.image, { x: 340, y: 40, width: 40, height: 40 });
  });

  // Fails if a one-block part may shrink below the least longest side with the figure's scale.
  it("keeps a one-block part's longest side at the least size, its aspect kept", () => {
    const a = box("a", 0, 0, 160, 160);
    const b = box("b", 300, 0, 60, 60);
    const flat = { src: "/renders/a/flat-iso.png", width: 192, height: 96, block: 192 };
    const cards = layoutCards(page([a, b]), [a, b], { a: blocks(8, 8), b: flat }, { a: 50, b: 50 });
    expectFrame(cards["b"]!.image, { x: 314, y: 22, width: 32, height: 16 });
  });

  // Fails if a render standing past its box stays centred over a pipe it could clear flush to the box,
  // or if the lines are set below the box rather than below the render.
  it("sets a render past its box clear of a pipe and its lines below the render", () => {
    const a = box("a", 0, 0, 180, 180);
    const b = box("b", 300, 0, 60, 60);
    const cards = layoutCards(page([a, b], [pipe("up", [330, 0], [330, -200])]), [a, b], { a: blocks(3, 3), b: blocks(1, 2) }, { a: 50, b: 50 });
    expectFrame(cards["b"]!.image, { x: 300, y: 0, width: 60, height: 120 });
    expect(cards["b"]!.label.y).toBe(123);
  });

  // Fails if lines set inside over the render count as clear of it.
  it("counts its own render against lines set inside over it", () => {
    const a = box("a", 0, 0, 100, 100);
    const ring = [text("top", -200, -200, 500, 197), text("bottom", -200, 103, 500, 200), text("left", -200, -3, 197, 106), text("right", 103, -3, 197, 106)];
    const cards = layoutCards(page([a], [], ring), [a], { a: SQUARE }, { a: 50 });
    expect(cards["a"]!.label.y).toBe(103);
  });

  // Fails if one render grows while another has no clear place at that growth.
  it("grows the renders together or not at all", () => {
    const a = box("a", 0, 0, 60, 60);
    const b = box("b", 200, 0, 60, 60);
    const hug = [text("top", 150, -51, 160, 50), text("bottom", 150, 61, 160, 50), text("left", 149, -1, 50, 62), text("right", 261, -1, 50, 62)];
    const cards = layoutCards(page([a, b], [], hug), [a, b], { a: SQUARE, b: SQUARE }, { a: 50, b: 50 });
    expectFrame(cards["a"]!.image, { x: 0, y: 0, width: 60, height: 60 });
    expectFrame(cards["b"]!.image, { x: 200, y: 0, width: 60, height: 60 });
  });

  // Fails if a card with no picture keeps its lines in its middle over a text beside it.
  it("moves the lines of a box with no picture off a text they would run into", () => {
    const a = box("a", 0, 0, 60, 60);
    const cards = layoutCards(page([a], [], [text("note", 70, 20, 80, 20)]), [a], {}, { a: 100 });
    expect(cards["a"]).toEqual({ label: { x: -20, y: 63, width: 100, height: LABEL_HEIGHT }, anchor: "middle" });
  });

  // Fails if lines crossed by a pipe through the box's middle are not set off to one side of it.
  it("sets the lines beside a pipe that leaves the middle of the face below", () => {
    const a = box("a", 0, 0, 60, 60);
    const edges = [pipe("down", [30, 60], [30, 120]), pipe("up", [30, 0], [30, -60])];
    const texts = [text("right", 65, 0, 50, 60), text("left", -55, 0, 50, 60)];
    const cards = layoutCards(page([a], edges, texts), [a], { a: SQUARE }, { a: 80 });
    expect(cards["a"]!.label).toEqual({ x: 37, y: 63, width: 80, height: LABEL_HEIGHT });
    expect(cards["a"]!.anchor).toBe("start");
    expect(cards["a"]!.image).toEqual({ x: 0, y: 0, width: 60, height: 60 });
  });

  // Fails if a box with no picture draws a render or sets its lines anywhere but its middle.
  it("centres the lines of a box with no picture", () => {
    const a = box("a", 0, 0, 60, 60);
    const cards = layoutCards(page([a], [pipe("down", [30, 60], [30, 100])]), [a], {}, { a: 40 });
    expect(cards["a"]).toEqual({ label: { x: 10, y: 30 - LABEL_HEIGHT / 2, width: 40, height: LABEL_HEIGHT }, anchor: "middle" });
  });
});

const machine = (series: RecordedMachine["series"], units: Record<string, string> = {}): RecordedMachine => ({
  code: "ppex:x",
  units,
  series,
  steady: {},
  constants: {}
});

describe("card state line", () => {
  // Fails if the value is not rounded to one decimal, read at another second, or set without its unit.
  it("reads the state word and the pressure at the second", () => {
    const boiler = machine(
      { state: [[0, "heating"], [180, "boiling"]], water: [[0, 500]], pressure: [[0, 0], [181, 3.511]] },
      { water: "L", pressure: "atm" }
    );
    expect(stateLine(boiler, 1200)).toBe("boiling, 2.5 atm");
    expect(stateLine(boiler, 10)).toBe("heating, 0 atm");
  });

  // Fails if a valve's vent is not the value its line shows.
  it("shows a valve's vent", () => {
    expect(stateLine(machine({ state: [[0, "venting"]], vent: [[0, 2]] }, { vent: "l/s" }), 5)).toBe("venting, 2 l/s");
  });

  // Fails if a machine recording only its state gains a value, or an unrecorded one any text.
  it("shows the state word alone when no value is recorded", () => {
    expect(stateLine(machine({ state: [[0, "drawing"]] }), 0)).toBe("drawing");
    expect(stateLine(undefined, 0)).toBe("");
  });
});

describe("card pictures", () => {
  let temp: string;
  let renders: RenderOptions;
  let log: string;
  const saved = { log: process.env["STUB_LOG"], fail: process.env["STUB_FAIL"] };

  beforeAll(async () => {
    temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-plant-cards-"));
  });

  afterEach(() => {
    for (const [name, value] of [["STUB_LOG", saved.log], ["STUB_FAIL", saved.fail]] as const) {
      if (value === undefined) delete process.env[name];
      else process.env[name] = value;
    }
    resetRenderCacheForTest();
  });

  afterAll(async () => {
    await rm(temp, { recursive: true, force: true });
  });

  async function fresh(name: string): Promise<void> {
    renders = { publicDir: path.join(temp, name, "renders"), shapesCommand: stub, views: BLOCK_VIEWS, ppu: 12 };
    log = path.join(temp, name, "stub.log");
    await mkdir(path.dirname(log), { recursive: true });
    process.env["STUB_LOG"] = log;
  }

  // Fails if renderBlock serves a picture whose manifest names missing textures as a cache hit.
  it("draws a block picture again when it was drawn short of textures", async () => {
    await fresh("short");
    const targets = await fixtureTargets();
    const family = targets.get("ppex")!.find((entry) => entry.family.code === "boilercornish")!.family;
    process.env["STUB_MISSING_TEXTURES"] = "a";
    try {
      expect((await renderBlock(family.file, variantFor(family), renders)).kind).toBe("ok");
    } finally {
      delete process.env["STUB_MISSING_TEXTURES"];
    }
    resetRenderCacheForTest();

    expect((await renderBlock(family.file, variantFor(family), renders)).kind).toBe("ok");

    const lines = (await readFile(log, "utf8")).split("\n").filter((line) => line.startsWith("block "));
    expect(lines).toHaveLength(2);
  });

  // Fails if a family's card is drawn in another variant than its page figure, keeps the opaque ground, or shares the page's directory.
  it("draws a family's card in its page figure's variant on a transparent ground", async () => {
    await fresh("family");
    const targets = await fixtureTargets();
    const target = targets.get("ppex")!.find((entry) => entry.family.code === "boilercornish")!;
    target.family = { ...target.family, oriented: false, representative: "boilercornish-east" };
    const family = target.family;
    const pictures = plantPictures(targets, renders, null, []);
    const picture = await pictures("ppex:boilercornish-north");
    const page = await renderBlock(family.file, variantFor(family), renders);
    expect(page.kind).toBe("ok");
    if (page.kind !== "ok") return;
    const lines = (await readFile(log, "utf8")).split("\n").filter((line) => line.startsWith("block "));
    expect(lines).toHaveLength(2);
    expect(lines[0]).toContain(`--views iso --transparent --ppu 12 --variant boilercornish-east`);
    expect(lines[1]).toContain(`--views ${BLOCK_VIEWS} --ppu 12 --variant boilercornish-east`);
    expect(lines[1]).not.toContain("--transparent");
    expect(picture?.src).toMatch(/^\/renders\/[0-9a-f]+\/boilercornish-iso\.[0-9a-f]+\.png$/);
    expect(picture?.src.split("/")[2]).not.toBe(page.render.hash);
    expect(picture).toMatchObject({ width: 192, height: 192 });
  });

  // Fails if a hidden family, which has no page, gets a picture.
  it("gives a hidden family no picture", async () => {
    await fresh("hidden");
    const pictures = plantPictures(await fixtureTargets(), renders, null, []);
    expect(await pictures("ppex:valvehidden-north")).toBeNull();
  });

  // Fails if a game block is drawn from the first file declaring its code rather than the one whose variants make it.
  it("draws a game block from the install's blocktype whose variants make its code", async () => {
    await fresh("game");
    const dir = path.join(temp, "game", "blocktypes");
    await mkdir(path.join(dir, "clay"), { recursive: true });
    await writeFile(
      path.join(dir, "clay", "chimneycourse.json"),
      '{ code: "claybrickchimney", variantgroups: [ { code: "courses", states: ["four"] }, { code: "type", states: ["black", "red"] }, { code: "orientation", states: ["ns", "we"] } ], shape: { base: "x" } }'
    );
    await writeFile(
      path.join(dir, "chimney.json"),
      '{ code: "claybrickchimney", variantgroups: [ { code: "type", states: ["red"] }, { code: "state", states: ["lit"] } ], shape: { base: "x" } }'
    );
    await writeFile(path.join(dir, "broken.json"), "{ code: ");
    const pictures = plantPictures(new Map(), renders, dir, []);
    const picture = await pictures("game:claybrickchimney-four-red-ns");
    expect(picture?.src).toMatch(/^\/renders\/[0-9a-f]+\/chimneycourse-iso\.[0-9a-f]+\.png$/);
    expect(await readFile(log, "utf8")).toContain(
      `block ${path.join(dir, "clay", "chimneycourse.json")} --out`
    );
    expect(await readFile(log, "utf8")).toContain("--variant game:claybrickchimney-four-red-ns");
    expect(await pictures("game:cobble")).toBeNull();
    expect(await plantPictures(new Map(), renders, null, [])("game:claybrickchimney-four-red-ns")).toBeNull();
  });

  // Fails if a render the tool failed is not named in the warnings, or answers anything but null.
  it("warns of a render the tool failed and gives no picture", async () => {
    await fresh("failed");
    process.env["STUB_FAIL"] = "1";
    const warnings: string[] = [];
    const pictures = plantPictures(await fixtureTargets(), renders, null, warnings);
    expect(await pictures("ppex:enginewatt-north")).toBeNull();
    expect(warnings).toEqual(["plant picture for ppex:enginewatt-north: stub-exlib-shapes: forced failure"]);
  });

  // Fails if either place of the as-built files is not looked in, or the older one is read first.
  it("finds a structure's as-built cells in Data/asbuilt and else beside live", async () => {
    await fresh("asbuilt");
    process.env["STUB_FAIL"] = "1";
    const tests = path.join(temp, "asbuilt", "tests");
    const cells = JSON.stringify({ cells: [{ x: 0, y: 0, z: 0, code: "game:cobble" }] });
    await mkdir(path.join(tests, "Data/asbuilt"), { recursive: true });
    await mkdir(path.join(tests, "asbuilt"), { recursive: true });
    await writeFile(path.join(tests, "Data/asbuilt/stack.json"), cells);
    await writeFile(path.join(tests, "asbuilt/stack.json"), "stale");
    await writeFile(path.join(tests, "asbuilt/kiln.json"), cells);
    const warnings: string[] = [];
    const structures = plantStructures(renders, temp, warnings);

    await structures("stack", path.join(tests, "EndToEnd/live/setups"));
    await structures("kiln", path.join(tests, "live/setups"));
    expect(await structures("absent", path.join(tests, "live/setups"))).toBeNull();
    expect(warnings).toEqual([
      expect.stringMatching(/^plant picture for structure stack: [^]*forced failure/),
      expect.stringMatching(/^plant picture for structure kiln: [^]*forced failure/)
    ]);
  });
});

describe("rate layout", () => {
  const RATE_HEIGHT = 11 * 1.2;
  // From a pipe's line to a rate beside it: the reach of its dots and arrowheads and the card gap, px.
  const OFF = 4 + 3;
  const run = (id: string, ...edges: PlantEdge[]): PlantRun => ({ kind: "run", id, edges });
  const rates = (runs: PlantRun[], cards: Record<string, Card> = {}, extra: Partial<PlantPage> = {}) =>
    layoutRates(
      { ...page([]), runs, ...extra },
      runs,
      cards,
      Object.fromEntries(runs.map((entry) => [`run:${entry.id}`, 40]))
    );
  const main = run("main", pipe("rise", [0, 0], [0, 50]), pipe("across", [0, 50], [200, 50]));
  const ABOVE = { x: 80, y: 50 - OFF - RATE_HEIGHT, width: 40, height: RATE_HEIGHT };
  const BELOW = { ...ABOVE, y: 50 + OFF };

  // Fails if the rate goes beside the run's first segment rather than its longest.
  it("sets a rate above the middle of its run's longest segment", () => {
    expectFrame(rates([main])["run:main"], ABOVE);
  });

  // Fails if a pipe segment's frame leaves out the reach of its dots and arrowheads (segmentFrame without PIPE_REACH):
  // the arrowhead of a pipe ending 3.8 px above the rate does not move it.
  it("keeps a rate clear of another pipe's dots and arrowheads", () => {
    const tip = { ...pipe("tip", [100, -50], [100, 26]), endArrow: true };
    expectFrame(rates([main], {}, { decorative: [tip] })["run:main"], BELOW);
  });

  // Fails if card labels are left out of what a rate keeps clear of.
  it("keeps a rate clear of a card's lines", () => {
    const card: Card = { label: { x: 90, y: 30, width: 40, height: 10 }, anchor: "middle" };
    expectFrame(rates([main], { a: card })["run:main"], BELOW);
  });

  // Fails if card renders are left out of what a rate keeps clear of.
  it("keeps a rate clear of a card's render", () => {
    const card: Card = {
      label: { x: 500, y: 500, width: 40, height: 10 },
      image: { x: 60, y: 0, width: 30, height: 40 },
      anchor: "middle"
    };
    expectFrame(rates([main], { a: card })["run:main"], BELOW);
  });

  // Fails if boxes are left out of what a rate keeps clear of.
  it("keeps a rate clear of a box", () => {
    expectFrame(rates([main], {}, { boxes: [box("a", 100, 20, 20, 20)] })["run:main"], BELOW);
  });

  // Fails if a rate does not keep clear of the rates placed before it: the second run's rate would sit on the first's.
  it("keeps a rate clear of the rates placed before it", () => {
    const upper = run("upper", pipe("u", [0, 0], [200, 0]));
    const lower = run("lower", pipe("l", [0, 40], [200, 40]));
    const placed = rates([upper, lower], {}, { texts: [text("t", 0, -30, 200, 20)] });
    expect(placed["run:upper"]!.y).toBeCloseTo(OFF, 6);
    expect(placed["run:lower"]!.y).toBeCloseTo(40 + OFF, 6);
  });

  // Fails if a run with no rate to draw is given a place.
  it("places no rate for a run whose width is 0", () => {
    expect(layoutRates({ ...page([]), runs: [main] }, [main], {}, { "run:main": 0 })).toEqual({});
  });
});

describe("keyOutGround", () => {
  const GROUND = [100, 100, 100];
  const BRICK = [180, 60, 40];
  let dir: string;

  beforeAll(async () => {
    dir = await mkdtemp(path.join(os.tmpdir(), "exwiki-ground-"));
  });
  afterAll(async () => {
    await rm(dir, { recursive: true, force: true });
  });

  // A 10 by 8 ground with a grid column at x 0 and a 4 by 4 brick at (3, 2) whose pixel (4, 3) is ground.
  async function keyed(name: string): Promise<{ data: Buffer; width: number; height: number }> {
    const file = path.join(dir, name);
    const raw = Buffer.alloc(10 * 8 * 4);
    for (let y = 0; y < 8; y++) {
      for (let x = 0; x < 10; x++) {
        const colour = x >= 3 && x < 7 && y >= 2 && y < 6 && !(x === 4 && y === 3) ? BRICK : x === 0 ? [130, 100, 100] : GROUND;
        raw.set([...colour, 255], (x + y * 10) * 4);
      }
    }
    await sharp(raw, { raw: { width: 10, height: 8, channels: 4 } }).png().toFile(file);
    await keyOutGround(file);
    const { data, info } = await sharp(file).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    return { data, width: info.width, height: info.height };
  }

  // Fails if the ground is not cleared from the border inward, or the transparent margin is not trimmed, or the tolerance excludes the grid column.
  it("trims the brick to its box, the grid column within the tolerance cleared with the ground", async () => {
    const { width, height } = await keyed("trim.png");
    expect({ width, height }).toEqual({ width: 4, height: 4 });
  });

  // Fails if ground the brick encloses is cleared as well.
  it("leaves enclosed ground opaque", async () => {
    const { data, width } = await keyed("enclosed.png");
    expect(data[(1 + 1 * width) * 4 + 3]).toBe(255);
    expect([...data.subarray((1 + 1 * width) * 4, (1 + 1 * width) * 4 + 3)]).toEqual(GROUND);
    expect(data[0 * 4 + 3]).toBe(255);
  });
});

describe("a port's lines", () => {
  const port = (extra: Partial<PlantPort> = {}): PlantPort => ({ id: "p", side: "e", x: 100, y: 200, label: "P", ...extra });
  const recording = {
    machines: { tap: machine({ state: [[0, "idle"], [10, "running"]], rate: [[0, 0], [10, 2.46]] }, { rate: "u/s" }) },
    runs: {
      iron: {
        at: [0, 0, 0] as [number, number, number],
        units: { flow: "u/s", pressure: "atm" },
        series: { flow: [[0, 0], [10, 3.26]], pressure: [[0, 1.5]] },
        steady: {}
      }
    }
  } as Pick<PlantRecording, "machines" | "runs">;

  // Fails if the machine's line is read from the card's default series, or the run's part is not appended after it.
  it("reads the machine's listed series, then the run's flow at one decimal with its unit", () => {
    const tap = port({ machine: "tap", line: ["state", "rate"], run: "iron" });
    expect(portLine(tap, recording, 10)).toBe("running, 2.5 u/s, 3.3 u/s");
  });

  // Fails if the run's part is printed at 0.
  it("leaves the run's part out while its flow is 0", () => {
    expect(portLine(port({ machine: "tap", line: ["state"], run: "iron" }), recording, 5)).toBe("idle");
  });

  // Fails if the port's series is ignored for the run's flow.
  it("reads the run's named series in place of its flow", () => {
    expect(portLine(port({ run: "iron", series: "pressure" }), recording, 5)).toBe("50.7 kPa");
  });

  // Fails if a machine or run the recording lacks prints anything.
  it("is empty for a port naming nothing recorded", () => {
    expect(portLine(port({ machine: "ghost", run: "ghost" }), recording, 5)).toBe("");
    expect(portLine(port(), recording, 5)).toBe("");
  });
});

describe("a port on a render", () => {
  const port = (side: PlantPort["side"], extra: Partial<PlantPort> = {}): PlantPort => ({ id: "p", side, x: 100, y: 200, label: "P", ...extra });
  const image = { x: 50, y: 150, width: 200, height: 100 };

  // Fails if under is ignored on either side, or moves the label's x.
  it("sets an east or west port's lines under its pipe when it says so", () => {
    expect(portLabel(port("e"), 40).frame.y).toBeLessThan(200);
    expect(portLabel(port("e", { under: true }), 40).frame).toMatchObject({ x: 108, y: 204 });
    expect(portLabel(port("w", { under: true }), 40).frame).toMatchObject({ x: 52, y: 204 });
  });
  // Fails if a side puts its lines on the wrong side of the marker, or anchors them from the wrong end.
  it("sets each side's lines beside its marker", () => {
    expect(portLabel(port("e"), 40)).toEqual({ frame: { x: 108, y: 200 - LABEL_HEIGHT - 4, width: 40, height: LABEL_HEIGHT }, anchor: "start" });
    expect(portLabel(port("w"), 40)).toEqual({ frame: { x: 52, y: 200 - LABEL_HEIGHT - 4, width: 40, height: LABEL_HEIGHT }, anchor: "end" });
    expect(portLabel(port("n"), 40)).toEqual({ frame: { x: 108, y: 200 - LABEL_HEIGHT - 4, width: 40, height: LABEL_HEIGHT }, anchor: "start" });
    expect(portLabel(port("s"), 40)).toEqual({ frame: { x: 108, y: 204, width: 40, height: LABEL_HEIGHT }, anchor: "start" });
  });
  // Fails if a side measures its inset from the wrong edge or along the wrong axis.
  it("moves the marker into the render from the port's own side", () => {
    expect(portMark(port("w", { inset: 0.25 }), image)).toEqual({ x: 100, y: 200 });
    expect(portMark(port("e", { inset: 0.25 }), image)).toEqual({ x: 200, y: 200 });
    expect(portMark(port("n", { inset: 0.25 }), image)).toEqual({ x: 100, y: 175 });
    expect(portMark(port("s", { inset: 0.25 }), image)).toEqual({ x: 100, y: 225 });
  });
  // Fails if a port with no inset, or a box with no render, leaves its edge.
  it("keeps the marker on the edge with no inset or no render", () => {
    expect(portMark(port("e"), image)).toEqual({ x: 100, y: 200 });
    expect(portMark(port("e", { inset: 0.25 }), undefined)).toEqual({ x: 100, y: 200 });
  });
  // Fails if only one end of a pipe is carried on, or an end off any port is.
  it("carries a pipe's ends on to their markers", () => {
    const points = [{ x: 0, y: 0 }, { x: 10, y: 0 }, { x: 10, y: 10 }];
    const start = { from: { x: 0, y: 0 }, to: { x: -5, y: 0 } };
    const end = { from: { x: 10, y: 10 }, to: { x: 10, y: 20 } };
    expect(reachMarks(points, [start, end])).toEqual([{ x: -5, y: 0 }, ...points, { x: 10, y: 20 }]);
    expect(reachMarks(points, [])).toEqual(points);
  });
});
