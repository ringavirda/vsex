import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import sharp from "sharp";
import { build } from "../src/build.js";
import { takeWrongBlocks } from "../src/generate.js";
import { foldedList, missingUses, takesList, useItem, usesOf, type Use } from "../src/kinds/routeText.js";
import { usedByStation } from "../src/kinds/material.js";
import { madeFrom, tackleTable } from "../src/kinds/tackle.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import type { PageIndex } from "../src/pages.js";
import { partBody } from "../src/kinds/part.js";
import { parseRoutes } from "../src/routes.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

const savedInstall = process.env["VINTAGE_STORY"];
let temp: string;

const TABLE = `---
kinds:
  machines:
    - group: Furnaces
      pages:
        - slug: furnace
          blocks: ["iiex:furnacecore-*"]
    - group: Power
      pages:
        - slug: engines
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
          tackle: true
          blocks: ["iiex:pattern-*", "iiex:diagram-*"]
---
`;

const step = (id: string, makes: string, count: number, takes: object[], extra: object = {}): object => ({
  id,
  makes: { code: makes, count },
  takes,
  mode: "hand",
  ...extra
});

const ROUTES = JSON.stringify({
  steps: [
    step("gear-from-bar", "iiex:gear-iron", 1, [{ code: "game:ingot-iron", count: 2 }]),
    step("rivet-from-gear", "iiex:rivet-iron-round", 4, [{ code: "iiex:gear-iron", count: 1 }], {
      mode: "machine",
      station: "iiex:handmill-stone",
      work: [{ seconds: 6 }],
      heat: 900
    }),
    step("fastener-from-rivet", "iiex:fastener-bolt-iron", 1, [
      { code: "iiex:rivet-iron-round", count: 2 },
      { code: "iiex:pattern-plate", count: 1, kept: true }
    ]),
    step("pattern-plate", "iiex:pattern-plate", 1, [{ code: "iiex:diagram-plate", count: 1, kept: true }]),
    step("rivet-by-hand", "iiex:rivet-iron-round", 1, [{ code: "game:ingot-iron", count: 1 }])
  ],
  names: { "iiex:rivet-iron-round": "Round rivet (map)", "game:ingot-iron": "Iron bar (map)" }
});

const HAND = `Rivets join plates.

:::wrong{state=rivet}
**Sheared** the rivet gave way under load.
:::

## Notes

Hand notes after the panels.
`;

interface Built {
  pages: Map<string, string>;
  errors: string[];
  warnings: string[];
}

async function buildWith(name: string, extra: (docs: string) => Promise<void>, pictures = false): Promise<Built> {
  const workspace = path.join(temp, name);
  await cp(fixtureWorkspace, workspace, { recursive: true });
  const docs = path.join(workspace, "wiki/pages");
  await mkdir(path.join(docs, "iiex/_generated"), { recursive: true });
  await mkdir(path.join(docs, "iiex/parts"), { recursive: true });
  await writeFile(path.join(docs, "iiex/_pages.md"), TABLE);
  await mkdir(path.join(docs, "iiex/images"), { recursive: true });
  for (const slug of ["furnace", "engines", "mill"]) {
    await sharp({ create: { width: 8, height: 8, channels: 3, background: "#888" } }).webp().toFile(path.join(docs, "iiex/images", `${slug}.webp`));
  }
  await writeFile(path.join(docs, "iiex/_generated/releases.json"), JSON.stringify({ later: [] }));
  await extra(path.join(docs, "iiex"));
  resetRenderCacheForTest();
  const outDir = path.join(temp, `out-${name}`);
  const result = await build({
    workspace,
    outDir,
    brandDir: path.join(temp, "brand"),
    schematicsDir: path.join(temp, "schematics"),
    rendersDir: path.join(temp, `renders-${name}`),
    imagesDir: path.join(temp, `images-${name}`),
    shapesCommand: stub,
    pictures
  });
  resetRenderCacheForTest();
  const index = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
  return {
    pages: new Map(index.pages.map((page) => [page.slug, page.html ?? ""])),
    errors: result.errors,
    warnings: result.warnings
  };
}

let withRoutes: Built;
let without: Built;

