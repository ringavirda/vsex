import { describe, expect, it } from "vitest";
import type { Catalogue, Family, Recipe } from "../src/catalogue.js";
import { isWithheld, splitCatalogue } from "../src/release.js";

function family(code: string, variants: [string, string][], over: Partial<Family> = {}): Family {
  return {
    kind: "block",
    domain: "iiex",
    relPath: `x/${code}`,
    file: `${code}.json`,
    code,
    variants: variants.map(([variant, name]) => ({ code: variant, name, langKey: `item-${variant}` })),
    groups: [],
    patterns: [],
    name: code,
    descriptions: [],
    molds: {},
    representative: variants[0]?.[0] ?? code,
    structure: null,
    construction: null,
    ...over
  } as unknown as Family;
}

function recipe(outputCode: string, ingredients: string[]): Recipe {
  return {
    outputCode,
    outputCodes: [outputCode],
    ingredients: ingredients.map((code) => ({ code, allowedVariants: [] }))
  } as unknown as Recipe;
}

const LATER = ["kiln-*", "valve-sn-u", "diagram-furnace-kiln"];

const catalogue: Catalogue = {
  key: "iiex",
  domain: "iiex",
  lang: {},
  gameLang: {},
  families: [
    family("gear", [["gear", "Gear"]]),
    family("kiln", [["kiln-red", "Kiln"], ["kiln-blue", "Kiln"]]),
    family("valve", [["valve-sn-e", "Valve"], ["valve-sn-u", "Valve"]]),
    family("diagram", [["diagram-hopper", "Hopper diagram"], ["diagram-furnace-kiln", "Kiln furnace diagram"]], {
      groups: [{ code: "type", states: ["hopper", "furnace-kiln"], orientation: false }]
    })
  ],
  recipes: [recipe("iiex:gear", ["game:ingot-iron"]), recipe("iiex:kiln-red", ["iiex:gear"]), recipe("iiex:gear", ["iiex:kiln-red"])]
};

const slugs = (side: Catalogue): string[] => side.families.map((entry) => entry.code);

describe("withheld codes", () => {
  it("matches a wildcard against a code of the domain", () => {
    expect(isWithheld(LATER, "iiex", "kiln-red")).toBe(true);
    expect(isWithheld(LATER, "iiex", "valve-sn-e")).toBe(false);
  });
});

describe("one side of a release", () => {
  // Fails if the current side keeps a family all of whose codes are withheld, or drops a current one.
  it("keeps on the current side what is not withheld and strips a split family to its current variants", () => {
    const side = splitCatalogue(catalogue, LATER, "current");
    expect(slugs(side)).toEqual(["gear", "valve", "diagram"]);
    expect(side.families.find((entry) => entry.code === "valve")?.variants.map((v) => v.code)).toEqual(["valve-sn-e"]);
    expect(side.families.find((entry) => entry.code === "diagram")?.groups[0]?.states).toEqual(["hopper"]);
  });

  // Fails if the later side keeps a current family, or gives a split family a page when its withheld variant has no name of its own.
  it("keeps on the later side the withheld families and a split family only for a name no current variant has", () => {
    const side = splitCatalogue(catalogue, LATER, "later");
    expect(slugs(side)).toEqual(["kiln", "diagram"]);
    expect(side.families.find((entry) => entry.code === "diagram")?.variants.map((v) => v.code)).toEqual([
      "diagram-furnace-kiln"
    ]);
  });

  // Fails if a side keeps the cast of a variant it does not show.
  it("keeps a variant's cast on the side that shows the variant", () => {
    const cast = { size: "cell" as const, output: { kind: "item" as const, code: "iiex:gear", quantity: 1 } };
    const pattern = family("pattern", [["pattern-gear", "Gear pattern"], ["pattern-kiln", "Kiln pattern"]], {
      molds: { "pattern-gear": cast, "pattern-kiln": cast }
    });
    const side = splitCatalogue({ ...catalogue, families: [pattern] }, ["pattern-kiln"], "current");
    expect(Object.keys(side.families[0]!.molds)).toEqual(["pattern-gear"]);
  });

  // Fails if a recipe that takes a withheld code stays on the current side or leaves the later one.
  it("takes from the current side the recipes that make or take a withheld code", () => {
    expect(splitCatalogue(catalogue, LATER, "current").recipes.map((entry) => entry.ingredients[0]?.code)).toEqual([
      "game:ingot-iron"
    ]);
    expect(splitCatalogue(catalogue, LATER, "later").recipes).toHaveLength(2);
  });

  // Fails if the side a player reads does not carry what the routes have to leave out, or the later side does.
  it("gives the withheld wildcards to the current side alone", () => {
    expect(splitCatalogue(catalogue, LATER, "current").later).toEqual(LATER);
    expect(splitCatalogue(catalogue, LATER, "later").later).toBeUndefined();
  });

  // Fails if the other side's families are not listed for the hint check.
  it("lists the families the other side shows", () => {
    const held = splitCatalogue(catalogue, LATER, "current").held ?? [];
    expect(held.map((entry) => entry.code)).toEqual(["kiln", "valve", "diagram"]);
  });
});

describe("a withheld code that names one facing", () => {
  const gate = family(
    "gate",
    ["cast-ns", "cast-sn", "riveted-ns", "riveted-sn"].map((tail): [string, string] => [`gate-${tail}`, tail]),
    {
      groups: [
        { code: "tier", states: ["cast", "riveted"], orientation: false },
        { code: "orientation", states: ["ns", "sn"], orientation: true }
      ]
    }
  );
  const split = splitCatalogue(
    { ...catalogue, families: [gate], recipes: [recipe("iiex:gate-cast-ns", ["game:ingot-iron"])] },
    ["gate-cast-sn"],
    "current"
  );

  // Fails if the other facings of the named variant stay on the current side, or those of another choice leave it.
  it("withholds every facing of that choice and no other", () => {
    expect(split.families[0]?.variants.map((variant) => variant.code)).toEqual(["gate-riveted-ns", "gate-riveted-sn"]);
    expect(split.later).toEqual(["gate-cast-sn", "gate-cast-ns"]);
    expect(split.recipes).toEqual([]);
  });
});
