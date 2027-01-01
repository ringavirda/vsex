// Reads a mod's asset tree - blocktypes, itemtypes and recipes - into the
// families, structures and recipes the page generator turns into pages. The
// game's JSON is lenient (comments, unquoted keys, trailing commas), so every
// file goes through JSON5.
import { existsSync } from "node:fs";
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import JSON5 from "json5";
import { readReleases, releasedCatalogue } from "./release.js";
import { isEmptySpace, matchesSelector } from "./selectors.js";
import type { ResolvedSource } from "./sources.js";

export type FamilyKind = "block" | "item";

export interface Variant {
  code: string;
  name: string;
  // The lang key the name came from, or null when the code stood in for it.
  langKey: string | null;
}

export interface Cell {
  x: number;
  y: number;
  z: number;
}

export interface StructureCell extends Cell {
  // The `blockNumbers` entry this cell is filled from.
  w: number;
}

export interface Structure {
  // Selector to the cell number that stands for it.
  blockNumbers: Record<string, number>;
  offsets: StructureCell[];
  // Selector to the dash-separated segments of its code that name a facing.
  facings: Record<string, number[]>;
  // Face letter to the cells that carry a connector on it.
  connectors: Record<string, Cell[]>;
  // Whether the blocktype records how its cells are turned, through
  // `multiblockFacings` or `multiblockRoles`. A layout without either is
  // drawn in default orientations.
  hasFacingData: boolean;
}

// What one variant of a mold family (a casting pattern) pours: the cell size
// its shape takes and the item or block its cavity fills, read off a casting
// job that names the variant as its tool.
export interface MoldSpec {
  size: "cell" | "longcell";
  output: { kind: "item" | "block"; code: string; quantity: number };
}

// One material a construction stage takes, as the stage's `requireStacks`
// entry holds it: the code with its `{name}` placeholders already filled.
export interface ConstructionStack {
  type: string;
  code: string;
  allowedVariants: string[];
  quantity: number;
}

// One stage of a right-click construction. A stage that takes no materials
// rises with the block itself.
export interface ConstructionStage {
  stacks: ConstructionStack[];
  // The code of the tool the stage asks for, `*` for its variants; absent when the stage names none.
  tool?: string;
  // Set on a stage the block is finished without.
  optional?: boolean;
}

// One `variantgroups` entry of a definition file, as the card and the page
// titles read it.
export interface VariantGroup {
  // The group's own code, or null for a group that names none.
  code: string | null;
  // The states the group stands for, one `*` for a group the game's own
  // properties fill.
  states: string[];
  // Set on a group whose states are the way a block is turned as it is
  // placed, rather than a choice a player makes in the crafting grid.
  orientation: boolean;
}

// One named state of a family and the description it carries, for a family
// whose variants describe themselves differently.
export interface VariantDescription {
  name: string;
  text: string;
}

export interface Family {
  kind: FamilyKind;
  domain: string;
  // The path under `blocktypes/` or `itemtypes/` without `.json`, always with
  // forward slashes: the page's slug tail.
  relPath: string;
  file: string;
  code: string;
  variants: Variant[];
  // The `variantgroups` of the definition file, in declaration order.
  groups: VariantGroup[];
  // The codes the family covers that its variants do not spell out, one `*`
  // per group whose states the game holds and which names no code. Empty
  // where the variants already cover everything.
  patterns: string[];
  name: string;
  // Set when the file's own lang names no family and no run of words its
  // variants share does either: the title is the code, which a writer settles
  // with a `title:` in the page's hand-written body.
  unnamed: boolean;
  description: string | null;
  // One line per named state, for a family whose variants carry different
  // descriptions. Empty when they share one, which `description` holds.
  descriptions: VariantDescription[];
  // The `blockhelp-` lines whose key names one of this family's codes, in lang
  // file order; empty on an item, which the game draws no block help for. A
  // body's own `hints:` adds the keys no code names.
  hints: string[];
  stackSize: number | null;
  material: string | null;
  miningTier: number | null;
  // An item's own numbers, null on a block and on an item that declares none.
  durability: number | null;
  toolTier: number | null;
  attackPower: number | null;
  // How fast the tool works each block material, in the itemtype's own order.
  miningSpeed: { material: string; speed: number }[];
  // The cells the block claims around itself, plain and per type
  // (`attributesByType.<wildcard>.fillerOffsets`). A block with fillers and
  // no structure table of its own is a megablock.
  fillerOffsets: Cell[];
  fillerOffsetsByType: Record<string, Cell[]>;
  // What a variant casts, from the mod's casting jobs, keyed by the variant's
  // code. Empty on a family that casts nothing.
  molds: Record<string, MoldSpec>;
  // The cells of each layout file the block is laid by (`layout`, plain or per type), turned so that x runs
  // across a block facing north or south; null for a layout with no readable file. Empty for a block laid by none.
  layouts: (Cell[] | null)[];
  // Set on a blocktype that carries `attributes.multiblockStructure`; that
  // family owns a structure page beside its block page.
  structure: Structure | null;
  // The cell a machine keeps for the sub-machine it drives, or null for a
  // block that drives none.
  submachineOffset: Cell | null;
  // The one variant code a render draws the family by, `north` for an
  // oriented family. Carries a `*` where the game's own properties hold the
  // states and no facing is named.
  representative: string;
  // Set when the family turns with the player. The shape tool picks the
  // facing of such a family, so a render asks for no variant of it.
  oriented: boolean;
  // The stages of the `ExRightClickConstructable` behaviour, in build order,
  // or null on a block that is not raised in place.
  construction: ConstructionStage[] | null;
  // Whether the definition lists the thing in the creative inventory, which any item a player can hold does.
  inCreative: boolean;
}

export type RecipeKind = "grid" | "smithing" | "clayforming" | "knapping" | "barrel" | "alloy";

const RECIPE_KINDS: RecipeKind[] = ["grid", "smithing", "clayforming", "knapping", "barrel", "alloy"];

