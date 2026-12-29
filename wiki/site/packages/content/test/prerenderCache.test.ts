import { mkdir, mkdtemp, readdir, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { beforeEach, describe, expect, it } from "vitest";
import {
  bundleHash,
  cachedOrRendered,
  filesHash,
  pageKey,
  prerenderCacheRoot,
  routeInputs
} from "../src/prerenderCache.js";

let root: string;
let contentDir: string;
let cache: string;
let drawn: string[];

beforeEach(async () => {
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-prerender-"));
  contentDir = path.join(root, "content");
  cache = path.join(root, "cache");
  drawn = [];
  await mkdir(path.join(contentDir, "current", "iiex", "text"), { recursive: true });
  await writeFile(path.join(contentDir, "current", "section.json"), "{}");
  await writeFile(path.join(contentDir, "current", "iiex", "index.json"), "{}");
  await writeFile(path.join(contentDir, "current", "iiex", "text", "Lathe.html"), "<p>lathe</p>");
  await writeFile(path.join(contentDir, "current", "iiex", "text", "Shaper.html"), "<p>shaper</p>");
});

// What the script does for one route: key it from the bundle and the route's inputs, draw on a miss.
async function prerender(route: string, bundle = "bundle-a"): Promise<{ html: string; reused: boolean }> {
  const key = pageKey(bundle, "salt", route, await filesHash(routeInputs(contentDir, route)));
  const { page, reused } = await cachedOrRendered(cache, key, () => {
    drawn.push(route);
    return Promise.resolve({ html: `drawn ${route} from ${bundle}`, names: [] });
  });
  return { html: page.html, reused };
}

describe("the prerender cache", () => {
  it("takes the root from the environment and falls back to the home cache", () => {
    expect(prerenderCacheRoot({ EXWIKI_PRERENDER_CACHE: "/x/y" })).toBe("/x/y");
    expect(prerenderCacheRoot({ EXWIKI_PRERENDER_CACHE: "" })).toBe(path.join(os.homedir(), ".cache", "exwiki", "prerender"));
  });

  it("names the inputs of a page, a key's tab and a section", () => {
    expect(routeInputs(contentDir, "/current/iiex/Lathe/")).toEqual([
      path.join(contentDir, "current", "section.json"),
      path.join(contentDir, "current", "iiex", "index.json"),
      path.join(contentDir, "current", "iiex", "text", "Lathe.html")
    ]);
    expect(routeInputs(contentDir, "/")).toEqual([]);
  });

  it("reuses an unchanged page and redraws only the page whose input changed", async () => {
    expect((await prerender("/current/iiex/Lathe/")).reused).toBe(false);
    expect((await prerender("/current/iiex/Shaper/")).reused).toBe(false);
    drawn.length = 0;

    expect((await prerender("/current/iiex/Lathe/")).reused).toBe(true);
    expect((await prerender("/current/iiex/Shaper/")).reused).toBe(true);
    expect(drawn).toEqual([]);

    await writeFile(path.join(contentDir, "current", "iiex", "text", "Lathe.html"), "<p>lathe, edited</p>");
    expect((await prerender("/current/iiex/Lathe/")).reused).toBe(false);
    expect((await prerender("/current/iiex/Shaper/")).reused).toBe(true);
    expect(drawn).toEqual(["/current/iiex/Lathe/"]);
  });

  it("redraws every page when the bundle changes", async () => {
    await prerender("/current/iiex/Lathe/");
    drawn.length = 0;
    const again = await prerender("/current/iiex/Lathe/", "bundle-b");
    expect(again).toEqual({ html: "drawn /current/iiex/Lathe/ from bundle-b", reused: false });
    expect(drawn).toEqual(["/current/iiex/Lathe/"]);
  });

  it("files nothing for a render that rejects and leaves no temporary file", async () => {
    await expect(cachedOrRendered(cache, "k", () => Promise.reject(new Error("boom")))).rejects.toThrow("boom");
    await prerender("/current/iiex/Lathe/");
    expect((await readdir(cache)).filter((name) => name.startsWith(".tmp-"))).toEqual([]);
    expect(await readdir(cache)).toHaveLength(1);
  });
});

describe("the bundle hash", () => {
  it("follows scripts and the size of an asset, and ignores the prerender's own output", async () => {
    const dist = path.join(root, "dist");
    await mkdir(path.join(dist, "assets"), { recursive: true });
    await mkdir(path.join(dist, "plants"), { recursive: true });
    await mkdir(path.join(dist, "current"), { recursive: true });
    await writeFile(path.join(dist, "shell.html"), "<div id=root></div>");
    await writeFile(path.join(dist, "assets", "app.js"), "a");
    await writeFile(path.join(dist, "assets", "font.woff2"), "1234");
    const base = await bundleHash(dist);

    await writeFile(path.join(dist, "index.html"), "prerendered");
    await writeFile(path.join(dist, "404.html"), "prerendered");
    await writeFile(path.join(dist, "current", "index.html"), "prerendered");
    await writeFile(path.join(dist, "plants", "x-light.png"), "png");
    expect(await bundleHash(dist)).toBe(base);

    await writeFile(path.join(dist, "assets", "app.js"), "b");
    const changed = await bundleHash(dist);
    expect(changed).not.toBe(base);

    await writeFile(path.join(dist, "assets", "font.woff2"), "12345");
    expect(await bundleHash(dist)).not.toBe(changed);
  });
});
