// Turns a key's catalogue and its `mechanics/` pages into the wiki's own
// pages: one per mechanic, per structure, per block family and per item, each
// with the card the site renders beside the article and a body the markdown
// chain then compiles. A hand-written body under the key's wiki directory is
// appended to the generated one.
import { existsSync } from "node:fs";
import { readdir, readFile, stat } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import {
  choiceCode,
  familiesForSelector,
  hintKeys,
  hintNamesCodes,
  isMegablock,
  prettifyCode,
  type Catalogue,
  type Cell,
  type Family,
  type MoldSpec,
  type Recipe,
  type RecipeKind,
  type Structure,
  type VariantGroup
} from "./catalogue.js";
import {
  choiceShape,
  domainOf,
  escapeHtml,
  familyNameForCode,
  foreignForSelector,
  link,
  matchesFamily,
  isChoice,
  nameForCode,
  route,
  sharedBase,
  titleOf,
  type CostLevelsLink,
  type ForeignPages,
  type Named,
  type RenderContext
} from "./naming.js";
import {
  anyHtml,
  captionOf,
  defaultsNoteHtml,
  familyKeyOf,
  notationMarkdown,
  outputCodeOf,
  renderRecipe,
  shownIngredients,
  stackHtml,
  stagesTotalsHtml,
  markBlocks,
  totalsHtml,
  COMMANDS_TITLE,
  COST_LEVELS_ANCHOR,
  NOTATION_SLUG,
  NOTATION_TITLE,
  type Collapsed,
  type RecipeView
} from "./recipes.js";
import {
  alternatives,
  isEmptySpace,
  isFillerSelector,
  matchesSelector,
  namesVanilla,
  splitEmptySpace,
  type SelectorAlternative
} from "./selectors.js";
import { renderDrawing, selectiveElementsOf, type ShapeOptions, resolveShapeFile } from "./shape.js";
import { schematicLegend, type LegendNamer, type SchematicOptions } from "./schematic.js";
import {
  itemFigure,
  renderBlock,
  renderFigure,
  renderItem,
  type RenderOptions,
  type RenderResult
} from "./renders.js";
import { designSlug, type DesignPage } from "./design.js";
import type { Card, CardGroup, CardLink, PageKind } from "./pages.js";
import type { Section } from "./sources.js";
import { STRINGS } from "./strings.js";
import { byproductsOf, isBuilt, kindLabel, machineBody, makesRows, readFront, stageNames, stepsOfMachine, staticShapes, takeBlocks, type BuildGroup, type KindPicture, type StageCard } from "./kinds/machine.js";
import { makesGroups } from "./kinds/makesGroups.js";
import { readValues } from "./facts.js";
import { panelsOf, readPageTable, resolvePageTable, TABLE_PAGE_KIND, type ResolvedPage } from "./pageTable.js";
import { headingsUnder, paragraphsOf, unseenText } from "./kinds/itemText.js";
import { partBody, type PartState } from "./kinds/part.js";
import { tackleTable, type TackleCode } from "./kinds/tackle.js";
import { isWithheld } from "./release.js";
import { alikeTake, fill } from "./kinds/routeText.js";
import { addsOnlyFrame, wholeSteps, wholeTakes } from "./kinds/whole.js";
import { benchOf, waysBlock } from "./kinds/ways.js";
import { missingWaysAnywhere, parseRoutes, stripTurn, TURN_SUFFIXES, waysOf, withoutWithheld, type RouteFile, type RouteStep } from "./routes.js";
import type { VanillaPictures } from "./vanilla.js";

export interface Mechanic {
  slug: string;
  title: string;
  // Block and item code selectors this mechanic explains.
  covers: string[];
  // The mod version the page's facts hold for, or null when it names none.
  version: string | null;
  // Where the mechanic sits in the mod's progression; null when the page
  // names no place, which sorts it last.
  order: number | null;
  body: string;
  // The workspace-relative path of the mechanics/*.md file this page renders.
  source: string;
}

// A page before its body is rendered: the generator decides the slug, title
// and card, the build compiles the markdown.
export interface PlannedPage {
  slug: string;
  title: string;
  kind: PageKind;
  body: string;
  // The place the page takes in its sidebar group: the lowest order of a
  // mechanic covering it, null for a page no ordered mechanic covers.
  order: number | null;
  // Where the page stands in that mechanic's own `covers` list, which the
  // writers keep in build order.
  coverIndex?: number | null;
  // The goal a guide page falls under.
  goal?: string;
  // The picture that stands for a guide page, an `images/` path.
  picture?: string;
  // The codes of the blocks and items of a page of the key's table, `domain:code`.
  codes?: string[];
  card?: Card;
  version?: string;
  // The page's one-line summary, on a planned mod's page.
  summary?: string;
  // The lang names of the family's variants other than the title, for a
  // `[[...]]` link that names one of them.
  aliases?: string[];
  // The workspace-relative markdown or lang file the page's text comes from,
  // for the edit link; absent for a page the build cannot trace to one.
  source?: string;
  // The folder whose `images/` the page's image paths read, when it is not the
  // section's markdown folder.
  imagesFrom?: string;
  // Set on a page whose text names facts and uses the guide's or the mechanic's blocks; the page renders with the
  // fact directives.
  directives?: boolean;
}

export interface PlanOptions {
  section: Section;
  key: string;
  // The key's wiki directory: `mechanics/`, `structures/`, `blocks/` and
  // `items/` bodies live under it.
  markdownDir: string;
  // The workspace-relative form of markdownDir, for a mechanic page's edit
  // link.
  markdownRel: string;
  // The workspace-relative form of the key's lang file, for a block, item,
  // megablock or structure page's edit link; null when the key ships none.
  langRel: string | null;
  catalogue: Catalogue;
  schematic: SchematicOptions;
  renders: RenderOptions;
  warnings: string[];
  // The key's pages named ahead of the run, so a page can link another key's;
  // planned here when the caller names none.
  names?: KeyNames;
  // The other keys of the run, by the domain of the blocks they ship.
  foreign?: ForeignPages;
  // The public design pages built under this key; set on a key with design
  // docs, which titles its mechanics group Guides and lists the pages that
  // cover a block or an item under Design.
  design?: DesignPage[];
  // The shape tool's options and the folders the key's `_drawings.md` rows
  // resolve under; absent on a run that draws no drawing.
  shapes?: ShapeOptions;
  // Where a build-failing problem is reported; the warnings when absent.
  errors?: string[];
  // The game's pictures a graph shows beside the codes of the `game` domain; absent on a run that draws none.
  vanilla?: VanillaPictures;
  // Set on a run that requires its pictures: a render the tool cannot make is an error, not a warning.
  picturesRequired?: boolean;
}

function pictureProblem(options: PlanOptions, message: string): void {
  options.warnings.push(message);
  if (options.picturesRequired === true) (options.errors ?? options.warnings).push(message);
}

const FRONTMATTER = /^---\r?\n([\s\S]*?)\r?\n---\r?\n?/;

function asStrings(value: unknown): string[] {
  return Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === "string") : [];
}

// The YAML frontmatter block and the markdown after it. A file without one
// has an empty block.
function splitFrontmatter(raw: string): { data: Record<string, unknown>; body: string } {
  const match = FRONTMATTER.exec(raw);
  if (match?.[1] === undefined) return { data: {}, body: raw };
  const parsed: unknown = parseYaml(match[1]);
  const data = parsed !== null && typeof parsed === "object" ? (parsed as Record<string, unknown>) : {};
  return { data, body: raw.slice(match[0].length) };
}

const HEADING = /^#\s+(.+)$/m;

// The `mechanics/*.md` pages of a key, in file order.
export async function readMechanics(
  markdownDir: string,
  markdownRel: string,
  warnings: string[]
): Promise<Mechanic[]> {
  const dir = path.join(markdownDir, "mechanics");
  let files: string[];
  try {
    files = (await readdir(dir)).filter((name) => name.endsWith(".md")).sort();
  } catch {
    return [];
  }

  const mechanics: Mechanic[] = [];
  for (const file of files) {
    const slug = file.slice(0, -3);
    let raw: string;
    try {
      raw = await readFile(path.join(dir, file), "utf8");
    } catch {
      warnings.push(`unreadable mechanic page: ${path.join(dir, file)}`);
      continue;
    }
    let split: { data: Record<string, unknown>; body: string };
    try {
      split = splitFrontmatter(raw);
    } catch (error) {
      warnings.push(
        `malformed frontmatter in ${path.join(dir, file)}: ${error instanceof Error ? error.message : String(error)}`
      );
      continue;
    }
    const title = typeof split.data["title"] === "string" ? split.data["title"] : null;
    const version = typeof split.data["version"] === "string" ? split.data["version"] : null;
    const order = typeof split.data["order"] === "number" ? split.data["order"] : null;
    mechanics.push({
      slug: `mechanics/${slug}`,
      title: title ?? HEADING.exec(split.body)?.[1]?.trim() ?? prettifyCode(slug),
      covers: asStrings(split.data["covers"]),
      version,
      order,
      body: split.body,
      source: `${markdownRel}/mechanics/${file}`
    });
  }
  return mechanics;
}

// What the writers say about a key's own folders and names, read from
// `_groups.md` at the root of the key's wiki directory.
export interface WikiGroups {
  // The title the sidebar gives a `blocks/` or `items/` folder, by folder.
  labels: Record<string, string>;
  // The folders the writers place by hand, in the order they want them;
  // anything not named here follows the order its mechanics give.
  order: string[];
  // Page titles the auto-linker leaves alone in prose: ordinary words that
  // happen to name a block.
  nolink: string[];
  // Selectors of families that get no page, no sidebar entry and no card
  // link at all: a `[[Title]]` link or an auto-link that would reach one
  // renders as plain text, with no broken-link warning.
  hidden: string[];
  // Pages that several families share, in the order `_groups.md` lists them.
  merge: MergeSpec[];
}

// One `merge:` entry of `_groups.md`: the families its selectors reach (the
// match `hidden` uses) get no page of their own and are rows of one page at
// `slug`.
export interface MergeSpec {
  slug: string;
  title: string;
  families: string[];
}

const NO_GROUPS: WikiGroups = { labels: {}, order: [], nolink: [], hidden: [], merge: [] };

function mergeSpecs(value: unknown, file: string, warnings: string[]): MergeSpec[] {
  if (value === undefined) return [];
  if (value === null || typeof value !== "object" || Array.isArray(value)) {
    warnings.push(`${file}: merge is not a map of page slug to title and families`);
    return [];
  }
  const specs: MergeSpec[] = [];
  for (const [slug, entry] of Object.entries(value as Record<string, unknown>)) {
    const fields = entry !== null && typeof entry === "object" ? (entry as Record<string, unknown>) : {};
    const families = asStrings(fields["families"]);
    if (typeof fields["title"] !== "string" || families.length === 0) {
      warnings.push(`${file}: merge "${slug}" needs a title and a list of families`);
      continue;
    }
    specs.push({ slug, title: fields["title"], families });
  }
  return specs;
}

function stringMap(value: unknown): Record<string, string> {
  if (value === null || typeof value !== "object" || Array.isArray(value)) return {};
  const map: Record<string, string> = {};
  for (const [key, entry] of Object.entries(value as Record<string, unknown>)) {
    if (typeof entry === "string") map[key] = entry;
  }
  return map;
}

// `_groups.md`: a YAML frontmatter block (or a bare YAML file) with `groups`
// mapping a folder to its title, `order` listing the folders a writer places
// by hand, `nolink` naming the one-word titles prose never links, `hidden`
// the families with no page, and `merge` mapping a page slug to the title and
// family selectors of the families that share it. The
// body under the frontmatter is the writer's own notes and is not read.
export async function readWikiGroups(markdownDir: string, warnings: string[]): Promise<WikiGroups> {
  const file = path.join(markdownDir, "_groups.md");
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return NO_GROUPS;
  }
  let data: Record<string, unknown>;
  try {
    const split = splitFrontmatter(raw);
    const whole: unknown = split.body === raw ? parseYaml(raw) : split.data;
    data = whole !== null && typeof whole === "object" ? (whole as Record<string, unknown>) : {};
  } catch (error) {
    warnings.push(`malformed ${file}: ${error instanceof Error ? error.message : String(error)}`);
    return NO_GROUPS;
  }
  return {
    labels: stringMap(data["groups"]),
    order: asStrings(data["order"]),
    nolink: asStrings(data["nolink"]),
    hidden: asStrings(data["hidden"]),
    merge: mergeSpecs(data["merge"], file, warnings)
  };
}

// The drawings of a key's pages, read from `_drawings.md` at the root of the
// key's wiki directory: frontmatter `drawings:` maps a page slug to a path
// under the key's shape folders. The body is the writer's notes
// and is not read. Empty when the file is absent or malformed.
export async function readWikiDrawings(markdownDir: string, warnings: string[]): Promise<Record<string, string>> {
  const file = path.join(markdownDir, "_drawings.md");
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return {};
  }
  try {
    return stringMap(splitFrontmatter(raw).data["drawings"]);
  } catch (error) {
    warnings.push(`malformed ${file}: ${error instanceof Error ? error.message : String(error)}`);
    return {};
  }
}

// Whether a `hidden` selector of `_groups.md` reaches a family: the same
// match `covers:` uses, so the writers name a hidden family the way they
// name a covered one.
export function isHiddenFamily(hidden: string[], family: Family): boolean {
  return hidden.some((selector) => matchesFamily(selector, family));
}

// The families of a key that share one page, and the page's slug and title.
export interface MergedPage {
  slug: string;
  title: string;
  families: Family[];
  // Set on a page of the key's page table: the kind it shows as and the group it
  // stands in. Absent on a page `_groups.md` merges.
  kind?: PageKind;
  group?: string;
}

// The merged pages of a key. A family joins the first spec whose selector
// reaches it; a hidden family joins none. A spec that reaches no family warns.
function planMerges(families: Family[], groups: WikiGroups, warnings: string[]): MergedPage[] {
  const taken = new Set<Family>();
  return groups.merge.map((spec) => {
    const members = families.filter(
      (family) =>
        !taken.has(family) &&
        !isHiddenFamily(groups.hidden, family) &&
        spec.families.some((selector) => matchesFamily(selector, family))
    );
    if (members.length === 0) warnings.push(`_groups.md: merge "${spec.slug}" reaches no family`);
    for (const family of members) taken.add(family);
    return { slug: spec.slug, title: spec.title, families: members };
  });
}

// The old slug of every family a merged page absorbed, to the slug it now
// answers at.
export function mergeRedirects(merges: MergedPage[]): Record<string, string> {
  const redirects: Record<string, string> = {};
  for (const merge of merges) {
    for (const family of merge.families) redirects[slugOf(family)] = merge.slug;
  }
  return redirects;
}

