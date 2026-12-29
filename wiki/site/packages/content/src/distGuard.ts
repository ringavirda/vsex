// The checks that keep a site from being built out of a content run that lacks its pictures or ended in error. The
// content build calls `pictureRefusals` and records its outcome with `writeStatus`; `scripts/dist.sh` runs this
// module's `preflight` and `status` commands, and the prerender reads `statusRefusals`.
import { existsSync } from "node:fs";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { toolFingerprint } from "./cache.js";
import { defaultShapeOptions } from "./shape.js";
import { resolveGameLangPath, workspaceRoot } from "./sources.js";

// What a content run records beside its output, for the steps that turn it into a site.
export interface BuildStatus {
  // Whether the run required its pictures.
  pictures: boolean;
  // How many errors the run ended with.
  errors: number;
}

export const STATUS_FILE = "build-status.json";

export async function writeStatus(outDir: string, status: BuildStatus): Promise<void> {
  await mkdir(outDir, { recursive: true });
  await writeFile(path.join(outDir, STATUS_FILE), JSON.stringify(status) + "\n");
}

/**
 * Why a run that requires its pictures cannot start.
 *
 * @param shapesCommand The shape tool the run would draw with.
 * @param gameLangPath The game's `en.json` as the run found it, null when it found none.
 * @returns One line per missing piece: the tool does not answer `fingerprint`, or the game lang is not found. Empty
 * when the run can start.
 */
export async function pictureRefusals(shapesCommand: string, gameLangPath: string | null): Promise<string[]> {
  const refusals: string[] = [];
  if ((await toolFingerprint(shapesCommand)) === "") {
    refusals.push(
      `the shape tool "${shapesCommand}" does not answer \`fingerprint\`: build tools/shapes, or set EXWIKI_NO_PICTURES=1 for a run without pictures`
    );
  }
  if (gameLangPath === null) {
    refusals.push("the game lang is not found: set VINTAGE_STORY or link the install as .game/<version> in the tree");
  }
  return refusals;
}

/**
 * Why a dist cannot be started in this environment.
 *
 * @param env The process environment: EXWIKI_NO_PICTURES, VINTAGE_STORY.
 * @param command The shape tool the dist would draw with.
 * @returns A line for a run set to skip its pictures, then the lines of {@link pictureRefusals}. Empty when a dist may
 * start.
 */
export async function preflightRefusals(
  env: NodeJS.ProcessEnv = process.env,
  command: string = defaultShapeOptions([], null).shapesCommand
): Promise<string[]> {
  const refusals: string[] = [];
  if (env["EXWIKI_NO_PICTURES"] === "1") {
    refusals.push("EXWIKI_NO_PICTURES=1 is set: a dist is never built from a run without pictures");
  }
  refusals.push(...(await pictureRefusals(command, resolveGameLangPath(workspaceRoot()))));
  return refusals;
}

/**
 * Why the content a dist would be built from cannot be used.
 *
 * @param contentDir The folder the content run wrote (`apps/site/src/content`).
 * @returns A line when the run left no status, did not require its pictures, or ended with errors. Empty when the
 * content is fit for a dist.
 */
export async function statusRefusals(contentDir: string): Promise<string[]> {
  const file = path.join(contentDir, STATUS_FILE);
  if (!existsSync(file)) return [`${file} is missing: run \`pnpm content\` to the end first`];
  let status: BuildStatus;
  try {
    status = JSON.parse(await readFile(file, "utf8")) as BuildStatus;
  } catch {
    return [`${file} is not readable: run \`pnpm content\` again`];
  }
  const refusals: string[] = [];
  if (!status.pictures) refusals.push("the content run was made without its pictures");
  if (status.errors > 0) refusals.push(`the content run ended with ${String(status.errors)} error(s)`);
  return refusals;
}

async function main(command: string | undefined): Promise<void> {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const refusals =
    command === "preflight"
      ? await preflightRefusals()
      : command === "status"
        ? await statusRefusals(path.resolve(here, "../../../apps/site/src/content"))
        : [`unknown command "${String(command)}": preflight or status`];
  for (const refusal of refusals) console.error(`dist refused: ${refusal}`);
  if (refusals.length > 0) process.exitCode = 1;
}

if (process.argv[1] !== undefined && fileURLToPath(import.meta.url) === path.resolve(process.argv[1])) {
  await main(process.argv[2]);
}
