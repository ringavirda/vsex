// How a recipe reaches the page: a grid as its own table, every other kind
// as one line, the ingredients named and linked through naming.ts.
import { prettifyCode } from "./catalogue.js";
import { STRINGS } from "./strings.js";
import type { ConstructionStack, ConstructionStage, Recipe, RecipeIngredient } from "./catalogue.js";
import {
  coversFamily,
  escapeHtml,
  familyNameForCode,
  link,
  nameForCode,
  route,
  variantLabels,
  type Named,
  type RenderContext
} from "./naming.js";

// The generated page that reads a recipe for a newcomer, and the word in
// every wildcard ingredient that links to it.
export const NOTATION_SLUG = "notation";
export const NOTATION_TITLE = "Reading this wiki";

// The title, lowercased, of the mechanic page a key writes about its commands:
// where the note under a recipe's totals points when the key has one.
export const COMMANDS_TITLE = "commands and config";

// The notation page's own section on the cost levels, and the id rehype-slug
// gives that heading; the two move together.
export const COST_LEVELS_HEADING = "Recipe cost levels";
export const COST_LEVELS_ANCHOR = "recipe-cost-levels";

function quantitySuffix(quantity: number): string {
  return quantity > 1 ? ` x ${quantity}` : "";
}

// A name that stands for every variant of a family, "any" and the name in one link: to the name's page, or
// to the notation page for a name with none (or this page's own) when this key has one.
export function anyHtml(context: RenderContext, named: Named): string {
  const whole = link(context, { ...named, text: `any ${named.text}` });
  if (whole.startsWith("<a ") || context.notationSlug === null) return whole;
  return `<a class="recipe-any" href="${route(context.section, context.key, context.notationSlug)}">${whole}</a>`;
}

// At most this many variants are named in a cell. Past it the cell reads
// "any" and the family's name: the list would be longer than the row it
// sits in, and the family's page carries every variant.
const MAX_VARIANTS = 3;

// The name that stands for a whole family, never its variants joined: the
// name a cell shows when it does not list them.
function familyNamed(context: RenderContext, code: string, filled: Named): Named {
  return filled.namesVariants === true ? nameForCode(context, code) : filled;
}

// A code as a recipe names it: the family's name, linked when a page answers
// it, preceded by "any" when it takes every variant of that family or more of
// them than a cell names, and followed by the variants' own names when it
// takes some of them.
export function ingredientNameHtml(context: RenderContext, code: string, variants: string[]): string {
  if (code.startsWith("tag:")) return escapeHtml(prettifyCode(code.slice("tag:".length).replace(/^tool-/, "")));
  const choice = /^@\((.+)\)$/.exec(code);
  if (choice?.[1] !== undefined) {
    return choice[1]
      .split("|")
      .map((option) => ingredientNameHtml(context, option.replace(/\.\*/g, "*"), []))
      .join(" or ");
  }
  const named = nameForCode(context, code, variants);
  if (variants.length > MAX_VARIANTS || coversFamily(context, code, variants)) {
    return anyHtml(context, familyNamed(context, code, named));
  }
  if (variants.length > 0) {
    if (named.namesVariants === true) return link(context, named);
    const labels = [...new Set(variantLabels(context, code, variants, named.text))];
    if (labels.length < 2) return link(context, named);
    return `${link(context, named)} <span class="recipe-variants">(${escapeHtml(labels.join(" or "))})</span>`;
  }
  if (code.includes("*")) return anyHtml(context, named);
  return link(context, named);
}

// One ingredient of a recipe as a cell shows it: its name, then the quantity
// or the litres, and the tool marker for an ingredient the recipe gives back.
export function ingredientHtml(context: RenderContext, ingredient: RecipeIngredient): string {
  let html = ingredientNameHtml(context, ingredient.code, ingredient.allowedVariants);
  if (ingredient.litres !== null) html += ` ${ingredient.litres}L`;
  else html += quantitySuffix(ingredient.quantity);
  if (ingredient.isTool) html += ` <span class="recipe-tool">(tool, not consumed)</span>`;
  return html;
}

// One material of a construction stage, drawn as a recipe cell draws an
// ingredient.
export function stackHtml(context: RenderContext, stack: ConstructionStack): string {
  return ingredientNameHtml(context, stack.code, stack.allowedVariants) + quantitySuffix(stack.quantity);
}