export interface RecipeIngredient {
  // The grid pattern symbol, or null outside a grid recipe.
  symbol: string | null;
  type: string;
  code: string;
  // The placeholder name the output's `{name}` substitutes this ingredient's
  // chosen variant into.
  variantName: string | null;
  allowedVariants: string[];
  quantity: number;
  litres: number | null;
  isTool: boolean;
  // An alloy's share of the melt, as percentages.
  minRatio: number | null;
  maxRatio: number | null;
}

export interface Recipe {
  kind: RecipeKind;
  file: string;
  // The recipe's caption, or null when it declares none.
  name: string | null;
  ingredients: RecipeIngredient[];
  // The grid rows, one string per row, `_` for an empty cell.
  pattern: string[] | null;
  width: number | null;
  height: number | null;
  outputType: string;
  outputCode: string;
  // Every code the output stands for once its `{name}` placeholders are
  // filled from the ingredients' allowed variants.
  outputCodes: string[];
  outputQuantity: number;
  // A barrel recipe's sealing time, in hours, or null when it is instant.
  sealHours: number | null;
}

export interface Catalogue {
  key: string;
  domain: string;
  families: Family[];
  recipes: Recipe[];
  lang: Record<string, string>;
  gameLang: Record<string, string>;
  // The withheld code wildcards, without the domain; absent on a mod that withholds nothing.
  later?: readonly string[];
  // The families withheld whole or in part, as the mod ships them; absent on a mod that withholds nothing.
  held?: Family[];
}

