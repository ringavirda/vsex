// The picture at the top of a block, megablock or item page: the shape tool's
// `block` subcommand renders one blocktype's representative variant from six
// sides, plus the footprint plan of a family that claims filler cells, and
// its `item` subcommand draws an item's icon. The files are cached under
// apps/site/public/renders/<hash>/ and served from "/renders/<hash>/".
import { mkdir, readFile, rename, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import { artDigest, cacheKey, hashedBasename, toolFingerprint, viewOf } from "./cache.js";
import { unkeyedBlockElements } from "./fittedKeys.js";
import { readImageSize, sizeAttributes } from "./imageSize.js";
import { recordingRenders, recordRender } from "./renderPool.js";
import { adoptShared, publishShared } from "./sharedCache.js";
import { runTool } from "./shapeTool.js";

export interface RenderOptions {
  // apps/site/public/renders: the site serves this at "/renders/".
  publicDir: string;
  // The exlib-shapes tool, run as `<command> block FILE --out DIR ...`.
  shapesCommand: string;
  // The views asked of the tool, in the order the figure shows them.
  views: string;
  // Pixels per shape unit, so a block is `ppu` * 16 across: the page paints
  // an iso at most 700px wide, and a three-block machine reaches that at 12.
  ppu: number;
}

// The iso drawing first, then the four sides and the top; the figure shows
// the iso large and the rest as a strip beneath it.
export const BLOCK_VIEWS = "iso,north,east,south,west,up";

// The scale every view is drawn at. The tool's own default is three times
// this and ships pixels the page never paints.
export const BLOCK_PPU = 12;

// Shape units across one block.
const BLOCK_UNITS = 16;

/** The px per block a render drawn with `options` has: its `ppu` times the 16 shape units of a block. */
export function blockPixels(options: RenderOptions): number {
  return options.ppu * BLOCK_UNITS;
}

export function defaultRenderOptions(): RenderOptions {
  const here = path.dirname(new URL(import.meta.url).pathname);
  return {
    publicDir: path.resolve(here, "../../../apps/site/public/renders"),
    shapesCommand: path.resolve(here, "../../../scripts/exlib-shapes.sh"),
    views: BLOCK_VIEWS,
    ppu: BLOCK_PPU
  };
}

interface Manifest {
  files: string[];
  // The renamed, content-hashed basenames the figure links to, written back
  // to the manifest so a cache hit reads them here instead of renaming again.
  published: string[];
  // The variant the tool actually drew.
  variant: string | null;
  // The compass word the drawn family's front faces, or null for a family
  // that faces no way. A tool that records none leaves the views compass-named.
  front?: string | null;
  missingTextures: string[];
  warnings: string[];
}

export interface ViewSize {
  width: number;
  height: number;
}

export interface BlockRender {
  // The cache directory's name, which is the figure's URL segment.
  hash: string;
  published: string[];
  variant: string | null;
  front: string | null;
  // The declared size of every published image, by its own file name: a view
  // the model leaves all but empty is left out of the figure.
  sizes: Record<string, ViewSize>;
  missingTextures: string[];
  warnings: string[];
}

// A render either succeeded, or the tool knows no such command (the build
// says so once per key and carries on), or it failed for a reason worth
// naming.
export type RenderResult =
  | { kind: "ok"; render: BlockRender }
  | { kind: "unsupported" }
  | { kind: "failed"; message: string };

// The tool's answer to a subcommand it does not know.
const UNKNOWN_COMMAND = /no such command/i;

// What a failed invocation says: the tool's own stderr when it wrote any,
// else the error's message.
function messageOf(error: unknown): string {
  if (error === null || typeof error !== "object") return "unknown error";
  const details = error as { stderr?: unknown; message?: unknown };
  const stderr = typeof details.stderr === "string" ? details.stderr.trim() : "";
  if (stderr !== "") return stderr;
  return typeof details.message === "string" ? details.message : "unknown error";
}

const inFlight = new Map<string, Promise<RenderResult>>();

export function resetRenderCacheForTest(): void {
  inFlight.clear();
}

function sizesOf(dir: string, published: string[]): Record<string, ViewSize> {
  const sizes: Record<string, ViewSize> = {};
  for (const file of published) {
    const size = readImageSize(path.join(dir, file));
    if (size !== null) sizes[file] = size;
  }
  return sizes;
}

// Runs one subcommand of the shape tool over a definition file and caches
// what it wrote. `variant` is a full variant code the tool resolves through
// its index; a code still carrying a `*` is left to the tool's own choice.
// Two callers whose command, file, scale and variant agree share one
// invocation and one directory.
async function renderOne(
  command: string,
  file: string,
  variant: string | null,
  options: RenderOptions,
  given: string[]
): Promise<RenderResult> {
  const unkeyed = command === "block" && !given.includes("--selective") ? await unkeyedBlockElements(file, variant) : [];
  const extra = unkeyed.length > 0 ? [...given, "--selective", unkeyed.join(",")] : given;
  const content = await readFile(file, "utf8");
  const stem = path.basename(file, ".json");
  const hash = cacheKey([
    command,
    stem,
    content,
    extra.join(","),
    String(options.ppu),
    variant ?? "",
    await toolFingerprint(options.shapesCommand),
    await artDigest(file)
  ]);
  const cached = inFlight.get(hash);
  if (cached !== undefined) return cached;

  const dir = path.join(options.publicDir, hash);

  await adoptShared(hash, dir, stem);

  if (recordingRenders()) {
    const drawn = await readFile(path.join(dir, `${stem}.json`), "utf8").then(
      (text) => ((JSON.parse(text) as Manifest).missingTextures ?? []).length === 0,
      () => false
    );
    if (!drawn) recordRender({ key: hash, run: () => renderOne(command, file, variant, options, given) });
    return { kind: "failed", message: "" };
  }

  const task = (async (): Promise<RenderResult> => {
    const manifestPath = path.join(dir, `${stem}.json`);
    let manifest: Manifest;
    try {
      manifest = JSON.parse(await readFile(manifestPath, "utf8")) as Manifest;
      // A picture drawn short of textures is not served from the cache: they may be found now.
      if ((manifest.missingTextures ?? []).length > 0) throw new Error("drawn without textures");
    } catch {
      // A cache copied by hardlinks shares its files, so a redraw unlinks them instead of overwriting.
      await rm(dir, { recursive: true, force: true });
      await mkdir(dir, { recursive: true });
      const args = [command, file, "--out", dir, ...extra, "--ppu", String(options.ppu)];
      if (variant !== null) args.push("--variant", variant);
      try {
        await runTool(options.shapesCommand, args);
      } catch (error) {
        // A directory with no manifest in it would be served as an empty one:
        // the cache holds only finished renders.
        await rm(dir, { recursive: true, force: true });
        const message = messageOf(error);
        return UNKNOWN_COMMAND.test(message) ? { kind: "unsupported" } : { kind: "failed", message };
      }
      try {
        manifest = JSON.parse(await readFile(manifestPath, "utf8")) as Manifest;
      } catch (error) {
        await rm(dir, { recursive: true, force: true });
        return { kind: "failed", message: messageOf(error) };
      }

      manifest.published = [];
      for (const rendered of manifest.files) {
        const published = await hashedBasename(rendered);
        await rename(rendered, path.join(path.dirname(rendered), published));
        manifest.published.push(published);
      }
      await writeFile(manifestPath, JSON.stringify(manifest));
      await publishShared(hash, dir, stem);
    }

    const published = manifest.published ?? [];
    return {
      kind: "ok",
      render: {
        hash,
        published,
        variant: manifest.variant ?? null,
        front: manifest.front ?? null,
        sizes: sizesOf(dir, published),
        missingTextures: manifest.missingTextures ?? [],
        warnings: manifest.warnings ?? []
      }
    };
  })();

  inFlight.set(hash, task);
  return task;
}

// One blocktype's views: the iso, the sides and, for a family with filler
// cells, its footprint plan. `selectiveElements` keeps only the shape
// elements matching those patterns (the tool's own `--selective`), for a
// gallery that shows one filling group of a shape at a time; the cache key
// carries the list, so each subset gets its own render.
export async function renderBlock(
  file: string,
  variant: string | null,
  options: RenderOptions,
  selectiveElements?: string[]
): Promise<RenderResult> {
  const extra = ["--views", options.views];
  if (selectiveElements !== undefined && selectiveElements.length > 0) {
    extra.push("--selective", selectiveElements.join(","));
  }
  return renderOne("block", file, variant, options, extra);
}

// The view a plant card draws: the iso alone.
export const CARD_VIEWS = "iso";

// The picture a live setup card shows: the same variant and scale as the
// page's figure, drawn iso only on a transparent ground with no floor grid,
// so it sits on either colour scheme. The flag is part of the cache key, so
// it never shares a directory with the page's opaque views.
export async function renderCard(
  file: string,
  variant: string | null,
  options: RenderOptions,
  extra: string[] = []
): Promise<RenderResult> {
  return renderOne("block", file, variant, options, ["--views", CARD_VIEWS, "--transparent", ...extra]);
}

// One itemtype's picture: the tool writes `<stem>-icon.png` and, for an item
// with a shape of its own, `<stem>-iso.png`. A tool that knows no `item`
// command answers "unsupported" and the page carries no picture.
export async function renderItem(
  file: string,
  variant: string | null,
  options: RenderOptions,
  extra: string[] = []
): Promise<RenderResult> {
  return renderOne("item", file, variant, options, extra);
}

function escapeHtml(text: string): string {
  return text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
}

// The game's four horizontal facings, clockwise: the side to a viewer's right
// is the one before the front, and the side to their left the one after it.
const COMPASS = ["north", "east", "south", "west"];

// A drawing thinner than this many pixels shows a reader nothing: a flat mold
// seen edge-on is a sliver with a label under it. One shape unit at BLOCK_PPU.
const MIN_VIEW_PIXELS = 12;

interface Side {
  view: string;
  label: string;
}

// The five sides in reading order: the front, which is the side a machine is
// placed facing the player, then right, back, left and the top. A family that
// faces no way keeps the compass words in the same order the tool drew them.
function sidesOf(front: string | null, views: string[]): Side[] {
  const at = COMPASS.indexOf(front ?? "");
  if (at < 0) {
    return views.map((view) => ({ view, label: view === "up" ? "top" : view }));
  }
  const turned = (steps: number): string => COMPASS[(at + steps) % COMPASS.length] ?? "north";
  return [
    { view: turned(0), label: "front" },
    { view: turned(3), label: "right" },
    { view: turned(2), label: "back" },
    { view: turned(1), label: "left" },
    { view: "up", label: "top" }
  ];
}

function image(render: BlockRender, file: string, alt: string, className: string): string {
  return `<img class="${className}" src="/renders/${render.hash}/${file}" alt="${escapeHtml(alt)}"${sizeAttributes(render.sizes[file])}/>`;
}

// A list as a sentence names it.
function series(words: string[]): string {
  if (words.length < 2) return words[0] ?? "";
  return `${words.slice(0, -1).join(", ")} and ${words[words.length - 1] ?? ""}`;
}

// Whether a view's drawing carries enough of the model to read.
function isLegible(render: BlockRender, file: string): boolean {
  const size = render.sizes[file];
  if (size === undefined) return true;
  return size.width >= MIN_VIEW_PIXELS && size.height >= MIN_VIEW_PIXELS;
}

// What the figure is: the family, the side the drawing is taken from, and the
// views it shows when some were too thin to draw.
function captionOf(title: string, front: string | null, shown: string[], dropped: boolean): string {
  const opening =
    front === null ? `${title}, isometric.` : `${title}, drawn from the front, which faces ${front}.`;
  return dropped && shown.length > 0 ? `${opening} Shown: ${series(shown)}.` : opening;
}

// The figure a block or megablock page opens with: the iso drawing at its own
// size, the five sides beneath it front first, and the footprint plan beside
// them when the family claims filler cells. A figure carrying a footprint
// says so in its class, which is what gives it a second column. Empty when
// the tool wrote no image at all.
export function renderFigure(render: BlockRender, title: string, views: string): string {
  const byView = new Map<string, string>();
  for (const file of render.published) {
    const view = viewOf(file);
    if (view !== null && !byView.has(view)) byView.set(view, file);
  }

  const iso = byView.get("iso");
  const footprint = byView.get("footprint");
  const asked = views.split(",").filter((view) => view !== "iso");
  const shown: string[] = [];
  let dropped = false;
  const sides = sidesOf(render.front, asked)
    .filter((side) => byView.has(side.view))
    .map((side) => {
      const file = byView.get(side.view) ?? "";
      if (!isLegible(render, file)) {
        dropped = true;
        return "";
      }
      shown.push(side.label);
      const compass = side.view === "up" ? "above" : `the ${side.view}`;
      const alt = side.label === side.view ? `${title}, from ${compass}` : `${title}, the ${side.label} (${side.view})`;
      return (
        `<span class="render-side">${image(render, file, alt, "render-view")}` +
        `<span class="render-label">${escapeHtml(side.label)}</span></span>`
      );
    })
    .join("");

  if (iso === undefined && sides === "" && footprint === undefined) return "";

  const parts: string[] = [];
  if (iso !== undefined) parts.push(image(render, iso, `${title}, isometric`, "render-iso"));
  if (sides !== "") parts.push(`<div class="render-sides">${sides}</div>`);
  if (footprint !== undefined) {
    parts.push(image(render, footprint, `${title}, footprint`, "render-footprint"));
  }
  const caption = escapeHtml(captionOf(title, render.front, shown, dropped));
  const className = footprint !== undefined ? "block-render has-footprint" : "block-render";
  return `<figure class="${className}">${parts.join("")}<figcaption>${caption}</figcaption></figure>`;
}

// The picture an item page opens with, where a block page carries its views:
// the item's icon, and its isometric drawing when the tool made one. Empty
// when the tool wrote no image at all.
export function itemFigure(render: BlockRender, title: string): string {
  const byView = new Map<string, string>();
  for (const file of render.published) {
    const view = viewOf(file);
    if (view !== null && !byView.has(view)) byView.set(view, file);
  }

  const icon = byView.get("icon");
  const iso = byView.get("iso");
  const parts: string[] = [];
  if (icon !== undefined) parts.push(image(render, icon, `${title}, icon`, "render-icon"));
  if (iso !== undefined) parts.push(image(render, iso, `${title}, isometric`, "render-iso"));
  if (parts.length === 0) return "";
  return `<figure class="item-render">${parts.join("")}<figcaption>${escapeHtml(title)}.</figcaption></figure>`;
}

/**
 * One drawn view of a render as an image.
 *
 * @param render A successful render.
 * @param views View names in the order of preference (`iso`, `icon`).
 * @param alt The image's description.
 * @returns The `img` of the first of `views` the render has; null when it has none.
 */
export function pictureOf(render: BlockRender, views: string[], alt: string): string | null {
  for (const view of views) {
    const file = render.published.find((name) => viewOf(name) === view);
    if (file !== undefined) return image(render, file, alt, "render-view");
  }
  return null;
}
