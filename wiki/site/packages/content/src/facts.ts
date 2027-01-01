// The directives a page uses to name a fact instead of typing it: `:item[code]`,
// `:value[Name]{as=percent}`, `:msg[key]{0=text}`, `::grid{recipe=name pick=n}`, `::takes{block=code stage=n}`
// and `::pic{...}`. Each is replaced by the HTML its source gives; a name the
// source does not know is an error of the build and leaves the label as text.
import { existsSync } from "node:fs";
import { readFile } from "node:fs/promises";
import path from "node:path";
import { toString as mdastToString } from "mdast-util-to-string";
import { visit } from "unist-util-visit";
import type { LeafDirective, TextDirective } from "mdast-util-directive";
import type { Html, Parent, Root, Text } from "mdast";
import type { Family, Recipe } from "./catalogue.js";
import { variantFor } from "./generate.js";
import {
  domainOf,
  escapeHtml,
  foreignForSelector,
  langFor,
  langName,
  link,
  matchesFamily,
  nameForCode,
  route,
  type RenderContext
} from "./naming.js";
import { gameGridHtml, OUTPUT_SLOT, outputCodeOf, stagesTotalsHtml } from "./recipes.js";
import type { VanillaPictures } from "./vanilla.js";
import { pictureOf, renderCard, renderItem, type RenderOptions } from "./renders.js";

export const TEXT_FACTS = ["item", "value", "msg", "pic"] as const;
export const LEAF_FACTS = ["grid", "takes", "pic"] as const;

/** A guide's screenshot by its file name: the page's name, two digits and maybe a letter. */
const SCREENSHOT = /-\d\d[a-z]?\.webp$/;

type Attributes = Record<string, string | null | undefined>;

// What a picture directive came to: the markup, nothing (the page goes on without a picture, and the
// build is told), or a fault.
export type PictureResult = { html: string } | { warning: string } | { error: string };

// The sources the directives read. A method answers null for a name it does not know.
export interface FactSources {
  // The linked name of a code, with its picture before it when `picture` is set.
  item(code: string, picture: boolean): Promise<string | null> | string | null;
  // `as` is `percent` or absent.
  value(name: string, as: string | undefined): string | null;
  // `args` fill `{0}`, `{1}` in order. A string the key has no message for is null; a message with a
  // placeholder the args do not fill is `{ error }`.
  msg(key: string, args: string[]): string | { error: string } | null;
  // `pick` is the 1-based place of a recipe in a file with several, or the code it makes. A file with several
  // and no pick, or a pick that names none of them, is `{ error }`.
  grid(recipe: string, pick: string | undefined): Promise<string | { error: string } | null> | string | { error: string } | null;
  takes(block: string, stage: number): string | null;
  pic(attributes: Attributes): Promise<PictureResult>;
}

export interface FactOptions {
  sources: FactSources;
  errors: string[];
  warnings: string[];
  // The page's name, for the messages.
  page: string;
}

interface Match {
  parent: Parent;
  index: number;
  node: TextDirective | LeafDirective;
}

function isFact(name: string, names: readonly string[]): boolean {
  return names.includes(name);
}

// Markup with no tag in it is dropped when the page's html is parsed again, so it goes in as text.
function unescapeHtml(html: string): string {
  return html.replace(/&quot;/g, '"').replace(/&gt;/g, ">").replace(/&lt;/g, "<").replace(/&amp;/g, "&");
}

// The label as written: a `:` in a code (`iiex:ingot`) opens a text directive of its own inside the brackets,
// so its name is put back.
function labelOf(node: Parent): string {
  return node.children
    .map((child) =>
      child.type === "textDirective" ? `:${child.name}${child.children.length > 0 ? `[${labelOf(child)}]` : ""}` : mdastToString(child)
    )
    .join("")
    .trim();
}

