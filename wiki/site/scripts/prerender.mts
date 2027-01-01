// Prerenders every route into apps/site/dist as static HTML, landing included:
// the landing route is rendered beside Vite's own dist/index.html and moved over it last, so every
// page starts from that shell, whose script tag and empty #root are kept first as dist/shell.html (in case
// a route needs the bare shell later). A visit to an unmatched path renders
// the app's own NotFound route, which becomes dist/404.html; nginx's
// `error_page 404 /404.html` serves it with a real 404 status.
// A `vite preview` server, a headless Chromium visiting each route, and the
// rendered DOM written out. The browser prefers reduced motion, so a live
// setup figure is written as its Plant at the last second once it is ready.
// Each figure's drawing is then exported for ModDB and the forum, light and
// dark, to dist/plants/<export>-<scheme>.png and .svg.
import { spawn, type ChildProcess } from "node:child_process";
import { existsSync } from "node:fs";
import { copyFile, mkdir, readdir, readFile, rename, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium, type Browser, type BrowserContext, type Page } from "playwright";
import { statusRefusals } from "../packages/content/dist/distGuard.js";
import { applyPageMeta } from "../packages/content/dist/pageMeta.js";
import {
  bundleHash,
  cachedOrRendered,
  filesHash,
  pageKey,
  prerenderCacheRoot,
  routeInputs,
  type PrerenderedPage
} from "../packages/content/dist/prerenderCache.js";
import { FORMER_FILE, writeMovedStubs } from "../packages/content/dist/redirects.js";
import { STRINGS } from "../packages/content/dist/strings.js";

interface PageIndex {
  section: string;
  key: string;
  title: string;
  pages: { slug: string; title: string }[];
  redirects?: Record<string, string>;
  tabs?: { id: string }[];
  books?: string[];
}

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");
const siteDir = path.join(repoRoot, "apps", "site");
const contentDir = path.join(siteDir, "src", "content");
const distDir = path.join(siteDir, "dist");
// "https://host", set for a deployment so canonical, og:url and og:image are
// absolute; unset, they are root-relative.
const SITE_ORIGIN = (process.env["EXWIKI_SITE_URL"] ?? "").replace(/\/+$/, "");
// Pages rendered at once, each in a tab of the one browser; EXWIKI_PRERENDER_WORKERS overrides.
const WORKERS = Math.max(1, Number(process.env["EXWIKI_PRERENDER_WORKERS"]) || Math.min(16, Math.floor(os.availableParallelism() / 2)));

// A free loopback port, so a preview server already listening elsewhere never collides with the build.
const PORT = await new Promise<number>((resolve, reject) => {
  const probe = createServer();
  probe.once("error", reject);
  probe.listen(0, "127.0.0.1", () => {
    const address = probe.address();
    probe.close(() =>
      typeof address === "object" && address
        ? resolve(address.port)
        : reject(new Error("prerender: no free port"))
    );
  });
});
const ORIGIN = `http://127.0.0.1:${PORT}`;

const refusals = await statusRefusals(contentDir);
if (refusals.length > 0) {
  for (const refusal of refusals) console.error(`prerender refused: ${refusal}`);
  process.exit(1);
}

// The built content indexes, not import.meta.glob: this script runs as plain
// Node, outside Vite's module graph.
async function readIndexes(): Promise<PageIndex[]> {
  const indexes: PageIndex[] = [];
  let sections: string[];
  try {
    sections = (await readdir(contentDir, { withFileTypes: true })).filter((entry) => entry.isDirectory()).map((entry) => entry.name);
  } catch {
    return indexes;
  }
  for (const section of sections) {
    const keys = await readdir(path.join(contentDir, section));
    for (const key of keys) {
      const file = path.join(contentDir, section, key, "index.json");
      try {
        indexes.push(JSON.parse(await readFile(file, "utf8")) as PageIndex);
      } catch {
        // Not a key directory (no index.json here).
      }
    }
  }
  return indexes;
}

interface SectionIndex {
  section: string;
  pages: { slug: string }[];
}

// The routes the moved keys answered at before, each with the route that answers now.
async function readFormer(indexes: PageIndex[]): Promise<Record<string, string>> {
  const former: Record<string, string> = {};
  for (const { section, key } of indexes) {
    const file = path.join(contentDir, section, key, FORMER_FILE);
    if (existsSync(file)) Object.assign(former, JSON.parse(await readFile(file, "utf8")));
  }
  return former;
}

