// remark-directive handler for `::schematic{code="..." views="..." angle="N"}`
// and `::schematic{layout="<family>/<machine>"}`:
// resolves the code to a blocktype JSON in the source trees, runs the shape
// tool once per blocktype content, views and angle, and rewrites the
// directive into the figure's raw HTML (an mdast `html` node, the same
// passthrough markdown.ts already relies on for literal `<br>`).
import { mkdir, readFile, readdir, rename, rm, stat, writeFile } from "node:fs/promises";
import path from "node:path";
import JSON5 from "json5";
import { visit } from "unist-util-visit";
import type { LeafDirective } from "mdast-util-directive";
import type { Html, Parent, Root } from "mdast";
import { artDigest, cacheKey, hashedBasename, toolFingerprint } from "./cache.js";
import { readImageSize, sizeAttributes } from "./imageSize.js";
import { escapeHtml } from "./naming.js";
import { runTool } from "./shapeTool.js";
import { domainBlocktypeDirs, resolveGameInstall, layoutDirs, workspaceRoot } from "./sources.js";

// Names one legend row for a reader: the block's page title, linked where a
// page answers it, or a phrase for the cells nobody places. The generator
// supplies one per key; a figure rendered without one shows the selector.
export type LegendNamer = (row: LegendRow) => string;

export interface SchematicOptions {
  workspaceRoot: string;
  // apps/site/public/schematics: the site serves this at "/schematics/".
  publicDir: string;
  // The exlib-shapes tool, run as `<command> schematic FILE --out DIR ...`.
  shapesCommand: string;
  warnings: string[];
  // Where a directive that cannot be drawn is reported as a build failure, naming its page; absent, it is a warning
  // only.
  errors?: string[];
  // The client game install handed to the tool as `--game` for a planned
  // layout; none is passed when absent or null.
  gameInstall?: string | null;
  // Set per key; a figure on a page of a key with no catalogue has none.
  legendName?: LegendNamer;
}

export function defaultSchematicOptions(warnings: string[], root: string = workspaceRoot()): SchematicOptions {
  const here = path.dirname(new URL(import.meta.url).pathname);
  return {
    workspaceRoot: root,
    publicDir: path.resolve(here, "../../../apps/site/public/schematics"),
    shapesCommand: path.resolve(here, "../../../scripts/exlib-shapes.sh"),
    warnings,
    gameInstall: resolveGameInstall(root)
  };
}

export interface LegendRow {
  number: number;
  // The number the plans print inside the cell, when the tool renumbers them
  // for the drawing; the mod's own number stands in without it.
  display?: number;
  selector: string;
  // The one code the selector resolved to, or null when nothing matched.
  representative: string | null;
  color: string;
  optional: boolean;
}

interface Manifest {
  files: string[];
  // The renamed, content-hashed basenames the figure links to. Filled in
  // after the tool's first run and written back to the manifest on disk, so
  // a later cache hit reads them here instead of touching the files again.
  published: string[];
  legend: LegendRow[];
  // One entry per plan image, naming the Y layer it draws. A manifest written
  // by a tool that carried no layers has none.
  plans?: { file: string; layer: number }[];
  // The compass word the drawn build's front faces, or null for a layout that
  // faces no way.
  front?: string | null;
  // Present for a planned layout: the glyphs its plans are written in.
  planned?: { glyphs: { glyph: string; meaning: string }[] };
  warnings: string[];
}

// Whether `code` is one of the variants a blocktype file spells out. A group without
// `states` takes its states from the game's own lists, so it matches any.
function ownsVariant(fileCode: string, groups: unknown, code: string): boolean {
  const literal = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  const parts = (Array.isArray(groups) ? groups : []).map((group: { states?: unknown }) =>
    Array.isArray(group.states) ? `(?:${group.states.map((state) => literal(String(state))).join("|")})` : ".+"
  );
  return new RegExp(`^${[literal(fileCode), ...parts].join("-")}$`).test(code);
}

