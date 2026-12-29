// Copies the images a wiki page names from its wiki's `images/` folder into the
// site, under a content-hashed name, and points the page's markdown at the copy.
import { createHash } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, readFileSync, statSync } from "node:fs";
import path from "node:path";
import { visit } from "unist-util-visit";
import { readImageSize } from "./imageSize.js";
import type { Root as HastRoot, Element } from "hast";

export interface ImageOptions {
  // Absolute path of the wiki's markdown directory, or null for a page with
  // none behind it; its `images/` folder is the only place an image is read.
  wikiDir: string | null;
  // apps/site/public/images: the site serves this at "/images/".
  publicDir: string;
  errors: string[];
}

export function defaultImageOptions(errors: string[] = []): ImageOptions {
  return { wikiDir: null, publicDir: path.resolve(import.meta.dirname, "../../../apps/site/public/images"), errors };
}

const FOLDER = "images";
const SCHEME = /^([a-z][a-z0-9+.-]*:|\/|#)/i;

/**
 * Copies one image of the wiki's `images/` folder into the site's public folder.
 *
 * @param options The wiki and public folders; `wikiDir` must not be null.
 * @param src The image's path from the wiki directory, as a page would write it.
 * @param page The page or file named in the error.
 * @returns The public path "/images/<name>.<hash8><ext>" and the file's size; null, with an error, when `src` is no file
 *   under `images/`, and null without one when it lies outside it.
 */
export function publishWikiImage(options: ImageOptions, src: string, page: string): { src: string; width: number | null; height: number | null } | null {
  const { wikiDir } = options;
  if (wikiDir === null) return null;
  const folder = path.join(wikiDir, FOLDER);
  const resolved = path.resolve(wikiDir, decodeURI(src));
  if (path.relative(folder, resolved).startsWith("..")) return null;
  if (!existsSync(resolved) || !statSync(resolved).isFile()) {
    options.errors.push(`image ${src} on ${page} is not a file under ${FOLDER}/ of ${wikiDir}`);
    return null;
  }
  const bytes = readFileSync(resolved);
  const hash = createHash("sha256").update(bytes).digest("hex").slice(0, 8);
  const { name, ext } = path.parse(resolved);
  const file = `${name}.${hash}${ext}`;
  mkdirSync(options.publicDir, { recursive: true });
  copyFileSync(resolved, path.join(options.publicDir, file));
  const size = readImageSize(resolved);
  return { src: `/images/${file}`, width: size === null ? null : Math.round(size.width), height: size === null ? null : Math.round(size.height) };
}

// An `img` whose src resolves, from the wiki directory, to a file under
// `images/` is copied to `<publicDir>/<name>.<hash8><ext>`, its src becomes
// "/images/<that name>" and its width and height the file's own size. A src that resolves under `images/` to no file is an
// error naming `page`. Every other src is left as written.
export function rehypeWikiImages(options: ImageOptions, page: string) {
  return (tree: HastRoot): void => {
    if (options.wikiDir === null) return;
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "img") return;
      const src = node.properties["src"];
      if (typeof src !== "string" || SCHEME.test(src)) return;
      const published = publishWikiImage(options, src, page);
      if (published === null) return;
      node.properties["src"] = published.src;
      if (published.width !== null && published.height !== null) {
        node.properties["width"] = published.width;
        node.properties["height"] = published.height;
      }
    });
  };
}
