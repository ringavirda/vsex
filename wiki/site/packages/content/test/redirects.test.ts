import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { existsSync } from "node:fs";
import os from "node:os";
import path from "node:path";
import { handRedirectProblem, laterRedirects, movedRoutes, movedStub, writeMovedStubs } from "../src/redirects.js";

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

describe("later redirects", () => {
  const later = { pages: [{ slug: "Home" }, { slug: "mechanics/steam" }] };
  const current = {
    section: "current" as const,
    key: "iiex",
    pages: [{ slug: "Home" }, { slug: "blocks/gear" }, { slug: "mechanics/steam" }]
  };

  // Fails if a redirect names no section, so that it stays inside the later side, or a page the later side answers is redirected.
  it("sends a page only the current side has to its whole route there", () => {
    expect(laterRedirects(later, current, {})).toEqual({ "blocks/gear": "/current/iiex/blocks/gear/" });
  });

  it("lets a hand redirect win over a generated one", () => {
    expect(laterRedirects(later, current, { "blocks/gear": "/preview/iiex/mechanics/steam/" })).toEqual({
      "blocks/gear": "/preview/iiex/mechanics/steam/"
    });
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
