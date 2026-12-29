// A guide step with several grids lays them out in its side column without
// overlap, in the real guide stylesheet, at both widths. Needs no build.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { after, before, describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { installedEngines, launch } from "./lib.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "..", "src", "styles", "kinds", "guide.css"), "utf8");

const GRID =
  '<span class="game-grid"><span class="cells" style="--cols:3">' +
  '<span class="slot"></span>'.repeat(9) +
  '</span><span class="arrow"></span><span class="slot out"></span>' +
  '<span class="legend">Iron rod, iron plate (tool)</span></span>';
const STEP = (grids) =>
  '<div class="guide-steps"><ol class="steps"><li><p><strong>Make.</strong> Words of the step, long enough to take a few lines of the text column.</p>' +
  `<div class="side">${grids}</div></li></ol></div>`;

let browser;

before(async () => {
  browser = await launch("chromium");
});

after(async () => {
  await browser?.close();
});

async function boxes(width, grids) {
  const context = await browser.newContext({ viewport: { width, height: 900 } });
  try {
    const page = await context.newPage();
    await page.setContent(`<style>body{margin:0 1rem}${css}</style>${STEP(grids)}`);
    return await page.evaluate(() =>
      [...document.querySelectorAll(".side > .game-grid")].map((el) => {
        const { left, top, right, bottom } = el.getBoundingClientRect();
        return { left, top, right, bottom };
      })
    );
  } finally {
    await context.close();
  }
}

function overlaps(a, b) {
  return a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
}

const NAMED =
  '<span class="game-grid"><span class="cells" style="--cols:3">' +
  '<span class="slot"><span class="slot-name">any Refractory brick</span><b class="count">13</b></span>'.repeat(9) +
  '</span><span class="arrow"></span><span class="slot out"></span></span>';

describe("guide step grids", { skip: !installedEngines().includes("chromium") }, () => {
  for (const width of [1440, 390]) {
    it(`three grids do not overlap at ${width}px`, async () => {
      const found = await boxes(width, GRID.repeat(3));
      assert.equal(found.length, 3);
      for (const a of found) assert.ok(a.right > a.left && a.bottom > a.top);
      for (let i = 0; i < found.length; i++)
        for (let j = i + 1; j < found.length; j++)
          assert.ok(!overlaps(found[i], found[j]), `grid ${i} overlaps grid ${j} at ${width}px`);
    });
  }

  for (const width of [1440, 390]) {
    it(`a cell's name stays clear of its count at ${width}px`, async () => {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      try {
        const page = await context.newPage();
        await page.setContent(`<style>body{margin:0 1rem;line-height:1.6}${css}</style>${STEP(NAMED)}`);
        const found = await page.evaluate(() =>
          [...document.querySelectorAll(".slot")].flatMap((slot) => {
            const name = slot.querySelector(".slot-name")?.getBoundingClientRect();
            const count = slot.querySelector(".count")?.getBoundingClientRect();
            return name && count ? [{ nameBottom: name.bottom, countTop: count.top }] : [];
          })
        );
        assert.equal(found.length, 9);
        for (const one of found) assert.ok(one.nameBottom <= one.countTop, `name ends ${one.nameBottom}, count starts ${one.countTop}`);
      } finally {
        await context.close();
      }
    });
  }
});