// The slug tail of a structure page: the file's stem, or the whole path under
// `blocktypes/` with dashes for slashes when two files of the key share one
// stem.
function structureTails(structures: Family[]): Map<Family, string> {
  const counts = new Map<string, number>();
  for (const family of structures) {
    const stem = family.relPath.split("/").slice(-1)[0] ?? family.relPath;
    counts.set(stem, (counts.get(stem) ?? 0) + 1);
  }
  const tails = new Map<Family, string>();
  for (const family of structures) {
    const stem = family.relPath.split("/").slice(-1)[0] ?? family.relPath;
    tails.set(family, (counts.get(stem) ?? 0) > 1 ? family.relPath.replace(/\//g, "-") : stem);
  }
  return tails;
}

// Every family has a page of its own under `blocks/` or `items/`, the
// structure it starts included: the structure's page is a second page beside
// it, not in place of it.
function slugOf(family: Family): string {
  return family.kind === "block" ? `blocks/${family.relPath}` : `items/${family.relPath}`;
}

function kindOf(family: Family): PageKind {
  if (family.kind === "item") return "item";
  return isMegablock(family) ? "megablock" : "block";
}

// The folder a definition file sits in, or null for a file at the root of
// `blocktypes/` or `itemtypes/`.
function folderOf(relPath: string): string | null {
  const parts = relPath.split("/");
  return parts.length > 1 ? (parts[parts.length - 2] ?? null) : null;
}

function stemOf(relPath: string): string {
  return relPath.split("/").slice(-1)[0] ?? relPath;
}

export interface TitledFile {
  kind: PageKind;
  title: string;
  relPath: string;
  // The definition file's variant groups, which tell two pages of one title
  // apart where one of their groups holds a different single state.
  groups?: VariantGroup[];
  // The family's own description, read for a word that distinguishes a block
  // from the structure or mechanic of its name.
  description?: string | null;
}

// The kind a block, megablock or item page carries in its title when nothing
// else tells it from the structure or mechanic of that name.
const KIND_MARK: Partial<Record<PageKind, string>> = {
  megablock: "block",
  block: "block",
  item: "item"
};

// The word that tells two pages apart when a variant group holds one state on
// each of them: `materialtype` is "fired" on one mold file and "raw" on the
// other. Null when no group answers for every page of the run.
function groupMarks(entries: TitledFile[]): string[] | null {
  for (const group of entries[0]?.groups ?? []) {
    if (group.code === null) continue;
    const values = entries.map((entry) => {
      const match = entry.groups?.find((other) => other.code === group.code);
      return match !== undefined && match.states.length === 1 ? (match.states[0] ?? "") : "";
    });
    if (values.some((value) => value === "" || value === "*")) continue;
    if (new Set(values).size === entries.length) return values;
  }
  return null;
}

// The marks with the run they all begin with struck off: two folders named
// after one family ("canalbrick", "canalcobblestone") differ in their tails,
// and the tail is what a reader needs.
function trimShared(marks: string[]): string[] {
  const first = marks[0] ?? "";
  let shared = first.length;
  for (const mark of marks.slice(1)) {
    let common = 0;
    while (common < shared && common < mark.length && first[common] === mark[common]) common++;
    shared = common;
  }
  const trimmed = marks.map((mark) => mark.slice(shared));
  return trimmed.every((mark) => mark !== "") ? trimmed : marks;
}

// Words that tell nothing apart, so a description opening with one of them
// yields no distinguishing word.
const DULL_WORDS = new Set(["block", "item", "thing", "part", "piece", "machine", "structure", "build"]);

// Where a description's opening noun phrase ends: the head of that phrase is
// the word before the first of these.
const AFTER_NOUN = /\b(that|which|who|whose|is|are|was|were|for|with|in|on|to|of|used|holds|makes|turns|takes|blows|drives)\b/i;

// A word out of the family's own description that tells it from the structure
// or mechanic of the same name: the head of the description's first noun
// phrase ("Massive vessel that blows molten iron" gives "Vessel"). Null when
// the description offers none, and the kind stands in instead.
function distinguishingWord(title: string, description: string | null | undefined): string | null {
  if (description === null || description === undefined) return null;
  const sentence = description.split(/[.!?]/)[0] ?? "";
  const stop = AFTER_NOUN.exec(sentence);
  if (stop === null) return null;
  const before = sentence.slice(0, stop.index).trim().split(/\s+/);
  const word = (before[before.length - 1] ?? "").replace(/[^A-Za-z-]/g, "");
  const lower = word.toLowerCase();
  if (word.length < 4 || DULL_WORDS.has(lower) || title.toLowerCase().includes(lower)) return null;
  return word.charAt(0).toUpperCase() + word.slice(1).toLowerCase();
}

// The titles of a key's generated pages, two of one kind never alike: pages
// that would share a title take the value of the variant group that differs
// between them, else the folders they sit in with the run they share struck
// off, else their stems, else their whole paths ("Molten Canal (Bend),
// brick"). A block, megablock or item whose title is then a structure's or
// one of `mechanics` case aside takes a word from its own description, and
// its kind where the description gives none ("Bessemer Converter Vessel",
// "Hot blast (item)"); the structure or mechanic of that name keeps it bare.
export function disambiguate(entries: TitledFile[], mechanics: string[] = []): string[] {
  const titles = entries.map((entry) => entry.title);
  const groups = new Map<string, number[]>();
  entries.forEach((entry, index) => {
    const key = `${entry.kind}\u0000${entry.title.toLowerCase()}`;
    groups.set(key, [...(groups.get(key) ?? []), index]);
  });

  for (const indices of groups.values()) {
    if (indices.length < 2) continue;
    const alike = indices.map((index) => entries[index]).filter((entry): entry is TitledFile => entry !== undefined);
    const paths = alike.map((entry) => entry.relPath);
    const marks =
      groupMarks(alike) ??
      [
        paths.map((relPath) => folderOf(relPath) ?? stemOf(relPath)),
        paths.map((relPath) => stemOf(relPath)),
        paths
      ]
        .map(trimShared)
        .find((candidate) => new Set(candidate).size === indices.length);

    indices.forEach((index, at) => {
      const mark = marks?.[at];
      const entry = entries[index];
      if (mark === undefined || entry === undefined) return;
      titles[index] = `${entry.title}, ${mark}`;
    });
  }

  const owned = new Set(
    [...mechanics, ...titles.filter((_, index) => entries[index]?.kind === "structure")].map((title) =>
      title.toLowerCase()
    )
  );
  entries.forEach((entry, index) => {
    const mark = KIND_MARK[entry.kind];
    const title = titles[index];
    if (mark === undefined || title === undefined || !owned.has(title.toLowerCase())) return;
    const word = distinguishingWord(title, entry.description);
    titles[index] = word !== null ? `${title} ${word}` : `${title} (${mark})`;
  });
  return titles;
}

// The place a family takes in its group: the lowest order among the mechanics
// that cover it, and where it stands in that mechanic's own `covers` list,
// which the writers keep in build order. Both null when no ordered mechanic
// covers the family, which sorts it last.
function placeOfFamily(
  mechanics: Mechanic[],
  family: Family
): { order: number | null; coverIndex: number | null } {
  let best: { order: number; coverIndex: number } | null = null;
  for (const mechanic of mechanics) {
    if (mechanic.order === null) continue;
    const at = mechanic.covers.findIndex((selector) => matchesFamily(selector, family));
    if (at < 0) continue;
    if (best === null || mechanic.order < best.order) best = { order: mechanic.order, coverIndex: at };
  }
  return best ?? { order: null, coverIndex: null };
}

// Every cell of the structure a selector fills.
function cellCount(structure: Structure, selector: string): number {
  const number = structure.blockNumbers[selector];
  if (number === undefined) return 0;
  return structure.offsets.filter((cell) => cell.w === number).length;
}

const FACE_NAMES: Record<string, string> = {
  n: "north",
  e: "east",
  s: "south",
  w: "west",
  u: "top",
  d: "bottom"
};

function cellsText(cells: { x: number; y: number; z: number }[]): string {
  return cells.map((cell) => `${cell.x},${cell.y},${cell.z}`).join("; ");
}

// At most this many names stand for one wildcard selector; past it the row
// says so rather than listing every variant the game ships.
const MAX_NAMES = 4;

// The vanilla blocks and items a selector names, by the game's own lang
// entries. A lang key that is itself a wildcard is skipped: it names no one
// code.
function vanillaNames(gameLang: Record<string, string>, selector: string): string[] {
  if (!namesVanilla(selector)) return [];
  const names: string[] = [];
  for (const [key, value] of Object.entries(gameLang)) {
    const prefix = key.startsWith("block-") ? "block-" : key.startsWith("item-") ? "item-" : null;
    if (prefix === null) continue;
    const code = key.slice(prefix.length);
    if (code.includes("*")) continue;
    if (!matchesSelector(selector, `game:${code}`)) continue;
    if (!names.includes(value)) names.push(value);
    if (names.length > MAX_NAMES) break;
  }
  return names;
}

// The names one materials row stands for: this key's own families first, then
// another key's of the same run, then the game's blocks, then the one code
// the schematic legend resolved, then the selector prettified. A row that
// ends at the prettified code is named by nothing a reader can follow, so it
// warns.
function materialNames(
  context: RenderContext,
  selector: string,
  representative: string | null,
  warnings: string[]
): Named[] {
  const families = familiesForSelector(context.catalogue, selector);
  if (families.length > 0) {
    return families.map((family) => ({ text: titleOf(context, family), slug: context.slugs.get(family) ?? null }));
  }
  const foreign = foreignForSelector(context, selector);
  if (foreign.length > 0) {
    return foreign.map((page) => ({ text: page.title, slug: page.slug, route: page.route }));
  }
  const vanilla = vanillaNames(context.catalogue.gameLang, selector);
  if (vanilla.length > 0) return vanilla.slice(0, MAX_NAMES).map((name) => ({ text: name, slug: null }));
  const code = representative ?? selector;
  const named = nameForCode(context, code);
  const bare = code.slice(code.indexOf(":") + 1);
  const warning = `materials row "${selector}" of ${context.key} names no page and no lang entry`;
  if (named.text === prettifyCode(bare.replace(/-?\*/g, "")) && !warnings.includes(warning)) {
    warnings.push(warning);
  }
  return [named];
}

// The comma a disambiguated title leaves on a shared base: "Molten Canal
// (Start), brick" and ", cobblestone" share "Molten Canal (Start),".
function trimTail(text: string): string {
  return text.replace(/[,;:]\s*$/, "");
}

// The word every name of a row carries, read from the end of the first one:
// "Fireclay bricks" and "Large black bricks (running bond)" share "bricks".
// The first name's own last word stands in when they share none, so a row
// never trails off into "others".
function sharedHead(names: string[]): string {
  const words = (names[0] ?? "").trim().split(/\s+/);
  const bare = (word: string): string => word.replace(/[(),.]/g, "");
  for (let at = words.length - 1; at >= 0; at--) {
    const word = bare(words[at] ?? "");
    if (word.length > 2 && names.every((name) => name.toLowerCase().includes(word.toLowerCase()))) {
      return word.toLowerCase();
    }
  }
  return bare(words[words.length - 1] ?? "").toLowerCase();
}

// What one materials row stands for: one family, a choice between two that
// share no words, or "any" and the words they all carry.
type MaterialsRow =
  | { kind: "one"; named: Named }
  | { kind: "choice"; names: Named[] }
  | { kind: "any"; text: string };

function materialsRow(names: Named[]): MaterialsRow | null {
  const first = names[0];
  if (first === undefined) return null;
  if (names.length === 1) return { kind: "one", named: first };
  const base = sharedBase(names.map((named) => named.text));
  if (base !== null) return { kind: "any", text: trimTail(base) };
  if (names.length === 2) return { kind: "choice", names };
  return { kind: "any", text: sharedHead(names.map((named) => named.text)) };
}

// One cell of the materials table, as a recipe ingredient reads: a single
// name on its own, two unlike names as a choice, and a row spanning several
// families as "any" and the words they share.
function materialsCell(context: RenderContext, names: Named[]): string {
  const row = materialsRow(names);
  if (row === null) return "";
  if (row.kind === "one") return link(context, row.named);
  if (row.kind === "choice") return row.names.map((named) => link(context, named)).join(" or ");
  return anyHtml(context, { text: row.text, slug: null });
}

// Characters that make a branch of an `@(a|b)` list a regex rather than a
// plain code with wildcards.
const REGEX_MARKS = /[.(|[+?]/;

// One branch of a selector as a selector of its own: a plain code stays
// plain, so it still names something once nothing matches it, and a regex
// branch keeps the brackets that mark it as one.
function branchSelector({ domain, path }: SelectorAlternative): string {
  return REGEX_MARKS.test(path) ? `${domain}:@(${path})` : `${domain}:${path}`;
}

// A name as a phrase reads it: the first letter lowered, since a block's lang
// name is title case, and the article the word takes.
function withArticle(text: string): string {
  const lowered = text.charAt(0).toLowerCase() + text.slice(1);
  return `${/^[aeiou]/i.test(lowered) ? "an" : "a"} ${lowered}`;
}

// What makes a segment of a path a pattern rather than a word.
const PATTERN_MARK = /[@*.|()[\]+?]/;

// Marks that betray a selector printed as a name: a branch nothing answers
// keeps its own alternation. Brackets and stops are left out, since a lang
// name carries them ("Refractory bricks (tier 1)").
const NAME_SYNTAX = /[@*|]/;

// A selector branch as a name of last resort: its dash segments up to the
// first pattern mark, prettified, so "hearthmetal-.*" reads "hearthmetal" and
// not its regex. Null when the branch opens with one.
function literalHead(path: string): string | null {
  const kept: string[] = [];
  for (const segment of path.split("-")) {
    if (PATTERN_MARK.test(segment)) break;
    kept.push(segment);
  }
  return kept.length === 0 ? null : prettifyCode(kept.join("-"));
}

// One branch of an "air or X" cell as prose: the name the branch resolves to,
// with the article it takes, else its own literal head, which is a code and
// takes none, since a row a reader acts on never prints a pattern.
function alternativeName(context: RenderContext, part: SelectorAlternative, warnings: string[]): string {
  const [first] = materialNames(context, branchSelector(part), null, warnings);
  const text = first?.text ?? "";
  if (text !== "" && !NAME_SYNTAX.test(text)) return withArticle(text);
  const head = literalHead(part.path) ?? "a block of its own";
  return head.charAt(0).toLowerCase() + head.slice(1);
}

// How a schematic legend names its rows: the block's own title, linked the
// way the materials table links it, and words for the cells nobody places. A
// row named by nothing a reader can follow warns through the build's own
// list, one line per selector however many rows repeat it: an "air or X" row
// reaches no materials row, so this is the only place its branches report.
export function legendNamer(context: RenderContext, warnings: string[]): LegendNamer {
  return (row) => {
    const { empty, blocks } = splitEmptySpace(row.selector);
    if (blocks.length === 0) {
      return isFillerSelector(row.selector) ? "Reserved space (kept clear)" : "Empty (air)";
    }
    if (empty.length === 0) {
      return materialsCell(context, materialNames(context, row.selector, row.representative, warnings));
    }
    const named = blocks.map((part) => alternativeName(context, part, warnings));
    return `Empty (air, or ${named.join(", or ")})`;
  };
}

// The selectors of a structure that stand for real blocks, in cell-number
// order, with the empty space and the cells nothing fills left out.
function materialSelectors(structure: Structure): string[] {
  return Object.entries(structure.blockNumbers)
    .sort((a, b) => a[1] - b[1])
    .map(([selector]) => selector)
    .filter((selector) => !isEmptySpace(selector) && cellCount(structure, selector) > 0);
}

// The materials table of a structure: one row per selector, the cells it
// fills, a selector that stands for several blocks read as materialsCell
// reads it.
function materialsHtml(
  context: RenderContext,
  structure: Structure,
  representatives: Map<string, string | null>,
  warnings: string[]
): string {
  // Two selectors that resolve to one name are one row with their cells
  // summed: a slab laid flat and one stood on edge read the same.
  const counts = new Map<string, number>();
  for (const selector of materialSelectors(structure)) {
    const names = materialNames(context, selector, representatives.get(selector) ?? null, warnings);
    const cell = materialsCell(context, names);
    counts.set(cell, (counts.get(cell) ?? 0) + cellCount(structure, selector));
  }
  const rows = [...counts].map(([cell, count]) => `<tr><td>${cell}</td><td>${count}</td></tr>`);

  return (
    `<table class="materials"><thead><tr><th>Block</th><th>Cells</th></tr></thead>` +
    `<tbody>${rows.join("")}</tbody></table>`
  );
}

// The blocks a structure turns with it: each named and linked the way a
// materials row names it, this key's own families and another key's of the
// run included, so no line reads as a bare selector.
function facingsMarkdown(context: RenderContext, structure: Structure): string {
  const lines: string[] = [];
  for (const [selector, segments] of Object.entries(structure.facings)) {
    const name = link(context, nameForCode(context, selector));
    const which = segments.map((segment) => segment + 1).join(" and ");
    lines.push(`- ${name} turns with the structure; segment ${which} of its code names the face.`);
  }
  for (const [face, cells] of Object.entries(structure.connectors)) {
    lines.push(`- Connectors on the ${FACE_NAMES[face] ?? face} face: cell ${cellsText(cells)}.`);
  }
  return lines.length === 0 ? "" : `## Facings and connectors\n\n${lines.join("\n")}\n`;
}

const FENCE = /^\s{0,3}(?:```|~~~)/;
const ATX_HEADING = /^\s{0,3}#{1,6}\s/;

// A hand-written body split at its first heading: the lead is the prose above
// it, which the page shows under its title and above everything generated,
// and the rest follows the generated sections. A `#` inside a fenced code
// block is no heading, and a body with no heading at all is all lead.
export function splitLead(body: string): { lead: string; rest: string } {
  const lines = body.split("\n");
  let fenced = false;
  for (let at = 0; at < lines.length; at++) {
    const line = lines[at] ?? "";
    if (FENCE.test(line)) fenced = !fenced;
    else if (!fenced && ATX_HEADING.test(line)) {
      return { lead: lines.slice(0, at).join("\n").trim(), rest: lines.slice(at).join("\n").trim() };
    }
  }
  return { lead: body.trim(), rest: "" };
}

// The hand-written body a writer keeps beside the generated page, named after
// the page's own slug (`wiki/structures/door.md`, `wiki/blocks/mill/hand.md`).
async function handWritten(markdownDir: string, slug: string): Promise<string> {
  try {
    return await readFile(path.join(markdownDir, `${slug}.md`), "utf8");
  } catch {
    return "";
  }
}

// The card's id: the wildcard the page covers, which is what a command or a
// config entry takes. A family of one variant carries that variant's whole
// code; several carry the segments they share with a `*` where they differ,
// never the file's declared code, which several pages may share
// (`iiex:furnace` names thirteen files).
function familyId(family: Family): string {
  const codes = family.variants.map((variant) => variant.code);
  const first = codes[0];
  if (first === undefined) return `${family.domain}:${family.code}`;
  if (codes.length === 1) return `${family.domain}:${first}`;

  const segments = first.split("-");
  if (codes.every((code) => code.split("-").length === segments.length)) {
    const wildcard = segments.map((segment, at) =>
      codes.every((code) => code.split("-")[at] === segment) ? segment : "*"
    );
    return `${family.domain}:${wildcard.join("-")}`;
  }

  // Codes of unequal length: the run they all start with, and a `*` for the
  // rest of them.
  let shared = segments.length;
  for (const code of codes.slice(1)) {
    const other = code.split("-");
    let common = 0;
    while (common < shared && common < other.length && segments[common] === other[common]) common++;
    shared = common;
  }
  const prefix = segments.slice(0, shared).join("-");
  return `${family.domain}:${prefix === "" ? family.code : `${prefix}-*`}`;
}

// A group's states as the card names them: a handful read as a choice, and
// past that the count and the group's own word ("8 bricks").
function statesPhrase(group: VariantGroup): string {
  if (group.states.length <= 4) return group.states.join(" or ");
  const word = group.code ?? "variant";
  return `${group.states.length} ${word.endsWith("s") ? word : `${word}s`}`;
}

// The facings a family takes at placement, counted: a group the game's own
// properties fill stands for the four horizontal ones.
function orientationCount(groups: VariantGroup[]): number {
  return groups.reduce(
    (count, group) => count * (group.states[0] === "*" ? 4 : group.states.length),
    1
  );
}

// The codes the card lists for a family: one per choice its non-orientation
// groups offer, since a facing is chosen as the block is placed and the
// summary line already counts them. The codes stand as declared where a
// variant does not line up with the groups.
function listedCodes(family: Family, codes: string[]): string[] {
  const choices = codes.map((code) => choiceCode(family, code));
  if (choices.some((code) => code === null)) return codes;
  return [...new Set(choices as string[])];
}

// The card's Variants row: each display name once with the codes it covers,
// and a line summarising the choices the family offers. Orientation is
// chosen as a block is placed rather than picked, so it is counted in the
// summary and struck out of the codes, and a family whose only variation is
// orientation lists nothing. A family of one variant named as its page is has
// no row at all.
function variantFacts(
  family: Family,
  title: string
): { variants: { name: string; codes: string[] }[]; count: number; summary: string | null } {
  const grouped = new Map<string, string[]>();
  for (const variant of family.variants) {
    grouped.set(variant.name, [...(grouped.get(variant.name) ?? []), variant.code]);
  }
  const listed = [...grouped].map(([name, codes]) => ({ name, codes: listedCodes(family, codes) }));
  const count = family.variants.length;

  const only = listed[0];
  if (count === 1 && listed.length === 1 && only !== undefined && only.name === title) {
    return { variants: [], count, summary: null };
  }

  const choices = family.groups.filter((group) => !group.orientation && group.states.length > 1);
  const placements = family.groups.filter((group) => group.orientation);
  const parts = choices.map(statesPhrase);
  if (placements.length > 0) {
    parts.push(`in ${orientationCount(placements)} orientations chosen as you place it`);
  }

  return {
    // Where every variant is the same block turned another way, the summary
    // says so and the list of codes adds nothing.
    variants: choices.length === 0 && placements.length > 0 ? [] : listed,
    count,
    summary: parts.length > 0 ? parts.join(", ") : null
  };
}

const BODY_DIRS = ["structures", "blocks", "items"];

// One warning per hand-written body under `structures/`, `blocks/` or
// `items/` whose name is no page's slug. The slug a writer matches is the
// definition file's own path under `blocktypes/` or `itemtypes/`, a structure
// with two files of one stem carrying the whole path. A block or item withheld
// from the release counts as a page.
async function warnOrphanBodies(markdownDir: string, slugs: Set<string>, warnings: string[]): Promise<void> {
  for (const dir of BODY_DIRS) {
    let entries: string[];
    try {
      entries = await readdir(path.join(markdownDir, dir), { recursive: true });
    } catch {
      continue;
    }
    for (const entry of entries.sort()) {
      if (!entry.endsWith(".md")) continue;
      const slug = `${dir}/${entry.slice(0, -3).split(path.sep).join("/")}`;
      if (slugs.has(slug)) continue;
      warnings.push(`hand-written body matches no block or item: ${path.join(markdownDir, dir, entry)}`);
    }
  }
}

// The families a recipe's output names: those a concrete variant of which the
// output matches, and only where none does, those whose own codes carry a
// wildcard the output falls under, the patterns covering a group the game
// fills included. A page covering `moltencanal-straight-*` therefore stops
// carrying the recipes of the brick canal, a family of its own whose codes
// that wildcard also spans.
function outputFamilies(catalogue: Catalogue, recipe: Recipe): Family[] {
  const concrete = catalogue.families.filter((family) =>
    recipe.outputCodes.some((code) =>
      family.variants.some((variant) => matchesSelector(code, `${family.domain}:${variant.code}`))
    )
  );
  if (concrete.length > 0) return concrete;
  return catalogue.families.filter((family) => recipe.outputCodes.some((code) => matchesFamily(code, family)));
}

// The families every recipe of a key makes, worked out once: the page loop
// asks it of every family in turn, and a card entry and the recipe's own
// output row both take the page they link from here.
export type RecipeOutputs = ReadonlyMap<Recipe, Family[]>;

// A recipe whose output names this mod's own domain and no family of it is
// one warning: nothing links it, so the card entry and the output row read as
// plain text and the family it makes carries no "Made by" section.
export function recipeOutputs(catalogue: Catalogue, warnings: string[]): RecipeOutputs {
  const outputs = new Map<Recipe, Family[]>();
  for (const recipe of catalogue.recipes) {
    const families = outputFamilies(catalogue, recipe);
    if (families.length === 0 && outputCodeOf(recipe).startsWith(`${catalogue.domain}:`)) {
      warnings.push(`recipe output "${outputCodeOf(recipe)}" in ${recipe.file} names no page of ${catalogue.key}`);
    }
    outputs.set(recipe, families);
  }
  return outputs;
}

// The recipes a family's page carries: those that make it (Made by) and those
// an ingredient of which is it. The card names the output of each of the
// latter; the body draws only the ones whose output no page of the run
// answers, since the card already carries the rest.
interface FamilyRecipes {
  madeBy: Recipe[];
  usedIn: CardLink[];
  unpaged: Recipe[];
}

// What a recipe makes, as a card entry names it: the page of the family the
// output resolved to, else the code named as a vanilla one.
function outputEntry(context: RenderContext, recipe: Recipe, makes: Family[]): Named {
  const target = makes[0];
  if (target === undefined) return nameForCode(context, outputCodeOf(recipe));
  return { text: titleOf(context, target), slug: context.slugs.get(target) ?? null };
}

// What a recipe makes, as its own output row names it: the words the code's
// lang entry gives, and the page the card entry links, so the two never
// disagree about whether the output has one.
function outputNamed(context: RenderContext, recipe: Recipe, makes: Family[]): Named {
  const named = nameForCode(context, outputCodeOf(recipe));
  const target = makes[0];
  if (target === undefined) return named;
  return { text: named.text, slug: context.slugs.get(target) ?? null };
}

function recipesForFamily(context: RenderContext, family: Family, outputs: RecipeOutputs): FamilyRecipes {
  const madeBy: Recipe[] = [];
  const usedIn: CardLink[] = [];
  const unpaged: Recipe[] = [];
  for (const recipe of context.catalogue.recipes) {
    const makes = outputs.get(recipe) ?? [];
    if (makes.includes(family)) {
      madeBy.push(recipe);
      continue;
    }
    const used = recipe.ingredients.some((ingredient) => matchesFamily(ingredient.code, family));
    if (!used) continue;
    const named = outputEntry(context, recipe, makes);
    if (named.slug === null && named.route === undefined) unpaged.push(recipe);
    const entry = cardLink(named);
    if (!usedIn.some((other) => other.slug === entry.slug && other.title === entry.title)) usedIn.push(entry);
  }
  return { madeBy, usedIn, unpaged };
}

// How a family's recipes are drawn: recipes laid out alike that differ only
// in which variant of one family they make are one table, with the ingredient
// that decides named in its own cell and in the output row.
interface RecipeRun {
  recipe: Recipe;
  collapsed?: Collapsed;
}

// Two recipes are one table when they are laid out alike: the same kind and
// grid, and ingredients of the same families cell for cell. An ingredient the
// pattern never places is left out, since no cell of either table shows it.
function shapeKey(context: RenderContext, recipe: Recipe): string {
  const cells = shownIngredients(recipe)
    .map((ingredient) => `${ingredient.symbol ?? ""}:${familyKeyOf(context, ingredient.code)}:${ingredient.quantity}`)
    .sort()
    .join(",");
  return [recipe.kind, (recipe.pattern ?? []).join("|"), cells].join("\u0000");
}

// Everything a recipe's drawing and its totals line say, as a key: two
// recipes with one key render the same table twice, whatever else their JSON
// declares, so only the first of them is drawn.
function drawKey(context: RenderContext, recipe: Recipe): string {
  const cells = shownIngredients(recipe).map((ingredient) =>
    [
      ingredient.symbol ?? "",
      ingredient.code,
      ingredient.allowedVariants.join(","),
      ingredient.quantity,
      ingredient.litres ?? "",
      ingredient.isTool
    ].join(":")
  );
  return [shapeKey(context, recipe), outputCodeOf(recipe), recipe.outputQuantity, ...cells].join("\u0000");
}

// The ingredient that decides which variant a run of alike grid recipes
// makes. Undefined when they make one thing, make things of different
// families, or differ in more cells than one.
function collapseOf(context: RenderContext, recipes: Recipe[]): Collapsed | undefined {
  const first = recipes[0];
  if (first === undefined || first.kind !== "grid") return undefined;
  if (new Set(recipes.map(outputCodeOf)).size < 2) return undefined;
  if (new Set(recipes.map((recipe) => familyKeyOf(context, outputCodeOf(recipe)))).size !== 1) return undefined;

  const varying = shownIngredients(first).filter((ingredient) =>
    recipes.some((recipe) =>
      shownIngredients(recipe).every(
        (entry) => entry.symbol !== ingredient.symbol || entry.code !== ingredient.code
      )
    )
  );
  const deciding = varying[0];
  if (varying.length !== 1 || deciding === undefined) return undefined;
  return {
    symbol: deciding.symbol,
    ingredient: familyNameForCode(context, deciding.code),
    output: familyNameForCode(context, outputCodeOf(first))
  };
}

function recipeRuns(context: RenderContext, madeBy: Recipe[]): RecipeRun[] {
  const drawn = new Map<string, Recipe>();
  for (const recipe of madeBy) {
    const key = drawKey(context, recipe);
    if (!drawn.has(key)) drawn.set(key, recipe);
  }
  const groups = new Map<string, Recipe[]>();
  for (const recipe of drawn.values()) {
    const key = shapeKey(context, recipe);
    groups.set(key, [...(groups.get(key) ?? []), recipe]);
  }
  const runs: RecipeRun[] = [];
  for (const recipes of groups.values()) {
    const first = recipes[0];
    if (first === undefined) continue;
    const collapsed = recipes.length > 1 ? collapseOf(context, recipes) : undefined;
    if (collapsed !== undefined) runs.push({ recipe: first, collapsed });
    else for (const recipe of recipes) runs.push({ recipe });
  }
  return runs;
}

// The "Made by" section of a family's page: every run's own markup (a table
// for a grid, a line otherwise), each with the line that adds it up, and the
// note that the amounts are the mod's defaults. A page with one recipe needs
// no caption over it, since the heading already names what it makes. Empty
// when no recipe makes the family.
function madeByMarkdown(context: RenderContext, runs: RecipeRun[], outputs: RecipeOutputs): string {
  if (runs.length === 0) return "";
  return `## Made by\n\n${recipeRunsHtml(context, runs, outputs)}\n${defaultsNoteHtml(context)}\n`;
}

// Every run's markup with the line that adds it up, one after another.
function recipeRunsHtml(context: RenderContext, runs: RecipeRun[], outputs: RecipeOutputs, bench?: string): string {
  // The siblings a caption tells apart are the tables actually drawn: two
  // recipes that render alike are one table and need no caption between them.
  const siblings = runs.map((run) => run.recipe);
  return runs
    .map((run) => {
      const caption =
        runs.length < 2
          ? bench === undefined
            ? null
            : fill(STRINGS.machinePage.benchCaption, { name: bench })
          : run.collapsed !== undefined
            ? run.collapsed.output.text
            : captionOf(context, run.recipe, siblings);
      const view: RecipeView = {
        caption,
        ...(run.collapsed !== undefined
          ? { collapsed: run.collapsed }
          : { output: outputNamed(context, run.recipe, outputs.get(run.recipe) ?? []) })
      };
      return `${renderRecipe(context, run.recipe, view)}\n${totalsHtml(context, run.recipe, view)}`;
    })
    .join("\n");
}

// The "Built in place" section of a block raised stage by stage: one row per
// stage in build order, the stage that rises with the block and takes nothing
// included, then the line that adds every stage up. Empty for a block that is
// not built in place, and for one whose stages all take nothing.
function constructionMarkdown(context: RenderContext, family: Family): string {
  const stages = family.construction ?? [];
  if (!stages.some((stage) => stage.stacks.length > 0)) return "";
  const rows = stages
    .map((stage, index) => {
      const stacks = stage.stacks.map((stack) => stackHtml(context, stack)).join(", ");
      return `<tr><td>${index + 1}</td><td>${stacks === "" ? "none" : stacks}</td></tr>`;
    })
    .join("");
  return (
    `## Built in place\n\n` +
    `<table class="construction"><thead><tr><th>Stage</th><th>Materials</th></tr></thead>` +
    `<tbody>${rows}</tbody></table>\n${stagesTotalsHtml(context, stages)}\n` +
    `${defaultsNoteHtml(context)}\n`
  );
}

// The "Used in" section: the recipes this family feeds whose output has no
// page of its own, drawn in full, since the card can only name what it links.
// Empty when every output the family feeds has a page.
function usedInMarkdown(context: RenderContext, unpaged: Recipe[]): string {
  if (unpaged.length === 0) return "";
  const recipes = unpaged
    .map((recipe) => `${renderRecipe(context, recipe)}\n${totalsHtml(context, recipe)}`)
    .join("\n");
  return `## Used in\n\n${recipes}\n`;
}

// One gallery picture: a variant's own view, or, with `selectiveElements`,
// the family's representative with only those shape elements kept. Shares
// figureMaker's fallback for a variant the tool's own expansion does not
// know; unlike figureMaker, one failure never disables the rest of the
// gallery, since the page already has its own figure above it.
async function galleryFigure(
  options: PlanOptions,
  family: Family,
  variant: string | null,
  title: string,
  selectiveElements?: string[]
): Promise<string> {
  let result: RenderResult =
    family.kind === "item"
      ? await renderItem(family.file, variant, options.renders)
      : await renderBlock(family.file, variant, options.renders, selectiveElements);
  if (result.kind === "failed" && NO_SUCH_VARIANT.test(result.message)) {
    result =
      family.kind === "item"
        ? await renderItem(family.file, null, options.renders)
        : await renderBlock(family.file, null, options.renders, selectiveElements);
  }
  if (result.kind !== "ok") {
    if (result.kind === "failed") {
      options.warnings.push(`gallery render "${family.domain}:${family.code}" (${title}): ${result.message}`);
    }
    return "";
  }
  const { render } = result;
  for (const warning of render.warnings) {
    options.warnings.push(`gallery render "${family.domain}:${family.code}" (${title}): ${warning}`);
  }
  return family.kind === "item" ? itemFigure(render, title) : renderFigure(render, title, options.renders.views);
}

// A `[[Title]]` in a `gallery_made_by:` line, resolved here rather than left
// for the markdown chain: the line lands inside a `<table>` this generator
// already builds as raw HTML, and the chain's own wiki-link pass never
// parses markdown inside one. Only a family of this key's own catalogue
// answers; a target it names none of is left as plain text and warns.
const GALLERY_LINK = /\[\[([^\]]+)\]\]/g;

function galleryLinkedMarkdown(context: RenderContext, text: string, warnings: string[]): string {
  const parts: string[] = [];
  let last = 0;
  for (const match of text.matchAll(GALLERY_LINK)) {
    const target = match[1] ?? "";
    const at = match.index ?? 0;
    parts.push(escapeHtml(text.slice(last, at)));
    last = at + match[0].length;
    const wanted = target.trim().toLowerCase();
    const family = context.catalogue.families.find((entry) => titleOf(context, entry).toLowerCase() === wanted);
    if (family === undefined) {
      warnings.push(`gallery_made_by names no page: "[[${target}]]"`);
      parts.push(escapeHtml(target));
      continue;
    }
    parts.push(link(context, { text: titleOf(context, family), slug: context.slugs.get(family) ?? null }));
  }
  parts.push(escapeHtml(text.slice(last)));
  return parts.join("");
}

// The states of `groupCode`'s own variant group, each read off the concrete
// variant that keeps the family's representative in every other group: a
// pattern's `type` group collapses eight states to eight rows, one wood kept
// through all of them (the representative's own). Null when the family
// carries no such group, or none of its states resolve to a real variant,
// which warns and leaves the gallery uncollapsed.
function collapsedVariants(
  family: Family,
  groupCode: string,
  warnings: string[]
): { code: string; name: string }[] | null {
  const groups = family.groups.filter((entry) => entry.states.length > 0);
  const at = groups.findIndex((entry) => entry.code === groupCode);
  const group = groups[at];
  if (group === undefined) {
    warnings.push(`gallery_group "${groupCode}" of ${family.domain}:${family.code} names no variant group`);
    return null;
  }
  const tail = family.representative.slice(family.code.length).replace(/^-/, "");
  const segments = tail === "" ? [] : tail.split("-");
  const rows: { code: string; name: string }[] = [];
  for (const state of group.states) {
    const own = [...segments];
    own[at] = state;
    const code = [family.code, ...own].join("-");
    const variant = family.variants.find((entry) => entry.code === code);
    if (variant !== undefined) rows.push(variant);
  }
  if (rows.length === 0) {
    warnings.push(`gallery_group "${groupCode}" of ${family.domain}:${family.code} matches no variant`);
    return null;
  }
  return rows;
}

// The cell a mold's size takes, as the "Used in" cell of a casting pattern's
// gallery row names it.
const MOLD_CELLS: Record<MoldSpec["size"], string> = { cell: "the sand casting cell", longcell: "the long cell" };

// What a mold casts: the item or block its cavity fills, linked, and the
// station its size names.
function castsMarkdown(context: RenderContext, mold: MoldSpec): string {
  return `Casts ${link(context, nameForCode(context, mold.output.code))} at ${MOLD_CELLS[mold.size]}.`;
}

// One row of a "gallery: variants" table: the variant's own picture and
// name, the recipes that make it (or, absent one, the `gallery_made_by`
// line) and, named by what they make, the recipes it feeds and, for a
// casting pattern, what it casts.
async function variantRow(
  context: RenderContext,
  family: Family,
  variant: { code: string; name: string },
  outputs: RecipeOutputs,
  options: PlanOptions,
  madeByFallback: string | null
): Promise<string> {
  const code = `${family.domain}:${variant.code}`;
  const figure = await galleryFigure(options, family, variant.code, variant.name);
  const madeBy = context.catalogue.recipes.filter((recipe) =>
    recipe.outputCodes.some((code_) => matchesSelector(code_, code))
  );
  const usedIn = context.catalogue.recipes.filter((recipe) =>
    recipe.ingredients.some((ingredient) => matchesSelector(ingredient.code, code))
  );
  const madeByHtml =
    madeBy.length > 0
      ? madeBy.map((recipe) => `${renderRecipe(context, recipe)}${totalsHtml(context, recipe)}`).join("")
      : madeByFallback !== null
        ? galleryLinkedMarkdown(context, madeByFallback, options.warnings)
        : "";
  const mold = family.molds[variant.code] ?? null;
  const usedInHtml = [
    usedIn.map((recipe) => link(context, outputEntry(context, recipe, outputs.get(recipe) ?? []))).join(", "),
    mold !== null ? castsMarkdown(context, mold) : ""
  ]
    .filter((part) => part !== "")
    .join(" ");
  return (
    `<tr><td>${figure}</td><td>${escapeHtml(variant.name)}</td>` +
    `<td>${madeByHtml}</td><td>${usedInHtml}</td></tr>`
  );
}

// The "Gallery" section of a page asking for `gallery: variants`: every
// variant of the family drawn on its own, with what makes it and what it
// feeds. Meant for a family whose variants are each their own recipe's
// output (a pattern, a diagram), rather than one representative the page
// shows above. `gallery_group` collapses the rows to one state of that
// group, the family's own representative standing in for its other states;
// `gallery_made_by` fills the Made by cell of a row no recipe answers.
async function variantsGalleryMarkdown(
  context: RenderContext,
  family: Family,
  gallery: Extract<Gallery, { kind: "variants" }>,
  outputs: RecipeOutputs,
  options: PlanOptions
): Promise<string> {
  const variants =
    gallery.group !== null
      ? (collapsedVariants(family, gallery.group, options.warnings) ?? family.variants)
      : family.variants;
  const rows: string[] = [];
  for (const variant of variants) {
    rows.push(await variantRow(context, family, variant, outputs, options, gallery.madeBy));
  }
  return (
    `## Gallery\n\n<table class="gallery"><thead><tr><th>Picture</th><th>Name</th>` +
    `<th>Made by</th><th>Used in</th></tr></thead><tbody>${rows.join("")}</tbody></table>\n`
  );
}

// The "Gallery" section of a page asking for `gallery: elements`: the
// family's representative drawn once per entry, with only that entry's shape
// elements kept, beside the item or block those elements produce. Meant for a
// shape that carries one filling group per pattern impression (a casting
// cell, a mould bed).
async function elementsGalleryMarkdown(
  context: RenderContext,
  family: Family,
  gallery: Extract<Gallery, { kind: "elements" }>,
  options: PlanOptions
): Promise<string> {
  const variant = variantFor(family);
  const rows: string[] = [];
  for (const entry of gallery.entries) {
    const figure = await galleryFigure(options, family, variant, entry.label, entry.elements);
    const product = entry.product === "" ? "" : link(context, nameForCode(context, entry.product));
    rows.push(`<tr><td>${figure}</td><td>${escapeHtml(entry.label)}</td><td>${product}</td></tr>`);
  }
  return (
    `## Gallery\n\n<table class="gallery"><thead><tr><th>Picture</th><th>Label</th>` +
    `<th>Product</th></tr></thead><tbody>${rows.join("")}</tbody></table>\n`
  );
}

function group(title: string, links: CardLink[]): CardGroup[] {
  return links.length > 0 ? [{ title, links }] : [];
}

// A named code as a card entry: a page of this key by its slug, a page of
// another key by its whole route, a vanilla name by neither.
function cardLink(named: Named): CardLink {
  return {
    slug: named.slug ?? "",
    title: named.text,
    ...(named.route !== undefined ? { route: named.route } : {})
  };
}

// A page and the family it was generated from, so a mechanic's card can name
// the pages its selectors reach.
interface FamilyPage {
  page: PlannedPage;
  family: Family;
}

// The card of a mechanic page: what it covers, one group per kind of page,
// each list by title. A reader lands on the mechanic and walks from here to
// the pages it explains.
function mechanicCard(mechanic: Pick<Mechanic, "covers">, pages: FamilyPage[]): Card {
  const covered = pages.filter((entry) =>
    mechanic.covers.some((selector) => matchesFamily(selector, entry.family))
  );
  const byKind = (kind: PageKind): CardLink[] =>
    covered
      .filter((entry) => entry.page.kind === kind)
      .map((entry) => ({ slug: entry.page.slug, title: entry.page.title }))
      .filter((link, at, all) => all.findIndex((other) => other.slug === link.slug) === at)
      .sort((a, b) => a.title.localeCompare(b.title));

  return {
    groups: [
      ...group(STRINGS.groups.structures, byKind("structure")),
      ...group(STRINGS.groups.megablocks, byKind("megablock")),
      ...group(STRINGS.groups.blocks, byKind("block")),
      ...group(STRINGS.groups.items, byKind("item"))
    ]
  };
}

// Whether a selector accepts this family and nothing else. A cell of an
// "air or X" list is one the structure leaves open, not one the block fills,
// so it is never counted against the block.
function isSoleBlock(catalogue: Catalogue, selector: string): boolean {
  return alternatives(selector).length === 1 && familiesForSelector(catalogue, selector).length === 1;
}

// The structures a family fills cells in, with the count of cells per
// structure. A family the layout only admits as one alternative of a cell
// stands in the structure without filling a stated number of cells.
function partOf(context: RenderContext, family: Family, structures: StructurePage[]): CardLink[] {
  const links: CardLink[] = [];
  for (const owner of structures) {
    const structure = owner.family.structure;
    if (structure === null) continue;
    let count = 0;
    let stands = false;
    for (const selector of Object.keys(structure.blockNumbers)) {
      if (!matchesFamily(selector, family)) continue;
      if (isSoleBlock(context.catalogue, selector)) count += cellCount(structure, selector);
      else if (cellCount(structure, selector) > 0) stands = true;
    }
    if (count > 0) links.push({ slug: owner.slug, title: owner.title, count });
    else if (stands) links.push({ slug: owner.slug, title: owner.title, note: "stands in" });
  }
  return links;
}

// How the card names the station a family's recipes are worked at: one line
// per station, however many recipes there are.
const STATION_NAMES: Record<RecipeKind, { one: string; many: string }> = {
  grid: { one: "Grid recipe", many: "grid recipes" },
  smithing: { one: "Smithing recipe", many: "smithing recipes" },
  clayforming: { one: "Clay forming", many: "clay-forming recipes" },
  knapping: { one: "Knapping", many: "knapping recipes" },
  barrel: { one: "Barrel recipe", many: "barrel recipes" },
  alloy: { one: "Alloy recipe", many: "alloy recipes" }
};

const COUNT_WORDS = ["", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten"];

// The card's "Made by" list: one entry per station, and one for a block
// raised in place, each pointing at the section of the article that draws it.
function madeByGroup(runs: RecipeRun[], builtInPlace: boolean): CardLink[] {
  const counts = new Map<RecipeKind, number>();
  for (const run of runs) counts.set(run.recipe.kind, (counts.get(run.recipe.kind) ?? 0) + 1);

  const links: CardLink[] = [];
  for (const [kind, count] of counts) {
    const names = STATION_NAMES[kind];
    const title = count === 1 ? names.one : `${COUNT_WORDS[count] ?? String(count)} ${names.many}`;
    links.push({ slug: "", title, anchor: "#made-by" });
  }
  if (builtInPlace) links.push({ slug: "", title: "Built in place", anchor: "#built-in-place" });
  return links;
}

function mechanicsFor(mechanics: Mechanic[], family: Family): CardLink[] {
  return mechanics
    .filter((mechanic) => mechanic.covers.some((selector) => matchesFamily(selector, family)))
    .map((mechanic) => ({ slug: mechanic.slug, title: mechanic.title }));
}

// The cards' lists of the pages that explain a family: its mechanics, and on a
// key with design docs those titled Guides and the design pages covering it
// as a second list.
function coverGroups(mechanics: Mechanic[], design: DesignPage[] | null, family: Family): CardGroup[] {
  if (design === null) return group(STRINGS.groups.mechanics, mechanicsFor(mechanics, family));
  const designs = design
    .filter((page) => page.covers.some((selector) => matchesFamily(selector, family)))
    .map((page) => ({ slug: designSlug(page), title: page.title }));
  return [
    ...group(STRINGS.groups.guides, mechanicsFor(mechanics, family)),
    ...group(STRINGS.groups.design, designs)
  ];
}

// The box a set of cells claims around a block as [across, deep, high], the
// block's own cell counted.
function spansOf(cells: Cell[]): [number, number, number] {
  const all = [{ x: 0, y: 0, z: 0 }, ...cells];
  const span = (pick: (cell: Cell) => number): number => Math.max(...all.map(pick)) - Math.min(...all.map(pick)) + 1;
  return [span((cell) => cell.x), span((cell) => cell.z), span((cell) => cell.y)];
}

// That box as "w x l x h". Null for a block that claims no cells.
function boxOf(cells: Cell[]): string | null {
  return cells.length === 0 ? null : spansOf(cells).join(" x ");
}

// The box of one block's own cells: its layouts' where it is laid by layouts, else its fillers'. Null as pageSize is.
function blockSize(family: Family): string | null {
  if (family.layouts.length === 0) return boxOf(fillerCells(family));
  const boxes = new Set(family.layouts.map((cells) => (cells === null ? null : spansOf(cells).join(" x "))));
  return boxes.size === 1 ? [...boxes][0]! : null;
}

// The size of a machine or station page: the largest structure of its blocks, else the largest box of the cells they
// claim, else one block. A block laid by layouts claims their cells, any other its fillers. Null where a layout has no
// file, or the layouts of one block give different boxes.
function pageSize(families: Family[]): string | null {
  const volume = (cells: Cell[]): number => spansOf(cells).reduce((product, side) => product * side, 1);
  const largest = (sets: Cell[][]): Cell[] | undefined =>
    sets.filter((cells) => cells.length > 0).sort((a, b) => volume(b) - volume(a))[0];
  const structure = largest(families.map((family) => family.structure?.offsets ?? []));
  if (structure !== undefined) return boxOf(structure);
  const claimed: Cell[][] = [];
  for (const family of families) {
    const layouts = family.layouts.map((cells) => (cells === null ? null : spansOf(cells).join()));
    if (layouts.includes(null) || new Set(layouts).size > 1) return null;
    claimed.push(family.layouts[0] ?? fillerCells(family));
  }
  return spansOf(largest(claimed) ?? []).join(" x ");
}

// The cells a megablock claims: those it declares for every variant, else the
// first set it declares per type.
function fillerCells(family: Family): Cell[] {
  if (family.fillerOffsets.length > 0) return family.fillerOffsets;
  return Object.values(family.fillerOffsetsByType)[0] ?? [];
}

// Whether a family is a plain block: one a machine's drive cell could take,
// as opposed to a machine, a megablock or a structure's own starter.
function isPlainBlock(family: Family): boolean {
  return (
    family.kind === "block" &&
    family.structure === null &&
    family.submachineOffset === null &&
    !isMegablock(family)
  );
}

// What a machine drives and what drives it. The blocktype names the cell its
// sub-machine sits in and not what may fill it, so the pairing is the folder
// the definition files share: ppex files its engines and their sub-machines
// under `engine/`, and iiex does the same.
function driveLinks(
  context: RenderContext,
  family: Family
): { drives: CardLink[]; drivenBy: CardLink[] } {
  const folder = folderOf(family.relPath);
  if (folder === null) return { drives: [], drivenBy: [] };
  const neighbours = context.catalogue.families.filter(
    (other) => other !== family && folderOf(other.relPath) === folder
  );
  const linkTo = (other: Family): CardLink => ({
    slug: context.slugs.get(other) ?? "",
    title: titleOf(context, other)
  });

  if (family.submachineOffset !== null) {
    return { drives: neighbours.filter(isPlainBlock).map(linkTo), drivenBy: [] };
  }
  if (!isPlainBlock(family)) return { drives: [], drivenBy: [] };
  return {
    drives: [],
    drivenBy: neighbours.filter((other) => other.submachineOffset !== null).map(linkTo)
  };
}

// The card of a block, megablock or item page: the family's own facts, the
// structures it is part of, the recipes that make it (pointing at the
// article's own "Made by" section), the outputs it feeds and the mechanics
// that explain it.
function familyCard(
  context: RenderContext,
  family: Family,
  structures: StructurePage[],
  mechanics: Mechanic[],
  recipes: FamilyRecipes,
  runs: RecipeRun[],
  design: DesignPage[] | null
): Card {
  const madeBy = madeByGroup(runs, constructionMarkdown(context, family) !== "");

  const variants = variantFacts(family, titleOf(context, family));
  const drive = driveLinks(context, family);
  const offset = family.submachineOffset;

  return {
    facts: {
      id: familyId(family),
      variants: variants.variants,
      variantCount: variants.count,
      variantSummary: variants.summary,
      stack: family.stackSize,
      material: family.material,
      miningTier: family.miningTier,
      durability: family.durability,
      toolTier: family.toolTier,
      attackPower: family.attackPower,
      miningSpeed: family.miningSpeed,
      size: blockSize(family),
      driveCell: offset === null ? null : `${offset.x},${offset.y},${offset.z}`
    },
    groups: [
      ...group(STRINGS.groups.partOf, partOf(context, family, structures)),
      ...group(STRINGS.groups.madeBy, madeBy),
      ...group(STRINGS.groups.drives, drive.drives),
      ...group(STRINGS.groups.drivenBy, drive.drivenBy),
      ...group(STRINGS.groups.usedIn, recipes.usedIn),
      ...coverGroups(mechanics, design, family)
    ]
  };
}

// The card of a structure page: the block that starts it, the mechanics that
// explain it, and the block families its layout asks for.
function structureCard(
  context: RenderContext,
  page: StructurePage,
  mechanics: Mechanic[],
  design: DesignPage[] | null
): Card {
  const family = page.family;
  const structure = family.structure;
  const materials: CardLink[] = [];
  const seen = new Set<string>();
  // A row the materials table warns about warns once, from the table.
  const spare: string[] = [];
  const add = (entry: CardLink): void => {
    const at = `${entry.route ?? entry.slug}\u0000${entry.title}`;
    if (seen.has(at)) return;
    seen.add(at);
    materials.push(entry);
  };
  for (const selector of structure === null ? [] : materialSelectors(structure)) {
    // A row standing for several families is one entry reading as the table's
    // own cell does, linked to the page that explains "any".
    const row = materialsRow(materialNames(context, selector, null, spare));
    if (row?.kind === "any") {
      add({ slug: context.notationSlug ?? "", title: `any ${row.text}` });
      continue;
    }
    for (const owner of familiesForSelector(context.catalogue, selector)) {
      if (owner === family) continue;
      const slug = context.slugs.get(owner);
      if (slug === undefined) continue;
      add({ slug, title: titleOf(context, owner) });
    }
    for (const other of foreignForSelector(context, selector)) {
      add({ slug: other.slug, title: other.title, route: other.route });
    }
  }

  const size = structure === null ? null : boxOf(structure.offsets);

  return {
    ...(size !== null ? { facts: { size } } : {}),
    groups: [
      ...group("Starter block", [{ slug: context.slugs.get(family) ?? "", title: titleOf(context, family) }]),
      ...coverGroups(mechanics, design, family),
      ...group("Materials", materials)
    ]
  };
}

// The family's own description. A block that starts a structure already says
// so in the line above, so a description that names the same structure would
// repeat it and link it twice; it is left out.
function descriptionMarkdown(family: Family, startsStructure: string | null): string {
  const description = family.description;
  if (description === null) return "";
  if (startsStructure !== null && description.toLowerCase().includes(startsStructure.toLowerCase())) return "";
  // Variants that describe themselves differently each get their line: one
  // page covers a raw crucible and a full one, and each says what it is.
  if (family.descriptions.length > 1) {
    const lines = family.descriptions
      .map((entry) => `<li><strong>${escapeHtml(entry.name)}</strong>: ${escapeHtml(entry.text.trim())}</li>`)
      .join("");
    return `<ul class="description-states">${lines}</ul>\n`;
  }
  return `${description.trim()}\n`;
}

// The key a hint is worked with. The game draws a block's help beside a mouse
// button and the lang line carries only the words, so the line is printed
// with the key the game shows it under.
const DEFAULT_INPUT = "right-click";

// One `blockhelp-` line as the page prints it: "Hold to open the hatch"
// becomes "Hold right-click to open the hatch", and a bare verb its own
// input. A line that already names a key is left as the mod wrote it.
export function hintText(hint: string): string {
  const trimmed = hint.trim();
  if (trimmed === "") return trimmed;
  if (/\b(click|sneak|ctrl|shift|press)\b/i.test(trimmed)) return trimmed;
  const held = /^hold\s+to\s+(.+)$/i.exec(trimmed);
  if (held?.[1] !== undefined) return `Hold ${DEFAULT_INPUT} to ${held[1]}`;
  const verb = trimmed.charAt(0).toLowerCase() + trimmed.slice(1);
  return `Right-click to ${verb}`;
}

// The family's interaction lines, as the page's "Interaction" list.
function hintsMarkdown(hints: string[]): string {
  if (hints.length === 0) return "";
  return `## Interaction\n\n${hints.map((hint) => `- ${hintText(hint)}`).join("\n")}\n`;
}

// The interaction lines a family's page prints: the keys its own body claims,
// in the order the body lists them, then the `blockhelp-` lines whose key
// names the family's code. A claimed key the mod's lang does not carry is one
// warning naming the body.
function planHints(options: PlanOptions, written: Map<Family, WrittenBody>): Map<Family, string[]> {
  const { catalogue } = options;
  const claimed = new Set<string>();
  const hints = new Map<Family, string[]>();

  for (const family of catalogue.families) {
    const lines: string[] = [];
    for (const key of written.get(family)?.hints ?? []) {
      const value = catalogue.lang[key];
      if (value === undefined) {
        options.warnings.push(
          `hand-written body ${slugOf(family)}.md claims interaction hint "${key}", ` +
            `which ${catalogue.domain} carries no line for`
        );
        continue;
      }
      claimed.add(key);
      lines.push(value);
    }
    for (const hint of family.hints) if (!lines.includes(hint)) lines.push(hint);
    hints.set(family, lines);
  }

  const orphans = hintKeys(catalogue.lang).filter(
    (key) =>
      !claimed.has(key) &&
      ![...catalogue.families, ...(catalogue.held ?? [])].some(
        (family) =>
          family.kind === "block" &&
          hintNamesCodes(key, [family.code, ...family.variants.map((variant) => variant.code)])
      )
  );
  if (orphans.length > 0) {
    options.warnings.push(
      `interaction hints in ${catalogue.domain} reach no page: ${orphans.join(", ")}; ` +
        `a page's body claims a key with "hints:"`
    );
  }
  return hints;
}

// A structure and the page it gets: its title, which a writer sets in the
// frontmatter of the hand-written body, and that body.
export interface StructurePage {
  family: Family;
  slug: string;
  title: string;
  // The place the writers give the structure in the mod's progression, which
  // the covering mechanic's order cannot always settle; null when the body
  // names none.
  order: number | null;
  body: string;
}

// The variant the tool draws a family by, or null when the choice is the
// tool's: it turns an oriented family to the facing a picture shows, and it
// resolves a family whose codes carry a `*` the game's own properties fill.
export function variantFor(family: Family): string | null {
  if (family.oriented || family.representative.includes("*")) return null;
  return family.representative;
}

// The tool's answer when the code it was handed names no variant of the file.
export const NO_SUCH_VARIANT = /no such variant/;

// Asks the shape tool for one family's picture: a block's views, an item's
// icon. A tool that knows neither command stops that kind's renders for the
// key after one warning, so the build still completes and every other page is
// built.
function figureMaker(
  options: PlanOptions,
  drawn: Map<Family, Drawing>
): (family: Family, title: string) => Promise<string> {
  const disabled = new Set<string>();
  return async (family, title) => {
    const drawing = drawn.get(family);
    if (drawing !== undefined && options.shapes !== undefined) {
      return drawingFigure(options, options.shapes, family, title, drawing.file, drawing.selective);
    }
    const command = family.kind === "item" ? "item" : "block";
    if (disabled.has(command)) return "";
    const draw = family.kind === "item" ? renderItem : renderBlock;
    let result = await draw(family.file, variantFor(family), options.renders);
    // The tool expands a family's codes from the game's own properties and so
    // knows variants this catalogue cannot name; when the code it was handed
    // is none of them, its own choice stands.
    if (result.kind === "failed" && NO_SUCH_VARIANT.test(result.message)) {
      result = await draw(family.file, null, options.renders);
    }
    if (result.kind === "unsupported") {
      disabled.add(command);
      pictureProblem(options, `no ${command} renders for ${options.key}: the shape tool has no "${command}" command`);
      return "";
    }
    if (result.kind === "failed") {
      pictureProblem(options, `${command} render failed for ${family.domain}:${family.code}: ${result.message}`);
      return "";
    }
    const { render } = result;
    for (const warning of render.warnings) {
      options.warnings.push(`${command} render "${family.domain}:${family.code}": ${warning}`);
    }
    if (render.missingTextures.length > 0) {
      options.warnings.push(
        `${command} render "${family.domain}:${family.code}": missing textures ${render.missingTextures.join(", ")}`
      );
    }
    return family.kind === "item" ? itemFigure(render, title) : renderFigure(render, title, options.renders.views);
  };
}

// A listed page's picture: the drawing through the shape tool, in the markup
// the tool's own block or item render would be shown in. An item shows its
// iso alone.
async function drawingFigure(
  options: PlanOptions,
  shapes: ShapeOptions,
  family: Family,
  title: string,
  file: string,
  selective: string[] | undefined
): Promise<string> {
  const views = family.kind === "item" ? "iso" : options.renders.views;
  try {
    const render = await renderDrawing(file, views, { ...shapes, warnings: options.warnings }, selective ?? (await gameSelection(family)));
    if (render.missingTextures.length > 0) {
      options.warnings.push(
        `drawing "${file}" of ${family.domain}:${family.code}: missing textures ${render.missingTextures.join(", ")}`
      );
    }
    return family.kind === "item" ? itemFigure(render, title) : renderFigure(render, title, views);
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    pictureProblem(options, `drawing render failed for ${family.domain}:${family.code}: ${message}`);
    return "";
  }
}

// The elements the game draws a single block by. A drawing holds every part a variant of the block may
// take; the game's `selectiveElements` pick the ones it draws. A family claiming filler cells is one block
// of a machine whose drawing holds the other blocks' parts too, and is drawn whole.
async function gameSelection(family: Family): Promise<string[]> {
  if (family.fillerOffsets.length > 0 || family.structure !== null) return [];
  const definition = await readFile(family.file, "utf8").catch(() => "");
  return selectiveElementsOf(definition, domainOf(family.representative).bare);
}

// A shape file a page is drawn from, and the `selectiveElements` patterns its row names for it;
// a row naming none is drawn by the elements the game's blocktype keeps.
interface Drawing {
  file: string;
  selective?: string[];
}

// The family pages that take their pictures from a drawing, by family. A row
// reads `<path>` or `<path> selective=<pattern>,<pattern>`, and names a page, or on a page of the key's page table `<page>#<state>`; a row
// naming such a page alone draws only its first family. A row whose slug is no
// page of the key, whose state is none of the page's, or whose drawing is not
// a file of the key's shape folders, is an error naming the row.
async function resolveDrawings(
  options: PlanOptions,
  names: KeyNames,
  pageSlugs: Set<string>
): Promise<Map<Family, Drawing>> {
  const errors = options.errors ?? options.warnings;
  const drawn = new Map<Family, Drawing>();
  const dirs = options.shapes?.shapeDirs ?? null;
  for (const [slug, value] of Object.entries(names.drawings)) {
    const row = `${options.markdownRel}/_drawings.md: ${slug}: ${value}`;
    const [rel = "", ...flags] = value.trim().split(/\s+/);
    const listed = flags.find((flag) => flag.startsWith("selective="));
    if (flags.length > (listed === undefined ? 0 : 1)) {
      errors.push(`${row}: a row is a path and at most selective=<pattern>,...`);
      continue;
    }
    const selective = listed === undefined ? undefined : listed.slice("selective=".length).split(",").filter((pattern) => pattern !== "");
    const [address = "", state] = slug.split("#");
    const entry = names.table?.find((page) => page.address === address);
    if (!pageSlugs.has(address) || (state !== undefined && entry?.page.states.some(({ id }) => id === state) !== true)) {
      errors.push(`${row}: the key has no page "${slug}"`);
      continue;
    }
    const resolved = dirs === null ? null : await resolveShapeFile(rel, dirs);
    const file = resolved !== null && "path" in resolved ? resolved.path : null;
    const found = file === null ? false : await stat(file).then((entry) => entry.isFile(), () => false);
    if (file === null || !found) {
      errors.push(`${row}: the drawing is missing`);
      continue;
    }
    const families =
      entry === undefined
        ? [...names.slugs].flatMap(([family, own]) => (own === address ? [family] : []))
        : state === undefined
          ? entry.families.slice(0, 1)
          : entry.families.filter((family) => entry.stateOf.get(family) === state);
    for (const family of families) drawn.set(family, selective === undefined ? { file } : { file, selective });
  }
  return drawn;
}

function aliasesOf(family: Family, title: string): { aliases?: string[] } {
  const names = family.variants
    .filter((variant) => variant.langKey !== null && variant.name !== title)
    .map((variant) => variant.name);
  const distinct = [...new Set(names)];
  return distinct.length > 0 ? { aliases: distinct } : {};
}

// The page titles of a key: one per family, and the structure pages with
// theirs settled (a structure's title comes from its own body's frontmatter,
// and two of them collide as readily as two blocks). A block or item page
// whose hand-written body names a `title:` carries that, and never collides,
// since a writer who names two pages alike means them to read alike.
function pageTitles(
  families: Family[],
  structures: StructurePage[],
  mechanics: Mechanic[],
  written: Map<Family, WrittenBody>
): { byFamily: Map<Family, string>; structures: StructurePage[] } {
  const entries: TitledFile[] = [
    ...structures.map(
      (page): TitledFile => ({ kind: "structure", title: page.title, relPath: page.family.relPath })
    ),
    ...families.map((family) => ({
      kind: kindOf(family),
      title: family.name,
      relPath: family.relPath,
      groups: family.groups,
      description: family.description
    }))
  ];
  const titles = disambiguate(entries, mechanics.map((mechanic) => mechanic.title));

  const byFamily = new Map<Family, string>();
  families.forEach((family, index) => {
    const own = written.get(family)?.title;
    byFamily.set(family, own ?? titles[structures.length + index] ?? family.name);
  });
  return {
    byFamily,
    structures: structures.map((page, index) => ({ ...page, title: titles[index] ?? page.title }))
  };
}

// One entry of a `gallery: elements` page: the picture shows only the shape
// elements matching `elements` (the tool's own `--selective` patterns), and
// the row names the item those elements make, when the writer names one.
export interface GalleryElementEntry {
  label: string;
  elements: string[];
  // An item or block selector, or "" for an entry whose product names none.
  product: string;
}

// What a family's page's gallery draws, from its frontmatter: every variant
// of the family (`gallery: variants`, one row per state of `gallery_group`
// where the page names one, with `gallery_made_by` filling a row no recipe
// answers), or one rendering per filling group of its shape (`gallery:
// elements`, with the groups under `gallery_elements:`).
export type Gallery =
  | { kind: "variants"; group: string | null; madeBy: string | null }
  | { kind: "elements"; entries: GalleryElementEntry[] };

// A `gallery_elements:` entry with a label and at least one element pattern;
// malformed entries are dropped and warn, naming the page.
function galleryElementEntries(value: unknown, slug: string, warnings: string[]): GalleryElementEntry[] {
  const entries: GalleryElementEntry[] = [];
  for (const entry of Array.isArray(value) ? value : []) {
    if (entry === null || typeof entry !== "object") continue;
    const record = entry as Record<string, unknown>;
    const label = typeof record["label"] === "string" ? record["label"] : "";
    const elements = asStrings(record["elements"]);
    if (label === "" || elements.length === 0) {
      warnings.push(`malformed gallery_elements entry in ${slug}.md: needs a "label" and an "elements" list`);
      continue;
    }
    entries.push({ label, elements, product: typeof record["product"] === "string" ? record["product"] : "" });
  }
  return entries;
}

// The `gallery:` frontmatter of a page, or null where it names none. A
// `gallery: elements` page with no usable `gallery_elements:` warns and asks
// for no gallery, rather than drawing an empty table.
function galleryOf(data: Record<string, unknown>, slug: string, warnings: string[]): Gallery | null {
  const kind = data["gallery"];
  if (kind === undefined) return null;
  if (kind === "variants") {
    return {
      kind: "variants",
      group: typeof data["gallery_group"] === "string" ? data["gallery_group"] : null,
      madeBy: typeof data["gallery_made_by"] === "string" ? data["gallery_made_by"] : null
    };
  }
  if (kind !== "elements") {
    const named = typeof kind === "string" ? kind : typeof kind;
    warnings.push(`unknown "gallery: ${named}" in ${slug}.md; expected "variants" or "elements"`);
    return null;
  }
  const entries = galleryElementEntries(data["gallery_elements"], slug, warnings);
  if (entries.length === 0) {
    warnings.push(`"gallery: elements" in ${slug}.md names no usable gallery_elements`);
    return null;
  }
  return { kind: "elements", entries };
}

// A block or item page's hand-written body: the title its writer gives the
// page, the `blockhelp-` keys it claims for its family, the gallery its
// frontmatter asks for, and the markdown under the frontmatter.
export interface WrittenBody {
  title: string | null;
  hints: string[];
  gallery: Gallery | null;
  body: string;
}

// Every hand-written block and item body of a key, read before the titles are
// settled, since a `title:` in one of them decides a page's name.
async function readWrittenBodies(
  options: PlanOptions,
  families: Family[]
): Promise<Map<Family, WrittenBody>> {
  const written = new Map<Family, WrittenBody>();
  for (const family of families) {
    const slug = slugOf(family);
    const raw = await handWritten(options.markdownDir, slug);
    if (raw === "") continue;
    let split: { data: Record<string, unknown>; body: string };
    try {
      split = splitFrontmatter(raw);
    } catch (error) {
      options.warnings.push(
        `malformed frontmatter in ${path.join(options.markdownDir, `${slug}.md`)}: ` +
          (error instanceof Error ? error.message : String(error))
      );
      split = { data: {}, body: raw };
    }
    written.set(family, {
      title: typeof split.data["title"] === "string" ? split.data["title"] : null,
      hints: asStrings(split.data["hints"]),
      gallery: galleryOf(split.data, slug, options.warnings),
      body: split.body
    });
  }
  return written;
}

// The structure pages of a key, read before any page is planned: a block page
// opens by linking its structure by title.
async function readStructurePages(
  options: PlanOptions,
  structures: Family[],
  tails: Map<Family, string>
): Promise<StructurePage[]> {
  const pages: StructurePage[] = [];
  for (const family of structures) {
    const slug = `structures/${tails.get(family) ?? family.relPath}`;
    const raw = await handWritten(options.markdownDir, slug);
    let split: { data: Record<string, unknown>; body: string };
    try {
      split = splitFrontmatter(raw);
    } catch (error) {
      options.warnings.push(
        `malformed frontmatter in ${path.join(options.markdownDir, `${slug}.md`)}: ` +
          (error instanceof Error ? error.message : String(error))
      );
      split = { data: {}, body: raw };
    }
    const title = typeof split.data["title"] === "string" ? split.data["title"] : `${family.name} structure`;
    const order = typeof split.data["order"] === "number" ? split.data["order"] : null;
    pages.push({ family, slug, title, order, body: split.body });
  }
  return pages;
}

// The note under a schematic the shape tool drew from a layout that records
// no facings: every cell's block stands in its default orientation, whatever
// way the game turns it in the built structure.
const DEFAULT_ORIENTATION_NOTE =
  "Every block is drawn in its default orientation: the layout carries no facing data, so the " +
  "build order below names the facings.";

// The structure page's body: the writer's lead, the schematic figure, the
// materials table read off the layout, the facings and connectors, then the
// rest of the writer's own text.
async function structureBody(context: RenderContext, page: StructurePage, options: PlanOptions): Promise<string> {
  const family = page.family;
  const structure = family.structure;
  if (structure === null) return page.body;

  const { lead, rest } = splitLead(page.body);
  const code = `${family.domain}:${family.variants[0]?.code ?? family.code}`;
  const parts = lead === "" ? [] : [`${lead}\n`];
  // The title names every image of the figure; a quote inside a directive
  // attribute would end it, so it never reaches one.
  const title = page.title.replace(/"/g, "");
  parts.push(`::schematic{code="${code}" views="plan,iso" title="${title}"}\n`);
  if (!structure.hasFacingData) parts.push(`<p class="figure-note">${DEFAULT_ORIENTATION_NOTE}</p>\n`);

  const legend = await schematicLegend(code, "plan,iso", undefined, options.schematic);
  const representatives = new Map<string, string | null>(
    (legend ?? []).map((row) => [row.selector, row.representative])
  );
  parts.push(`## Materials\n\n${materialsHtml(context, structure, representatives, options.warnings)}\n`);

  const facings = facingsMarkdown(context, structure);
  if (facings !== "") parts.push(facings);
  if (rest !== "") parts.push(`${rest}\n`);
  return parts.join("\n");
}

// The one-word titles this key's generator derived from a code rather than
// read from the mod's lang: a guess of one word is an ordinary word as often
// as a name, so prose never links it and the page waits for a `title:`.
export function derivedTitles(catalogue: Catalogue, names: KeyNames): string[] {
  const titles: string[] = [];
  for (const family of catalogue.families) {
    if (!family.unnamed || names.written.get(family)?.title != null) continue;
    const title = names.titles.get(family) ?? family.name;
    if (!/\s/.test(title.trim())) titles.push(title);
  }
  return titles;
}

// The names a key's pages carry, settled before any body is generated: the
// build names every key of the run first, so one key's page links another's
// by the title that key gives it.
export interface KeyNames {
  mechanics: Mechanic[];
  structures: StructurePage[];
  // What `_groups.md` says about the key's folders and its unlinkable names.
  groups: WikiGroups;
  // The page slug to drawing rows of `_drawings.md`.
  drawings: Record<string, string>;
  // A merged family maps to the slug of the page it is a row of.
  slugs: Map<Family, string>;
  merges: MergedPage[];
  titles: Map<Family, string>;
  // The hand-written block and item bodies, read once while the titles were
  // settled and reused when the pages are written.
  written: Map<Family, WrittenBody>;
  // The interaction lines each family's page prints, the keys its body claims
  // included.
  hints: Map<Family, string[]>;
  // The key's public design pages; null on a key without design docs.
  design: DesignPage[] | null;
  // The key's page table, resolved; null on a key with no `_pages.md`.
  table: ResolvedPage[] | null;
  // On a key with a page table, the old slug of each family page and structure
  // page to the whole route and state that answers now.
  moved: Record<string, string>;
}

// The mechanics, the structure pages and the slug and title of every family
// of one key, read from the key's own wiki directory and catalogue.
export async function planKeyNames(options: PlanOptions): Promise<KeyNames> {
  const { catalogue, markdownDir, markdownRel, warnings } = options;
  const groups = await readWikiGroups(markdownDir, warnings);
  const drawings = await readWikiDrawings(markdownDir, warnings);
  const mechanics = await readMechanics(markdownDir, markdownRel, warnings);
  const structures = catalogue.families.filter((family) => family.structure !== null);
  const read = await readStructurePages(options, structures, structureTails(structures));
  const written = await readWrittenBodies(options, catalogue.families);
  const titled = pageTitles(catalogue.families, read, mechanics, written);
  // A hidden family carries no slug at all, so every place that names a code
  // (a card, a materials row, a recipe cell) finds none and falls back to
  // plain text, the way a vanilla or unpaged code already does.
  const visible = catalogue.families.filter((family) => !isHiddenFamily(groups.hidden, family));
  const table = await planTable(options, groups);
  const merges = table === null ? planMerges(catalogue.families, groups, warnings) : tableMerges(table, titled.byFamily);
  const merged = new Map<Family, string>(
    merges.flatMap((merge) => merge.families.map((family): [Family, string] => [family, merge.slug]))
  );
  return {
    mechanics,
    structures: titled.structures,
    groups,
    drawings,
    slugs: new Map<Family, string>(visible.map((family) => [family, merged.get(family) ?? slugOf(family)])),
    merges,
    titles: titled.byFamily,
    written,
    hints: planHints(options, written),
    design: options.design ?? null,
    table,
    moved: table === null ? {} : movedSlugs(options, table, titled.structures)
  };
}

// The key's page table read and resolved against its families, hidden ones left out.
async function planTable(options: PlanOptions, groups: WikiGroups): Promise<ResolvedPage[] | null> {
  const errors = options.errors ?? options.warnings;
  const rel = `${options.markdownRel}/_pages.md`;
  const table = await readPageTable(path.join(options.markdownDir, "_pages.md"), rel, errors);
  if (table === null) return null;
  const shown = options.catalogue.families.filter((family) => !isHiddenFamily(groups.hidden, family));
  return resolvePageTable(table, shown, rel, errors);
}

function tableMerges(table: ResolvedPage[], titles: Map<Family, string>): MergedPage[] {
  return table.map((entry) => ({
    slug: entry.address,
    title: entry.page.title ?? titles.get(entry.titleFamily) ?? entry.titleFamily.name,
    families: entry.families,
    kind: TABLE_PAGE_KIND[entry.page.kind],
    group: entry.page.group
  }));
}

function movedSlugs(options: PlanOptions, table: ResolvedPage[], structures: StructurePage[]): Record<string, string> {
  const moved: Record<string, string> = {};
  for (const entry of table) {
    for (const family of entry.families) {
      const state = entry.stateOf.get(family);
      const target = route(options.section, options.key, entry.address) + (state === undefined ? "" : `#${state}`);
      moved[slugOf(family)] = target;
      for (const page of structures) if (page.family === family) moved[page.slug] = target;
    }
  }
  return moved;
}

// Where a page sends a reader for the recipe-cost levels: the key's own
// "Commands and config" mechanic page when it writes one, else the section of
// the notation page that explains them. Null for a key with no recipes, whose
// amounts no level changes.
function costLevelsLink(
  section: Section,
  key: string,
  notationSlug: string | null,
  mechanics: Mechanic[]
): CostLevelsLink | null {
  if (notationSlug === null) return null;
  const commands = mechanics.find((mechanic) => mechanic.title.toLowerCase() === COMMANDS_TITLE);
  if (commands !== undefined) return { href: route(section, key, commands.slug), title: commands.title };
  return { href: `${route(section, key, notationSlug)}#${COST_LEVELS_ANCHOR}`, title: "recipe cost levels" };
}

// What naming.ts needs to name and link a code for one key, settled before
// any of that key's bodies are generated. The build uses it for the schematic
// legend as well, which is named on the page rather than in the plan.
export function renderContextOf(options: PlanOptions, names: KeyNames): RenderContext {
  const notationSlug = options.catalogue.recipes.length > 0 ? NOTATION_SLUG : null;
  return {
    section: options.section,
    key: options.key,
    catalogue: options.catalogue,
    slugs: names.slugs,
    titles: names.titles,
    foreign: options.foreign ?? new Map(),
    notationSlug,
    costLevels: costLevelsLink(options.section, options.key, notationSlug, names.mechanics)
  };
}

// Every generated page of one key: the mechanics first, then the structures,
// then one page per block family and item, and the notation page when the key
// has recipes at all.
// A card's groups from several cards, a title once with its links unioned.
function unionGroups(groups: CardGroup[]): CardGroup[] {
  const byTitle = new Map<string, CardLink[]>();
  for (const { title, links } of groups) {
    const known = byTitle.get(title) ?? [];
    for (const link of links) {
      if (!known.some((other) => other.slug === link.slug && other.title === link.title)) known.push(link);
    }
    byTitle.set(title, known);
  }
  return [...byTitle].map(([title, links]) => ({ title, links }));
}

// The page several families share: the writer's body at the merged slug, one
// picture of the first family, then a row per family with the structure it
// starts, its states and every recipe that makes it.
async function mergedPage(
  merge: MergedPage,
  context: RenderContext,
  structures: StructurePage[],
  mechanics: Mechanic[],
  names: KeyNames,
  outputs: RecipeOutputs,
  figureFor: (family: Family, title: string) => Promise<string>,
  options: PlanOptions
): Promise<PlannedPage> {
  const own: RenderContext = { ...context, selfSlug: merge.slug };
  const rows: string[] = [];
  let recipes = false;
  for (const family of merge.families) {
    const title = titleOf(own, family);
    const runs = recipeRuns(own, recipesForFamily(own, family, outputs).madeBy);
    recipes ||= runs.length > 0;
    const starts = structures.find((page) => page.family === family);
    const states = variantFacts(family, title).summary;
    const cells = [
      escapeHtml(title),
      starts === undefined ? "" : link(own, { text: starts.title, slug: starts.slug }),
      states === null ? "" : escapeHtml(states),
      recipeRunsHtml(own, runs, outputs).replace(/\n\s*\n/g, "\n")
    ];
    rows.push(`<tr>${cells.map((cell) => `<td>${cell}</td>`).join("")}</tr>`);
  }
  const table = [
    "<table>",
    `<tbody>${rows.join("\n")}</tbody>`,
    "</table>"
  ].join("\n");

  const first = merge.families[0] as Family;
  const raw = await handWritten(options.markdownDir, merge.slug);
  const { lead, rest } = splitLead(raw === "" ? "" : splitFrontmatter(raw).body);
  const figure = await figureFor(first, merge.title);
  const parts = [lead === "" ? "" : `${lead}\n`, figure === "" ? "" : `${figure}\n`, rest === "" ? "" : `${rest}\n`, table + "\n"];
  if (recipes) parts.push(defaultsNoteHtml(own) + "\n");

  return mergedTail(merge, own, structures, mechanics, names, options, parts.filter((part) => part !== "").join("\n"));
}

// The page record of a table or merged page around its finished body: the
// place in its sidebar group, the aliases and the card.
function mergedTail(
  merge: MergedPage,
  own: RenderContext,
  structures: StructurePage[],
  mechanics: Mechanic[],
  names: KeyNames,
  options: PlanOptions,
  body: string
): PlannedPage {
  const first = merge.families[0] as Family;
  const place = placeOfFamily(mechanics, first);
  const aliases = [
    ...new Set(
      merge.families.flatMap((family) => [titleOf(own, family), ...(aliasesOf(family, "").aliases ?? [])])
    )
  ].filter((alias) => alias !== merge.title);
  return {
    slug: merge.slug,
    title: merge.title,
    kind: merge.kind ?? kindOf(first),
    order: place.order,
    coverIndex: place.coverIndex,
    codes: merge.families.flatMap((family) => family.variants.map((variant) => `${family.domain}:${variant.code}`)),
    body,
    card: {
      groups: unionGroups(
        merge.families.flatMap((family) => [
          ...group(STRINGS.groups.partOf, partOf(own, family, structures)),
          ...coverGroups(mechanics, names.design, family)
        ])
      )
    },
    ...(aliases.length > 0 ? { aliases } : {}),
    ...(options.langRel !== null ? { source: options.langRel } : {})
  };
}

const WRONG_BLOCK = /^:::wrong(?:\{state=([A-Za-z0-9_-]+)\})?[ \t]*\r?\n([\s\S]*?)\r?\n:::[ \t]*$/gm;

/**
 * Takes the `:::wrong{state=<id>}` blocks out of a hand-written body.
 *
 * @param body The body, frontmatter already removed.
 * @param self The state a block without `{state=}` belongs to; without it such a block stays in the body.
 * @returns The body without the blocks, and each block's markdown by state id; blocks of one
 *   state are joined by a blank line.
 */
export function takeWrongBlocks(body: string, self?: string): { rest: string; wrong: Map<string, string> } {
  const wrong = new Map<string, string>();
  const rest = body.replace(WRONG_BLOCK, (block: string, named: string | undefined, text: string) => {
    const id = named ?? self;
    if (id === undefined) return block;
    const known = wrong.get(id);
    wrong.set(id, known === undefined ? text.trim() : `${known}\n\n${text.trim()}`);
    return "";
  });
  return { rest, wrong };
}

// The key's route export, `_generated/routes.json`. Null, with one warning, when it is missing or
// is no route list.
export async function readRoutes(options: PlanOptions): Promise<RouteFile | null> {
  let text: string;
  try {
    text = await readFile(path.join(options.markdownDir, "_generated", "routes.json"), "utf8");
  } catch {
    options.warnings.push(`${options.markdownRel}/_generated has no routes.json: part, material and machine pages show no graph or "What it makes"`);
    return null;
  }
  try {
    const { domain, later = [] } = options.catalogue;
    return withoutWithheld(parseRoutes(text, "routes.json"), (code) => {
      const [of, path] = [code.slice(0, code.indexOf(":")), code.slice(code.indexOf(":") + 1)];
      return of === domain && isWithheld(later, domain, path);
    });
  } catch (error) {
    (options.errors ?? options.warnings).push(`${options.markdownRel}/_generated/routes.json: ${error instanceof Error ? error.message : String(error)}`);
    return null;
  }
}

// A code the export writes as `@(a|b)` stands for any of them; the first is the one pictured.
function firstAlternative(code: string): string {
  const match = /^@\((.*)\)$/.exec(code);
  return match === null ? code : match[1]!.split("|")[0]!;
}

// How a page names and links the codes of the route export. The routes write a turned block
// by one code; `originals` gives back a code a family answers to.
async function routeContext(
  own: RenderContext,
  routes: RouteFile | null,
  stateOfFamily: ReadonlyMap<Family, string>,
  stateIds: ReadonlyMap<Family, string>,
  vanilla: VanillaPictures | undefined,
  withPictures = true
): Promise<{ stateOf(code: string): string | undefined; context: PartInputContext }> {
  const originals = new Map<string, string>();
  for (const step of routes?.steps ?? []) {
    for (const code of [step.makes.code, ...step.takes.map((take) => take.code)]) {
      if (!originals.has(stripTurn(code))) originals.set(stripTurn(code), code);
    }
  }
  const pictures = new Map<string, string>();
  for (const [code, original] of withPictures ? originals : []) {
    const picture = await vanilla?.of(firstAlternative(original), own.selfSlug ?? own.key);
    if (picture !== undefined && picture !== null) pictures.set(code, picture.src);
  }
  const found = new Map<string, Family | undefined>();
  const familyOf = (code: string): Family | undefined => {
    if (!found.has(code)) {
      const plain = stripTurn(code);
      const spellings = [code, ...(plain === code ? [] : TURN_SUFFIXES.map((turn) => `${plain}-${turn}`))];
      for (const spelling of spellings) {
        const family = own.catalogue.families.find((entry) => matchesFamily(spelling, entry));
        if (family !== undefined) {
          found.set(code, family);
          break;
        }
      }
      if (!found.has(code)) found.set(code, undefined);
    }
    return found.get(code);
  };
  const original = (code: string): string => originals.get(code) ?? code;
  return {
    stateOf: (code) => {
      const family = familyOf(code);
      return family === undefined ? undefined : stateOfFamily.get(family);
    },
    context: {
      name: (code) => routes?.names[original(code)] ?? nameForCode(own, original(code)).text,
      href: (code) => {
        const choice = isChoice(code) ? nameForCode(own, original(code)) : undefined;
        if (choice !== undefined) return choice.route ?? (choice.slug === null ? undefined : route(own.section, own.key, choice.slug));
        const family = familyOf(original(code));
        if (family !== undefined) {
          const here = stateOfFamily.get(family);
          if (here !== undefined) return `#${here}`;
          const slug = own.slugs.get(family);
          if (slug === undefined) return undefined;
          const id = stateIds.get(family);
          return route(own.section, own.key, slug) + (id === undefined ? "" : `#${id}`);
        }
        const named = nameForCode(own, original(code));
        return named.route ?? (named.slug === null ? undefined : route(own.section, own.key, named.slug));
      },
      pic: (code) => pictures.get(code)
    }
  };
}

type PartInputContext = Parameters<typeof partBody>[0]["context"];

// A part, material or tackle page of the key's table (a tackle page of any kind): the writer's lead, then the graph and one
// panel for each state (the first family's picture and a table of codes for tackle), then the rest of the writer's text.
async function partPage(
  merge: MergedPage,
  entry: ResolvedPage,
  context: RenderContext,
  structures: StructurePage[],
  mechanics: Mechanic[],
  names: KeyNames,
  outputs: RecipeOutputs,
  figureFor: (family: Family, title: string) => Promise<string>,
  options: PlanOptions,
  routes: RouteFile | null,
  shown: Set<string>,
  shownTexts: Set<string>
): Promise<PlannedPage> {
  const own: RenderContext = { ...context, selfSlug: merge.slug };
  const errors = options.errors ?? options.warnings;
  const raw = await handWritten(options.markdownDir, merge.slug);
  const textOf = (family: Family | undefined): string => (family === undefined ? "" : (names.written.get(family)?.body ?? ""));
  const panels = panelsOf(entry);
  const leading = entry.page.tackle ? merge.families.find((family) => textOf(family) !== "") : panels[0]?.family;
  const hand = takeWrongBlocks(raw === "" ? textOf(leading) : splitFrontmatter(raw).body, raw === "" ? panels[0]?.id : undefined);
  for (const file of staticShapes(hand.rest)) errors.push(`${merge.slug}: a static ::shape draws the page's own thing: ${file}`);
  const split = splitLead(hand.rest);
  const lead = split.lead;
  // The headed parts of the leading item's text speak of that item alone, so beside other items they stay in its panel.
  const rest = raw === "" && !entry.page.tackle && panels.length > 1 ? "" : split.rest;
  if (raw === "" && leading !== undefined) shownTexts.add(slugOf(leading));

  const stateIds = new Map<Family, string>();
  for (const other of names.table ?? []) {
    if (!other.page.tackle && (other.page.kind === "parts" || other.page.kind === "materials")) {
      for (const panel of panelsOf(other)) stateIds.set(panel.family, panel.id);
    }
  }
  const ids = entry.page.states.map((state) => state.id);
  if (ids.length === 0) ids.push(entry.page.slug);
  const stateOfFamily = new Map<Family, string>(entry.page.tackle ? [] : panels.map((panel) => [panel.family, panel.id]));
  const links = await routeContext(own, routes, stateOfFamily, stateIds, options.vanilla);

  let body: string;
  if (entry.page.tackle) {
    const codes: TackleCode[] = merge.families.flatMap((family) =>
      family.variants.map((variant) => ({ code: `${family.domain}:${variant.code}`, name: variant.name }))
    );
    const first = merge.families[0];
    const figure = first === undefined ? "" : await figureFor(first, merge.title);
    body = [figure, tackleTable(codes, routes, links.context)].filter((block) => block !== "").join("\n\n");
    const ways = routes === null ? null : waysBlock(routes, codes.map((entry) => ({ code: entry.code, label: entry.name })), links.context);
    if (ways !== null && ways.html !== "") {
      body += `\n\n<p class="waystitle">${escapeHtml(STRINGS.part.tackleWays)}</p>\n\n${ways.html}`;
      for (const id of ways.shown) shown.add(id);
    }
  } else {
    if (raw !== "") {
      for (const id of hand.wrong.keys()) {
        if (!ids.includes(id)) errors.push(`${merge.slug}: :::wrong names state ${id}, which the page has not`);
      }
    }
    const opening = paragraphsOf(`${lead}\n\n${rest}`);
    const states: PartState[] = [];
    for (const panel of panels) {
      const family = panel.family;
      const name = titleOf(own, family);
      const item = takeWrongBlocks(textOf(family), panel.id);
      if (textOf(family) !== "") {
        const file = `${options.markdownRel}/${slugOf(family)}.md`;
        shownTexts.add(slugOf(family));
        for (const shape of staticShapes(item.rest)) errors.push(`${file}: a static ::shape draws the page's own thing: ${shape}`);
        for (const id of item.wrong.keys()) {
          if (id !== panel.id && id !== panel.state) errors.push(`${file}: :::wrong names state ${id}, which is not its panel on ${merge.slug}`);
        }
      }
      const wrongs = [
        raw !== "" && panel.id === panel.state ? hand.wrong.get(panel.state) : undefined,
        ...[...new Set([panel.id, panel.state])].map((id) => item.wrong.get(id))
      ];
      const recipes = recipeRunsHtml(own, recipeRuns(own, recipesForFamily(own, family, outputs).madeBy), outputs).replace(/\n\s*\n/g, "\n");
      states.push({
        id: panel.id,
        name,
        figure: await figureFor(family, name),
        facts: [
          ...(family.stackSize === null ? [] : [{ label: STRINGS.part.stack, value: String(family.stackSize) }]),
          // A family's pattern is no code a player can type.
          ...(familyId(family).includes("*") ? [] : [{ label: STRINGS.part.code, value: familyId(family), code: true }])
        ],
        description: family.description ?? "",
        text: headingsUnder(unseenText(item.rest, opening), 2),
        wrong: wrongs.filter((text) => text !== undefined).join("\n\n"),
        recipes
      });
    }
    const isItem = (family: Family): boolean =>
      family.inCreative ||
      recipesForFamily(own, family, outputs).madeBy.length > 0 ||
      (routes?.steps.some((step) => matchesFamily(step.makes.code, family)) ?? false);
    const first = panels[0]?.family;
    if (first !== undefined && !isItem(first) && panels.some((panel) => isItem(panel.family))) {
      (options.errors ?? options.warnings).push(`${merge.slug}: leads with ${familyId(first)}, which is no item`);
    }
    if (states.length !== merge.families.length) {
      (options.errors ?? options.warnings).push(`${merge.slug}: ${states.length} sections for ${merge.families.length} families`);
    }
    const built = partBody({ kind: merge.kind === "material" ? "material" : "part", states, routes, ...links });
    body = built.markdown;
    for (const id of built.shown) shown.add(id);
    for (const problem of built.problems) (options.errors ?? options.warnings).push(`${options.markdownRel}/${merge.slug}: ${problem}`);
  }
  const parts = [lead === "" ? "" : `${lead}\n`, `${body}\n`, rest.trim() === "" ? "" : `${rest.trim()}\n`];
  return mergedTail(merge, own, structures, mechanics, names, options, parts.filter((part) => part !== "").join("\n"));
}

// A machine or station page of the key's table: the writer's lead and blocks in the kind's frame, the
// build from the golden, what the machine makes from the route export and the numbers by value name.
// What the page's stage-built blocks take in all, as markup, and the ids of the route steps it sums. A block another
// block of the page takes is counted in that one; blocks that take the same share a paragraph, and so do the variants of
// a block that differ only in the colour, wood, metal or tier they take. `summed` holds the families whose paragraph adds only
// the frame to what their stages take.
function wholeBuild(
  merge: MergedPage,
  own: RenderContext,
  routes: RouteFile,
  context: PartInputContext
): { html: string; ids: Set<string>; summed: Set<Family> } {
  const whole = new Map<string, RouteStep>();
  const labels = new Map<string, string>();
  const familyOf = new Map<string, Family>();
  const ids = new Set<string>();
  for (const family of merge.families) {
    const stages = family.construction ?? [];
    for (const code of new Set(routes.steps.map((step) => step.makes.code).filter((made) => matchesFamily(made, family)))) {
      for (const step of wholeSteps(routes.steps, code, stages)) {
        const made = stripTurn(step.makes.code);
        ids.add(step.id);
        if (whole.has(made)) continue;
        whole.set(made, step);
        labels.set(made, titleOf(own, family));
        familyOf.set(made, family);
      }
    }
  }
  const inner = new Set([...whole].flatMap(([made, step]) => step.takes.map((take) => stripTurn(take.code)).filter((code) => code !== made)));
  const alike = new Map<string, { made: string[]; steps: Pick<RouteStep, "takes">[] }>();
  for (const made of whole.keys()) {
    if (inner.has(made)) continue;
    const takes = wholeTakes(made, whole);
    const key = JSON.stringify([labels.get(made), takes.map((take) => [choiceShape(take.code), take.count, take.unit, take.kept === true])]);
    const seen = alike.get(key) ?? { made: [], steps: [] };
    alike.set(key, { made: [...seen.made, made], steps: [...seen.steps, { takes }] });
  }
  const sums = new Map<string, string[]>();
  for (const { made, steps } of alike.values()) {
    const sum = markBlocks((steps[0]?.takes ?? []).map((_, at) => alikeTake(context, steps, at))).join(", ");
    sums.set(sum, [...(sums.get(sum) ?? []), ...made]);
  }
  const html = [...sums].map(([sum, made]) => {
    const title = sums.size === 1 ? merge.title : [...new Set(made.map((code) => labels.get(code) ?? context.name(code)))].join(", ");
    const heading = fill(STRINGS.part.everything, { title });
    return `<h3>${escapeHtml(heading)}</h3>\n\n<p class="recipe-total">${sum}</p>`;
  });
  const summed = new Set(
    merge.families.filter((family) => {
      const own = [...whole].filter(([made]) => familyOf.get(made) === family);
      return (
        own.length > 0 &&
        own.every(([made, step]) => {
          const frames = routes.steps.filter((other) => stripTurn(other.makes.code) === made && !ids.has(other.id));
          return !inner.has(made) && addsOnlyFrame(step, family.construction ?? [], frames);
        })
      );
    })
  );
  return { html: html.join("\n\n"), ids, summed };
}

async function machinePage(
  merge: MergedPage,
  context: RenderContext,
  structures: StructurePage[],
  mechanics: Mechanic[],
  names: KeyNames,
  outputs: RecipeOutputs,
  figureFor: (family: Family, title: string) => Promise<string>,
  options: PlanOptions,
  routes: RouteFile | null,
  missing: string[],
  unwritten: string[],
  shown: Set<string>,
  sums: Set<string>
): Promise<PlannedPage> {
  const own: RenderContext = { ...context, selfSlug: merge.slug };
  const errors = options.errors ?? options.warnings;
  const page = `${options.markdownRel}/${merge.slug}`;
  const first = merge.families[0] as Family;
  const raw = await handWritten(options.markdownDir, merge.slug);
  if (raw === "") unwritten.push(merge.slug);
  const { data, body } = raw === "" ? { data: {}, body: "" } : splitFrontmatter(raw);
  const front = readFront(data, page, errors);
  const hand = takeBlocks(body);
  for (const file of staticShapes(hand.rest)) errors.push(`${page}: a static ::shape draws the page's own thing: ${file}`);
  const { lead, rest } = splitLead(hand.rest);

  const familyOfCode = (field: string, key: string): Family | undefined => {
    const full = key.includes(":") ? key : `${first.domain}:${key}`;
    const family = merge.families.find((entry) => matchesFamily(full, entry) || matchesFamily(`${full}-*`, entry));
    if (family === undefined) errors.push(`${page}: ${field} names no block of the page: ${key}`);
    return family;
  };
  const familyOfKey = new Map<Family, string>();
  for (const key of front.stages.keys()) {
    const family = familyOfCode("stages", key);
    if (family !== undefined) familyOfKey.set(family, key);
  }
  const tail = merge.slug.slice(merge.slug.indexOf("/") + 1);
  const picturesOfFamily = new Map<Family, KindPicture[]>();
  for (const [key, names] of front.pictures) {
    const family = familyOfCode("pictures", key);
    if (family === undefined) continue;
    const kinds = names.map((name) => ({ src: `images/${tail}-${name}.webp`, label: kindLabel(name) }));
    picturesOfFamily.set(family, kinds);
  }

  const resolved = routes === null ? null : await routeContext(own, routes, new Map(), new Map(), options.vanilla, false);
  const here = route(own.section, own.key, merge.slug);
  const links =
    resolved === null
      ? null
      : {
          ...resolved,
          context: {
            ...resolved.context,
            href: (code: string): string | undefined => {
              const target = resolved.context.href(code);
              return target?.split("#")[0] === here ? undefined : target;
            }
          }
        };
  const summed = routes === null || links === null ? null : wholeBuild(merge, own, routes, links.context);
  for (const id of summed?.ids ?? []) sums.add(id);
  // The ways and graphs leave the sums out: they are no way to make the block.
  const unsummed = routes === null ? null : { ...routes, steps: routes.steps.filter((step) => !summed?.ids.has(step.id)) };
  const groups: BuildGroup[] = [];
  for (const family of merge.families) {
    const title = titleOf(own, family);
    const recipesOf = recipesForFamily(own, family, outputs).madeBy;
    // A recipe may name another facing of the block than the export does.
    const unfaced = (code: string): string => stripTurn(code).replace(/-[nesw]$/, "");
    const printed = new Set(recipesOf.flatMap((recipe) => recipe.outputCodes.map(unfaced)));
    const entries = family.variants.map((variant) => ({ code: `${family.domain}:${variant.code}`, label: variant.name }));
    // A step that only changes the state of the block, as drying does, is no way to get one.
    const changesState = (code: string): boolean =>
      unsummed !== null &&
      waysOf(unsummed, code).every((way) => way.takes.every((take) => take.kept === true || matchesFamily(take.code, family)));
    const alone = new Set(
      entries.map((entry) => stripTurn(entry.code)).filter((code) => !printed.has(unfaced(code)) && !changesState(code))
    );
    const ways =
      unsummed === null || links === null ? null : waysBlock(unsummed, entries, links.context, printed.size > 0 && entries.some((entry) => alone.has(stripTurn(entry.code)) && waysOf(unsummed, entry.code).length === 1), alone);
    const waysOfPage = new Set(ways?.codes ?? []);
    const madeBy = recipesOf.filter((recipe) => !recipe.outputCodes.every((code) => waysOfPage.has(stripTurn(code))));
    const station = unsummed === null || links === null ? undefined : benchOf(unsummed, family.variants.map((variant) => `${family.domain}:${variant.code}`));
    const bench = station === undefined || links === null ? undefined : links.context.name(station);
    const recipes = recipeRunsHtml(own, recipeRuns(own, madeBy), outputs, bench).replace(/\n\s*\n/g, "\n");
    const built = (family.construction ?? []).flatMap((stage, index) => (isBuilt(stage) ? [{ stage, index }] : []));
    const key = familyOfKey.get(family);
    const listed = stageNames(key === undefined ? undefined : front.stages.get(key), built.length, key ?? family.code, page, { errors, missing });
    const prefix = key?.split("-").pop();
    const cards: StageCard[] = built.map(({ stage, index }, at) => {
      const picture = prefix !== undefined && existsSync(path.join(options.markdownDir, "images", `${prefix}-${index}.webp`)) ? `<img src="images/${prefix}-${index}.webp" alt="">` : "";
      return {
        index,
        name: listed[at] ?? "",
        picture,
        takes: stage.stacks.map((stack) => stackHtml(own, stack)).join(", "),
        tool: stage.tool === undefined ? "" : nameForCode(own, stage.tool).text
      };
    });
    for (const id of ways?.shown ?? []) shown.add(id);
    groups.push({ title, pictures: picturesOfFamily.get(family) ?? [], recipes, ways: ways?.html ?? "", cards, total: summed?.summed.has(family) ? "" : stagesTotalsHtml(own, built.map((entry) => entry.stage)) });
  }

  const values = await readValues(path.join(options.markdownDir, "_generated", "values.json"));
  const size = pageSize(merge.families);
  const sized = size === null ? [] : [{ label: STRINGS.machinePage.size, value: STRINGS.machinePage.blocks.replace("{size}", size) }];
  const measured = front.numbers.flatMap((row) => {
    const value = values[row.value];
    if (value === undefined) {
      errors.push(`${page}: numbers names no value ${row.value}`);
      return [];
    }
    return [{ label: row.label, value: `${value}${row.unit === undefined ? "" : ` ${row.unit}`}` }];
  });

  const codes = merge.families.flatMap((family) => family.variants.map((variant) => `${family.domain}:${variant.code}`));
  const item = (code: string): string => link(own, nameForCode(own, code));
  const made = routes === null ? [] : stepsOfMachine(routes.steps, codes);
  const group =
    routes === null || names.table === null
      ? undefined
      : makesGroups(
          routes.steps,
          names.table.map((entry) => ({
            title: entry.page.title ?? own.titles.get(entry.titleFamily) ?? entry.titleFamily.name,
            thing: entry.page.kind === "machines" || entry.page.kind === "stations",
            families: entry.families
          })),
          own
        );
  const makes = makesRows(made, codes, { item, tool: (code) => nameForCode(own, code).text, ...(group === undefined ? {} : { group }) });
  const unpaged = made
    .map((step) => step.makes.code)
    .filter((code) => !own.catalogue.families.some((family) => matchesFamily(code, family)));
  const elsewhere =
    routes === null || links === null
      ? null
      : waysBlock(routes, unpaged.map((code) => ({ code, label: nameForCode(own, code).text })), links.context, true);
  for (const id of elsewhere?.shown ?? []) shown.add(id);

  const named = existsSync(path.join(options.markdownDir, "images", `${tail}.webp`));
  if (!named) errors.push(`${page}: no picture images/${tail}.webp`);
  const picture = named ? `<span class="pic"><img src="images/${tail}.webp" alt="${escapeHtml(merge.title)}"></span>` : await figureFor(first, merge.title);

  const text = machineBody({
    kind: merge.kind === "station" ? "station" : "machine",
    lead: lead !== "" ? lead : (first.description ?? ""),
    picture,
    before: hand.blocks.get("before") ?? "",
    build: hand.blocks.get("build") ?? "",
    groups,
    whole: summed?.html ?? "",
    run: hand.blocks.get("run") ?? "",
    wrong: hand.blocks.get("wrong") ?? "",
    makes,
    byproducts: [...new Set(byproductsOf(made).map(item))].join(", "),
    elsewhere: elsewhere?.html ?? "",
    numbers: [...sized, ...measured],
    rest
  });
  return { ...mergedTail(merge, own, structures, mechanics, names, options, text), directives: true };
}

export async function planGeneratedPages(options: PlanOptions): Promise<PlannedPage[]> {
  const { catalogue, markdownDir, warnings } = options;
  const names = options.names ?? (await planKeyNames(options));
  const { mechanics, groups, slugs } = names;
  // A structure built from a hidden family carries no page either: the two
  // pages share one family, and `hidden` hides it whole.
  const structurePages =
    names.table !== null ? [] : names.structures.filter((page) => !isHiddenFamily(groups.hidden, page.family));
  const context = renderContextOf(options, names);
  const outputs = recipeOutputs(catalogue, warnings);
  const drawn = await resolveDrawings(
    options,
    names,
    new Set([...slugs.values(), ...structurePages.map((page) => page.slug)])
  );
  const machined = (merge: MergedPage): boolean => merge.kind === "machine" || merge.kind === "station";
  // A page of the table that holds one family is that family's own page at the table's slug.
  const templated = (merge: MergedPage): ResolvedPage | undefined => {
    const entry = names.table?.find((candidate) => candidate.address === merge.slug);
    return entry !== undefined && (entry.page.tackle || merge.kind === "part" || merge.kind === "material" || machined(merge)) ? entry : undefined;
  };
  const ownPage = (merge: MergedPage): boolean =>
    merge.kind !== undefined && merge.families.length === 1 && templated(merge) === undefined;
  const tablePage = new Map<Family, MergedPage>(
    names.merges.filter(ownPage).flatMap((merge) => merge.families.map((family): [Family, MergedPage] => [family, merge]))
  );
  const mergedFamilies = new Set(names.merges.filter((merge) => !ownPage(merge)).flatMap((merge) => merge.families));
  const figureFor = figureMaker(options, drawn);

  const planned: FamilyPage[] = [];
  const shownTexts = new Set<string>();

  for (const page of structurePages) {
    const own: RenderContext = { ...context, selfSlug: page.slug };
    const place = placeOfFamily(mechanics, page.family);
    planned.push({
      family: page.family,
      page: {
        slug: page.slug,
        title: page.title,
        kind: "structure",
        // A structure page's own `order:` places it against its siblings
        // where the covering mechanic cannot.
        order: page.order ?? place.order,
        coverIndex: place.coverIndex,
        body: await structureBody(own, page, options),
        card: structureCard(own, page, mechanics, names.design),
        ...(options.langRel !== null ? { source: options.langRel } : {})
      }
    });
  }

  for (const family of catalogue.families) {
    const slug = slugs.get(family);
    // A hidden family carries no slug at all, so it gets no page here; a
    // merged one is a row of its merged page.
    if (slug === undefined || mergedFamilies.has(family)) continue;
    // Every name this page writes is resolved against its own slug, so a
    // recipe cell or a card entry naming the page reads as plain text.
    const own: RenderContext = { ...context, selfSlug: slug };
    const onTable = tablePage.get(family);
    const title = onTable?.title ?? titleOf(own, family);
    const recipes = recipesForFamily(own, family, outputs);
    const runs = recipeRuns(own, recipes.madeBy);
    const starts = structurePages.find((page) => page.family === family);
    const place = placeOfFamily(mechanics, family);
    const { lead, rest } = splitLead(names.written.get(family)?.body ?? "");
    const parts: string[] = [];

    // The structure's own route: a block of the key may carry its title.
    if (starts !== undefined) {
      parts.push(`Starts the ${link(own, { text: starts.title, slug: starts.slug })}.\n`);
    }
    parts.push(descriptionMarkdown(family, starts?.title ?? null));
    if (lead !== "") parts.push(`${lead}\n`);
    parts.push(hintsMarkdown(names.hints.get(family) ?? []));
    const figure = await figureFor(family, title);
    if (figure !== "") parts.push(`${figure}\n`);
    parts.push(madeByMarkdown(own, runs, outputs));
    parts.push(constructionMarkdown(own, family));
    parts.push(usedInMarkdown(own, recipes.unpaged));
    const gallery = names.written.get(family)?.gallery ?? null;
    if (gallery !== null) {
      parts.push(
        gallery.kind === "variants"
          ? await variantsGalleryMarkdown(own, family, gallery, outputs, options)
          : await elementsGalleryMarkdown(own, family, gallery, options)
      );
    }
    if (rest !== "") parts.push(`${rest}\n`);
    shownTexts.add(slugOf(family));

    planned.push({
      family,
      page: {
        slug,
        title,
        kind: onTable?.kind ?? kindOf(family),
        order: place.order,
        coverIndex: place.coverIndex,
        body: parts.filter((part) => part !== "").join("\n"),
        card: familyCard(own, family, structurePages, mechanics, recipes, runs, names.design),
        ...aliasesOf(family, title),
        ...(options.langRel !== null ? { source: options.langRel } : {})
      }
    });
  }

  const mergedEntries: FamilyPage[] = [];
  const missingNames: string[] = [];
  const unwritten: string[] = [];
  const routes = names.merges.some((merge) => templated(merge) !== undefined) ? await readRoutes(options) : null;
  const shownWays = new Set<string>();
  // Steps a page prints as a block's sum, which are no way to make it.
  const summedSteps = new Set<string>();
  for (const merge of names.merges) {
    if (merge.families.length === 0 || ownPage(merge)) continue;
    const entry = templated(merge);
    const page =
      entry === undefined
        ? await mergedPage(merge, context, structurePages, mechanics, names, outputs, figureFor, options)
        : machined(merge)
          ? await machinePage(merge, context, structurePages, mechanics, names, outputs, figureFor, options, routes, missingNames, unwritten, shownWays, summedSteps)
          : await partPage(merge, entry, context, structurePages, mechanics, names, outputs, figureFor, options, routes, shownWays, shownTexts);
    planned.push({ family: merge.families[0] as Family, page });
    mergedEntries.push(...merge.families.map((family) => ({ family, page })));
  }
  for (const [family, { body }] of names.written) {
    if (body.trim() === "" || shownTexts.has(slugOf(family))) continue;
    const slug = slugs.get(family);
    const page = slug === undefined ? "the item is hidden" : `the item is on ${options.markdownRel}/${slug}`;
    warnings.push(`${options.markdownRel}/${slugOf(family)}.md: no page shows this text, ${page}`);
  }
  if (routes !== null) {
    for (const line of missingWaysAnywhere({ ...routes, steps: routes.steps.filter((step) => !summedSteps.has(step.id)) }, shownWays)) (options.errors ?? warnings).push(`${options.markdownRel}: ${line}`);
  }
  if (unwritten.length > 0) {
    warnings.push(`${options.markdownRel}: ${unwritten.length} machine and station pages have no text of their own: ${unwritten.join(", ")}`);
  }
  if (missingNames.length > 0) {
    const slugs = [...new Set(missingNames)].map((page) => page.slice(options.markdownRel.length + 1));
    warnings.push(`${options.markdownRel}: ${slugs.length} machine pages have no stage names: ${slugs.join(", ")}`);
  }

  const pages: PlannedPage[] = mechanics.map((mechanic) => ({
    slug: mechanic.slug,
    title: mechanic.title,
    kind: "mechanic",
    order: mechanic.order,
    body: mechanic.body,
    directives: true,
    card: mechanicCard(mechanic, [...planned, ...mergedEntries]),
    source: mechanic.source,
    ...(mechanic.version !== null ? { version: mechanic.version } : {})
  }));
  pages.push(...planned.map((entry) => entry.page));
  for (const page of names.design ?? []) {
    pages.push({
      slug: designSlug(page),
      title: page.title,
      kind: "design",
      order: page.order,
      body: page.body,
      ...(page.covers.length > 0 ? { card: mechanicCard(page, [...planned, ...mergedEntries]) } : {})
    });
  }

  if (context.notationSlug !== null) {
    pages.push({
      slug: NOTATION_SLUG,
      title: NOTATION_TITLE,
      kind: "wiki",
      order: null,
      body: notationMarkdown()
    });
  }

  const withheld = (catalogue.held ?? []).map(slugOf);
  await warnOrphanBodies(markdownDir, new Set([...pages.map((page) => page.slug), ...Object.keys(names.moved), ...withheld]), warnings);

  return pages;
}