async function readSectionIndexes(): Promise<SectionIndex[]> {
  const sections: SectionIndex[] = [];
  let names: string[];
  try {
    names = await readdir(contentDir);
  } catch {
    return sections;
  }
  for (const name of names) {
    try {
      sections.push(JSON.parse(await readFile(path.join(contentDir, name, "section.json"), "utf8")) as SectionIndex);
    } catch {
      // A section with no pages of its own.
    }
  }
  return sections;
}

function routesFor(indexes: PageIndex[], sections: SectionIndex[]): string[] {
  const routes = new Set<string>(["/", "/modders/", "/current/", "/preview/", "/library/"]);
  for (const section of sections) {
    for (const page of section.pages) routes.add(`/${section.section}/${page.slug}/`);
  }
  for (const index of indexes) {
    routes.add(`/${index.section}/${index.key}/`);
    for (const page of index.pages) {
      // The key's own index route is the one Home: no second copy of it is
      // rendered, and the app sends anyone who asks for one there.
      if (page.slug === "Home") continue;
      routes.add(`/${index.section}/${index.key}/${page.slug}/`);
    }
    if (index.tabs?.some((tab) => !["wiki", "guides", "design"].includes(tab.id)) !== true) continue;
    for (const tab of index.tabs) {
      if (["machines", "stations", "parts", "materials"].includes(tab.id)) routes.add(`/${index.section}/${index.key}/${tab.id}/`);
    }
    routes.add(`/${index.section}/${index.key}/library/`);
    for (const book of index.books ?? []) routes.add(`/${index.section}/${index.key}/library/${book}/`);
  }
  return [...routes];
}

async function waitForServer(): Promise<void> {
  for (let attempt = 0; attempt < 50; attempt++) {
    try {
      if ((await fetch(ORIGIN)).ok) return;
    } catch {
      // Not listening yet.
    }
    await new Promise((resolve) => setTimeout(resolve, 200));
  }
  throw new Error(`prerender: ${ORIGIN} never answered`);
}

async function stopServer(server: ChildProcess): Promise<void> {
  server.kill();
  await new Promise((resolve) => server.once("exit", resolve));
}

const SELECTOR = "article, .landing, .section-home, .not-found";

// Every live setup figure on the page has mounted its Plant and decoded its renders.
async function plantsReady(page: Page): Promise<void> {
  await page.waitForFunction(() =>
    [...document.querySelectorAll("figure.plant")].every((figure) =>
      figure.hasAttribute("data-ready")
    )
  );
  await page.evaluate(() =>
    Promise.all(
      [...document.querySelectorAll<SVGImageElement>("figure.plant image")].map((image) => {
        const probe = new Image();
        probe.src = image.href.baseVal;
        return probe.decode();
      })
    )
  );
}

// The figure's drawing as a standalone SVG: every colour and font the
// stylesheet gives it written onto the element as an attribute, colours as
// sRGB hex (getComputedStyle answers oklch() for the site's tokens, so each
// is painted on a 1x1 canvas and read back), the page ground behind it, the
// page name as its title, every card's render inlined as a data URL, and
// nothing interactive left.
async function exportSvg(name: string): Promise<string> {
  const figure = document.querySelector(`figure.plant[data-export="${name}"]`);
  const drawing = figure?.querySelector<SVGSVGElement>("svg.plant-drawing");
  if (drawing == null) throw new Error(`no drawing in figure ${name}`);
  const canvas = document.createElement("canvas");
  canvas.width = 1;
  canvas.height = 1;
  const paint = canvas.getContext("2d", { willReadFrequently: true })!;
  const hex = (colour: string): string => {
    if (colour === "none") return "none";
    paint.clearRect(0, 0, 1, 1);
    paint.fillStyle = colour;
    paint.fillRect(0, 0, 1, 1);
    const [r, g, b, a] = paint.getImageData(0, 0, 1, 1).data;
    if (a === 0) return "none";
    return `#${[r, g, b].map((part) => part!.toString(16).padStart(2, "0")).join("")}`;
  };
  // Inherited properties are written where they differ from the parent's;
  // opacity, which is not inherited, where it is not 1.
  const INHERITED = [
    "fill",
    "stroke",
    "fill-opacity",
    "stroke-opacity",
    "stroke-width",
    "stroke-dasharray",
    "font-family",
    "font-size",
    "font-weight",
    "font-style",
    "text-anchor"
  ];
  const COLOURS = new Set(["fill", "stroke"]);
  const copy = drawing.cloneNode(true) as SVGSVGElement;
  const originals = [drawing, ...drawing.querySelectorAll("*")];
  const copies = [copy, ...copy.querySelectorAll("*")];
  originals.forEach((original, index) => {
    const element = copies[index]!;
    const style = getComputedStyle(original);
    const parent = original === drawing ? null : getComputedStyle(original.parentElement!);
    element.removeAttribute("style");
    element.removeAttribute("class");
    for (const property of INHERITED) {
      const value = style.getPropertyValue(property);
      if (parent !== null && parent.getPropertyValue(property) === value) {
        element.removeAttribute(property);
        continue;
      }
      element.setAttribute(property, COLOURS.has(property) ? hex(value) : value);
    }
    if (style.opacity !== "1") element.setAttribute("opacity", style.opacity);
    for (const attribute of [
      "tabindex",
      "role",
      "aria-label",
      "aria-describedby",
      "aria-hidden",
      "data-run",
      "data-sample"
    ]) {
      element.removeAttribute(attribute);
    }
  });
  for (const image of copy.querySelectorAll("image")) {
    const source = image.getAttribute("href");
    if (source === null || source.startsWith("data:")) continue;
    const response = await fetch(source);
    if (!response.ok) throw new Error(`figure ${name}: ${source} answers ${response.status}`);
    const blob = await response.blob();
    image.setAttribute(
      "href",
      await new Promise<string>((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(reader.result as string);
        reader.onerror = () => reject(reader.error ?? new Error(`cannot read ${source}`));
        reader.readAsDataURL(blob);
      })
    );
  }
  const box = drawing.viewBox.baseVal;
  const ground = document.createElementNS("http://www.w3.org/2000/svg", "rect");
  ground.setAttribute("x", String(box.x));
  ground.setAttribute("y", String(box.y));
  ground.setAttribute("width", String(box.width));
  ground.setAttribute("height", String(box.height));
  ground.setAttribute("fill", hex(getComputedStyle(document.body).backgroundColor));
  const title = document.createElementNS("http://www.w3.org/2000/svg", "title");
  title.textContent = figure!.querySelector("figcaption")?.textContent?.split(". ")[0] ?? name;
  copy.prepend(title, ground);
  copy.setAttribute("xmlns", "http://www.w3.org/2000/svg");
  return `<?xml version="1.0" encoding="UTF-8"?>\n${new XMLSerializer().serializeToString(copy)}\n`;
}

