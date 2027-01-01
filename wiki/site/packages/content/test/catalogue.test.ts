import { describe, expect, it, beforeAll } from "vitest";
import { readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  expandVariants,
  isMegablock,
  langLookup,
  readCatalogue,
  representativeVariant,
  sharedTitle,
  sharedWords,
  type Catalogue,
  type Family,
  type Variant
} from "../src/catalogue.js";
import { parseRoutes, type RouteFile } from "../src/routes.js";
import { matchesSelector } from "../src/selectors.js";
import { resolveGameLangPath, resolveSources, workspaceRoot } from "../src/sources.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");

let catalogue: Catalogue;
let warnings: string[];

function family(relPath: string): Family {
  const found = catalogue.families.find((entry) => entry.relPath === relPath);
  if (found === undefined) throw new Error(`no family at ${relPath}`);
  return found;
}

beforeAll(async () => {
  warnings = [];
  const source = resolveSources(fixtureWorkspace).find((row) => row.key === "iiex");
  if (source === undefined) throw new Error("no iiex source row");
  catalogue = await readCatalogue(source, resolveGameLangPath(fixtureWorkspace), warnings);
});

describe("the tree's own iiex catalogue", () => {
  const source = resolveSources(workspaceRoot()).find((row) => row.key === "iiex" && row.section === "current")!;
  let own: Catalogue;
  let routes: RouteFile;

  beforeAll(async () => {
    own = await readCatalogue(source, null, []);
    routes = parseRoutes(await readFile(path.join(source.markdownDir, "_generated/routes.json"), "utf8"));
  }, 60_000);

  // Fails if a pattern stops reading what it casts off its casting jobs, or a job of another work gives a cast.
  it("reads what each pattern casts off the casting jobs", () => {
    const casting = own.families.filter((family) => Object.keys(family.molds).length > 0);
    expect(casting.map((family) => family.code)).toEqual(["pattern"]);
    const pattern = casting[0]!;
    expect(Object.keys(pattern.molds).length).toBe(pattern.variants.length);
    expect(pattern.molds["pattern-bushblankbrass"]).toEqual({ size: "cell", output: { kind: "item", code: "iiex:bushblank-brass", quantity: 1 } });
  });

  // Fails if a smithing recipe reads as one ingot, rounds its voxels down, or counts an ingot at other than 42.
  it("reckons the ingots of a smithing recipe as the route export does", () => {
    const pairs = routes.steps
      .filter((step) => step.station === "game:anvil-*")
      .flatMap((step) => {
        const taken = step.takes.find((take) => take.code.includes(":ingot-"));
        if (taken === undefined) return [];
        const recipe = own.recipes.find(
          (entry) => entry.kind === "smithing" && entry.outputCodes.includes(step.makes.code) && matchesSelector(entry.ingredients[0]!.code, taken.code)
        );
        return recipe === undefined ? [] : [{ code: step.makes.code, read: recipe.ingredients[0]!.quantity, exported: taken.count }];
      });
    expect(pairs.filter((pair) => pair.read !== pair.exported)).toEqual([]);
    expect(pairs.filter((pair) => pair.exported > 1).map((pair) => `${pair.code} ${pair.read}`)).toEqual(
      expect.arrayContaining(["iiex:helveprop 2", "iiex:helveface 2", "iiex:helvepad 4"])
    );
  });

  // Fails if the export gives a gear cut by strokes or a shear crop seconds, or a job the machine times none.
  it("times only the jobs a machine times", () => {
    const work = new Map(routes.steps.map((step) => [step.id, step.work]));
    expect(work.get("pinion@forming-shaper-n")).toBeUndefined();
    expect(work.get("nailplate@forming-shear-x")).toBeUndefined();
    expect(work.get("bellyhelve-standard@forming-shaper-n")).toEqual([{ seconds: 1 }]);
    expect(work.get("bush-brass@forming-lathe-n")).toEqual([{ seconds: 3.41 }]);
  });

  // Fails if a layout's cells are not read, or one drawn facing east or west is not turned.
  it("reads the box of a machine from its layout, across a machine facing north", () => {
    const box = (code: string): string[] => {
      const family = own.families.find((entry) => entry.variants.some((variant) => variant.code === `${code}-n`));
      return (family?.layouts ?? []).map((cells) => {
        const span = (axis: "x" | "y" | "z"): number => {
          const at = (cells ?? []).map((cell) => cell[axis]);
          return Math.max(...at) - Math.min(...at) + 1;
        };
        return `${span("x")} x ${span("z")} x ${span("y")}`;
      });
    };
    expect(box("forming-rollingmill")).toEqual(["5 x 3 x 2"]);
    expect(box("molten-ladle")).toEqual(["3 x 3 x 3"]);
    expect(box("forming-shaper")).toEqual(["1 x 4 x 3"]);
    expect(box("forming-riveter")).toEqual(["1 x 3 x 2"]);
  });
});

