// Every part and material page of the built site at the wide and the narrow
// width: the facts beside a state's pictures keep their minimum width, and a
// page shows one panel for each family it holds. The build under test is
// E2E_DIST (default apps/site/dist).
import assert from "node:assert/strict";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { after, before, describe, it } from "node:test";
import { dist, launch, startServer } from "./lib.mjs";

const MIN_FACTS = 240;

function partPages(root) {
  const found = [];
  const walk = (dir, route) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      if (!entry.isDirectory()) continue;
      const next = `${route}${entry.name}/`;
      const file = join(dir, entry.name, "index.html");
      if (existsSync(file) && readFileSync(file, "utf8").includes('class="statehead"')) found.push(next);
      walk(join(dir, entry.name), next);
    }
  };
  if (existsSync(join(root, "current/iiex"))) walk(join(root, "current/iiex"), "/current/iiex/");
  return found;
}

let server;
let browser;
let pages;

before(async () => {
  assert.ok(existsSync(join(dist, "index.html")), `no build at ${dist}; run pnpm dist or set E2E_DIST`);
  pages = partPages(dist);
  server = await startServer(dist);
  browser = await launch("chromium");
});

after(async () => {
  await browser?.close();
  await server?.close();
});

describe("part and material pages", () => {
  it("has pages to check", () => {
    assert.ok(pages.length > 0, "no page with a state panel in the build");
  });

  for (const width of [1440, 390]) {
    it(`keeps the facts of every state at least ${MIN_FACTS}px wide at ${width}px`, async () => {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      const page = await context.newPage();
      const narrow = [];
      try {
        for (const route of pages) {
          await page.goto(server.origin + route, { waitUntil: "load" });
          const widths = await page.evaluate(() => {
            for (const panel of document.querySelectorAll(".state[hidden]")) panel.hidden = false;
            return [...document.querySelectorAll(".statehead > div")].map((box) => [
              box.querySelector("h2")?.id ?? "",
              Math.round(box.getBoundingClientRect().width)
            ]);
          });
          for (const [id, wide] of widths) if (wide < MIN_FACTS) narrow.push(`${route}#${id} is ${wide}px`);
        }
      } finally {
        await context.close();
      }
      assert.deepEqual(narrow, []);
    });
  }

  it("holds a panel for every family of the page", async () => {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    const page = await context.newPage();
    const short = [];
    try {
      for (const route of pages) {
        await page.goto(server.origin + route, { waitUntil: "load" });
        const [panels, codes] = await page.evaluate(() => [
          document.querySelectorAll(".state").length,
          new Set([...document.querySelectorAll(".statehead .facts code")].map((code) => code.textContent)).size
        ]);
        if (panels < codes) short.push(`${route}: ${panels} panels, ${codes} families`);
      }
    } finally {
      await context.close();
    }
    assert.deepEqual(short, []);
  });

  for (const width of [1440, 390]) {
    it(`clips no graph card, and none of its text, at ${width}px`, async () => {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      const page = await context.newPage();
      const clipped = [];
      try {
        for (const route of pages) {
          await page.goto(server.origin + route, { waitUntil: "networkidle" });
          const found = await page.evaluate(async () => {
            const images = [...document.images];
            for (const image of images) image.loading = "eager";
            await Promise.all(images.map((image) => (image.complete ? null : new Promise((done) => { image.onload = done; image.onerror = done; }))));
            for (const panel of document.querySelectorAll(".state[hidden]")) panel.hidden = false;
            window.dispatchEvent(new window.Event("resize"));
            const problems = [];
            for (const frame of document.querySelectorAll(".graphframe")) {
              const scroller = frame.querySelector(".graphscroll");
              const visible = [...frame.querySelectorAll(".graph > div")].find((plane) => plane.offsetParent !== null);
              if (visible === undefined) continue;
              const box = scroller.getBoundingClientRect();
              const scrolls = scroller.scrollWidth > scroller.clientWidth + 1;
              const where = frame.closest(".state")?.dataset.state ?? "";
              if (box.left < -1 || box.right > window.innerWidth + 1) problems.push(`${where}: the graph frame leaves the screen`);
              if (scrolls && !["auto", "scroll"].includes(getComputedStyle(scroller).overflowX)) problems.push(`${where}: a wide graph does not scroll`);
              if (scrolls && frame.querySelector(".graphhint").hidden) problems.push(`${where}: a scrolling graph has no hint`);
              for (const node of visible.querySelectorAll(".gnode")) {
                const rect = node.getBoundingClientRect();
                const name = node.querySelector(".gname")?.textContent ?? node.dataset.step ?? "";
                if (!scrolls && (rect.left < box.left - 1 || rect.right > box.right + 1)) problems.push(`${where}: ${name} is cut at the side`);
                if (node.scrollHeight > node.clientHeight + 1) problems.push(`${where}: ${name} is cut at the bottom`);
              }
            }
            return problems;
          });
          for (const problem of found) clipped.push(`${route} ${problem}`);
        }
      } finally {
        await context.close();
      }
      assert.deepEqual(clipped, []);
    });
  }
});
