import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { build, type SectionIndex } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";

let workspace: string;
let outDir: string;
let brandDir: string;

async function put(file: string, text: string): Promise<void> {
  const full = path.join(workspace, file);
  await mkdir(path.dirname(full), { recursive: true });
  await writeFile(full, text);
}

function mod(key: string, order: number, title: string, body: string): string {
  return `---\npublic: true\nplanned: ${key}\norder: ${order}\nsummary: "${title}: in one line."\n---\n\n# ${title}\n\n${body}\n`;
}

beforeEach(async () => {
  workspace = await mkdtemp(path.join(os.tmpdir(), "exwiki-planned-"));
  outDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-content-"));
  brandDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-brand-"));
  await put("wiki/pages/iiex/Home.md", "# Iron Industry\n\nIron.\n");
  await put("wiki/pages/iiex/Burden.md", "# Burden\n\n## The charge\n\nText.\n");
  await put("wiki/pages/iiex-later/Home.md", "# Iron Industry\n\nLater.\n");
  await put("wiki/pages/iiex-later/Coke.md", "# Coke oven\n\nText.\n");
  await put("wiki/pages/iiex-later/_redirects.md", "---\nredirects:\n  Old-cupola: /current/iiex/Burden/\n---\n");
  // `steam` sorts after `water` by file name and before it by order.
  await put(
    "wiki/pages/planned/water.md",
    mod("water", 20, "Water mechanics", "**Status** Planned. Nothing is built.\n\nWater is counted. More here.")
  );
  await put("wiki/pages/planned/zteam.md", mod("steam", 10, "Steam", "**Status** Planned."));
});

afterEach(async () => {
  for (const dir of [workspace, outDir, brandDir]) await rm(dir, { recursive: true, force: true });
});

async function run(): Promise<{ result: Awaited<ReturnType<typeof build>>; preview: SectionIndex; html: string }> {
  const result = await build({ workspace, outDir, brandDir });
  const preview = (await readBuilt(path.join(outDir, "preview", "section.json"))) as SectionIndex;
  return { result, preview, html: preview.pages.find((page) => page.slug === "planned/water")?.html ?? "" };
}

describe("planned mod pages", () => {
  it("builds each public page at planned/<key> in order, with its summary", async () => {
    await put("wiki/pages/planned/draft.md", "---\nplanned: draft\norder: 1\n---\n\n# Draft\n");
    const { result, preview } = await run();

    expect(result.errors).toEqual([]);
    expect(preview.pages.map((page) => [page.slug, page.title, page.kind, page.summary, page.source])).toEqual([
      ["planned/steam", "Steam", "planned", "Steam: in one line.", "wiki/pages/planned/zteam.md"],
      ["planned/water", "Water mechanics", "planned", "Water mechanics: in one line.", "wiki/pages/planned/water.md"]
    ]);
  });

  it("resolves links to another planned page and into the iiex wikis, following their redirects", async () => {
    await put(
      "wiki/pages/planned/water.md",
      mod(
        "water",
        20,
        "Water mechanics",
        "[steam](zteam.md) [charge](../iiex/Burden.md#the-charge) [home](../iiex/Home.md) " +
          "[coke](../iiex/Coke.md) [cupola](../iiex/Old-cupola.md)"
      )
    );
    const { result, html } = await run();

    expect(html).toContain('<a href="/preview/planned/steam/">steam</a>');
    expect(html).toContain('<a href="/current/iiex/Burden/#the-charge">charge</a>');
    expect(html).toContain('<a href="/current/iiex/">home</a>');
    expect(html).toContain('<a href="/preview/iiex/Coke/">coke</a>');
    expect(html).toContain('<a href="/current/iiex/Burden/">cupola</a>');
    expect(result.warnings.filter((warning) => warning.startsWith("broken wiki link"))).toEqual([]);
  });

  it("writes a link nothing answers as its text and warns of it", async () => {
    const urls = ["gone.md", "../iiex/Nope.md", "../iiex/Burden.md#nope", "../exlib/Home.md", "../iiex/Burden.py"];
    await put(
      "wiki/pages/planned/water.md",
      mod("water", 20, "Water mechanics", urls.map((url, at) => `[link${at}](${url})`).join(" "))
    );
    const { result, html } = await run();

    expect(html).toContain("link0 link1 link2 link3 link4");
    expect(result.warnings.filter((warning) => warning.startsWith("broken wiki link"))).toEqual(
      urls.map((url) => `broken wiki link to "${url}" in wiki/pages/planned/water.md`)
    );
  });

  it("holds a public page to the gate of the public pages", async () => {
    await put("wiki/pages/planned/water.md", mod("water", 20, "Water mechanics", "Ask the builder."));
    const { result } = await run();

    expect(result.errors).toEqual(["wiki/pages/planned/water.md:10: holds agent or builder"]);
  });

  it.each([
    ["planned: <key>", "---\npublic: true\norder: 30\n---\n# X\n", "a planned page needs planned: <key>"],
    ["a key of one path segment", "---\npublic: true\nplanned: a/b\norder: 30\n---\n# X\n", "a planned page needs planned: <key>"],
    ["an order", "---\npublic: true\nplanned: x\n---\n# X\n", "a planned page needs a whole-number order"],
    ["a summary", "---\npublic: true\nplanned: x\norder: 30\nsummary: ' '\n---\n# X\n", "a planned page needs a summary"],
    ["a title", "---\npublic: true\nplanned: x\norder: 30\nsummary: X.\n---\ntext\n", 'a planned page opens with its "# Title"'],
    ["a key of its own", mod("water", 30, "X", "text"), "planned: water is taken by another page"],
    ["frontmatter that parses", "---\n: [\n---\n# X\n", "malformed frontmatter"]
  ])("refuses a page without %s", async (_, text, message) => {
    await put("wiki/pages/planned/x.md", text);
    const { result, preview } = await run();

    expect(result.errors).toHaveLength(1);
    expect(result.errors[0]).toContain(message);
    expect(result.errors[0]).toContain("wiki/pages/planned/x.md");
    expect(preview.pages.map((page) => page.slug)).toEqual(["planned/steam", "planned/water"]);
  });

  // Fails if a current page's broken link only warns, or a preview page's or an old mod's fails the build.
  it("fails the build on a current page's broken link only", async () => {
    await put("wiki/pages/iiex/Burden.md", "# Burden\n\n## The charge\n\nSee [[Nowhere]].\n");
    await put("wiki/pages/iiex-later/Coke.md", "# Coke oven\n\nSee [[Elsewhere]].\n");
    await put("legacy/wiki/smex/Home.md", "# Steelmaking\n\nSee [gone](Gone).\n");
    await put("legacy/wiki/smex/Old.md", "# Old\n\nSee [gone](Gone).\n");
    const result = await build({ workspace, outDir, brandDir });
    const broken = (lines: string[]): string[] => lines.filter((line) => line.startsWith("broken wiki link")).sort();

    expect(broken(result.errors)).toEqual(['broken wiki link to "Nowhere" in current/iiex (on "Burden")']);
    expect(broken(result.warnings)).toEqual([
      'broken wiki link to "Elsewhere" in preview/iiex (on "Coke oven")',
      'broken wiki link to "Gone" in current/smex (on "Old")',
      'broken wiki link to "Gone" in current/smex (on "Steelmaking")'
    ]);
  });
});
