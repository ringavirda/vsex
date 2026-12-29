import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import sharp from "sharp";
import { build } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;

interface Built {
  current: PageIndex;
  later: PageIndex;
  errors: string[];
}

// Every family of the fixture mod: furnacecore, handmill, beamengine, fluidpump, the two canalbend files, gear, rivet, fastener, pattern, diagram.
const GOOD = `---
kinds:
  machines:
    - group: Furnaces
      pages:
        - slug: furnace
          blocks: ["iiex:furnacecore-*"]
    - group: Power
      pages:
        - slug: engines
          title: Engines
          blocks: ["iiex:beamengine-*", "iiex:fluidpump-*"]
  stations:
    - group: Mills
      pages:
        - slug: mill
          blocks: ["iiex:handmill-*"]
  parts:
    - group: Gears
      pages:
        - slug: gear
          blocks: ["iiex:gear-*"]
        - slug: fastening
          states:
            rivet: ["iiex:rivet-*"]
            fastener: ["iiex:fastener-*"]
    - group: Canals
      pages:
        - slug: canal
          blocks: ["iiex:canalbend*"]
  materials:
    - group: Tackle
      pages:
        - slug: tackle
          blocks: ["iiex:pattern-*", "iiex:diagram-*"]
---
`;

async function buildTable(name: string, table: string, drawings = ""): Promise<Built> {
  const workspace = path.join(temp, name);
  await cp(fixtureWorkspace, workspace, { recursive: true });
  const docs = path.join(workspace, "wiki/pages");
  await mkdir(path.join(docs, "iiex/_generated"), { recursive: true });
  await writeFile(path.join(docs, "iiex/_pages.md"), table);
  await mkdir(path.join(docs, "iiex/images"), { recursive: true });
  for (const slug of ["furnace", "engines", "mill"]) {
    await sharp({ create: { width: 8, height: 8, channels: 3, background: "#888" } }).webp().toFile(path.join(docs, "iiex/images", `${slug}.webp`));
  }
  if (drawings !== "") {
    await writeFile(path.join(docs, "iiex/_drawings.md"), `---\ndrawings:\n${drawings}---\n`);
    await mkdir(path.join(workspace, "wiki/drawings/items"), { recursive: true });
    await writeFile(path.join(workspace, "wiki/drawings/items/rod-proposed.json"), "{}");
  }
  await writeFile(path.join(docs, "iiex/_generated/releases.json"), JSON.stringify({ later: [] }));
  await mkdir(path.join(docs, "iiex-later"), { recursive: true });
  await writeFile(path.join(docs, "iiex-later/Home.md"), "# Coming next\n\nWhat the release leaves out.\n");
  await mkdir(path.join(docs, "iiex/design"), { recursive: true });
  await writeFile(path.join(docs, "iiex/design/pig.md"), "---\npublic: true\nmods: [iiex]\n---\n# Pig\n\nPig iron is cast.\n");
  resetRenderCacheForTest();
  const outDir = path.join(temp, `out-${name}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${name}`),
    imagesDir: path.join(temp, `images-${name}`),
    shapesCommand: stub
  });
  resetRenderCacheForTest();
  return {
    current: (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex,
    later: (await readBuilt(path.join(outDir, "preview", "iiex", "index.json"))) as PageIndex,
    errors: result.errors
  };
}

let good: Built;

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-table-"));
  good = await buildTable("good", GOOD);
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

const errorsOf = async (name: string, table: string): Promise<string[]> =>
  (await buildTable(name, table)).errors.filter((error) => error.includes("_pages.md"));

