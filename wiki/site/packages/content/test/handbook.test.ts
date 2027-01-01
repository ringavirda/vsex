import { describe, expect, it } from "vitest";
import { readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { handbookHash, handbookHtml, type HandbookContext } from "../src/handbook.js";
import { resolveSources } from "../src/sources.js";
import { STRINGS } from "../src/strings.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const sources = resolveSources().find((source) => source.section === "current" && source.key === "iiex")!.handbook!.sources;
const pageCodes = JSON.parse(readFileSync(path.join(here, "fixtures/handbook/page-codes.json"), "utf8")) as Record<string, string>;

function context(overrides: Partial<HandbookContext> = {}): HandbookContext {
  const codes = new Set(Object.values(pageCodes));
  return {
    key: (name) => STRINGS.guidePage.keys[name],
    page: (code) => (codes.has(code) ? `/current/iiex/guide/${code}/` : undefined),
    code: (code) => `/current/iiex/parts/${code}/`,
    ...overrides
  };
}

describe("handbookHtml", () => {
  const files = readdirSync(sources).filter((file) => file.endsWith(".vtml"));

  it("has the handbook's 32 sources", () => {
    expect(files).toHaveLength(32);
    expect(Object.keys(pageCodes).sort()).toEqual(files.map((file) => file.slice(0, -5)).sort());
  });

  // Fails if a mark of the handbook (an `hk`, a `handbook://` or `handbooksearch://` link, a stray tag) survives the conversion.
  it("converts every source with no tag or link of the handbook left", () => {
    for (const file of files) {
      const errors: string[] = [];
      const html = handbookHtml(readFileSync(path.join(sources, file), "utf8"), context(), file, errors);
      expect(errors, file).toEqual([]);
      expect(html, file).not.toMatch(/<hk|handbook(search)?:\/\/|\\"/);
      expect(html.startsWith("<p>"), file).toBe(true);
    }
  });

  // Fails if a link is dropped to its words, or a page code is looked up against the block codes.
  it("points a link to a handbook page at the page that answers it, a block at its page", () => {
    const html = handbookHtml(
      'See <a href=\\"handbook://iiex-building\\">building</a>, the <a\nhref=\\"handbook://block-iiex:crafting-workbench-n\\">vice bench</a> and <a href=\\"handbooksearch://top hopper\\">the hopper</a>.',
      context(),
      "page",
      []
    );
    expect(html).toBe(
      '<p>See <a href="/current/iiex/guide/iiex-building/">building</a>, the <a href="/current/iiex/parts/iiex:crafting-workbench-n/">vice bench</a> and the hopper.</p>'
    );
  });

  // Fails if a link to a page with no guide page is written as a dead link.
  it("leaves the words of a link whose page does not exist on the site", () => {
    const html = handbookHtml(
      '<a href=\\"handbook://iiex-boilers\\">boilers</a> and <a href=\\"handbook://block-iiex:withheld\\">a block</a>',
      context({ page: () => null, code: () => null }),
      "page",
      []
    );
    expect(html).toBe("<p>boilers and a block</p>");
  });

  // Fails if an unknown page code, block code, key or tag is passed over.
  it("reports each name the site does not know", () => {
    const errors: string[] = [];
    handbookHtml(
      '<a href=\\"handbook://iiex-nothing\\">x</a><a href=\\"handbook://block-iiex:nothing\\">y</a><hk>pinky</hk><u>z</u><a href=\\"https://example.org\\">w</a>',
      context({ code: () => undefined }),
      "page",
      errors
    );
    expect(errors).toEqual([
      "page: handbook://iiex-nothing names no handbook page",
      "page: handbook://block-iiex:nothing names no block or item",
      "page: a link to https://example.org is no handbook link",
      "page: the key pinky is not one the site names",
      "page: the tag u is left in the text"
    ]);
  });

  // Fails if the closing "Next:" line, which the guide's frame replaces, stays in the text.
  it("drops the closing Next paragraph and splits paragraphs at a double break", () => {
    const html = handbookHtml("One.<br><br>Two<br>lines.<br><br>Next: <a href=\\\"handbook://iiex-building\\\">Building</a>.", context(), "page", []);
    expect(html).toBe("<p>One.</p>\n\n<p>Two<br>lines.</p>");
  });

  it("hashes a page the same with either line end and differently once it changes", () => {
    expect(handbookHash("a\r\nb")).toBe(handbookHash("a\nb"));
    expect(handbookHash("a\nb")).not.toBe(handbookHash("a\nc"));
    expect(handbookHash("a")).toMatch(/^[0-9a-f]{10}$/);
  });
});
