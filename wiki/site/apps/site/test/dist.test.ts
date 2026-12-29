import { describe, expect, it } from "vitest";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const distDir = path.resolve(here, "../dist");

// Every prerendered page holding a live setup figure, with its HTML.
function plantPages(): { file: string; html: string }[] {
  if (!existsSync(distDir)) return [];
  return readdirSync(distDir, { recursive: true, encoding: "utf8" })
    .filter((entry) => entry.endsWith(".html"))
    .map((entry) => ({ file: entry, html: readFileSync(path.join(distDir, entry), "utf8") }))
    .filter((page) => page.html.includes('<figure class="plant"'));
}

const PNG_SIGNATURE = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);

// Only meaningful after `pnpm dist`: a plain vite build leaves a dist/ with
// no prerendered pages and no search index in it, which is not a test
// failure, so the index is what decides whether the test runs.
describe.skipIf(!existsSync(path.join(distDir, "pagefind", "pagefind.js")))("dist", () => {
  it("prerenders a wiki page and builds the pagefind index", () => {
    const html = readFileSync(
      path.join(distDir, "modders", "0.9", "Getting-Started", "index.html"),
      "utf8"
    );
    expect(html).toContain("<h1>Getting Started</h1>");
    expect(html).toContain("<title>Getting Started - 0.9 - exmods wiki</title>");
    expect(existsSync(path.join(distDir, "pagefind", "pagefind.js"))).toBe(true);
  });

  // Fails if a prerendered page lacks a description or its Open Graph title, site name or url, or its
  // description is empty; a moved-page stub (a meta refresh) is no page and is left out.
  it("gives every prerendered page a description and Open Graph tags", () => {
    const pages = readdirSync(distDir, { recursive: true, encoding: "utf8" })
      .filter((entry) => entry.endsWith("index.html") && !/^(pagefind|assets|renders|schematics|plants|images)\//.test(entry))
      .map((entry) => ({ file: entry, html: readFileSync(path.join(distDir, entry), "utf8") }))
      .filter((page) => !page.html.includes('http-equiv="refresh"'));
    expect(pages.length).toBeGreaterThan(0);
    for (const { file, html } of pages) {
      expect(html, file).toMatch(/<meta name="description" content="[^"]{20,}">/);
      expect(html, file).toMatch(/<meta property="og:title" content="[^"]+">/);
      expect(html, file).toContain('<meta property="og:site_name" content="exmods wiki">');
      expect(html, file).toMatch(/<meta property="og:url" content="[^"]*\/">/);
    }
  });

  // Fails if a page carries an og:image that is no picture of its own, as when it starts from the landing's
  // rendered head and keeps the landing's mascot.
  it("gives a page an og:image only from a picture it shows", () => {
    const pages = readdirSync(distDir, { recursive: true, encoding: "utf8" })
      .filter((entry) => entry.endsWith("index.html") && !/^(pagefind|assets|renders|schematics|plants|images)\//.test(entry))
      .map((entry) => ({ file: entry, html: readFileSync(path.join(distDir, entry), "utf8") }))
      .filter((page) => !page.html.includes('http-equiv="refresh"'));
    for (const { file, html } of pages) {
      const image = /<meta property="og:image" content="([^"]*)"/.exec(html)?.[1];
      if (image === undefined) continue;
      const own = [...html.matchAll(/<img[^>]* src="([^"]*)"/g)].map((match) => match[1]!);
      expect(
        own.some((src) => image.endsWith(src)),
        `${file} has og:image ${image}`
      ).toBe(true);
    }
  });

  const plants = plantPages();

  // Fails if a page is written before its Plant mounted (no data-ready, the static frame) or
  // away from its rest second (motion not reduced; the last second, or the figure's frame or steady end), or an export is missing, not a PNG, the
  // same in both schemes, an SVG keeps an oklch() or var() colour, or leaves out a rate the
  // figure draws or its legend.
  it.skipIf(plants.length === 0)(
    "writes live plant figures and their light and dark exports",
    () => {
      const names = new Map<string, string[]>();
      for (const { file, html } of plants) {
        const rates = [
          ...html.matchAll(/<text class="plant-rate"[^>]*><tspan[^>]*>([^<]+)<\/tspan>/g)
        ].map((match) => match[1]!);
        expect(rates.length, file).toBeGreaterThan(0);
        for (const figure of html.match(/<figure class="plant"[^>]*>/g) ?? []) {
          expect(figure, file).toContain('data-ready="true"');
          names.set(/data-export="([^"]+)"/.exec(figure)![1]!, rates);
        }
        expect(html, file).toContain('class="plant-drawing"');
        expect(html, file).not.toMatch(/<button[^>]*disabled/);
        for (const slider of html.match(/<input [^>]*type="range"[^>]*>/g) ?? []) {
          const [, max, value] = /max="(\d+)".*value="(\d+)"/.exec(slider)!;
          expect(Number(value), file).toBeGreaterThan(0);
          expect(Number(value), file).toBeLessThanOrEqual(Number(max));
        }
      }
      for (const [name, rates] of names) {
        const file = (suffix: string) => path.join(distDir, "plants", `${name}-${suffix}`);
        const light = readFileSync(file("light.png"));
        const dark = readFileSync(file("dark.png"));
        expect(light.subarray(0, 8).equals(PNG_SIGNATURE), name).toBe(true);
        expect(dark.subarray(0, 8).equals(PNG_SIGNATURE), name).toBe(true);
        expect(light.equals(dark), name).toBe(false);
        const svgs = [
          readFileSync(file("light.svg"), "utf8"),
          readFileSync(file("dark.svg"), "utf8")
        ];
        for (const svg of svgs) {
          expect(svg).toMatch(/^<\?xml[^>]*>\n<svg /);
          expect(svg).toMatch(/fill="#[0-9a-f]{6}"/);
          expect(svg).not.toMatch(/oklch\(|var\(/);
          for (const rate of rates) expect(svg, name).toContain(`>${rate}</tspan>`);
          expect(svg, name).toContain(">flow direction</tspan>");
        }
        expect(svgs[0]).not.toEqual(svgs[1]);
      }
    }
  );
});
