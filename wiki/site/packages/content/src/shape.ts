// remark-directive handler for
// `::shape{file="..." views="..." title="..." anim="..." frames="..." selective="..."}`:
// renders one shape file through the shape tool's `render` command
// and rewrites the directive into the figure's raw HTML, the way schematic.ts
// does for a blocktype. `anim` names one of the shape's clips, drawn in the
// iso view as a looping animated WebP beside the still iso; `frames` is how
// many poses are sampled evenly across the clip; `selective` lists the
// `selectiveElements` patterns of the elements to draw.
import { mkdir, readFile, readdir, realpath, rename, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import JSON5 from "json5";
import sharp from "sharp";
import { visit } from "unist-util-visit";
import type { LeafDirective } from "mdast-util-directive";
import type { Html, Parent, Root } from "mdast";
import { unkeyedElements } from "./fittedKeys.js";
import { cacheKey, hashedBasename, toolFingerprint } from "./cache.js";
import type { BlockRender } from "./renders.js";
import { readImageSize, sizeAttributes } from "./imageSize.js";
import { escapeHtml } from "./naming.js";
import { recordingRenders, recordRender } from "./renderPool.js";
import { matchesSelector } from "./selectors.js";
import { adoptShared, publishShared } from "./sharedCache.js";
import { runTool } from "./shapeTool.js";
import { resolveGameInstall, wikiTexturesDir, workspaceRoot } from "./sources.js";

export interface ShapeOptions {
  // The folders `file` is looked up in, in order. Null for a section of no mod of the tree.
  shapeDirs: string[] | null;
  // The tree root: its `mods/*/assets` carry the `domain:` texture references, its drawings the `wiki:` ones.
  treeRoot: string;
  // apps/site/public/renders: the site serves this at "/renders/".
  publicDir: string;
  // The exlib-shapes tool, run as `<command> render FILE --out DIR ...`.
  shapesCommand: string;
  // The client game install handed to the tool as `--game`, whose
  // `assets/survival/textures` the bare and `game:` texture references resolve
  // under; null when none is present, which leaves the tool to find its own.
  gameInstall: string | null;
  warnings: string[];
  // Where a directive that cannot be drawn is reported as a build failure, naming its page; absent, it is a warning
  // only.
  errors?: string[];
}

// Pixels per shape unit; the tool's own default.
export const SHAPE_PPU = 24;

// The most poses an animation samples when the directive names no `frames`.
export const ANIM_DEFAULT_FRAMES = 30;
// The widest an animation is encoded, in pixels: it is shown beside the still,
// at half the article's width, so this is about twice its displayed width.
export const ANIM_WIDTH = 640;
// The game plays a clip at 30 of its frames per second.
const CLIP_FPS = 30;
const ANIM_QUALITY = 80;

export function defaultShapeOptions(
  warnings: string[],
  shapeDirs: string[] | null,
  treeRoot: string = workspaceRoot()
): ShapeOptions {
  const here = path.dirname(new URL(import.meta.url).pathname);
  return {
    shapeDirs,
    treeRoot,
    publicDir: path.resolve(here, "../../../apps/site/public/renders"),
    shapesCommand: path.resolve(here, "../../../scripts/exlib-shapes.sh"),
    gameInstall: resolveGameInstall(treeRoot),
    warnings
  };
}

interface Manifest {
  // The renamed, content-hashed basenames the figure links to, in view order.
  published: string[];
  // The textures the tool reported it could not find.
  missingTextures: string[];
}

const WSL_PATH = /^\/\/wsl\.localhost\/[^/]+(\/.*)$/;
const DOMAIN_PATH = /^([a-z0-9_]+):(.+)$/;

async function readOrNull(file: string): Promise<Buffer | null> {
  try {
    return await readFile(file);
  } catch {
    return null;
  }
}

// The shape with each `wiki:<name>` texture as the absolute path of its file, which the tool reads; the text
// itself when it names none.
function withWikiTextures(content: string, treeRoot: string): string {
  const dir = wikiTexturesDir(treeRoot);
  return content.replace(/"wiki:([^"]*)"/g, (_, name: string) => JSON.stringify(path.join(dir, name)));
}

