import { describe, expect, it } from "vitest";
import type { Family, Recipe, RecipeIngredient } from "../src/catalogue.js";
import { workLine } from "../src/graphHtml.js";
import { isFeed, makesRows } from "../src/kinds/machine.js";
import { graphLabels, takesList } from "../src/kinds/routeText.js";
import { nameForCode, type RenderContext } from "../src/naming.js";
import { markBlocks, totalsHtml } from "../src/recipes.js";
import type { RouteStep } from "../src/routes.js";

const pool = { domain: "iiex", code: "hearthmetal", name: "Hearth pool", patterns: [], variants: [{ code: "hearthmetal-castiron" }] } as unknown as Family;

const context = {
  section: "current",
  key: "iiex",
  catalogue: {
    domain: "iiex",
    families: [pool],
    recipes: [],
    lang: {
      "block-hearthmetal-castiron": "Hearth pool (Cast iron)",
      "metal-castiron": "Cast Iron",
      "metal-brass": "Brass",
      "item-brick": "Refractory brick",
      "block-bricks": "Refractory bricks"
    },
    gameLang: {}
  },
  slugs: new Map([[pool, "materials/hearthmetal"]]),
  titles: new Map(),
  foreign: new Map(),
  notationSlug: null,
  costLevels: null
} as unknown as RenderContext;

const plain = { item: (code: string): string => code, tool: (code: string): string => code };
const names = { name: (code: string): string => code, href: () => undefined, pic: () => undefined };

const bench = (work: RouteStep["work"]): RouteStep => ({ id: "a", makes: { code: "iiex:x", count: 1 }, takes: [{ code: "iiex:y", count: 1 }], mode: "hand", work: work! });

describe("the pool block in a recipe", () => {
  // Fails if the block's own name stands for the metal, or a metal with no variant of the block is not named.
  it("is named as its liquid metal", () => {
    expect(nameForCode(context, "iiex:hearthmetal-castiron")).toEqual({ text: "Liquid cast iron", slug: "materials/hearthmetal" });
    expect(nameForCode(context, "iiex:hearthmetal-brass")).toEqual({ text: "Liquid brass", slug: null });
  });
});

describe("the work of a bench step", () => {
  const step = bench([{ tool: "a:file", hits: 2 }, { hits: 1 }]);

  // Fails if the job with no tool prints its hits alone, or one hit is printed as "1 hits".
  it("names bare hands and counts one hit", () => {
    expect(makesRows([step], [], plain)[0]?.work).toBe("a:file, 2 hits; Bare hands, 1 hit");
    expect(takesList([step], names)).toContain("a:file, 2&nbsp;hits; Bare hands, 1&nbsp;hit</li>");
    expect(workLine({ hits: 2 }, { name: names.name, pic: names.pic, href: names.href, labels: graphLabels() })).toBe("Bare hands, 2 hits");
  });

  // Fails if a timed job with no tool is given to bare hands.
  it("names no hands for a timed job", () => {
    expect(makesRows([bench([{ seconds: 3 }])], [], plain)[0]?.work).toBe("3 s");
  });

  // Fails if one folded step is printed in the plural.
  it("counts one folded step", () => {
    expect([graphLabels().folded(1), graphLabels().folded(2)]).toEqual(["1 step behind", "2 steps behind"]);
  });
});

describe("a piece a machine takes in", () => {
  // Fails if the work item the rolls hold is listed as something the machine makes.
  it("is no row of what it makes", () => {
    const fed = { id: "f", makes: { code: "iiex:stock-bar", count: 1 }, takes: [{ code: "iiex:bar", count: 1 }], mode: "machine", feed: true } as RouteStep;
    const rolled = { id: "r", makes: { code: "iiex:bar", count: 1 }, takes: [], mode: "machine" } as RouteStep;
    expect([isFeed(fed), isFeed(rolled)]).toEqual([true, false]);
    expect(makesRows([fed, rolled], [], plain).map((row) => row.makes)).toEqual(["1 iiex:bar"]);
  });
});

describe("a block beside the item of its material", () => {
  // Fails if the plural is left as the one mark, the item is marked, or a name with no item beside it is marked.
  it("says it is the block", () => {
    expect(markBlocks(['102 <a href="/a">Refractory brick</a>', "60 <a>Refractory bricks</a> (tier 1)", "2 Bolts and nuts"])).toEqual([
      '102 <a href="/a">Refractory brick</a>',
      "60 <a>Refractory bricks</a> (tier 1) (blocks)",
      "2 Bolts and nuts"
    ]);
    expect(markBlocks(["8 Fireclay brick or Refractory brick", "24 Fireclay bricks", "120 u Liquid cast iron"])[1]).toBe("24 Fireclay bricks (blocks)");
    expect(markBlocks(["60 Refractory bricks"])).toEqual(["60 Refractory bricks"]);
  });

  // Fails if a totals line is not marked.
  it("is marked in a totals line", () => {
    const ingredient = (code: string, quantity: number): RecipeIngredient =>
      ({ symbol: null, type: "item", code, variantName: null, allowedVariants: [], quantity, litres: null, isTool: false, minRatio: null, maxRatio: null });
    const recipe = { kind: "smithing", ingredients: [ingredient("iiex:brick", 2), ingredient("iiex:bricks", 3)], pattern: null, outputCode: "iiex:x", outputCodes: ["iiex:x"], outputQuantity: 1 } as unknown as Recipe;
    expect(totalsHtml(context, recipe)).toContain("Needs: 2 Refractory brick, 3 Refractory bricks (blocks); makes");
  });
});
