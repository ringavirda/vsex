import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { resetArtDigestsForTest } from "../src/cache.js";
import { unkeyedBlockElements, unkeyedElements } from "../src/fittedKeys.js";
import { BLOCK_PPU, BLOCK_VIEWS, renderBlock, resetRenderCacheForTest } from "../src/renders.js";

const stub = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "fixtures/stub-exlib-shapes.mjs");

const box = (name: string, children: unknown[] = []): unknown => ({ name, children });

const shaft = JSON.stringify({
  elements: [
    box("Shaft1", [box("Barrel"), box("JointN", [box("SeamW")]), box("KeyN", [box("Key", [box("Taper")])]), box("JointS"), box("KeyS")]),
    box("Pulley", [box("Rim"), box("Hub")])
  ]
});

describe("unkeyedElements", () => {
  // Fails if a key group is listed, or a group holding one is drawn whole by its `/*` pattern.
  it("lists every element but the key groups", () => {
    expect(unkeyedElements(shaft)).toEqual(["Shaft1", "Shaft1/Barrel/*", "Shaft1/JointN/*", "Shaft1/JointS/*", "Pulley/*"]);
  });

  // Fails if the End<X>Joint form of the joint group is not read, or a key nested in a flush group is drawn.
  it("reads the joint group of the lipped shaft and the keys nested in its flush groups", () => {
    const lipped = JSON.stringify({
      elements: [
        box("Shaft1", [
          box("Core"),
          box("KeyN"),
          box("EndNJoint"),
          box("FlushN", [box("EndNJoint"), box("KeyN")])
        ])
      ]
    });
    expect(unkeyedElements(lipped)).toEqual(["Shaft1", "Shaft1/Core/*", "Shaft1/EndNJoint/*", "Shaft1/FlushN", "Shaft1/FlushN/EndNJoint/*"]);
  });

  // Fails if any group named Key<X> is dropped without a Joint<X> beside it: a key that is a part of its own stays.
  it("keeps a key group with no joint beside it", () => {
    const wheel = JSON.stringify({ elements: [box("Wheel", [box("Rim"), box("Key"), box("KeyN")])] });
    expect(unkeyedElements(wheel)).toEqual([]);
  });

  // Fails if the guard against a shape with no key goes: such a shape would be asked for a list of every group.
  it("answers empty for a shape with no fitted key or text that is no shape", () => {
    expect(unkeyedElements(JSON.stringify({ elements: [box("Frame", [box("Top")])] }))).toEqual([]);
    expect(unkeyedElements("not json")).toEqual([]);
  });
});

describe("unkeyedBlockElements and the block render", () => {
  let root: string;
  let blocktype: string;
  let log: string;

  beforeEach(async () => {
    resetRenderCacheForTest();
    resetArtDigestsForTest();
    root = await mkdtemp(path.join(os.tmpdir(), "exwiki-keys-"));
    await mkdir(path.join(root, "mods/iiex/assets/iiex/shapes/mpenergy"), { recursive: true });
    await mkdir(path.join(root, "mods/iiex/assets/iiex/blocktypes/mpenergy"), { recursive: true });
    await writeFile(path.join(root, "mods/iiex/assets/iiex/shapes/mpenergy/shaft.json"), shaft);
    blocktype = path.join(root, "mods/iiex/assets/iiex/blocktypes/mpenergy/shaft.json");
    await writeFile(
      blocktype,
      JSON.stringify({
        code: "mpenergy",
        shapebytype: { "*-we": { base: "iiex:mpenergy/shaft", rotateY: 90 }, "*-ns": { base: "iiex:mpenergy/shaft" } }
      })
    );
    log = path.join(root, "calls.log");
    await writeFile(log, "");
    process.env["STUB_LOG"] = log;
  });

  afterEach(async () => {
    delete process.env["STUB_LOG"];
    await rm(root, { recursive: true, force: true });
  });

  // Fails if the shape is looked for under another path than assets/<domain>/shapes of the mod holding the blocktype.
  it("reads the shape the blocktype names from its mod's assets", async () => {
    expect(await unkeyedBlockElements(blocktype, "iiex:mpenergy-we")).toHaveLength(5);
    expect(await unkeyedBlockElements(blocktype, null)).toHaveLength(5);
  });

  // Fails if a base in a domain with no shape file of its own throws instead of drawing whole.
  it("answers empty when the shape is not found", async () => {
    await writeFile(blocktype, JSON.stringify({ shape: { base: "game:block/none" } }));
    expect(await unkeyedBlockElements(blocktype, null)).toEqual([]);
  });

  // Fails if the tool is not told to leave the keys out of a block's picture.
  it("passes the key-free list to the block tool", async () => {
    const options = { publicDir: path.join(root, "renders"), shapesCommand: stub, views: BLOCK_VIEWS, ppu: BLOCK_PPU };
    expect((await renderBlock(blocktype, null, options)).kind).toBe("ok");
    const call = (await readFile(log, "utf8")).split("\n").find((line) => line.startsWith("block "));
    expect(call).toContain("--selective Shaft1,Shaft1/Barrel/*,Shaft1/JointN/*,Shaft1/JointS/*,Pulley/*");
  });

  // Fails if a list given by the caller is replaced by the key-free one.
  it("leaves a list the caller gave alone", async () => {
    const options = { publicDir: path.join(root, "renders"), shapesCommand: stub, views: BLOCK_VIEWS, ppu: BLOCK_PPU };
    await renderBlock(blocktype, null, options, ["Pulley/*"]);
    const call = (await readFile(log, "utf8")).split("\n").find((line) => line.startsWith("block "));
    expect(call).toContain("--selective Pulley/*");
    expect(call).not.toContain("Shaft1");
  });
});