// The file the tool is handed for a shape: `file`, else a copy of the same name under `dir` when its textures
// had to be rewritten.
async function toolInput(file: string, content: string, resolved: string, dir: string): Promise<string> {
  if (resolved === content) return file;
  const copy = path.join(dir, "input", path.basename(file));
  await mkdir(path.dirname(copy), { recursive: true });
  await writeFile(copy, resolved);
  return copy;
}

// The file a `textures` value names when it lives in this checkout: an
// absolute or WSL path, or a `domain:` reference into a mod's assets. Null for
// a vanilla reference, which the game install's name stands for.
async function localTexture(value: string, treeRoot: string): Promise<Buffer | null> {
  const v = value.replaceAll("\\", "/");
  const png = (file: string): string => (file.endsWith(".png") ? file : `${file}.png`);
  const wsl = WSL_PATH.exec(v);
  if (wsl?.[1] !== undefined) return readOrNull(png(wsl[1]));
  if (v.startsWith("/")) return readOrNull(png(v));
  const domain = DOMAIN_PATH.exec(v);
  if (domain?.[1] === undefined || domain[2] === undefined || domain[1] === "game") return null;
  let mods: string[];
  try {
    mods = await readdir(path.join(treeRoot, "mods"));
  } catch {
    return null;
  }
  for (const mod of mods) {
    const found = await readOrNull(png(path.join(treeRoot, "mods", mod, "assets", domain[1], "textures", domain[2])));
    if (found !== null) return found;
  }
  return null;
}

// What the shape reads besides itself: each `textures` value and, where the
// value names a file in this checkout, that file's bytes, and the game
// install's name for the vanilla ones.
// A shape file's object. Plain JSON takes the native parser, many times faster than JSON5 on a file of this size.
function parseShape(content: string): unknown {
  try {
    return JSON.parse(content);
  } catch {
    return JSON5.parse(content);
  }
}

async function textureDigest(content: string, treeRoot: string, gameInstall: string | null): Promise<string> {
  let textures: Record<string, unknown> = {};
  try {
    const parsed = parseShape(content) as { textures?: Record<string, unknown> };
    textures = parsed.textures ?? {};
  } catch {
    return "";
  }
  const parts = [path.basename(gameInstall ?? "")];
  for (const key of Object.keys(textures).sort()) {
    const value = textures[key];
    if (typeof value !== "string") continue;
    const bytes = await localTexture(value, treeRoot);
    parts.push(key, value, bytes === null ? "" : cacheKey([bytes.toString("latin1")]));
  }
  return cacheKey(parts);
}

// The roots the tool resolves texture references against, as `exmod render`
// hands them: the game install, and the tree whose `mods/*/assets` carry the
// `domain:` references.
function toolRoots(options: ShapeOptions): string[] {
  return [...(options.gameInstall === null ? [] : ["--game", options.gameInstall]), "--repo", options.treeRoot];
}

const inFlight = new Map<string, Promise<{ dir: string; manifest: Manifest }>>();
const animInFlight = new Map<string, Promise<{ dir: string; manifest: AnimManifest }>>();

export function resetShapeCacheForTest(): void {
  inFlight.clear();
  animInFlight.clear();
}

interface Clip {
  // The clip's length in the game's frames.
  quantityFrames: number;
}