// How one recipe is drawn: the caption the table carries, and, on a table
// standing for several recipes that differ only in the variant they make, the
// ingredient that decides which of them a build gets.
export interface RecipeView {
  // Null on a page with one recipe, where the heading already names it.
  caption: string | null;
  // What the recipe makes, resolved against the pages of the run, so the
  // output row links the page the card entry links. The code names itself
  // when the caller supplies none.
  output?: Named;
  collapsed?: Collapsed;
}

export interface Collapsed {
  // The pattern symbol of the deciding ingredient, or null outside a grid.
  symbol: string | null;
  // The family that ingredient belongs to, and the family the recipes make.
  ingredient: Named;
  output: Named;
}

const PLAIN: RecipeView = { caption: null };

// One line of a totals list: a code, the variants it takes and how much of it
// the whole recipe or the whole construction needs.
interface Need {
  code: string;
  allowedVariants: string[];
  // The count, or the litres when `litres` is set.
  amount: number;
  litres: boolean;
  isTool: boolean;
  // Set on an alloy ingredient, which declares a share of the melt and no
  // count of its own.
  isShare: boolean;
  // The family the line names in place of the code, on the ingredient a
  // collapsed table leaves open.
  named?: Named;
}

// Two needs are one line when they name the same code and the same variants.
function needKey(need: Need): string {
  return `${need.code}\u0000${need.allowedVariants.join(",")}`;
}

// The needs of a list, in first-named order, an ingredient named twice summed
// into one line.
function merge(needs: Need[]): Need[] {
  const byKey = new Map<string, Need>();
  for (const need of needs) {
    const seen = byKey.get(needKey(need));
    if (seen === undefined) byKey.set(needKey(need), { ...need });
    else seen.amount += need.amount;
  }
  return [...byKey.values()];
}

// How many cells of a grid hold each ingredient, by its pattern symbol. An
// ingredient the pattern never names fills no cell.
function cellCounts(recipe: Recipe): Map<string, number> {
  const counts = new Map<string, number>();
  for (const row of recipe.pattern ?? []) {
    for (const symbol of row) {
      if (symbol === "_") continue;
      counts.set(symbol, (counts.get(symbol) ?? 0) + 1);
    }
  }
  return counts;
}

function needOf(ingredient: RecipeIngredient, cells: number, view: RecipeView): Need {
  const litres = ingredient.litres !== null;
  const collapsed = view.collapsed;
  const open = collapsed !== undefined && collapsed.symbol === ingredient.symbol;
  return {
    code: ingredient.code,
    allowedVariants: ingredient.allowedVariants,
    amount: (litres ? (ingredient.litres ?? 0) : ingredient.quantity) * cells,
    litres,
    isTool: ingredient.isTool,
    isShare: !litres && (ingredient.minRatio !== null || ingredient.maxRatio !== null),
    ...(open && collapsed !== undefined ? { named: collapsed.ingredient } : {})
  };
}

// The ingredients a recipe's drawing shows: a grid shows the ones its pattern
// places, every other kind shows all of them. An ingredient the pattern never
// names is declared and never drawn, so nothing a reader sees turns on it.
export function shownIngredients(recipe: Recipe): RecipeIngredient[] {
  if (recipe.kind !== "grid") return recipe.ingredients;
  const counts = cellCounts(recipe);
  return recipe.ingredients.filter((ingredient) => (counts.get(ingredient.symbol ?? "") ?? 0) > 0);
}

// Everything a recipe takes in all. A grid ingredient is taken from every
// cell that holds it, so its own quantity is multiplied by the cells its
// symbol fills; every other kind names each ingredient once.
function needsOfRecipe(recipe: Recipe, view: RecipeView): Need[] {
  if (recipe.kind !== "grid") {
    return merge(recipe.ingredients.map((ingredient) => needOf(ingredient, 1, view)));
  }
  const counts = cellCounts(recipe);
  const needs = recipe.ingredients
    .map((ingredient) => needOf(ingredient, counts.get(ingredient.symbol ?? "") ?? 0, view))
    .filter((need) => need.amount > 0 || need.isTool);
  return merge(needs);
}