// Recursively finds the blocktype JSON under `dir` whose `code` field is the
// directive's code or a prefix of it ("millcore-n" matches "millcore" plus
// its side variant). Several files of one family share a `code` (iiex's
// furnace cores are all filed as "furnace"); among those, the one file that
// has the code as a variant wins, then the file whose own name follows the
// code, so "furnace-blastcore" finds blastcore.json. Null when neither
// settles it.
async function findInDir(dir: string, code: string): Promise<string | null> {
  let entries: string[];
  try {
    entries = await readdir(dir, { recursive: true });
  } catch {
    return null;
  }
  const candidates: { file: string; fileCode: string; owns: boolean }[] = [];
  for (const entry of entries) {
    if (!entry.endsWith(".json")) continue;
    const file = path.join(dir, entry);
    try {
      const parsed: { code?: unknown; variantgroups?: unknown } = JSON5.parse(await readFile(file, "utf8"));
      if (typeof parsed.code !== "string") continue;
      if (parsed.code === code || code.startsWith(`${parsed.code}-`)) {
        candidates.push({ file, fileCode: parsed.code, owns: ownsVariant(parsed.code, parsed.variantgroups, code) });
      }
    } catch {
      continue;
    }
  }
  if (candidates.length <= 1) return candidates[0]?.file ?? null;

  const owners = candidates.filter(({ owns }) => owns);
  if (owners.length === 1) return owners[0]!.file;
  const byStem = candidates.find(({ file, fileCode }) => {
    const stem = path.basename(file, ".json");
    return code === `${fileCode}-${stem}` || code.startsWith(`${fileCode}-${stem}-`);
  });
  return byStem?.file ?? null;
}

async function resolveBlocktypeFile(domain: string, code: string, root: string): Promise<string | null> {
  for (const dir of domainBlocktypeDirs(domain, root)) {
    const found = await findInDir(dir, code);
    if (found !== null) return found;
  }
  return null;
}

// The render is keyed by what the tool is given: the blocktype file's
// name and content, the views and the angle. Two codes that resolve to one file, a
// structure page and a directive naming the same build among them, share one
// render; the key is the directory name under `publicDir`, so a populated
// directory from an earlier run answers without invoking the tool again.
const inFlight = new Map<string, Promise<{ dir: string; stem: string; manifest: Manifest }>>();

export function resetSchematicCacheForTest(): void {
  inFlight.clear();
}

// The bytes of the shape copy a planned layout names (`planned.copy.path`, relative to the tree root), so a
// redrawn copy renders again. Empty when the file names no readable copy.
async function plannedCopyDigest(content: string, root: string): Promise<string> {
  try {
    const copy = (JSON.parse(content) as { planned?: { copy?: { path?: string } } }).planned?.copy?.path;
    if (copy === undefined) return "";
    return cacheKey([await readFile(path.join(root, copy), "utf8")]);
  } catch {
    return "";
  }
}

