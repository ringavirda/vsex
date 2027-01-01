// Drives the built site in every installed browser (Chromium always) through a
// static server that answers as the production nginx does. Run with
// `pnpm e2e`; the build under test is E2E_DIST (default apps/site/dist), which
// this file never writes. E2E_ADD_CSS is injected into every page, so a
// stacking or visibility regression can be tried without rebuilding.
import assert from "node:assert/strict";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { after, before, describe, it } from "node:test";
import { dist, installedEngines, launch, startServer } from "./lib.mjs";

const extraCss = process.env["E2E_ADD_CSS"] ?? "";

const WIDE = 1440;
const NARROW = 390;

const PAGES = {
  landing: "/",
  currentHome: "/current/iiex/",
  partPage: "/current/iiex/parts/shaft/",
  cardPage: "/current/smex/blocks/blastfurnace/hopperbell/",
  design: "/current/iiex/design/foundations/scale-and-units/",
  library: "/library/",
  book: "/library/manufactureofiro00overrich/",
  note: "/library/notes/bessemer-book/"
};

let server;
let base;
let browser;

before(async () => {
  assert.ok(
    existsSync(join(dist, "index.html")),
    `no build at ${dist}; run pnpm dist or set E2E_DIST`
  );
  server = await startServer(dist);
  base = server.origin;
});

after(async () => {
  await server?.close();
});

// A page at `width`, with every console error and failed request noted. The
// book PDFs are served by the Pi only, so a request for one is not a failure.
async function reader(width) {
  const context = await browser.newContext({
    viewport: { width, height: 900 },
    colorScheme: "light"
  });
  if (extraCss !== "") {
    await context.addInitScript((css) => {
      const style = document.createElement("style");
      style.textContent = css;
      if (document.documentElement !== null) document.documentElement.append(style);
      else
        document.addEventListener("DOMContentLoaded", () => document.documentElement.append(style));
    }, extraCss);
  }
  const page = await context.newPage();
  page.setDefaultTimeout(10000);
  const problems = [];
  const isBook = (url) => /\/books\/[^/]*\.pdf(\?|$)/.test(url);
  page.on("console", (message) => {
    if (message.type() === "error" && !isBook(message.location().url))
      problems.push(`console: ${message.text()}`);
  });
  page.on("pageerror", (error) => problems.push(`page error: ${error.message}`));
  page.on("requestfailed", (request) => {
    if (!isBook(request.url())) problems.push(`failed request: ${request.url()}`);
  });
  page.on("response", (response) => {
    if (response.status() >= 400 && !isBook(response.url()))
      problems.push(`${response.status()}: ${response.url()}`);
  });
  return { page, context, problems, width };
}

async function open(r, path) {
  await r.page.goto(base + path, { waitUntil: "networkidle" });
}

async function overflow(r) {
  if (r.width > NARROW) return;
  const wide = await r.page.evaluate(
    () => document.documentElement.scrollWidth - window.innerWidth
  );
  assert.ok(wide <= 0, `${r.page.url()} overflows the ${NARROW}px viewport by ${wide}px`);
}

// Every test runs inside this: the problems noted while it ran fail it, and a
// narrow page it ends on must not scroll sideways.
async function session(width, body) {
  const r = await reader(width);
  try {
    await body(r);
    await overflow(r);
    assert.deepEqual(r.problems, []);
  } finally {
    await r.context.close();
  }
}