describe("a page table", () => {
  // Fails if a page is built at the old family slug or takes a kind from the shape of its golden.
  it("builds each page at its kind and slug", () => {
    expect(good.errors).toEqual([]);
    const pages = good.current.pages.filter((page) => page.kind !== "wiki" && page.kind !== "design");
    expect(pages.map((page) => [page.slug, page.kind, page.title])).toEqual(
      expect.arrayContaining([
        ["machines/furnace", "machine", "Furnace Core"],
        ["machines/engines", "machine", "Engines"],
        ["stations/mill", "station", "Hand Mill"],
        ["parts/gear", "part", "Gear"],
        ["parts/fastening", "part", "Fastener"],
        ["materials/tackle", "material", "Plate Pattern and Rod Pattern"]
      ])
    );
    expect(good.current.pages.some((page) => page.slug.startsWith("blocks/") || page.slug.startsWith("structures/"))).toBe(false);
  });

  // Fails if a page of one family drops that family's own text for the shared page.
  it("shows a page of one family as that family's page", () => {
    const html = good.current.pages.find((page) => page.slug === "machines/furnace")?.html ?? "";
    expect(html).toContain("The core of the fixture furnace.");
    const shared = good.current.pages.find((page) => page.slug === "machines/engines")?.html ?? "";
    expect(shared).toContain('<div class="machine">');
    expect(shared).toContain('<ol class="stages">');
  });

  // Fails if the tabs follow the kind groups of the legacy tabs, or a group or page is out of the table's order.
  it("makes a tab of each kind with its groups in the order of the table", () => {
    const tabs = good.current.tabs ?? [];
    expect(tabs.map((tab) => [tab.id, tab.slug])).toEqual([
      ["machines", "machines/furnace"],
      ["stations", "stations/mill"],
      ["parts", "parts/gear"],
      ["materials", "materials/tackle"],
      ["mechanics", "mechanics/hot-blast"],
      ["design", "design/pig"]
    ]);
    const machines = tabs.find((tab) => tab.id === "machines")?.nav ?? [];
    expect(machines.map((group) => [group.title, group.children.map((child) => child.slug)])).toEqual([
      ["Furnaces", ["machines/furnace"]],
      ["Power", ["machines/engines"]]
    ]);
  });

  // Fails if a key with no guide page gets a Guide tab or sidebar group, or loses the page about the marks.
  it("gives a key with no guide page no Guide and keeps its notation page", () => {
    expect(good.current.nav.map((group) => group.title)).not.toContain("Guide");
    expect(good.current.pages.map((page) => page.slug)).toContain("notation");
  });

  // Fails if the old family and structure slugs do not lead to the page and state that hold the family.
  it("sends the old addresses of the later side to the page and state of the table", () => {
    const redirects = good.later.redirects ?? {};
    expect(redirects["items/rivet"]).toBe("/current/iiex/parts/fastening/#rivet");
    expect(redirects["items/fastener"]).toBe("/current/iiex/parts/fastening/#fastener");
    expect(redirects["blocks/furnace/core"]).toBe("/current/iiex/machines/furnace/");
    expect(redirects["structures/core"]).toBe("/current/iiex/machines/furnace/");
  });

  // Fails if the later side builds the design pages again instead of answering for the current side's.
  it("builds the design pages under the current side only", () => {
    expect(good.current.pages.map((page) => page.slug)).toContain("design/pig");
    expect(good.later.pages.map((page) => page.slug)).not.toContain("design/pig");
    expect(good.later.redirects?.["design/pig"]).toBe("/current/iiex/design/pig/");
  });

  // Fails if a family left off the table builds clean.
  it("fails on a family that is on no page", async () => {
    const errors = await errorsOf("none", GOOD.replace(', "iiex:diagram-*"', ""));
    expect(errors).toEqual([expect.stringContaining("items/diagram is on no page")]);
  });

  // Fails if a family on two pages builds clean.
  it("fails on a family that is on two pages, naming both", async () => {
    const errors = await errorsOf("two", GOOD.replace('blocks: ["iiex:gear-*"]', 'blocks: ["iiex:gear-*", "iiex:handmill-*"]'));
    expect(errors).toEqual([expect.stringMatching(/blocks\/mill\/handmill is on two pages, stations\/mill and parts\/gear/)]);
  });

  // Fails if a selector that reaches nothing builds clean.
  it("fails on a selector that reaches no family", async () => {
    const errors = await errorsOf("nothing", GOOD.replace('"iiex:fluidpump-*"', '"iiex:fluidpump-*", "iiex:nothing-*"'));
    expect(errors).toEqual([expect.stringContaining("machines/engines: iiex:nothing-* reaches no family")]);
  });

  // Fails if a page with no selector builds clean.
  it("fails on a page with no family", async () => {
    const errors = await errorsOf("empty", GOOD.replace("  stations:", "    - group: Empty\n      pages:\n        - slug: bare\n  stations:"));
    expect(errors).toEqual([expect.stringContaining("machines/bare has no family")]);
  });
});

describe("_drawings.md on a key with a page table", () => {
  const fastening = async (name: string, state: string): Promise<{ html: string; errors: string[] }> => {
    const built = await buildTable(name, GOOD, `  "parts/fastening#${state}": items/rod-proposed.json\n`);
    return {
      html: built.current.pages.find((page) => page.slug === "parts/fastening")?.html ?? "",
      errors: built.errors.filter((error) => error.includes("_drawings.md"))
    };
  };

  // Fails if a row's state is read as part of the page's slug, or if a row draws every family of its page.
  it("draws the state a row names and no other", async () => {
    const panel = (html: string, state: string): string =>
      html.split("<section ").find((part) => part.startsWith(`class="state" data-state="${state}"`)) ?? "";
    const first = await fastening("drawn-first", "rivet");
    expect(first.errors).toEqual([]);
    expect(panel(first.html, "rivet")).toContain("rod-proposed");
    expect(panel(first.html, "fastener")).not.toContain("rod-proposed");
    const other = await fastening("drawn-other", "fastener");
    expect(other.errors).toEqual([]);
    expect(panel(other.html, "fastener")).toContain("rod-proposed");
    expect(panel(other.html, "rivet")).not.toContain("rod-proposed");
  });

  // Fails if only the page of the row is looked up.
  it("fails the build naming a row whose state is none of the page's", async () => {
    const { errors } = await fastening("drawn-none", "bolt");
    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain('no page "parts/fastening#bolt"');
  });
});