beforeAll(async () => {
  process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.22");
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-parts-"));
  withRoutes = await buildWith("routes", async (wiki) => {
    await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES);
    await writeFile(path.join(wiki, "parts/fastening.md"), HAND);
  });
  without = await buildWith("none", async () => {});
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

const page = (built: Built, slug: string): string => built.pages.get(slug) ?? "";

describe("a part page", () => {
  it("builds clean", () => {
    expect(withRoutes.errors).toEqual([]);
  });

  // Fails if a state's panel or its anchor is left out of the HTML.
  it("holds a panel with an anchor for every state", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).toMatch(/<h2 id="rivet">/);
    expect(html).toMatch(/<h2 id="fastener">/);
    expect(html.match(/id="rivet"/g)).toHaveLength(1);
    expect(html).toContain('data-state="rivet"');
    expect(html).toContain('data-state="fastener"');
  });

  // Fails if a link to a state, on its own page or another, names an id the target page does not hold.
  it("opens every state anchor a page links to", () => {
    const ids = new Map<string, Set<string>>();
    for (const [slug, html] of withRoutes.pages)
      ids.set(slug, new Set([...html.matchAll(/\bid="([^"]+)"/g)].map((m) => m[1]!)));
    let links = 0;
    for (const [slug, html] of withRoutes.pages)
      for (const m of html.matchAll(/href="(?:\/current\/iiex\/([^"#]*?)\/?)?#([^"]+)"/g)) {
        links++;
        const target = m[1] === undefined ? slug : m[1];
        expect(ids.get(target)?.has(m[2]!), `${slug} -> ${target}#${m[2]}`).toBe(true);
      }
    expect(links).toBeGreaterThan(0);
  });

  // Fails if a graph node of a state of this page leads off the page, or loses its state's id.
  it("links the graph's state nodes to the panels", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).toMatch(/data-code="iiex:rivet-iron-round"[^>]*href="#rivet"/);
    expect(html).toMatch(/data-code="iiex:fastener-bolt-iron"[^>]*href="#fastener"/);
  });

  // Fails if the whole route is not written beside the part's own steps, or the button is missing.
  it("writes the own graph, the whole route and the button", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).toContain('data-graph="own"');
    expect(html).toContain('data-graph="whole"');
    expect(html).toContain("data-whole");
    expect(html).toMatch(/data-code="game:ingot-iron"/);
  });

  // Fails if a way to make a state that the routes know is left out of the graph, or the build does not say so.
  it("shows every way to make a state", () => {
    const html = page(withRoutes, "parts/fastening");
    const own = html.slice(html.indexOf('data-graph="own"'), html.indexOf('data-graph="whole"'));
    expect(own).toContain('data-step="rivet-from-gear"');
    expect(own).toContain('data-step="rivet-by-hand"');
    expect(withRoutes.errors.filter((e) => e.includes("does not show"))).toEqual([]);
  });

  // Fails if a name comes from the code or the family and not from the export's names.
  it("names codes by the export's names", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).toContain("Round rivet (map)");
    expect(html).toContain("Iron bar (map)");
  });

  // Fails if a graph node of a vanilla code shows no picture of it.
  it("draws the game's picture on a vanilla node", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).toMatch(/data-code="game:ingot-iron"[^]*?<img class="gpic" src="\/renders\/[0-9a-f]+\/ingot-icon\.[0-9a-f]+\.png"/);
  });

  // Fails if a wildcard or an alternation of vanilla codes is left without the picture of its first variant.
  it("draws a wildcard and an alternation as their first variant", async () => {
    const built = await buildWith("wildvanilla", async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES.replaceAll("game:ingot-iron", "game:ingot-*"));
    }, true);
    expect(built.errors.filter((line) => line.endsWith("with no picture"))).toEqual([]);
    expect(page(built, "parts/fastening")).toMatch(/data-code="game:ingot-\*"[^]*?<img class="gpic" src="\/renders\/[0-9a-f]+\/ingot-icon\.[0-9a-f]+\.png"/);
    const alt = await buildWith("altvanilla", async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES.replaceAll("game:ingot-iron", "@(game:ingot-iron|game:ingot-copper)"));
    }, true);
    expect(alt.errors.filter((line) => line.endsWith("with no picture"))).toEqual([]);
    expect(page(alt, "parts/fastening")).toMatch(/data-code="@\(game:ingot-iron\|game:ingot-copper\)"[^]*?<img class="gpic"/);
  });

  // Fails if a vanilla code ending in a turn word is asked for without it, so the block is found by no code.
  it("draws a vanilla code that ends in a turn word", async () => {
    const built = await buildWith("turnvanilla", async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES.replaceAll("game:ingot-iron", "game:woodenaxle-ud"));
    }, true);
    expect(built.errors.filter((line) => line.endsWith("with no picture"))).toEqual([]);
  });

  // Fails if a vanilla code shown with no picture builds clean, or its message names no page.
  it("fails on a vanilla code shown with no picture", async () => {
    const built = await buildWith("novanilla", async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES.replace("game:ingot-iron", "game:unobtainium"));
    }, true);
    expect(built.errors.filter((line) => line.endsWith("with no picture"))).toEqual([
      expect.stringMatching(/^vanilla code game:unobtainium is shown on .*parts\/fastening.* with no picture$/)
    ]);
  });

  // Fails if a step the state's graph draws is listed again under "What it takes".
  it("writes no list of what the graph draws", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).toContain('class="graphbox"');
    expect(html).not.toContain('class="coltitle">What it takes<');
  });

  // Fails if a step the graph leaves out, one that takes a made thing apart, is not listed, or its kept input unmarked.
  it("lists under What it takes a step the graph leaves out", async () => {
    // Taking a fastener apart is no way to make a rivet: the fastener takes a gear besides.
    const apart = ROUTES.replace('{"code":"iiex:rivet-iron-round","count":2},', '{"code":"iiex:rivet-iron-round","count":2},{"code":"iiex:gear-iron","count":1},').replace(
      '"steps":[',
      `"steps":[${JSON.stringify(
        step("rivet-from-fastener", "iiex:rivet-iron-round", 1, [
          { code: "iiex:fastener-bolt-iron", count: 1 },
          { code: "iiex:pattern-plate", count: 1, kept: true }
        ], { heat: 900 })
      )},`
    );
    const built = await buildWith("apart", async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), apart);
    });
    const html = page(built, "parts/fastening");
    expect(html).toContain('class="coltitle">What it takes<');
    expect(html).toContain("Plate Pattern</a> (kept)");
    expect(html).toContain("at 900 C or hotter");
    expect(html.match(/<li>By hand/g)).toHaveLength(1);
  });

  // Fails if "Where it is used" links to a code of another page without that page's address and state.
  it("links where a part is used to the page and state that makes it", () => {
    const html = page(withRoutes, "parts/gear");
    expect(html).toContain('class="coltitle">Where it is used<');
    expect(html).toContain('href="/current/iiex/parts/fastening/#rivet"');
  });

  // Fails if the state of its own page a thing goes into is left out of its uses, or is linked anywhere but to its panel.
  it("lists a use inside the page with a link to its panel", () => {
    const html = page(withRoutes, "parts/fastening");
    const rivet = html.slice(html.indexOf('data-state="rivet"'), html.indexOf('data-state="fastener"'));
    expect(rivet.split('class="coltitle">Where it is used<')[1]!.split("</ul>")[0]).toContain('href="#fastener"');
  });

  // Fails if the hand text's wrong block lands in another state's panel or is printed in place.
  it("puts a hand-written wrong block into its own state's panel only", () => {
    const html = page(withRoutes, "parts/fastening");
    const rivet = html.slice(html.indexOf('data-state="rivet"'), html.indexOf('data-state="fastener"'));
    const fastener = html.slice(html.indexOf('data-state="fastener"'));
    expect(rivet).toContain('class="coltitle">What goes wrong<');
    expect(rivet).toContain("<strong>Sheared</strong>");
    expect(fastener).not.toContain("Sheared");
    expect(html).not.toContain(":::");
    expect(html.indexOf("Rivets join plates.")).toBeLessThan(html.indexOf('class="graphbox"'));
    expect(html.indexOf("Hand notes after the panels.")).toBeGreaterThan(html.indexOf('data-state="fastener"'));
  });

  // Fails if a panel or a graph is hidden in the page itself, which leaves a page without a script short of text.
  it("hides nothing but the button until a script runs", () => {
    const html = page(withRoutes, "parts/fastening");
    expect(html).not.toMatch(/<section class="state"[^>]*hidden/);
    expect(html).not.toMatch(/<div class="graphview"[^>]*hidden/);
    expect(html.replace(/<button[^>]* hidden/g, "<button").replace(/<p class="graphhint" hidden>/g, "<p>")).not.toMatch(/ hidden/);
    expect(html).toContain('class="graphhint" hidden');
  });

  // Fails if a tackle flag that is no boolean builds clean.
  it("fails on a tackle flag that is not true or false", async () => {
    const built = await buildWith("badtackle", async (wiki) => {
      await writeFile(path.join(wiki, "_pages.md"), TABLE.replace("tackle: true", 'tackle: "yes"'));
    });
    expect(built.errors).toEqual([expect.stringContaining("materials/tackle: tackle is not true or false")]);
  });

  // Fails if a static ::shape on a part page builds clean, or one with `anim=` is refused.
  it("fails a static shape on a part page and keeps an animated one", async () => {
    const built = await buildWith("staticshape", async (wiki) => {
      await writeFile(
        path.join(wiki, "parts/fastening.md"),
        'Rivets.\n\n::shape{file="a/rivet.json" views="iso" title="The rivet"}\n\n::shape{file="a/die.json" views="iso" anim="open" title="The die"}\n'
      );
    });
    const lines = built.errors.filter((line) => line.includes("a static ::shape"));
    expect(lines).toEqual([expect.stringContaining("parts/fastening: a static ::shape draws the page's own thing: a/rivet.json")]);
  });

  // Fails if a wrong block that names no state of the page builds clean.
  it("fails on a wrong block for a state the page has not", async () => {
    const built = await buildWith("badwrong", async (wiki) => {
      await writeFile(path.join(wiki, "_generated/routes.json"), ROUTES);
      await writeFile(path.join(wiki, "parts/fastening.md"), ":::wrong{state=nothing}\nx\n:::\n");
    });
    expect(built.errors).toEqual([expect.stringContaining("parts/fastening: :::wrong names state nothing")]);
  });

  // Fails if a missing route export leaves a graph, an empty panel or no warning.
  it("shows panels with the recipes and no graph without the route export", () => {
    const html = page(without, "parts/fastening");
    expect(html).not.toContain('class="graphbox"');
    expect(html).toContain('data-state="rivet"');
    expect(without.warnings.filter((w) => w.includes("has no routes.json"))).toHaveLength(1);
  });

  // Fails if a page whose codes no step knows gets a graph box.
  it("gives a page no step knows no graph", () => {
    expect(page(withRoutes, "parts/canal")).not.toContain('class="graphbox"');
    expect(page(withRoutes, "parts/canal")).toContain('data-state="canal"');
  });
});

