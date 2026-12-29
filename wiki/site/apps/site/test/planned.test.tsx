import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { Page, PageIndex, SectionIndex } from "@exwiki/content";
import { STRINGS } from "@exwiki/content/strings";
import { appRoutes } from "../src/App.js";
import { setIndexesForTest, setSectionPagesForTest } from "../src/content.js";

const IIEX: PageIndex = {
  section: "preview",
  key: "iiex",
  title: "Iron Industry",
  pages: [{ slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" }],
  nav: [],
  summary: null,
  counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: null
};

function planned(key: string, title: string, summary?: string): Page {
  return {
    slug: `planned/${key}`,
    title,
    html: `<p>${key} text</p>`,
    headings: [],
    kind: "planned",
    ...(summary !== undefined ? { summary } : {})
  };
}

const PREVIEW: SectionIndex = {
  section: "preview",
  pages: [planned("water", "Water mechanics", "Water is counted."), planned("siex", "Steel Industry (siex)")]
};

beforeEach(() => {
  setIndexesForTest([IIEX]);
  setSectionPagesForTest([PREVIEW]);
});

afterEach(() => {
  setSectionPagesForTest([]);
});

function open(path: string): void {
  render(<RouterProvider router={createMemoryRouter(appRoutes(), { initialEntries: [path] })} />);
}

function group(): HTMLElement {
  return screen.getByRole("heading", { name: STRINGS.planned.title }).closest("section")!;
}

describe.each(["/preview/", "/"])("the planned mods at %s", (path) => {
  it("lists them in order with their summaries, after the later parts under their own heading", () => {
    open(path);

    const links = within(group()).getAllByRole("link");
    expect(links.map((link) => [link.querySelector("b")?.textContent, link.getAttribute("href")])).toEqual([
      ["Water mechanics", "/preview/planned/water/"],
      ["Steel Industry (siex)", "/preview/planned/siex/"]
    ]);
    expect(within(group()).getByText("Water is counted.")).toBeInTheDocument();
    expect(within(group()).getByText(STRINGS.planned.intro)).toBeInTheDocument();
    const later = screen.getByRole("heading", { name: STRINGS.planned.later });
    expect(later.compareDocumentPosition(group()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(document.querySelector(".section-pages")).toBeNull();
  });

  it("shows no group and no heading without a planned page", () => {
    setSectionPagesForTest([]);
    open(path);

    expect(screen.queryByRole("heading", { name: STRINGS.planned.title })).toBeNull();
    expect(screen.queryByRole("heading", { name: STRINGS.planned.later })).toBeNull();
  });
});

describe("a planned mod's page", () => {
  it("answers at /preview/planned/<key>/ with the group and the later parts in its sidebar", () => {
    open("/preview/planned/water/");

    expect(screen.getByRole("heading", { level: 1, name: "Water mechanics" })).toBeInTheDocument();
    expect(screen.getByText("water text")).toBeInTheDocument();
    const sidebar = screen.getByRole("navigation", { name: "Section pages" });
    expect(within(sidebar).getByText(STRINGS.planned.title)).toBeInTheDocument();
    expect(within(sidebar).getByText(STRINGS.planned.later)).toBeInTheDocument();
    expect(within(sidebar).getByRole("link", { name: "Water mechanics", hidden: true })).toHaveAttribute("aria-current", "page");
    expect(within(sidebar).getByRole("link", { name: "Iron Industry", hidden: true })).toHaveAttribute("href", "/preview/iiex/");
    expect(document.querySelector('[data-pagefind-meta="kind"]')).toHaveTextContent("Planned mods");
  });
});

describe("a section page beside no planned page", () => {
  it("keeps the plain sidebar", () => {
    setSectionPagesForTest([
      { section: "current", pages: [{ slug: "Notes", title: "Notes", html: "<p>n</p>", headings: [], kind: "wiki" }] }
    ]);
    open("/current/Notes/");

    const sidebar = screen.getByRole("navigation", { name: "Section pages" });
    expect(within(sidebar).queryByText(STRINGS.planned.title)).toBeNull();
    expect(within(sidebar).getByRole("link", { name: "Notes" })).toBeInTheDocument();
  });
});
