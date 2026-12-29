// How a block or item code becomes the name and the link a page shows: this
// key's own families first, then the game's lang entries, then the code
// prettified.
import {
  familyCodes,
  langLookup,
  prettifyCode,
  sharedBase,
  withoutSeparators,
  type Catalogue,
  type Family
} from "./catalogue.js";
import { matchesSelector } from "./selectors.js";
import type { Section } from "./sources.js";
import { STRINGS } from "./strings.js";

export { sharedBase } from "./catalogue.js";

// A page another key of the same run owns, as a link into it needs it.
export interface ForeignPage {
  family: Family;
  slug: string;
  title: string;
  // The whole route, since this key's own section and key never build it.
  route: string;
}

// The pages of the run by the domain of the blocks their key ships, one key
// per domain.
export type ForeignPages = ReadonlyMap<string, ForeignPage[]>;

// Where the note under a recipe's totals sends a reader: the page that
// explains the recipe-cost levels, and the words that link to it.
export interface CostLevelsLink {
  href: string;
  title: string;
}

// What the generator needs to name and link a code: the key's catalogue, the
// page slug and title of every family in it, the other keys of the run, the
// slug of the notation page a recipe's "any" points at (null for a key with
// no recipes) and where its cost levels are explained.
export interface RenderContext {
  section: Section;
  key: string;
  catalogue: Catalogue;
  slugs: Map<Family, string>;
  // The family's page title, which is its lang name until two pages of one
  // kind share it.
  titles: Map<Family, string>;
  foreign: ForeignPages;
  notationSlug: string | null;
  costLevels: CostLevelsLink | null;
  // The slug of the page being written, when one is: a page never links to
  // itself, so a name that resolves here reads as plain text.
  selfSlug?: string;
}

// The pages of another key a selector names, in the order that key holds
// them. Empty when the run builds no key of that domain, which leaves the
// code to be named as a vanilla or unpaged one or prettified. A key of the
// preview section also reads the other row of its own domain, the current
// side; a current key never reads the preview one.
export function foreignForSelector(context: RenderContext, selector: string): ForeignPage[] {
  const { domain } = domainOf(selector);
  const own = domain === context.catalogue.domain;
  if (own && context.section !== "preview") return [];
  const here = `/${context.section}/${context.key}/`;
  return (context.foreign.get(domain) ?? []).filter(
    (page) => (!own || !page.route.startsWith(here)) && matchesFamily(selector, page.family)
  );
}

// The title of a family's page.
export function titleOf(context: RenderContext, family: Family): string {
  return context.titles.get(family) ?? family.name;
}

const KINDS = [
  ["colour", new Set(["black", "blue", "brown", "clinker", "cream", "fire", "gray", "green", "orange", "red", "tan", "white", "yellow"])],
  ["wood", new Set(["acacia", "aged", "baldcypress", "birch", "ebony", "kapok", "larch", "maple", "oak", "pine", "purpleheart", "redwood", "walnut"])],
  ["metal", new Set(["brass", "bronze", "copper", "iron", "steel", "tin", "tinbronze", "zinc", "lead", "silver", "gold"])],
  ["tier", new Set(["tier0", "tier1", "tier2", "tier3", "tier4", "tier*"])]
] as const;

export type WordKind = (typeof KINDS)[number][0] | "variant";

// What the words that tell variants apart are: a colour, a wood, a metal or a tier when every word is one, else a
// variant.
export function wordKind(words: readonly string[]): WordKind {
  return KINDS.find(([, set]) => words.every((word) => (set as ReadonlySet<string>).has(word)))?.[0] ?? "variant";
}

