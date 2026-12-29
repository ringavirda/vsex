import { beforeEach, describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { NavNode, PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

const leaf = (title: string, slug: string): NavNode => ({ title, slug, children: [] });

const parts: NavNode[] = [
  { title: "Gears", children: [leaf("Gear", "parts/gear"), leaf("Bevel", "parts/bevel")] },
  { title: "Shafts", children: [leaf("Shaft", "parts/shaft")] }
];

const page = (slug: string, title: string, kind: "part" | "machine" | "design" | "guide" | "wiki") => ({
  slug,
  title,
  html: `<p>${title}</p>`,
  headings: [],
  kind
});

const iiex: PageIndex = {
  section: "current",
  key: "iiex",
  title: "iiex",
  nav: [{ title: "Parts", children: parts }],
  tabs: [
    { id: "machines", title: "Machines and furnaces", slug: "machines/cupola", nav: [leaf("Cupola", "machines/cupola")] },
    { id: "parts", title: "Parts", slug: "parts/gear", nav: parts },
    { id: "design", title: "Design", slug: "design/pig", nav: [leaf("Pig", "design/pig")] }
  ],
  pages: [
    page("machines/cupola", "Cupola", "machine"),
    page("parts/gear", "Gear", "part"),
    page("parts/bevel", "Bevel", "part"),
    page("parts/shaft", "Shaft", "part"),
    page("design/pig", "Pig", "design")
  ],
  summary: null,
  counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0, machines: 1, parts: 3 },
  logo: null
};

// The same key with a guide in goals, the faults page and the plant page.
const guided: PageIndex = {
  ...iiex,
  tabs: [
    {
      id: "guide",
      title: "Guide",
      slug: "guide/ore",
      nav: [leaf("Ore", "guide/ore"), leaf("Furnace", "guide/blastfurnace"), leaf("Faults", "guide/faults")]
    },
    ...(iiex.tabs ?? [])
  ],
  guide: [
    { title: "Prepare", slugs: ["guide/ore"] },
    { title: "Smelt", slugs: ["guide/blastfurnace", "guide/faults"] }
  ],
  pages: [
    ...iiex.pages,
    page("guide/ore", "Ore", "guide"),
    page("guide/blastfurnace", "Furnace", "guide"),
    page("guide/faults", "Faults", "guide"),
    page("Blast-furnace-plant", "Plant", "wiki")
  ]
};

function open(path: string, index: PageIndex = iiex): void {
  setIndexesForTest([index]);
  render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: [path] })} />);
}

function keyTabs(): HTMLElement {
  const tabs = document.querySelector<HTMLElement>("nav.key-tabs");
  if (tabs === null) throw new Error("no key-tabs nav");
  return tabs;
}

describe("Tabs of a key with a page table", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  // Fails if the home tab or the Library link is left off, or the Design tab is not the one set apart.
  it("starts the tabs with the home and ends them with Design set apart and a link to the Library", () => {
    open("/current/iiex/parts/gear/");

    const links = within(keyTabs()).getAllByRole("link");
    expect(links.map((link) => link.textContent)).toEqual(["iiex", "Machines and furnaces", "Parts", "Design", "Library"]);
    expect(links[2]).toHaveAttribute("aria-current", "page");
    expect(links[3]).toHaveClass("set-apart");
    expect(links[4]).toHaveAttribute("href", "/current/iiex/library/");
    expect(links[4]).not.toHaveClass("set-apart");
  });

  // Fails if a kind's tab leads to the kind's first page, or Design to an index it has not.
  it("leads a kind's tab to its picture index and the Design tab to its first page", () => {
    open("/current/iiex/parts/gear/");

    const to = (name: string) => within(keyTabs()).getByRole("link", { name }).getAttribute("href");
    expect(to("Machines and furnaces")).toBe("/current/iiex/machines/");
    expect(to("Parts")).toBe("/current/iiex/parts/");
    expect(to("Design")).toBe("/current/iiex/design/pig/");
  });

  // Fails if the Faults tab is missing, stands behind Design, or is not the one current tab on its page.
  it("gives the faults page a tab before Design, the current one on that page only", () => {
    open("/current/iiex/guide/faults/", guided);

    const links = within(keyTabs()).getAllByRole("link");
    expect(links.map((link) => link.textContent)).toEqual([
      "iiex",
      "Guide",
      "Machines and furnaces",
      "Parts",
      "Faults",
      "Design",
      "Library"
    ]);
    expect(links[4]).toHaveAttribute("href", "/current/iiex/guide/faults/");
    expect(links.filter((link) => link.hasAttribute("aria-current"))).toEqual([links[4]]);
  });

  // Fails if a goal starts closed, the count restarts at a goal, or the plant page is not under its furnace's goal.
  it("lists the guide's steps by goal, all open and numbered through, with the plant page", () => {
    open("/current/iiex/guide/ore/", guided);

    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(sidebar).toHaveClass("guide-sidebar");
    for (const goal of ["Prepare", "Smelt"]) {
      expect(within(sidebar).getByRole("button", { name: goal })).toHaveAttribute("aria-expanded", "true");
    }
    expect([...sidebar.querySelectorAll("li a")].map((link) => [link.textContent, link.getAttribute("href")])).toEqual([
      ["1. Ore", "/current/iiex/guide/ore/"],
      ["2. Furnace", "/current/iiex/guide/blastfurnace/"],
      ["3. Faults", "/current/iiex/guide/faults/"],
      ["Plant", "/current/iiex/Blast-furnace-plant/"]
    ]);
    expect(keyTabs().querySelector('[aria-current="page"]')).toHaveTextContent("Guide");
  });

  // Fails if a group starts open without holding the page, or the group holding it starts closed.
  it("opens only the group that holds the page", () => {
    open("/current/iiex/parts/shaft/");

    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(within(sidebar).getByRole("button", { name: "Shafts" })).toHaveAttribute("aria-expanded", "true");
    expect(within(sidebar).getByRole("button", { name: "Gears" })).toHaveAttribute("aria-expanded", "false");
  });

  // Fails if the kind crumb is plain text or leads somewhere other than the kind's picture index.
  it("links the kind crumb to the kind's index", () => {
    open("/current/iiex/parts/shaft/");

    const crumbs = screen.getByRole("navigation", { name: "Breadcrumb" });
    expect(within(crumbs).getByRole("link", { name: "Parts" })).toHaveAttribute("href", "/current/iiex/parts/");
  });

  // Fails if a kind's tab is current on the key's home, where the sidebar lists every kind.
  it("shows every kind's groups on the home, and the home tab current", () => {
    open("/current/iiex/");

    const current = keyTabs().querySelectorAll("[aria-current]");
    expect(current).toHaveLength(1);
    expect(current[0]).toHaveTextContent("iiex");
    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(within(sidebar).getByRole("button", { name: "Parts" })).toBeInTheDocument();
  });
});
