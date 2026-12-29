import { describe, expect, it } from "vitest";
import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import type { PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const site = path.resolve(here, "../../../apps/site");
const built = path.join(site, "src/content/preview/iiex/index.json");

const indexOf = (section: string, key: string): PageIndex =>
  JSON.parse(readFileSync(path.join(site, `src/content/${section}/${key}/index.json`), "utf8")) as PageIndex;

// The addresses of live-urls.txt under /preview/iiex/ answer from the written content index, with no dist:
// as a page of the preview side, or as a redirect whose target is a page of the current side.
// Reads the output of `pnpm content`; with none written there is nothing to read.
describe.skipIf(!existsSync(built))("the old preview addresses of iiex", () => {
  const prefix = "/preview/iiex/";
  const urls = readFileSync(path.join(site, "e2e/live-urls.txt"), "utf8")
    .split("\n")
    .filter((line) => line.startsWith(prefix));

  // Fails if an address answers nowhere, or a redirect names a page that is not there.
  it("each resolve to a page or to a redirect whose target is a page", () => {
    const later = indexOf("preview", "iiex");
    const pages = new Map<string, Set<string>>(
      (["current", "preview"] as const).map((section) => [
        section,
        new Set(indexOf(section, "iiex").pages.map((page) => page.slug))
      ])
    );
    const exists = (route: string): boolean => {
      const match = /^\/(current|preview)\/iiex\/(.*?)\/?(#.*)?$/.exec(route);
      return match !== null && (pages.get(match[1] ?? "")?.has(match[2] === "" ? "Home" : (match[2] ?? "")) ?? false);
    };
    expect(urls.length).toBeGreaterThan(200);
    const lost = urls.filter((url) => {
      const slug = url.slice(prefix.length).replace(/\/$/, "");
      if (slug === "" || pages.get("preview")?.has(slug) === true) return false;
      const target = later.redirects?.[slug];
      return target === undefined || !exists(target);
    });
    expect(lost).toEqual([]);
  });
});
