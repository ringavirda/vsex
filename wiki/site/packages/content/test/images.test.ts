import { describe, expect, it, beforeEach, afterEach } from "vitest";
import { mkdir, mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { build, type PageIndex } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";

const WIKI = "wiki/pages/iiex";
const PNG = Buffer.from("89504e470d0a1a0a00000000", "hex");

let root: string;

beforeEach(async () => {
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-images-"));
  await mkdir(path.join(root, WIKI, "images"), { recursive: true });
});

afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

async function buildWith(page: string): Promise<{ errors: string[]; html: string; images: string[] }> {
  await writeFile(path.join(root, WIKI, "Vice.md"), page);
  const imagesDir = path.join(root, "public-images");
  const result = await build({
    workspace: root,
    outDir: path.join(root, "out"),
    brandDir: path.join(root, "brand"),
    schematicsDir: path.join(root, "schematics"),
    rendersDir: path.join(root, "renders"),
    plantsDir: path.join(root, "plants"),
    imagesDir
  });
  const index = (await readBuilt(path.join(root, "out", "current", "iiex", "index.json"))) as PageIndex;
  const images = await readdir(imagesDir).catch(() => [] as string[]);
  return { errors: result.errors, html: index.pages.find((p) => p.slug === "Vice")?.html ?? "", images };
}

describe("wiki images", () => {
  it("copies an image under images/ with a hashed name and rewrites the src", async () => {
    await writeFile(path.join(root, WIKI, "images", "vice-iso.png"), PNG);
    const { errors, html, images } = await buildWith("# Vice\n\n![The vice](images/vice-iso.png)\n");
    expect(errors).toEqual([]);
    expect(images).toHaveLength(1);
    expect(images[0]).toMatch(/^vice-iso\.[0-9a-f]{8}\.png$/);
    expect(html).toContain(`src="/images/${images[0]}"`);
    expect(html).toContain("<figcaption>The vice</figcaption>");
    expect(await readFile(path.join(root, "public-images", images[0] ?? ""))).toEqual(PNG);
  });

  // Fails if the page's image carries no width and height, or not the file's own.
  it("gives a copied image the width and height its file declares", async () => {
    const header = Buffer.alloc(24);
    PNG.copy(header);
    header.write("IHDR", 12, "latin1");
    header.writeUInt32BE(48, 16);
    header.writeUInt32BE(32, 20);
    await writeFile(path.join(root, WIKI, "images", "vice-iso.png"), header);
    const { html } = await buildWith("# Vice\n\n![The vice](images/vice-iso.png)\n");
    expect(html).toContain('width="48" height="32"');
  });

  it("is a build error naming the page when the file is missing", async () => {
    const { errors, images } = await buildWith("# Vice\n\n![The vice](images/gone.png)\n");
    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain("images/gone.png");
    expect(errors[0]).toContain("current/iiex/Vice");
    expect(images).toEqual([]);
  });

  it("leaves a url and a path outside images/ as written", async () => {
    const { errors, html, images } = await buildWith(
      "# Vice\n\n![a](https://example.org/a.png)\n\n![b](other/b.png)\n"
    );
    expect(errors).toEqual([]);
    expect(images).toEqual([]);
    expect(html).toContain('src="https://example.org/a.png"');
    expect(html).toContain('src="other/b.png"');
  });
});