describe("the items' own texts on a joined page", () => {
  const put = async (wiki: string, file: string, text: string): Promise<void> => {
    await mkdir(path.dirname(path.join(wiki, file)), { recursive: true });
    await writeFile(path.join(wiki, file), text);
  };
  const plain = (html: string): string => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
  const opening = (html: string): string => plain(html.slice(0, html.indexOf('<div class="states"')));
  const panelText = (html: string, id: string): string => {
    const from = html.indexOf(`<section class="state" data-state="${id}"`);
    const next = html.indexOf('<section class="state"', from + 1);
    return html.slice(from, next === -1 ? undefined : next);
  };
  const count = (html: string, text: string): number => plain(html).split(text).length - 1;

  // Fails if a panel leaves its item's text out, or a page's own file no longer opens it.
  it("opens with the page's own file and shows each item's text in its panel", async () => {
    const built = await buildWith("owntext", async (wiki) => {
      await put(wiki, "_generated/routes.json", ROUTES);
      await put(wiki, "parts/fastening.md", "Both of these hold plates.\n");
      await put(wiki, "items/rivet.md", "---\ntitle: Rivet\n---\n\nA rivet is hammered over.\n");
      await put(wiki, "items/fastener.md", "A bolt is screwed in.\n");
    });
    expect(built.errors).toEqual([]);
    const html = page(built, "parts/fastening");
    expect(opening(html)).toContain("Both of these hold plates.");
    expect(opening(html)).not.toContain("hammered over");
    const rivet = panelText(html, "rivet");
    expect(rivet).toContain("A rivet is hammered over.");
    expect(rivet.indexOf("hammered over")).toBeGreaterThan(rivet.indexOf('<h2 id="rivet">'));
    expect(rivet.indexOf("hammered over")).toBeLessThan(rivet.indexOf('class="graphbox"'));
    expect(panelText(html, "fastener")).toContain("A bolt is screwed in.");
    expect(built.warnings.filter((line) => line.includes("/items/") && line.includes("no page shows"))).toEqual([]);
  });

  // Fails if a panel repeats a paragraph of the opening, if a line break in it hides that it is the same, if a heading stays
  // over nothing, or if a panel lacks a paragraph because an earlier panel has it.
  it("leaves out of a panel what the opening says, and only that", async () => {
    const built = await buildWith("oncetext", async (wiki) => {
      await writeFile(
        path.join(wiki, "_pages.md"),
        TABLE.replace('blocks: ["iiex:canalbend*"]', 'blocks: ["iiex:canalbend*", "iiex:fluidpump-*"]').replace(
          'blocks: ["iiex:beamengine-*", "iiex:fluidpump-*"]',
          'blocks: ["iiex:beamengine-*"]'
        )
      );
      await put(wiki, "parts/canal.md", "Metal runs in it.\n\nKeep it dry.\n");
      await put(wiki, "blocks/canal/brick/bend.md", "Metal  runs\nin it.\n\nLay it with a trowel.\n\n## Care\n\nKeep it dry.\n");
      await put(wiki, "blocks/engine/pump.md", "Lay it with\na trowel.\n\n## Care\n\nKeep it dry.\n\n## Use\n\nIt lifts water.\n");
    });
    expect(built.errors).toEqual([]);
    const html = page(built, "parts/canal");
    for (const text of ["Metal runs in it.", "Keep it dry."]) expect(count(html, text), text).toBe(1);
    const pump = panelText(html, "canal-fluidpump");
    expect(pump).toContain("It lifts water.");
    expect(html).not.toContain(">Care<");
    expect(plain(panelText(html, "canal"))).toContain("Lay it with a trowel.");
    expect(plain(pump)).toContain("Lay it with a trowel.");
  });

  // Fails if the opening is the text of whichever item has one, or the headed parts of the leading item leave its panel.
  it("opens with the leading item's text when the page has no file", async () => {
    const both = await buildWith("leadtext", async (wiki) => {
      await put(wiki, "items/rivet.md", "A rivet is hammered over.\n\n## Heating it\n\nWarm it first.\n");
      await put(wiki, "items/fastener.md", "A bolt is screwed in.\n");
    });
    const html = page(both, "parts/fastening");
    expect(opening(html)).toContain("A rivet is hammered over.");
    expect(count(html, "A rivet is hammered over.")).toBe(1);
    expect(panelText(html, "rivet")).toContain("Warm it first.");
    expect(count(html, "Warm it first.")).toBe(1);
    expect(panelText(html, "fastener")).toContain("A bolt is screwed in.");
    const second = page(
      await buildWith("nolead-text", async (wiki) => put(wiki, "items/fastener.md", "A bolt is screwed in.\n")),
      "parts/fastening"
    );
    expect(opening(second).trim()).toBe("");
    expect(panelText(second, "fastener")).toContain("A bolt is screwed in.");
  });

  // Fails if the headed parts of the only item of a page go into its panel.
  it("keeps the headed parts after the panel on a page of one item", async () => {
    const built = await buildWith("onetext", async (wiki) => put(wiki, "items/gear.md", "A gear turns.\n\n## Mesh\n\nTeeth must meet.\n"));
    const html = page(built, "parts/gear");
    expect(opening(html)).toContain("A gear turns.");
    expect(html).toMatch(/<h2 id="mesh">/);
    expect(count(html, "Teeth must meet.")).toBe(1);
  });

  // Fails if a heading of an item's text stands level with the panel's name, or the steps between headings are lost.
  it("sets an item's headings below the panel's", async () => {
    const built = await buildWith("headtext", async (wiki) => {
      await put(wiki, "parts/fastening.md", "Both hold plates.\n");
      await put(wiki, "items/rivet.md", "Text.\n\n## Heating\n\nWarm.\n\n### Fuel\n\nCoal.\n\n```\n## not a heading\n```\n");
    });
    const rivet = panelText(page(built, "parts/fastening"), "rivet");
    expect(rivet).toMatch(/<h3 id="heating">/);
    expect(rivet).toMatch(/<h4 id="fuel">/);
    expect(rivet).toContain("## not a heading");
    expect(rivet).not.toContain("### not a heading");
  });

  // Fails if an item's fault stays in its text, goes to another panel, or a fault of a state that is not the item's builds clean.
  it("puts an item's faults where its panel shows them", async () => {
    const built = await buildWith("wrongtext", async (wiki) => {
      await put(wiki, "parts/fastening.md", "Both hold plates.\n\n:::wrong{state=rivet}\nFrom the page.\n:::\n");
      await put(wiki, "items/rivet.md", "Text.\n\n:::wrong\nIt sheared.\n:::\n");
      await put(wiki, "items/fastener.md", "Other.\n\n:::wrong{state=fastener}\nIt stripped.\n:::\n\n:::wrong{state=rivet}\nNot mine.\n:::\n");
    });
    const html = page(built, "parts/fastening");
    const rivet = panelText(html, "rivet");
    expect(rivet).toMatch(/What goes wrong<\/p>[^]*From the page\.[^]*It sheared\./);
    expect(panelText(html, "fastener")).toMatch(/What goes wrong<\/p>[^]*It stripped\./);
    expect(html).not.toContain(":::");
    expect(built.errors).toEqual([expect.stringContaining("items/fastener.md: :::wrong names state rivet, which is not its panel on parts/fastening")]);
  });

  // Fails if a static ::shape in an item's text builds clean.
  it("fails a static shape in an item's text", async () => {
    const built = await buildWith("shapetext", async (wiki) => {
      await put(wiki, "parts/fastening.md", "Both hold plates.\n");
      await put(wiki, "items/fastener.md", 'Bolt.\n\n::shape{file="a/bolt.json" views="iso" title="The bolt"}\n');
    });
    expect(built.errors.filter((line) => line.includes("a static ::shape"))).toEqual([expect.stringContaining("items/fastener.md: a static ::shape")]);
  });

  // Fails if a text on a machine, station or tackle page is left out in silence, or one the page shows is named.
  it("names a text that no page shows, with its page", async () => {
    const built = await buildWith("losttext", async (wiki) => {
      await put(wiki, "blocks/engine/beam.md", "The beam rocks.\n");
      await put(wiki, "blocks/engine/pump.md", "---\ntitle: Pump\n---\n");
      await put(wiki, "items/pattern.md", "A pattern is pressed in sand.\n");
      await put(wiki, "items/diagram.md", "A diagram is read.\n");
      await put(wiki, "items/gear.md", "A gear turns.\n");
      await put(wiki, "items/rivet.md", "A rivet is hammered over.\n");
      await put(wiki, "items/fastener.md", "A bolt is screwed in.\n");
    });
    expect(plain(page(built, "materials/tackle"))).toContain("A pattern is pressed in sand.");
    expect(page(built, "materials/tackle")).not.toContain("A diagram is read.");
    expect(built.warnings.filter((line) => line.includes("no page shows")).sort()).toEqual([
      expect.stringMatching(/iiex\/blocks\/engine\/beam\.md: no page shows this text, the item is on .*iiex\/machines\/engines$/),
      expect.stringContaining("iiex/blocks/furnace/core.md: no page shows this text"),
      expect.stringMatching(/iiex\/items\/diagram\.md: no page shows this text, the item is on .*iiex\/materials\/tackle$/)
    ]);
  });
});