describe("sharedWords", () => {
  it("leaves no separator dangling from the words variant names share", () => {
    expect(sharedWords(["Ratchet Brace - Iron", "Ratchet Brace - Steel"])).toBe("Ratchet Brace");
    expect(sharedWords(["Iron - File", "Steel - File"])).toBe("File");
    expect(sharedWords(["Iron Large Gear", "Steel Large Gear"])).toBe("Large Gear");
  });
});

function named(...names: string[]): Variant[] {
  return names.map((name, at) => ({ code: `v${at}`, name, langKey: `item-v${at}` }));
}

describe("sharedTitle", () => {
  it("lists two or three distinct names that share no multi-word run", () => {
    expect(sharedTitle(named("Floor Flask", "Pit Flask"))).toBe("Floor Flask and Pit Flask");
    expect(sharedTitle(named("Calipers", "Dividers", "Gauge"))).toBe("Calipers, Dividers and Gauge");
  });

  it("names a repeated name once", () => {
    expect(sharedTitle(named("Floor Flask", "Pit Flask", "Floor Flask"))).toBe("Floor Flask and Pit Flask");
  });

  it("prefers the words every name shares to a list", () => {
    expect(sharedTitle(named("Iron Large Gear", "Steel Large Gear"))).toBe("Large Gear");
  });

  it("titles variants that continue past a shared leading word by that word", () => {
    expect(sharedTitle(named("Calipers - Iron", "Calipers - Meteoric Iron"))).toBe("Calipers");
    expect(sharedTitle(named("File - Iron", "File - Steel"))).toBe("File");
    expect(sharedTitle(named("Scraper - Iron", "Scraper - Steel"))).toBe("Scraper");
    expect(sharedTitle(named("Railing", "Railing (Corner)", "Railing (Both Sides)"))).toBe("Railing");
  });

  it("does not take a leading word a name continues past without a separator", () => {
    expect(sharedTitle(named("Plate Pattern", "Plate"))).toBe("Plate Pattern and Plate");
  });

  it("falls back past three distinct names that share only one word", () => {
    expect(sharedTitle(named("Plate Pattern", "Rod Pattern", "Bar Pattern", "Ring Pattern"))).toBeNull();
  });

  it("keeps the words four names share", () => {
    expect(sharedTitle(named("A Large Gear", "B Large Gear", "C Large Gear", "D Large Gear"))).toBe("Large Gear");
  });

  it("falls back when a variant has no lang name", () => {
    const variants = [...named("Floor Flask"), { code: "pit", name: "Pit", langKey: null }];
    expect(sharedTitle(variants)).toBeNull();
  });
});

describe("expandVariants", () => {
  it("joins each group's states in group order", () => {
    expect(expandVariants({ code: "furnace", variantgroups: [{ code: "type", states: ["a", "b"] }] })).toEqual([
      "furnace-a",
      "furnace-b"
    ]);
  });

  it("stands in a wildcard for a group whose states the game's own properties hold", () => {
    expect(
      expandVariants({
        code: "boilercornish",
        variantgroups: [{ code: "side", loadFromProperties: "abstract/horizontalorientation" }]
      })
    ).toEqual(["boilercornish-*"]);
  });

  it("contributes nothing for a game-loaded group that names no code", () => {
    expect(
      expandVariants({
        code: "slagpathstairs",
        variantgroups: [{ loadFromProperties: "game:abstract/horizontalorientation" }]
      })
    ).toEqual(["slagpathstairs"]);
  });

  it("honours allowedVariants and skipVariants on a group and on the whole", () => {
    expect(
      expandVariants({
        code: "mold",
        variantgroups: [{ code: "tier", states: ["a", "b", "c"], skipVariants: ["b"] }]
      })
    ).toEqual(["mold-a", "mold-c"]);
    expect(
      expandVariants({
        code: "mold",
        variantgroups: [{ code: "tier", states: ["a", "b"] }],
        allowedVariants: ["mold-a"]
      })
    ).toEqual(["mold-a"]);
    expect(
      expandVariants({
        code: "mold",
        variantgroups: [{ code: "tier", states: ["a", "b"] }],
        skipVariants: ["mold-*"]
      })
    ).toEqual([]);
  });
});

