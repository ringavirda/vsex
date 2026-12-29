// The render cache every lane and run shares: a finished render directory,
// named by its cache hash, kept outside any lane's publicDir. A lane looks
// its hash up here before drawing and, having drawn, files the result here.
import { randomBytes } from "node:crypto";
import { copyFile, link, mkdir, readFile, readdir, rename, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";

/**
 * The shared cache's root.
 *
 * @param env The environment; `EXWIKI_RENDER_CACHE` overrides the default.
 * @returns `EXWIKI_RENDER_CACHE` when set and not empty, else `~/.cache/exwiki/renders`.
 */
export function sharedRenderRoot(env: Record<string, string | undefined> = process.env): string {
  const set = env["EXWIKI_RENDER_CACHE"];
  return set !== undefined && set !== "" ? set : path.join(os.homedir(), ".cache", "exwiki", "renders");
}

// Copies the tree at `from` to `to`, hard-linking each file and falling back to a copy
// where linking fails (another filesystem).
async function linkTree(from: string, to: string): Promise<void> {
  await mkdir(to, { recursive: true });
  for (const entry of await readdir(from, { withFileTypes: true })) {
    const source = path.join(from, entry.name);
    const target = path.join(to, entry.name);
    if (entry.isDirectory()) await linkTree(source, target);
    else await link(source, target).catch(() => copyFile(source, target));
  }
}

function tempName(dir: string, hash: string): string {
  return path.join(dir, `.tmp-${hash}-${String(process.pid)}-${randomBytes(4).toString("hex")}`);
}

// Whether a directory already holds a finished render of `stem`: its manifest, with no missing texture.
async function finished(dir: string, stem: string): Promise<boolean> {
  try {
    const manifest = JSON.parse(await readFile(path.join(dir, `${stem}.json`), "utf8")) as { missingTextures?: string[] };
    return (manifest.missingTextures ?? []).length === 0;
  } catch {
    return false;
  }
}

/**
 * Fills `dir` from the shared cache when the cache holds `hash`. The files are
 * hard-linked, so `dir` must never be written into; a redraw removes it first.
 * A `dir` already holding a finished render is left alone.
 *
 * @param hash The render's cache hash.
 * @param dir The lane's own directory for the hash; replaced whole, never filled in part.
 * @param stem The shape file's name without extension; its `<stem>.json` is the manifest.
 * @returns Whether `dir` now holds a finished render.
 */
export async function adoptShared(hash: string, dir: string, stem: string): Promise<boolean> {
  if (await finished(dir, stem)) return true;
  const shared = path.join(sharedRenderRoot(), hash);
  if (!(await finished(shared, stem))) return false;
  const temp = tempName(path.dirname(dir), hash);
  try {
    await linkTree(shared, temp);
    await rm(dir, { recursive: true, force: true });
    await rename(temp, dir);
  } catch {
    await rm(temp, { recursive: true, force: true });
    return finished(dir, stem);
  }
  return true;
}

/**
 * Files a finished render in the shared cache. The directory is assembled under
 * a temporary name inside the shared root and renamed into place in one step, so
 * a reader never sees half of it; when another run filed the hash first, this
 * copy is discarded. A render drawn short of textures is not filed. Never throws:
 * a cache that cannot be written leaves the render in `dir` as it was.
 *
 * @param hash The render's cache hash.
 * @param dir The finished render, which stays in place.
 * @param stem The shape file's name without extension.
 */
export async function publishShared(hash: string, dir: string, stem: string): Promise<void> {
  const root = sharedRenderRoot();
  const target = path.join(root, hash);
  const temp = tempName(root, hash);
  try {
    if (!(await finished(dir, stem)) || (await finished(target, stem))) return;
    await mkdir(root, { recursive: true });
    await linkTree(dir, temp);
    await rename(temp, target);
  } catch {
    // another run filed it first, or the root cannot be written
  } finally {
    await rm(temp, { recursive: true, force: true });
  }
}
