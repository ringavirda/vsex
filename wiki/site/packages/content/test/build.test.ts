import { describe, expect, it, beforeEach, afterEach } from "vitest";
import { existsSync } from "node:fs";
import { mkdtemp, readdir, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build, type PageIndex, type SectionIndex } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const schematicWorkspace = path.resolve(here, "fixtures/schematic-build-workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

let outDir: string;
let brandDir: string;
let schematicsDir: string;
let rendersDir: string;

// The fixture's own game install, so a vanilla name never depends on which
// one the shell that runs the suite has.
const savedInstall = process.env["VINTAGE_STORY"];

beforeEach(async () => {
  outDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-content-"));
  brandDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-brand-"));
  schematicsDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-schematics-"));
  rendersDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-renders-"));
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
});

afterEach(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(outDir, { recursive: true, force: true });
  await rm(brandDir, { recursive: true, force: true });
  await rm(schematicsDir, { recursive: true, force: true });
  await rm(rendersDir, { recursive: true, force: true });
});

function fixtureBuild() {
  return build({ workspace: fixtureWorkspace, outDir, brandDir, schematicsDir, rendersDir, shapesCommand: stub });
}

async function readIndex(...parts: string[]): Promise<PageIndex> {
  return (await readBuilt(path.join(outDir, ...parts))) as PageIndex;
}

describe("build tabs", () => {
  // Fails if the docsDir condition is dropped: the legacy keys would get tabs.
  it("gives a key with design docs tabs and a key without none", async () => {
    await fixtureBuild();

    const iiex = await readIndex("current", "iiex", "index.json");
    expect(iiex.tabs?.map((tab) => tab.id)).toEqual(["wiki", "guides"]);
    const guides = iiex.tabs?.find((tab) => tab.id === "guides");
    expect(JSON.stringify(guides?.nav)).toContain("mechanics/hot-blast");
    expect(JSON.stringify(guides?.nav)).not.toContain("blocks/engine/beam");
    expect((await readIndex("modders", "0.9", "index.json")).tabs).toBeUndefined();
  });
});

describe("build library", () => {
  async function readSection(): Promise<SectionIndex> {
    return (await readBuilt(path.join(outDir, "library", "section.json"))) as SectionIndex;
  }

  // Fails if the library is not planned: no section file.
  it("writes a book page and a note page for every row and file, with the PDF kept on the site", async () => {
    const result = await fixtureBuild();
    const section = await readSection();
    const kirk = section.pages.find((page) => page.slug === "cupolafurnace01kirk");

    expect(result.errors).toEqual([]);
    expect(section.pages.filter((page) => page.kind === "book")).toHaveLength(2);
    expect(section.pages.filter((page) => page.slug.startsWith("notes/"))).toHaveLength(4);
    expect(kirk?.html).toContain('href="/books/cupolafurnace01kirk.pdf"');
    expect(kirk?.html).toContain("archive.org/details/cupolafurnace01kirk");
    expect(result.warnings.filter((warning) => warning.includes("/books/"))).toEqual([]);
    expect(section.nav?.map((group) => group.title)).toEqual(["Books", "Notes", "Other sources"]);
  });

  // Fails if the resolver is not handed to the note pages.
  it("links a note to another note and drops its link to a file outside the notes", async () => {
    await fixtureBuild();
    const note = (await readSection()).pages.find((page) => page.slug === "notes/kirk-book");

    expect(note?.html).toContain('href="/library/notes/truran-blast/#pigs"');
    expect(note?.html).not.toContain("README.md");
  });

  // Fails if a key gets a Library page or tab again.
  it("gives no key a Library page or tab", async () => {
    await fixtureBuild();
    const iiex = await readIndex("current", "iiex", "index.json");

    expect(iiex.tabs?.some((tab) => tab.id === ("library" as string))).toBe(false);
    expect(iiex.pages.some((page) => page.slug === "library")).toBe(false);
    expect(iiex.counts.pages).toBe(iiex.pages.filter((page) => page.kind === "wiki").length);
  });
});

