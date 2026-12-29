import { afterAll, beforeAll, describe, expect, it } from "vitest";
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
let index: PageIndex;
let warnings: string[];

const CORES = ["alpha", "beta", "gamma", "delta", "epsilon", "zeta"];
const CORE_SLUG = "blocks/furnace/cores";

function titleOf(core: string): string {
  return `${core.charAt(0).toUpperCase()}${core.slice(1)} Core`;
}

async function addCores(workspace: string): Promise<void> {
  const mod = path.join(workspace, "mods/iiex");
  const lang = path.join(mod, "assets/iiex/lang/en.json");
  const names = JSON.parse(await readFile(lang, "utf8")) as Record<string, string>;
  for (const core of CORES) {
    names[`block-${core}core-*`] = titleOf(core);
    await writeFile(
      path.join(mod, `assets/iiex/blocktypes/furnace/${core}core.json`),
      JSON.stringify({
        code: `${core}core`,
        variantgroups: [{ code: "tier", states: ["tier1", "tier2"] }],
        attributes: {
          multiblockStructure: {
            blockNumbers: { [`iiex:${core}core-*`]: 1 },
            offsets: [{ x: 0, y: 0, z: 0, w: 1 }]
          }
        }
      })
    );
    await writeFile(
      path.join(mod, `assets/iiex/recipes/grid/${core}core.json`),
      JSON.stringify([
        {
          name: titleOf(core),
          ingredientPattern: "G",
          ingredients: { G: { type: "item", code: "iiex:gear-iron", quantity: 1 } },
          width: 1,
          height: 1,
          output: { type: "block", code: `iiex:${core}core-tier1`, quantity: 1 }
        }
      ])
    );
  }
  await writeFile(lang, JSON.stringify(names));
}

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-merged-"));
  const workspace = path.join(temp, "workspace");
  await cp(fixtureWorkspace, workspace, { recursive: true });
  await addCores(workspace);
  const wiki = path.join(workspace, "wiki/pages/iiex");
  const members = CORES.map((core) => `"iiex:${core}core-*"`).join(", ");
  await writeFile(
    path.join(wiki, "_groups.md"),
    `---\nmerge:\n  ${CORE_SLUG}:\n    title: Furnace Cores\n    families: [${members}]\n---\n`
  );
  await mkdir(path.join(wiki, "blocks/furnace"), { recursive: true });
  await writeFile(path.join(wiki, `${CORE_SLUG}.md`), "Every core is placed first.\n");
  await writeFile(
    path.join(wiki, "Home.md"),
    "# Home\n\nStart from the [[Alpha Core]], then the [[Zeta Core]].\n"
  );
  await writeFile(
    path.join(wiki, "mechanics/cores.md"),
    `---\ntitle: Core lore\ncovers: ["iiex:alphacore-*", "iiex:betacore-*"]\norder: 2\n---\n\nCores.\n`
  );
  resetRenderCacheForTest();
  const outDir = path.join(temp, "out");
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, "renders"),
    shapesCommand: stub
  });
  warnings = result.warnings;
  index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  resetRenderCacheForTest();
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

function pageOf(slug: string) {
  return index.pages.find((page) => page.slug === slug);
}

describe("merged pages", () => {
  // Fails if a merged family keeps a page of its own, or the merged page is not written.
  it("makes six families one page and gives none of them its own", () => {
    const page = pageOf(CORE_SLUG);
    expect(page?.title).toBe("Furnace Cores");
    expect(page?.html).toContain("Every core is placed first.");
    for (const core of CORES) expect(pageOf(`blocks/furnace/${core}core`)).toBeUndefined();
    expect(index.pages.filter((candidate) => candidate.kind === "block").map((candidate) => candidate.slug)).toContain(
      CORE_SLUG
    );
  });

  // Fails if the table drops a core, or a core's recipe, structure link or states.
  it("has a row per core with the structure it starts, its tiers and its recipe", () => {
    const html = pageOf(CORE_SLUG)?.html ?? "";
    const body = html.slice(html.indexOf("<tbody>"));
    expect(body.match(/<tr><td>\w+ Core<\/td>/g)).toHaveLength(6);
    for (const core of CORES) {
      const row = body.split(/(?=<tr><td>\w+ Core<\/td>)/).find((cell) => cell.startsWith(`<tr><td>${titleOf(core)}</td>`)) ?? "";
      expect(row, core).toContain("/current/iiex/structures/");
      expect(row, core).toContain("tier1 or tier2");
      expect(row, core).toContain("Gear");
      expect(row, core).toContain("recipe-total");
    }
  });

  // Fails if a name, a card entry or a covers match of a merged family does not reach the merged page.
  it("resolves every link to a merged family to the merged page", () => {
    const home = pageOf("Home")?.html ?? "";
    expect(home).toContain('href="/current/iiex/blocks/furnace/cores/"');
    expect(home.match(/blocks\/furnace\/cores\//g)).toHaveLength(2);
    expect(warnings.filter((warning) => warning.includes("broken wiki link") && warning.includes("Core"))).toEqual([]);

    const lore = pageOf("mechanics/cores")?.card?.groups.flatMap((group) => group.links) ?? [];
    expect(lore.filter((link) => link.slug === CORE_SLUG)).toHaveLength(1);

    const structure = index.pages.find((page) => page.kind === "structure" && page.title.startsWith("Alpha"));
    const starter = structure?.card?.groups.find((group) => group.title === "Starter block");
    expect(starter?.links).toEqual([{ slug: CORE_SLUG, title: "Alpha Core" }]);
  });

  // Fails if the index drops an old route, or sends one to anything but the merged page.
  it("records the old route of each family in the index", () => {
    expect(index.redirects).toEqual(Object.fromEntries(CORES.map((core) => [`blocks/furnace/${core}core`, CORE_SLUG])));
    expect(index.pages.some((page) => page.slug in (index.redirects ?? {}))).toBe(false);
  });
});
