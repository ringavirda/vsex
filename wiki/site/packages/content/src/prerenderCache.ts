// The prerender cache: a page's rendered HTML, kept outside any lane's dist and
// named by a key over everything the page's markup is made from.
import { createHash, randomBytes } from "node:crypto";
import { mkdir, readdir, readFile, rename, stat, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";

/** One prerendered page: its document HTML and the export names of the live setup figures it holds. */
export interface PrerenderedPage {
  html: string;
  names: string[];
}

/**
 * The prerender cache's root.
 *
 * @param env The environment; `EXWIKI_PRERENDER_CACHE` overrides the default.
 * @returns `EXWIKI_PRERENDER_CACHE` when set and not empty, else `~/.cache/exwiki/prerender`.
 */
export function prerenderCacheRoot(env: Record<string, string | undefined> = process.env): string {
  const set = env["EXWIKI_PRERENDER_CACHE"];
  return set !== undefined && set !== "" ? set : path.join(os.homedir(), ".cache", "exwiki", "prerender");
}

// Entries of a built site that the prerender itself writes: they never feed a page.
const OUTPUT_DIRS = new Set(["plants", "pagefind"]);
const OUTPUT_FILES = new Set(["index.html", "404.html"]);
// Files whose bytes, not only their name and size, are hashed.
const CODE_FILE = /\.(?:js|css|html)$/;

async function walk(root: string, dir: string, into: string[]): Promise<void> {
  for (const entry of await readdir(path.join(root, dir), { withFileTypes: true })) {
    const relative = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      if (dir === "" && OUTPUT_DIRS.has(entry.name)) continue;
      await walk(root, relative, into);
    } else if (!OUTPUT_FILES.has(entry.name)) {
      into.push(relative);
    }
  }
}

/**
 * A digest of the built bundle a page is rendered by: every file of the Vite
 * build and its public folders, the script and style files by content, the
 * rest (fonts, images, renders) by path and size. The prerender's own output
 * (`index.html` files, `404.html`, `plants/`, `pagefind/`) is left out; the
 * bare shell, `shell.html`, stands for the built `index.html`.
 *
 * @param distDir The site's dist folder, with `shell.html` already written.
 * @returns A hex digest.
 */
export async function bundleHash(distDir: string): Promise<string> {
  const files: string[] = [];
  await walk(distDir, "", files);
  files.sort();
  const hash = createHash("sha256");
  for (const file of files) {
    const full = path.join(distDir, file);
    hash.update(`${file}\0`);
    if (CODE_FILE.test(file)) hash.update(await readFile(full));
    else hash.update(String((await stat(full)).size));
    hash.update("\0");
  }
  return hash.digest("hex");
}

/**
 * A digest of files by path and content; a missing file counts as absent.
 *
 * @param files Absolute paths, hashed in the order given.
 * @returns A hex digest.
 */
export async function filesHash(files: string[]): Promise<string> {
  const hash = createHash("sha256");
  for (const file of files) {
    hash.update(`${file}\0`);
    try {
      hash.update(await readFile(file));
    } catch {
      hash.update("absent");
    }
    hash.update("\0");
  }
  return hash.digest("hex");
}

/**
 * The content files a route's markup is read from: its page text and its key's
 * and section's indexes. A route with no text of its own (a tab, the library)
 * has only the indexes.
 *
 * @param contentDir The built content folder, `apps/site/src/content`.
 * @param route A root-relative route with leading and trailing slash.
 * @returns Absolute paths, not checked for existence.
 */
export function routeInputs(contentDir: string, route: string): string[] {
  const parts = route.split("/").filter((part) => part !== "");
  const files: string[] = [];
  const [section, key, slug] = parts;
  if (section === undefined) return files;
  files.push(path.join(contentDir, section, "section.json"));
  if (key !== undefined) files.push(path.join(contentDir, section, key, "index.json"));
  if (parts.length === 2) files.push(path.join(contentDir, section, "text", `${key}.html`));
  if (slug !== undefined) files.push(path.join(contentDir, section, key!, "text", `${slug}.html`));
  return files;
}

/**
 * The cache key of one page.
 *
 * @param bundle The `bundleHash` of the built site.
 * @param salt A digest of what else shapes every page (the prerender script, the meta code, the site origin).
 * @param route The page's route.
 * @param inputs The `filesHash` of the route's content files.
 * @returns A hex key.
 */
export function pageKey(bundle: string, salt: string, route: string, inputs: string): string {
  return createHash("sha256").update([bundle, salt, route, inputs].join("\0")).digest("hex");
}

/**
 * Looks a page up in the cache.
 *
 * @param root The cache root.
 * @param key A `pageKey`.
 * @returns The page, or null when it is not filed or its file is unreadable.
 */
export async function readCachedPage(root: string, key: string): Promise<PrerenderedPage | null> {
  try {
    const page = JSON.parse(await readFile(path.join(root, `${key}.json`), "utf8")) as PrerenderedPage;
    return typeof page.html === "string" && Array.isArray(page.names) ? page : null;
  } catch {
    return null;
  }
}

/**
 * Files a page in the cache, through a temporary name and one rename so a
 * reader never sees half of it. Never throws: a cache that cannot be written
 * leaves the run as it was.
 *
 * @param root The cache root, created when missing.
 * @param key A `pageKey`.
 * @param page The rendered page.
 */
export async function writeCachedPage(root: string, key: string, page: PrerenderedPage): Promise<void> {
  try {
    await mkdir(root, { recursive: true });
    const temp = path.join(root, `.tmp-${key}-${String(process.pid)}-${randomBytes(4).toString("hex")}`);
    await writeFile(temp, JSON.stringify(page));
    await rename(temp, path.join(root, `${key}.json`));
  } catch {
    // Left uncached.
  }
}

/**
 * The page filed under `key`, or the one `render` draws, which is then filed.
 *
 * @param root The cache root.
 * @param key A `pageKey`.
 * @param render Draws the page; called only on a miss, its rejection passes through.
 * @returns The page and whether the cache supplied it.
 */
export async function cachedOrRendered(
  root: string,
  key: string,
  render: () => Promise<PrerenderedPage>
): Promise<{ page: PrerenderedPage; reused: boolean }> {
  const hit = await readCachedPage(root, key);
  if (hit !== null) return { page: hit, reused: true };
  const page = await render();
  await writeCachedPage(root, key, page);
  return { page, reused: false };
}
