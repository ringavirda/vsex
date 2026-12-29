// remark-directive handler for `::plant{page="..." recording="..."}` and
// `::plant{setup="..."}`: reads the draw.io page or the setup file's figure and
// the setup recording, checks the one against the other, writes
// the figure's data under the site's public plants folder and rewrites the
// directive into the figure's raw HTML (an mdast `html` node). The inline
// `:plant{recording="..." value="id.name"}` becomes the text of one recorded
// steady value or constant.
import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { visit } from "unist-util-visit";
import type { LeafDirective, TextDirective } from "mdast-util-directive";
import type { Html, Parent, Root, Text } from "mdast";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { cacheKey } from "../cache.js";
import { escapeHtml } from "../naming.js";
import { checkPlant, needsRecording, staleBlocks, type PlantCheck, type PlantResolver } from "./check.js";
import { readDrawioFile } from "./drawio.js";
import { readFigure } from "./figure.js";
import type { PlantDrawio, PlantPage, PlantPicture, PlantRecording } from "./model.js";
import type { PlantPictures, PlantStructures } from "./pictures.js";
import { formatRecorded, inPlayerUnits, Plant } from "./Plant.js";

/** Bumped when the data file's shape changes, so the files written before it stop answering. */
export const PLANT_PIPELINE = 5;

/** The data file a figure fetches: its page as read, the box links and pictures, and the trimmed recording. */
export interface PlantData {
  pipeline: number;
  page: PlantPage;
  links: PlantCheck["links"];
  /** Each box's card picture by box id; a box with none is absent. */
  pictures: Record<string, PlantPicture>;
  recording: PlantRecording;
}

export interface PlantOptions {
  /** Absolute paths of the section's drawing, its setup files and its recordings folder; null for a section with none. */
  plants: { drawio: string | null; setups: string | null; recordings: string } | null;
  /** apps/site/public/plants: the site serves this at "/plants/". */
  publicDir: string;
  resolve: PlantResolver;
  /** Answers a page slug of the section with its route and title; null for a slug no page answers. */
  pageRoute: (slug: string) => { route: string; title: string } | null;
  /** Answers a box's code with its card picture. */
  picture: PlantPictures;
  /** Answers a cell's `structure` with its whole-structure picture. */
  structure: PlantStructures;
  errors: string[];
  warnings: string[];
  /** Drawings read so far by path, so a run reads each file once. */
  reads: Map<string, Promise<unknown>>;
}

/** The options of a render with no drawing behind it: every directive is an error. */
export function defaultPlantOptions(warnings: string[], errors: string[] = []): PlantOptions {
  return {
    plants: null,
    publicDir: path.resolve(path.dirname(new URL(import.meta.url).pathname), "../../../../apps/site/public/plants"),
    resolve: () => ({ kind: "unowned" }),
    pageRoute: () => null,
    picture: () => Promise.resolve(null),
    structure: () => Promise.resolve(null),
    errors,
    warnings,
    reads: new Map()
  };
}

/** The file stem a page's exports carry: the name lowercased, runs of other characters as "-". */
export function exportName(pageName: string): string {
  return pageName.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");
}

function readDrawioOnce(options: PlantOptions, file: string): Promise<PlantDrawio> {
  let pending = options.reads.get(file);
  if (pending === undefined) {
    pending = readDrawioFile(file);
    options.reads.set(file, pending);
  }
  return pending as Promise<PlantDrawio>;
}

function readSetupOnce(options: PlantOptions, file: string): Promise<unknown> {
  let pending = options.reads.get(file);
  if (pending === undefined) {
    pending = readFile(file, "utf8").then((bytes) => JSON.parse(bytes) as unknown);
    options.reads.set(file, pending);
  }
  return pending;
}