function escapeRegex(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

// A lang key's `*` wildcards as a full-match regex over the code.
function langPattern(tail: string): RegExp {
  return new RegExp(`^${escapeRegex(tail).replace(/\\\*/g, ".*")}$`);
}

export interface LangHit {
  key: string;
  value: string;
}

const langHits = new WeakMap<Record<string, string>, Map<string, LangHit | null>>();

// The game's lookup: the exact `<prefix>-<code>` key, else the first key of
// that prefix whose `*` wildcards match the code, in file order. Null when
// neither answers. Answers are kept per lang object, which must not change
// after its first lookup.
export function langLookup(
  lang: Record<string, string>,
  prefix: string,
  code: string
): LangHit | null {
  let hits = langHits.get(lang);
  if (hits === undefined) langHits.set(lang, (hits = new Map<string, LangHit | null>()));
  const key = `${prefix}-${code}`;
  let hit = hits.get(key);
  if (hit === undefined) hits.set(key, (hit = findLang(lang, prefix, code)));
  return hit;
}

function findLang(lang: Record<string, string>, prefix: string, code: string): LangHit | null {
  const exact = lang[`${prefix}-${code}`];
  if (exact !== undefined) return { key: `${prefix}-${code}`, value: exact };
  const head = `${prefix}-`;
  for (const [key, value] of Object.entries(lang)) {
    if (!key.startsWith(head)) continue;
    const tail = key.slice(head.length);
    if (!tail.includes("*")) continue;
    if (langPattern(tail).test(code)) return { key, value };
  }
  return null;
}

// A code with no lang entry, as a name: the dashes become spaces and the
// first letter is capitalised.
export function prettifyCode(code: string): string {
  const words = code.replace(/[-/]/g, " ").trim();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

// Words the shared run keeps only while its brackets stay balanced:
// "Refractory brick (Tier 1)" and "(Tier 2)" share "Refractory brick", not
// the dangling "Refractory brick (Tier".
function balanced(words: string[], fromEnd: boolean): string[] {
  const kept = [...words];
  const opens = (text: string): number => (text.match(/\(/g) ?? []).length - (text.match(/\)/g) ?? []).length;
  while (kept.length > 0 && opens(kept.join(" ")) !== 0) {
    if (fromEnd) kept.shift();
    else kept.pop();
  }
  return kept;
}

// A word with no letter or digit in it: the "-" of "Ratchet Brace - Iron".
const SEPARATOR = /^[^\p{L}\p{N}]+$/u;

// `words` with every separator word at either end struck off.
export function withoutSeparators(words: string[]): string[] {
  let start = 0;
  let end = words.length;
  while (start < end && SEPARATOR.test(words[start] ?? "")) start++;
  while (end > start && SEPARATOR.test(words[end - 1] ?? "")) end--;
  return words.slice(start, end);
}

// The run of whole words several names share at one end, capitalised, with no
// separator left dangling: "Ratchet Brace - Iron" and "Ratchet Brace - Steel"
// share "Ratchet Brace".
// `whole` allows the run to be the whole of one of the names, which is what a
// family's title wants ("Flywheel" beside "Large Flywheel") and what a recipe
// cell's base does not.
function sharedRun(names: string[], whole: boolean): string | null {
  const words = names.map((name) => name.trim().split(/\s+/));
  const first = words[0];
  if (first === undefined || words.length < 2) return null;

  const same = (a: string | undefined, b: string | undefined): boolean =>
    a !== undefined && b !== undefined && a.toLowerCase() === b.toLowerCase();
  let suffix = 0;
  while (
    suffix < first.length &&
    words.every((other) => same(other[other.length - 1 - suffix], first[first.length - 1 - suffix]))
  ) {
    suffix++;
  }
  let prefix = 0;
  while (prefix < first.length && words.every((other) => same(other[prefix], first[prefix]))) prefix++;

  const fromEnd = suffix >= prefix;
  const shared = fromEnd ? first.slice(first.length - suffix) : first.slice(0, prefix);
  const run = withoutSeparators(balanced(shared, fromEnd));
  if (run.length === 0) return null;
  if (!whole && words.some((other) => other.length === run.length)) return null;
  const text = run.join(" ").replace(/[,;:]+$/, "");
  return text.charAt(0).toUpperCase() + text.slice(1);
}

// The word run several names share, capitalised: "Iron plate" and "Steel
// plate" share "Plate", "Fire clay bricks" and "Blue clay bricks" share "Clay
// bricks". Null when the names share no whole word at either end, or when the
// run is the whole of one of them.
export function sharedBase(names: string[]): string | null {
  return sharedRun(names, false);
}

// The words a family's variant names share, as the family's own title: "Iron
// Large Gear" and "Steel Large Gear" leave "Large Gear".
export function sharedWords(names: string[]): string | null {
  return sharedRun(names, true);
}

interface RawVariantGroup {
  code?: unknown;
  states?: unknown;
  loadFromProperties?: unknown;
  skipVariants?: unknown;
  allowedVariants?: unknown;
}

function asStrings(value: unknown): string[] {
  return Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === "string") : [];
}

// The codes a definition file stands for: its `code` followed by one segment
// per variant group, in group order. A group's segment is its `states`; a
// group that loads its states from the game's own properties contributes a
// `*`, since that file is not part of this workspace, and one that names no
// code at all contributes nothing. `skipVariants` and `allowedVariants`
// filter a group's states by name and the whole codes by selector, wherever
// they are declared.
export function expandVariants(raw: Record<string, unknown>): string[] {
  const base = typeof raw["code"] === "string" ? raw["code"] : "";
  let codes = [base];

  for (const group of variantGroups(raw)) {
    let states = groupStates(group);
    if (states.length === 0) {
      if (group.loadFromProperties === undefined || typeof group.code !== "string") continue;
      states = ["*"];
    }
    codes = codes.flatMap((code) => states.map((state) => `${code}-${state}`));
  }

  return keepAllowed(raw, codes);
}

// The codes a definition file covers, as a selector matches them: every
// variant group contributes a segment, a group the game's own properties fill
// contributing a `*` whether or not it names a code, since the game's own
// expansion carries one there. The game ships `slagpathstairs-up-north-free`,
// which a recipe names and the enumerated `slagpathstairs-up-free` does not
// cover. Empty where the patterns say no more than the codes.
export function variantPatterns(raw: Record<string, unknown>, codes: string[]): string[] {
  const base = typeof raw["code"] === "string" ? raw["code"] : "";
  let patterns = [base];

  for (const group of variantGroups(raw)) {
    const states = groupStates(group);
    if (states.length > 0) {
      patterns = patterns.flatMap((code) => states.map((state) => `${code}-${state}`));
      continue;
    }
    if (typeof group.loadFromProperties !== "string") continue;
    patterns = patterns.map((code) => `${code}-*`);
  }

  const kept = keepAllowed(raw, patterns);
  const same = kept.length === codes.length && kept.every((code, at) => code === codes[at]);
  return same ? [] : kept;
}

// Every code a family answers to: the variants it enumerates and the patterns
// that cover the segments it cannot name.
export function familyCodes(family: Family): string[] {
  const codes = family.variants.map((variant) => variant.code);
  return family.patterns.length === 0 ? codes : [...codes, ...family.patterns];
}

// A variant code with the segments its orientation groups fill struck out:
// "pipe-bend-nw-iron" leaves "pipe-bend-iron", so twelve facings of one metal
// are one entry. Null when the code does not line up with the file's own
// groups, which leaves the codes as the family declares them.
export function choiceCode(family: Family, code: string): string | null {
  if (!code.startsWith(family.code)) return null;
  const tail = code.slice(family.code.length).replace(/^-/, "");
  const segments = tail === "" ? [] : tail.split("-");
  const groups = family.groups.filter((group) => group.states.length > 0);
  if (segments.length !== groups.length) return null;

  const kept: string[] = [];
  for (const [at, group] of groups.entries()) {
    const segment = segments[at] ?? "";
    if (!group.states.includes("*") && !group.states.includes(segment)) return null;
    if (!group.orientation) kept.push(segment);
  }
  return [family.code, ...kept].join("-");
}

function variantGroups(raw: Record<string, unknown>): RawVariantGroup[] {
  return Array.isArray(raw["variantgroups"]) ? (raw["variantgroups"] as RawVariantGroup[]) : [];
}

// One group's states, its own `allowedVariants` and `skipVariants` applied.
function groupStates(group: RawVariantGroup): string[] {
  let states = asStrings(group.states);
  const allowedStates = asStrings(group.allowedVariants);
  const skippedStates = asStrings(group.skipVariants);
  if (allowedStates.length > 0) states = states.filter((state) => allowedStates.includes(state));
  if (skippedStates.length > 0) states = states.filter((state) => !skippedStates.includes(state));
  return states;
}

// The codes the file's own `allowedVariants` and `skipVariants` selectors let
// through.
function keepAllowed(raw: Record<string, unknown>, codes: string[]): string[] {
  const allowed = asStrings(raw["allowedVariants"]);
  const skipped = asStrings(raw["skipVariants"]);
  const kept = allowed.length > 0
    ? codes.filter((code) => allowed.some((selector) => matchesSelector(selector, code)))
    : codes;
  return kept.filter((code) => !skipped.some((selector) => matchesSelector(selector, code)));
}

const ORIENTATION = /horizontalorientation/i;

// The states a group takes when its values are facings a block is turned to
// at placement rather than a choice a player makes.
const FACING_STATES = new Set([
  "north", "east", "south", "west", "up", "down",
  "n", "e", "s", "w", "u", "d",
  "ns", "sn", "we", "ew", "nw", "wn", "ne", "en", "sw", "ws", "se", "es",
  "ud", "du", "un", "us", "uw", "ue", "dn", "ds", "dw", "de"
]);

// A group code the mods give the way a block is turned. The states of such a
// group are facings whatever words they are spelled with.
const ORIENTATION_CODES = new Set(["orientation", "side", "facing", "rotation"]);

// The variant groups of a definition file, each with the states it stands for
// and whether those states are placement facings.
export function variantGroupsOf(raw: Record<string, unknown>): VariantGroup[] {
  return variantGroups(raw).map((group) => {
    const code = typeof group.code === "string" ? group.code : null;
    const declared = groupStates(group);
    const loaded = typeof group.loadFromProperties === "string" ? group.loadFromProperties : null;
    const states = declared.length > 0 ? declared : loaded !== null ? ["*"] : [];
    const orientation =
      (loaded !== null && ORIENTATION.test(loaded)) ||
      (code !== null && ORIENTATION_CODES.has(code.toLowerCase())) ||
      (declared.length > 0 && declared.every((state) => FACING_STATES.has(state)));
    return { code, states, orientation };
  });
}

// The one code a family is drawn by: each variant group's `north` state when
// it has one, else its first state, `north` for a group that takes the game's
// own horizontal orientations, and a `*` for one whose states the game holds
// and that names no facing. Every group contributes a segment, including a
// group with no `code` of its own, since the game's expanded codes carry one
// there. Falls back to the first expanded code when the file's own selectors
// exclude the candidate; a code carrying a `*` is a pattern, not a variant
// the shape tool answers to.
export function representativeVariant(raw: Record<string, unknown>): string {
  const base = typeof raw["code"] === "string" ? raw["code"] : "";
  let code = base;

  for (const group of variantGroups(raw)) {
    const states = groupStates(group);
    if (states.length > 0) {
      code = `${code}-${states.includes("north") ? "north" : states[0]}`;
      continue;
    }
    if (typeof group.loadFromProperties !== "string") continue;
    code = `${code}-${ORIENTATION.test(group.loadFromProperties) ? "north" : "*"}`;
  }

  if (keepAllowed(raw, [code]).length > 0) return code;
  return expandVariants(raw)[0] ?? base;
}

// Whether the family turns with the player: a variant group that takes the
// game's horizontal orientations, or one whose own states name a facing. The
// facing of such a family is the picture's to choose, not the wiki's.
export function isOriented(raw: Record<string, unknown>): boolean {
  return variantGroups(raw).some((group) => {
    if (typeof group.loadFromProperties === "string" && ORIENTATION.test(group.loadFromProperties)) return true;
    const states = groupStates(group);
    return states.includes("north") || states.includes("n");
  });
}

function cellsOf(value: unknown): Cell[] {
  if (!Array.isArray(value)) return [];
  const cells: Cell[] = [];
  for (const entry of value) {
    if (entry === null || typeof entry !== "object") continue;
    const cell = entry as Record<string, unknown>;
    if (typeof cell["x"] !== "number" || typeof cell["y"] !== "number" || typeof cell["z"] !== "number") {
      continue;
    }
    cells.push({ x: cell["x"], y: cell["y"], z: cell["z"] });
  }
  return cells;
}

function structureOf(raw: Record<string, unknown>): Structure | null {
  const attributes = (raw["attributes"] ?? {}) as Record<string, unknown>;
  const declared = attributes["multiblockStructure"];
  if (declared === null || typeof declared !== "object") return null;
  const structure = declared as Record<string, unknown>;

  const blockNumbers: Record<string, number> = {};
  const numbers = (structure["blockNumbers"] ?? {}) as Record<string, unknown>;
  for (const [selector, number] of Object.entries(numbers)) {
    if (typeof number === "number") blockNumbers[selector] = number;
  }

  const offsets: StructureCell[] = [];
  for (const entry of Array.isArray(structure["offsets"]) ? structure["offsets"] : []) {
    if (entry === null || typeof entry !== "object") continue;
    const cell = entry as Record<string, unknown>;
    if (typeof cell["x"] !== "number" || typeof cell["y"] !== "number") continue;
    if (typeof cell["z"] !== "number" || typeof cell["w"] !== "number") continue;
    offsets.push({ x: cell["x"], y: cell["y"], z: cell["z"], w: cell["w"] });
  }

  const facings: Record<string, number[]> = {};
  const rawFacings = (attributes["multiblockFacings"] ?? {}) as Record<string, unknown>;
  for (const [selector, segments] of Object.entries(rawFacings)) {
    if (!Array.isArray(segments)) continue;
    facings[selector] = segments.filter((segment): segment is number => typeof segment === "number");
  }

  const connectors: Record<string, Cell[]> = {};
  const rawConnectors = (attributes["multiblockConnectors"] ?? {}) as Record<string, unknown>;
  for (const [face, cells] of Object.entries(rawConnectors)) {
    const parsed = cellsOf(cells);
    if (parsed.length > 0) connectors[face] = parsed;
  }

  const roles = attributes["multiblockRoles"];
  const hasFacingData =
    Object.keys(facings).length > 0 ||
    (roles !== null && typeof roles === "object" && Object.keys(roles).length > 0);

  return { blockNumbers, offsets, facings, connectors, hasFacingData };
}

// The filler cells a block claims, declared for every variant and per type.
function fillersOf(raw: Record<string, unknown>): { plain: Cell[]; byType: Record<string, Cell[]> } {
  const attributes = (raw["attributes"] ?? {}) as Record<string, unknown>;
  const byType: Record<string, Cell[]> = {};
  const declared = (raw["attributesByType"] ?? {}) as Record<string, unknown>;
  for (const [wildcard, value] of Object.entries(declared)) {
    if (value === null || typeof value !== "object") continue;
    const cells = cellsOf((value as Record<string, unknown>)["fillerOffsets"]);
    if (cells.length > 0) byType[wildcard] = cells;
  }
  return { plain: cellsOf(attributes["fillerOffsets"]), byType };
}

// The names under `layout` of a block, `domain:folder/name`, plain and per type, each once.
function layoutNames(raw: Record<string, unknown>): string[] {
  const byType = (raw["attributesByType"] ?? {}) as Record<string, unknown>;
  const names = [raw["attributes"], ...Object.values(byType)].map((entry) =>
    entry !== null && typeof entry === "object" ? stringOrNull((entry as Record<string, unknown>)["layout"]) : null
  );
  return [...new Set(names.filter((name) => name !== null))];
}

// Whether the unturned shape, which a layout's cells are measured on, faces east or west: every selector the
// definition gives a `rotateY` of 0 names one of the two.
function drawnSideways(raw: Record<string, unknown>): boolean {
  const unturned: string[] = [];
  const fields = folded(raw);
  const single = folded((fields["shape"] ?? {}) as Record<string, unknown>);
  for (const [selector, turn] of Object.entries((single["rotateybytype"] ?? {}) as Record<string, unknown>)) {
    if (turn === 0) unturned.push(selector);
  }
  for (const [selector, shape] of Object.entries((fields["shapebytype"] ?? {}) as Record<string, unknown>)) {
    if (shape !== null && typeof shape === "object" && folded(shape as Record<string, unknown>)["rotatey"] === 0) unturned.push(selector);
  }
  return unturned.length > 0 && unturned.every((selector) => /-(e|w|east|west)(-|$)/.test(selector));
}

async function layoutsOf(root: string, raw: Record<string, unknown>): Promise<(Cell[] | null)[]> {
  const sideways = drawnSideways(raw);
  const layouts: (Cell[] | null)[] = [];
  for (const name of layoutNames(raw)) {
    const rel = path.join("layouts", `${name.slice(name.indexOf(":") + 1)}.json`);
    const file = path.join(root, rel);
    const parsed = !existsSync(file) ? null : (JSON.parse(await readFile(file, "utf8")) as { cells?: { at: [number, number, number] }[] });
    layouts.push(parsed?.cells?.map(({ at: [x, y, z] }) => (sideways ? { x: z, y, z: x } : { x, y, z })) ?? null);
  }
  return layouts;
}

// The item or block each casting tool's code casts, from `config/jobs` of the
// machines `config/jobmachines` gives the work `casting`.
async function castsOf(root: string, warnings: string[]): Promise<Map<string, MoldSpec["output"]>> {
  const read = async (sub: string): Promise<Record<string, unknown>[]> => {
    const raws = [];
    for (const { file } of await definitionFiles(root, path.join("config", sub))) {
      const raw = await readDefinition(file, warnings);
      if (raw !== null) raws.push(raw);
    }
    return raws;
  };
  const stations = new Set((await read("jobmachines")).filter((raw) => raw["work"] === "casting").map((raw) => raw["machine"]));
  const casts = new Map<string, MoldSpec["output"]>();
  for (const job of await read("jobs")) {
    if (!stations.has(job["machine"])) continue;
    const tool = stringOrNull(((job["needs"] ?? {}) as Record<string, unknown>)["tool"]);
    const output = objects(job["outputs"])[0];
    const code = stringOrNull(output?.["code"]);
    if (output === undefined || tool === null || code === null) continue;
    casts.set(tool, {
      kind: output["type"] === "block" ? "block" : "item",
      code,
      quantity: numberOrNull(output["quantity"]) ?? 1
    });
  }
  return casts;
}

// The casts of a family's variants, by the variant's code.
function moldsOf(domain: string, codes: string[], casts: Map<string, MoldSpec["output"]>): Record<string, MoldSpec> {
  const molds: Record<string, MoldSpec> = {};
  for (const code of codes) {
    const output = casts.get(`${domain}:${code}`);
    if (output !== undefined) molds[code] = { size: "cell", output };
  }
  return molds;
}

const PLACEHOLDER = /\{([^}]+)\}/g;

