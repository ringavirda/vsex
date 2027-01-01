import { describe, expect, it } from "vitest";
import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import type { PageIndex } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const site = path.resolve(here, "../../../apps/site");
const built = path.join(site, "src/content/current/iiex/former.json");

// The addresses of live-urls.txt under /preview/iiex/ answer from the written former.json, with no dist, each with a
// page of the current side as its target. Reads the output of `pnpm content`; with none written there is nothing to
// read.
describe.skipIf(!existsSync(built))("the old preview addresses of iiex", () => {
  const prefix = "/preview/iiex/";
  const urls = readFileSync(path.join(site, "e2e/live-urls.txt"), "utf8")
    .split("\n")
    .filter((line) => line.startsWith(prefix));

  // Fails if an address has no entry, or an entry names a page that is not there.
  it("each have an entry whose target is a page of the current side", () => {
    const former = JSON.parse(readFileSync(built, "utf8")) as Record<string, string>;
    const index = JSON.parse(readFileSync(path.join(site, "src/content/current/iiex/index.json"), "utf8")) as PageIndex;
    const pages = new Set(index.pages.map((page) => page.slug));
    const exists = (route: string): boolean => {
      const match = /^\/current\/iiex\/(.*?)\/?(#.*)?$/.exec(route);
      return match !== null && (match[1] === "" || pages.has(match[1] ?? ""));
    };
    expect(urls.length).toBeGreaterThan(200);
    const lost = urls.filter((url) => {
      const target = former[url.endsWith("/") ? url : `${url}/`];
      return target === undefined || !exists(target);
    });
    expect(lost).toEqual([]);
  });
});
