import { describe, expect, it } from "vitest";
import type { Recipe } from "../src/catalogue.js";
import { factSources } from "../src/facts.js";
import type { RenderContext } from "../src/naming.js";
import type { RenderOptions } from "../src/renders.js";

function recipe(file: string, output: string): Recipe {
  return {
    kind: "grid",
    file,
    name: null,
    pattern: ["N"],
    width: 1,
    ingredients: [{ symbol: "N", type: "item", code: "iiex:nail", variantName: null, allowedVariants: [], quantity: 1, litres: null, isTool: false, minRatio: null, maxRatio: null }],
    outputCode: output,
    outputCodes: [output],
    outputQuantity: 1
  } as unknown as Recipe;
}

const recipes = [
  recipe("/g/recipes/grid/dies.json", "iiex:cutter"),
  recipe("/g/recipes/grid/dies.json", "iiex:rivetdie"),
  recipe("/g/recipes/grid/dies.json", "iiex:rivetdie"),
  recipe("/g/recipes/grid/plate.json", "iiex:plate")
];
const context = {
  catalogue: {
    domain: "iiex",
    lang: { "iiex:own": "Own {0}", "iiex-open": "Opens", "limit": "At most {0} of {1}", "blocked": "Blocked", "game:ingameerror-mine": "Mod says {0}" },
    gameLang: { "ingameerror-x": "Game says {0}" },
    families: [],
    recipes
  },
  notationSlug: null
} as unknown as RenderContext;

const sources = factSources({
  context,
  values: { Ratio: 0.8, Odd: 0.12345 },
  renders: {} as RenderOptions,
  exlibLang: { "machine-tool-info-nodrive": "No drive on {0}", plain: "Plain <b>", "game:placefailure-lib": "Lib says {0}" },
  imagesDir: "/none"
});

describe("factSources", () => {
  describe("msg", () => {
    // Fails if an exlib key reads iiex's lang, or an exlib key is not found in exlib's.
    it("reads exlib:key from exlib's lang", () => {
      expect(sources.msg("exlib:machine-tool-info-nodrive", ["the lathe"])).toBe('<span class="msg">No drive on the lathe</span>');
      expect(sources.msg("exlib:blocked", [])).toBeNull();
      expect(sources.msg("exlib:plain", [])).toBe('<span class="msg">Plain &lt;b&gt;</span>');
    });

    // Fails if a game: key does not read the game's lang, or a bare key reads it.
    it("reads game:key from the game's lang", () => {
      expect(sources.msg("game:ingameerror-x", ["y"])).toBe('<span class="msg">Game says y</span>');
      expect(sources.msg("ingameerror-x", [])).toBeNull();
    });

    // Fails if a game: key the mod's own lang or exlib's adds to the game domain stops resolving.
    it("reads a game:key the mod's or exlib's lang adds", () => {
      expect(sources.msg("game:ingameerror-mine", ["z"])).toBe('<span class="msg">Mod says z</span>');
      expect(sources.msg("game:placefailure-lib", ["w"])).toBe('<span class="msg">Lib says w</span>');
    });

    // Fails if the mod's own keys, with or without their domain, stop resolving.
    it("reads a bare or domain key from the mod's lang", () => {
      expect(sources.msg("blocked", [])).toBe('<span class="msg">Blocked</span>');
      expect(sources.msg("iiex:blocked", [])).toBe('<span class="msg">Blocked</span>');
    });

    // Fails if a placeholder is left in the text, or filled from the wrong place.
    it("fills {0} and {1} from the arguments in order", () => {
      expect(sources.msg("limit", ["30", "999"])).toBe('<span class="msg">At most 30 of 999</span>');
    });

    // Fails if a message with placeholders and no arguments is printed with the braces, or a half-filled one passes.
    it("refuses a placeholder that has no argument", () => {
      expect(sources.msg("limit", [])).toEqual({ error: "needs an argument for {0}: write :msg[key]{0=text}" });
      expect(sources.msg("limit", ["30"])).toEqual({ error: "needs an argument for {1}: write :msg[key]{0=text}" });
    });
  });

  describe("value", () => {
    // Fails if as=percent does not scale by 100 and mark it, or rounds away a digit that is there.
    it("prints a ratio as a percent", () => {
      expect(sources.value("Ratio", "percent")).toBe("80%");
      expect(sources.value("Odd", "percent")).toBe("12.345%");
      expect(sources.value("Ratio", undefined)).toBe("0.8");
      expect(sources.value("None", "percent")).toBeNull();
    });
  });

  describe("grid", () => {
    // Fails if a file with several recipes and no pick answers with the first, or the error leaves out a code.
    it("refuses a file with several recipes and no pick, naming the codes", async () => {
      expect(await sources.grid("dies", undefined)).toEqual({
        error: "holds 3 recipes (iiex:cutter, iiex:rivetdie, iiex:rivetdie); name one with pick=<n or output code>"
      });
    });

    // Fails if a pick by number is not 1-based, or one past the end is taken for a recipe.
    it("picks by number from 1", async () => {
      expect(await sources.grid("dies", "4")).toEqual({ error: "has no recipe 4; it holds 3 (iiex:cutter, iiex:rivetdie, iiex:rivetdie)" });
      expect(await sources.grid("dies", "0")).toEqual({ error: "has no recipe 0; it holds 3 (iiex:cutter, iiex:rivetdie, iiex:rivetdie)" });
      expect(await sources.grid("dies", "2")).toContain("grid");
    });

    // Fails if a pick by output code ignores the domain or lets a code made twice pass.
    it("picks by output code, bare or with its domain", async () => {
      expect(await sources.grid("dies", "cutter")).toContain("grid");
      expect(await sources.grid("dies", "iiex:cutter")).toContain("grid");
      expect(await sources.grid("dies", "rivetdie")).toEqual({ error: "has 2 recipes making rivetdie; pick one by number" });
      expect(await sources.grid("dies", "plate")).toEqual({ error: "has no recipe making plate; it holds iiex:cutter, iiex:rivetdie, iiex:rivetdie" });
    });

    // Fails if a file with one recipe needs a pick, or a name with no file is not null.
    it("takes a single recipe with no pick", async () => {
      expect(await sources.grid("plate", undefined)).toContain("grid");
      expect(await sources.grid("nothing", undefined)).toBeNull();
    });
  });
});

describe("factSources grid of a family", () => {
  const sand = { ...recipe("/g/recipes/grid/sand.json", "iiex:plate"), ingredients: [{ ...recipe("", "").ingredients[0], code: "game:sand-*", allowedVariants: ["chalk", "basalt"] }] } as Recipe;
  const drawn = factSources({
    context: { ...context, foreign: new Map(), slugs: new Map(), catalogue: { ...context.catalogue, recipes: [sand] } },
    values: {},
    renders: {} as RenderOptions,
    vanilla: { of: (code: string) => Promise.resolve({ html: `<span class="pic">${code}</span>`, src: "" }), count: () => ({ shown: [], drawn: 0, missing: [] }) },
    exlibLang: {},
    imagesDir: "/none"
  });

  // Fails if a slot that takes a family is left without a picture, or the picture is not of its first member.
  it("shows the first member under the words", async () => {
    expect(await drawn.grid("sand", undefined)).toMatch(/<span class="slot any"[^>]*><span class="slot-name">any [^<]*<\/span><span class="pic">game:sand-chalk<\/span>/);
  });
});
