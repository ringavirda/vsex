// The iso render a box's card shows, on a transparent ground: a mod family's
// is drawn in the variant and scale of the picture at the top of its own page;
// a game block's is drawn from the install's own blocktype.
import { existsSync } from "node:fs";
import { mkdir, readdir, readFile, rename, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import JSON5 from "json5";
import sharp from "sharp";
import { artDigest, cacheKey, hashedBasename, toolFingerprint, viewOf } from "../cache.js";
import { NO_SUCH_VARIANT, variantFor } from "../generate.js";
import { domainOf, matchesFamily } from "../naming.js";
import { recordingRenders } from "../renderPool.js";
import { blockPixels, renderCard, type RenderOptions } from "../renders.js";
import { runTool } from "../shapeTool.js";
import type { PlantTarget } from "./check.js";
import type { PlantPicture } from "./model.js";

/**
 * Answers a placed block code with its card's picture.
 * @returns Null for a code with no picture: an item, a hidden family, a game
 * block no blocktype declares, or a render the tool could not draw.
 */
export type PlantPictures = (code: string) => Promise<PlantPicture | null>;

/**
 * Answers a cell's `structure` with the picture of the whole structure.
 * @param name The as-built file's stem.
 * @param setupsDir The section's setup files; the as-built files sit in the suite's `Data/asbuilt`, or in `asbuilt` beside `live`.
 * @returns Null for a structure with no as-built file or one the tool could not draw.
 */
export type PlantStructures = (name: string, setupsDir: string) => Promise<PlantPicture | null>;

/** A blocktype file and the codes it declares, as a pattern over the bare code. */
export interface GameBlocktype {
  file: string;
  codes: RegExp;
  /** The declared code and, for each variant group in order, its listed states; null for a group that lists none or loads them. */
  shape: { code: string; groups: (string[] | null)[] };
}

const escape = (text: string): string => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

// The codes a blocktype declares: its code, then one state of each variant
// group in order; a group that lists no states, or loads more from a properties
// file, takes any word.
function codesOf(code: string, groups: unknown): RegExp {
  let pattern = escape(code);
  for (const group of Array.isArray(groups) ? (groups as { states?: unknown; loadFromProperties?: unknown }[]) : []) {
    const states = Array.isArray(group.states) ? group.states.filter((state) => typeof state === "string") : [];
    pattern += states.length > 0 && group.loadFromProperties === undefined ? `-(?:${states.map(escape).join("|")})` : "-[^-]+";
  }
  return new RegExp(`^${pattern}$`);
}

function groupsOf(groups: unknown): (string[] | null)[] {
  return (Array.isArray(groups) ? (groups as { states?: unknown; loadFromProperties?: unknown }[]) : []).map((group) => {
    const states = Array.isArray(group.states) ? group.states.filter((state): state is string => typeof state === "string") : [];
    return states.length > 0 && group.loadFromProperties === undefined ? states : null;
  });
}

async function listJson(dir: string): Promise<string[]> {
  const entries = await readdir(dir, { withFileTypes: true, recursive: true });
  return entries
    .filter((entry) => entry.isFile() && entry.name.endsWith(".json"))
    .map((entry) => path.join(entry.parentPath, entry.name))
    .sort();
}

// Every blocktype or itemtype of the install's folder that parses and names a code; a file
// the game reads but JSON5 does not is left out.
export async function readGameBlocktypes(dir: string): Promise<GameBlocktype[]> {
  const blocktypes: GameBlocktype[] = [];
  for (const file of await listJson(dir)) {
    let parsed: unknown;
    try {
      parsed = JSON5.parse(await readFile(file, "utf8"));
    } catch {
      continue;
    }
    if (typeof parsed !== "object" || parsed === null) continue;
    const { code, variantgroups } = parsed as { code?: unknown; variantgroups?: unknown };
    if (typeof code === "string") blocktypes.push({ file, codes: codesOf(code, variantgroups), shape: { code, groups: groupsOf(variantgroups) } });
  }
  return blocktypes;
}

/**
 * The card pictures of a run, each drawn once however many boxes show it.
 * @param byDomain Every family of every key by the domain of its blocks, as the plant resolver holds them.
 * @param renders The options every page's own figure is drawn with.
 * @param gameBlocktypes The install's assets/survival/blocktypes, or null for no game pictures.
 * @param warnings Receives one line per render the tool failed.
 */
export function plantPictures(
  byDomain: ReadonlyMap<string, PlantTarget[]>,
  renders: RenderOptions,
  gameBlocktypes: string | null,
  warnings: string[]
): PlantPictures {
  let game: Promise<GameBlocktype[]> | undefined;
  const answers = new Map<string, Promise<PlantPicture | null>>();

  const iso = async (code: string, file: string, variant: string | null): Promise<PlantPicture | null> => {
    let result = await renderCard(file, variant, renders);
    if (result.kind === "failed" && NO_SUCH_VARIANT.test(result.message)) result = await renderCard(file, null, renders);
    if (result.kind === "failed") warnings.push(`plant picture for ${code}: ${result.message}`);
    if (result.kind !== "ok") return null;
    const { hash, published, sizes } = result.render;
    const picture = published.find((name) => viewOf(name) === "iso");
    const size = picture === undefined ? undefined : sizes[picture];
    if (picture === undefined || size === undefined) return null;
    return { src: `/renders/${hash}/${picture}`, width: size.width, height: size.height, block: blockPixels(renders) };
  };

  const answer = async (code: string): Promise<PlantPicture | null> => {
    const { domain, bare } = domainOf(code);
    const targets = byDomain.get(domain);
    if (targets !== undefined) {
      const target = targets.find((entry) => matchesFamily(code, entry.family));
      if (target === undefined || target.hidden || target.family.kind === "item") return null;
      return iso(code, target.family.file, variantFor(target.family));
    }
    if (domain !== "game" || gameBlocktypes === null) return null;
    game ??= readGameBlocktypes(gameBlocktypes);
    const blocktype = (await game).find((entry) => entry.codes.test(bare));
    return blocktype === undefined ? null : iso(code, blocktype.file, `game:${bare}`);
  };

  return (code) => {
    if (recordingRenders()) return answer(code);
    let pending = answers.get(code);
    if (pending === undefined) {
      pending = answer(code);
      answers.set(code, pending);
    }
    return pending;
  };
}

// How far a pixel may stray from the render's ground, per channel, and still be
// ground: the floor grid lines sit within it, the brickwork far outside it.
const GROUND_TOLERANCE = 40;

/**
 * Clears the ground reachable from the image's border and trims the transparent margin.
 * The ground is the colour of the top-left pixel, within {@link GROUND_TOLERANCE} per channel;
 * ground the structure encloses stays opaque.
 * @param file A PNG; rewritten in place.
 */
export async function keyOutGround(file: string): Promise<void> {
  const { data, info } = await sharp(file).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
  const { width, height } = info;
  const [r, g, b] = [data[0]!, data[1]!, data[2]!];
  const ground = (at: number): boolean =>
    Math.abs(data[at]! - r) <= GROUND_TOLERANCE &&
    Math.abs(data[at + 1]! - g) <= GROUND_TOLERANCE &&
    Math.abs(data[at + 2]! - b) <= GROUND_TOLERANCE;
  const stack: number[] = [];
  const push = (x: number, y: number): void => {
    if (x < 0 || y < 0 || x >= width || y >= height) return;
    const at = (x + y * width) * 4;
    if (data[at + 3] !== 0 && ground(at)) {
      data[at + 3] = 0;
      stack.push(x, y);
    }
  };
  for (let x = 0; x < width; x++) {
    push(x, 0);
    push(x, height - 1);
  }
  for (let y = 0; y < height; y++) {
    push(0, y);
    push(width - 1, y);
  }
  while (stack.length > 0) {
    const y = stack.pop()!;
    const x = stack.pop()!;
    push(x + 1, y);
    push(x - 1, y);
    push(x, y + 1);
    push(x, y - 1);
  }
  const keyed = await sharp(data, { raw: { width, height, channels: 4 } }).trim().png().toBuffer();
  await writeFile(file, keyed);
}

/**
 * Whole-structure pictures from the as-built cell lists: the shape tool's
 * scene view of every masonry cell, from the south-east like a card, its
 * ground cleared. Each is drawn once however many boxes show it.
 * @param renders The options card pictures are drawn with, so a structure shares their px per block.
 * @param root The tree root; its mods and lib, and the EXWIKI_LEGACY checkout when set, resolve the blocks.
 * @param warnings Receives one line per render the tool failed.
 */
export function plantStructures(renders: RenderOptions, root: string, warnings: string[]): PlantStructures {
  const answers = new Map<string, Promise<PlantPicture | null>>();

  const draw = async (name: string, setupsDir: string): Promise<PlantPicture | null> => {
    const file = ["../../../Data/asbuilt", "../../asbuilt"]
      .map((dir) => path.resolve(setupsDir, dir, `${name}.json`))
      .find((candidate) => existsSync(candidate));
    if (file === undefined) return null;
    const content = await readFile(file, "utf8");
    const hash = cacheKey([content, String(renders.ppu), await toolFingerprint(renders.shapesCommand), await artDigest(file)]);
    const dir = path.join(renders.publicDir, hash);
    const manifestPath = path.join(dir, `${name}.structure.json`);
    let manifest: { file: string; width: number; height: number };
    try {
      manifest = JSON.parse(await readFile(manifestPath, "utf8")) as typeof manifest;
    } catch {
      await mkdir(dir, { recursive: true });
      const cells = (JSON.parse(content) as { cells: { x: number; y: number; z: number; code: string }[] }).cells;
      const scene = {
        format: "setup-scene/1",
        setup: name,
        variant: null,
        game: "",
        cells: cells.map((cell) => ({ at: [cell.x, cell.y, cell.z], code: cell.code, role: "block" }))
      };
      const scenePath = path.join(dir, `${name}.scene.json`);
      await writeFile(scenePath, JSON.stringify(scene));
      const legacy = process.env["EXWIKI_LEGACY"];
      try {
        await runTool(renders.shapesCommand, [
          "scene", scenePath, "--out", dir, "--views", "se", "--ppu", String(renders.ppu),
          "--roots", path.join(root, "mods"), "--roots", path.join(root, "lib"),
          ...(legacy === undefined || legacy === "" ? [] : ["--roots", legacy])
        ]);
      } catch (error) {
        await rm(dir, { recursive: true, force: true });
        warnings.push(`plant picture for structure ${name}: ${(error as Error).message}`);
        return null;
      }
      const plain = path.join(dir, `${name}-plain-se.png`);
      await keyOutGround(plain);
      const published = await hashedBasename(plain);
      await rename(plain, path.join(dir, published));
      await rm(path.join(dir, `${name}-tint-se.png`), { force: true });
      await rm(path.join(dir, `${name}.json`), { force: true });
      await rm(scenePath, { force: true });
      const { width = 0, height = 0 } = await sharp(path.join(dir, published)).metadata();
      manifest = { file: published, width, height };
      await writeFile(manifestPath, JSON.stringify(manifest));
    }
    return { src: `/renders/${hash}/${manifest.file}`, width: manifest.width, height: manifest.height, block: blockPixels(renders) };
  };

  return (name, setupsDir) => {
    let pending = answers.get(name);
    if (pending === undefined) {
      pending = draw(name, setupsDir);
      answers.set(name, pending);
    }
    return pending;
  };
}
