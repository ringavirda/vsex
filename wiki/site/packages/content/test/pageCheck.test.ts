import { describe, expect, it } from "vitest";
import { checkPages, pageFaults } from "../src/pageCheck.js";
import type { Page, PageIndex, PageKind } from "../src/pages.js";

const index = (pages: [string, PageKind, string][]): PageIndex => ({
  section: "current",
  key: "iiex",
  title: "Iron",
  pages: pages.map(([slug, kind, html]): Page => ({ slug, title: slug, html, headings: [], kind })),
  nav: [],
  summary: null,
  counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: null
});

describe("pageFaults", () => {
  // Fails if a selector in the text is let through, or a drawing's `|` is taken for one.
  it("finds a selector in the text", () => {
    expect(pageFaults("<li>12 Refractorybrick fired tier1|tier2</li>")).toEqual(["prints a selector: 12 Refractorybrick fired tier1|tier2"]);
    expect(pageFaults("<li>tier1&#x7C;tier2</li>")).toHaveLength(1);
    expect(pageFaults('<pre class="art"><code>| x |</code></pre><a title="a|b">x</a>')).toEqual([]);
  });

  // Fails if a code in prose or a list is let through, or a link's address or "game: x" in a sentence is taken for one.
  it("finds a raw code in the text", () => {
    expect(pageFaults("<p>Takes <code>iiex:slag</code> and game:coke, hot.</p>")).toEqual(["prints 2 raw codes, the first iiex:slag"]);
    expect(pageFaults("<td><code>game:coke</code></td>")).toHaveLength(1);
    expect(pageFaults('<a data-code="iiex:slag">Slag</a> as in the game: hot')).toEqual([]);
  });

  // Fails if the Code fact of a part or the Code column of a tackle page is a fault, or a code in another cell of it is none.
  it("lets the cells that state a code show it", () => {
    expect(pageFaults("<dl><dt>Code</dt><dd><code>iiex:slag</code></dd></dl>")).toEqual([]);
    expect(pageFaults('<table class="tackle"><tr><td>Bed</td><td><code>iiex:pattern-bed</code></td></tr></table>')).toEqual([]);
    expect(pageFaults('<table class="tackle"><tr><td>iiex:pattern-bed</td></tr></table>')).toHaveLength(1);
  });

  // Fails if the heading is missed behind its id or anchor, or a heading that only holds the word is one.
  it("finds a section of planned things", () => {
    expect(pageFaults('<h2 id="planned"><a href="#planned">Planned</a></h2>')).toEqual(['has a section "Planned"']);
    expect(pageFaults("<h2>Planned stops</h2><p>Planned</p>")).toEqual([]);
  });

  // Fails if a card with only a number passes, or a named one does not.
  it("finds a stage card without a name", () => {
    expect(pageFaults("<li><div><b>2. Stage 2</b></div></li>")).toEqual(['names a stage only "Stage 2"']);
    expect(pageFaults("<li><div><b>2. Bed and beam</b></div></li><p>At Stage 2</p>")).toEqual([]);
  });
});

describe("checkPages", () => {
  const bad = "<p>iiex:slag</p>";
  const allowed = (page: string, since = "2026-12-23"): { page: string; since: string; why: string } => ({ page, since, why: "waits" });

  // Fails if one of the six kinds is not read, or another kind is.
  it("reads the six kinds of a player's page", () => {
    const kinds: PageKind[] = ["guide", "machine", "station", "part", "material", "mechanic", "design", "wiki"];
    const errors = checkPages([index(kinds.map((kind) => [kind, kind, bad]))], []);
    expect(errors.map((line) => line.split(" ")[1])).toEqual(["iiex/guide", "iiex/machine", "iiex/station", "iiex/part", "iiex/material", "iiex/mechanic"]);
  });

  // Fails if an allowed page is an error, or an entry whose page is clean or gone, or has no day, is none.
  it("holds the allowlist to the pages that need it", () => {
    const pages = [index([["waits", "station", bad], ["done", "station", "<p>Slag</p>"]])];
    expect(checkPages(pages, [allowed("iiex/waits")])).toEqual([]);
    expect(checkPages(pages, [allowed("iiex/waits"), allowed("iiex/done"), allowed("iiex/gone")])).toEqual([
      "pageAllowlist.json: iiex/done is clean, take its entry out",
      "pageAllowlist.json: iiex/gone is no checked page"
    ]);
    expect(checkPages(pages, [allowed("iiex/waits", "soon")])).toEqual(["pageAllowlist.json: iiex/waits has no day"]);
  });
});