async function resolve(match: Match, options: FactOptions): Promise<string | null> {
  const { node } = match;
  const { sources, errors, warnings, page } = options;
  const label = labelOf(node);
  const attributes: Attributes = node.attributes ?? {};
  const fail = (message: string): null => {
    errors.push(`${page}: ${message}`);
    return null;
  };
  switch (node.name) {
    case "item": {
      const html = await sources.item(label, "pic" in attributes);
      return html ?? fail(`:item[${label}] names no block or item`);
    }
    case "value": {
      const as = attributes["as"] ?? undefined;
      if (as !== undefined && as !== "percent") return fail(`:value[${label}]{as=${as}} names no format (percent is the one)`);
      return sources.value(label, as) ?? fail(`:value[${label}] names no value`);
    }
    case "msg": {
      const args: string[] = [];
      for (let at = 0; attributes[String(at)] !== undefined; at++) args.push(attributes[String(at)] ?? "");
      const text = sources.msg(label, args);
      if (text !== null && typeof text === "object") return fail(`:msg[${label}] ${text.error}`);
      return text ?? fail(`:msg[${label}] names no message`);
    }
    case "grid": {
      const recipe = attributes["recipe"];
      if (typeof recipe !== "string") return fail("::grid needs recipe=<name>");
      const pick = attributes["pick"] ?? undefined;
      const grid = await sources.grid(recipe, pick);
      if (grid !== null && typeof grid === "object") return fail(`::grid{recipe=${recipe}} ${grid.error}`);
      return grid ?? fail(`::grid{recipe=${recipe}} names no grid recipe`);
    }
    case "takes": {
      const block = attributes["block"];
      const stage = Number(attributes["stage"]);
      if (typeof block !== "string" || !Number.isInteger(stage)) return fail("::takes needs block=<code> stage=<number>");
      return sources.takes(block, stage) ?? fail(`::takes{block=${block} stage=${stage}} names no stage`);
    }
    default: {
      const result = await sources.pic(attributes);
      if ("error" in result) return fail(result.error);
      if ("warning" in result) {
        warnings.push(`${page}: ${result.warning}`);
        return "";
      }
      return result.html;
    }
  }
}

/**
 * The remark plugin that replaces the fact directives.
 *
 * @param options The sources and where messages go; null makes the plugin do nothing.
 * @returns A transformer over the page's tree. A directive that fails is replaced by its label, or by
 *   nothing for a picture, and the failure is added to `options.errors`; a picture the page cannot show is
 *   a warning.
 */
export function factDirectives(options: FactOptions | null) {
  return async (tree: Root): Promise<void> => {
    if (options === null) return;
    const matches: Match[] = [];
    visit(tree, (node, index, parent) => {
      if (index === undefined || parent === undefined) return;
      if (node.type === "textDirective" && isFact(node.name, TEXT_FACTS)) matches.push({ parent, index, node });
      if (node.type === "leafDirective" && isFact(node.name, LEAF_FACTS)) matches.push({ parent, index, node });
    });
    const replacements = new Map<Match, string | null>();
    for (const match of matches) replacements.set(match, await resolve(match, options));
    for (const match of matches.reverse()) {
      const html = replacements.get(match) ?? null;
      const label = labelOf(match.node);
      const replacement: Html | Text =
        html === null && match.node.type === "textDirective"
          ? { type: "text", value: label }
          : html !== null && !html.includes("<")
            ? { type: "text", value: unescapeHtml(html) }
            : { type: "html", value: html ?? "" };
      match.parent.children.splice(match.index, 1, replacement);
    }
  };
}

function number(value: number): string {
  return Number.isInteger(value) ? String(value) : String(Number(value.toFixed(3)));
}

/**
 * Reads a mod's generated values.
 *
 * @param file Absolute path of a `values.json` holding `{ "values": { name: number } }`.
 * @returns The values; empty when the file is missing or holds no `values` map.
 */
export async function readValues(file: string): Promise<Record<string, number>> {
  let raw: string;
  try {
    raw = await readFile(file, "utf8");
  } catch {
    return {};
  }
  const data = (JSON.parse(raw) as { values?: unknown }).values;
  if (data === null || typeof data !== "object") return {};
  return Object.fromEntries(Object.entries(data).filter((entry): entry is [string, number] => typeof entry[1] === "number"));
}