// The clip whose `code` or `name` is `name`, as the tool matches it, or the
// codes the shape does carry when none matches.
export function findClip(content: string, name: string): Clip | { available: string[] } {
  let animations: unknown[] = [];
  try {
    const parsed = parseShape(content) as { animations?: unknown };
    if (Array.isArray(parsed.animations)) animations = parsed.animations;
  } catch {
    return { available: [] };
  }
  const available: string[] = [];
  for (const entry of animations) {
    if (typeof entry !== "object" || entry === null) continue;
    const { code, name: clipName, quantityframes } = entry as Record<string, unknown>;
    if (code === name || clipName === name) {
      return { quantityFrames: typeof quantityframes === "number" && quantityframes > 0 ? quantityframes : 1 };
    }
    const label = typeof code === "string" ? code : clipName;
    if (typeof label === "string") available.push(label);
  }
  return { available: [...new Set(available)].sort() };
}

/**
 * The frames an animation samples: `count` poses evenly spaced across a clip
 * of `quantityFrames` frames, starting at 0 and stopping one step short of the
 * end, which the loop closes back onto 0. Fractional frames keep three decimals.
 *
 * @param quantityFrames The clip's length in game frames, at least 1.
 * @param count The poses wanted; null for every frame up to ANIM_DEFAULT_FRAMES.
 */
export function sampleFrames(quantityFrames: number, count: number | null): number[] {
  const n = count ?? Math.min(Math.ceil(quantityFrames), ANIM_DEFAULT_FRAMES);
  return Array.from({ length: n }, (_, at) => Math.round(((at * quantityFrames) / n) * 1000) / 1000);
}

interface AnimManifest {
  // The content-hashed basename of the looping WebP.
  animation: string;
  // The content-hashed basename of its first frame, shown under reduced motion.
  firstFrame: string;
}

/**
 * Renders one clip of a shape in the iso view, one image per
 * sampled frame, and encodes them as one looping animated WebP no wider than
 * ANIM_WIDTH, with its first frame beside it as a PNG, under
 * `options.publicDir/<hash>/`. The hash keys what renderShape's does and the
 * clip and frame list, so a changed clip, frame list or shape draws again and
 * an unchanged one does not. Each frame is shown for the time its share of the
 * clip takes in game, at 30 frames a second.
 *
 * @param file Absolute path of the shape JSON.
 * @param clip The clip's code or name; the caller has checked the shape carries it.
 * @param frames The game frames to draw, in order; from sampleFrames.
 * @param quantityFrames The clip's length in game frames.
 * @returns The cache directory (named by the hash) and the manifest of what was written.
 * @throws When the tool or the encoder fails; no directory is left behind.
 */
