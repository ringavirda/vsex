// The plant-workspace fixture as the plant tests read it: its drawing and
// recording as text to mutate, and a resolver over its ppex families.
import { readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { readCatalogue } from "../src/catalogue.js";
import { isHiddenFamily } from "../src/generate.js";
import { plantResolver, type PlantResolver, type PlantTarget } from "../src/plant/check.js";
import { readDrawio } from "../src/plant/drawio.js";
import type { PlantPage, PlantRecording } from "../src/plant/model.js";
import { resolveSources } from "../src/sources.js";

const here = path.dirname(fileURLToPath(import.meta.url));
export const plantWorkspace = path.resolve(here, "fixtures/plant-workspace");
export const drawioFile = path.join(plantWorkspace, "legacy/docs/steelmaking.drawio");
export const recordingsDir = path.join(plantWorkspace, "legacy/tests/Integration.Tests/Setups/Recordings/1.22");

export const readDrawingText = (): Promise<string> => readFile(drawioFile, "utf8");
export const readRecordingText = (): Promise<string> => readFile(path.join(recordingsDir, "starter.json"), "utf8");

/** The text with `from` replaced by `to`; throws when `from` is absent, so a mutation never misses. */
export function swap(text: string, from: string, to: string): string {
  if (!text.includes(from)) throw new Error(`fixture holds no "${from}"`);
  return text.replace(from, to);
}

export function pageOf(drawing: string): PlantPage {
  return readDrawio(drawing).pages[0]!;
}

export function recordingOf(text: string): PlantRecording {
  return JSON.parse(text) as PlantRecording;
}

/** The fixture's ppex families as the plant resolver holds them; `ppex:valvehidden-*` is hidden. */
export async function fixtureTargets(): Promise<Map<string, PlantTarget[]>> {
  const source = resolveSources(plantWorkspace).find((row) => row.key === "ppex")!;
  const catalogue = await readCatalogue(source, null, []);
  const targets: PlantTarget[] = catalogue.families.map((family) => ({
    family,
    route: `/current/ppex/${family.code}/`,
    title: family.name,
    hidden: isHiddenFamily(["ppex:valvehidden-*"], family)
  }));
  return new Map([["ppex", targets]]);
}

/** A resolver over the fixture's ppex families; `ppex:valvehidden-*` is hidden. */
export async function fixtureResolver(): Promise<PlantResolver> {
  return plantResolver(await fixtureTargets());
}