export interface FactSetup {
  context: RenderContext;
  // The generated `values.json`, name to number; empty when the file is missing.
  values: Record<string, number>;
  renders: RenderOptions;
  // exlib's lang, for `:msg[exlib:key]`; empty when the file is missing.
  exlibLang: Record<string, string>;
  // The folder whose `images/` a picture by name reads.
  imagesDir: string;
  // The game's pictures, for a code of the `game` domain; absent on a run that draws none.
  vanilla?: VanillaPictures;
}

function knownCode(context: RenderContext, code: string): boolean {
  const { catalogue } = context;
  const { domain, bare } = domainOf(code);
  if (domain === catalogue.domain) return catalogue.families.some((family) => matchesFamily(code, family));
  if (foreignForSelector(context, code).length > 0) return true;
  return bare.includes("*") || langName(langFor(catalogue, domain), bare) !== null;
}

/**
 * Where a block or item code is answered, for the links of a handbook text.
 *
 * @param context The key's naming.
 * @returns A function giving the address of the page that has the code, null for a code with no page of its
 *   own, undefined for a code no block or item has.
 */
export function codeHref(context: RenderContext): (code: string) => string | null | undefined {
  return (code) => {
    const full = code.includes(":") ? code : `${context.catalogue.domain}:${code}`;
    if (!knownCode(context, full)) return undefined;
    const named = nameForCode(context, full);
    return named.route ?? (named.slug === null ? null : route(context.section, context.key, named.slug));
  };
}

function familyOfCode(context: RenderContext, code: string): Family | null {
  const full = code.includes(":") ? code : `${context.catalogue.domain}:${code}`;
  const families = context.catalogue.families;
  return (
    families.find((family) => matchesFamily(full, family)) ??
    families.find((family) => matchesFamily(`${full}-*`, family)) ??
    null
  );
}

function gridRecipe(context: RenderContext, name: string, pick: string | undefined): Recipe | { error: string } | null {
  const held = context.catalogue.recipes.filter(
    (recipe) => recipe.kind === "grid" && path.basename(recipe.file, ".json") === name
  );
  const [first] = held;
  if (first === undefined) return null;
  if (pick === undefined) {
    if (held.length === 1) return first;
    return { error: `holds ${held.length} recipes (${held.map(outputCodeOf).join(", ")}); name one with pick=<n or output code>` };
  }
  if (/^\d+$/.test(pick)) {
    return held[Number(pick) - 1] ?? { error: `has no recipe ${pick}; it holds ${held.length} (${held.map(outputCodeOf).join(", ")})` };
  }
  const bare = pick.includes(":") ? pick.slice(pick.indexOf(":") + 1) : pick;
  const made = held.filter((recipe) => [recipe.outputCode, ...recipe.outputCodes].some((code) => code === pick || code.slice(code.indexOf(":") + 1) === bare));
  if (made.length === 1) return made[0] ?? null;
  return {
    error:
      made.length === 0
        ? `has no recipe making ${pick}; it holds ${held.map(outputCodeOf).join(", ")}`
        : `has ${made.length} recipes making ${pick}; pick one by number`
  };
}

// The text of a message with its `{0}`, `{1}` placeholders filled; the first placeholder with no argument is the error.
function fillMessage(text: string, args: string[]): string | { error: string } {
  const missing: string[] = [];
  const filled = text.replace(/\{(\d+)\}/g, (whole, at: string) => {
    const arg = args[Number(at)];
    if (arg === undefined) missing.push(whole);
    return arg ?? whole;
  });
  return missing[0] === undefined ? filled : { error: `needs an argument for ${missing[0]}: write :msg[key]{0=text}` };
}