export async function renderShapeAnimation(
  file: string,
  clip: string,
  frames: number[],
  quantityFrames: number,
  options: ShapeOptions
): Promise<{ dir: string; manifest: AnimManifest }> {
  const content = await readFile(file, "utf8");
  const resolved = withWikiTextures(content, options.treeRoot);
  const frameList = frames.join(",");
  const stem = path.basename(file, ".json");
  const hash = cacheKey([
    stem,
    content,
    "anim",
    clip,
    frameList,
    String(quantityFrames),
    String(SHAPE_PPU),
    `webp ${ANIM_WIDTH} ${ANIM_QUALITY}`,
    await toolFingerprint(options.shapesCommand),
    await textureDigest(resolved, options.treeRoot, options.gameInstall)
  ]);
  const cached = animInFlight.get(hash);
  if (cached !== undefined) return cached;

  const dir = path.join(options.publicDir, hash);

  await adoptShared(hash, dir, stem);

  if (recordingRenders()) {
    const drawn = await readFile(path.join(dir, `${stem}.json`), "utf8").then(() => true, () => false);
    if (!drawn) recordRender({ key: hash, run: () => renderShapeAnimation(file, clip, frames, quantityFrames, options) });
    throw new Error("recording renders");
  }

  const task = (async () => {
    const manifestPath = path.join(dir, `${stem}.json`);
    let manifest: AnimManifest;
    try {
      manifest = JSON.parse(await readFile(manifestPath, "utf8")) as AnimManifest;
    } catch {
      const work = path.join(dir, "frames");
      await mkdir(work, { recursive: true });
      try {
        const input = await toolInput(file, content, resolved, work);
        const { stdout } = await runTool(options.shapesCommand, [
          "render",
          input,
          "--out",
          work,
          "--views",
          "iso",
          "--ppu",
          String(SHAPE_PPU),
          "--anim",
          clip,
          "--frames",
          frameList,
          ...toolRoots(options)
        ]);
        const lines = stdout.split("\n").map((line) => line.trim());
        const pngs = lines.filter((line) => line.endsWith(".png"));
        if (pngs.length !== frames.length) {
          throw new Error(`the tool wrote ${String(pngs.length)} frames of ${String(frames.length)}`);
        }
        const fit = { width: ANIM_WIDTH, withoutEnlargement: true };
        const scaled = await Promise.all(pngs.map((png) => sharp(png).resize(fit).png().toBuffer()));
        const delay = Math.round((quantityFrames * 1000) / (frames.length * CLIP_FPS));
        const animated = path.join(dir, `${stem}-iso-${clip}.webp`);
        await sharp(scaled, { join: { animated: true } })
          .webp({ quality: ANIM_QUALITY, loop: 0, delay: scaled.map(() => delay) })
          .toFile(animated);
        const first = path.join(dir, `${stem}-iso-${clip}-first.png`);
        await writeFile(first, scaled[0] ?? Buffer.alloc(0));
        manifest = {
          animation: await hashedBasename(animated),
          firstFrame: await hashedBasename(first)
        };
        await rename(animated, path.join(dir, manifest.animation));
        await rename(first, path.join(dir, manifest.firstFrame));
        await rm(work, { recursive: true, force: true });
        await writeFile(manifestPath, JSON.stringify(manifest));
        await publishShared(hash, dir, stem);
      } catch (error) {
        await rm(dir, { recursive: true, force: true });
        throw error;
      }
    }
    return { dir, manifest };
  })();

  animInFlight.set(hash, task);
  return task;
}

// The top-level groups of a drawing that stand for work the machine holds.
const LOADED_GROUP = /^(Work[A-Z].*|Items|Stock)$/;

/**
 * The top-level elements a still picture of a drawing draws, so a machine is shown empty.
 *
 * @param content The text of the shape JSON.
 * @returns The names to draw, in file order; empty when the drawing has no loaded group, when
 *   every group is one, or when the text is not a shape, and then every element is drawn.
 */
export function unloadedElements(content: string): string[] {
  let elements: unknown;
  try {
    elements = (JSON.parse(content) as { elements?: unknown }).elements;
  } catch {
    return [];
  }
  if (!Array.isArray(elements)) return [];
  const names = elements.map((element) => {
    const name = (element as { name?: unknown }).name;
    return typeof name === "string" ? name : "";
  });
  const kept = names.filter((name) => !LOADED_GROUP.test(name));
  return kept.length === 0 || kept.length === names.length ? [] : kept;
}

/**
 * The `selectiveElements` the game draws a blocktype or itemtype's shape by.
 *
 * @param definition The text of the blocktype or itemtype JSON.
 * @param code The bare code of the variant drawn, or one with a `*` where the family's states differ; a
 *   `shapeByType` entry is taken by the code it matches, else the first entry that carries a list.
 * @returns The patterns, in file order; empty when the shape keeps every element or the text is not a definition.
 */
export function selectiveElementsOf(definition: string, code: string): string[] {
  let parsed: Record<string, unknown>;
  try {
    parsed = JSON5.parse(definition);
  } catch {
    return [];
  }
  const listOf = (entry: unknown): string[] => {
    const list = (entry as { selectiveElements?: unknown } | null)?.selectiveElements;
    return Array.isArray(list) ? list.filter((pattern): pattern is string => typeof pattern === "string") : [];
  };
  const byType = Object.entries((parsed["shapeByType"] ?? parsed["shapebytype"] ?? {}) as Record<string, unknown>);
  const entry = code.includes("*")
    ? byType.find(([, candidate]) => listOf(candidate).length > 0)
    : byType.find(([selector]) => matchesSelector(selector, code));
  return entry === undefined ? listOf(parsed["shape"]) : listOf(entry[1]);
}