// Everything a construction takes over all of its stages.
function needsOfStages(stages: ConstructionStage[]): Need[] {
  return merge(
    stages.flatMap((stage) =>
      stage.stacks.map((stack) => ({
        code: stack.code,
        allowedVariants: stack.allowedVariants,
        amount: stack.quantity,
        litres: false,
        isTool: false,
        isShare: false
      }))
    )
  );
}

function article(text: string): string {
  return /^[aeiou]/i.test(text) ? "an" : "a";
}

// The name of a totals entry as the reader sees it, and the entry's amount line
// around it. Two needs of different codes that read the same share one entry.
function needParts(context: RenderContext, need: Need): { name: string; text: (amount: number) => string } {
  if (need.isTool) {
    if (need.named !== undefined) {
      const name = anyHtml(context, need.named);
      return { name, text: () => `${name} (kept)` };
    }
    const named = nameForCode(context, need.code, need.allowedVariants);
    const name = `${article(named.text)} ${link(context, named)}`;
    return { name, text: () => `${name} (kept)` };
  }
  const name =
    need.named !== undefined
      ? anyHtml(context, need.named)
      : ingredientNameHtml(context, need.code, need.allowedVariants);
  if (need.isShare) return { name, text: () => name };
  return { name, text: (amount) => `${amount}${need.litres ? "L" : ""} ${name}` };
}

/**
 * Marks the block among the entries of a totals line where its name and an item's differ by a plural "s" alone.
 *
 * @param entries The entries as HTML, each an optional count and unit, a name or a choice joined by "or", and notes in
 *   brackets.
 * @returns The entries in order; one naming the plural of another entry's name ends with the block mark.
 */
export function markBlocks(entries: string[]): string[] {
  const names = entries.map((entry) =>
    entry
      .replace(/<[^>]*>|\([^)]*\)/g, "")
      .replace(/^\s*\d+( ?[uL])? /, "")
      .trim()
      .toLowerCase()
      .split(" or ")
  );
  const all = new Set(names.flat());
  return entries.map((entry, at) =>
    names[at]!.some((name) => name.endsWith("s") && all.has(name.slice(0, -1))) ? `${entry} ${STRINGS.part.blockMark}` : entry
  );
}

// One line of totals: each distinct entry once, in first-named order, an entry
// that reads the same as an earlier one summed into it and a kept tool named once.
function needsHtml(context: RenderContext, needs: Need[]): string {
  const entries = new Map<string, { need: Need; amount: number }>();
  for (const need of needs) {
    const key = `${need.isTool}|${need.isShare}|${need.litres}|${needParts(context, need).name}`;
    const seen = entries.get(key);
    if (seen === undefined) entries.set(key, { need, amount: need.amount });
    else if (!need.isTool) seen.amount += need.amount;
  }
  return markBlocks([...entries.values()].map((entry) => needParts(context, entry.need).text(entry.amount))).join(", ");
}

// The line under a recipe: everything it takes in all, then what it makes.
export function totalsHtml(context: RenderContext, recipe: Recipe, view: RecipeView = PLAIN): string {
  const collapsed = view.collapsed;
  const named =
    collapsed !== undefined ? collapsed.output : (view.output ?? nameForCode(context, outputCodeOf(recipe)));
  const makes =
    collapsed !== undefined
      ? `${recipe.outputQuantity} ${anyHtml(context, named)}`
      : `${recipe.outputQuantity} ${link(context, named)}`;
  const needs = needsOfRecipe(recipe, view);
  const line = needs.length === 0 ? `Makes ${makes}` : `Needs: ${needsHtml(context, needs)}; makes ${makes}`;
  return `<p class="recipe-total">${line}</p>`;
}

// The line under a construction table: everything its stages take in all.
export function stagesTotalsHtml(context: RenderContext, stages: ConstructionStage[]): string {
  return `<p class="recipe-total">Needs: ${needsHtml(context, needsOfStages(stages))}</p>`;
}

// The note under a section's totals, for a key whose mod ships recipe-cost
// levels. Empty for a key that explains none.
export function defaultsNoteHtml(context: RenderContext): string {
  const at = context.costLevels;
  if (at === null) return "";
  return (
    `<p class="recipe-note">Amounts are the mod's defaults; the recipe-cost level changes them ` +
    `(see <a href="${at.href}">${escapeHtml(at.title)}</a>).</p>`
  );
}