async function drawn(renders: RenderOptions, family: Family, attributes: Attributes): Promise<PictureResult> {
  const where = `${family.domain}:${family.code}`;
  const variant = attributes["variant"] ?? variantFor(family);
  const result =
    family.kind === "item"
      ? await renderItem(family.file, variant, renders)
      : await renderCard(family.file, variant, renders);
  if (result.kind === "unsupported") return { warning: `no picture of ${where}: the shape tool cannot draw it` };
  if (result.kind === "failed") return { warning: `no picture of ${where}: ${result.message}` };
  const html = pictureOf(result.render, family.kind === "item" ? ["icon", "iso"] : ["iso"], attributes["alt"] ?? "");
  return html === null ? { warning: `no picture of ${where}: the tool wrote none` } : { html: `<span class="pic">${html}</span>` };
}

/**
 * The sources of a key's pages: its catalogue and names, the generated values, the shape tool and the
 * wiki's images.
 *
 * @param setup What the key has.
 * @returns The sources `factDirectives` reads.
 */
export function factSources(setup: FactSetup): FactSources {
  const { context, values, renders, imagesDir, vanilla, exlibLang } = setup;
  const { catalogue } = context;
  const pictureOfCode = async (code: string): Promise<string> => {
    const family = familyOfCode(context, code);
    if (family === null) return (await vanilla?.of(code, "the guide"))?.html ?? "";
    const result = await drawn(renders, family, {});
    return "html" in result ? result.html : "";
  };
  return {
    async item(code, picture) {
      if (!knownCode(context, code)) return null;
      const name = link(context, nameForCode(context, code));
      return picture ? `<span class="item">${await pictureOfCode(code)}${name}</span>` : name;
    },
    value(name, as) {
      const value = values[name];
      if (value === undefined) return null;
      return as === "percent" ? `${number(value * 100)}%` : number(value);
    },
    msg(key, args) {
      const { domain, bare } = domainOf(key);
      const colon = key.includes(":");
      const text =
        colon && domain === "exlib"
          ? exlibLang[bare]
          : colon && domain === "game"
            ? catalogue.gameLang[bare] ?? catalogue.lang[key] ?? exlibLang[key]
            : catalogue.lang[key] ?? catalogue.lang[bare];
      if (text === undefined) return null;
      const filled = fillMessage(text, args);
      return typeof filled === "string" ? `<span class="msg">${escapeHtml(filled)}</span>` : filled;
    },
    async grid(name, pick) {
      const recipe = gridRecipe(context, name, pick);
      if (recipe === null || "error" in recipe) return recipe;
      const pictures = new Map<string, string>();
      for (const ingredient of recipe.ingredients) {
        const [variant] = ingredient.allowedVariants;
        const member = variant === undefined ? ingredient.code : ingredient.code.replace("*", variant);
        if (ingredient.symbol !== null) pictures.set(ingredient.symbol, await pictureOfCode(member));
      }
      pictures.set(OUTPUT_SLOT, await pictureOfCode(outputCodeOf(recipe)));
      return gameGridHtml(context, recipe, pictures);
    },
    takes(block, stage) {
      const family = familyOfCode(context, block);
      const taken = family?.construction?.[stage - 1];
      return taken === undefined ? null : stagesTotalsHtml(context, [taken]);
    },
    async pic(attributes) {
      const name = attributes["name"];
      if (typeof name === "string") {
        if (!existsSync(path.join(imagesDir, "images", name))) return { warning: `no picture images/${name}` };
        const kind = "window" in attributes ? "pic window" : SCREENSHOT.test(name) ? "pic shot" : "pic";
        return { html: `<span class="${kind}"><img src="images/${escapeHtml(name)}" alt="${escapeHtml(attributes["alt"] ?? "")}"></span>` };
      }
      if (attributes["stage"] !== undefined) return { warning: "a picture of a stage is drawn once the shape tool can" };
      const code = attributes["block"] ?? attributes["item"];
      if (typeof code !== "string") return { error: "::pic needs name=, block= or item=" };
      const family = familyOfCode(context, code);
      if (family === null) {
        const picture = knownCode(context, code) ? await vanilla?.of(code, "the guide") : undefined;
        if (picture !== undefined && picture !== null) return { html: picture.html };
        return knownCode(context, code) ? { warning: `no picture of ${code}` } : { error: `::pic names no block or item ${code}` };
      }
      return drawn(renders, family, attributes);
    }
  };
}