async function readRecording(dir: string, name: string): Promise<{ bytes: string; recording: PlantRecording } | string> {
  if (!/^[a-z0-9][a-z0-9-]*$/.test(name)) return `recording "${name}" is not a recording name`;
  let bytes: string;
  try {
    bytes = await readFile(path.join(dir, `${name}.json`), "utf8");
  } catch {
    return `recording "${name}" is not found in ${dir}`;
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(bytes);
  } catch (error) {
    return `recording "${name}" is not valid JSON: ${(error as Error).message}`;
  }
  if (typeof parsed !== "object" || parsed === null) return `recording "${name}" is not a JSON object`;
  const recording = parsed as Partial<PlantRecording>;
  if (recording.schema !== 1) return `recording "${name}" is schema ${String(recording.schema)}, not 1`;
  return { bytes, recording: { runs: {}, machines: {}, mods: {}, ...recording } as PlantRecording };
}

// The recording as the setup places its machines, for a figure that reads nothing else of it.
function fromSetup(page: PlantPage, recording: PlantRecording): PlantRecording {
  const machines: PlantRecording["machines"] = {};
  const hold = (id: string | undefined, code: string | undefined): void => {
    if (id !== undefined && code !== undefined) machines[id] = { code, units: {}, series: {}, steady: {}, constants: {} };
  };
  for (const box of page.boxes) {
    hold(box.machine, box.code);
    for (const port of box.ports ?? []) hold(port.machine, port.code);
  }
  return { ...recording, game: "", mods: {}, runs: {}, machines };
}

// The recording cut to the runs and machines the page draws.
function trimmed(page: PlantPage, recording: PlantRecording): PlantRecording {
  const runIds = new Set<string>();
  const machineIds = new Set<string>();
  for (const run of page.runs) (run.kind === "run" ? runIds : machineIds).add(run.id);
  for (const box of page.boxes) {
    if (box.machine !== undefined) machineIds.add(box.machine);
    for (const port of box.ports ?? []) {
      if (port.machine !== undefined) machineIds.add(port.machine);
      if (port.run !== undefined) runIds.add(port.run);
    }
  }
  for (const text of page.texts) {
    if (text.binding !== undefined) (text.binding.kind === "run" ? runIds : machineIds).add(text.binding.id);
  }
  const pick = <T>(all: Record<string, T>, ids: Set<string>): Record<string, T> =>
    Object.fromEntries(Object.entries(all).filter(([id]) => ids.has(id)));
  return { ...recording, runs: pick(recording.runs, runIds), machines: pick(recording.machines, machineIds) };
}

// The figure the page holds: the Plant's static frame, which the site replaces
// with the live Plant on mount, and the caption with the export links.
function figure(data: PlantData, dataPath: string): Html {
  const { page, recording } = data;
  const name = exportName(page.name);
  const exports = ["light.png", "light.svg", "dark.png", "dark.svg"].map(
    (suffix) => `<a href="/plants/${name}-${suffix}">${suffix.replace(".", " ")}</a>`
  );
  const versions = [...Object.entries(recording.mods).map(([mod, version]) => `${mod} ${version}`), `game ${recording.game}`];
  const source = recording.game === "" ? "Drawn from its setup" : `Recorded on ${versions.join(", ")}`;
  const frame = renderToStaticMarkup(createElement(Plant, { data, placeholder: true }));
  const drawn = /viewBox="\S+ \S+ (\S+) \S+"/.exec(frame)?.[1] ?? "1";
  return {
    type: "html",
    value:
      `<figure class="plant" style="--plant-width:${drawn}" data-plant="${escapeHtml(dataPath)}" data-export="${name}">` +
      `<div class="plant-frame">${frame}</div>` +
      `<figcaption>${escapeHtml(page.name)}. ${escapeHtml(source)}. ${exports.join(" ")}</figcaption>` +
      `</figure>`
  };
}