// The notation page's body: what the marks in a recipe mean and how a figure
// is read, in the order a reader meets them.
export function notationMarkdown(): string {
  return [
    "This page reads the two things every other page shows: a recipe and a figure.",
    "",
    "## Reading a recipe",
    "",
    "Every recipe on this wiki is drawn the same way.",
    "",
    "- **any** before a name means the recipe takes every variant of that family: *any clay",
    "  bricks* is clay bricks of any colour. The name links to the family's page, or here when it has none.",
    "- An ingredient that takes more than three variants reads the same way, *any stone*",
    "  rather than a cell of names; the family's page lists them.",
    "- **(Iron or Steel)** after a name lists the variants the recipe takes, up to three.",
    "- **(tool, not consumed)** marks an ingredient the recipe uses and hands back; it is not",
    "  spent, though it may wear.",
    "- **x 2** after a name is how many of it the recipe takes, and **10L** a measure of a",
    "  liquid. A name with neither takes one.",
    "- A grid recipe is drawn as the crafting grid it is laid out in; a blank cell stays empty.",
    "  The row under the grid is what comes out, with its own count.",
    "- A smithing, clayforming or knapping recipe reads as one line: what goes in, the surface",
    "  it is worked on, then what comes out.",
    "- A barrel recipe names its ingredients and how long it stands sealed; an alloy recipe",
    "  names each metal's share of the melt.",
    "- The line under a recipe adds it up: what the whole recipe takes, a grid ingredient",
    "  counted once per cell that holds it, and what comes out.",
    "",
    "## Reading a figure",
    "",
    "A structure's page opens with a drawing of the finished build and the plans of its",
    "courses.",
    "",
    "- The large drawing is the build seen from the south-east, with the front of the machine",
    "  toward you. The scale down its left edge is one tick per course, so the height is",
    "  counted off the picture.",
    "- Under it come the layer plans, one course at a time from the bottom up, north at the",
    "  top of every one. A course drawn the same as the one below it is shown once and says",
    "  which layers it stands for.",
    "- Each cell of a plan is drawn in the colour of its legend row, and the legend names the",
    "  block that goes there. A cell the build leaves empty says so in words.",
    "- A red arrow leaving the drawing is a connector: a pipe or an axle joins the build",
    "  there.",
    "- A block page's own figure is the block from the front, the right, the back, the left",
    "  and above; the front is the side you stand at when you place it. A megablock also",
    "  shows its footprint, the cells the one block claims around itself.",
    "",
    `## ${COST_LEVELS_HEADING}`,
    "",
    "A mod ships its recipes at more than one cost, and `/exmod recipes <mod> <level>` picks",
    "which of those levels is live. This wiki shows the level the mod ships as its default, so a",
    "world switched to another level takes other amounts than the pages print.",
    ""
  ].join("\n");
}

// The code a recipe's output stands for: the first of its filled codes, so a
// `{name}` placeholder never reaches a page, and the raw code when the recipe
// declares no ingredient to fill it from.
export function outputCodeOf(recipe: Recipe): string {
  return recipe.outputCodes[0] ?? recipe.outputCode;
}

// What a recipe makes: the output's own name, or, on a table standing for
// several, the family and the ingredient that picks a variant out of it. A
// recipe's output is plain text on the page it names, since a page never
// links itself.
function outputHtml(context: RenderContext, recipe: Recipe, view: RecipeView): string {
  const collapsed = view.collapsed;
  if (collapsed !== undefined) {
    return (
      `${anyHtml(context, collapsed.output)}${quantitySuffix(recipe.outputQuantity)}; ` +
      `the ${link(context, collapsed.ingredient)} decides which`
    );
  }
  const named = view.output ?? nameForCode(context, outputCodeOf(recipe));
  return link(context, named) + quantitySuffix(recipe.outputQuantity);
}

// One cell of a collapsed table keeps every mark the ingredient carries: the
// family stands in for the variants, and a tool is still handed back.
function cellHtml(context: RenderContext, ingredient: RecipeIngredient, view: RecipeView): string {
  const collapsed = view.collapsed;
  if (collapsed === undefined || collapsed.symbol !== ingredient.symbol) {
    return ingredientHtml(context, ingredient);
  }
  const tool = ingredient.isTool ? ` <span class="recipe-tool">(tool, not consumed)</span>` : "";
  return (
    `${anyHtml(context, collapsed.ingredient)}` +
    `${quantitySuffix(ingredient.quantity)}${tool}`
  );
}

