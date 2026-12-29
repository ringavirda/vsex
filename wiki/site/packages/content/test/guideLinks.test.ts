import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import sharp from "sharp";
import { build } from "../src/build.js";
import { handbookHash } from "../src/handbook.js";
import { feedsGraph, guideCodes, guideOf, type GuideCodes } from "../src/kinds/guideLinks.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { PageIndex } from "../src/pages.js";
import type { RouteStep } from "../src/routes.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const codes = (have: string[], need: string[] = [], shown: string[] = []): GuideCodes => ({ have, need, shown });
const step = (id: string, makes: string, takes: string[], station?: string): RouteStep => ({
  id,
  makes: { code: makes, count: 1 },
  takes: takes.map((code) => ({ code, count: 1 })),
  mode: "hand",
  ...(station === undefined ? {} : { station })
});

describe("what a guide page names", () => {
  // Fails if an :item of the steps counts as had, a number counts as a code, or a short code keeps no domain.
  it("reads have, need and what is shown built", () => {
    const body = [
      ":::need",
      "- :item[iiex:need-n]",
      ":::",
      ":::have",
      '- :pic{item="iiex:a"} :item[iiex:a]',
      ":::",
      ":::steps",
      "1. Take :item[iiex:step].",
      "   ::takes{block=forming-mill-n stage=2}",
      "   ::grid{recipe=die pick=iiex:die}",
      "   ::grid{recipe=piles pick=3}",
      ":::"
    ].join("\n");
    expect(guideCodes(body, "iiex")).toEqual(codes(["iiex:a"], ["iiex:need-n"], ["iiex:forming-mill-n", "iiex:die"]));
  });

  // Fails if a later guide that has the thing loses to an earlier one that only shows it, the later of two wins,
  // or a turned code misses its page.
  it("takes the first guide that has the thing, else the first that shows it", () => {
    const guides = [
      { name: "shows", codes: codes([], [], ["iiex:mill-south", "iiex:die"]) },
      { name: "has", codes: codes(["iiex:mill-north"]) },
      { name: "again", codes: codes(["iiex:mill-north"]) }
    ];
    expect(guideOf(["iiex:mill-east"], guides)?.name).toBe("has");
    expect(guideOf(["iiex:die"], guides)?.name).toBe("shows");
    expect(guideOf(["iiex:other"], guides)).toBeUndefined();
  });

  // Each later page is fed for one reason only, and `before` for none: it stands earlier.
  it("feeds the later pages that need the item, make something of it or make something at it", () => {
    const guides = [
      { name: "before", codes: codes([], ["iiex:iron"]) },
      { name: "own", codes: codes(["iiex:iron", "iiex:forming-mill-n"]) },
      { name: "needs", codes: codes([], ["iiex:iron"]) },
      { name: "takes", codes: codes(["iiex:bar"]) },
      { name: "at", codes: codes(["iiex:rod"]) },
      { name: "apart", codes: codes(["iiex:clay"]) }
    ];
    const steps = [
      step("bar", "iiex:bar", ["iiex:@(iron|steel)"]),
      step("rod", "iiex:rod", ["iiex:blank"], "iiex:forming-mill-*"),
      step("clay", "iiex:clay", ["iiex:mud"])
    ];
    const graph = feedsGraph(1, guides, steps);
    expect(graph?.edges).toEqual([
      { from: "iiex:iron", to: "guide:needs" },
      { from: "iiex:iron", to: "guide:takes" },
      { from: "iiex:forming-mill-n", to: "guide:at" }
    ]);
    expect(graph?.nodes.map((node) => node.id)).toEqual(["iiex:iron", "iiex:forming-mill-n", "guide:needs", "guide:takes", "guide:at"]);
    expect(feedsGraph(5, guides, steps)).toBeNull();
  });
});