const CONSTRUCTION_BEHAVIOR = "exrightclickconstructable";

// The objects of a JSON array, the entries that are none dropped.
function objects(value: unknown): Record<string, unknown>[] {
  return Array.isArray(value)
    ? value.filter((entry): entry is Record<string, unknown> => entry !== null && typeof entry === "object")
    : [];
}

interface RawStack extends ConstructionStack {
  // The wildcard name this stack records its chosen variant under, or null
  // when it records none.
  storeWildCard: string | null;
}

// The variants each stored wildcard stands for: a stack that records its
// chosen variant hands it to every stack whose code names that wildcard, so
// one construction takes the same metal throughout.
function storedVariants(stages: RawStack[][]): Map<string, string[]> {
  const stored = new Map<string, string[]>();
  for (const stacks of stages) {
    for (const stack of stacks) {
      if (stack.storeWildCard === null || stack.allowedVariants.length === 0) continue;
      if (!stored.has(stack.storeWildCard)) stored.set(stack.storeWildCard, stack.allowedVariants);
    }
  }
  return stored;
}

// A stack's code as a selector: every `{name}` placeholder becomes a `*`, and
// a stack that names no variants of its own takes those the wildcard it
// substitutes was stored with.
function fillPlaceholders(stack: RawStack, stored: Map<string, string[]>): ConstructionStack {
  const { type, quantity } = stack;
  const names = [...stack.code.matchAll(PLACEHOLDER)].map((match) => match[1] ?? "");
  if (names.length === 0) {
    return { type, code: stack.code, allowedVariants: stack.allowedVariants, quantity };
  }
  const variants =
    stack.allowedVariants.length > 0
      ? stack.allowedVariants
      : names.flatMap((name) => stored.get(name) ?? []);
  return {
    type,
    code: stack.code.replace(PLACEHOLDER, "*"),
    allowedVariants: [...new Set(variants)],
    quantity
  };
}

