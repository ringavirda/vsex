// The on-disk cache the figure tools write into: a directory named after
// what the tool was given, and image names carrying their own content hash.
import { execFile } from "node:child_process";
import { createHash } from "node:crypto";
import { statSync } from "node:fs";
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import { promisify } from "node:util";

const execFileAsync = promisify(execFile);

// The directory name a set of inputs is cached under. Two runs with the same
// inputs answer from the directory the first one filled.
export function cacheKey(parts: string[]): string {
  const hash = createHash("sha1");
  for (const part of parts) hash.update(part).update("|");
  return hash.digest("hex").slice(0, 12);
}

// Inserts the file's own content hash before its extension, e.g.
// "thing-iso.png" becomes "thing-iso.a1b2c3d4.png": the CDN key changes
// whenever the tool's output does, even though the directory name (the cache
// key) does not, so a stale day-old cache entry stops matching.
export async function hashedBasename(file: string): Promise<string> {
  const content = await readFile(file);
  const hash = createHash("sha1").update(content).digest("hex").slice(0, 8);
  const ext = path.extname(file);
  return `${path.basename(file, ext)}.${hash}${ext}`;
}

// The view a published image name carries: "thing-iso.a1b2c3d4.png" is the
// iso view. Null when the name holds no view at all.
export function viewOf(published: string): string | null {
  const stem = published.split(".")[0] ?? "";
  const dash = stem.lastIndexOf("-");
  return dash < 0 ? null : stem.slice(dash + 1);
}

const fingerprints = new Map<string, Promise<string>>();

// The identity of the tool a cache entry was drawn by: the first line the
// tool prints for `fingerprint`, empty when it has no such command. The line
// changes with what the tool draws with, so those pictures live under keys of their own.
export function toolFingerprint(command: string): Promise<string> {
  let pending = fingerprints.get(command);
  if (pending === undefined) {
    pending = execFileAsync(command, ["fingerprint"], { encoding: "utf8" })
      .then(({ stdout }) => stdout.split("\n")[0]?.trim() ?? "")
      .catch(() => "");
    fingerprints.set(command, pending);
  }
  return pending;
}

const digests = new Map<string, Promise<string>>();

// The digest of the art a definition file's mod ships: every file under its
// `assets/*/shapes` and `assets/*/textures` trees, by path and content, and
// the game install's name. A polished shape or a repainted texture changes
// it, so the pictures drawn from the old art stop answering. Empty when no
// `assets` folder stands above the file.
export function artDigest(definitionFile: string): Promise<string> {
  const modDir = modDirOf(definitionFile);
  if (modDir === null) return Promise.resolve("");
  let pending = digests.get(modDir);
  if (pending === undefined) {
    pending = digestArt(modDir);
    digests.set(modDir, pending);
  }
  return pending;
}

export function resetArtDigestsForTest(): void {
  digests.clear();
  fingerprints.clear();
}

// The nearest ancestor of the file that holds an `assets` folder, or null.
export function modDirOf(file: string): string | null {
  let dir = path.dirname(path.resolve(file));
  for (;;) {
    if (path.basename(dir) !== "assets" && dirExistsSync(path.join(dir, "assets"))) return dir;
    const parent = path.dirname(dir);
    if (parent === dir) return null;
    dir = parent;
  }
}

function dirExistsSync(dir: string): boolean {
  try {
    return statSync(dir).isDirectory();
  } catch {
    return false;
  }
}

async function digestArt(modDir: string): Promise<string> {
  const hash = createHash("sha1");
  hash.update(path.basename(process.env["VINTAGE_STORY"] ?? "")).update("|");
  const assets = path.join(modDir, "assets");
  const domains = (await readdir(assets, { withFileTypes: true }))
    .filter((entry) => entry.isDirectory())
    .map((entry) => entry.name)
    .sort();
  for (const domain of domains) {
    for (const tree of ["shapes", "textures"]) {
      const root = path.join(assets, domain, tree);
      for (const file of await filesUnder(root)) {
        hash.update(path.relative(modDir, file)).update("|");
        hash.update(await readFile(file)).update("|");
      }
    }
  }
  return hash.digest("hex").slice(0, 12);
}

// Every file under the directory, sorted by path; none when it is absent.
async function filesUnder(root: string): Promise<string[]> {
  let entries;
  try {
    entries = await readdir(root, { withFileTypes: true });
  } catch {
    return [];
  }
  const files: string[] = [];
  for (const entry of entries.sort((a, b) => a.name.localeCompare(b.name))) {
    const full = path.join(root, entry.name);
    if (entry.isDirectory()) files.push(...(await filesUnder(full)));
    else if (entry.isFile()) files.push(full);
  }
  return files;
}
