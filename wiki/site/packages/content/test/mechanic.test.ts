import { describe, expect, it } from "vitest";
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkDirective from "remark-directive";
import remarkRehype from "remark-rehype";
import rehypeStringify from "rehype-stringify";
import { mechanicDirectives } from "../src/kinds/mechanic.js";

const VALUES: Record<string, string> = { Tub: "400", Pipe: "900", Need: "600", Zero: "0" };

async function render(text: string) {
  const errors: string[] = [];
  const file = await unified()
    .use(remarkParse)
    .use(remarkDirective)
    .use(mechanicDirectives, { value: (name: string) => VALUES[name] ?? null, errors, page: "mechanics/x" })
    .use(remarkRehype, { allowDangerousHtml: true })
    .use(rehypeStringify, { allowDangerousHtml: true })
    .process(text);
  return { html: String(file), errors };
}

const widths = (html: string): string[] => [...html.matchAll(/class="(?:fill|want)" style="width:([\d.]+)%/g)].map((match) => match[1] ?? "");

describe(":::bars", () => {
  // Fails if each bar is scaled by its own value, or the scale is not the largest first value.
  it("draws every bar on one scale, the largest value full", async () => {
    const { html, errors } = await render(":::bars\n- Small | a | Tub / 2\n- Big | b | Pipe\n:::\n");
    expect(errors).toEqual([]);
    expect(widths(html)).toEqual(["22.22", "100"]);
  });

  // Fails if a named scale is ignored in favour of the largest value.
  it("takes the scale from a name", async () => {
    const { html } = await render(":::bars{scale=Pipe}\n- Small | a | Tub\n:::\n");
    expect(widths(html)).toEqual(["44.44"]);
  });

  // Fails if an unknown name is drawn as a bar or passes without an error.
  it("makes an unknown value an error and draws no row for it", async () => {
    const { html, errors } = await render(":::bars{scale=Pipe}\n- Ghost | a | Nothing\n- Real | b | Tub\n:::\n");
    expect(errors).toEqual([`mechanics/x: :::bars row "Ghost": no value named Nothing`]);
    expect(widths(html)).toEqual(["44.44"]);
  });

  // Fails if an unknown scale or mark name passes.
  it("makes an unknown scale or mark an error", async () => {
    const scale = await render(":::bars{scale=Nope}\n- A | a | Tub\n:::\n");
    expect(scale.errors).toEqual([`mechanics/x: :::bars scale: no value named Nope`]);
    const marks = await render(":::bars{marks=\"Nope=end\"}\n- A | a | Tub\n:::\n");
    expect(marks.errors).toEqual([`mechanics/x: :::bars mark: no value named Nope`]);
  });

  // Fails if a value larger than the scale is clipped silently.
  it("makes a value past the scale an error", async () => {
    const { errors } = await render(":::bars{scale=Tub}\n- A | a | Pipe\n:::\n");
    expect(errors).toEqual([`mechanics/x: :::bars row "A": 900 is past the scale 400`]);
  });

  // Fails if a division by zero or a malformed value passes.
  it("rejects a value that is not a name, or divides by zero", async () => {
    const { errors } = await render(":::bars\n- A | a | Tub / 0\n- B | b | 12\n- C | d\n:::\n");
    expect(errors).toEqual([
      `mechanics/x: :::bars row "A": "Tub / 0" divides by zero`,
      `mechanics/x: :::bars row "B": "12" is not a value name, nor a name times or over a number`,
      `mechanics/x: :::bars row "C" is not label | note | value`
    ]);
  });

  // Fails if fills are not drawn inside the outline, or the shares are not of the first value.
  it("draws fills inside the want and prints their share of it", async () => {
    const { html } = await render(":::bars{columns=\"L/s,One,Two\" marks=\"Tub=one\"}\n- Furnace | | Need | Tub / 2 | Tub\n:::\n");
    expect(widths(html)).toEqual(["100", "66.67", "33.33"]);
    expect(html).toContain("<small>L/s</small>600");
    expect(html).toContain("<small>One</small>33%");
    expect(html).toContain("<small>Two</small>67%");
    expect(html).toContain('<i class="ref" style="left:66.67%"></i>');
    expect(html).toContain("--cols:3");
  });
});

describe(":::rules and :::why", () => {
  // Fails if a rule is not set as a number and its statement.
  it("sets a rule as a term and its statement", async () => {
    const { html, errors } = await render(":::rules\n- 418 L/s | **The air follows the axle.** More.\n:::\n");
    expect(errors).toEqual([]);
    expect(html).toContain('<dl class="rules">');
    expect(html).toContain("<dt>418 L/s</dt>");
    expect(html).toContain("<dd><strong>The air follows the axle.</strong> More.</dd>");
  });

  // Fails if the space between a marked number and its unit is trimmed away.
  it("keeps the space between a number's markup and its unit", async () => {
    const { html } = await render(":::rules\n- **418** L/s | Statement.\n:::\n");
    expect(html).toContain("<dt><strong>418</strong> L/s</dt>");
  });

  // Fails if a rule with no number passes.
  it("makes a rule with no bar an error", async () => {
    const { errors } = await render(":::rules\n- No number here\n:::\n");
    expect(errors).toEqual(["mechanics/x: a rule in :::rules is not number | statement"]);
  });

  // Fails if :::why is left as plain text.
  it("sets :::why as the closing line", async () => {
    const { html } = await render(":::why\nGuide: page 6.\n:::\n");
    expect(html).toContain('<div class="whyline">');
  });
});