async function renderOne(
  node: LeafDirective,
  options: PlantOptions,
  where: string
): Promise<Html | null> {
  const fail = (message: string): null => {
    options.errors.push(`${where}: plant: ${message}`);
    return null;
  };
  const pageName = node.attributes?.["page"];
  const setupName = node.attributes?.["setup"];
  const given = node.attributes?.["recording"];
  if ((typeof pageName === "string") === (typeof setupName === "string")) {
    return fail('the directive needs exactly one of page="..." and setup="..."');
  }
  if (options.plants === null) return fail("this section has no drawing");

  let page: PlantPage;
  let recordingName: string;
  let label: string;
  if (typeof pageName === "string") {
    if (typeof given !== "string") return fail('the directive needs page="..." and recording="..."');
    if (options.plants.drawio === null) return fail("this section has no drawing");
    let drawio: PlantDrawio;
    try {
      drawio = await readDrawioOnce(options, options.plants.drawio);
    } catch (error) {
      return fail(`cannot read ${options.plants.drawio}: ${(error as Error).message}`);
    }
    const found = drawio.pages.find((entry) => entry.name === pageName);
    if (found === undefined) return fail(`page "${pageName}" is not in ${path.basename(options.plants.drawio)}`);
    page = found;
    recordingName = given;
    label = pageName;
  } else {
    if (typeof setupName !== "string" || !/^[a-z0-9][a-z0-9-]*$/.test(setupName)) {
      return fail(`setup "${String(setupName)}" is not a setup name`);
    }
    if (options.plants.setups === null) return fail("this section has no setups");
    const file = path.join(options.plants.setups, `${setupName}.json`);
    let setup: unknown;
    try {
      setup = await readSetupOnce(options, file);
    } catch (error) {
      return fail(`cannot read ${file}: ${(error as Error).message}`);
    }
    const problems: string[] = [];
    const read = readFigure(setup, problems);
    for (const problem of problems) fail(`setup "${setupName}": ${problem}`);
    if (read === null) return null;
    page = read;
    recordingName = typeof given === "string" ? given : setupName;
    label = setupName;
  }

  const read = await readRecording(options.plants.recordings, recordingName);
  if (typeof read === "string") return fail(read);
  const { bytes } = read;
  let recording = read.recording;

  if (typeof setupName === "string") {
    const stale = staleBlocks(page, recording);
    if (stale.length > 0) {
      const named = `plant "${label}": its recording differs from its setup (${stale.join("; ")})`;
      if (needsRecording(page)) {
        options.warnings.push(`${where}: ${named}; the figure is left out`);
        return {
          type: "html",
          value: `<p class="plant-pending">The figure of ${escapeHtml(page.name)} follows the next recording.</p>`
        };
      }
      options.warnings.push(`${where}: ${named}; the figure is built from the setup alone`);
      recording = fromSetup(page, recording);
    }
  }

  const check = checkPlant(page, recording, options.resolve);
  for (const error of check.errors) fail(`"${label}": ${error}`);
  for (const warning of check.warnings) options.warnings.push(`${where}: plant "${label}": ${warning}`);
  for (const warning of page.warnings) options.warnings.push(`${where}: ${warning}`);

  if (typeof setupName === "string") {
    for (const box of page.boxes) {
      if (box.page === undefined) continue;
      const target = options.pageRoute(box.page);
      if (target === null) fail(`"${label}": box ${box.id}: page ${box.page} is not a page of this wiki`);
      else check.links[box.id] = target;
    }
  }

  const pictures: PlantData["pictures"] = {};
  for (const box of page.boxes) {
    if (box.structure !== undefined) {
      const drawn = options.plants.setups === null ? null : await options.structure(box.structure, options.plants.setups);
      if (drawn === null) fail(`"${label}": box ${box.id}: structure ${box.structure} has no picture`);
      else pictures[box.id] = drawn;
      continue;
    }
    const picture = box.code === undefined ? null : await options.picture(box.code);
    if (picture !== null) pictures[box.id] = picture;
  }
  const data: PlantData = { pipeline: PLANT_PIPELINE, page, links: check.links, pictures, recording: trimmed(page, recording) };
  const key = cacheKey([
    JSON.stringify(page),
    bytes,
    String(PLANT_PIPELINE),
    JSON.stringify(check.links),
    JSON.stringify(pictures)
  ]);
  const file = `${key}/${exportName(page.name)}.json`;
  await mkdir(path.join(options.publicDir, key), { recursive: true });
  await writeFile(path.join(options.publicDir, file), JSON.stringify(data) + "\n");
  return figure(data, `/plants/${file}`);
}

