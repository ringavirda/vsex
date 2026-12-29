import { describe, expect, it } from "vitest";
import type { Recipe, RecipeIngredient } from "../src/catalogue.js";
import type { RenderContext } from "../src/naming.js";
import { gameGridHtml, OUTPUT_SLOT } from "../src/recipes.js";

const lang = { "item-nail": "Nails", "item-plate": "Plate", "item-table": "Table", "item-hammer": "Hammer" };
const context = { catalogue: { domain: "iiex", lang, gameLang: {}, families: [] }, notationSlug: null } as unknown as RenderContext;

function ingredient(symbol: string, code: string, quantity: number, isTool = false): RecipeIngredient {
  return { symbol, type: "item", code, variantName: null, allowedVariants: [], quantity, litres: null, isTool, minRatio: null, maxRatio: null };
}

const recipe = {
  kind: "grid",
  file: "table.json",
  name: null,
  pattern: ["NPN", "_H_"],
  width: 3,
  ingredients: [ingredient("N", "iiex:nail", 2), ingredient("P", "iiex:plate", 1), ingredient("H", "iiex:hammer", 1, true)],
  outputCode: "iiex:table",
  outputCodes: ["iiex:table"],
  outputQuantity: 1
} as unknown as Recipe;

describe("gameGridHtml", () => {
  // Fails if the pattern is not laid out cell by cell in its width, or an empty cell is filled.
  it("draws a slot for every cell of the pattern", () => {
    const html = gameGridHtml(context, recipe, new Map());
    expect(html).toContain('style="--cols:3"');
    expect(html.match(/class="slot"/g)).toHaveLength(3);
    expect(html.match(/class="slot empty"/g)).toHaveLength(2);
    expect(html.match(/class="slot tool"/g)).toHaveLength(1);
  });

  // Fails if a quantity above one is not on its slot, or a single item gets a count.
  it("counts a stack on its slot and leaves a single item bare", () => {
    const html = gameGridHtml(context, recipe, new Map());
    expect(html.match(/<b class="count">2<\/b>/g)).toHaveLength(2);
    expect(html).not.toContain('<b class="count">1</b>');
  });

  // Fails if a picture is not put in its slot, or a slot with none does not show its name.
  it("shows the picture of an item, else its name", () => {
    const html = gameGridHtml(context, recipe, new Map([["N", '<span class="pic">NN</span>'], [OUTPUT_SLOT, '<span class="pic">TT</span>']]));
    expect(html).toContain('<span class="slot" title="Nails"><span class="pic">NN</span><b class="count">2</b></span>');
    expect(html).toContain('<span class="slot out" title="Table"><span class="pic">TT</span></span>');
    expect(html).toContain('<span class="slot-name">Plate</span>');
  });

  // Fails if the words under the grid leave a tool unmarked or drop an ingredient.
  it("names the ingredients in words under the grid", () => {
    const html = gameGridHtml(context, recipe, new Map());
    expect(html).toContain('<span class="legend">2 Nails, Plate, Hammer (tool)</span>');
  });

  // Fails if a recipe that is no grid is drawn as one.
  it("draws nothing for a recipe that is not a grid", () => {
    expect(gameGridHtml(context, { ...recipe, kind: "smithing" }, new Map())).toBe("");
  });
});