describe("a part page of several families", () => {
  const sections = (html: string): string[] => [...html.matchAll(/<section class="state" data-state="([^"]+)"/g)].map((m) => m[1]!);

  // Fails if a family that is on a page without a state of its own is left out, or the last one wins the panel.
  it("holds a panel for every block of a page with no states, in the table's order", async () => {
    const built = await buildWith("blocks", async (wiki) => {
      await writeFile(
        path.join(wiki, "_pages.md"),
        TABLE.replace('blocks: ["iiex:canalbend*"]', 'blocks: ["iiex:canalbend*", "iiex:fluidpump-*"]').replace(
          'blocks: ["iiex:beamengine-*", "iiex:fluidpump-*"]',
          'blocks: ["iiex:beamengine-*"]'
        )
      );
    });
    expect(built.errors).toEqual([]);
    const html = page(built, "parts/canal");
    expect(sections(html)).toEqual(["canal", "canal-canalbend", "canal-fluidpump"]);
    expect(html.indexOf('id="canal-canalbend"')).toBeLessThan(html.indexOf('id="canal-fluidpump"'));
  });

  // Fails if the families of one state, or the blocks beside the states, show fewer panels than the page has families.
  it("holds a panel for each family of a state and for the blocks beside the states", async () => {
    const built = await buildWith("states", async (wiki) => {
      await writeFile(
        path.join(wiki, "_pages.md"),
        TABLE.replace(
          'blocks: ["iiex:canalbend*"]',
          'blocks: ["iiex:fluidpump-*"]\n          states:\n            bend: ["iiex:canalbend*"]'
        ).replace('blocks: ["iiex:beamengine-*", "iiex:fluidpump-*"]', 'blocks: ["iiex:beamengine-*"]')
      );
    });
    expect(built.errors).toEqual([]);
    expect(sections(page(built, "parts/canal"))).toEqual(["bend", "bend-canalbend", "bend-fluidpump"]);
  });

  // Fails if a page whose first panel is a block no player holds builds clean.
  it("fails a page that leads with a family that is no item", async () => {
    const built = await buildWith("nolead", async (wiki) => {
      await writeFile(
        path.join(wiki, "_pages.md"),
        TABLE.replace('blocks: ["iiex:canalbend*"]', 'blocks: ["iiex:fluidpump-*", "iiex:canalbend*"]').replace(
          'blocks: ["iiex:beamengine-*", "iiex:fluidpump-*"]',
          'blocks: ["iiex:beamengine-*"]'
        )
      );
    });
    expect(built.errors).toEqual(["parts/canal: leads with iiex:fluidpump-*, which is no item"]);
  });
});

