// The two sides of a release. A mod withholds part of what it ships: its
// `releases.json` lists the code wildcards of the withheld part, and a source
// row names the side it shows. The current side keeps what the release
// registers; the later side keeps what it does not.
import { readFile } from "node:fs/promises";
import { choiceCode, familyCodes, prettifyCode, sharedTitle, type Catalogue, type Family, type Recipe } from "./catalogue.js";
import { matchesSelector } from "./selectors.js";

export type ReleaseSide = "current" | "later";

// Whether a code, without its domain, is one of the withheld wildcards. A `*`
// the code itself carries (a variant the game's own properties fill) is
// matched as text.
export function isWithheld(later: readonly string[], domain: string, code: string): boolean {
  return later.some((wildcard) => matchesSelector(`${domain}:${wildcard}`, `${domain}:${code}`));
}

/**
 * Reads a mod's withheld code wildcards.
 *
 * @param file Absolute path of a `releases.json` holding `{ "later": [wildcard, ...] }`.
 * @returns The wildcards, without the domain; empty when the file is missing or holds no `later` list.
 */
export async function readReleases(file: string): Promise<string[]> {
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return [];
  }
  const data = JSON.parse(raw) as { later?: unknown };
  return Array.isArray(data.later) ? data.later.filter((entry): entry is string => typeof entry === "string") : [];
}

// The wildcards, and with them every facing of a variant that an exact code names.
function withFacings(later: readonly string[], domain: string, families: Family[]): string[] {
  const facings = families
    .filter((family) => family.domain === domain)
    .flatMap((family) => {
      const named = new Set(
        family.variants.filter((variant) => later.includes(variant.code)).map((variant) => choiceCode(family, variant.code))
      );
      named.delete(null);
      return family.variants
        .filter((variant) => !later.includes(variant.code) && named.has(choiceCode(family, variant.code)))
        .map((variant) => variant.code);
    });
  return [...later, ...facings];
}

type Standing = "current" | "later" | "split";

function standing(later: readonly string[], family: Family): Standing {
  const codes = familyCodes(family);
  const held = codes.filter((code) => isWithheld(later, family.domain, code));
  if (held.length === 0) return "current";
  return held.length === codes.length ? "later" : "split";
}

// The states of a group that only withheld codes use.
function withheldStates(later: readonly string[], family: Family): Set<string> {
  const codes = familyCodes(family);
  const states = new Set<string>();
  for (const group of family.groups) {
    for (const state of group.states) {
      const using = codes.filter((code) => `-${code}-`.includes(`-${state}-`));
      if (using.length > 0 && using.every((code) => isWithheld(later, family.domain, code))) states.add(state);
    }
  }
  return states;
}

// A split family as one side shows it: only the variants, patterns, states
// and casts of that side, titled by the names of those variants alone.
function sideOf(later: readonly string[], family: Family, side: ReleaseSide): Family {
  const keep = (code: string): boolean => isWithheld(later, family.domain, code) === (side === "later");
  const gone = withheldStates(later, family);
  const shown = (state: string): boolean => gone.has(state) === (side === "later");
  const variants = family.variants.filter((variant) => keep(variant.code));
  const first = variants[0];
  const alike = first !== undefined && first.langKey !== null && variants.every((variant) => variant.langKey === first.langKey);
  const titled = alike ? first.name : sharedTitle(variants);
  const drawn = family.representative.includes("*") || variants.some((variant) => variant.code === family.representative);
  return {
    ...family,
    variants,
    name: titled ?? prettifyCode(family.code),
    unnamed: titled === null,
    representative: drawn ? family.representative : (first?.code ?? family.representative),
    patterns: family.patterns.filter(keep),
    groups: family.groups.map((group) => ({ ...group, states: group.states.filter(shown) })),
    descriptions: family.descriptions.filter((description) => shown(description.name)),
    molds: Object.fromEntries(Object.entries(family.molds).filter(([code]) => keep(code)))
  };
}

