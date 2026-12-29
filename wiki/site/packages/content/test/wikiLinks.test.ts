import { describe, expect, it } from "vitest";
import { remark } from "remark";
import remarkGfm from "remark-gfm";
import { resolvePageRef, wikiLinks } from "../src/wikiLinks.js";
import type { PageRef } from "../src/pages.js";

const pages: PageRef[] = [
  { slug: "structures/door", title: "Blast Furnace Door", kind: "structure" },
  { slug: "Block-Networks", title: "Block Networks", kind: "wiki" },
  { slug: "blocks/canal/brick/start", title: "Canal start", kind: "block" },
  { slug: "blocks/canal/cobblestone/start", title: "Canal start", kind: "block" },
  { slug: "blocks/converter/bessemer", title: "Bessemer Converter", kind: "megablock" },
  { slug: "structures/control", title: "Bessemer converter", kind: "structure" },
  { slug: "blocks/flask", title: "Floor Flask and Pit Flask", kind: "block", aliases: ["Floor Flask", "Pit Flask"] },
  { slug: "blocks/pit", title: "Pit Flask Lid", kind: "block", aliases: ["Pit Flask"] }
];

function render(markdown: string, validSlugs: string[], warnings: string[] = [], selfTitle?: string): string {
  const file = remark()
    .use(remarkGfm)
    .use(wikiLinks, {
      section: "modders",
      key: "0.9",
      validSlugs: new Set(validSlugs),
      warnings,
      pages,
      ...(selfTitle !== undefined ? { selfTitle } : {})
    })
    .processSync(markdown);
  return String(file).trim();
}

describe("wikiLinks", () => {
  it("resolves a link naming one variant to the family page that carries the name", () => {
    const warnings: string[] = [];
    expect(render("See [[Floor Flask]].", [], warnings)).toBe("See [Floor Flask](/modders/0.9/blocks/flask/).");
    expect(warnings).toEqual([]);
  });

  it("leaves a variant name two families carry broken", () => {
    const warnings: string[] = [];
    expect(render("See [[Pit Flask]].", [], warnings)).toBe("See Pit Flask.");
    expect(warnings).toHaveLength(1);
  });

  it("answers a title before an alias", () => {
    expect(render("[[Pit Flask Lid]]", [])).toBe("[Pit Flask Lid](/modders/0.9/blocks/pit/)");
  });

  it("rewrites a page link to its section route", () => {
    const out = render("[text](Block-Networks)", ["Block-Networks"]);
    expect(out).toBe("[text](/modders/0.9/Block-Networks/)");
  });

  it("keeps the anchor on a page link", () => {
    const out = render("[t](Block-Networks#registering-a-network-type)", ["Block-Networks"]);
    expect(out).toBe("[t](/modders/0.9/Block-Networks/#registering-a-network-type)");
  });

  it("leaves an external link untouched", () => {
    const out = render("[t](https://example.org/x)", []);
    expect(out).toBe("[t](https://example.org/x)");
  });

  it("leaves a relative file link untouched", () => {
    const out = render("[t](../foo.md)", []);
    expect(out).toBe("[t](../foo.md)");
  });

  it("leaves an image untouched", () => {
    const out = render("![alt](Block-Networks.png)", []);
    expect(out).toBe("![alt](Block-Networks.png)");
  });

  it("resolves a double-bracket link by slug", () => {
    expect(render("See [[structures/door]].", [])).toBe("See [structures/door](/modders/0.9/structures/door/).");
  });

  it("resolves a double-bracket link by title, hyphens and case aside", () => {
    expect(render("See [[blast-furnace-door]].", [])).toBe(
      "See [blast-furnace-door](/modders/0.9/structures/door/)."
    );
    expect(render("See [[Blast Furnace Door]].", [])).toBe(
      "See [Blast Furnace Door](/modders/0.9/structures/door/)."
    );
  });

  it("keeps an anchor on a double-bracket link", () => {
    expect(render("See [[structures/door#materials]].", [])).toBe(
      "See [structures/door](/modders/0.9/structures/door/#materials)."
    );
  });

  it("leaves an unresolved double-bracket link as its text and warns", () => {
    const warnings: string[] = [];
    expect(render("See [[No Such Block]].", [], warnings)).toBe("See No Such Block.");
    expect(warnings[0]).toMatch(/No Such Block/);
  });

  it("leaves a link to a missing page as text and warns", () => {
    const warnings: string[] = [];
    const out = render("[t](No-Such-Page)", ["Block-Networks"], warnings);
    expect(out).toBe("t");
    expect(warnings).toHaveLength(1);
    expect(warnings[0]).toMatch(/No-Such-Page/);
  });

  it("names the page a broken link is on", () => {
    const warnings: string[] = [];
    render("See [[No Such Block]] and [t](No-Such-Page).", ["Block-Networks"], warnings, "Getting started");

    expect(warnings).toEqual([
      'broken wiki link to "No-Such-Page" in modders/0.9 (on "Getting started")',
      'broken wiki link to "No Such Block" in modders/0.9 (on "Getting started")'
    ]);
  });

  it("gives a title a structure and a megablock share to the structure, silently", () => {
    const warnings: string[] = [];
    const out = render("See [[Bessemer Converter]].", [], warnings, "Bessemer Control");

    expect(out).toBe("See [Bessemer Converter](/modders/0.9/structures/control/).");
    expect(warnings).toEqual([]);
  });

  it("takes the first of two pages of one title and names both slugs", () => {
    const warnings: string[] = [];
    const out = render("See [[Canal start]].", [], warnings, "Getting started");

    expect(out).toBe("See [Canal start](/modders/0.9/blocks/canal/brick/start/).");
    expect(warnings).toEqual([
      'ambiguous wiki link to "Canal start" in modders/0.9 (on "Getting started"): ' +
        "blocks/canal/brick/start, blocks/canal/cobblestone/start"
    ]);
  });
});

describe("a title a player page and a design page share", () => {
  // Fails if the design page is counted against the player page: the call names two slugs.
  it("goes to the player page and reports nothing", () => {
    const shared: PageRef[] = [
      { slug: "design/casting", title: "Casting", kind: "design" },
      { slug: "guide/casting", title: "Casting", kind: "guide" },
      { slug: "design/only", title: "Only designed", kind: "design", aliases: ["Sole"] },
      { slug: "guide/flask", title: "Flask", kind: "guide", aliases: ["Box"] },
      { slug: "design/flask", title: "Flask design", kind: "design", aliases: ["Box"] }
    ];
    const reported: string[][] = [];
    const found = ["Casting", "Only designed", "Box", "Sole"].map((name) => resolvePageRef(shared, name, (slugs) => reported.push(slugs))?.slug);
    expect(found).toEqual(["guide/casting", "design/only", "guide/flask", "design/only"]);
    expect(reported).toEqual([]);
  });
});

describe("wikiLinks resolveLink", () => {
  const resolveLink = (url: string): string | null => (url === "other.md" ? "/library/notes/other/" : null);

  function renderResolved(markdown: string): string {
    return String(
      remark()
        .use(remarkGfm)
        .use(wikiLinks, { section: "library", key: "", validSlugs: new Set<string>(), warnings: [], resolveLink })
        .processSync(markdown)
    ).trim();
  }

  // Fails if the resolver is skipped for a link with a slash, or its null leaves the link.
  it("sends a relative link through the resolver and leaves the others alone", () => {
    expect(renderResolved("[a](other.md) [b](../books/README.md) [c](https://x.org/a) [d](#top)")).toBe(
      "[a](/library/notes/other/) b [c](https://x.org/a) [d](#top)"
    );
  });
});
