import { describe, expect, it } from "vitest";
import type { Catalogue, Family, Recipe } from "../src/catalogue.js";
import { isWithheld, releasedCatalogue } from "../src/release.js";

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

const slugs = (released: Catalogue): string[] => released.families.map((entry) => entry.code);

describe("withheld codes", () => {
  it("matches a wildcard against a code of the domain", () => {
    expect(isWithheld(LATER, "iiex", "kiln-red")).toBe(true);
    expect(isWithheld(LATER, "iiex", "valve-sn-e")).toBe(false);
  });
});

describe("the released catalogue", () => {
  // Fails if a family all of whose codes are withheld is kept, or a current one dropped.
  it("keeps what is not withheld and strips a split family to its current variants", () => {
    const released = releasedCatalogue(catalogue, LATER);
    expect(slugs(released)).toEqual(["gear", "valve", "diagram"]);
    expect(released.families.find((entry) => entry.code === "valve")?.variants.map((v) => v.code)).toEqual(["valve-sn-e"]);
    expect(released.families.find((entry) => entry.code === "diagram")?.groups[0]?.states).toEqual(["hopper"]);
  });

  // Fails if the cast of a variant that is not shown is kept.
  it("keeps the casts of the shown variants alone", () => {
    const cast = { size: "cell" as const, output: { kind: "item" as const, code: "iiex:gear", quantity: 1 } };
    const pattern = family("pattern", [["pattern-gear", "Gear pattern"], ["pattern-kiln", "Kiln pattern"]], {
      molds: { "pattern-gear": cast, "pattern-kiln": cast }
    });
    const released = releasedCatalogue({ ...catalogue, families: [pattern] }, ["pattern-kiln"]);
    expect(Object.keys(released.families[0]!.molds)).toEqual(["pattern-gear"]);
  });

  // Fails if a recipe that takes or makes a withheld code stays.
  it("takes out the recipes that make or take a withheld code", () => {
    expect(releasedCatalogue(catalogue, LATER).recipes.map((entry) => entry.ingredients[0]?.code)).toEqual([
      "game:ingot-iron"
    ]);
  });

  // Fails if the catalogue does not carry what the routes have to leave out.
  it("gives the withheld wildcards", () => {
    expect(releasedCatalogue(catalogue, LATER).later).toEqual(LATER);
  });

  // Fails if a family withheld whole or in part is missing from the list the hint check reads, or a released one is on it.
  it("lists the families withheld whole or in part", () => {
    const held = releasedCatalogue(catalogue, LATER).held ?? [];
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
  const split = releasedCatalogue(
    { ...catalogue, families: [gate], recipes: [recipe("iiex:gate-cast-ns", ["game:ingot-iron"])] },
    ["gate-cast-sn"]
  );

  // Fails if the other facings of the named variant stay, or those of another choice leave.
  it("withholds every facing of that choice and no other", () => {
    expect(split.families[0]?.variants.map((variant) => variant.code)).toEqual(["gate-riveted-ns", "gate-riveted-sn"]);
    expect(split.later).toEqual(["gate-cast-sn", "gate-cast-ns"]);
    expect(split.recipes).toEqual([]);
  });
});
