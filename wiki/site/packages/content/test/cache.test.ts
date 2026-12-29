import { chmod, copyFile, mkdtemp, mkdir, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { artDigest, resetArtDigestsForTest, toolFingerprint } from "../src/cache.js";
import { BLOCK_PPU, BLOCK_VIEWS, renderBlock, resetRenderCacheForTest } from "../src/renders.js";

describe("the cache keys", () => {
  it("takes a tool's fingerprint and an empty one from a tool without the command", async () => {
    resetArtDigestsForTest();
    const dir = await mkdtemp(path.join(os.tmpdir(), "exwiki-cache-"));
    const tool = path.join(dir, "tool.sh");
    await writeFile(tool, "#!/bin/sh\necho abc123\n", { mode: 0o755 });

    expect(await toolFingerprint(tool)).toBe("abc123");
    expect(await toolFingerprint("/bin/false")).toBe("");
  });

  // Fails if the script answers with a key for a tool that is not built.
  it("has no fingerprint of an unbuilt shape tool", async () => {
    resetArtDigestsForTest();
    const tree = await mkdtemp(path.join(os.tmpdir(), "exwiki-tool-"));
    await writeFile(path.join(tree, "vsex.slnx"), "");
    const script = path.join(tree, "exlib-shapes.sh");
    await copyFile(path.join(path.dirname(fileURLToPath(import.meta.url)), "../../../scripts/exlib-shapes.sh"), script);
    await chmod(script, 0o755);
    const saved = process.env["EXWIKI_WORKSPACE"];
    process.env["EXWIKI_WORKSPACE"] = tree;
    try {
      expect(await toolFingerprint(script)).toBe("");
    } finally {
      if (saved === undefined) delete process.env["EXWIKI_WORKSPACE"];
      else process.env["EXWIKI_WORKSPACE"] = saved;
    }
  });

  it("digests a mod's shapes and textures and changes when a shape does", async () => {
    resetArtDigestsForTest();
    const mod = await mkdtemp(path.join(os.tmpdir(), "exwiki-art-"));
    const shapes = path.join(mod, "assets", "demo", "shapes", "block");
    const definitions = path.join(mod, "tests", "Data", "goldens", "demo", "blocktypes");
    await mkdir(shapes, { recursive: true });
    await mkdir(definitions, { recursive: true });
    const definition = path.join(definitions, "thing.json");
    await writeFile(definition, "{}");
    await writeFile(path.join(shapes, "thing.json"), "{ \"elements\": [] }");

    const before = await artDigest(definition);
    expect(before).toMatch(/^[0-9a-f]{12}$/);
    expect(await artDigest(definition)).toBe(before);

    resetArtDigestsForTest();
    await writeFile(path.join(shapes, "thing.json"), "{ \"elements\": [1] }");
    expect(await artDigest(definition)).not.toBe(before);

    expect(await artDigest(path.join(os.tmpdir(), "nowhere.json"))).toBe("");
  });

  // Fails if the art digest skips the shapes or the textures, so a repainted or reshaped block keeps its picture.
  it("draws a block under another hash when a shape or a texture of its mod changes", async () => {
    const mod = await mkdtemp(path.join(os.tmpdir(), "exwiki-art-key-"));
    const art = path.join(mod, "assets/demo");
    for (const tree of ["blocktypes", "shapes", "textures"]) await mkdir(path.join(art, tree), { recursive: true });
    const definition = path.join(art, "blocktypes/thing.json");
    await writeFile(definition, "{}");
    await writeFile(path.join(art, "shapes/thing.json"), "{ \"elements\": [] }");
    await writeFile(path.join(art, "textures/thing.png"), "grey");
    const stub = path.join(path.dirname(fileURLToPath(import.meta.url)), "fixtures/stub-exlib-shapes.mjs");
    const options = { publicDir: path.join(mod, "renders"), shapesCommand: stub, views: BLOCK_VIEWS, ppu: BLOCK_PPU };
    const hash = async (): Promise<string> => {
      resetArtDigestsForTest();
      resetRenderCacheForTest();
      const result = await renderBlock(definition, null, options);
      return result.kind === "ok" ? result.render.hash : result.kind;
    };

    const first = await hash();
    expect(first).toMatch(/^[0-9a-f]{12}$/);
    expect(await hash()).toBe(first);

    await writeFile(path.join(art, "shapes/thing.json"), "{ \"elements\": [1] }");
    const reshaped = await hash();
    expect(reshaped).not.toBe(first);

    await writeFile(path.join(art, "textures/thing.png"), "red");
    expect(await hash()).not.toBe(reshaped);
  });
});