function stackOf(raw: Record<string, unknown>): RawStack {
  const fields = folded(raw);
  return {
    type: stringOrNull(fields["type"]) ?? "item",
    code: stringOrNull(fields["code"]) ?? "",
    allowedVariants: asStrings(fields["allowedvariants"]),
    quantity: numberOrNull(fields["quantity"]) ?? 1,
    storeWildCard: stringOrNull(fields["storewildcard"])
  };
}

// The stages of the block entity's right-click construction behaviour, in
// build order, or null on a block that declares none.
function constructionOf(raw: Record<string, unknown>): ConstructionStage[] | null {
  const behavior = objects(folded(raw)["entitybehaviors"]).find(
    (entry) => stringOrNull(folded(entry)["name"])?.toLowerCase() === CONSTRUCTION_BEHAVIOR
  );
  if (behavior === undefined) return null;
  const properties = folded(behavior)["properties"];
  if (properties === null || typeof properties !== "object") return null;

  const written = objects(folded(properties as Record<string, unknown>)["stages"]);
  const declared = written.map((stage) => objects(folded(stage)["requirestacks"]).map(stackOf));
  const stored = storedVariants(declared);
  return declared.map((stacks, at) => {
    const fields = folded(written[at] ?? {});
    const tool = stringOrNull(fields["tool"]);
    return {
      stacks: stacks.map((stack) => fillPlaceholders(stack, stored)),
      ...(tool === null ? {} : { tool }),
      ...(fields["optional"] === true ? { optional: true } : {})
    };
  });
}