// The controls inside `scope` that are visible, and for each the element
// actually under the centre of the part of it inside the viewport and every
// scrolling or clipping ancestor; a control with no such part is skipped. A
// control is covered when that element is neither it, inside it, nor around it.
async function covered(page, scope = "body") {
  return page.evaluate((root) => {
    const bad = [];
    const describe = (el) =>
      `${el.tagName.toLowerCase()}.${el.className || ""} "${(el.textContent ?? "").trim().slice(0, 30)}"`;
    for (const el of document.querySelectorAll(`${root} :is(a, button, input, summary)`)) {
      if (!el.checkVisibility({ checkVisibilityCSS: true })) continue;
      const box = el.getBoundingClientRect();
      let left = Math.max(box.left, 0);
      let top = Math.max(box.top, 0);
      let right = Math.min(box.right, window.innerWidth);
      let bottom = Math.min(box.bottom, window.innerHeight);
      for (let up = el.parentElement; up !== null; up = up.parentElement) {
        const style = getComputedStyle(up);
        if (style.overflowX === "visible" && style.overflowY === "visible") continue;
        const clip = up.getBoundingClientRect();
        left = Math.max(left, clip.left);
        top = Math.max(top, clip.top);
        right = Math.min(right, clip.right);
        bottom = Math.min(bottom, clip.bottom);
      }
      if (right <= left || bottom <= top) continue;
      const x = (left + right) / 2;
      const y = (top + bottom) / 2;
      const hit = document.elementFromPoint(x, y);
      if (hit === null || hit === el || el.contains(hit) || hit.contains(el)) continue;
      bad.push(`${describe(el)} is under ${describe(hit)} at ${Math.round(x)},${Math.round(y)}`);
    }
    return bad;
  }, scope);
}

// Points on a 40px grid over the part of `scope` inside the viewport whose
// topmost element is not `scope` or inside it: where something else is
// painted over a panel that should be on top.
async function overlapped(page, scope) {
  return page.evaluate((root) => {
    const panel = document.querySelector(root);
    if (panel === null) return [`${root} is not on the page`];
    const box = panel.getBoundingClientRect();
    const bad = [];
    for (let y = Math.max(box.top, 0) + 4; y < Math.min(box.bottom, window.innerHeight); y += 40) {
      for (let x = Math.max(box.left, 0) + 4; x < Math.min(box.right, window.innerWidth); x += 40) {
        const hit = document.elementFromPoint(x, y);
        if (hit !== null && !panel.contains(hit))
          bad.push(
            `${hit.tagName.toLowerCase()}.${hit.className || ""} at ${Math.round(x)},${Math.round(y)}`
          );
      }
    }
    return bad.slice(0, 5);
  }, scope);
}

async function search(r, text) {
  const input = r.page.locator(".site-search input").first();
  await input.click();
  await input.pressSequentially(text);
  const results = r.page.locator(".search-title");
  await results.first().waitFor();
  return results;
}

describe("a part page", () => {
  it("states no code that holds a wildcard", () => {
    const parts = join(dist, "current", "iiex", "parts");
    let codes = 0;
    const bad = [];
    for (const entry of readdirSync(parts, { withFileTypes: true })) {
      if (!entry.isDirectory()) continue;
      const html = readFileSync(join(parts, entry.name, "index.html"), "utf8");
      for (const [, code] of html.matchAll(/<dt>Code<\/dt><dd><code>([^<]*)<\/code>/g)) {
        codes++;
        if (code.includes("*")) bad.push(`${entry.name}: ${code}`);
      }
    }
    assert.ok(codes > 0);
    assert.deepEqual(bad, []);
  });
});

const engines = installedEngines();
console.log(`browsers: ${engines.join(", ")}`);

