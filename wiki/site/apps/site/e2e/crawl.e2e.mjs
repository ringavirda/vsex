// Visits every page of the build in Chromium, at 1440 and 390 px, and checks
// the page and every internal link and anchor in the whole site. Run with
// `pnpm e2e:full`; E2E_DIST and E2E_CRAWL_WORKERS (default 8) apply.
import assert from "node:assert/strict";
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { after, before, describe, it } from "node:test";
import { chromium } from "playwright";
import { confPath, dist, parseConf, resolveRequest, startServer } from "./lib.mjs";

const conf = parseConf(readFileSync(confPath, "utf8"));
const WORKERS = Number(process.env["E2E_CRAWL_WORKERS"] ?? 8);
const SKIPPED_DIRS = new Set([
  "assets",
  "renders",
  "schematics",
  "pagefind",
  "images",
  "plants",
  "brand"
]);

function routes(dir = dist, out = []) {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) {
      if (dir !== dist || !SKIPPED_DIRS.has(name)) routes(path, out);
    } else if (name === "index.html") {
      out.push("/" + relative(dist, dir) + (dir === dist ? "" : "/"));
    }
  }
  return out;
}

// Runs inside the page: what the checks need to know about it.
function inspect() {
  const text = (selector) => document.querySelector(selector)?.textContent?.trim() ?? "";
  const images = [...document.images];
  for (const image of images) image.loading = "eager";
  return Promise.all(
    images.map((image) =>
      image.complete
        ? undefined
        : new Promise((done) => {
            image.addEventListener("load", done, { once: true });
            image.addEventListener("error", done, { once: true });
            setTimeout(done, 8000);
          })
    )
  ).then(() => ({
    title: document.title.trim(),
    description:
      document.querySelector('meta[name="description"]')?.getAttribute("content")?.trim() ?? "",
    h1: text("h1"),
    brokenImages: images
      .filter((image) => image.naturalWidth === 0)
      .map((image) => image.getAttribute("src")),
    tallImages: images
      .filter((image) => image.getBoundingClientRect().height > window.innerHeight * 0.8 + 1)
      .map((image) => `${image.getAttribute("src")} (${Math.round(image.getBoundingClientRect().height)}px)`),
    homeTab: document.querySelector("nav.key-tabs .key-home-tab")?.getAttribute("href") ?? null,
    links: [...document.querySelectorAll("a[href]")].map((a) => a.getAttribute("href")),
    ids: [...document.querySelectorAll("[id]")].map((el) => el.id),
    scrollWidth: document.documentElement.scrollWidth,
    clientWidth: document.documentElement.clientWidth,
    scrollHeight: document.documentElement.scrollHeight,
    clientHeight: document.documentElement.clientHeight,
    leadBottom: document.querySelector(".key-home h1")?.getBoundingClientRect().bottom ?? null,
    firstRowBottom: (() => {
      const tiles = [...document.querySelectorAll(".home-guide .guide-stage:first-child .tiles > li")];
      if (tiles.length === 0) return null;
      const top = tiles[0].getBoundingClientRect().top;
      return Math.max(...tiles.filter((tile) => tile.getBoundingClientRect().top === top).map((tile) => tile.getBoundingClientRect().bottom));
    })(),
    mapOrder: [...(document.querySelector(".home-map")?.children ?? [])].map((child) => child.className)
  }));
}

const isBook = (url) => /\/books\/[^/]*\.pdf(\?|$)/.test(url);

// The home's lead and the guide map's first row lie inside the first screen; the map continues below.
function firstScreen(route, info, width) {
  const problems = [];
  if (info.leadBottom === null || info.leadBottom > info.clientHeight)
    problems.push(`${route}: the home's lead ends at ${info.leadBottom}px, past the first screen at ${width}x${info.clientHeight}`);
  if (info.firstRowBottom === null || info.firstRowBottom > info.clientHeight)
    problems.push(`${route}: the guide map's first row ends at ${info.firstRowBottom}px, past the first screen at ${width}x${info.clientHeight}`);
  return problems;
}