const HELP_PREFIX = "blockhelp-";

// Whether a `blockhelp-` key names one of a family's codes: the key's tail up
// to its first dash equals one of the code's dash segments, or the whole
// code. "blockhelp-valve-toggle" names `pipe-valve` and not
// `pipe-pressurevalve`, which a prefix rule matched both ways round. The
// variant codes count, since a file's own code is often the bare family
// ("pipe") and a single-state group names the kind ("pipe-valve-*").
export function hintNamesCodes(key: string, codes: string[]): boolean {
  const head = key.slice(HELP_PREFIX.length).split("-")[0] ?? "";
  if (head === "") return false;
  return codes.some((code) => code === head || code.split("-").includes(head));
}

// The `blockhelp-` keys of a lang file, in file order.
export function hintKeys(lang: Record<string, string>): string[] {
  return Object.keys(lang).filter((key) => key.startsWith(HELP_PREFIX));
}

// The `blockhelp-` lines whose key names one of the codes, in lang file
// order. A key that names none reaches a page only where a body claims it.
function hintsFor(lang: Record<string, string>, codes: string[]): string[] {
  return hintKeys(lang)
    .filter((key) => hintNamesCodes(key, codes))
    .map((key) => lang[key] ?? "");
}

async function jsonFiles(dir: string): Promise<string[]> {
  try {
    const entries = await readdir(dir, { recursive: true });
    return entries.filter((entry) => entry.endsWith(".json")).sort();
  } catch {
    return [];
  }
}

interface DefinitionFile {
  // The path under the folder searched.
  rel: string;
  file: string;
}

// The `.json` files under `sub` of `root`, sorted by `rel`.
async function definitionFiles(root: string, sub: string): Promise<DefinitionFile[]> {
  const dir = path.join(root, sub);
  return (await jsonFiles(dir)).map((rel) => ({ rel, file: path.join(dir, rel) }));
}

async function readDefinition(
  file: string,
  warnings: string[]
): Promise<Record<string, unknown> | null> {
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    warnings.push(`unreadable definition file: ${file}`);
    return null;
  }
  let parsed: unknown;
  try {
    parsed = JSON5.parse(raw);
  } catch (error) {
    warnings.push(`malformed JSON in ${file}: ${error instanceof Error ? error.message : String(error)}`);
    return null;
  }
  if (parsed === null || typeof parsed !== "object" || Array.isArray(parsed)) {
    warnings.push(`definition file is not one object: ${file}`);
    return null;
  }
  return parsed as Record<string, unknown>;
}

function numberOrNull(value: unknown): number | null {
  return typeof value === "number" ? value : null;
}

// One cell of an attribute that names a single offset, or null when the
// attribute is absent or malformed.
function cellOrNull(value: unknown): Cell | null {
  return cellsOf([value])[0] ?? null;
}

// An itemtype's `miningspeed` map as a list, in the file's own order.
function miningSpeedOf(value: unknown): { material: string; speed: number }[] {
  if (value === null || typeof value !== "object" || Array.isArray(value)) return [];
  const speeds: { material: string; speed: number }[] = [];
  for (const [material, speed] of Object.entries(value as Record<string, unknown>)) {
    if (typeof speed === "number") speeds.push({ material, speed });
  }
  return speeds;
}

function stringOrNull(value: unknown): string | null {
  return typeof value === "string" ? value : null;
}

// One object's fields by lowercased name. The game's JSON reader ignores the
// case of a field and the mods mix spellings within one file ("maxstacksize"
// beside "requiredMiningTier"), so a family's own fields and a recipe's are
// read through this view.
function folded(raw: Record<string, unknown>): Record<string, unknown> {
  const fields: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(raw)) fields[key.toLowerCase()] = value;
  return fields;
}

// A family with no one lang key for all its variants is titled by the words
// those variants' names share ("Iron Large Gear" and "Steel Large Gear" leave
// "Large Gear"). Where the run they share is a single word ("Solidified Pig
// Iron" and "Solidified Cast Iron" leave "Iron", which names the metal rather
// than the block and reads as ordinary prose wherever it is linked) or the
// names share nothing, up to three distinct names title the family together:
// "Floor Flask and Pit Flask", "A, B and C". Null when the lang names none of
// the variants, when it names only some, and when more than three distinct
// names share no multi-word run or leading word.
export function sharedTitle(variants: Variant[]): string | null {
  const named = variants.filter((variant) => variant.langKey !== null).map((variant) => variant.name);
  if (named.length === 0 || named.length !== variants.length) return null;
  if (named.length === 1) return named[0] ?? null;
  const shared = sharedWords(named);
  if (shared !== null && /\s/.test(shared.trim())) return shared;
  const distinct = [...new Set(named)];
  if (distinct.length === 1) return distinct[0] ?? null;
  const lead = leadingWord(distinct);
  if (lead !== null) return lead;
  if (distinct.length > MAX_LISTED_NAMES) return null;
  return `${distinct.slice(0, -1).join(", ")} and ${distinct[distinct.length - 1]}`;
}

const MAX_LISTED_NAMES = 3;

// The first word every name starts with when each name ends there or goes on
// with " - " or " (": "Calipers - Iron" and "Calipers - Meteoric Iron" lead
// with "Calipers". Null when the first words differ.
function leadingWord(names: string[]): string | null {
  const word = names[0]?.split(" ")[0];
  if (word === undefined || word === "") return null;
  const continues = (name: string): boolean =>
    name === word || name.startsWith(`${word} - `) || name.startsWith(`${word} (`);
  return names.every(continues) ? word : null;
}

