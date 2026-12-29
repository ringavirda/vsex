import { describe, expect, it } from "vitest";
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkDirective from "remark-directive";
import remarkRehype from "remark-rehype";
import rehypeRaw from "rehype-raw";
import rehypeStringify from "rehype-stringify";
import { factDirectives, type FactSources } from "../src/facts.js";

const sources: FactSources = {
  item: (code, picture) => (code === "iiex:ingot" ? (picture ? '<span class="item">[pic]Ingot</span>' : "Ingot") : null),
  value: (name, as) => (name === "ShaftRatingNm" ? "17000" : name === "Ratio" ? (as === "percent" ? "80%" : "0.8") : null),
  msg: (key, args) =>
    key === "iiex:blocked"
      ? '<span class="msg">Blocked</span>'
      : key === "exlib:fill"
        ? args.length === 0
          ? { error: "needs an argument for {0}" }
          : `<span class="msg">Fill ${args.join("+")}</span>`
        : null,
  grid: (name) => (name === "many" ? { error: "holds 2 recipes (a, b)" } : name === "plate" ? Promise.resolve("<div>grid</div>") : name === "sync" ? "<div>sync</div>" : name === "late" ? Promise.resolve(null) : null),
  takes: (block, stage) => (block === "iiex:vice" && stage === 1 ? "<ul>1 plate</ul>" : null),
  pic: (attributes) => Promise.resolve("name" in attributes ? { html: "<span>pic</span>" } : { warning: "no picture" })
};

async function run(text: string): Promise<{ html: string; errors: string[]; warnings: string[] }> {
  const errors: string[] = [];
  const warnings: string[] = [];
  const file = await unified()
    .use(remarkParse)
    .use(remarkDirective)
    .use(factDirectives, { sources, errors, warnings, page: "guide/x" })
    .use(remarkRehype, { allowDangerousHtml: true })
    .use(rehypeRaw)
    .use(rehypeStringify)
    .process(text);
  return { html: String(file), errors, warnings };
}

describe("fact directives", () => {
  // Fails if the arguments of :msg are not read from its numbered attributes in order, or its error is not named with the page and key.
  it("passes the numbered attributes of :msg as its arguments", async () => {
    const result = await run(":msg[exlib:fill]{0=a 1=b} and :msg[exlib:fill]\n");
    expect(result.html).toBe('<p><span class="msg">Fill a+b</span> and exlib:fill</p>');
    expect(result.errors).toEqual(["guide/x: :msg[exlib:fill] needs an argument for {0}"]);
  });

  // Fails if as=percent is not passed on, or another format is accepted.
  it("passes as=percent to :value and refuses another format", async () => {
    expect((await run(":value[Ratio]{as=percent} :value[Ratio]\n")).html).toBe("<p>80% 0.8</p>");
    expect((await run(":value[Ratio]{as=hex}\n")).errors).toEqual(["guide/x: :value[Ratio]{as=hex} names no format (percent is the one)"]);
  });

  // Fails if a grid error of the source is dropped for a plain "names no grid recipe".
  it("names the error of a grid that holds several recipes", async () => {
    const result = await run("::grid{recipe=many pick=9}\n");
    expect(result.errors).toEqual(["guide/x: ::grid{recipe=many} holds 2 recipes (a, b)"]);
  });

  // Fails if a result with no tag in it is put in as html, which the page's parse drops.
  it("keeps the text of a plain result", async () => {
    const result = await run("Rated :value[ShaftRatingNm] Nm, :item[iiex:ingot].\n");
    expect(result.html).toBe("<p>Rated 17000 Nm, Ingot.</p>");
  });

  // Fails if a directive prints the label instead of what its source gives.
  it("prints what the source gives for a known name", async () => {
    const result = await run(
      ":item[iiex:ingot] :item[iiex:ingot]{pic} :value[ShaftRatingNm] :msg[iiex:blocked]\n\n::grid{recipe=plate}\n\n::takes{block=iiex:vice stage=1}\n\n::pic{name=a.png}\n"
    );
    expect(result.errors).toEqual([]);
    expect(result.html).toContain("<p>Ingot ");
    expect(result.html).toContain('<span class="item">[pic]Ingot</span> 17000 <span class="msg">Blocked</span>');
    expect(result.html).toContain("<div>grid</div>");
    expect(result.html).toContain("<ul>1 plate</ul>");
    expect(result.html).toContain("<span>pic</span>");
  });

  // Fails if the resolve step lets a name its source answers null pass without an error.
  it.each([
    [":item[iiex:nothing]", ":item[iiex:nothing] names no block or item"],
    [":value[Nothing]", ":value[Nothing] names no value"],
    [":msg[iiex:nothing]", ":msg[iiex:nothing] names no message"],
    ["::grid{recipe=nothing}", "::grid{recipe=nothing} names no grid recipe"],
    ["::grid{recipe=late}", "::grid{recipe=late} names no grid recipe"],
    ["::grid", "::grid needs recipe=<name>"],
    ["::takes{block=iiex:vice stage=9}", "::takes{block=iiex:vice stage=9} names no stage"],
    ["::takes{block=iiex:vice}", "::takes needs block=<code> stage=<number>"]
  ])("makes %s a build error", async (text, message) => {
    const result = await run(`${text}\n`);
    expect(result.errors).toEqual([`guide/x: ${message}`]);
  });

  // Fails if an unknown name leaves its label out of the page.
  it("leaves the label of an unknown text fact as text", async () => {
    const result = await run("Rated :value[Nothing] Nm.\n");
    expect(result.html).toBe("<p>Rated Nothing Nm.</p>");
  });

  // Fails if a picture the page cannot show is an error, or leaves a box.
  it("makes a picture the page cannot show a warning", async () => {
    const warned = await run("::pic{block=iiex:ingot}\n");
    expect(warned.errors).toEqual([]);
    expect(warned.warnings).toEqual(["guide/x: no picture"]);
    expect(warned.html).toBe("");
  });

  // Fails if a picture cannot stand inside a line of text, as in a list of what a page needs.
  it("puts a picture directive in a line of text", async () => {
    const result = await run("- :pic{name=a.png} 3 nails\n");
    expect(result.errors).toEqual([]);
    expect(result.html).toContain("<li><span>pic</span> 3 nails</li>");
  });

  // Fails if a grid that answers later, or at once, is not put in.
  it("waits for a grid that is drawn after its pictures", async () => {
    const result = await run("::grid{recipe=sync}\n\n::grid{recipe=plate}\n");
    expect(result.html).toContain("<div>sync</div>");
    expect(result.html).toContain("<div>grid</div>");
  });
});