describe("langLookup", () => {
  const lang = {
    "block-toolmold-*-raw-plate": "Raw plate ceramic mold",
    "block-toolmold-blue-raw-plate": "Blue raw plate ceramic mold",
    "block-toolmold-*": "Ceramic mold"
  };

  it("takes the exact key before any wildcard", () => {
    expect(langLookup(lang, "block", "toolmold-blue-raw-plate")?.value).toBe("Blue raw plate ceramic mold");
  });

  it("takes the first matching wildcard key in file order", () => {
    expect(langLookup(lang, "block", "toolmold-red-raw-plate")?.value).toBe("Raw plate ceramic mold");
    expect(langLookup(lang, "block", "toolmold-red-fired-rod")?.value).toBe("Ceramic mold");
  });

  it("is null when nothing matches", () => {
    expect(langLookup(lang, "block", "handmill-stone")).toBe(null);
    expect(langLookup(lang, "item", "toolmold-blue-raw-plate")).toBe(null);
  });
});

describe("readCatalogue blocks and items", () => {
  // Fails when a mirrored hand (mill/handmillmirror by its key, furnace/coremirror by its code) is read as a block of its own.
  it("reads every blocktype and itemtype of the mod's tree but a mirrored hand", () => {
    expect(catalogue.domain).toBe("iiex");
    expect(catalogue.families.map((entry) => `${entry.kind}:${entry.relPath}`).sort()).toEqual([
      "block:canal/brick/bend",
      "block:canal/cobblestone/bend",
      "block:engine/beam",
      "block:engine/pump",
      "block:furnace/core",
      "block:mill/handmill",
      "item:diagram",
      "item:fastener",
      "item:gear",
      "item:pattern",
      "item:rivet"
    ]);
    expect(
      warnings.filter(
        (warning) => !warning.startsWith("interaction hint") && !warning.startsWith("family ")
      )
    ).toEqual([]);
  });

  it("expands a family's variants and leaves a game-loaded group out of the codes", () => {
    expect(family("mill/handmill").variants.map((variant) => variant.code)).toEqual([
      "handmill-stone",
      "handmill-wood"
    ]);
    expect(family("furnace/core").variants.map((variant) => variant.code)).toEqual([
      "furnacecore-tier1",
      "furnacecore-tier2"
    ]);
  });

  it("names a family by the one wildcard key every variant shares", () => {
    const core = family("furnace/core");
    expect(core.name).toBe("Furnace Core");
    expect(core.variants.map((variant) => variant.langKey)).toEqual(["block-furnacecore-*", "block-furnacecore-*"]);
    expect(core.description).toBe("The core of the fixture furnace.");
  });

  it("titles a family by the words its variants' names share", () => {
    const mill = family("mill/handmill");
    expect(mill.name).toBe("Hand Mill");
    expect(mill.unnamed).toBe(false);
    expect(mill.variants.map((variant) => variant.name)).toEqual(["Stone Hand Mill", "Wooden Hand Mill"]);
  });

  it("falls back to the code and warns when no lang entry names the family", () => {
    // The fixture lang names no rivet, in the family or in its variants.
    expect(family("rivet").name).toBe("Rivet");
    expect(family("rivet").unnamed).toBe(true);
    expect(
      warnings.some((warning) => warning.includes('family "iiex:rivet" is named by no lang entry'))
    ).toBe(true);
  });

  it("reads a variant group's states and whether they are placement facings", () => {
    expect(family("mill/handmill").groups).toEqual([
      { code: "material", states: ["stone", "wood"], orientation: false },
      { code: null, states: ["*"], orientation: true }
    ]);
  });

  it("reads the stack size, material and mining tier whatever the case of the field", () => {
    expect(family("mill/handmill").stackSize).toBe(8);
    expect(family("mill/handmill").material).toBe("Stone");
    expect(family("mill/handmill").miningTier).toBe(1);
    expect(family("gear").kind).toBe("item");
    expect(family("gear").stackSize).toBe(64);
    expect(family("fastener").stackSize).toBe(128);
  });

  it("takes the interaction hints whose key names a dash segment of the family's code", () => {
    expect(family("furnace/core").hints).toEqual(["Light the furnace"]);
    expect(family("mill/handmill").hints).toEqual(["Hold to grind the charge"]);
  });

  it("reads a hint against a block's codes alone, never a substring and never an item's", () => {
    // "furnace" is a substring of "furnacecore" and not a segment of it;
    // "plate" is a segment of the item codes diagram-plate and pattern-plate,
    // and the game draws no help for an item.
    expect(family("furnace/core").hints).not.toContain("Check the charge");
    expect(family("diagram").hints).toEqual([]);
    expect(family("pattern").hints).toEqual([]);
    expect(family("gear").hints).toEqual([]);
  });

  it("covers a group the game fills and names no code with a pattern", () => {
    // The game ships handmill-stone-north; the codes this catalogue expands
    // carry no segment for the side, so the patterns cover it.
    expect(family("mill/handmill").patterns).toEqual(["handmill-stone-*", "handmill-wood-*"]);
    expect(family("furnace/core").patterns).toEqual([]);
  });

  it("titles a family whose variants share one word by their distinct names", () => {
    // "Plate Pattern" and "Rod Pattern" share "Pattern", which is a word of
    // ordinary prose before it is the name of this family.
    expect(family("pattern").unnamed).toBe(false);
    expect(family("pattern").name).toBe("Plate Pattern and Rod Pattern");
    expect(
      warnings.some((warning) => warning.includes('family "iiex:pattern" is named by no lang entry'))
    ).toBe(false);
  });

  it("names an item family through its own wildcard key", () => {
    expect(family("gear").name).toBe("Gear");
    expect(family("gear").variants.map((variant) => variant.code)).toEqual(["gear-iron", "gear-steel"]);
  });
});