// The descriptions a family's variants carry: one shared line, or one line
// per named state when the variants describe themselves differently.
function describedStates(
  lang: Record<string, string>,
  prefix: string,
  variants: Variant[]
): { shared: string | null; perState: VariantDescription[] } {
  const lines: VariantDescription[] = [];
  for (const variant of variants) {
    const hit = langLookup(lang, prefix, variant.code);
    if (hit === null) continue;
    if (!lines.some((line) => line.name === variant.name && line.text === hit.value)) {
      lines.push({ name: variant.name, text: hit.value });
    }
  }
  const texts = new Set(lines.map((line) => line.text));
  if (texts.size <= 1) return { shared: lines[0]?.text ?? null, perState: [] };
  return { shared: lines[0]?.text ?? null, perState: lines };
}

// Whether a definition is only the mirrored hand of another block, which is what a player holds, picks and reads about.
function isMirroredHand(raw: Record<string, unknown>): boolean {
  const behaviors = Array.isArray(raw["behaviors"]) ? (raw["behaviors"] as Record<string, unknown>[]) : [];
  const choice = behaviors.find((behavior) => behavior["name"] === "ExSideChoice")?.["properties"];
  if (choice === null || typeof choice !== "object") return false;
  const { key, mirror } = choice as Record<string, unknown>;
  if (key === undefined) return raw["code"] === mirror;
  const states = variantGroupsOf(raw).find((group) => group.code === key)?.states;
  return states?.length === 1 && states[0] === mirror;
}

async function readFamilies(
  root: string,
  kind: FamilyKind,
  domain: string,
  lang: Record<string, string>,
  casts: Map<string, MoldSpec["output"]>,
  warnings: string[]
): Promise<Family[]> {
  const sub = kind === "block" ? "blocktypes" : "itemtypes";
  const namePrefix = kind === "block" ? "block" : "item";
  const descPrefix = kind === "block" ? "blockdesc" : "itemdesc";
  const families: Family[] = [];

  for (const { rel, file } of await definitionFiles(root, sub)) {
    const raw = await readDefinition(file, warnings);
    if (raw === null) continue;
    const code = stringOrNull(raw["code"]);
    if (code === null) {
      warnings.push(`definition file with no code: ${file}`);
      continue;
    }

    if (isMirroredHand(raw)) continue;

    const fields = folded(raw);
    const codes = expandVariants(raw);
    const variants: Variant[] = codes.map((variantCode) => {
      const hit = langLookup(lang, namePrefix, variantCode);
      return {
        code: variantCode,
        name: hit?.value ?? prettifyCode(variantCode),
        langKey: hit?.key ?? null
      };
    });

    const keys = new Set(variants.map((variant) => variant.langKey));
    const first = variants[0];
    const shared = keys.size === 1 && first?.langKey !== null && first !== undefined;
    const titled = shared && first !== undefined ? first.name : sharedTitle(variants);
    const described = describedStates(lang, descPrefix, variants);
    const fillers = kind === "block" ? fillersOf(raw) : { plain: [], byType: {} };

    if (titled === null) {
      warnings.push(`family "${domain}:${code}" is named by no lang entry; its title falls back to the code`);
    }

    families.push({
      kind,
      domain,
      relPath: rel.slice(0, -5).split(path.sep).join("/"),
      file,
      code,
      variants,
      groups: variantGroupsOf(raw),
      patterns: variantPatterns(raw, codes),
      name: titled ?? prettifyCode(code),
      unnamed: titled === null,
      description: described.shared,
      descriptions: described.perState,
      hints: kind === "block" ? hintsFor(lang, [code, ...codes]) : [],
      stackSize: numberOrNull(fields["maxstacksize"]),
      material: stringOrNull(fields["blockmaterial"]),
      miningTier: numberOrNull(fields["requiredminingtier"]),
      durability: numberOrNull(fields["durability"]),
      toolTier: numberOrNull(fields["tooltier"]),
      attackPower: numberOrNull(fields["attackpower"]),
      miningSpeed: miningSpeedOf(fields["miningspeed"]),
      fillerOffsets: fillers.plain,
      fillerOffsetsByType: fillers.byType,
      molds: kind === "item" ? moldsOf(domain, codes, casts) : {},
      layouts: await layoutsOf(root, raw),
      structure: kind === "block" ? structureOf(raw) : null,
      submachineOffset: cellOrNull(((raw["attributes"] ?? {}) as Record<string, unknown>)["submachineOffset"]),
      representative: representativeVariant(raw),
      oriented: isOriented(raw),
      construction: kind === "block" ? constructionOf(raw) : null,
      inCreative: Object.keys(raw).some((key) => key.toLowerCase().startsWith("creativeinventory"))
    });
  }

  return families;
}

// The code of an ingredient that names a tag instead of a code: `tag:` and the first tag; empty with no tag.
function tagCode(tags: unknown): string {
  const first = asStrings(tags)[0];
  return first === undefined ? "" : `tag:${first}`;
}

function ingredientOf(symbol: string | null, raw: Record<string, unknown>): RecipeIngredient {
  const fields = folded(raw);
  return {
    symbol,
    type: stringOrNull(fields["type"]) ?? "item",
    code: stringOrNull(fields["code"]) ?? tagCode(fields["tags"]),
    variantName: stringOrNull(fields["name"]),
    allowedVariants: asStrings(fields["allowedvariants"]),
    quantity: numberOrNull(fields["quantity"]) ?? 1,
    litres: numberOrNull(fields["litres"]),
    isTool: fields["istool"] === true,
    minRatio: numberOrNull(fields["minratio"]),
    maxRatio: numberOrNull(fields["maxratio"])
  };
}

// The output code with its `{name}` placeholders filled: one code per allowed
// variant of the ingredient carrying that name, and `*` when no ingredient
// declares it, so the result still matches as a selector.
function expandOutputCodes(code: string, ingredients: RecipeIngredient[]): string[] {
  const names = [...code.matchAll(PLACEHOLDER)].map((match) => match[1] ?? "");
  let codes = [code];
  for (const name of names) {
    const source = ingredients.find((ingredient) => ingredient.variantName === name);
    const values = source !== undefined && source.allowedVariants.length > 0 ? source.allowedVariants : ["*"];
    codes = codes.flatMap((current) => values.map((value) => current.replace(`{${name}}`, value)));
  }
  return codes;
}

// Voxels an ingot lays on the anvil, as the game's handbook counts them.
const INGOT_VOXELS = 42;