// Runs `work` over `items` on up to WORKERS lanes at once; the first rejection stops the rest from starting.
async function pool<T>(items: T[], work: (item: T, lane: number) => Promise<void>): Promise<void> {
  let next = 0;
  let failed = false;
  const lanes = Array.from({ length: Math.min(WORKERS, items.length) }, async (_, lane) => {
    while (!failed && next < items.length) {
      const item = items[next++]!;
      try {
        await work(item, lane);
      } catch (error) {
        failed = true;
        throw error;
      }
    }
  });
  await Promise.all(lanes);
}

// One browser context per scheme at device scale 2 on each lane: each page
// holding a figure is opened once per scheme and each export name written
// once, the first page's.
async function writeExports(browser: Browser, pages: Map<string, string[]>): Promise<void> {
  if (pages.size === 0) return;
  const outDir = path.join(distDir, "plants");
  await mkdir(outDir, { recursive: true });
  const written = new Set<string>();
  const jobs: { route: string; fresh: string[] }[] = [];
  for (const [route, names] of pages) {
    const fresh = names.filter((name) => !written.has(name));
    if (fresh.length === 0) continue;
    for (const name of fresh) written.add(name);
    jobs.push({ route, fresh });
  }
  const contexts = new Map<string, { context: BrowserContext; page: Page }>();
  try {
    await pool(
      jobs.flatMap((job) => (["light", "dark"] as const).map((scheme) => ({ ...job, scheme }))),
      async ({ route, fresh, scheme }, lane) => {
        let held = contexts.get(`${String(lane)}-${scheme}`);
        if (held === undefined) {
          const context = await browser.newContext({
            colorScheme: scheme,
            reducedMotion: "reduce",
            deviceScaleFactor: 2
          });
          held = { context, page: await context.newPage() };
          contexts.set(`${String(lane)}-${scheme}`, held);
        }
        const { page } = held;
        await page.goto(`${ORIGIN}${route}`, { waitUntil: "networkidle" });
        await page.waitForSelector(SELECTOR);
        await plantsReady(page);
        for (const name of fresh) {
          const drawing = page.locator(`figure.plant[data-export="${name}"] svg.plant-drawing`);
          await drawing.screenshot({
            path: path.join(outDir, `${name}-${scheme}.png`),
            animations: "disabled"
          });
          await writeFile(
            path.join(outDir, `${name}-${scheme}.svg`),
            await page.evaluate(exportSvg, name)
          );
          console.log(`exported /plants/${name}-${scheme}.png and .svg`);
        }
      }
    );
  } finally {
    for (const { context } of contexts.values()) await context.close();
  }
}