// Whether a whole code is a choice of codes: `@(..)`, or `*:@(..)` with a `|` in it. A selector with a domain before
// its `@(`, or one branch after `*:`, is none.
export function isChoice(code: string): boolean {
  return /^(@\(|\*:@\(.*\|)/.test(code);
}

/**
 * The codes a choice stands for.
 *
 * @param code A code, with or without `@(a|b)` or `(a|b)` groups, nested or not.
 * @returns One code for each combination of branches, `.*` written `*`; the code itself where it has no group.
 */
export function choiceCodes(code: string): string[] {
  const group = /@?\(([^()]*)\)/.exec(code);
  if (group === null) return [code.replace(/\.\*/g, "*")];
  const head = code.slice(0, group.index);
  const tail = code.slice(group.index + group[0].length);
  return (group[1] as string).split("|").flatMap((branch) => choiceCodes(head + branch + tail));
}

// A code with every colour, wood, metal and tier word as `*`: codes of one shape are one thing in several looks.
function codeShape(code: string): string {
  const colon = code.indexOf(":");
  const words = code
    .slice(colon + 1)
    .split("-")
    .map((word) => (["colour", "wood", "metal", "tier"].includes(wordKind([word])) ? "*" : word));
  return code.slice(0, colon + 1) + words.join("-");
}

// The shapes of the codes a code stands for, the same for two codes that differ only in colour, wood, metal or tier.
export function choiceShape(code: string): string {
  return [...new Set(choiceCodes(code).map(codeShape))].sort().join("|");
}

/**
 * The name of a choice of codes.
 *
 * @param code The choice; a `*` domain is left to `nameOf`.
 * @param nameOf The name of one code.
 * @returns The distinct names joined with "or", each without its bracketed words; codes of one shape whose names
 *   differ also lose their colour and metal words, so "Black brick" and "Tan brick" read "Brick".
 */
export function choiceName(code: string, nameOf: (code: string) => string): string {
  const shapes = new Map<string, Set<string>>();
  for (const one of choiceCodes(code)) {
    const shape = codeShape(one);
    shapes.set(shape, (shapes.get(shape) ?? new Set()).add(nameOf(one)));
  }
  const names = [...shapes.values()].flatMap((alike) =>
    [...alike].map((name) => {
      const words = name
        .replace(/\([^)]*\)/g, " ")
        .split(/\s+/)
        .filter((word) => word !== "" && (alike.size < 2 || !["colour", "metal"].includes(wordKind([word.toLowerCase()]))));
      const plain = words.join(" ");
      return plain.charAt(0).toUpperCase() + plain.slice(1);
    })
  );
  return [...new Set(names)].join(" or ");
}

export function escapeHtml(text: string): string {
  return text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
}

// Whether a selector and a family name one block. A family whose variant
// group loads its states from the game's own properties carries a `*` inside
// its codes (`molten-canal-straight-*-ns`), there or in the patterns that
// cover the segment the codes leave out, so the family's own code is read as
// the selector when a concrete code is asked for.
// The answer is kept per family, whose codes must not change after the first question.
export function matchesFamily(selector: string, family: Family): boolean {
  let answers = familyAnswers.get(family);
  if (answers === undefined) familyAnswers.set(family, (answers = new Map<string, boolean>()));
  let answer = answers.get(selector);
  if (answer === undefined) answers.set(selector, (answer = namesFamily(selector, family)));
  return answer;
}

const familyAnswers = new WeakMap<Family, Map<string, boolean>>();

function namesFamily(selector: string, family: Family): boolean {
  return familyCodes(family).some(
    (code) =>
      matchesSelector(selector, `${family.domain}:${code}`) ||
      (code.includes("*") && matchesSelector(`${family.domain}:${code}`, selector))
  );
}

export interface Named {
  text: string;
  slug: string | null;
  // The whole route, set when the page belongs to another key of the run.
  route?: string;
  // Set when the text already names every allowed variant, so a caller does
  // not list them after it.
  namesVariants?: boolean;
}

const NAME_PREFIXES = ["block", "item"];

export function langName(source: Record<string, string>, code: string): string | null {
  for (const prefix of NAME_PREFIXES) {
    const hit = langLookup(source, prefix, code);
    if (hit !== null) return hit.value;
  }
  return null;
}

// The lang file a domain's names come from: this key's own, or the game's.
export function langFor(catalogue: Catalogue, domain: string): Record<string, string> {
  return domain === catalogue.domain ? catalogue.lang : catalogue.gameLang;
}

export function domainOf(code: string): { domain: string; bare: string } {
  const colon = code.indexOf(":");
  return colon >= 0
    ? { domain: code.slice(0, colon), bare: code.slice(colon + 1) }
    : { domain: "game", bare: code };
}

// At most this many lang entries answer one wildcard: enough to see whether
// the names share a base, without walking the whole game lang file.
const MAX_WILDCARD_NAMES = 8;

// Whether two dash-separated codes can name one block: each position agrees or
// has a `*` on a side, and a trailing `*` stands for every position after it.
function codesOverlap(a: string, b: string): boolean {
  const left = a.split("-");
  const right = b.split("-");
  for (let at = 0; at < Math.max(left.length, right.length); at++) {
    const x = left[at];
    const y = right[at];
    if (x === "*" && at === left.length - 1) return true;
    if (y === "*" && at === right.length - 1) return true;
    if (x === undefined || y === undefined) return false;
    if (x !== "*" && y !== "*" && x !== y) return false;
  }
  return true;
}

// The names a wildcard code stands for in a lang file, in file order. A lang
// key that is itself a wildcard names the codes it overlaps, not one code.
const wildcardHits = new WeakMap<Record<string, string>, Map<string, string[]>>();

function wildcardNames(source: Record<string, string>, bare: string): string[] {
  let hits = wildcardHits.get(source);
  if (hits === undefined) wildcardHits.set(source, (hits = new Map<string, string[]>()));
  let names = hits.get(bare);
  if (names === undefined) hits.set(bare, (names = findWildcardNames(source, bare)));
  return names;
}

function findWildcardNames(source: Record<string, string>, bare: string): string[] {
  const names: string[] = [];
  for (const [key, value] of Object.entries(source)) {
    const prefix = key.startsWith("block-") ? "block-" : key.startsWith("item-") ? "item-" : null;
    if (prefix === null) continue;
    const code = key.slice(prefix.length);
    if (code.includes("*") ? !codesOverlap(bare, code) : !matchesSelector(bare, code)) continue;
    if (!names.includes(value)) names.push(value);
    if (names.length >= MAX_WILDCARD_NAMES) break;
  }
  return names;
}

// The words `full` keeps once `base` is struck from its start or its end, a
// wrapping pair of brackets or a separator word with it: "Refractory bricks
// (Tier 1)" beside the base "Refractory bricks" reads as "Tier 1", "Ratchet
// Brace - Iron" beside "Ratchet Brace" as "Iron". Null when nothing is left, or
// when the base is not at either end.
function withoutBase(full: string, base: string): string | null {
  const words = full.trim().split(/\s+/);
  const baseWords = base.trim().split(/\s+/);
  const same = (a: string[], b: string[]): boolean =>
    a.length === b.length && a.every((word, index) => word.toLowerCase() === (b[index] ?? "").toLowerCase());
  if (baseWords.length >= words.length) return null;

  let rest: string[] | null = null;
  if (same(words.slice(0, baseWords.length), baseWords)) rest = words.slice(baseWords.length);
  else if (same(words.slice(words.length - baseWords.length), baseWords)) {
    rest = words.slice(0, words.length - baseWords.length);
  }
  if (rest === null) return null;
  rest = withoutSeparators(rest);
  if (rest.length === 0) return null;

  const text = rest.join(" ");
  const inner = /^\((.*)\)$/.exec(text);
  const kept = (inner?.[1] ?? text).trim();
  return kept === "" ? null : kept;
}

// The variants of `code` as a reader meets them: each one's own lang name
// with `base`, the name the cell already shows, struck out of it. A lang that
// names the family and not the metal gives every variant the one name, which
// tells a reader nothing, so the code's own segment stands in for it.
export function variantLabels(
  context: RenderContext,
  code: string,
  variants: string[],
  base: string
): string[] {
  const { domain, bare } = domainOf(code);
  const source = langFor(context.catalogue, domain);
  return variants.map((variant) => {
    const full = bare.includes("*") ? langName(source, bare.replace("*", variant)) : null;
    if (full === null) return prettifyCode(variant);
    return withoutBase(full, base) ?? prettifyCode(variant);
  });
}

// Every code a wildcard stands for in a lang file, in file order, cached per
// file: a build asks the game's own lang the same few wildcards once per
// recipe cell.
const wildcardCodes = new WeakMap<Record<string, string>, Map<string, string[]>>();

function codesFor(source: Record<string, string>, bare: string): string[] {
  let cache = wildcardCodes.get(source);
  if (cache === undefined) {
    cache = new Map<string, string[]>();
    wildcardCodes.set(source, cache);
  }
  const seen = cache.get(bare);
  if (seen !== undefined) return seen;

  const codes: string[] = [];
  for (const key of Object.keys(source)) {
    const prefix = key.startsWith("block-") ? "block-" : key.startsWith("item-") ? "item-" : null;
    if (prefix === null) continue;
    const code = key.slice(prefix.length);
    if (code.includes("*") ? !codesOverlap(bare, code) : !matchesSelector(bare, code)) continue;
    codes.push(code);
  }
  cache.set(bare, codes);
  return codes;
}

// Whether a recipe's allowed variants are every variant the family has, so
// the cell reads "any" however few of them there are. This key's own family
// answers from the catalogue, a vanilla one from the codes its lang names.
export function coversFamily(context: RenderContext, code: string, variants: string[]): boolean {
  if (variants.length === 0 || !code.includes("*")) return false;
  const { domain, bare } = domainOf(code);
  const filled = new Set(variants.map((variant) => bare.replace("*", variant)));
  const family =
    domain === context.catalogue.domain
      ? context.catalogue.families.find((entry) => matchesFamily(code, entry))
      : undefined;
  const whole =
    family !== undefined
      ? family.variants.map((variant) => variant.code)
      : codesFor(langFor(context.catalogue, domain), bare);
  return whole.length > 0 && whole.every((entry) => filled.has(entry));
}

// A family as a cell names it: its page title, or, where the code names one
// concrete variant of several and the lang gives that variant a name of its
// own, that name, still linked to the family's page.
function namedFamily(context: RenderContext, family: Family, bare: string): Named {
  const slug = context.slugs.get(family) ?? null;
  const title = titleOf(context, family);
  if (bare.includes("*") || family.variants.length < 2) return { text: title, slug };
  const own = langName(context.catalogue.lang, bare);
  return { text: own !== null && own !== family.name ? own : title, slug };
}

// The family a code belongs to, never the one variant it names: what a cell
// says when it stands for the whole family ("any Pattern").
export function familyNameForCode(context: RenderContext, code: string): Named {
  const { domain } = domainOf(code);
  if (domain === context.catalogue.domain) {
    const family = context.catalogue.families.find((entry) => matchesFamily(code, entry));
    if (family !== undefined) {
      return { text: titleOf(context, family), slug: context.slugs.get(family) ?? null };
    }
  }
  return nameForCode(context, code);
}

// A choice as one name, linked where every code of it is named alike by one page.
function namedChoice(context: RenderContext, code: string): Named {
  const found = new Map<string, Named>();
  const text = choiceName(code, (one) => {
    const named = nameForCode(context, one.replace(/^\*:/, `${context.catalogue.domain}:`));
    found.set(`${named.route ?? ""}|${named.slug ?? ""}`, named);
    return named.text;
  });
  const [first] = [...found.values()];
  const linked = found.size === 1 && !text.includes(" or ") ? first : undefined;
  return { text, slug: linked?.slug ?? null, ...(linked?.route === undefined ? {} : { route: linked.route }) };
}

const patchedGameLangs = new WeakMap<Record<string, string>, Record<string, string>>();

// The entries of a mod's lang that name vanilla codes its patches add
// (`game:item-...`), keyed as the game's own lang is.
function patchedGameLang(lang: Record<string, string>): Record<string, string> {
  let names = patchedGameLangs.get(lang);
  if (names === undefined) {
    names = {};
    for (const [key, value] of Object.entries(lang)) {
      if (key.startsWith("game:")) names[key.slice("game:".length)] = value;
    }
    patchedGameLangs.set(lang, names);
  }
  return names;
}

// A full `domain:code` as a name: this key's family when it owns the code,
// else the game's own lang entry, else the mod lang's `game:` entry, else the base the codes a wildcard stands
// for share, else the code prettified. `allowedVariants` are a recipe
// ingredient's, filled into the code's first `*`.
export function nameForCode(
  context: RenderContext,
  code: string,
  allowedVariants: string[] = []
): Named {
  const { catalogue } = context;
  if (isChoice(code)) return namedChoice(context, code);
  const { domain, bare } = domainOf(code);

  if (domain === catalogue.domain) {
    const family = catalogue.families.find((entry) => matchesFamily(code, entry));
    // The pool block stands for its metal wherever a recipe pours or taps it.
    const metal = bare.startsWith("hearthmetal-") ? catalogue.lang[`metal-${bare.slice("hearthmetal-".length)}`] : undefined;
    if (metal !== undefined) {
      const text = STRINGS.part.liquidMetal.replace("{metal}", metal.toLowerCase());
      return { text, slug: family === undefined ? null : (context.slugs.get(family) ?? null) };
    }
    if (family !== undefined) return namedFamily(context, family, bare);
  }

  const other = foreignForSelector(context, code)[0];
  if (other !== undefined) return { text: other.title, slug: other.slug, route: other.route };

  const source = langFor(catalogue, domain);
  const generic = langName(source, bare) ?? (domain === "game" ? langName(patchedGameLang(catalogue.lang), bare) : null);
  if (generic !== null) return { text: generic, slug: null };

  if (bare.includes("*") && allowedVariants.length > 0) {
    const filled = allowedVariants.map((variant) => langName(source, bare.replace("*", variant)));
    const named = filled.filter((name): name is string => name !== null);
    const distinct = [...new Set(named)];
    if (named.length === filled.length && distinct.length === 1 && distinct[0] !== undefined) {
      return { text: distinct[0], slug: null };
    }
    if (named.length === filled.length && distinct.length > 1) {
      const base = sharedBase(distinct);
      if (base !== null) return { text: base, slug: null };
      return { text: distinct.join(" or "), slug: null, namesVariants: true };
    }
  }

  let variantsNamed = false;
  if (bare.includes("*")) {
    const names = wildcardNames(source, bare);
    const base = names.length === 1 ? names[0] : sharedBase(names);
    if (base !== undefined && base !== null) return { text: base, slug: null };
    variantsNamed = names.length > 0;
  }
  const text = prettifyCode(bare.replace(/-?\*/g, ""));
  if (domain === "game" && !variantsNamed && Object.keys(catalogue.gameLang).length > 0) prettifiedGameNames.add(`${code} shows as "${text}" on ${context.selfSlug ?? "a page"}`);
  return { text, slug: null };
}

const prettifiedGameNames = new Set<string>();

// The vanilla codes named from their spelling while the game lang was loaded, which names every vanilla block and
// item: each is a code the lang does not know. Empties the record.
export function takePrettifiedGameNames(): string[] {
  const taken = [...prettifiedGameNames];
  prettifiedGameNames.clear();
  return taken;
}

export function route(section: Section, key: string, slug: string): string {
  return `/${section}/${key}/${slug}/`;
}

// A name as the page shows it: a link where a page answers it, and plain text
// where that page is the one being written, since a page never links itself.
export function link(context: RenderContext, named: Named): string {
  const text = escapeHtml(named.text);
  if (named.route === undefined && named.slug !== null && named.slug === context.selfSlug) return text;
  const href = named.route ?? (named.slug === null ? null : route(context.section, context.key, named.slug));
  return href === null ? text : `<a href="${href}">${text}</a>`;
}