describe("readCatalogue structures", () => {
  it("indexes the block numbers, offsets, fillers, facings and connectors", () => {
    const structure = family("furnace/core").structure;
    expect(structure).not.toBe(null);
    if (structure === null) return;

    expect(structure.blockNumbers["iiex:handmill-*"]).toBe(3);
    expect(structure.offsets).toHaveLength(16);
    expect(structure.offsets.filter((cell) => cell.w === 1)).toHaveLength(4);
    expect(structure.facings["iiex:furnacecore-*"]).toEqual([1]);
    expect(structure.connectors["n"]).toEqual([{ x: 0, y: 2, z: -2 }]);
  });

  it("leaves a plain block and an item without a structure", () => {
    expect(family("mill/handmill").structure).toBe(null);
    expect(family("gear").structure).toBe(null);
  });

  it("reads the filler cells of a block, plain and per type", () => {
    expect(family("furnace/core").fillerOffsets).toEqual([{ x: 0, y: 1, z: 0 }]);
    expect(family("furnace/core").fillerOffsetsByType["*-tier2"]).toHaveLength(2);
    expect(family("engine/beam").fillerOffsets).toHaveLength(2);
    expect(family("mill/handmill").fillerOffsets).toEqual([]);
  });

  it("reads the construction stages of a block raised in place, its placeholders filled", () => {
    const stages = family("engine/beam").construction;

    expect(stages?.map((stage) => stage.optional)).toEqual([undefined, undefined, true]);

    expect(stages?.map((stage) => stage.stacks.length)).toEqual([0, 2, 1]);
    expect(stages?.[1]?.stacks[0]).toEqual({
      type: "item",
      code: "game:metalplate-*",
      allowedVariants: ["iron", "steel"],
      quantity: 4
    });
    // `game:metalplate-{metal}` takes the variants the first stage stored
    // under that wildcard, so the whole build is one metal.
    expect(stages?.[2]?.stacks[0]).toEqual({
      type: "item",
      code: "game:metalplate-*",
      allowedVariants: ["iron", "steel"],
      quantity: 6
    });
  });

  it("leaves a block that declares no construction behaviour without stages", () => {
    expect(family("mill/handmill").construction).toBe(null);
    expect(family("gear").construction).toBe(null);
  });

  it("calls a block with fillers and no structure of its own a megablock", () => {
    expect(isMegablock(family("engine/beam"))).toBe(true);
    expect(isMegablock(family("furnace/core"))).toBe(false);
    expect(isMegablock(family("mill/handmill"))).toBe(false);
    expect(isMegablock(family("gear"))).toBe(false);
  });
});

