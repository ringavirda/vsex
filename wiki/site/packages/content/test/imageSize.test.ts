import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import sharp from "sharp";
import { readImageSize, sizeAttributes } from "../src/imageSize.js";

let dir: string;

beforeAll(async () => {
  dir = await mkdtemp(path.join(os.tmpdir(), "exwiki-size-"));
  const raw = { create: { width: 37, height: 21, channels: 3 as const, background: "#888" } };
  await sharp(raw).png().toFile(path.join(dir, "a.png"));
  await sharp(raw).webp().toFile(path.join(dir, "lossy.webp"));
  await sharp(raw).webp({ lossless: true }).toFile(path.join(dir, "lossless.webp"));
  await sharp(raw).webp({ effort: 0 }).toFile(path.join(dir, "again.webp"));
  await sharp({ create: { ...raw.create, channels: 4 as const, background: "#8888" } }).webp().toFile(path.join(dir, "alpha.webp"));
  // A lossy frame whose width and height words carry the scaling bits in their top two.
  const lossy = Buffer.alloc(30);
  lossy.write("RIFF", 0, "latin1");
  lossy.write("WEBPVP8 ", 8, "latin1");
  lossy.writeUInt16LE(37 | 0x4000, 26);
  lossy.writeUInt16LE(21 | 0x8000, 28);
  await writeFile(path.join(dir, "scaled.webp"), lossy);
  await writeFile(path.join(dir, "sized.svg"), '<?xml version="1.0"?><svg xmlns="http://www.w3.org/2000/svg" width="272" height="302px"><g/></svg>');
  await writeFile(path.join(dir, "boxed.svg"), '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 120.5 60"><g/></svg>');
  await writeFile(path.join(dir, "percent.svg"), '<svg width="100%" height="100%" viewBox="0 0 10 20"></svg>');
  await writeFile(path.join(dir, "note.txt"), "not an image");
});

afterAll(async () => {
  await rm(dir, { recursive: true, force: true });
});

describe("readImageSize", () => {
  // Fails if a format reads its width and height from the wrong header field.
  it.each(["a.png", "lossy.webp", "lossless.webp", "again.webp", "alpha.webp", "scaled.webp"])("reads %s", (name) => {
    expect(readImageSize(path.join(dir, name))).toEqual({ width: 37, height: 21 });
  });

  it("reads an SVG's own size, else its viewBox", () => {
    expect(readImageSize(path.join(dir, "sized.svg"))).toEqual({ width: 272, height: 302 });
    expect(readImageSize(path.join(dir, "boxed.svg"))).toEqual({ width: 120.5, height: 60 });
    expect(readImageSize(path.join(dir, "percent.svg"))).toEqual({ width: 10, height: 20 });
  });

  it("answers null for a missing file and for another format", () => {
    expect(readImageSize(path.join(dir, "gone.png"))).toBeNull();
    expect(readImageSize(path.join(dir, "note.txt"))).toBeNull();
  });
});

describe("sizeAttributes", () => {
  it("writes whole pixels with a leading space, and nothing for an unknown size", () => {
    expect(sizeAttributes({ width: 120.5, height: 60 })).toBe(' width="121" height="60"');
    expect(sizeAttributes(null)).toBe("");
    expect(sizeAttributes(undefined)).toBe("");
  });
});
