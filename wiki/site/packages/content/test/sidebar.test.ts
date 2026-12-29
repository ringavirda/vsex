import { describe, expect, it } from "vitest";
import { readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { defaultNav, groupedNav, keyTabs, parseSidebar, tableTabs, tabOf } from "../src/sidebar.js";
import type { PageKind } from "../src/pages.js";

const here = path.dirname(fileURLToPath(import.meta.url));
// The fixture sidebar, not exlib's own file: this suite reads nothing outside
// the repository.
const fixtureSidebar = path.resolve(here, "fixtures/workspace/wiki/pages/exlib/_Sidebar.md");

describe("parseSidebar", () => {
  it("parses a GitHub-wiki sidebar into groups with their links as children", async () => {
    const markdown = await readFile(fixtureSidebar, "utf8");
    const nav = parseSidebar(markdown);

    expect(nav.length).toBeGreaterThan(1);
    const first = nav[0];
    expect(first).toBeDefined();
    expect(first!.title).toBe("Fixture");
    expect(first!.slug).toBeUndefined();
    expect(first!.children.map((c) => c.slug)).toContain("Getting-Started");

    const extras = nav.find((n) => n.title.includes("Extras"));
    expect(extras).toBeDefined();
    expect(extras!.children.map((c) => c.title)).toContain("Extra Page");
  });
});

describe("parseSidebar and Home", () => {
  it("points a hand-written Home link at the key's index, the one route it has", () => {
    const nav = parseSidebar("## Start\n\n- [Home](Home)\n- [Setup](Getting-Started)\n");

    expect(nav[0]?.children.map((child) => child.slug)).toEqual(["", "Getting-Started"]);
  });
});

describe("defaultNav", () => {
  it("puts Home first, then the rest alphabetically by title", () => {
    const nav = defaultNav([
      { slug: "Zebra", title: "Zebra" },
      { slug: "Home", title: "Home" },
      { slug: "Apple", title: "Apple" }
    ]);
    expect(nav.map((n) => n.slug)).toEqual(["", "Apple", "Zebra"]);
  });
});

function pageList(
  kind: PageKind,
  count: number,
  folder?: string
): { slug: string; title: string; kind: PageKind }[] {
  return Array.from({ length: count }, (_, i) => {
    const stem = `p${String(i).padStart(2, "0")}`;
    const root = kind === "item" ? "items" : "blocks";
    return {
      slug: folder === undefined ? `${root}/${stem}` : `${root}/${folder}/${stem}`,
      title: `Thing ${stem}`,
      kind
    };
  });
}

describe("groupedNav", () => {
  const pages: { slug: string; title: string; kind: PageKind; order?: number | null }[] = [
    { slug: "Home", title: "Home", kind: "wiki" },
    { slug: "FAQ", title: "FAQ", kind: "wiki" },
    { slug: "mechanics/hot-blast", title: "Hot blast", kind: "mechanic", order: 2 },
    { slug: "structures/door", title: "Blast Furnace Door", kind: "structure", order: 1 },
    { slug: "blocks/engine/beam", title: "Beam Engine", kind: "megablock", order: 3 },
    { slug: "blocks/mill/handmill", title: "Hand Mill", kind: "block" },
    { slug: "items/gear", title: "Gear", kind: "item" }
  ];

  it("orders the groups Start, Mechanics, Structures, Blocks, Items", () => {
    const nav = groupedNav(pages, []);
    expect(nav.map((group) => group.title)).toEqual(["Start", "Mechanics", "Structures", "Blocks", "Items"]);
    expect(nav[0]?.children.map((child) => child.slug)).toEqual(["", "FAQ"]);
  });

  it("leaves out a group with no pages", () => {
    const nav = groupedNav([{ slug: "Home", title: "Home", kind: "wiki" }], []);
    expect(nav.map((group) => group.title)).toEqual(["Start"]);
  });

  it("keeps a parsed sidebar's own groups in place of Start", () => {
    const nav = groupedNav(pages, [{ title: "Fixture", children: [{ title: "Home", slug: "Home", children: [] }] }]);
    expect(nav.map((group) => group.title)).toEqual(["Fixture", "Mechanics", "Structures", "Blocks", "Items"]);
  });

  it("orders mechanics and structures by their order, then by title", () => {
    const nav = groupedNav(
      [
        { slug: "mechanics/slag", title: "Slag", kind: "mechanic", order: 5 },
        { slug: "mechanics/casting", title: "Casting", kind: "mechanic", order: 1 },
        { slug: "mechanics/extra", title: "Extra", kind: "mechanic" },
        { slug: "mechanics/aside", title: "Aside", kind: "mechanic" },
        { slug: "structures/b", title: "Second", kind: "structure", order: 4 },
        { slug: "structures/a", title: "First", kind: "structure", order: 2 }
      ],
      []
    );

    expect(nav[0]?.children.map((child) => child.title)).toEqual(["Casting", "Slag", "Aside", "Extra"]);
    expect(nav[1]?.children.map((child) => child.title)).toEqual(["First", "Second"]);
  });

  it("groups blocks by their folder however few there are, members by title", () => {
    const nav = groupedNav(pageList("block", 3, "Furnace"), []);
    const blocks = nav.find((group) => group.title === "Blocks");

    expect(blocks?.children.map((child) => child.title)).toEqual(["Furnace"]);
    expect(blocks?.children[0]?.children).toHaveLength(3);
    expect(blocks?.children[0]?.children.map((child) => child.title)).toEqual([
      "Thing p00",
      "Thing p01",
      "Thing p02"
    ]);
  });

  it("files two folders that _groups.md titles alike under one category", () => {
    const nav = groupedNav(
      [
        { slug: "blocks/crafting/table", title: "Design Table", kind: "block", order: 2 },
        { slug: "blocks/forming/lathe", title: "Lathe", kind: "megablock", order: 1 },
        { slug: "blocks/furnace/core", title: "Core", kind: "block", order: 3 }
      ],
      [],
      { labels: { crafting: "Crafting", forming: "Crafting", furnace: "Furnaces" }, order: ["furnace", "crafting", "forming"] }
    );
    const blocks = nav.find((group) => group.title === "Blocks");

    expect(blocks?.children.map((child) => child.title)).toEqual(["Furnaces", "Crafting"]);
    expect(blocks?.children[1]?.children.map((child) => child.title)).toEqual(["Lathe", "Design Table"]);
  });

  it("places a folder by its earliest-placed member and leaves an unplaced one last", () => {
    const nav = groupedNav(
      [
        { slug: "blocks/pipe/a", title: "Pipe A", kind: "block", order: 4 },
        { slug: "blocks/pipe/b", title: "Pipe B", kind: "block", order: 2 },
        { slug: "blocks/spare/a", title: "Spare", kind: "block" },
        { slug: "blocks/furnace/a", title: "Furnace", kind: "block", order: 1 },
        { slug: "blocks/loose", title: "Loose", kind: "block", order: 3 }
      ],
      []
    );
    const blocks = nav.find((group) => group.title === "Blocks");

    expect(blocks?.children.map((child) => child.title)).toEqual(["Furnace", "Pipe", "Loose", "Spare"]);
  });

  it("lists a folder's megablock and block together, once, under Blocks", () => {
    const nav = groupedNav(
      [
        { slug: "blocks/engine/beam", title: "Beam Engine", kind: "megablock", order: 1 },
        { slug: "blocks/engine/cell", title: "Engine Cell", kind: "block", order: 2 }
      ],
      []
    );

    expect(nav.map((group) => group.title)).toEqual(["Blocks"]);
    const blocks = nav.find((group) => group.title === "Blocks");
    expect(blocks?.children.map((child) => child.title)).toEqual(["Engine"]);
    expect(blocks?.children[0]?.children.map((child) => child.title)).toEqual(["Beam Engine", "Engine Cell"]);
  });
});

describe("tabOf", () => {
  // Fails if Home is not the Wiki's, which leaves it among the Guides.
  it("puts Home and the catalogue in the Wiki and the rest in the Guides", () => {
    expect(tabOf({ slug: "Home", kind: "wiki" })).toBe("wiki");
    expect(tabOf({ slug: "blocks/a", kind: "block" })).toBe("wiki");
    expect(tabOf({ slug: "blocks/m", kind: "megablock" })).toBe("wiki");
    expect(tabOf({ slug: "structures/s", kind: "structure" })).toBe("wiki");
    expect(tabOf({ slug: "items/i", kind: "item" })).toBe("wiki");
    expect(tabOf({ slug: "Roadmap", kind: "wiki" })).toBe("guides");
    expect(tabOf({ slug: "mechanics/m", kind: "mechanic" })).toBe("guides");
  });

  it("puts a design page in the Design", () => {
    expect(tabOf({ slug: "design/d", kind: "design" })).toBe("design");
  });
});

describe("keyTabs", () => {
  const page = (slug: string, kind: PageKind) => ({ slug, title: slug, kind });

  it("opens the Wiki at the key's home and the Guides at their first page", () => {
    const tabs = keyTabs([
      page("Home", "wiki"),
      page("Roadmap", "wiki"),
      page("mechanics/m", "mechanic"),
      page("items/i", "item")
    ], []);

    expect(tabs.map((tab) => [tab.id, tab.title, tab.slug])).toEqual([
      ["wiki", "Wiki", ""],
      ["guides", "Guides", "Roadmap"]
    ]);
  });

  it("leaves out a tab with no pages", () => {
    expect(keyTabs([page("Home", "wiki")], []).map((tab) => tab.id)).toEqual(["wiki"]);
  });
});

describe("tableTabs", () => {
  const page = (slug: string, title: string, kind: PageKind, extra: { group?: string; tablePos?: number } = {}) => ({
    slug,
    title,
    kind,
    ...extra
  });
  const pages = [
    page("Home", "Home", "wiki"),
    page("Roadmap", "Roadmap", "wiki"),
    page("parts/beta", "Beta", "part", { group: "Shafts", tablePos: 3 }),
    page("parts/alpha", "Alpha", "part", { group: "Gears", tablePos: 2 }),
    page("parts/zeta", "Zeta", "part", { group: "Shafts", tablePos: 1 }),
    page("machines/cupola", "Cupola", "machine", { group: "Furnaces", tablePos: 0 }),
    page("mechanics/burden", "Burden", "mechanic"),
    page("design/d", "D", "design")
  ];

  // Fails if the tabs follow the kind groups of the legacy tabs, or a tab with no page is listed.
  it("lists the kinds in their order, each opening at its first page, and leaves out a tab with no page", () => {
    expect(tableTabs(pages).map((tab) => [tab.id, tab.slug])).toEqual([
      ["machines", "machines/cupola"],
      ["parts", "parts/zeta"],
      ["mechanics", "mechanics/burden"],
      ["design", "design/d"]
    ]);
  });

  // Fails if a tab sorts its pages by title, or a group is placed by its first page's title.
  it("keeps the groups and pages in the order of the table", () => {
    const parts = tableTabs(pages).find((tab) => tab.id === "parts")?.nav ?? [];

    expect(parts.map((group) => [group.title, group.children.map((child) => child.slug)])).toEqual([
      ["Shafts", ["parts/zeta", "parts/beta"]],
      ["Gears", ["parts/alpha"]]
    ]);
  });

  // Fails if the key's Home is listed in a tab.
  it("leaves the Home out of every tab", () => {
    expect(tableTabs(pages).flatMap((tab) => tab.nav.map((node) => node.slug))).not.toContain("Home");
  });

  // Fails if the Guide lists the key's wiki pages beside its guide pages.
  it("lists only the guide pages in the Guide when the key has some", () => {
    const withGuides = [page("guide/a", "A", "guide"), page("guide/b", "B", "guide"), ...pages];

    const guide = tableTabs(withGuides).find((tab) => tab.id === "guide");

    expect(guide?.nav.map((node) => node.slug)).toEqual(["guide/a", "guide/b"]);
  });

  // Fails if a key with no guide page gets a Guide of its wiki pages.
  it("has no Guide when the key has no guide page", () => {
    expect(tableTabs(pages).map((tab) => tab.id)).not.toContain("guide");
    expect(tableTabs(pages).flatMap((tab) => tab.nav.map((node) => node.slug))).not.toContain("Roadmap");
  });
});