describe("representativeVariant", () => {
  it("faces an oriented family north, whether the states are the game's or its own", () => {
    expect(
      representativeVariant({
        code: "boilercornish",
        variantgroups: [{ code: "side", loadFromProperties: "abstract/horizontalorientation" }]
      })
    ).toBe("boilercornish-north");
    expect(
      representativeVariant({
        code: "door",
        variantgroups: [{ code: "side", states: ["east", "north", "west"] }]
      })
    ).toBe("door-north");
    // A group the game fills that names no code of its own still holds a
    // segment of the code the game expands, between the other two groups'.
    expect(
      representativeVariant({
        code: "pathstairs",
        variantgroups: [
          { code: "updown", states: ["up", "down"] },
          { loadFromProperties: "game:abstract/horizontalorientation" },
          { code: "cover", states: ["free", "snow"] }
        ]
      })
    ).toBe("pathstairs-up-north-free");
    expect(family("mill/handmill").representative).toBe("handmill-stone-north");
    expect(family("engine/beam").representative).toBe("beamengine-north");
  });

  it("marks the families that turn with the player, whose facing is the picture's to pick", () => {
    expect(family("mill/handmill").oriented).toBe(true);
    expect(family("engine/beam").oriented).toBe(true);
    expect(family("furnace/core").oriented).toBe(false);
  });

  it("takes the first state of every other group and leaves a game-held one a wildcard", () => {
    expect(
      representativeVariant({
        code: "rivet",
        variantgroups: [
          { code: "metal", loadFromProperties: "game:abstract/metal" },
          { code: "head", states: ["round", "flat"] }
        ]
      })
    ).toBe("rivet-*-round");
  });

  it("falls back to an expanded code when the file's own selectors exclude the candidate", () => {
    expect(
      representativeVariant({
        code: "mold",
        variantgroups: [{ code: "tier", states: ["a", "b"] }],
        skipVariants: ["mold-a"]
      })
    ).toBe("mold-b");
  });
});

describe("readCatalogue recipes", () => {
  it("reads a grid recipe's pattern, ingredients and output", () => {
    const grid = catalogue.recipes.find((recipe) => recipe.kind === "grid");
    expect(grid?.name).toBe("Hand mill");
    expect(grid?.pattern).toEqual(["HB", "PG"]);
    expect(grid?.width).toBe(2);
    expect(grid?.outputCode).toBe("iiex:handmill-stone");
    expect(grid?.outputQuantity).toBe(1);

    const plate = grid?.ingredients.find((ingredient) => ingredient.symbol === "P");
    expect(plate?.code).toBe("game:metalplate-*");
    expect(plate?.allowedVariants).toEqual(["iron", "steel"]);
    expect(plate?.quantity).toBe(2);
    expect(grid?.ingredients.find((ingredient) => ingredient.symbol === "H")?.isTool).toBe(true);
  });

  it("fills a smithing output's placeholder from the ingredient's allowed variants", () => {
    const smithing = catalogue.recipes.find((recipe) => recipe.kind === "smithing");
    expect(smithing?.outputCode).toBe("iiex:gear-{metal}");
    expect(smithing?.outputCodes).toEqual(["iiex:gear-iron", "iiex:gear-steel"]);
    expect(smithing?.outputQuantity).toBe(2);
    expect(smithing?.ingredients[0]?.code).toBe("game:ingot-*");
  });

  it("reads a barrel recipe's sealing time and an alloy's ratios, whatever the case", () => {
    const barrel = catalogue.recipes.find(
      (recipe) => recipe.kind === "barrel" && recipe.outputCode === "game:ingot-iron"
    );
    expect(barrel?.sealHours).toBe(6);
    expect(barrel?.ingredients.find((ingredient) => ingredient.litres !== null)?.litres).toBe(10);

    const alloy = catalogue.recipes.find((recipe) => recipe.kind === "alloy");
    expect(alloy?.ingredients.map((ingredient) => [ingredient.minRatio, ingredient.maxRatio])).toEqual([
      [0.7, 0.9],
      [0.1, 0.3]
    ]);
  });
});
