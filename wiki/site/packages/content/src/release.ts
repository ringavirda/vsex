// What a release withholds. A mod ships more than it registers: its
// `releases.json` lists the code wildcards of the withheld part, and the
// catalogue the wiki reads leaves that part out.
import { readFile } from "node:fs/promises";
import { choiceCode, familyCodes, prettifyCode, sharedTitle, type Catalogue, type Family, type Recipe } from "./catalogue.js";
import { matchesSelector } from "./selectors.js";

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

type Standing = "released" | "withheld" | "split";

function standing(later: readonly string[], family: Family): Standing {
  const codes = familyCodes(family);
  const held = codes.filter((code) => isWithheld(later, family.domain, code));
  if (held.length === 0) return "released";
  return held.length === codes.length ? "withheld" : "split";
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

// The released part of a split family: only the variants, patterns, states
// and casts that are not withheld, titled by the names of those variants alone.
function releasedPart(later: readonly string[], family: Family): Family {
  const keep = (code: string): boolean => !isWithheld(later, family.domain, code);
  const gone = withheldStates(later, family);
  const shown = (state: string): boolean => !gone.has(state);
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

// Whether a recipe cannot be made in the release: every output withheld,
// or an ingredient that only withheld codes fill.
function unmakeable(later: readonly string[], domain: string, recipe: Recipe): boolean {
  const outputs = ownOutputs(recipe, domain);
  const allOut =
    outputs.length === recipe.outputCodes.length && outputs.length > 0 && outputs.every((code) => isWithheld(later, domain, code));
  return allOut || ownIngredients(recipe, domain).some((codes) => codes.every((code) => isWithheld(later, domain, code)));
}

/**
 * The catalogue of what a release registers: without the families all of whose codes are withheld, the
 * withheld variants of a family withheld in part, and the recipes and construction stages that take or
 * make a withheld code.
 *
 * @param catalogue The whole catalogue of the mod.
 * @param withheld The withheld code wildcards, without the domain. An entry that is a variant's whole code
 *   also withholds the variants that differ from it only in orientation groups.
 * @returns The released catalogue; `later` holds the wildcards with those variants added, `held` the families
 *   withheld whole or in part.
 */
export function releasedCatalogue(catalogue: Catalogue, withheld: readonly string[]): Catalogue {
  const domain = catalogue.domain;
  const later = withFacings(withheld, domain, catalogue.families);
  const families: Family[] = [];
  const held: Family[] = [];
  for (const family of catalogue.families) {
    const state = standing(later, family);
    if (state !== "released") held.push(family);
    if (state !== "withheld") families.push(state === "split" ? releasedPart(later, family) : family);
  }
  const stageHolds = (code: string): boolean =>
    code.startsWith(`${domain}:`) && isWithheld(later, domain, code.slice(domain.length + 1));
  const stageable = (family: Family): Family =>
    family.construction === null
      ? family
      : {
          ...family,
          construction: family.construction.filter(
            (stage) => !stage.stacks.some((stack) => stageHolds(stack.code))
          )
        };
  const recipes = catalogue.recipes.filter((recipe) => !unmakeable(later, domain, recipe));
  return { ...catalogue, families: families.map(stageable), recipes, later, held };
}
