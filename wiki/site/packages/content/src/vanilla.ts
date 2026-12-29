// The pictures of the game's own blocks and items: a code of the `game` domain is
// found in the install's blocktypes, then its itemtypes, and drawn with the shape tool
// as a mod's family is, from the install's assets.
import { realpath } from "node:fs/promises";
import path from "node:path";
import { viewOf } from "./cache.js";
import { NO_SUCH_VARIANT } from "./generate.js";
import { domainOf } from "./naming.js";
import { readGameBlocktypes, type GameBlocktype } from "./plant/pictures.js";
import { recordingRenders } from "./renderPool.js";
import { pictureOf, renderCard, renderItem, type RenderOptions, type RenderResult } from "./renders.js";

/** A game code's picture: the markup of a slot or a fact, and the address of the image. */
export interface VanillaPicture {
  html: string;
  src: string;
}

/** What a run asked of the game's pictures. */
export interface VanillaCount {
  /** The distinct game codes a picture was asked for. */
  shown: string[];
  /** Those of them that got a picture. */
  drawn: number;
  /** One line for each that did not, with the places that asked. */
  missing: string[];
}

export interface VanillaPictures {
  /**
   * The picture of a code, drawn once however many places show it.
   * @param code A code of the `game` domain, with or without the prefix.
   * @param where What asks (a page, a graph), for the message of a code that has no picture.
   * @returns Null for a code of another domain and for a code no blocktype or itemtype of the
   * install declares or the tool could not draw. While a dry pass records renders it answers null and
   * counts nothing.
   */
  of(code: string, where: string): Promise<VanillaPicture | null>;
  /** The codes asked so far and how they fared. */
  count(): VanillaCount;
}

const ICON_FIRST = ["icon", "iso"];

// Stands for a group whose states a properties file supplies; a code holding it is drawn with the tool's own variant.
const OPEN = "\0";

/** The first code of a blocktype that a pattern matches; a group that lists no states is {@link OPEN}. */
function firstVariant(entry: GameBlocktype, wild: RegExp): string | undefined {
  const { code, groups } = entry.shape;
  let found: string | undefined;
  const walk = (at: number, so: string): void => {
    if (found !== undefined) return;
    if (at === groups.length) {
      if (wild.test(so)) found = so;
      return;
    }
    for (const state of groups[at] ?? [OPEN]) walk(at + 1, `${so}-${state}`);
  };
  walk(0, code);
  return found;
}

// The pattern a code with `*` or a regex fragment (`.*`) stands for; null for a plain code.
function patternOf(bare: string): RegExp | null {
  if (bare.includes(".*") || bare.includes("|")) return new RegExp(`^${bare}$`);
  if (!bare.includes("*")) return null;
  return new RegExp(`^${bare.split("*").map((part) => part.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")).join("[^]*")}$`);
}

/**
 * The game's pictures of a run.
 * @param renders The options every other picture of the run is drawn with.
 * @param blocktypes The install's assets/survival/blocktypes, or null for no game pictures; the
 * itemtypes folder is its sibling. The tool is given the install by its real path, so a link to it
 * is no second copy.
 * @param warnings Receives one line per render the tool failed.
 */
export function vanillaPictures(renders: RenderOptions, blocktypes: string | null, warnings: string[]): VanillaPictures {
  let index: Promise<{ blocks: GameBlocktype[]; items: GameBlocktype[]; game: string[] }> | undefined;
  const answers = new Map<string, Promise<VanillaPicture | null>>();
  const asked = new Map<string, { places: Set<string>; picture: VanillaPicture | null }>();

  const html = (result: RenderResult, views: string[], code: string): VanillaPicture | null => {
    if (result.kind === "failed") {
      warnings.push(`vanilla picture for ${code}: ${result.message}`);
      return null;
    }
    if (result.kind !== "ok") return null;
    const img = pictureOf(result.render, views, "");
    const file = views.map((view) => result.render.published.find((name) => viewOf(name) === view)).find((name) => name !== undefined);
    if (img === null || file === undefined) return null;
    return { html: `<span class="pic">${img}</span>`, src: `/renders/${result.render.hash}/${file}` };
  };

  const draw = async (code: string): Promise<VanillaPicture | null> => {
    const { domain, bare } = domainOf(code);
    if (domain !== "game" || blocktypes === null) return null;
    index ??= realpath(blocktypes).then(async (real) => {
      const [blocks, items] = await Promise.all([
        readGameBlocktypes(real),
        readGameBlocktypes(path.join(path.dirname(real), "itemtypes"))
      ]);
      return { blocks, items, game: ["--game", path.resolve(real, "..", "..", "..")] };
    });
    const { blocks, items, game } = await index;
    const wild = patternOf(bare);
    const block = wild === null ? blocks.find((entry) => entry.codes.test(bare)) : blocks.find((entry) => firstVariant(entry, wild) !== undefined);
    if (block !== undefined) {
      const variant = wild === null ? bare : firstVariant(block, wild)!;
      const named = variant.includes(OPEN) ? null : `game:${variant}`;
      let result = await renderCard(block.file, named, renders, game);
      if (result.kind === "failed" && NO_SUCH_VARIANT.test(result.message)) result = await renderCard(block.file, null, renders, game);
      return html(result, ["iso"], code);
    }
    const item = wild === null ? items.find((entry) => entry.codes.test(bare)) : items.find((entry) => firstVariant(entry, wild) !== undefined);
    if (item === undefined) return null;
    const variant = wild === null ? bare : firstVariant(item, wild)!;
    return html(await renderItem(item.file, variant.includes(OPEN) ? null : variant, renders, game), ICON_FIRST, code);
  };

  return {
    async of(code, where) {
      const { domain, bare } = domainOf(code);
      if (domain !== "game") return null;
      const full = `game:${bare}`;
      const recording = recordingRenders();
      let pending = answers.get(full);
      if (pending === undefined) {
        pending = draw(full);
        if (!recording) answers.set(full, pending);
      }
      const picture = await pending;
      if (!recording) {
        const entry = asked.get(full) ?? { places: new Set<string>(), picture };
        entry.places.add(where);
        asked.set(full, entry);
      }
      return picture;
    },
    count() {
      const shown = [...asked.keys()].sort();
      const missing = shown
        .filter((code) => asked.get(code)?.picture === null)
        .map((code) => `${code} is shown on ${[...(asked.get(code)?.places ?? [])].join(", ")} with no picture`);
      return { shown, drawn: shown.length - missing.length, missing };
    }
  };
}
