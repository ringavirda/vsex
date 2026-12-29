import { describe, expect, it } from "vitest";
import { renderMarkdown } from "../src/markdown.js";
import type { PageRef } from "../src/pages.js";

const pages: PageRef[] = [
  { slug: "structures/door", title: "Blast Furnace Door", kind: "structure" },
  { slug: "blocks/furnace/tuyere", title: "Tuyere", kind: "block" },
  { slug: "items/burden", title: "Burden", kind: "item" },
  { slug: "mechanics/hot-blast", title: "Hot blast", kind: "mechanic" },
  { slug: "blocks/tap", title: "Tap", kind: "block" },
  { slug: "Home", title: "Burden", kind: "wiki" },
  { slug: "FAQ", title: "Frequently asked", kind: "wiki" }
];

async function render(source: string, selfTitle = "Something else"): Promise<string> {
  const { html } = await renderMarkdown(source, {
    section: "current",
    key: "smex",
    validSlugs: new Set<string>(),
    warnings: [],
    pages,
    selfTitle
  });
  return html;
}

describe("auto-links", () => {
  it("leaves the generator's own prose alone, as it leaves tables alone", async () => {
    const html = await render(
      '<p class="recipe-total">Needs: 4 Plate <span class="recipe-variants">(Tuyere or Steel)</span></p>\n\n' +
        '<ul class="description-states"><li><strong>Hot Tuyere</strong>: blows.</li></ul>\n\n' +
        "A Tuyere feeds air.\n"
    );

    // The one link is the one in prose; the recipe line and the state list
    // carry the links they mean to carry.
    expect((html.match(/auto-link/g) ?? []).length).toBe(1);
    expect(html).toContain('<p>A <a href="/current/smex/blocks/furnace/tuyere/" class="auto-link">Tuyere</a>');
  });

  it("links the first occurrence of a known name and leaves the rest alone", async () => {
    const html = await render("The Tuyere feeds air. A second Tuyere does not.\n");

    expect(html).toContain('<a href="/current/smex/blocks/furnace/tuyere/" class="auto-link">Tuyere</a>');
    expect((html.match(/auto-link/g) ?? []).length).toBe(1);
  });

  it("starts again at every heading", async () => {
    const html = await render("The Tuyere feeds air.\n\n## Later\n\nThe Tuyere again.\n");

    expect((html.match(/auto-link/g) ?? []).length).toBe(2);
  });

  it("matches whatever the case of a name of several words, and never inside a heading", async () => {
    const html = await render("## The door\n\nA blast furnace door is a hatch.\n");

    expect(html).toContain('<h2 id="the-door">The door');
    expect(html).toContain('class="auto-link">blast furnace door</a>');
    expect(html).not.toContain('<h2 id="the-door">The <a');
  });

  it("links a one-word title only where the prose spells it as the page does", async () => {
    // "Tuyere" names a block; "tuyere" in the middle of a sentence is a word.
    expect(await render("The Tuyere feeds air.\n")).toContain('class="auto-link">Tuyere</a>');
    expect(await render("A tuyere is a nozzle.\n")).not.toContain("auto-link");
  });

  it("never links a title the key's writers denied", async () => {
    const { html } = await renderMarkdown("The Tuyere feeds air.\n", {
      section: "current",
      key: "smex",
      validSlugs: new Set<string>(),
      warnings: [],
      pages,
      selfTitle: "Something else",
      nolink: ["Tuyere"]
    });

    expect(html).not.toContain("auto-link");
  });

  it("links a name a source line wrap has split, and keeps the break", async () => {
    const html = await render("Place the Blast\nFurnace Door where it goes.\n");

    expect(html).toContain('class="auto-link">Blast\nFurnace Door</a>');
  });

  it("takes the longest name that starts at a position", async () => {
    const html = await render("Place the Blast Furnace Door.\n");

    expect(html).toContain('href="/current/smex/structures/door/" class="auto-link">Blast Furnace Door</a>');
  });

  it("leaves code, existing links and the page's own name alone", async () => {
    const html = await render(
      "`Tuyere` in code, [Tuyere](https://example.com) in a link, and Burden as the page's own name.\n",
      "Burden"
    );

    expect(html).not.toContain("auto-link");
  });

  it("leaves a shorter name inside the page's own title alone, and links it elsewhere", async () => {
    const html = await render(
      "The Hot blast furnace needs a Tuyere; hot blast alone does not.\n",
      "Hot blast furnace"
    );

    expect(html).toContain("The Hot blast furnace needs");
    expect(html).toContain('href="/current/smex/mechanics/hot-blast/" class="auto-link">hot blast</a>');
    expect((html.match(/mechanics\/hot-blast/g) ?? []).length).toBe(1);
  });

  it("never links a name of three characters or fewer", async () => {
    const html = await render("Open the Tap.\n");

    expect(html).not.toContain("auto-link");
  });

  it("matches whole words only", async () => {
    const html = await render("The Tuyeres and the burdensome load.\n");

    expect(html).not.toContain("auto-link");
  });

  it("does not link a wiki page's title", async () => {
    const html = await render("Frequently asked: how much Burden does one heat take?\n");

    expect(html).toContain('href="/current/smex/items/burden/" class="auto-link">Burden</a>');
    expect(html).not.toContain('href="/current/smex/FAQ/"');
    expect(html).not.toContain('href="/current/smex/Home/"');
  });

  it("links a mechanic page's title", async () => {
    const html = await render("Hot blast enters here.\n");

    expect(html).toContain('href="/current/smex/mechanics/hot-blast/"');
  });

  it("leaves a table alone: its links are the ones the generator put there", async () => {
    const html = await render("| Block | Cells |\n|---|---|\n| Tuyere | 2 |\n\nA Tuyere is a nozzle.\n");

    expect(html).toContain("<td>Tuyere</td>");
    expect((html.match(/auto-link/g) ?? []).length).toBe(1);
  });
});