/**
 * Renders one shape file, one image per view, under
 * `options.publicDir/<hash>/`. The hash keys the tool, the file's name and
 * bytes, the views, the elements kept and the textures it reads, so an unchanged copy is
 * not drawn again.
 *
 * @param file Absolute path of the shape JSON.
 * @param views Comma-separated view names the tool accepts.
 * @param selective `selectiveElements` patterns of the elements to draw, the way the game keeps them; empty draws
 *   every element but the groups of work a machine holds and the keys of lap joints.
 * @returns The cache directory (named by the hash) and the manifest of what was drawn.
 * @throws When the tool fails or writes no image; no directory is left behind.
 */
export async function renderShape(
  file: string,
  views: string,
  options: ShapeOptions,
  selective: string[] = []
): Promise<{ dir: string; manifest: Manifest }> {
  const content = await readFile(file, "utf8");
  const resolved = withWikiTextures(content, options.treeRoot);
  const kept = selective.length > 0 ? [] : unloadedElements(content);
  const shown = selective.length > 0 ? selective : unkeyedElements(content);
  const stem = path.basename(file, ".json");
  const hash = cacheKey([
    stem,
    content,
    views,
    String(SHAPE_PPU),
    await toolFingerprint(options.shapesCommand),
    await textureDigest(resolved, options.treeRoot, options.gameInstall),
    ...kept,
    "selective",
    ...shown
  ]);
  const cached = inFlight.get(hash);
  if (cached !== undefined) return cached;

  const dir = path.join(options.publicDir, hash);

  await adoptShared(hash, dir, stem);

  if (recordingRenders()) {
    const drawn = await readFile(path.join(dir, `${stem}.json`), "utf8").then(
      (text) => (JSON.parse(text) as Manifest).missingTextures.length === 0,
      () => false
    );
    if (!drawn) recordRender({ key: hash, run: () => renderShape(file, views, options, selective) });
    throw new Error("recording renders");
  }

  const task = (async () => {
    const manifestPath = path.join(dir, `${stem}.json`);
    let manifest: Manifest;
    try {
      manifest = JSON.parse(await readFile(manifestPath, "utf8")) as Manifest;
      // A picture drawn short of textures is not served from the cache: they may be found now.
      if (manifest.missingTextures.length > 0) throw new Error("drawn without textures");
    } catch {
      // A cache copied by hardlinks shares its files, so a redraw unlinks them instead of overwriting.
      await rm(dir, { recursive: true, force: true });
      await mkdir(dir, { recursive: true });
      try {
        const input = await toolInput(file, content, resolved, dir);
        const { stdout } = await runTool(options.shapesCommand, [
          "render",
          input,
          "--out",
          dir,
          "--views",
          views,
          "--ppu",
          String(SHAPE_PPU),
          ...kept.map((name) => `--only=${name}`),
          ...(shown.length > 0 ? ["--selective", shown.join(",")] : []),
          ...toolRoots(options)
        ]);
        const missing = /^missing textures: \[(.*)\]$/m.exec(stdout)?.[1] ?? "";
        manifest = {
          published: [],
          missingTextures: missing === "" ? [] : missing.split(", ")
        };
        for (const view of views.split(",")) {
          const rendered = path.join(dir, `${stem}-${view}.png`);
          const published = await hashedBasename(rendered);
          await rename(rendered, path.join(dir, published));
          manifest.published.push(published);
        }
        await rm(path.join(dir, "input"), { recursive: true, force: true });
        await writeFile(manifestPath, JSON.stringify(manifest));
        await publishShared(hash, dir, stem);
      } catch (error) {
        await rm(dir, { recursive: true, force: true });
        throw error;
      }
    }
    return { dir, manifest };
  })();

  inFlight.set(hash, task);
  return task;
}