function gridHtml(context: RenderContext, recipe: Recipe, view: RecipeView): string {
  const rows = recipe.pattern ?? [];
  const bySymbol = new Map(recipe.ingredients.map((ingredient) => [ingredient.symbol, ingredient]));
  const body = rows
    .map((row) => {
      const cells = [...row]
        .map((symbol) => {
          const ingredient = symbol === "_" ? undefined : bySymbol.get(symbol);
          return ingredient === undefined
            ? `<td class="recipe-empty"></td>`
            : `<td>${cellHtml(context, ingredient, view)}</td>`;
        })
        .join("");
      return `<tr>${cells}</tr>`;
    })
    .join("");
  const width = recipe.width ?? (rows[0]?.length ?? 1);
  const caption = view.caption !== null ? `<caption>${escapeHtml(view.caption)}</caption>` : "";
  return (
    `<table class="recipe">${caption}<tbody>${body}</tbody>` +
    `<tfoot><tr><td colspan="${width}">${outputHtml(context, recipe, view)}</td></tr></tfoot></table>`
  );
}

/**
 * A grid recipe drawn as the game's crafting grid: a slot for each cell with the item's picture and its count, an
 * arrow and the slot of the output, and under it the names in words.
 *
 * @param context The key's naming.
 * @param recipe A recipe of kind `grid`.
 * @param pictures The picture markup of an ingredient's pattern symbol, `OUTPUT_SLOT` for the output; a slot with
 *   none shows the item's name in the slot, and a slot that takes any of a family shows the name over the picture.
 * @returns The grid; an empty string for a recipe that is not a grid.
 */
export function gameGridHtml(context: RenderContext, recipe: Recipe, pictures: ReadonlyMap<string, string>): string {
  if (recipe.kind !== "grid") return "";
  const rows = recipe.pattern ?? [];
  const width = recipe.width ?? (rows[0]?.length ?? 1);
  const bySymbol = new Map(recipe.ingredients.map((ingredient) => [ingredient.symbol, ingredient]));
  const nameOf = (ingredient: RecipeIngredient): string => {
    const text = nameForCode(context, ingredient.code, ingredient.allowedVariants).text;
    return ingredient.code.includes("*") || coversFamily(context, ingredient.code, ingredient.allowedVariants) ? `any ${text}` : text;
  };
  const slot = (name: string, quantity: number, picture: string | undefined, className: string): string => {
    const words = `<span class="slot-name">${escapeHtml(name)}</span>`;
    const drawn = picture ?? "";
    const family = name.startsWith("any ");
    const face = drawn === "" ? words : family ? `${words}${drawn}` : drawn;
    const count = quantity > 1 ? `<b class="count">${quantity}</b>` : "";
    return `<span class="${className}${family && drawn !== "" ? " any" : ""}" title="${escapeHtml(name)}">${face}${count}</span>`;
  };
  const cells: string[] = [];
  const legend = new Map<string, string>();
  for (const row of rows) {
    for (let at = 0; at < width; at++) {
      const symbol = row[at] ?? "_";
      const ingredient = symbol === "_" ? undefined : bySymbol.get(symbol);
      if (ingredient === undefined) {
        cells.push(`<span class="slot empty"></span>`);
        continue;
      }
      cells.push(slot(nameOf(ingredient), ingredient.quantity, pictures.get(symbol), ingredient.isTool ? "slot tool" : "slot"));
      legend.set(symbol, `${ingredient.quantity > 1 ? `${ingredient.quantity} ` : ""}${nameOf(ingredient)}${ingredient.isTool ? " (tool)" : ""}`);
    }
  }
  const output = nameForCode(context, outputCodeOf(recipe)).text;
  return (
    `<span class="game-grid"><span class="cells" style="--cols:${width}">${cells.join("")}</span>` +
    `<span class="arrow" aria-hidden="true"></span>${slot(output, recipe.outputQuantity, pictures.get(OUTPUT_SLOT), "slot out")}` +
    `<span class="legend">${[...legend.values()].map(escapeHtml).join(", ")}</span></span>`
  );
}

