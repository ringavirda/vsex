import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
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

interface Built {
  current: PageIndex;
  later: PageIndex;
  errors: string[];
}

// The fixture mod with a current family (gear), a withheld one (beamengine) and two split ones:
// the diagram's rod and the hand mill's wooden variant, each under a name no current variant has.
async function buildReleased(name: string, redirects: string): Promise<Built> {
  const workspace = path.join(temp, name);
  await cp(fixtureWorkspace, workspace, { recursive: true });
  const wiki = path.join(workspace, "wiki/pages");
  await mkdir(path.join(wiki, "iiex/_generated"), { recursive: true });
  await writeFile(
    path.join(wiki, "iiex/_generated/releases.json"),
    JSON.stringify({ later: ["beamengine-*", "diagram-rod", "handmill-wood-*"] })
  );
  await mkdir(path.join(wiki, "iiex-later"), { recursive: true });
  await writeFile(path.join(wiki, "iiex-later/Home.md"), "# Coming next\n\nWhat the release leaves out.\n");
  await writeFile(path.join(wiki, "iiex-later/_redirects.md"), redirects);
  resetRenderCacheForTest();
  const outDir = path.join(temp, `out-${name}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${name}`),
    shapesCommand: stub
  });
  resetRenderCacheForTest();
  return {
    current: (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex,
    later: (await readBuilt(path.join(outDir, "preview", "iiex", "index.json"))) as PageIndex,
    errors: result.errors
  };
}

let built: Built;

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-release-"));
  built = await buildReleased(
    "good",
    "---\nredirects:\n  blocks/furnace/oldcore: /current/iiex/blocks/mill/handmill/\n---\n"
  );
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

const slugs = (index: PageIndex): string[] => index.pages.map((page) => page.slug);

describe("a mod released in part", () => {
  // Fails if the release filter is dropped: the current side would hold the withheld engine.
  it("shows the current side what is registered and the later side what is withheld", () => {
    expect(built.errors).toEqual([]);
    expect(slugs(built.current)).toContain("items/gear");
    expect(slugs(built.current)).not.toContain("blocks/engine/beam");
    expect(slugs(built.later)).toContain("blocks/engine/beam");
    expect(slugs(built.later)).not.toContain("items/gear");
  });

  // Fails if a split family is left whole on one side or leaves the other without its page.
  it("gives a split family a page on each side, with its own variants", () => {
    expect(slugs(built.current)).toContain("items/diagram");
    expect(slugs(built.later)).toContain("items/diagram");
    const html = (index: PageIndex): string => index.pages.find((page) => page.slug === "items/diagram")?.html ?? "";
    expect(html(built.current)).toContain("Plate Diagram");
    expect(html(built.current)).not.toContain("Rod Diagram");
    expect(html(built.later)).toContain("Rod Diagram");
    expect(html(built.later)).not.toContain("Plate Diagram");
  });

  // Fails if a redirect names no section (it would stay in the preview section), or the generated ones go missing.
  it("answers for the current side's pages from the later side with a whole route", () => {
    expect(built.later.redirects?.["items/gear"]).toBe("/current/iiex/items/gear/");
    expect(built.later.redirects?.["blocks/furnace/oldcore"]).toBe("/current/iiex/blocks/mill/handmill/");
    expect(built.later.redirects?.["items/diagram"]).toBeUndefined();
  });

  // Fails if a hand redirect to nowhere, or from a page of the later side, builds clean.
  it("fails the build on a hand redirect that leads nowhere or leaves a page", async () => {
    const bad = await buildReleased(
      "bad",
      "---\nredirects:\n  blocks/engine/beam: /current/iiex/blocks/mill/handmill/\n  gone: /current/iiex/blocks/none/\n---\n"
    );
    expect(bad.errors.filter((error) => error.includes("_redirects.md"))).toEqual([
      expect.stringContaining("blocks/engine/beam is a page of the key"),
      expect.stringContaining("gone -> /current/iiex/blocks/none/ names no page")
    ]);
  });
});