const TABLE = `---
kinds:
  stations:
    - group: Mills
      pages:
        - slug: mill
          blocks: ["iiex:handmill-*"]
  parts:
    - group: Parts
      pages:
        - slug: gear
          blocks: ["iiex:gear-*"]
---
`;

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;
let pages: Map<string, string>;
let errors: string[];

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-guidelinks-"));
  const workspace = path.join(temp, "workspace");
  await cp(fixtureWorkspace, workspace, { recursive: true });
  const wiki = path.join(workspace, "wiki/pages/iiex");
  const assets = path.join(workspace, "mods/iiex/assets/iiex");
  const write = async (file: string, text: string): Promise<void> => {
    await mkdir(path.dirname(file), { recursive: true });
    await writeFile(file, text);
  };
  await write(path.join(wiki, "_pages.md"), TABLE);
  await write(path.join(wiki, "_generated/releases.json"), JSON.stringify({ later: [] }));
  await write(path.join(wiki, "_generated/routes.json"), JSON.stringify({ steps: [step("rivet", "iiex:rivet-iron-round", ["iiex:gear-iron"], "iiex:handmill-stone")] }));
  await write(path.join(wiki, "guide/_goals.md"), "---\npictures:\n  two: two.webp\ngoals:\n  - title: All\n    pages: [one, two]\n---\n");
  const bodies: Record<string, string> = {
    one: ":::have\n- :item[iiex:handmill-stone]\n:::\n",
    two: ":::have\n- :item[iiex:rivet-iron-round]\n:::\n"
  };
  for (const [at, name] of ["one", "two"].entries()) {
    const stem = `0${at + 1}-${name}`;
    await write(path.join(assets, "config/handbook", `${stem}.json`), JSON.stringify({ pageCode: `iiex-${name}`, title: "iiex:block-handmill-stone" }));
    await write(path.join(assets, "handbook/en", `${stem}.vtml`), name);
    await write(path.join(wiki, "guide", `${name}.md`), `---\nhandbook: ${stem}\nread: ${handbookHash(name)}\n---\n${bodies[name]}`);
  }
  await mkdir(path.join(wiki, "images"), { recursive: true });
  for (const name of ["mill", "two"]) {
    await sharp({ create: { width: 8, height: 8, channels: 3, background: "#888" } }).webp().toFile(path.join(wiki, "images", `${name}.webp`));
  }
  resetRenderCacheForTest();
  const outDir = path.join(temp, "out");
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, "renders"),
    imagesDir: path.join(temp, "images"),
    shapesCommand: stub
  });
  resetRenderCacheForTest();
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  pages = new Map(index.pages.map((page) => [page.slug, page.html ?? ""]));
  errors = result.errors;
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

describe("the built links", () => {
  // Fails if a thing's page does not open with its guide step, or a thing no guide names gets one.
  it("opens a thing's page with its guide step", () => {
    expect(errors.filter((line) => !/is on no page|has no picture/.test(line))).toEqual([]);
    expect(pages.get("stations/mill")).toMatch(/^<div class="guideline"><a href="\/current\/iiex\/guide\/one\/">Guide: step 1, [^<]+<\/a><\/div>/);
    expect(pages.get("parts/gear")).not.toContain("guideline");
  });

  // Fails if the graph is left out, stands below the neighbour links, loses a page's picture or draws on a page that
  // feeds nothing.
  it("draws what a guide page feeds above its neighbour links", () => {
    const one = pages.get("guide/one") ?? "";
    expect(one).toContain('data-code="guide:two"');
    expect(one).toMatch(/href="\/current\/iiex\/guide\/two\/"[^>]*><img class="gpic" src="[^"]*two[^"]*\.webp"/);
    expect(one.indexOf('class="feeds"')).toBeGreaterThan(-1);
    expect(one.indexOf('class="feeds"')).toBeLessThan(one.indexOf('class="turn"'));
    expect(pages.get("guide/two")).not.toContain('class="feeds"');
  });
});