async function renderSchematic(
  file: string,
  angle: string | undefined,
  views: string,
  options: SchematicOptions,
  layout = false
): Promise<{ dir: string; stem: string; manifest: Manifest }> {
  const content = await readFile(file, "utf8");
  const stem = path.basename(file, ".json");
  const hash = cacheKey([
    stem,
    content,
    views,
    angle ?? "",
    await toolFingerprint(options.shapesCommand),
    layout ? await plannedCopyDigest(content, options.workspaceRoot) : await artDigest(file),
    layout ? path.basename(options.gameInstall ?? "") : ""
  ]);
  const cached = inFlight.get(hash);
  if (cached !== undefined) return cached;

  const dir = path.join(options.publicDir, hash);

  const task = (async () => {
    const manifestPath = path.join(dir, `${stem}.json`);
    let manifest: Manifest;
    try {
      manifest = JSON.parse(await readFile(manifestPath, "utf8")) as Manifest;
      if (manifest.published === undefined) throw new Error("render not finished");
    } catch {
      await mkdir(dir, { recursive: true });
      const args = ["schematic", file, "--out", dir, "--views", views];
      if (angle !== undefined) args.push("--angle", angle);
      if (layout && options.gameInstall !== null && options.gameInstall !== undefined) {
        args.push("--game", options.gameInstall);
      }
      try {
        await runTool(options.shapesCommand, args);
        manifest = JSON.parse(await readFile(manifestPath, "utf8")) as Manifest;
      } catch (error) {
        // A directory with no manifest in it would be served as an empty one:
        // the cache holds only finished renders.
        await rm(dir, { recursive: true, force: true });
        throw error;
      }

      // Renames each rendered file to its own content hash and records the
      // result in the manifest, so a rerun on unchanged inputs, hitting the
      // cache above, need not rename anything a second time.
      manifest.published = [];
      for (const rendered of manifest.files) {
        const published = await hashedBasename(rendered);
        await rename(rendered, path.join(path.dirname(rendered), published));
        manifest.published.push(published);
      }
      await writeFile(manifestPath, JSON.stringify(manifest));
    }
    return { dir, stem, manifest };
  })();

  inFlight.set(hash, task);
  return task;
}

// The legend of the figure a `::schematic` directive for the same code
// renders: the representative each selector resolves to, for the materials
// table. Null when the code names no blocktype or the tool fails; the
// directive's own render reports that, so this stays silent. Shares the
// render cache, so asking for both costs one invocation.
export async function schematicLegend(
  code: string,
  views: string,
  angle: string | undefined,
  options: SchematicOptions
): Promise<LegendRow[] | null> {
  const colon = code.indexOf(":");
  if (colon < 0) return null;
  const file = await resolveBlocktypeFile(code.slice(0, colon), code.slice(colon + 1), options.workspaceRoot);
  if (file === null) return null;
  try {
    const { manifest } = await renderSchematic(file, angle, views, options);
    return manifest.legend;
  } catch {
    return null;
  }
}

// The legend a reader uses against the plans: the number printed in the
// cells, where the tool prints one, the colour, the block's own name, and the
// selector kept last for anyone matching the figure against the mod's data.
// A tool that numbers no cell leaves the column out: a number the drawing
// does not carry keys nothing, and the colour keys the row instead.
function legendTable(legend: LegendRow[], name: LegendNamer | undefined): string {
  const numbered = legend.some((row) => row.display !== undefined);
  const rows = legend
    .map((row) => {
      const named = name !== undefined ? name(row) : `<code>${escapeHtml(row.selector)}</code>`;
      return (
        `<tr>${numbered ? `<td>${row.display ?? row.number}</td>` : ""}` +
        `<td><span class="schematic-swatch" style="background:${row.color}"></span></td>` +
        `<td>${named}</td>` +
        `<td><code class="schematic-matches">${escapeHtml(row.selector)}</code></td></tr>`
      );
    })
    .join("");
  return (
    `<table class="schematic-legend"><thead><tr>${numbered ? "<th>#</th>" : ""}<th>Colour</th>` +
    `<th>Name</th><th>Matches</th></tr></thead><tbody>${rows}</tbody></table>`
  );
}

// What a directive a writer put in a page asks of its figure: `layers="0-9"` shows those plans only, `names="2=refractory
// brick; 3=..."` words the legend and drops the codes from it, and `caption` replaces the line under the drawing.
interface FigureText {
  layers: { from: number; to: number } | null;
  names: Map<number, string> | null;
  caption: string | null;
}