describe("the state a part page opens on", () => {
  const routes = parseRoutes(
    JSON.stringify({
      steps: [
        step("bloom-from-pig", "iiex:bloom", 1, [{ code: "iiex:pig", count: 2 }]),
        step("chunk-from-bloom", "iiex:chunk", 3, [{ code: "iiex:bloom", count: 1 }])
      ]
    })
  );
  const state = (id: string) => ({ id, name: id, figure: "", facts: [], description: "", text: "", wrong: "", recipes: "" });
  const context = { name: (code: string) => code, href: () => undefined, pic: () => undefined };
  const body = (order: string[]): string =>
    partBody({
      kind: "part",
      states: order.map((id) => state(id)),
      routes,
      stateOf: (code) => (["bloom", "chunk"].includes(code.split(":")[1]!) ? code.split(":")[1] : undefined),
      context
    }).markdown;

  // Fails if the last listed state opens although the thing the graph ends in is another.
  it("is the finished state of the graph, not the last listed", () => {
    expect(body(["chunk", "bloom"])).toContain('<div class="states" data-open="chunk">');
    expect(body(["bloom", "chunk"])).toContain('<div class="states" data-open="chunk">');
  });

  // Fails if the steps the page draws and lists are not reported, so the build could not tell which ways are shown.
  it("reports the steps it shows", () => {
    const built = partBody({
      kind: "part",
      states: [state("bloom"), state("chunk")],
      routes,
      stateOf: (code) => (["bloom", "chunk"].includes(code.split(":")[1]!) ? code.split(":")[1] : undefined),
      context
    });
    expect([...new Set(built.shown)].sort()).toEqual(["bloom-from-pig", "chunk-from-bloom"]);
  });

  const panels = (html: string): Map<string, string> =>
    new Map([...html.split('<section class="state" data-state="').slice(1)].map((part) => [part.slice(0, part.indexOf('"')), part]));
  const stepsIn = (html: string): string[] => [...html.matchAll(/data-step="([^"]+)"/g)].map((m) => m[1]!);

  // Fails if a panel draws the steps of another state of the page, so a player has to pick the path out of the family.
  it("draws in each panel the steps of its own state only", () => {
    const html = panels(body(["bloom", "chunk"]));
    expect(new Set(stepsIn(html.get("bloom")!))).toEqual(new Set(["bloom-from-pig"]));
    expect(new Set(stepsIn(html.get("chunk")!))).toEqual(new Set(["chunk-from-bloom"]));
  });

  // Fails if the other state's card is not an input linking to its panel.
  it("draws the other state a step takes as an input card", () => {
    const withLink = partBody({
      kind: "part",
      states: [state("bloom"), state("chunk")],
      routes,
      stateOf: (code) => (["bloom", "chunk"].includes(code.split(":")[1]!) ? code.split(":")[1] : undefined),
      context: { ...context, href: (code) => `#${code.split(":")[1]}` }
    }).markdown;
    expect(panels(withLink).get("chunk")).toMatch(/gitem ginput" data-code="iiex:bloom"[^>]*href="#bloom"/);
  });

  // Fails if the whole route of a state goes on through the steps of another state of the page, does not link that
  // state's card to its panel, or is offered where it adds no step to the state's own (mutants: `fitted` stops nowhere;
  // `adds` is always true).
  it("stops the whole route at another state of the page, with a link to its panel", () => {
    const longer = parseRoutes(
      JSON.stringify({
        steps: [
          step("bloom-from-pig", "iiex:bloom", 1, [{ code: "iiex:pig", count: 2 }]),
          step("chunk-from-bloom", "iiex:chunk", 3, [{ code: "iiex:bloom", count: 1 }, { code: "iiex:pin", count: 1 }]),
          step("pin-from-rod", "iiex:pin", 1, [{ code: "iiex:rod", count: 1 }])
        ]
      })
    );
    const built = partBody({
      kind: "part",
      states: [state("bloom"), state("chunk")],
      routes: longer,
      stateOf: (code) => (["bloom", "chunk"].includes(code.split(":")[1]!) ? code.split(":")[1] : undefined),
      context: { ...context, href: (code) => `#${code.split(":")[1]}` }
    });
    const whole = panels(built.markdown).get("chunk")!.split('data-view="whole"')[1]!;
    expect(new Set(stepsIn(whole))).toEqual(new Set(["chunk-from-bloom", "pin-from-rod"]));
    expect(whole).toMatch(/gitem ginput" data-code="iiex:bloom"[^>]*href="#bloom"/);
    expect(built.problems).toEqual([]);
    expect(panels(body(["bloom", "chunk"])).get("chunk")).not.toContain("data-whole");
  });

  // Fails if a bed reads as spent on the charge in the graph or in the list of a state's takes (mutants: the graph's
  // note or the list's leaves the bed out).
  it("says a bed is a bed in the graph and in the list", () => {
    const melt = parseRoutes(
      JSON.stringify({ steps: [step("melt", "iiex:iron", 720, [{ code: "iiex:pig", count: 10 }, { code: "game:coke", count: 12, bed: true }])] })
    );
    const html = partBody({ kind: "part", states: [state("iron")], routes: melt, stateOf: (code) => (code === "iiex:iron" ? "iron" : undefined), context }).markdown;
    expect(html).toContain(">12, in the bed<");
    expect(takesList(melt.steps, context)).toContain("12 game:coke (in the bed)");
  });

  // Fails if a panel leaves out the other state of the page its thing goes into (mutant: every state of the page is the
  // thing's own).
  it("lists another state of the page among the uses", () => {
    const html = panels(body(["bloom", "chunk"]));
    expect(html.get("bloom")!.split('class="coltitle">Where it is used')[1]!.split("</ul>")[0]).toContain("iiex:chunk");
  });

  // Fails if the whole route is dropped from a page that has one state, or does not end in that state.
  it("ends the whole route of a one-state page in the state", () => {
    const one = partBody({
      kind: "part",
      states: [state("chunk")],
      routes,
      stateOf: (code) => (code === "iiex:chunk" ? "chunk" : undefined),
      context
    }).markdown;
    expect(one).toMatch(/data-graph="whole" data-end="iiex:chunk"/);
  });

  // Fails if a state drawn as one chain of several variants keeps a whole route, which would follow one of them only.
  it("offers no whole route for a state whose variants are drawn as one", () => {
    const variants = parseRoutes(
      JSON.stringify({
        steps: ["black", "red"].map((colour) =>
          step(`pass-${colour}`, `iiex:pass-${colour}`, 1, [{ code: `game:brick-${colour}`, count: 2 }, { code: "game:hammer", count: 1, kept: true }])
        )
      })
    );
    const html = partBody({
      kind: "part",
      states: [state("pass")],
      routes: variants,
      stateOf: (code) => (code.startsWith("iiex:pass-") ? "pass" : undefined),
      context
    }).markdown;
    expect(html).toContain('data-code="iiex:pass-*"');
    expect(html).not.toContain('data-graph="whole"');
  });

  // Fails if two other states of one name are both listed, or a state of the open one's name is.
  it("lists a state name once among the other states", () => {
    const named = (id: string, name: string) => ({ ...state(id), name });
    const html = partBody({
      kind: "part",
      states: [named("bloom", "Bloom"), named("chunk", "Chunk"), named("chunk-a", "Chunk"), named("chunk-b", "Chunk")],
      routes,
      stateOf: (code) => (["bloom", "chunk"].includes(code.split(":")[1]!) ? code.split(":")[1] : undefined),
      context
    }).markdown;
    const members = panels(html).get("bloom")!;
    expect(members.match(/>Chunk<\/a>/g)).toHaveLength(1);
    expect(members).toContain('<a href="#chunk">Chunk</a>');
    expect(panels(html).get("chunk")).not.toContain(">Chunk</a>");
  });

  // Fails if two uses whose links differ only in their anchor are both listed.
  it("lists a use once when two codes of it read the same", () => {
    const twice = parseRoutes(
      JSON.stringify({
        steps: [
          step("box-a", "iiex:box-a", 1, [{ code: "iiex:bloom", count: 1 }]),
          step("box-b", "iiex:box-b", 1, [{ code: "iiex:bloom", count: 1 }])
        ]
      })
    );
    const html = partBody({
      kind: "part",
      states: [state("bloom")],
      routes: twice,
      stateOf: (code) => (code === "iiex:bloom" ? "bloom" : undefined),
      context: { name: (code) => (code.startsWith("iiex:box-") ? "Box" : code), href: (code) => `#${code.split(":")[1]}`, pic: () => undefined }
    }).markdown;
    expect(html.match(/>Box<\/a>/g)).toHaveLength(1);
  });

  // Fails if a panel does not list the other states as links to their panels, or lists itself.
  it("lists the other states of the page as links in each panel", () => {
    const html = panels(body(["bloom", "chunk"]));
    expect(html.get("chunk")).toContain('<nav class="members">');
    expect(html.get("chunk")).toContain('<a href="#bloom">bloom</a>');
    expect(html.get("chunk")).not.toContain('<a href="#chunk">');
  });
});

describe("the code under a part's name", () => {
  // Fails if a family of several variants prints its pattern as a code.
  it("is left out where only a pattern names the family", () => {
    const facts = [...withRoutes.pages.values()].flatMap((html) => [...html.matchAll(/<dt>Code<\/dt><dd><code>([^<]*)<\/code>/g)].map((match) => match[1]!));

    expect(facts.length).toBeGreaterThan(0);
    expect(facts.filter((code) => code.includes("*"))).toEqual([]);
  });
});

describe("a tackle page", () => {
  // Fails if a row is missing a code or does not link to what the code is for.
  it("has a row for each code, linking to what it is used for", () => {
    const html = page(withRoutes, "materials/tackle");
    expect(html).toContain('<table class="tackle">');
    expect(html).toContain("<code>iiex:pattern-plate</code>");
    expect(html).toContain("<code>iiex:diagram-rod</code>");
    const row = /<tr><td>Plate Pattern<\/td>.*?<\/tr>/.exec(html)?.[0] ?? "";
    expect(row).toContain('href="/current/iiex/parts/fastening/#fastener"');
    const diagram = /<tr><td>Plate Diagram<\/td>.*?<\/tr>/.exec(html)?.[0] ?? "";
    expect(diagram).toContain("Plate Pattern</a>");
  });

  // Fails if the page shows no picture, which leaves its tile blank.
  it("opens with the picture of its first family", () => {
    const html = page(withRoutes, "materials/tackle");
    const figure = html.indexOf('<figure class="item-render">');
    expect(figure).toBeGreaterThan(-1);
    expect(figure).toBeLessThan(html.indexOf('<table class="tackle">'));
    expect(html.match(/<figure class="item-render">/g)).toHaveLength(1);
  });

  // Fails if the used-for column stays when no step takes any of the codes.
  it("drops the used-for column when the routes use none of its codes", () => {
    expect(page(without, "materials/tackle")).not.toContain("<th>Used for</th>");
    expect(page(withRoutes, "materials/tackle")).toContain("<th>Used for</th>");
  });

  // Fails if two made codes of one name and link are both written in the row.
  it("names what reads the same once a row", () => {
    const step = (id: string, code: string): object => ({ id, makes: { code, count: 1 }, takes: [{ code: "iiex:diagram-canal", count: 1, kept: true }], mode: "hand" });
    const routes = parseRoutes(JSON.stringify({ steps: [step("a", "iiex:canal-stone"), step("b", "iiex:canal-brick"), step("c", "iiex:tap-stone")] }));
    const context = { name: (code: string) => (code.startsWith("iiex:canal") ? "Canal" : "Tap"), href: () => undefined, pic: () => undefined };
    expect(tackleTable([{ code: "iiex:diagram-canal", name: "Canal diagram" }], routes, context)).toContain("<td>Canal, Tap</td>");
  });

  it("finds what a step makes from a code, a turned variant as one", () => {
    const routes = parseRoutes(ROUTES);
    expect(madeFrom(routes, "iiex:pattern-plate-north")).toEqual(["iiex:fastener-bolt-iron"]);
    expect(madeFrom(routes, "iiex:nothing")).toEqual([]);
  });
});

describe("lists and blocks", () => {
  const uses = (n: number): Use[] =>
    Array.from({ length: n }, (_, i) => ({ code: `iiex:thing${i}`, count: 1, station: undefined }));
  const context = { name: (code: string) => code, href: () => undefined, pic: () => undefined };

  // Fails if a list past twelve entries stays open, or one of twelve folds.
  it("folds a list past twelve entries", () => {
    const items = uses(15).map((use) => `<li>${use.code}</li>`);
    expect(foldedList(items)).toContain("<summary>3 more</summary>");
    expect(foldedList(items.slice(0, 12))).not.toContain("<details");
    expect(foldedList([])).toBe("");
  });

  // Fails if an amount loses its unit or runs into the name after it.
  it("writes an amount with its unit and a space before the name", () => {
    const routes = parseRoutes(
      JSON.stringify({ steps: [step("pour", "iiex:cast", 4, [{ code: "iiex:pig", count: 615, unit: "u" }])] })
    );
    const [use] = usesOf(routes, new Set(["iiex:pig"]));
    expect(useItem(use!, context)).toBe('<li><span class="n">615 u</span> iiex:cast</li>');
  });

  const onward = parseRoutes(
    JSON.stringify({
      steps: [
        step("y-hand", "iiex:y", 1, [{ code: "iiex:blank", count: 1 }]),
        step("y-press", "iiex:y", 1, [{ code: "iiex:blank", count: 1 }], { mode: "machine", station: "iiex:press" }),
        step("z-two", "iiex:z", 1, [{ code: "iiex:rod", count: 1 }, { code: "iiex:blank", count: 1 }, { code: "iiex:blank2", count: 4 }])
      ]
    })
  );
  const blanks = new Set(["iiex:blank", "iiex:blank2"]);

  // Fails if a thing made two ways from the same blank is one use, or only the first take of a step is a use.
  it("lists each way and each take of what a thing is used for", () => {
    const uses = usesOf(onward, blanks);
    expect(uses.map((use) => `${use.code}:${use.count}:${use.station ?? "-"}`)).toEqual([
      "iiex:y:1:-",
      "iiex:y:1:iiex:press",
      "iiex:z:1:-",
      "iiex:z:4:-"
    ]);
    expect(missingUses(onward, blanks, uses)).toEqual([]);
    expect(missingUses(onward, blanks, uses.slice(1))).toEqual([
      "iiex:blank is taken by step y-hand, which its uses do not list"
    ]);
  });

  // Fails if a take of the wildcard `X-*` of a made `X` is not a use of `X`, so a straight pipe's uses omit what passes it.
  it("reads a wildcard take of a made code as a use of the code", () => {
    const routes = parseRoutes(
      JSON.stringify({
        steps: [
          step("make-straight", "iiex:pipe-straight-ns", 1, [{ code: "iiex:plate", count: 2 }]),
          step("make-pass", "iiex:pipe-pass", 1, [{ code: "iiex:pipe-straight-*", count: 1 }]),
          step("make-other", "iiex:other", 1, [{ code: "iiex:pipe-bend-*", count: 1 }])
        ]
      })
    );
    const straight = new Set(["iiex:pipe-straight"]);
    const uses = usesOf(routes, straight);
    expect(uses.map((use) => use.code)).toEqual(["iiex:pipe-pass"]);
    expect(missingUses(routes, straight, uses)).toEqual([]);
    expect(missingUses(routes, straight, [])).toEqual([
      "iiex:pipe-straight-* is taken by step make-pass, which its uses do not list"
    ]);
    expect(usesOf(routes, new Set(["iiex:pipe-bend"]))).toEqual([]);
  });

  // Fails if two ways to one thing are listed without saying which way each is, or a way is named where there is one.
  it("names the way of a use only where a thing is made two ways", () => {
    const html = partBody({
      kind: "part",
      states: [{ id: "blank", name: "Blank", figure: "", facts: [], description: "", text: "", wrong: "", recipes: "" }],
      routes: onward,
      stateOf: (code) => (blanks.has(code) ? "blank" : undefined),
      context: { name: (code) => (code === "iiex:press" ? "Press" : code), href: () => undefined, pic: () => undefined }
    }).markdown;
    expect(html).toContain('<li>iiex:y <span class="via">by hand</span></li><li>iiex:y <span class="via">at Press</span></li>');
    expect(html).toContain('<li>iiex:z</li><li><span class="n">4</span> iiex:z</li>');
  });

  // Fails if uses that read alike are listed once each.
  it("lists uses that read alike once", () => {
    const html = partBody({
      kind: "part",
      states: [{ id: "blank", name: "Blank", figure: "", facts: [], description: "", text: "", wrong: "", recipes: "" }],
      routes: parseRoutes(
        JSON.stringify({
          steps: [
            step("a", "iiex:box-red", 1, [{ code: "iiex:blank", count: 1 }]),
            step("b", "iiex:box-blue", 1, [{ code: "iiex:blank", count: 1 }])
          ]
        })
      ),
      stateOf: (code) => (code === "iiex:blank" ? "blank" : undefined),
      context: { name: (code) => (code.startsWith("iiex:box") ? "Box" : code), href: () => undefined, pic: () => undefined }
    }).markdown;
    expect(html.match(/<li>Box<\/li>/g)).toHaveLength(1);
  });

  // Fails if a material's uses are not grouped under the station that does the work.
  it("groups a material's uses by station", () => {
    const html = usedByStation(
      [
        { code: "iiex:a", count: 1, station: "iiex:handmill-stone" },
        { code: "iiex:b", count: 2, station: undefined },
        { code: "iiex:c", count: 1, station: "iiex:handmill-stone" }
      ],
      context
    );
    expect(html).toBe(
      "<p class=\"station\">iiex:handmill-stone</p><ul><li>iiex:a</li><li>iiex:c</li></ul>" +
        "<p class=\"station\">By hand</p><ul><li><span class=\"n\">2</span> iiex:b</li></ul>"
    );
  });

  // Fails if blocks of one state are not joined or a block stays in the rest.
  it("takes the wrong blocks out of a body", () => {
    const { rest, wrong } = takeWrongBlocks("Lead.\n\n:::wrong{state=a}\nOne.\n:::\n\nMiddle.\n\n:::wrong{state=a}\nTwo.\n:::\n:::wrong{state=b}\nThree.\n:::\n");
    expect(wrong.get("a")).toBe("One.\n\nTwo.");
    expect(wrong.get("b")).toBe("Three.");
    expect(rest).not.toContain(":::");
    expect(rest).toContain("Middle.");
  });

  // Fails if a block without a state is taken from a page that has several, or left in the text of one.
  it("takes a wrong block without a state only for the state it is told", () => {
    const body = "Lead.\n\n:::wrong\nOne.\n:::\n";
    expect(takeWrongBlocks(body).rest).toBe(body);
    expect([...takeWrongBlocks(body, "a").wrong]).toEqual([["a", "One."]]);
  });
});
