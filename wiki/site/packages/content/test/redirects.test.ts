import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { existsSync } from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  formerRedirects,
  handRedirectProblem,
  movedRoutes,
  movedStub,
  readHandRedirects,
  writeMovedStubs
} from "../src/redirects.js";

const index = {
  section: "preview" as const,
  key: "iiex",
  title: "iiex",
  pages: [
    { slug: "Home", title: "Home" },
    { slug: "blocks/furnace/cores", title: "Furnace Cores" }
  ],
  redirects: { "blocks/furnace/blastcore": "blocks/furnace/cores", "blocks/furnace/cupolacore": "blocks/furnace/cores" }
};

let temp: string;

beforeAll(async () => {
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-moved-"));
});

afterAll(async () => {
  await rm(temp, { recursive: true, force: true });
});

describe("moved routes", () => {
  it("lists one route per folded page, none of them a page of the key", () => {
    const routes = movedRoutes(index);
    expect(routes.map((route) => route.from)).toEqual([
      "/preview/iiex/blocks/furnace/blastcore/",
      "/preview/iiex/blocks/furnace/cupolacore/"
    ]);
    expect(routes.every((route) => route.to === "/preview/iiex/blocks/furnace/cores/")).toBe(true);
    expect(index.pages.some((page) => page.slug in index.redirects)).toBe(false);
  });

  // Fails if the stub drops the refresh, the canonical link or the search-index mark.
  it("writes a stub that refreshes to, and names as canonical, the page that took the route", () => {
    const html = movedStub("/preview/iiex/blocks/furnace/cores/", "Furnace Cores");
    expect(html).toContain('<meta http-equiv="refresh" content="0; url=/preview/iiex/blocks/furnace/cores/"/>');
    expect(html).toContain('<link rel="canonical" href="/preview/iiex/blocks/furnace/cores/"/>');
    expect(html).toContain("data-pagefind-ignore");
  });

  // Fails if a folded route gets no file, or one that points anywhere but at the new page.
  it("writes a stub per old route, and the Home stub", async () => {
    const written = await writeMovedStubs(temp, [index]);
    expect(written).toEqual([
      "/preview/iiex/Home/",
      "/preview/iiex/blocks/furnace/blastcore/",
      "/preview/iiex/blocks/furnace/cupolacore/"
    ]);
    for (const route of written.slice(1)) {
      const html = await readFile(path.join(temp, route, "index.html"), "utf8");
      expect(html).toContain('url=/preview/iiex/blocks/furnace/cores/"');
      expect(html).toContain("<title>Furnace Cores</title>");
    }
    expect(existsSync(path.join(temp, "preview/iiex/blocks/furnace/cores"))).toBe(false);
  });
});

describe("hand and former redirects", () => {
  const current = {
    section: "current" as const,
    key: "iiex",
    pages: [{ slug: "Home" }, { slug: "blocks/gear" }, { slug: "mechanics/steam" }]
  };
  const home = "/current/iiex/";

  // Fails if a page gets no entry at the former route, Home is sent to /Home/, or the former route itself is left out.
  it("sends every address of the former route to the same slug, and Home to the index", () => {
    const former = formerRedirects("/preview/iiex/", current, {});
    expect(former).toEqual({
      "/preview/iiex/": home,
      "/preview/iiex/Home/": home,
      "/preview/iiex/blocks/gear/": "/current/iiex/blocks/gear/",
      "/preview/iiex/mechanics/steam/": "/current/iiex/mechanics/steam/"
    });
    expect(Object.keys(former)[0]).toBe("/preview/iiex/");
  });

  // Fails if a page wins over a moved slug, or the former route does not follow a moved Home.
  it("lets a moved slug win over a page, the former route following Home", () => {
    const former = formerRedirects("/preview/iiex/", current, {
      "blocks/gear": "/current/iiex/Roadmap/",
      Home: "/current/iiex/mechanics/steam/",
      gone: "/current/iiex/blocks/gear/#cast"
    });
    expect(former["/preview/iiex/blocks/gear/"]).toBe("/current/iiex/Roadmap/");
    expect(former["/preview/iiex/"]).toBe("/current/iiex/mechanics/steam/");
    expect(former["/preview/iiex/gone/"]).toBe("/current/iiex/blocks/gear/#cast");
  });

  // Fails if the third argument writes no stubs, or a stub loses the hash or the title of the page it names.
  it("writes a stub for every route of the former map", async () => {
    const target = {
      section: "current" as const,
      key: "iiex",
      title: "iiex",
      pages: [{ slug: "blocks/gear", title: "Gear" }],
      redirects: {}
    };
    const written = await writeMovedStubs(temp, [target], {
      "/preview/iiex/former/": "/current/iiex/blocks/gear/#cast",
      "/preview/iiex/bare/": "/current/other/"
    });
    expect(written).toEqual(["/preview/iiex/former/", "/preview/iiex/bare/"]);
    const html = await readFile(path.join(temp, "preview/iiex/former/index.html"), "utf8");
    expect(html).toContain('url=/current/iiex/blocks/gear/#cast"');
    expect(html).toContain("<title>Gear</title>");
    expect(await readFile(path.join(temp, "preview/iiex/bare/index.html"), "utf8")).toContain("<title>/current/other/</title>");
  });

  // Fails if the named map is ignored and `redirects` is read for both, or the other way round.
  it("reads the map it is asked for, `redirects` by default", async () => {
    const file = path.join(temp, "_redirects.md");
    await writeFile(file, "---\nredirects:\n  a: /current/iiex/a/\nformer:\n  b: /current/iiex/b/\n---\n");
    expect(await readHandRedirects(file)).toEqual({ a: "/current/iiex/a/" });
    expect(await readHandRedirects(file, "former")).toEqual({ b: "/current/iiex/b/" });
    expect(await readHandRedirects(path.join(temp, "missing.md"), "former")).toEqual({});
  });

  // Fails if a whole route is taken for a slug of the key, or its hash is lost from the stub.
  it("writes a stub for a whole route with its hash and the title of the page it names", async () => {
    const target = {
      section: "current" as const,
      key: "iiex",
      title: "iiex",
      pages: [{ slug: "blocks/gear", title: "Gear" }],
      redirects: {}
    };
    const from = {
      section: "preview" as const,
      key: "iiex",
      title: "iiex",
      pages: [],
      redirects: { "blocks/gearold": "/current/iiex/blocks/gear/#cast" }
    };
    const written = await writeMovedStubs(temp, [target, from]);
    expect(written).toContain("/preview/iiex/blocks/gearold/");
    const html = await readFile(path.join(temp, "preview/iiex/blocks/gearold/index.html"), "utf8");
    expect(html).toContain('url=/current/iiex/blocks/gear/#cast"');
    expect(html).toContain("<title>Gear</title>");
  });

  // Fails if a redirect from a page of the key, or to a route or element that does not exist, passes.
  it("names what is wrong with a hand redirect", () => {
    const ids = new Map<string, Set<string> | null>([["/current/iiex/blocks/gear/", new Set(["cast"])]]);
    const pages = new Set(["mechanics/steam"]);
    expect(handRedirectProblem("old", "/current/iiex/blocks/gear/#cast", pages, ids)).toBeNull();
    expect(handRedirectProblem("mechanics/steam", "/current/iiex/blocks/gear/", pages, ids)).toContain("is a page");
    expect(handRedirectProblem("old", "/current/iiex/blocks/none/", pages, ids)).toContain("names no page");
    expect(handRedirectProblem("old", "/current/iiex/blocks/gear/#nope", pages, ids)).toContain("names no element");
  });
});