async function run(): Promise<void> {
  const indexes = await readIndexes();
  const routes = routesFor(indexes, await readSectionIndexes());

  await copyFile(path.join(distDir, "index.html"), path.join(distDir, "shell.html"));

  const server = spawn(
    "pnpm",
    // --host 127.0.0.1: vite's default host is "localhost", which under WSL
    // resolves to the IPv6 loopback first and refuses a plain IPv4 connection.
    ["exec", "vite", "preview", "--port", String(PORT), "--strictPort", "--host", "127.0.0.1"],
    { cwd: siteDir, stdio: "inherit" }
  );

  try {
    await waitForServer();

    const browser = await chromium.launch();
    try {
      const cacheRoot = prerenderCacheRoot();
      const bundle = await bundleHash(distDir);
      const salt = await filesHash([
        fileURLToPath(import.meta.url),
        path.join(repoRoot, "packages", "content", "dist", "pageMeta.js"),
        path.join(repoRoot, "packages", "content", "dist", "strings.js"),
        path.join(repoRoot, "packages", "content", "dist", "strings.json")
      ]);
      const saltOrigin = `${salt}\0${SITE_ORIGIN}`;
      const contexts: BrowserContext[] = [];
      const pages: Page[] = [];
      for (let lane = 0; lane < WORKERS; lane++) {
        const context = await browser.newContext({ reducedMotion: "reduce" });
        contexts.push(context);
        pages.push(await context.newPage());
      }
      const page = pages[0]!;

      // Renders `url` (or reuses the cached page), writes it to `file` and returns it. The 404
      // page is a route of its own to the cache and holds no live figures.
      async function prerender(lanePage: Page, route: string, url: string, file: string): Promise<PrerenderedPage> {
        const notFound = route === "/404.html";
        const key = pageKey(bundle, saltOrigin, route, await filesHash(routeInputs(contentDir, route)));
        const { page: result, reused } = await cachedOrRendered(cacheRoot, key, async () => {
          const response = await lanePage.goto(url, { waitUntil: "networkidle" });
          if (response === null || !response.ok()) {
            throw new Error(`prerender: ${notFound ? "404 page" : route} failed (status ${response?.status() ?? "none"})`);
          }
          await lanePage.waitForSelector(SELECTOR);
          if (!notFound) await plantsReady(lanePage);
          const names = await lanePage.$$eval("figure.plant[data-export]", (figures) =>
            figures.map((figure) => figure.getAttribute("data-export")!)
          );
          await lanePage.evaluate(applyPageMeta, {
            route,
            origin: SITE_ORIGIN,
            siteName: "exmods wiki",
            fallback: STRINGS.ui.heroLine
          });
          const html = await lanePage.evaluate(() => {
            // ThemeToggle stamps data-scheme onto <html> from this headless
            // browser's own preference; a shipped page must instead defer to
            // the visitor's prefers-color-scheme (styles/base.css), so that
            // attribute never reaches the static file.
            document.documentElement.removeAttribute("data-scheme");
            return document.documentElement.outerHTML;
          });
          return { html, names };
        });
        await mkdir(path.dirname(file), { recursive: true });
        await writeFile(file, `<!doctype html>\n${result.html}\n`);
        console.log(`prerendered ${route}${reused ? " (cached)" : ""}`);
        return result;
      }

      // Route to the export names of the live setup figures it holds, in route order.
      const plantPages = new Map<string, string[]>();
      const found = new Map<string, string[]>();
      // The server answers every route with dist/index.html, so the landing is written beside it and moved over it
      // once every page is rendered: each page starts from the shell and carries its own head tags only.
      const landingFile = path.join(distDir, "landing.html");
      const render = async (route: string, lane: number): Promise<void> => {
        const file = route === "/" ? landingFile : path.join(distDir, route.slice(1), "index.html");
        const result = await prerender(pages[lane]!, route, `${ORIGIN}${route}`, file);
        if (result.names.length > 0) found.set(route, result.names);
      };
      await pool(routes, render);
      for (const route of routes) {
        const names = found.get(route);
        if (names !== undefined) plantPages.set(route, names);
      }

      // Any unmatched path renders the app's own NotFound route.
      await prerender(page, "/404.html", `${ORIGIN}/this-page-does-not-exist/`, path.join(distDir, "404.html"));

      await rename(landingFile, path.join(distDir, "index.html"));

      await writeExports(browser, plantPages);
    } finally {
      await browser.close();
    }
  } finally {
    await stopServer(server);
  }

  // Written after the routes so nothing overwrites a stub.
  for (const route of await writeMovedStubs(distDir, indexes, await readFormer(indexes))) console.log(`prerendered ${route} (stub)`);
}

await run();