describe("build", () => {
  it("writes an index per source and collects warnings for missing sources", async () => {
    const result = await fixtureBuild();

    expect(result.warnings.some((w) => w.includes("modders/0.7"))).toBe(true);
    expect(result.warnings.some((w) => w.includes("current/smex"))).toBe(true);

    const modders = await readIndex("modders", "0.9", "index.json");
    expect(modders.pages).toHaveLength(2);
    expect(modders.nav[0]?.title).toBe("Fixture");
    expect(modders.title).toBe("Home");

    const preview = await readIndex("current", "iiex", "index.json");
    expect(preview.pages.map((p) => p.slug)).toEqual([
      "Home",
      "mechanics/hot-blast",
      "structures/core",
      "blocks/canal/brick/bend",
      "blocks/canal/cobblestone/bend",
      "blocks/engine/beam",
      "blocks/engine/pump",
      "blocks/furnace/core",
      "blocks/mill/handmill",
      "items/diagram",
      "items/fastener",
      "items/gear",
      "items/pattern",
      "items/rivet",
      "notation"
    ]);

    const missing = await readIndex("modders", "0.7", "index.json");
    expect(missing.pages).toEqual([]);
    expect(missing.nav).toEqual([]);
    expect(missing.title).toBe("0.7");
  });

  it("never builds a wiki folder's underscore file as a page", async () => {
    await fixtureBuild();
    const preview = await readIndex("current", "iiex", "index.json");

    expect(preview.pages.some((page) => page.slug.startsWith("_"))).toBe(false);
    expect(preview.pages.some((page) => page.slug === "_groups")).toBe(false);
  });

  it("cuts a Home page's first paragraph at its first full stop and counts the pages", async () => {
    await fixtureBuild();

    const modders = await readIndex("modders", "0.9", "index.json");
    expect(modders.summary).toBe("Welcome to the fixture wiki.");
    expect(modders.counts).toEqual({
      pages: 2,
      mechanics: 0,
      structures: 0,
      megablocks: 0,
      blocks: 0,
      items: 0
    });

    const preview = await readIndex("current", "iiex", "index.json");
    expect(preview.summary).toBe("The fixture mod's one wiki page, on exlib 0.8.");
    expect(preview.counts).toEqual({
      pages: 2,
      mechanics: 1,
      structures: 1,
      megablocks: 1,
      blocks: 5,
      items: 5
    });

    const missing = await readIndex("modders", "0.7", "index.json");
    expect(missing.summary).toBe(null);
  });

  it("gives a wiki page the workspace-relative path of its markdown file", async () => {
    await fixtureBuild();

    const modders = await readIndex("modders", "0.9", "index.json");
    const home = modders.pages.find((page) => page.slug === "Home");
    expect(home?.source).toBe("wiki/pages/exlib/Home.md");
  });

  it("copies a key's logo into the brand directory, or leaves it null when missing", async () => {
    const result = await fixtureBuild();

    const modders = await readIndex("modders", "0.9", "index.json");
    expect(modders.logo).toMatch(/^\/brand\/modders-0\.9\.[0-9a-f]{8}\.jpg$/);
    expect(existsSync(path.join(brandDir, path.basename(modders.logo ?? "")))).toBe(true);

    const preview = await readIndex("current", "iiex", "index.json");
    expect(preview.logo).toBe(null);
    expect(result.warnings.some((w) => w.includes("logo for current/iiex"))).toBe(true);
  });

  it("threads schematicsDir and shapesCommand through to a page's schematic directive", async () => {
    const nested = await mkdtemp(path.join(os.tmpdir(), "exwiki-build-schematics-"));
    try {
      await build({
        workspace: schematicWorkspace,
        outDir,
        brandDir,
        schematicsDir: nested,
        rendersDir,
        shapesCommand: stub
      });

      const preview = await readIndex("current", "iiex", "index.json");
      const home = preview.pages.find((page) => page.slug === "Home");
      expect(home?.html).toContain('<figure class="schematic">');
      expect(existsSync(nested) && (await readdir(nested)).length > 0).toBe(true);
    } finally {
      await rm(nested, { recursive: true, force: true });
    }
  });
});
