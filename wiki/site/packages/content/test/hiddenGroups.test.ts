import { describe, expect, it, beforeAll, afterAll } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;

async function buildWorkspace(workspace: string): Promise<{ index: PageIndex; warnings: string[] }> {
  const outDir = path.join(temp, `out-${path.basename(workspace)}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${path.basename(workspace)}`),
    shapesCommand: stub
  });
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  return { index, warnings: result.warnings };
}

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-hidden-"));
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

describe("hidden families", () => {
  it("gives a hidden family no page, no sidebar entry and no card link, and reads its name as plain text", async () => {
    const workspace = path.join(temp, "hidden-family");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const groups = path.join(workspace, "wiki/pages/iiex/_groups.md");
    await writeFile(groups, '---\nhidden: ["iiex:gear-*"]\n---\n');
    const home = path.join(workspace, "wiki/pages/iiex/Home.md");
    await writeFile(home, `${await readFile(home, "utf8")}\n\nThe drivetrain turns a [[Gear]].\n`);
    resetRenderCacheForTest();

    try {
      const { index, warnings } = await buildWorkspace(workspace);

      expect(index.pages.some((page) => page.slug === "items/gear")).toBe(false);
      expect(
        index.nav.find((group) => group.title === "Items")?.children.some((child) => child.title === "Gear")
      ).toBe(false);

      // Its name in prose reads as plain text, not a broken link, and warns
      // of nothing.
      const homePage = index.pages.find((page) => page.slug === "Home");
      expect(homePage?.html).toContain("turns a Gear.");
      expect(homePage?.html).not.toContain("<a");
      expect(warnings.some((warning) => warning.includes('broken wiki link to "Gear"'))).toBe(false);

      // A recipe elsewhere that takes a hidden family as an ingredient still
      // names it, but no longer links it.
      const pattern = index.pages.find((page) => page.slug === "items/pattern");
      expect(pattern?.html).toContain("Gear");
      expect(pattern?.html).not.toMatch(/<a[^>]*>Gear<\/a>/);
    } finally {
      resetRenderCacheForTest();
    }
  });

  it("warns of a hand-written page for a hidden family, naming it", async () => {
    const workspace = path.join(temp, "hidden-orphan-body");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const groups = path.join(workspace, "wiki/pages/iiex/_groups.md");
    await writeFile(groups, '---\nhidden: ["iiex:gear-*"]\n---\n');
    const body = path.join(workspace, "wiki/pages/iiex/items/gear.md");
    await mkdir(path.dirname(body), { recursive: true });
    await writeFile(body, "The writer never noticed the family went hidden.\n");
    resetRenderCacheForTest();

    try {
      const { warnings } = await buildWorkspace(workspace);
      expect(warnings.some((warning) => warning.includes("items/gear"))).toBe(true);
    } finally {
      resetRenderCacheForTest();
    }
  });

  it("links a variant's lang name to the family page titled by all its names", async () => {
    const workspace = path.join(temp, "variant-link");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    const home = path.join(workspace, "wiki/pages/iiex/Home.md");
    await writeFile(home, `${await readFile(home, "utf8")}\n\nCast it with a [[Rod Pattern]].\n`);
    resetRenderCacheForTest();

    try {
      const { index, warnings } = await buildWorkspace(workspace);
      const pattern = index.pages.find((page) => page.slug === "items/pattern");
      expect(pattern?.title).toBe("Plate Pattern and Rod Pattern");
      const homePage = index.pages.find((page) => page.slug === "Home");
      expect(homePage?.html).toContain("/current/iiex/items/pattern/");
      expect(warnings.some((warning) => warning.includes('broken wiki link to "Rod Pattern"'))).toBe(false);
    } finally {
      resetRenderCacheForTest();
    }
  });
});