// Whether a later variant is named by no current variant: only then does a
// split family have a page of its own on the later side.
function namesNewState(current: Family, held: Family): boolean {
  const names = new Set(current.variants.map((variant) => variant.name));
  return held.variants.some((variant) => !names.has(variant.name));
}

// The codes of the recipe's own domain it makes, without the domain.
function ownOutputs(recipe: Recipe, domain: string): string[] {
  return recipe.outputCodes.filter((code) => code.startsWith(`${domain}:`)).map((code) => code.slice(domain.length + 1));
}

// For each ingredient of the recipe's own domain, the codes it may stand for.
function ownIngredients(recipe: Recipe, domain: string): string[][] {
  return recipe.ingredients.flatMap((ingredient) => {
    if (!ingredient.code.startsWith(`${domain}:`)) return [];
    const code = ingredient.code.slice(domain.length + 1);
    return [ingredient.allowedVariants.length > 0 ? ingredient.allowedVariants.map((state) => code.replace("*", state)) : [code]];
  });
}

// Whether a recipe makes or takes a withheld code.
function touchesWithheld(later: readonly string[], domain: string, recipe: Recipe): boolean {
  return (
    ownOutputs(recipe, domain).some((code) => isWithheld(later, domain, code)) ||
    ownIngredients(recipe, domain).some((codes) => codes.some((code) => isWithheld(later, domain, code)))
  );
}

// Whether a recipe cannot be made on the current side: every output withheld,
// or an ingredient that only withheld codes fill.
function unmakeable(later: readonly string[], domain: string, recipe: Recipe): boolean {
  const outputs = ownOutputs(recipe, domain);
  const allOut =
    outputs.length === recipe.outputCodes.length && outputs.length > 0 && outputs.every((code) => isWithheld(later, domain, code));
  return allOut || ownIngredients(recipe, domain).some((codes) => codes.every((code) => isWithheld(later, domain, code)));
}

/**
 * One side of a catalogue.
 *
 * The current side drops every family all of whose codes are withheld, strips the withheld
 * variants of a family withheld in part, and drops the recipes and construction stages that take or
 * make a withheld code. The later side keeps the withheld families, the withheld variants of a
 * split family that carries a name no current variant has, and the recipes and stages that
 * touch a withheld code.
 *
 * @param catalogue The whole catalogue of the mod.
 * @param withheld The withheld code wildcards, without the domain. An entry that is a variant's whole code
 *   also withholds the variants that differ from it only in orientation groups.
 * @param side The side to show.
 * @returns The side's catalogue; `held` lists the families the other side shows.
 */
export function splitCatalogue(catalogue: Catalogue, withheld: readonly string[], side: ReleaseSide): Catalogue {
  const domain = catalogue.domain;
  const later = withFacings(withheld, domain, catalogue.families);
  const families: Family[] = [];
  const held: Family[] = [];
  for (const family of catalogue.families) {
    const state = standing(later, family);
    if (state === "current") (side === "current" ? families : held).push(family);
    else if (state === "later") (side === "later" ? families : held).push(family);
    else {
      const current = sideOf(later, family, "current");
      const rest = sideOf(later, family, "later");
      if (side === "current") families.push(current);
      else if (namesNewState(current, rest)) families.push(rest);
      held.push(side === "current" ? rest : current);
    }
  }
  const stageHolds = (code: string): boolean =>
    code.startsWith(`${domain}:`) && isWithheld(later, domain, code.slice(domain.length + 1));
  const stageable = (family: Family): Family =>
    family.construction === null || side === "later"
      ? family
      : {
          ...family,
          construction: family.construction.filter(
            (stage) => !stage.stacks.some((stack) => stageHolds(stack.code))
          )
        };
  const recipes = catalogue.recipes.filter((recipe) =>
    side === "current" ? !unmakeable(later, domain, recipe) : touchesWithheld(later, domain, recipe)
  );
  return { ...catalogue, families: families.map(stageable), recipes, held, ...(side === "current" ? { later } : {}) };
}