function figureText(node: LeafDirective): FigureText {
  const layers = node.attributes?.["layers"] ?? null;
  const names = node.attributes?.["names"] ?? null;
  const range = layers === null ? null : /^(-?\d+)(?:-(-?\d+))?$/.exec(layers.trim());
  if (layers !== null && range === null) throw new Error(`layers="${layers}" is not a layer or a range of layers`);
  return {
    layers: range === null ? null : { from: Number(range[1]), to: Number(range[2] ?? range[1]) },
    names:
      names === null
        ? null
        : new Map(
            names.split(";").map((entry): [number, string] => {
              const at = entry.indexOf("=");
              if (at < 0 || !/^\d+$/.test(entry.slice(0, at).trim())) throw new Error(`names has no number in "${entry}"`);
              return [Number(entry.slice(0, at)), entry.slice(at + 1).trim()];
            })
          ),
    caption: node.attributes?.["caption"] ?? null
  };
}

// What the plans of a named figure print in place of the tool's number: a number and a colour, or null for a cell
// the player leaves open, drawn blank.
type Cells = Map<number, { number: number; color: string } | null>;

// The legend in the writer's words, and the plans' cells to match it: rows worded alike are one, numbered from 1 in
// the order of the tool's numbers, and an optional row is left out. A number a shown plan carries for any other row
// that `names` does not word is an error. `names` is keyed by the tool's numbers.
async function namedLegend(
  dir: string,
  files: string[],
  legend: LegendRow[],
  names: Map<number, string>
): Promise<{ table: string; cells: Cells }> {
  const drawn = new Set<number>();
  for (const file of files) {
    const svg = await readFile(path.join(dir, file), "utf8");
    for (const match of svg.matchAll(/class="number"[^>]*>(\d+)</g)) drawn.add(Number(match[1]));
  }
  const cells: Cells = new Map();
  const merged = new Map<string, { number: number; color: string }>();
  const unnamed: number[] = [];
  const shown = legend
    .map((row) => ({ row, number: row.display ?? row.number }))
    .filter(({ number }) => drawn.has(number))
    .sort((a, b) => a.number - b.number);
  for (const { row, number } of shown) {
    if (row.optional) {
      cells.set(number, null);
      continue;
    }
    const name = names.get(number);
    if (name === undefined) {
      unnamed.push(number);
      continue;
    }
    const cell = merged.get(name) ?? { number: merged.size + 1, color: row.color };
    merged.set(name, cell);
    cells.set(number, cell);
  }
  if (unnamed.length > 0) throw new Error(`names words no ${unnamed.join(", ")}, which the plans show`);
  const rows = [...merged].map(
    ([name, cell]) =>
      `<tr><td>${cell.number}</td><td><span class="schematic-swatch" style="background:${cell.color}"></span></td>` +
      `<td>${escapeHtml(name)}</td></tr>`
  );
  const table =
    `<table class="schematic-legend schematic-named"><thead><tr><th>#</th><th>Colour</th><th>Name</th></tr></thead>` +
    `<tbody>${rows.join("")}</tbody></table>`;
  return { table, cells };
}

// Black on a light fill, white on a dark one, as the tool inks its numbers.
function ink(color: string): string {
  const [r, g, b] = [1, 3, 5].map((at) => parseInt(color.slice(at, at + 2), 16)) as [number, number, number];
  return 0.299 * r + 0.587 * g + 0.114 * b > 140 ? "black" : "white";
}

// A plan cell the tool drew, with the number it printed in it.
const PLAN_CELL = /(<rect class="cell[^"]*"[^>]*?\/>)<text class="number"([^>]*)>(\d+)<\/text>/g;

function redrawn(svg: string, cells: Cells): string {
  return svg.replace(PLAN_CELL, (whole, rect: string, text: string, number: string) => {
    const cell = cells.get(Number(number));
    if (cell === undefined) return whole;
    if (cell === null) return rect.replace(/ fill="[^"]*"/, ' fill="none"');
    return (
      rect.replace(/ fill="[^"]*"/, ` fill="${cell.color}"`) +
      `<text class="number"${text.replace(/ fill="[^"]*"/, ` fill="${ink(cell.color)}"`)}>${cell.number}</text>`
    );
  });
}

