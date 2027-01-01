import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { citedBooks, leadPicture, placePictures } from "../src/homeMap.js";
import { readStrip } from "../src/kinds/guide.js";
import type { CitedBy } from "../src/citations.js";
import type { Page, PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const page = (slug: string, html: string, kind: Page["kind"] = "machine"): Page => ({ slug, title: slug, html, headings: [], kind });
const indexOf = (pages: Page[]): PageIndex =>
  ({ section: "current", key: "iiex", title: "iiex", pages, nav: [], summary: null, counts: {}, logo: null }) as unknown as PageIndex;

describe("leadPicture", () => {
  // Fails if the first image is not the one taken.
  it("answers the src of the first image of a body", () => {
    expect(leadPicture('<p>x</p><img alt="a" src="/images/a.webp" width="9"><img src="/images/b.webp">')).toBe("/images/a.webp");
  });

  // Fails if the thumbnail of a linked page is taken for the page's own picture.
  it("passes over a graph thumbnail", () => {
    expect(leadPicture('<img class="gpic" src="/images/a.webp"><img src="/images/b.webp">')).toBe("/images/b.webp");
    expect(leadPicture('<img class="gpic" src="/images/a.webp">')).toBeNull();
  });

  // Fails if a body with no image answers a path.
  it("answers null for a body with no image", () => {
    expect(leadPicture("<p>no picture</p>")).toBeNull();
  });
});

describe("placePictures", () => {
  // Fails if a page that shows a picture does not carry it, or one that shows none gets one.
  it("sets the picture of each page that shows one", () => {
    const index = indexOf([page("machines/a", '<img src="/images/a.webp">'), page("machines/b", "<p>b</p>")]);

    placePictures(index, {}, "g.md", []);

    expect(index.pages.map((entry) => entry.picture)).toEqual(["/images/a.webp", undefined]);
  });

  // Fails if a guide page without a picture does not take the one of the page the strip names.
  it("gives a guide page the picture of the page the strip names", () => {
    const errors: string[] = [];
    const index = indexOf([
      page("machines/cupola", '<img src="/images/cupola.webp">'),
      page("guide/cupola", "<p>text</p>", "guide")
    ]);

    placePictures(index, { cupola: "machines/cupola" }, "g.md", errors);

    expect(index.pages[1]?.picture).toBe("/images/cupola.webp");
    expect(errors).toEqual([]);
  });

  // Fails if a guide page keeps the first picture it shows, an item's icon, where the strip names another.
  it("puts the strip's picture before the one a guide page shows itself", () => {
    const index = indexOf([
      page("machines/cupola", '<img src="/images/cupola.webp">'),
      page("guide/cupola", '<img src="/images/own.webp">', "guide")
    ]);

    placePictures(index, { cupola: "machines/cupola" }, "g.md", []);

    expect(index.pages[1]?.picture).toBe("/images/cupola.webp");
  });

  // Fails if a strip entry that names no guide page, or a page with no picture, passes.
  it("names a strip entry that leads nowhere", () => {
    const errors: string[] = [];
    const index = indexOf([page("machines/bare", "<p>x</p>"), page("guide/bare", "<p>x</p>", "guide")]);

    placePictures(index, { ghost: "machines/bare", bare: "machines/bare" }, "g.md", errors);

    expect(errors).toEqual([
      "g.md: strip names ghost, which is no guide page",
      "g.md: strip gives bare the page machines/bare, which has no picture",
      "g.md: guide page guide/bare has no picture"
    ]);
  });

  // Fails if a strip entry that is a public image path is looked up as a page, or not taken as the picture.
  it("gives a guide page the image a strip path names", () => {
    const errors: string[] = [];
    const index = indexOf([page("guide/plant", "<p>x</p>", "guide")]);

    placePictures(index, { plant: "/images/plant.1234abcd.png" }, "g.md", errors);

    expect(index.pages[0]?.picture).toBe("/images/plant.1234abcd.png");
    expect(errors).toEqual([]);
  });

  // Fails if a guide page that ends with no picture, from the strip or its own body, passes the build.
  it("names a guide page left without a picture", () => {
    const errors: string[] = [];
    const index = indexOf([page("guide/shown", '<img src="/images/a.webp">', "guide"), page("guide/numbered", "<p>x</p>", "guide")]);

    placePictures(index, {}, "g.md", errors);

    expect(errors).toEqual(["g.md: guide page guide/numbered has no picture"]);
  });

  // Fails if two guide pages may show the same picture, whether the strip gave it or the page shows it itself.
  it("names two guide pages that show the same picture", () => {
    const errors: string[] = [];
    const index = indexOf([
      page("machines/cupola", '<img src="/images/cupola.webp">'),
      page("guide/cupola", "<p>x</p>", "guide"),
      page("guide/furnace", "<p>x</p>", "guide"),
      page("guide/own", '<img src="/images/cupola.webp">', "guide"),
      page("guide/other", '<img src="/images/other.webp">', "guide")
    ]);

    placePictures(index, { cupola: "machines/cupola", furnace: "machines/cupola" }, "g.md", errors);

    expect(errors).toEqual([
      "g.md: guide pages guide/cupola and guide/furnace show the same picture",
      "g.md: guide pages guide/cupola and guide/own show the same picture"
    ]);
  });
});

describe("citedBooks", () => {
  const entry = (section: "current" | "preview", key: string) => ({ section, key, slug: "s", title: "t", folios: [1] });

  // Fails if a book another key cites is listed, or the order of first citation is lost.
  it("lists the books the key's pages cite, in the order met", () => {
    const cited: CitedBy = new Map([
      ["kirk", [entry("current", "iiex")]],
      ["other", [entry("preview", "iiex"), entry("current", "siex")]],
      ["overman", [entry("current", "siex"), entry("current", "iiex")]]
    ]);

    expect(citedBooks(cited, "current", "iiex")).toEqual(["kirk", "overman"]);
    expect(citedBooks(cited, "current", "smex")).toEqual([]);
  });
});

describe("readStrip", () => {
  let dir: string;

  beforeEach(async () => {
    dir = await mkdtemp(path.join(os.tmpdir(), "exwiki-strip-"));
    await mkdir(path.join(dir, "guide"));
  });

  afterEach(async () => {
    await rm(dir, { recursive: true, force: true });
  });

  // Fails if the strip is read from another key of the file, or an entry that is no slug is let through.
  it("reads the strip of the goals file and names an entry that is no slug", async () => {
    await writeFile(path.join(dir, "guide/_goals.md"), "---\ngoals: []\nstrip:\n  cupola: machines/cupola\n  bad: 3\n---\n");
    const errors: string[] = [];

    expect(await readStrip(dir, errors)).toEqual({ cupola: "machines/cupola" });
    expect(errors).toEqual(["guide/_goals.md: strip entry bad is not a page slug"]);
  });

  // Fails if a missing file or a file with no strip throws or answers an entry.
  it("answers an empty strip when the file or the entry is missing", async () => {
    expect(await readStrip(dir, [])).toEqual({});
    await writeFile(path.join(dir, "guide/_goals.md"), "---\ngoals: []\n---\n");
    expect(await readStrip(dir, [])).toEqual({});
  });
});

describe("the home map's data in a build", () => {
  const savedInstall = process.env["VINTAGE_STORY"];
  let workspace: string;
  let outDir: string;
  let brandDir: string;

  beforeEach(async () => {
    workspace = await mkdtemp(path.join(os.tmpdir(), "exwiki-homemap-"));
    outDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-homemap-out-"));
    brandDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-homemap-brand-"));
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["VINTAGE_STORY"] = path.join(workspace, ".game/1.22");
  });

  afterEach(async () => {
    if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
    else process.env["VINTAGE_STORY"] = savedInstall;
    for (const at of [workspace, outDir, brandDir]) await rm(at, { recursive: true, force: true });
  });

  // Fails if the build drops the mod's version or dependencies, or counts the game among the needed mods.
  it("writes the release the mod's modinfo states into the index", async () => {
    const modinfo = path.join(workspace, "mods/iiex/src/modinfo.json");
    await mkdir(path.dirname(modinfo), { recursive: true });
    await writeFile(modinfo, JSON.stringify({ version: "0.7.0", dependencies: { game: "1.22.0", exlib: "0.8.4" } }));

    await build({ workspace, outDir, brandDir, shapesCommand: stub, rendersDir: path.join(workspace, "renders-out"), schematicsDir: path.join(workspace, "schematics-out") });
    const iiex = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;

    expect(iiex.status).toEqual({ version: "0.7.0", game: "1.22.0", needs: [{ mod: "exlib", version: "0.8.4" }], download: "https://mods.vintagestory.at/iiex" });
  });

  // Fails if a build drops the roadmap's releases or the books a design page cites from the index.
  it("writes the roadmap's releases and the books the key's pages cite into the index", async () => {
    const wiki = path.join(workspace, "wiki/pages/iiex");
    await writeFile(
      path.join(wiki, "roadmap.json"),
      JSON.stringify({
        releases: [{ id: "alpha", title: "Alpha", line: "The iron works." }],
        stages: [{ title: "S", summary: "s", release: "alpha", items: [{ name: "x", state: "done", release: "alpha", page: null }] }]
      })
    );
    const design = path.join(workspace, "wiki/pages/iiex/design/cupola.md");
    await mkdir(path.dirname(design), { recursive: true });
    await writeFile(design, "---\npublic: true\nmods: [iiex]\n---\n# Cupola\n\nHot (Kirk p. 57).\n");

    await build({ workspace, outDir, brandDir, shapesCommand: stub, rendersDir: path.join(workspace, "renders-out"), schematicsDir: path.join(workspace, "schematics-out") });
    const iiex = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;

    expect(iiex.releases).toEqual([{ id: "alpha", title: "Alpha", line: "The iron works." }]);
    expect(iiex.books).toEqual(["cupolafurnace01kirk"]);
  });
});