/**
 * Draws a shape for a page's main picture, as {@link renderShape}
 * does for a `::shape` directive, and describes the result the way a block
 * render is, so the page's own figure markup can show it.
 *
 * @param file Absolute path of the shape JSON.
 * @param views Comma-separated view names the tool accepts.
 * @param options See {@link renderShape}.
 * @param selective The elements to draw; see {@link renderShape}.
 * @returns The drawn views; the front side is unknown, so the sides keep their compass names.
 * @throws When the tool fails or writes no image.
 */
export async function renderDrawing(
  file: string,
  views: string,
  options: ShapeOptions,
  selective: string[] = []
): Promise<BlockRender> {
  const { dir, manifest } = await renderShape(file, views, options, selective);
  const sizes: BlockRender["sizes"] = {};
  for (const published of manifest.published) {
    const size = readImageSize(path.join(dir, published));
    if (size !== null) sizes[published] = size;
  }
  return {
    hash: path.basename(dir),
    published: manifest.published,
    variant: null,
    front: null,
    sizes,
    missingTextures: manifest.missingTextures,
    warnings: []
  };
}

function directiveSource(node: LeafDirective): string {
  const attrs = Object.entries(node.attributes ?? {})
    .filter((entry): entry is [string, string] => entry[1] !== null && entry[1] !== undefined)
    .map(([key, value]) => `${key}="${value}"`)
    .join(" ");
  return `::${node.name}{${attrs}}`;
}

// A directive that cannot be drawn leaves nothing on the page: the reason is a warning, and an error where the
// run requires its pictures.
function refused(node: LeafDirective, options: ShapeOptions, page: string, reason: string): Html {
  options.warnings.push(reason);
  options.errors?.push(`${page}: ${directiveSource(node)}: ${reason}`);
  return { type: "html", value: "" };
}

/**
 * The first of `dirs` that holds `file`.
 *
 * @param file A path relative to one of the folders.
 * @param dirs Absolute paths of the folders, in order.
 * @returns The file's absolute path, or the reason there is none: it does not exist, or a `..` or a symlink takes it
 *   out of the folder that would hold it.
 */
export async function resolveShapeFile(file: string, dirs: string[]): Promise<{ path: string } | { reason: string }> {
  const inside = (root: string, target: string): boolean => {
    const rel = path.relative(root, target);
    return rel !== "" && !rel.startsWith("..") && !path.isAbsolute(rel);
  };
  const outside = { reason: "is outside the shape folders" };
  for (const dir of dirs) {
    const full = path.resolve(dir, file);
    if (!inside(dir, full)) return outside;
    let real: string;
    try {
      real = await realpath(full);
    } catch {
      continue;
    }
    return inside(await realpath(dir), real) ? { path: full } : outside;
  }
  return { reason: "does not exist" };
}

// The pose count a `frames` attribute asks for: a whole number from 2 to
// MAX_FRAMES, null when the attribute is absent, NaN when it is anything else.
const MAX_FRAMES = 120;

export function parseFrameCount(value: string | null | undefined): number | null {
  if (value === undefined || value === null) return null;
  const count = /^\d+$/.test(value) ? Number(value) : NaN;
  return count >= 2 && count <= MAX_FRAMES ? count : NaN;
}