describe("every page of the build", () => {
  let server;
  let browser;
  const REFRESH = /<meta http-equiv="refresh" content="0; url=([^"]+)"/;
  const stubs = new Map();
  const pages = ["/404.html"];
  for (const route of routes()) {
    const refresh = REFRESH.exec(readFileSync(resolveRequest(dist, route, conf).file, "utf8"));
    if (refresh === null) pages.push(route);
    else stubs.set(route, refresh[1]);
  }
  const results = new Map();
  const problems = [];

  before(async () => {
    assert.ok(
      existsSync(join(dist, "index.html")),
      `no build at ${dist}; run pnpm dist or set E2E_DIST`
    );
    server = await startServer(dist);
    browser = await chromium.launch();
  });
  after(async () => {
    await browser?.close();
    await server?.close();
  });

  it("loads clean at 1440 and 390 px with a title, description and h1", async () => {
    const queue = [...pages];
    const worker = async () => {
      let current = "";
      const watch = (page, width) => {
        page.setDefaultTimeout(15000);
        const note = (what) => problems.push(`${current} at ${width}px: ${what}`);
        page.on("console", (message) => {
          if (message.type() === "error" && !isBook(message.location().url))
            note(`console: ${message.text()}`);
        });
        page.on("pageerror", (error) => note(`page error: ${error.message}`));
        page.on("requestfailed", (request) => {
          if (!isBook(request.url())) note(`failed request: ${request.url()}`);
        });
        page.on("response", (response) => {
          if (response.status() >= 400 && !isBook(response.url()))
            note(`${response.status()}: ${response.url()}`);
        });
        return page;
      };
      const wideContext = await browser.newContext({ viewport: { width: 1440, height: 900 } });
      const narrowContext = await browser.newContext({ viewport: { width: 390, height: 844 } });
      const wide = watch(await wideContext.newPage(), 1440);
      const narrow = watch(await narrowContext.newPage(), 390);
      while ((current = queue.shift()) !== undefined) {
        const route = current;
        await wide.goto(server.origin + route, { waitUntil: "networkidle" });
        const info = await wide.evaluate(inspect);
        results.set(route, info);
        if (info.title === "") problems.push(`${route}: no title`);
        if (info.description === "") problems.push(`${route}: no description`);
        if (info.h1 === "") problems.push(`${route}: no h1`);
        for (const src of info.brokenImages) problems.push(`${route}: broken image ${src}`);
        for (const tall of info.tallImages) problems.push(`${route}: picture taller than 80vh at 1440 px: ${tall}`);
        if (info.mapOrder.length > 0) problems.push(...firstScreen(route, info, 1440));
        await narrow.goto(server.origin + route, { waitUntil: "networkidle" });
        const small = await narrow.evaluate(inspect);
        if (small.mapOrder.length > 0 && small.mapOrder.slice(0, 2).join() !== "home-guide,home-releases")
          problems.push(`${route}: the home at 390px opens with ${small.mapOrder.slice(0, 2).join()}, not the guide and the releases`);
        if (small.mapOrder.length > 0) problems.push(...firstScreen(route, small, 390));
        if (small.scrollWidth > small.clientWidth) {
          problems.push(`${route}: overflows 390px by ${small.scrollWidth - small.clientWidth}px`);
        }
      }
      await wideContext.close();
      await narrowContext.close();
    };
    await Promise.all(Array.from({ length: WORKERS }, worker));
    console.log(`crawled ${results.size} pages; ${stubs.size} moved stubs not crawled`);
    assert.equal(results.size, pages.length);
    assert.deepEqual(problems, []);
  });

  it("sends every moved stub to a crawled page, and to an anchor that page has", () => {
    const lost = [...stubs]
      .filter(([, target]) => {
        const [path, anchor] = target.split("#");
        const page = results.get(path);
        return page === undefined || (anchor !== undefined && !page.ids.includes(decodeURIComponent(anchor)));
      })
      .map(([route, target]) => `${route} -> ${target}`);
    assert.deepEqual(lost, []);
  });

  it("reaches the mod's home in one click from every page of a mod with kind tabs, and the library returns to the mod", () => {
    const framed = new Set(
      [...results].filter(([, info]) => info.homeTab !== null).map(([route]) => route.split("/").slice(1, 3).join("/"))
    );
    assert.ok(framed.size > 0, "no mod page has a home tab");
    const lost = [];
    for (const [route, info] of results) {
      const [section, key] = route.split("/").slice(1, 3);
      if (!framed.has(`${section}/${key}`) || route === `/${section}/${key}/`) continue;
      if (info.homeTab !== `/${section}/${key}/`) lost.push(`${route}: home tab ${info.homeTab}`);
    }
    for (const key of framed) {
      const library = results.get(`/${key}/library/`);
      if (library === undefined) lost.push(`/${key}/library/: not built`);
      else if (library.homeTab !== `/${key}/`) lost.push(`/${key}/library/: home tab ${library.homeTab}`);
    }
    assert.equal(results.get("/library/")?.homeTab, null, "the shared library shows a mod's tabs");
    assert.deepEqual(lost, []);
  });

  it("has no dead internal link or anchor", () => {
    const dead = [];
    const files = new Map();
    for (const [route, info] of results) {
      for (const href of info.links) {
        if (/^[a-z][a-z0-9+.-]*:|^\/\//i.test(href)) continue;
        const [target, anchor] = href.split("#");
        const to = target === "" ? route : new URL(target, "http://x" + route).pathname;
        if (isBook(to)) continue;
        const answer = resolveRequest(dist, to, conf);
        if (answer.status !== 200) {
          dead.push(`${route} -> ${href}`);
          continue;
        }
        if (anchor !== undefined && anchor !== "" && answer.file.endsWith(".html")) {
          const known = results.get(to) ?? results.get(to + "/") ?? files.get(answer.file);
          const ids =
            known?.ids ??
            [...readFileSync(answer.file, "utf8").matchAll(/ id="([^"]*)"/g)].map((m) => m[1]);
          files.set(answer.file, { ids });
          if (!ids.includes(decodeURIComponent(anchor)))
            dead.push(`${route} -> ${href} (no such anchor)`);
        }
      }
    }
    assert.deepEqual(dead, []);
  });
});