/**
 * The text of a recorded value: `id.name` names a run or machine of the
 * recording and one of its steady values or, for a machine, its constants, a
 * steady value first. A number is set at its unit's decimals with its unit, a
 * word as recorded.
 * @returns The text, or the reason there is none.
 */
export function recordedValue(recording: PlantRecording, key: string): { text: string } | { error: string } {
  const dot = key.indexOf(".");
  const id = key.slice(0, dot);
  const name = key.slice(dot + 1);
  if (dot <= 0 || name === "") return { error: `value "${key}" is not id.name` };
  const owners = [recording.runs[id], recording.machines[id]].filter((owner) => owner !== undefined);
  if (owners.length === 0) return { error: `recording "${recording.setup}" has no run or machine "${id}"` };
  for (const owner of owners) {
    const steady = owner.steady[name];
    if (typeof steady === "string") return { text: steady };
    if (typeof steady === "number") return { text: formatRecorded(steady, owner.units[name], inPlayerUnits(recording)) };
    const constant = "constants" in owner ? owner.constants[name] : undefined;
    if (constant !== undefined) return { text: formatRecorded(constant[0], constant[1], inPlayerUnits(recording)) };
  }
  return { error: `recording "${recording.setup}" has no steady value or constant "${key}"` };
}

async function valueOne(node: TextDirective, options: PlantOptions, where: string): Promise<Text | null> {
  const fail = (message: string): null => {
    options.errors.push(`${where}: plant: ${message}`);
    return null;
  };
  const recordingName = node.attributes?.["recording"];
  const key = node.attributes?.["value"];
  if (typeof recordingName !== "string" || typeof key !== "string") {
    return fail('the inline directive needs recording="..." and value="..."');
  }
  if (options.plants === null) return fail("this section has no drawing");
  const read = await readRecording(options.plants.recordings, recordingName);
  if (typeof read === "string") return fail(read);
  const value = recordedValue(read.recording, key);
  return "error" in value ? fail(value.error) : { type: "text", value: value.text };
}

/**
 * The remark plugin for `::plant{page recording}` and `:plant{recording value}`.
 * A directive that fails a check is dropped from the page and its errors land
 * in `options.errors`.
 * @param options What the section's drawing, recordings and resolver are.
 * @param where The page's name, prefixed to every message.
 */
export function plantDirective(options: PlantOptions, where: string) {
  return async (tree: Root): Promise<void> => {
    const matches: { parent: Parent; index: number; node: LeafDirective }[] = [];
    visit(tree, "leafDirective", (node: LeafDirective, index, parent) => {
      if (node.name === "plant" && index !== undefined && parent !== undefined) {
        matches.push({ parent, index, node });
      }
    });

    for (const { parent, index, node } of matches) {
      const html = await renderOne(node, options, where);
      parent.children.splice(index, 1, html ?? { type: "html", value: "" });
    }

    const inline: { parent: Parent; index: number; node: TextDirective }[] = [];
    visit(tree, "textDirective", (node: TextDirective, index, parent) => {
      if (node.name === "plant" && index !== undefined && parent !== undefined) {
        inline.push({ parent, index, node });
      }
    });
    for (const { parent, index, node } of inline) {
      const text = await valueOne(node, options, where);
      parent.children.splice(index, 1, text ?? { type: "text", value: "" });
    }
  };
}