// The glyphs a planned layout's plans are written in, with what each stands for.
function glyphTable(glyphs: { glyph: string; meaning: string }[]): string {
  const rows = glyphs
    .map((row) => `<tr><td><code>${escapeHtml(row.glyph)}</code></td><td>${escapeHtml(row.meaning)}</td></tr>`)
    .join("");
  return (
    `<table class="schematic-legend"><thead><tr><th>Glyph</th><th>Meaning</th></tr></thead>` +
    `<tbody>${rows}</tbody></table>`
  );
}

// The Y layer each published plan draws: `published[i]` is the renamed
// `files[i]`, so a plan entry's own path finds its published name by
// position. Empty for a manifest that lists no plans.
function planLayers(manifest: Manifest): Map<string, number> {
  const layers = new Map<string, number>();
  for (const plan of manifest.plans ?? []) {
    const index = manifest.files.findIndex((file) => path.basename(file) === path.basename(plan.file));
    const published = index >= 0 ? manifest.published[index] : undefined;
    if (published !== undefined) layers.set(published, plan.layer);
  }
  return layers;
}

// The caption the tool writes inside a plan SVG names that plan's own layer,
// so two drawings of one course differ there and nowhere else; it is left out
// when the two are compared.
const PLAN_CAPTION = /(<text\b[^>]*>)[^<]*[Ll]ayer[^<]*(<\/text>)/g;

// The compass letter the tool writes over a plan's edge.
const PLAN_NORTH = /(<text class="edge"[^>]*>)north(<\/text>)/g;

interface PlanImage {
  file: string;
  // Set on a run of layers the tool drew alike, which the figure shows once.
  label: string | null;
  alt: string;
}

// Writes `svg` beside `file` under its own content hash and returns that basename.
async function publishPlan(dir: string, file: string, svg: string): Promise<string> {
  const name = `${file.split(".")[0]}.${cacheKey([svg]).slice(0, 8)}.svg`;
  await writeFile(path.join(dir, name), svg);
  return name;
}

// The plan images a figure shows: one per layer, except that a run of
// consecutive layers drawn alike is shown once and says which courses it
// stands for. A course is counted from 1 at the build's lowest layer. A plan
// the manifest gives no layer for is shown as the tool drew it and never
// collapsed. `flat` words a build one course high for a reader who stands at
// the foot of the plan.
async function planImages(
  dir: string,
  files: string[],
  layers: Map<string, number>,
  title: string,
  cells: Cells | null,
  flat: boolean
): Promise<PlanImage[]> {
  const ground = Math.min(...layers.values());
  const drawings: (string | null)[] = [];
  for (const file of files) {
    try {
      const svg = await readFile(path.join(dir, file), "utf8");
      drawings.push(cells === null ? svg : redrawn(svg, cells));
    } catch {
      drawings.push(null);
    }
  }
  const shapes = drawings.map((svg, at) => svg?.replace(PLAN_CAPTION, "") ?? files[at]);

  const images: PlanImage[] = [];
  for (let at = 0; at < files.length; ) {
    const file = files[at] ?? "";
    const from = layers.get(file);
    let end = at;
    while (
      from !== undefined &&
      end + 1 < files.length &&
      shapes[end + 1] === shapes[at] &&
      layers.get(files[end + 1] ?? "") !== undefined
    ) {
      end++;
    }
    const to = layers.get(files[end] ?? "");
    const run = end > at && from !== undefined && to !== undefined;
    const course = from === undefined ? null : from - ground + 1;
    const span = run ? `${from - ground + 1} to ${to - ground + 1}` : null;
    const svg =
      flat && typeof drawings[at] === "string" ? drawings[at]?.replace(PLAN_NORTH, "$1far side$2") : drawings[at];
    images.push({
      file:
        course === null || svg === null || svg === undefined
          ? file
          : await publishPlan(dir, file, svg.replace(PLAN_CAPTION, `$1${span !== null ? "" : flat ? "From above" : `Course ${course}`}$2`)),
      label: span === null ? null : `Courses ${span}, all alike`,
      alt:
        span !== null
          ? `${title}, courses ${span}`
          : flat
            ? `${title}, from above`
            : course === null
            ? `${title}, plan`
            : `${title}, course ${course}`
    });
    at = end + 1;
  }
  return images;
}

