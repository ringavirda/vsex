import { beforeEach, describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { NavNode, PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

const leaf = (title: string, slug: string): NavNode => ({ title, slug, children: [] });

const wikiNav: NavNode[] = [
  { title: "Start", children: [leaf("Home", "")] },
  {
    title: "Machines",
    children: [
      leaf("Furnace Cores", "blocks/cores"),
      {
        title: "Coke oven",
        children: [leaf("Coke Oven Core", "structures/coke"), leaf("Charge Lid", "blocks/lid")]
      }
    ]
  },
  { title: "Materials", children: [leaf("Pig Iron", "items/pig")] }
];

const pages = [
  ["Home", "Home", "wiki"],
  ["blocks/cores", "Furnace Cores", "block"],
  ["structures/coke", "Coke Oven Core", "structure"],
  ["blocks/lid", "Charge Lid", "block"],
  ["items/pig", "Pig Iron", "item"]
] as const;

const iiex: PageIndex = {
  section: "preview",
  key: "iiex",
  title: "iiex",
  nav: wikiNav,
  tabs: [{ id: "parts", title: "Parts", slug: "", nav: wikiNav }],
  pages: pages.map(([slug, title, kind]) => ({ slug, title, html: `<p>${title}</p>`, headings: [], kind })),
  summary: null,
  counts: { pages: 1, mechanics: 0, structures: 1, megablocks: 0, blocks: 2, items: 1 },
  logo: null
};

function open(path: string): HTMLElement {
  setIndexesForTest([iiex]);
  render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: [path] })} />);
  return screen.getByRole("navigation", { name: "Wiki pages" });
}

describe("Sidebar tree and filter", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  // Fails if every group of a key with kind tabs starts open, or the section holding the page (three levels down) is not opened.
  it("opens only the sections that hold the current page, three levels deep", () => {
    const sidebar = open("/preview/iiex/blocks/lid/");

    expect(within(sidebar).getByRole("button", { name: "Machines" })).toHaveAttribute("aria-expanded", "true");
    expect(within(sidebar).getByRole("button", { name: "Coke oven" })).toHaveAttribute("aria-expanded", "true");
    expect(within(sidebar).getByRole("link", { name: "Charge Lid" })).toHaveAttribute("aria-current", "page");
    expect(within(sidebar).getByRole("button", { name: "Materials" })).toHaveAttribute("aria-expanded", "false");
    expect(within(sidebar).queryByRole("link", { name: "Pig Iron" })).not.toBeInTheDocument();
  });

  // Fails if prev/next is not read from the tree's order (here the subgroup's page before Materials).
  it("walks prev/next in the tree's order", () => {
    open("/preview/iiex/blocks/lid/");

    expect(screen.getByRole("link", { name: /Previous: Coke Oven Core/ })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Next: Pig Iron/ })).toBeInTheDocument();
  });

  // Fails if words are matched as a phrase or any-of, or sections stay closed while filtering.
  it("narrows to entries holding every word, case-insensitively, with their sections open", () => {
    const sidebar = open("/preview/iiex/");
    const filter = within(sidebar).getByRole("searchbox", { name: "Filter pages" });

    fireEvent.change(filter, { target: { value: "LID charge" } });
    expect(within(sidebar).getByRole("link", { name: "Charge Lid" })).toBeInTheDocument();
    expect(within(sidebar).getByRole("button", { name: "Coke oven" })).toHaveAttribute("aria-expanded", "true");
    expect(within(sidebar).queryByRole("link", { name: "Coke Oven Core" })).not.toBeInTheDocument();
    expect(within(sidebar).queryByRole("button", { name: "Materials" })).not.toBeInTheDocument();

    fireEvent.change(filter, { target: { value: "lid pig" } });
    expect(within(sidebar).queryByRole("link", { name: "Charge Lid" })).not.toBeInTheDocument();
  });

  // Fails if a matching section title shows only itself.
  it("shows the whole section of a parent whose title matches", () => {
    const sidebar = open("/preview/iiex/");
    fireEvent.change(within(sidebar).getByRole("searchbox"), { target: { value: "coke oven" } });

    expect(within(sidebar).getByRole("link", { name: "Charge Lid" })).toBeInTheDocument();
    expect(within(sidebar).getByRole("link", { name: "Coke Oven Core" })).toBeInTheDocument();
  });

  // Fails if clearing, or Esc, loses the open state the sidebar had before the filter.
  it("restores the previous open state on Esc and on clearing", () => {
    const sidebar = open("/preview/iiex/");
    const filter = within(sidebar).getByRole("searchbox");

    fireEvent.change(filter, { target: { value: "pig" } });
    expect(within(sidebar).getByRole("link", { name: "Pig Iron" })).toBeInTheDocument();
    fireEvent.keyDown(filter, { key: "Escape" });
    expect(filter).toHaveValue("");
    expect(within(sidebar).getByRole("button", { name: "Materials" })).toHaveAttribute("aria-expanded", "false");
    expect(within(sidebar).queryByRole("link", { name: "Pig Iron" })).not.toBeInTheDocument();

    fireEvent.change(filter, { target: { value: "pig" } });
    fireEvent.change(filter, { target: { value: "" } });
    expect(within(sidebar).getByRole("button", { name: "Machines" })).toHaveAttribute("aria-expanded", "false");
  });
});
