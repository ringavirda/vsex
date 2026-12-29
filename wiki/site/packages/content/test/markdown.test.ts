import { describe, expect, it } from "vitest";
import { renderMarkdown } from "../src/markdown.js";

const links = { section: "modders" as const, key: "0.9", validSlugs: new Set<string>(), warnings: [] };

describe("renderMarkdown", () => {
  // First in the file so no earlier render has loaded yaml; fails when the
  // embedded grammars of a fenced language are not loaded.
  it("highlights a yaml fence nested in a markdown fence on the first page that uses either", async () => {
    const { html } = await renderMarkdown("````markdown\n```yaml\na: 1\n```\n````\n", links);
    expect(html).toMatch(/<span style="--shiki-light:[^"]*">a<\/span>/);
  });

  // Fails if the first image is deferred too, or a later one loads eagerly.
  it("loads every image after the first lazily", async () => {
    const { html } = await renderMarkdown("![a](a.png)\n\ntext\n\n![b](b.png)\n\n![c](c.png)\n", links);
    expect(html.match(/<img[^>]*>/g)).toEqual([
      '<img src="a.png" alt="a">',
      '<img src="b.png" alt="b" loading="lazy" decoding="async">',
      '<img src="c.png" alt="c" loading="lazy" decoding="async">'
    ]);
  });

  // Fails if a heading's link has no name of its own, or is hidden from assistive technology.
  it("names each heading's link after the heading", async () => {
    const { html } = await renderMarkdown("## Pipe walls\n", links);
    expect(html).toContain('aria-label="Link to Pipe walls"');
    expect(html).toContain('class="heading-anchor"');
    expect(html).not.toContain("aria-hidden");
  });

  it("renders a GFM table", async () => {
    const { html } = await renderMarkdown("| a | b |\n| --- | --- |\n| 1 | 2 |\n", links);
    expect(html).toContain("<table>");
  });

  it("highlights a fenced code block through shiki and labels its language", async () => {
    const { html } = await renderMarkdown("```csharp\nvar x = 1;\n```\n", links);
    expect(html).toContain("shiki");
    expect(html).toContain("<pre");
    expect(html).toContain('data-language="csharp"');
  });

  it("highlights a second language on a page after the first page loaded another", async () => {
    await renderMarkdown("```csharp\nvar x = 1;\n```\n", links);
    const { html } = await renderMarkdown("```jsonc\n{ \"a\": 1 }\n```\n", links);
    expect(html).toContain('<pre class="shiki');
    expect(html).toContain('data-language="jsonc"');
  });

  it("leaves a fence in a language Shiki does not bundle as a plain code block", async () => {
    const { html } = await renderMarkdown("```notalanguage\nsome text\n```\n", links);
    expect(html).toContain('<code class="language-notalanguage">some text');
    expect(html).not.toContain("shiki");
  });

  it("gives headings ids and lists them", async () => {
    const { html, headings } = await renderMarkdown("# Getting Started\n\nbody\n", links);
    expect(html).toContain('id="getting-started"');
    expect(headings).toEqual([{ id: "getting-started", text: "Getting Started", depth: 1 }]);
  });

  it("passes raw HTML through", async () => {
    const { html } = await renderMarkdown("line one<br>line two\n", links);
    expect(html).toContain("<br>");
  });

  it("turns a warning-glyph blockquote into a warning callout with the glyph dropped", async () => {
    const { html } = await renderMarkdown("> \u26A0 **Mind the gap.** Body text.\n", links);
    expect(html).toContain('class="callout callout-warning"');
    expect(html).toContain("Warning");
    expect(html).not.toContain("\u26A0");
  });

  it("turns a plain blockquote into a note callout", async () => {
    const { html } = await renderMarkdown("> Just a note.\n", links);
    expect(html).toContain('class="callout callout-note"');
    expect(html).toContain("Note");
  });

  it("turns a lone image into a figure with a caption from its alt text", async () => {
    const { html } = await renderMarkdown("![The blast furnace](furnace.png)\n", links);
    expect(html).toContain("<figure>");
    expect(html).toContain("<figcaption>The blast furnace</figcaption>");
  });

  it("turns a lone image with no alt text into a figure with no caption", async () => {
    const { html } = await renderMarkdown("![](furnace.png)\n", links);
    expect(html).toContain("<figure>");
    expect(html).not.toContain("<figcaption>");
  });

  it("turns images on consecutive lines into a grid of captioned figures", async () => {
    const { html } = await renderMarkdown("![North-east](ne.png)\n![](nw.png)\n![South-east](se.png)\n", links);
    expect(html).toBe(
      '<div class="image-grid"><figure><img src="ne.png" alt="North-east"><figcaption>North-east</figcaption></figure>' +
        '<figure><img src="nw.png" alt="" loading="lazy" decoding="async"></figure>' +
        '<figure><img src="se.png" alt="South-east" loading="lazy" decoding="async"><figcaption>South-east</figcaption></figure></div>'
    );
  });

  it("leaves a paragraph of images and words as written", async () => {
    const { html } = await renderMarkdown("![a](a.png) and ![b](b.png)\n", links);
    expect(html).toBe('<p><img src="a.png" alt="a"> and <img src="b.png" alt="b" loading="lazy" decoding="async"></p>');
  });

  it("marks an external link with the arrow icon and opens it in a new tab", async () => {
    const { html } = await renderMarkdown("[exlib](https://github.com/ringavirda/modding-vsexlib)\n", links);
    expect(html).toContain('target="_blank"');
    expect(html).toContain('rel="noopener noreferrer"');
    expect(html).toContain('class="icon-external"');
  });

  // Fails if the /books/ prefix is dropped from the link check.
  it("opens a link to a kept book PDF in a new tab without the external icon", async () => {
    const { html } = await renderMarkdown("[The PDF](/books/kirk.pdf)\n", links);
    expect(html).toContain('href="/books/kirk.pdf"');
    expect(html).toContain('target="_blank"');
    expect(html).toContain('rel="noopener noreferrer"');
    expect(html).not.toContain("icon-external");
  });

  it("leaves a wiki-internal link without the external icon", async () => {
    const { html } = await renderMarkdown("[Getting Started](Getting-Started)\n", {
      ...links,
      validSlugs: new Set(["Getting-Started"])
    });
    expect(html).not.toContain("icon-external");
  });

  it("leaves an unbackticked domain:code colon in prose untouched, instead of eating it as a directive", async () => {
    const { html } = await renderMarkdown("The block iiex:blastfurnace goes here.\n", links);
    expect(html).toContain("<p>The block iiex:blastfurnace goes here.</p>");
  });

  it("leaves ordinary colons like a ratio or a time alone", async () => {
    const { html } = await renderMarkdown("Ratio 1:2 and the time 10:30.\n", links);
    expect(html).toContain("<p>Ratio 1:2 and the time 10:30.</p>");
  });

  it("puts an unrecognised directive back as its own literal text", async () => {
    const { html } = await renderMarkdown('::note{title="x"} still here\n', links);
    expect(html).toContain('::note{title="x"}');
    expect(html).not.toContain("<div></div>");
  });
});

describe("a newton metre", () => {
  // Fails if a star or a full stop stays between the units, or two of them on a line read as emphasis.
  it("is written with a dot between its units", async () => {
    const { html } = await renderMarkdown("A load of 1.1 kN*m and 4.3 N*m, then 0.2 N.m and 5 kN.m.\n", links);
    expect(html).toBe("<p>A load of 1.1 kN·m and 4.3 N·m, then 0.2 N·m and 5 kN·m.</p>");
  });

  // Fails if code is rewritten.
  it("is left as written in code", async () => {
    const { html } = await renderMarkdown("`torque N*m` then N*m\n\n```\nN.m\n```\n", links);
    expect(html).toContain("<code>torque N*m</code> then N·m");
    expect(html).toContain("N.m");
  });
});