// Where the drawing is seen from, and which way the build's front points when
// the tool recorded one.
function captionText(front: string | null | undefined): string {
  const facing = front === null || front === undefined ? "" : ` the front faces ${front};`;
  return `Seen from the south-east;${facing} north is up in the plans.`;
}

// The site serves apps/site/public at its root, so a file under
// apps/site/public/schematics/<hash>/ answers at "/schematics/<hash>/...".
// The iso drawing comes first at the figure's full width, then the plans in a
// row beneath it, then the caption and the legend.
async function figureHtml(
  dir: string,
  hash: string,
  manifest: Manifest,
  title: string,
  legendName: LegendNamer | undefined,
  text: FigureText
): Promise<string> {
  const isIso = (file: string): boolean => file.includes("-iso");
  const iso = manifest.published.find(isIso);
  const layers = planLayers(manifest);
  const plans = manifest.published.filter((file) => {
    if (isIso(file)) return false;
    const layer = layers.get(file);
    return text.layers === null || (layer !== undefined && layer >= text.layers.from && layer <= text.layers.to);
  });
  if (text.layers !== null && plans.length === 0) throw new Error("layers names no plan of this build");
  const named = text.names === null ? null : await namedLegend(dir, plans, manifest.legend, text.names);
  const flat = text.caption !== null && new Set(layers.values()).size === 1;
  const images = await planImages(dir, plans, layers, title, named?.cells ?? null, flat);

  const parts: string[] = [];
  if (iso !== undefined) {
    const alt = escapeHtml(`${title}, cutaway`);
    parts.push(`<img class="schematic-iso" src="/schematics/${hash}/${iso}" alt="${alt}"${sizeAttributes(readImageSize(path.join(dir, iso)))}/>`);
  }
  if (images.length > 0) {
    const cells = images
      .map((image) => {
        const label =
          image.label === null ? "" : `<span class="schematic-plan-label">${escapeHtml(image.label)}</span>`;
        return (
          `<span class="schematic-plan">` +
          `<img src="/schematics/${hash}/${image.file}" alt="${escapeHtml(image.alt)}"${sizeAttributes(readImageSize(path.join(dir, image.file)))}/>${label}</span>`
        );
      })
      .join("");
    parts.push(`<div class="schematic-plans">${cells}</div>`);
  }
  parts.push(`<figcaption>${escapeHtml(text.caption ?? captionText(manifest.front))}</figcaption>`);
  if (named !== null) {
    parts.push(named.table);
    return `<figure class="schematic">${parts.join("")}</figure>`;
  }
  parts.push(
    manifest.planned !== undefined ? glyphTable(manifest.planned.glyphs) : legendTable(manifest.legend, legendName)
  );
  return `<figure class="schematic">${parts.join("")}</figure>`;
}

function directiveSource(node: LeafDirective): string {
  const attrs = Object.entries(node.attributes ?? {})
    .filter((entry): entry is [string, string] => entry[1] !== null && entry[1] !== undefined)
    .map(([key, value]) => `${key}="${value}"`)
    .join(" ");
  return `::${node.name}{${attrs}}`;
}

interface Match {
  parent: Parent;
  index: number;
  node: LeafDirective;
}

// A directive that cannot be drawn leaves nothing on the page: the reason is a warning, and an error where the
// run requires its pictures.
function refused(node: LeafDirective, options: SchematicOptions, page: string, reason: string): Html {
  options.warnings.push(reason);
  options.errors?.push(`${page}: ${directiveSource(node)}: ${reason}`);
  return { type: "html", value: "" };
}

