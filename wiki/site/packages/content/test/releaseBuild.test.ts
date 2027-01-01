import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { existsSync } from "node:fs";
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
  former: Record<string, string>;
  preview: boolean;
  errors: string[];
  warnings: string[];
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
  await writeFile(path.join(wiki, "iiex/_redirects.md"), redirects);
  await mkdir(path.join(wiki, "iiex/blocks/engine"), { recursive: true });
  await writeFile(path.join(wiki, "iiex/blocks/engine/beam.md"), "The beam rocks.\n");
  await writeFile(path.join(wiki, "iiex/blocks/engine/typo.md"), "Notes for a block of no such name.\n");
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
    former: JSON.parse(await readFile(path.join(outDir, "current", "iiex", "former.json"), "utf8")) as Record<string, string>,
    preview: existsSync(path.join(outDir, "preview", "iiex", "index.json")),
    errors: result.errors,
    warnings: result.warnings
  };
}

let built: Built;

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-release-"));
  built = await buildReleased(
    "good",
    "---\nredirects:\n  design/oldpage: /current/iiex/items/gear/\nformer:\n  blocks/engine/beam: /current/iiex/items/gear/\n---\n"
  );
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

const slugs = (index: PageIndex): string[] => index.pages.map((page) => page.slug);

describe("a mod released in part", () => {
  // Fails if the release filter is dropped, or a side of the withheld part is built again.
  it("shows what is registered and builds no pages of what is withheld", () => {
    expect(built.errors).toEqual([]);
    expect(slugs(built.current)).toContain("items/gear");
    expect(slugs(built.current)).not.toContain("blocks/engine/beam");
    expect(built.preview).toBe(false);
  });

  // Fails if a split family is left whole or loses its page.
  it("gives a split family a page with its released variants alone", () => {
    const html = built.current.pages.find((page) => page.slug === "items/diagram")?.html ?? "";
    expect(html).toContain("Plate Diagram");
    expect(html).not.toContain("Rod Diagram");
  });

  // Fails if the text of a withheld block is named as matching nothing, or that of a misspelt one is not.
  it("names a body of no block or item, not that of a withheld one", () => {
    expect(built.warnings.filter((line) => line.startsWith("hand-written body matches no block or item"))).toEqual([
      expect.stringMatching(/engine\/typo\.md$/)
    ]);
  });

  // Fails if former.json is not written, leaves out the pages or the `former` map, or `former` is taken for `redirects`.
  it("answers at the former route for every page and every `former` entry", () => {
    expect(built.former["/preview/iiex/"]).toBe("/current/iiex/");
    expect(built.former["/preview/iiex/items/gear/"]).toBe("/current/iiex/items/gear/");
    expect(built.former["/preview/iiex/blocks/engine/beam/"]).toBe("/current/iiex/items/gear/");
    expect(built.current.redirects?.["blocks/engine/beam"]).toBeUndefined();
  });

  // Fails if a `redirects` entry is dropped from the key's own route or from the former one.
  it("answers for a gone page at both routes", () => {
    expect(built.current.redirects?.["design/oldpage"]).toBe("/current/iiex/items/gear/");
    expect(built.former["/preview/iiex/design/oldpage/"]).toBe("/current/iiex/items/gear/");
  });

  // Fails if a hand redirect to nowhere in either map, or from a page of the key in `redirects`, builds clean.
  it("fails the build on a hand redirect that leads nowhere or leaves a page", async () => {
    const bad = await buildReleased(
      "bad",
      "---\nredirects:\n  items/gear: /current/iiex/blocks/mill/handmill/\nformer:\n  gone: /current/iiex/blocks/none/\n---\n"
    );
    expect(bad.errors.filter((error) => error.includes("_redirects.md"))).toEqual([
      expect.stringContaining("items/gear is a page of the key"),
      expect.stringContaining("gone -> /current/iiex/blocks/none/ names no page")
    ]);
  });
});