async function renderOne(node: LeafDirective, options: ShapeOptions, page: string): Promise<Html> {
  const file = node.attributes?.["file"];
  const views = node.attributes?.["views"] ?? "iso";
  const title = node.attributes?.["title"] ?? undefined;
  const anim = node.attributes?.["anim"] ?? undefined;
  const selective = (node.attributes?.["selective"] ?? "").split(",").filter((pattern) => pattern !== "");

  if (file === undefined || file === null || file === "") {
    return refused(node, options, page, `shape directive with no file: ${directiveSource(node)}`);
  }
  if (options.shapeDirs === null) {
    return refused(node, options, page, `shape directive in a section with no shape folders: ${directiveSource(node)}`);
  }
  const resolved = await resolveShapeFile(file, options.shapeDirs);
  if ("reason" in resolved) {
    return refused(node, options, page, `shape file "${file}" ${resolved.reason}`);
  }

  let motion: { clip: string; frames: number[]; quantityFrames: number } | null = null;
  if (anim !== undefined) {
    const count = parseFrameCount(node.attributes?.["frames"]);
    if (Number.isNaN(count)) {
      return refused(node, options, page, `shape "${file}": frames must be a whole number from 2 to ${String(MAX_FRAMES)}`);
    }
    const found = findClip(await readFile(resolved.path, "utf8"), anim);
    if ("available" in found) {
      const available = found.available.length === 0 ? "none" : found.available.join(", ");
      return refused(node, options, page, `shape "${file}" has no clip "${anim}"; it has ${available}`);
    }
    motion = { clip: anim, frames: sampleFrames(found.quantityFrames, count), quantityFrames: found.quantityFrames };
  }

  let rendered: { dir: string; manifest: Manifest };
  let animated: { dir: string; manifest: AnimManifest } | null = null;
  try {
    // Both are started before either is waited for, so a recording pass records both.
    const [still, moving] = await Promise.allSettled([
      renderShape(resolved.path, views, options, selective),
      motion === null
        ? Promise.resolve(null)
        : renderShapeAnimation(resolved.path, motion.clip, motion.frames, motion.quantityFrames, options)
    ]);
    if (still.status === "rejected") throw still.reason;
    if (moving.status === "rejected") throw moving.reason;
    rendered = still.value;
    animated = moving.value;
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return refused(node, options, page, `shape tool failed for "${file}": ${message}`);
  }
  const { dir, manifest } = rendered;
  if (manifest.missingTextures.length > 0) {
    options.warnings.push(`shape "${file}": missing textures ${manifest.missingTextures.join(", ")}`);
  }

  const hash = path.basename(dir);
  const alt = escapeHtml(title ?? path.basename(file, ".json"));
  const names = views.split(",");
  const images = manifest.published.map((published, at) => {
    const view = escapeHtml(names[at] ?? "");
    const size = sizeAttributes(readImageSize(path.join(dir, published)));
    return `<img class="schematic-iso" src="/renders/${hash}/${published}" alt="${alt}, ${view}"${size}/>`;
  });
  if (animated !== null && motion !== null) {
    const base = `/renders/${path.basename(animated.dir)}`;
    const size = sizeAttributes(readImageSize(path.join(animated.dir, animated.manifest.animation)));
    const picture =
      `<picture class="shape-anim">` +
      `<source media="(prefers-reduced-motion: reduce)" srcset="${base}/${animated.manifest.firstFrame}"/>` +
      `<img src="${base}/${animated.manifest.animation}" alt="${alt}, ${escapeHtml(motion.clip)} cycle"${size}/>` +
      `</picture>`;
    const iso = names.indexOf("iso");
    const at = iso < 0 ? 0 : iso;
    const pair = iso < 0 ? picture : `${images[at] ?? ""}${picture}`;
    images.splice(at, iso < 0 ? 0 : 1, `<div class="shape-motion">${pair}</div>`);
  }
  const caption = title === undefined ? "" : `<figcaption>${escapeHtml(title)}</figcaption>`;
  return { type: "html", value: `<figure class="schematic shape">${images.join("")}${caption}</figure>` };
}

interface Match {
  parent: Parent;
  index: number;
  node: LeafDirective;
}

export function shapeDirective(options: ShapeOptions, page = "page") {
  return async (tree: Root): Promise<void> => {
    const matches: Match[] = [];
    visit(tree, "leafDirective", (node: LeafDirective, index, parent) => {
      if (node.name === "shape" && index !== undefined && parent !== undefined) {
        matches.push({ parent, index, node });
      }
    });

    for (const { parent, index, node } of matches) {
      parent.children.splice(index, 1, await renderOne(node, options, page));
    }
  };
}