async function drawnFigure(
  node: LeafDirective,
  dir: string,
  manifest: Manifest,
  title: string,
  options: SchematicOptions,
  page: string
): Promise<Html> {
  try {
    const text = figureText(node);
    const value = await figureHtml(dir, path.basename(dir), manifest, title, options.legendName, text);
    return { type: "html", value };
  } catch (error) {
    return refused(node, options, page, error instanceof Error ? error.message : String(error));
  }
}

const LAYOUT_NAME = /^[\w-]+\/[\w-]+$/;

async function findLayout(layout: string, root: string): Promise<string | null> {
  for (const dir of layoutDirs(root)) {
    const file = path.join(dir, `${layout}.json`);
    if (await stat(file).then((entry) => entry.isFile(), () => false)) return file;
  }
  return null;
}

// The figure of `::schematic{layout="<family>/<machine>"}`: the planned layout
// file of `layoutDirs`, drawn per layer with its glyph legend.
async function renderLayout(
  node: LeafDirective,
  layout: string,
  options: SchematicOptions,
  page: string
): Promise<Html> {
  const views = node.attributes?.["views"] ?? "plan,iso";
  const angle = node.attributes?.["angle"] ?? undefined;
  const title = node.attributes?.["title"] ?? layout;
  const file = LAYOUT_NAME.test(layout) ? await findLayout(layout, options.workspaceRoot) : null;
  if (file === null) {
    return refused(node, options, page, `no planned layout found for schematic layout "${layout}"`);
  }

  let dir: string;
  let manifest: Manifest;
  try {
    ({ dir, manifest } = await renderSchematic(file, angle, views, options, true));
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return refused(node, options, page, `schematic tool failed for layout "${layout}": ${message}`);
  }
  for (const warning of manifest.warnings) {
    options.warnings.push(`schematic layout "${layout}": ${warning}`);
  }
  return drawnFigure(node, dir, manifest, title, options, page);
}

async function renderOne(node: LeafDirective, options: SchematicOptions, page: string): Promise<Html> {
  const layout = node.attributes?.["layout"];
  if (layout !== undefined && layout !== null) return renderLayout(node, layout, options, page);

  const code = node.attributes?.["code"];
  const views = node.attributes?.["views"] ?? "plan,iso";
  const angle = node.attributes?.["angle"] ?? undefined;
  // The page's own title, which names every image of the figure; a directive
  // a writer put in a page by hand may name none, and falls back to the code.
  const title = node.attributes?.["title"] ?? code ?? "";

  if (code === undefined || code === null || !code.includes(":")) {
    return refused(node, options, page, `schematic directive with no valid code: ${directiveSource(node)}`);
  }

  const [domain, ...rest] = code.split(":");
  const blockCode = rest.join(":");
  const file = domain !== undefined ? await resolveBlocktypeFile(domain, blockCode, options.workspaceRoot) : null;
  if (file === null) {
    return refused(node, options, page, `no blocktype found for schematic code "${code}"`);
  }

  let dir: string;
  let manifest: Manifest;
  try {
    ({ dir, manifest } = await renderSchematic(file, angle, views, options));
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return refused(node, options, page, `schematic tool failed for "${code}": ${message}`);
  }
  // The tool's own diagnostics, an unresolved selector among them: the figure
  // still renders, degraded, so they reach the build's warnings.
  for (const warning of manifest.warnings) {
    options.warnings.push(`schematic "${code}": ${warning}`);
  }

  return drawnFigure(node, dir, manifest, title, options, page);
}

export function schematicDirective(options: SchematicOptions, page = "page") {
  return async (tree: Root): Promise<void> => {
    const matches: Match[] = [];
    visit(tree, "leafDirective", (node: LeafDirective, index, parent) => {
      if (node.name === "schematic" && index !== undefined && parent !== undefined) {
        matches.push({ parent, index, node });
      }
    });

    for (const { parent, index, node } of matches) {
      const html = await renderOne(node, options, page);
      parent.children.splice(index, 1, html);
    }
  };
}
