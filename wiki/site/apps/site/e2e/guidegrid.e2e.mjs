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

const HEADS = ["Part", "How many", "Where made", "What for"];
const TABLE = (kind, ...rows) =>
  `<table class="need-list${kind}"><thead><tr>${HEADS.slice(0, rows[0].length).map((head) => `<th>${head}</th>`).join("")}</tr></thead><tbody>` +
  rows
    .map((cells) => `<tr>${cells.map((cell, i) => `<td${i > 1 && cell !== "" ? ` data-label="${HEADS[i]}"` : ""}>${cell}</td>`).join("")}</tr>`)
    .join("") +
  "</tbody></table>";
const NEED =
  '<div class="need tabled"><div>' +
  TABLE("", ["Casing plate", "93", "Floor flask, 2 a pour", "Over the brickwork"], ["Common brick", "9", "", "Lining"]) +
  '<p class="need-group">Chimney</p>' +
  TABLE(" unnamed", ["Thin hoop or a small band", "7 or more", "Anvil", "One for each course above the foot, and one more for the top"], ["Lever", "2", "Anvil", ""]) +
  '<p class="need-group">Castings</p>' +
  TABLE(" unnamed", ["Ring shroud", "12", "Floor flask, 1 a pour, then vice bench"]) +
  "</div></div>";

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

  for (const width of [1440, 390]) {
    it(`a long need keeps its columns through its groups at ${width}px`, async () => {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      try {
        const page = await context.newPage();
        await page.setContent(`<style>body{margin:0 1rem;font:16px/1.6 sans-serif}${css}</style>${NEED}`);
        const { overflow, rows } = await page.evaluate(() => ({
          overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
          rows: [...document.querySelectorAll(".need-list tbody tr")].map((row) => {
            const [name, count, made, use] = [...row.cells].map((cell) => {
              const range = document.createRange();
              range.selectNodeContents(cell);
              return { ...range.getBoundingClientRect().toJSON(), text: cell.textContent, label: getComputedStyle(cell, "::before").content, lines: new Set([...range.getClientRects()].map((r) => Math.round(r.top))).size };
            });
            return { name, count, made, use };
          })
        }));
        assert.ok(overflow <= 0, `scrolls sideways by ${overflow}px`);
        assert.equal(rows.length, 5);
        for (const { name, count } of rows) {
          assert.ok(Math.abs(count.right - rows[0].count.right) < 1, `numbers end at ${count.right} and ${rows[0].count.right}`);
          assert.ok(name.right <= count.left, `name ends ${name.right}, number starts ${count.left}`);
          assert.equal(name.lines, 1);
          assert.equal(count.lines, 1);
        }
        const filled = (column) => rows.map((row) => row[column]).filter((cell) => cell !== undefined && cell.text !== "");
        if (width === 390) {
          for (const { made, use } of rows) {
            if (made.text !== "") assert.match(made.label, /Where made/);
            assert.ok(made.lines <= (made.text.length > 30 ? 2 : 1), `"${made.text}" takes ${made.lines} lines`);
            if (use !== undefined && use.text !== "") assert.match(use.label, /What for/);
            if (made.text !== "" && use !== undefined && use.text !== "") assert.ok(made.bottom <= use.top, "the two texts share a line");
          }
        } else {
          for (const column of ["made", "use"])
            for (const cell of filled(column)) assert.ok(Math.abs(cell.left - filled(column)[0].left) < 1, `${column} starts at ${cell.left}`);
          for (const { made, use } of rows) if (use !== undefined && use.text !== "" && made.text !== "") assert.ok(made.right < use.left);
          assert.equal(rows[4].made.lines, 1);
          assert.ok(filled("made").every((cell) => cell.label === "none"));
        }
      } finally {
        await context.close();
      }
    });
  }

  for (const width of [1440, 390]) {
    it(`a step without a picture takes the whole card at ${width}px`, async () => {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      try {
        const page = await context.newPage();
        const step = (side) => `<li><p>${"iron ".repeat(200)}</p>${side}</li>`;
        await page.setContent(
          `<style>body{margin:0;width:min(100%,740px)}ol,p{margin:0;padding:0}.steps>li{display:grid}${css}</style>` +
            `<div class="guide-steps"><ol class="steps">${step("")}${step('<div class="side"><p>a</p></div>')}</ol></div>`
        );
        const [plain, pictured] = await page.evaluate(() =>
          [...document.querySelectorAll(".steps > li")].map((li) => {
            const card = li.getBoundingClientRect();
            const text = li.querySelector("p").getBoundingClientRect();
            return { left: text.left - card.left, right: card.right - text.right };
          })
        );
        assert.ok(plain.right < 24, `${plain.right}px of the card stay empty beside the text`);
        assert.ok(Math.abs(plain.left - pictured.left) < 1, "the texts start at different places");
        assert.ok(width < 700 || pictured.right > 290, "the picture's column is gone");
      } finally {
        await context.close();
      }
    });
  }
});