for (const engine of engines) {
  describe(engine, () => {
    before(async () => {
      browser = await launch(engine);
    });
    after(async () => {
      await browser?.close();
    });

    describe("search", () => {
      it("opens a part page from a result", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.currentHome);
          await search(r, "belt");
          await r.page.locator('.search-title[href$="/current/iiex/parts/belt/"]').first().click();
          await r.page.waitForURL("**/current/iiex/parts/belt/");
        }));

      it("shows its results above a page with tabs", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.partPage);
          assert.ok(await r.page.locator(".key-tabs").isVisible());
          const results = await search(r, "belt");
          assert.deepEqual(await covered(r.page, ".site-search"), []);
          assert.deepEqual(await overlapped(r.page, ".search-drawer"), []);
          await results.first().click();
          await r.page.waitForURL((url) => url.pathname !== PAGES.partPage);
        }));

      it("shows its results above a page with a sticky card", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.cardPage);
          assert.ok(await r.page.locator(".wiki-card").isVisible());
          await search(r, "furnace");
          assert.deepEqual(await covered(r.page, ".site-search"), []);
          assert.deepEqual(await overlapped(r.page, ".search-drawer"), []);
        }));

      // What a search from the mod's home answers first.
      const FIRST = {
        "blast furnace": "guide/blastfurnace",
        "No fuel at the tuyeres": "guide/faults/#msg-no-fuel-at-the-tuyere",
        shaft: "guide/powerline",
        belt: "parts/belt",
        burden: "guide/orehandling"
      };
      const answers = async (r, query) => {
        const results = await search(r, query);
        const count = r.page.locator(".search-count");
        // The list is of the whole query once it stops changing.
        let seen = "";
        while (seen !== (await count.textContent())) {
          seen = await count.textContent();
          await r.page.waitForTimeout(500);
        }
        return results.evaluateAll((links) => links.map((link) => link.getAttribute("href")));
      };
      for (const [query, slug] of Object.entries(FIRST)) {
        it(`answers "${query}" with ${slug} first`, () =>
          session(WIDE, async (r) => {
            await open(r, PAGES.currentHome);
            const path = slug.includes("#") ? slug : `${slug}/`;
            assert.equal((await answers(r, query))[0], `/current/iiex/${path}`);
          }));
      }

      for (const query of ["blast furnace", "burden"]) {
        it(`answers "${query}" from the front page with the current mod first`, () =>
          session(WIDE, async (r) => {
            await open(r, PAGES.landing);
            assert.equal((await answers(r, query))[0], `/current/iiex/${FIRST[query]}/`);
          }));
      }

      it("quotes a fault's message and opens the page at its entry", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.currentHome);
          await answers(r, "No fuel at the tuyeres");
          const hit = r.page.locator(".search-result").first();
          assert.equal(await hit.locator("p mark").textContent(), "No fuel at the tuyeres");
          await hit.locator(".search-title").click();
          await r.page.waitForURL("**/guide/faults/#msg-no-fuel-at-the-tuyere");
          await r.page.waitForFunction(() => {
            const box = document.getElementById("msg-no-fuel-at-the-tuyere")?.getBoundingClientRect();
            return box !== undefined && box.top > -1 && box.top < window.innerHeight;
          }, undefined, { timeout: 5000 });
        }));

      it("keeps an older mod's pages first inside that mod", () =>
        session(WIDE, async (r) => {
          await open(r, "/current/smex/");
          const found = await answers(r, "blast furnace");
          assert.ok(found.length > 0 && found.every((href) => href.startsWith("/current/smex/")), found.join(" "));
          await r.page.locator(".search-scope button").last().click();
          await r.page.waitForTimeout(1000);
          const all = await r.page.locator(".search-title").first().getAttribute("href");
          assert.ok(all.startsWith("/current/smex/"), all);
        }));
    });

    describe("the layout", () => {
      const GUIDE = "/current/iiex/guide/blastfurnace/";

      it("gives the guide's sidebar the look of the design one", () =>
        session(WIDE, async (r) => {
          const look = () =>
            r.page.locator(".sidebar").evaluate((el) => {
              const of = (query, names) => names.map((name) => getComputedStyle(el.querySelector(query))[name]);
              return [
                ...of("input", ["height", "marginBottom"]),
                ...of(".sidebar-group", ["marginBottom"]),
                ...of(".sidebar-group-title", ["fontSize", "marginBottom"]),
                ...of("li a", ["fontSize", "lineHeight", "paddingTop"])
              ];
            });
          await open(r, GUIDE);
          const guide = await look();
          await open(r, "/current/iiex/design/explained/machines/lathe/");
          assert.deepEqual(guide, await look());
        }));

      const PHONE_PAGES = ["/current/iiex/machines/lathe/", GUIDE, "/current/iiex/guide/faults/"];

      for (const width of [NARROW, 500]) {
        it(`keeps the tabs on one line and the title within 180px at ${width}px`, () =>
          session(width, async (r) => {
            await r.page.setViewportSize({ width, height: 844 });
            for (const path of PHONE_PAGES) {
              await open(r, path);
              const tops = await r.page
                .locator(".key-tabs a")
                .evaluateAll((links) => new Set(links.map((a) => Math.round(a.getBoundingClientRect().bottom))).size);
              assert.equal(tops, 1, `${path}: the tabs take ${tops} lines`);
              const current = await r.page
                .locator('.key-tabs [aria-current="page"]')
                .evaluate((el) => [el.getBoundingClientRect().left, el.getBoundingClientRect().right]);
              assert.ok(current[0] >= 0 && current[1] <= width, `${path}: the current tab spans ${current}`);
              const bottom = await r.page.locator("h1").evaluate((el) => el.getBoundingClientRect().bottom);
              assert.ok(bottom <= 180, `${path}: the title ends at ${bottom}px`);
              await overflow(r);
            }
          }));
      }

      it("shows the end of the breadcrumb beside the contents toggle on a phone", () =>
        session(NARROW, async (r) => {
          await open(r, PHONE_PAGES[0]);
          const [list, last, toggle] = await Promise.all(
            [".breadcrumbs ol", ".breadcrumbs li:last-child", ".contents-toggle"].map((selector) =>
              r.page.locator(selector).evaluate((el) => el.getBoundingClientRect().toJSON())
            )
          );
          assert.ok(Math.abs(list.top - toggle.top) < 2, `breadcrumb at ${list.top}, toggle at ${toggle.top}`);
          assert.ok(last.right <= list.right + 1, `the last crumb ends at ${last.right}, its line at ${list.right}`);
          const stray = () =>
            r.page.locator(".breadcrumbs li").evaluateAll((items) =>
              items
                .filter((li) => getComputedStyle(li).visibility === "visible")
                .map((li) => li.getBoundingClientRect().right - li.parentElement.getBoundingClientRect().left)
                .filter((shown) => shown > 0 && shown < 16)
            );
          assert.deepEqual(await stray(), [], "the line starts with a lone separator");
          // Scrolled back to the start, every crumb shows again.
          await r.page.locator(".breadcrumbs ol").evaluate((el) => (el.scrollLeft = 0));
          await r.page.locator(".breadcrumbs li:first-child").waitFor({ state: "visible" });
        }));

      it("puts the opened contents and a page's card below the toggle's line on a phone", () =>
        session(NARROW, async (r) => {
          const box = (selector) => r.page.locator(selector).first().evaluate((el) => el.getBoundingClientRect().toJSON());
          await open(r, PAGES.cardPage);
          const toggle = await box(".contents-toggle");
          const card = await box(".wiki-card");
          assert.ok(card.top >= toggle.bottom, `the card starts at ${card.top}, the toggle ends at ${toggle.bottom}`);
          await open(r, PHONE_PAGES[0]);
          await r.page.locator(".contents-toggle").click();
          const panel = await box(".sidebar-panel");
          assert.ok(panel.top >= (await box(".contents-toggle")).bottom, `the panel starts at ${panel.top}`);
          assert.equal(Math.round(panel.width), NARROW - 32);
        }));

      for (const width of [NARROW, 1300, WIDE]) {
        it(`draws a named slot's name whole and at 12px or more at ${width}px`, () =>
          session(width, async (r) => {
            await open(r, GUIDE);
            const names = await r.page.locator(".slot-name").evaluateAll((all) =>
              all.map((name) => {
                const box = name.getBoundingClientRect();
                const slot = name.closest(".slot").getBoundingClientRect();
                return {
                  text: name.textContent,
                  size: parseFloat(getComputedStyle(name).fontSize),
                  clipped:
                    name.scrollHeight > name.clientHeight + 1 ||
                    box.top < slot.top - 1 ||
                    box.bottom > slot.bottom + 1,
                  right: slot.right
                };
              })
            );
            assert.ok(names.length > 0);
            assert.deepEqual(names.filter((n) => n.size < 12 || n.clipped), []);
            const cut = await r.page
              .locator(".game-grid")
              .evaluateAll((grids) =>
                grids.filter(
                  (grid) =>
                    grid.scrollWidth > grid.clientWidth ||
                    [...grid.querySelectorAll(".slot")].some(
                      (slot) => slot.getBoundingClientRect().right > grid.getBoundingClientRect().right + 1
                    ) ||
                    grid.getBoundingClientRect().right > window.innerWidth
                ).length
              );
            assert.equal(cut, 0);
          }));
      }

      it("starts an older mod's successor line under the tile's text", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.landing);
          const starts = await r.page
            .locator(".mods .successor a")
            .evaluateAll((links) =>
              links.map((a) => [a, a.closest("div").querySelector(".mod b")].map((el) => Math.round(el.getBoundingClientRect().left)))
            );
          assert.equal(starts.length, 2);
          for (const [line, text] of starts) assert.equal(line, text);
        }));

      it("shows a picture on every tile of the kinds' index pages", () =>
        session(WIDE, async (r) => {
          for (const kind of ["machines", "stations", "parts", "materials"]) {
            await open(r, `/current/iiex/${kind}/`);
            const blank = await r.page.locator(".tile:has(.tile-pic.empty) .tile-name").allTextContents();
            assert.deepEqual(blank, [], kind);
          }
        }));

      for (const [width, columns] of [
        [WIDE, 7],
        [NARROW, 3]
      ]) {
        it(`gives the home's tiles square pictures in level rows, ${columns} guide steps across at ${width}px`, () =>
          session(width, async (r) => {
            await open(r, PAGES.currentHome);
            const frames = await r.page.locator(".home-map .tile-pic").evaluateAll((pics) =>
              pics.map((pic) => {
                const { width, height } = pic.getBoundingClientRect();
                return Math.abs(width - height) <= 1;
              })
            );
            assert.ok(frames.length > 0);
            assert.ok(frames.every(Boolean), `${frames.filter((square) => !square).length} pictures are not square`);
            const rows = await r.page.locator(".home-map .tiles").evaluateAll((grids) =>
              grids.flatMap((grid) => {
                const found = new Map();
                for (const tile of grid.querySelectorAll(".tile")) {
                  const { top, bottom } = tile.getBoundingClientRect();
                  found.set(Math.round(top), [...(found.get(Math.round(top)) ?? []), Math.round(bottom)]);
                }
                return [...found.values()].map((bottoms) => ({ guide: grid.closest(".home-guide") !== null, bottoms }));
              })
            );
            for (const { bottoms } of rows) assert.equal(new Set(bottoms).size, 1, `a row's tiles end at ${bottoms.join(", ")}`);
            assert.equal(Math.max(...rows.filter((row) => row.guide).map((row) => row.bottoms.length)), columns);
          }));
      }

      it(`shows three square tiles across in the guide bar's step list at ${NARROW}px`, () =>
        session(NARROW, async (r) => {
          await open(r, GUIDE);
          await r.page.locator(".guide-bar button").click();
          const pics = await r.page.locator(".steps-panel .guide-stage:first-child .tile-pic").evaluateAll((found) =>
            found.map((pic) => {
              const { top, width, height } = pic.getBoundingClientRect();
              return { top: Math.round(top), square: Math.abs(width - height) <= 1 };
            })
          );
          assert.ok(pics.every((pic) => pic.square));
          assert.equal(pics.filter((pic) => pic.top === pics[0].top).length, 3);
        }));

      it("draws every picture tile on one ground and underlines a link in a paragraph", () =>
        session(WIDE, async (r) => {
          await r.page.emulateMedia({ colorScheme: "dark" });
          await open(r, PAGES.currentHome);
          const ground = (selector) =>
            r.page.locator(selector).first().evaluate((el) => getComputedStyle(el).backgroundColor);
          const tile = await ground(".tile-pic");
          const link = await r.page.locator(".key-roadmap a").first().evaluate((el) => getComputedStyle(el).textDecorationLine);
          assert.equal(link, "underline");
          await open(r, GUIDE);
          assert.equal(await ground(".pic"), tile);
        }));
    });

    describe("a long make table", () => {
      const BENCH = "/current/iiex/stations/workbench/";

      it("folds into closed groups that open one at a time", () =>
        session(WIDE, async (r) => {
          await open(r, BENCH);
          const groups = r.page.locator("details.makes-group");
          assert.ok((await groups.count()) >= 10);
          assert.equal(await r.page.locator("details.makes-group[open]").count(), 0);
          const height = await r.page.evaluate(() => document.documentElement.scrollHeight);
          assert.ok(height < 10000, `the page is ${height}px tall`);
          await groups.first().locator("summary").click();
          await groups.first().locator("tr[id^=make-]").first().waitFor();
          assert.equal(await r.page.locator("details.makes-group[open]").count(), 1);
        }));

      it("opens the group of the row an address names", () =>
        session(WIDE, async (r) => {
          await open(r, BENCH);
          const id = await r.page.locator("details.makes-group").nth(2).locator("tr[id^=make-]").last().getAttribute("id");
          await open(r, PAGES.landing);
          await open(r, `${BENCH}#${id}`);
          const row = r.page.locator(`[id="${id}"]`);
          await row.waitFor({ timeout: 5000 });
          const box = await row.boundingBox();
          assert.ok(box !== null && box.y > -1 && box.y < 900, `the row is at ${box?.y}px`);
          assert.equal(await r.page.locator("details.makes-group[open]").count(), 1);
        }));
    });

    describe("header", () => {
      it("links to the sections and the logo goes home", () =>
        session(WIDE, async (r) => {
          const sections = [
            ["For modders", "/modders/"],
            ["Current mods", "/current/"],
            ["Coming next", "/preview/"]
          ];
          await open(r, PAGES.landing);
          for (const [name, path] of sections) {
            await r.page.locator(".site-nav").getByRole("link", { name }).click();
            await r.page.waitForURL(`**${path}`);
            await r.page.locator(".site-nav a.active", { hasText: name }).waitFor();
          }
          await r.page.getByRole("link", { name: "exmods wiki home" }).click();
          await r.page.waitForURL(`${base}/`);
        }));

      for (const width of [390, 700, 1440])
        it(`keeps its buttons at the right edge at ${width}px`, () =>
          session(width, async (r) => {
            await open(r, PAGES.currentHome);
            const gap = await r.page.evaluate(() => {
              const bar = document.querySelector(".site-header-bar");
              const edge = bar.getBoundingClientRect().right - parseFloat(getComputedStyle(bar).paddingRight);
              return edge - document.querySelector(".site-header-controls").getBoundingClientRect().right;
            });
            assert.ok(Math.abs(gap) < 1, `the buttons end ${gap}px before the edge`);
          }));

      it("toggles the theme", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.landing);
          const scheme = () => r.page.evaluate(() => document.documentElement.dataset["scheme"]);
          assert.equal(await scheme(), "light");
          await r.page.getByRole("button", { name: "Switch to dark mode" }).click();
          assert.equal(await scheme(), "dark");
          await r.page.getByRole("button", { name: "Switch to light mode" }).click();
          assert.equal(await scheme(), "light");
        }));
    });

    describe("a mod's tabs", () => {
      it("moves between a mod's tabs", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.currentHome);
          const tabs = r.page.locator(".key-tabs");
          const found = await tabs.getByRole("link").evaluateAll((links) =>
            links.map((link) => [link.textContent.trim(), link.getAttribute("href")])
          );
          assert.ok(found.length >= 3, `only ${found.length} tabs`);
          for (const [name, href] of [...found].reverse().concat([found[0]])) {
            await tabs.getByRole("link", { name, exact: true }).click();
            await r.page.waitForURL(`**${href}`);
            await tabs.locator('[aria-current="page"]', { hasText: name }).waitFor();
            assert.equal(await tabs.locator('[aria-current="page"]').count(), 1);
          }
        }));
    });

    describe("the Library", () => {
      it("stands alone, without a mod's tabs, through a book, a note and the breadcrumb", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.library);
          assert.equal(await r.page.locator(".key-tabs").count(), 0);
          await r.page
            .locator("main")
            .getByRole("link", { name: "The Manufacture of Iron", exact: true })
            .click();
          await r.page.waitForURL("**/library/manufactureofiro00overrich/");
          assert.equal(await r.page.locator(".key-tabs").count(), 0);

          await r.page
            .getByRole("navigation", { name: "Breadcrumb" })
            .getByRole("link", { name: "Library" })
            .click();
          await r.page.waitForURL(`${base}/library/`);
          assert.equal(await r.page.locator(".key-tabs").count(), 0);
        }));

      // Fails with the Library entry removed from the header's links.
      it("is reached from the header link, current on its pages", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.currentHome);
          const link = r.page.locator(".site-nav").getByRole("link", { name: "Library", exact: true });
          await link.click();
          await r.page.waitForURL(`${base}/library/`);
          await r.page.locator(".site-nav a.active", { hasText: "Library" }).waitFor();
          await open(r, PAGES.book);
          await r.page.locator(".site-nav a.active", { hasText: "Library" }).waitFor();
        }));

      it("narrow: is reached from the menu", () =>
        session(NARROW, async (r) => {
          await open(r, PAGES.currentHome);
          await r.page.getByRole("button", { name: "Menu" }).click();
          await r.page
            .locator(".site-nav-mobile")
            .getByRole("link", { name: "Library", exact: true })
            .click();
          await r.page.waitForURL(`${base}/library/`);
        }));
    });

    describe("the sidebar", () => {
      it("filters while typing and clears on Escape", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.partPage);
          const sidebar = r.page.getByRole("navigation", { name: "Wiki pages" });
          const filter = sidebar.getByRole("searchbox");
          const links = sidebar.getByRole("link");
          const target = links.filter({ hasText: "Lathe headstock" });
          const before = await links.count();
          assert.equal(await target.count(), 0);
          await filter.click();
          await filter.pressSequentially("headstock");
          await target.first().waitFor();
          assert.ok((await links.count()) < 10);
          await filter.press("Escape");
          assert.equal(await filter.inputValue(), "");
          await target.first().waitFor({ state: "detached" });
          assert.equal(await links.count(), before);
        }));

      it("opens a group and follows its link", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.partPage);
          const sidebar = r.page.getByRole("navigation", { name: "Wiki pages" });
          const group = sidebar.getByRole("button", { name: "Lathe", exact: true });
          assert.equal(await group.getAttribute("aria-expanded"), "false");
          await group.click();
          assert.equal(await group.getAttribute("aria-expanded"), "true");
          const link = group.locator("xpath=..").getByRole("link").first();
          const href = await link.getAttribute("href");
          await link.click();
          await r.page.waitForURL(`**${href}`);
        }));
    });

    describe("a block page", () => {
      it("enlarges its picture and closes it again", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.partPage);
          await r.page.locator(".wiki-body figure img").filter({ visible: true }).first().click();
          const dialog = r.page.getByRole("dialog");
          await dialog.waitFor();
          await dialog.getByRole("button", { name: "Close" }).click();
          await dialog.waitFor({ state: "detached" });
        }));

      it("is reached from an old furnace core URL", () =>
        session(WIDE, async (r) => {
          await r.page.goto(`${base}/preview/iiex/blocks/furnace/blastcore/`);
          await r.page.waitForURL("**/current/iiex/machines/coldblastfurnace/");
        }));
    });

    describe("what a click reaches", () => {
      for (const width of [WIDE, NARROW]) {
        for (const [kind, path] of Object.entries(PAGES)) {
          it(`${kind} at ${width}px has no covered control`, () =>
            session(width, async (r) => {
              await open(r, path);
              assert.deepEqual(await covered(r.page), []);
            }));
        }
      }

      for (const width of [WIDE, NARROW]) {
        for (const kind of ["currentHome", "partPage", "cardPage"]) {
          it(`${kind} at ${width}px has every search result clickable`, () =>
            session(width, async (r) => {
              await open(r, PAGES[kind]);
              if (width === NARROW) await r.page.getByRole("button", { name: "Search", exact: true }).click();
              await search(r, "furnace");
              assert.deepEqual(await covered(r.page, ".site-search"), []);
              assert.deepEqual(await overlapped(r.page, ".search-drawer"), []);
            }));
        }
      }

      it("narrow: the menu opens and its links are clickable", () =>
        session(NARROW, async (r) => {
          await open(r, PAGES.currentHome);
          const toggle = r.page.getByRole("button", { name: "Menu" });
          await toggle.click();
          assert.equal(await toggle.getAttribute("aria-expanded"), "true");
          assert.deepEqual(await covered(r.page, ".site-nav-mobile"), []);
          await r.page
            .locator(".site-nav-mobile")
            .getByRole("link", { name: "Current mods" })
            .click();
          await r.page.waitForURL("**/current/");
        }));

      it("narrow: the search toggle shows the field", () =>
        session(NARROW, async (r) => {
          await open(r, PAGES.landing);
          const toggle = r.page.getByRole("button", { name: "Search", exact: true });
          await toggle.click();
          assert.equal(await toggle.getAttribute("aria-expanded"), "true");
          assert.ok(await r.page.locator(".site-search input").first().isVisible());
        }));
    });

    describe("every page", () => {
      for (const width of [WIDE, NARROW]) {
        it(`loads clean at ${width}px`, () =>
          session(width, async (r) => {
            for (const path of Object.values(PAGES)) {
              await open(r, path);
              await overflow(r);
            }
          }));
      }
    });

    // Safari's Tab skips links unless the user turns that on, so WebKit is not asked to.
    describe("the keyboard", { skip: engine === "webkit" }, () => {
      const outlined = (page) =>
        page.evaluate(() => {
          const el = document.activeElement;
          const style = getComputedStyle(el);
          return (
            el.matches(":focus-visible") &&
            style.outlineStyle !== "none" &&
            parseFloat(style.outlineWidth) > 0
          );
        });

      // Tabs through the page until each wanted selector has had focus, with an outline.
      async function reach(r, wanted) {
        const left = new Set(wanted);
        for (let press = 0; press < 80 && left.size > 0; press++) {
          await r.page.keyboard.press("Tab");
          for (const selector of left) {
            if (
              await r.page.evaluate(
                (sel) => document.activeElement?.matches(sel) ?? false,
                selector
              )
            ) {
              assert.ok(await outlined(r.page), `${selector} has focus but no visible outline`);
              left.delete(selector);
            }
          }
        }
        assert.deepEqual([...left], [], "not reached by Tab");
      }

      it("reaches the search box, the tabs and the sidebar links with a visible outline", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.partPage);
          await reach(r, [".site-search input", ".key-tabs a", '[aria-label="Wiki pages"] a']);
        }));

      it("closes the search results on Escape", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.currentHome);
          await search(r, "furnace");
          const drawer = r.page.locator(".search-drawer");
          assert.ok(await drawer.isVisible());
          await r.page.keyboard.press("Escape");
          await drawer.waitFor({ state: "hidden" });
        }));

      it("enlarges a guide's screenshot on click and on Enter, and no crafting slot's picture", () =>
        session(WIDE, async (r) => {
          await open(r, "/current/iiex/guide/blastfurnace/");
          const shot = r.page.locator(".guide-steps .pic.shot img").first();
          const dialog = r.page.getByRole("dialog");
          const small = (await shot.boundingBox()).width;
          await shot.click();
          await r.page.waitForFunction(
            (least) => document.querySelector(".lightbox-image")?.getBoundingClientRect().width > least,
            small * 3
          );
          assert.notEqual(await r.page.locator(".lightbox-caption").innerText(), "");
          await r.page.keyboard.press("Escape");
          await dialog.waitFor({ state: "detached" });
          await shot.press("Enter");
          await dialog.waitFor();
          await r.page.keyboard.press("Escape");
          await dialog.waitFor({ state: "detached" });
          await open(r, "/current/iiex/guide/diagrams/");
          assert.equal(await r.page.locator(".slot img[tabindex]").count(), 0);
        }));

      it("closes the lightbox on Escape", () =>
        session(WIDE, async (r) => {
          await open(r, PAGES.partPage);
          await r.page.locator(".wiki-body figure img").filter({ visible: true }).first().click();
          const dialog = r.page.getByRole("dialog");
          await dialog.waitFor();
          await r.page.keyboard.press("Escape");
          await dialog.waitFor({ state: "detached" });
        }));
    });
  });
}