// Ingots a smithing pattern takes, one at least; `_` and a space are empty voxels.
function ingotsOf(pattern: unknown): number {
  const voxels = JSON.stringify(pattern ?? []).match(/#/g)?.length ?? 0;
  return Math.max(1, Math.ceil(voxels / INGOT_VOXELS));
}

function recipeOf(kind: RecipeKind, file: string, raw: Record<string, unknown>): Recipe | null {
  const fields = folded(raw);
  const output = folded((fields["output"] ?? {}) as Record<string, unknown>);
  const outputCode = stringOrNull(output["code"]);
  if (outputCode === null) return null;

  const ingredients: RecipeIngredient[] = [];
  const single = fields["ingredient"];
  if (single !== null && typeof single === "object") {
    ingredients.push(ingredientOf(null, single as Record<string, unknown>));
  }
  const many: unknown = fields["ingredients"];
  if (Array.isArray(many)) {
    for (const entry of many as unknown[]) {
      if (entry !== null && typeof entry === "object") {
        ingredients.push(ingredientOf(null, entry as Record<string, unknown>));
      }
    }
  } else if (many !== null && typeof many === "object") {
    for (const [symbol, entry] of Object.entries(many as Record<string, unknown>)) {
      if (entry !== null && typeof entry === "object") {
        ingredients.push(ingredientOf(symbol, entry as Record<string, unknown>));
      }
    }
  }

  // A smithing recipe names no quantity: the game reckons it from the voxels.
  if (kind === "smithing") {
    for (const entry of ingredients) if (/^[^:]+:ingot-/.test(entry.code)) entry.quantity = ingotsOf(fields["pattern"]);
  }

  const pattern = stringOrNull(fields["ingredientpattern"]);

  return {
    kind,
    file,
    name: stringOrNull(fields["name"]),
    ingredients,
    pattern: pattern !== null ? pattern.split(",") : null,
    width: numberOrNull(fields["width"]),
    height: numberOrNull(fields["height"]),
    outputType: stringOrNull(output["type"]) ?? "item",
    outputCode,
    outputCodes: expandOutputCodes(outputCode, ingredients),
    outputQuantity: numberOrNull(output["quantity"]) ?? numberOrNull(output["stacksize"]) ?? 1,
    sealHours: numberOrNull(fields["sealhours"])
  };
}

async function readRecipes(root: string, warnings: string[]): Promise<Recipe[]> {
  const recipes: Recipe[] = [];
  for (const kind of RECIPE_KINDS) {
    for (const { file } of await definitionFiles(root, path.join("recipes", kind))) {
      let parsed: unknown;
      try {
        parsed = JSON5.parse(await readFile(file, "utf8"));
      } catch (error) {
        warnings.push(`malformed recipe in ${file}: ${error instanceof Error ? error.message : String(error)}`);
        continue;
      }
      const entries = Array.isArray(parsed) ? parsed : [parsed];
      for (const one of entries) {
        if (one === null || typeof one !== "object") continue;
        const recipe = recipeOf(kind, file, one as Record<string, unknown>);
        if (recipe === null) warnings.push(`recipe with no output code in ${file}`);
        else recipes.push(recipe);
      }
    }
  }
  return recipes;
}

export async function readLang(file: string | null, label: string, warnings: string[]): Promise<Record<string, string>> {
  if (file === null) return {};
  try {
    const parsed = JSON.parse(await readFile(file, "utf8")) as Record<string, unknown>;
    return Object.fromEntries(
      Object.entries(parsed).filter((entry): entry is [string, string] => typeof entry[1] === "string")
    );
  } catch {
    warnings.push(`missing or invalid ${label} lang file: ${file}`);
    return {};
  }
}

// Every family and recipe of one key. A key with no `dataDir` (a framework
// version, a mod with no assets) reads as an empty catalogue, not a warning.
export async function readCatalogue(
  source: ResolvedSource,
  gameLangPath: string | null,
  warnings: string[]
): Promise<Catalogue> {
  const lang = await readLang(source.langPath, `${source.section}/${source.key}`, warnings);
  const gameLang = await readLang(gameLangPath, "game", warnings);
  if (source.dataDir === null) {
    return { key: source.key, domain: source.key, families: [], recipes: [], lang, gameLang };
  }

  const domain = path.basename(source.dataDir);
  const casts = await castsOf(source.dataDir, warnings);
  const families = [
    ...(await readFamilies(source.dataDir, "block", domain, lang, casts, warnings)),
    ...(await readFamilies(source.dataDir, "item", domain, lang, casts, warnings))
  ];
  const recipes = await readRecipes(source.dataDir, warnings);
  const whole: Catalogue = { key: source.key, domain, families, recipes, lang, gameLang };
  return source.releasesPath === null ? whole : releasedCatalogue(whole, await readReleases(source.releasesPath));
}

// Whether a family claims filler cells around itself and declares no
// structure of its own: one block that stands for several, rather than a
// build the player assembles.
export function isMegablock(family: Family): boolean {
  return (
    family.kind === "block" &&
    family.structure === null &&
    (family.fillerOffsets.length > 0 || Object.keys(family.fillerOffsetsByType).length > 0)
  );
}

// The family of this catalogue a full `domain:code` names, or null for a
// vanilla or foreign code.
export function familyForCode(catalogue: Catalogue, code: string): Family | null {
  const colon = code.indexOf(":");
  if (colon < 0) return null;
  const domain = code.slice(0, colon);
  const path_ = code.slice(colon + 1);
  if (domain !== catalogue.domain) return null;
  return (
    catalogue.families.find((family) => family.variants.some((variant) => variant.code === path_)) ??
    catalogue.families.find((family) => family.code === path_) ??
    null
  );
}

// Every family of this catalogue a selector names, in catalogue order.
export function familiesForSelector(catalogue: Catalogue, selector: string): Family[] {
  if (isEmptySpace(selector)) return [];
  return catalogue.families.filter((family) =>
    family.variants.some((variant) => matchesSelector(selector, `${family.domain}:${variant.code}`))
  );
}