// The key of the output's picture in the map `gameGridHtml` reads.
export const OUTPUT_SLOT = "=";

// The station a worked recipe is made at, which is what a line opens with.
const STATIONS: Record<string, string> = {
  smithing: "Smithing",
  clayforming: "Clay forming",
  knapping: "Knapping"
};

function lineHtml(context: RenderContext, recipe: Recipe, view: RecipeView): string {
  const output = outputHtml(context, recipe, view);
  const parts = recipe.ingredients
    .map((ingredient) => cellHtml(context, ingredient, view))
    .join(" + ");

  if (recipe.kind === "barrel") {
    const sealed = recipe.sealHours !== null ? `, sealed ${recipe.sealHours} hours` : "";
    return `<p class="recipe-line">${parts} in a barrel${sealed}: ${output}</p>`;
  }

  if (recipe.kind === "alloy") {
    const shares = recipe.ingredients
      .map((ingredient) => {
        const named = nameForCode(context, ingredient.code, ingredient.allowedVariants);
        const ratio =
          ingredient.minRatio !== null && ingredient.maxRatio !== null
            ? ` ${Math.round(ingredient.minRatio * 100)}-${Math.round(ingredient.maxRatio * 100)}%`
            : "";
        return `${link(context, named)}${ratio}`;
      })
      .join(", ");
    return `<p class="recipe-line">${shares}: ${output}</p>`;
  }

  const station = STATIONS[recipe.kind] ?? "Made";
  return `<p class="recipe-line"><strong>${station}</strong>: ${parts} makes ${output}</p>`;
}

// One recipe as the "Made by" section renders it: a grid as its own table,
// every other kind as one line naming the station it is worked at.
export function renderRecipe(context: RenderContext, recipe: Recipe, view: RecipeView = PLAIN): string {
  return recipe.kind === "grid" ? gridHtml(context, recipe, view) : lineHtml(context, recipe, view);
}

// An ingredient as a caption names it: the family lowered into a phrase, and
// pluralised where the recipe takes more than one.
function ingredientPhrase(context: RenderContext, ingredient: RecipeIngredient): string {
  const text = nameForCode(context, ingredient.code, ingredient.allowedVariants).text;
  const lowered = text.charAt(0).toLowerCase() + text.slice(1);
  return ingredient.quantity > 1 && !lowered.endsWith("s") ? `${lowered}s` : lowered;
}

function ingredientKey(ingredient: RecipeIngredient): string {
  return `${ingredient.code}\u0000${ingredient.allowedVariants.join(",")}`;
}

// The ingredient this recipe takes that a sibling making the same thing does
// not. Only the ingredients the drawing shows are candidates, so a caption
// never names a symbol the pattern leaves out of the grid. Null when the
// recipes differ in nothing a cell shows.
function distinguishingIngredient(
  context: RenderContext,
  recipe: Recipe,
  siblings: Recipe[]
): string | null {
  const others = siblings.filter((entry) => entry !== recipe).map(shownIngredients);
  if (others.length === 0) return null;
  const own = shownIngredients(recipe).find((ingredient) =>
    others.some((other) => !other.some((entry) => ingredientKey(entry) === ingredientKey(ingredient)))
  );
  return own === undefined ? null : ingredientPhrase(context, own);
}

// A recipe's caption: what it makes, never the mod's own name for it, which
// is a config key. Where a sibling recipe makes the same thing, the caption
// names the ingredient that tells the two apart.
export function captionOf(context: RenderContext, recipe: Recipe, siblings: Recipe[] = []): string {
  const name = nameForCode(context, outputCodeOf(recipe)).text;
  const alike = siblings.filter((other) => nameForCode(context, outputCodeOf(other)).text === name);
  if (alike.length < 2) return name;
  const distinguishing = distinguishingIngredient(context, recipe, alike);
  return distinguishing === null ? name : `${name}, with ${distinguishing}`;
}

// The family a recipe's ingredient or output belongs to, as a key two recipes
// are compared by: the page it answers to, else the name it carries.
export function familyKeyOf(context: RenderContext, code: string): string {
  const named = familyNameForCode(context, code);
  return named.slug ?? named.text;
}
