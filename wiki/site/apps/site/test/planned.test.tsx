import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { Page, SectionIndex } from "@exwiki/content";
import { STRINGS } from "@exwiki/content/strings";
import { appRoutes } from "../src/App.js";
import { setIndexesForTest, setSectionPagesForTest } from "../src/content.js";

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
  setIndexesForTest([]);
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

const iiexLinks = (): Element[] => [...document.querySelectorAll('main a[href^="/preview/iiex"]')];

describe.each(["/preview/", "/"])("the planned mods at %s", (path) => {
  // Fails if a page with no preview key hides the group, or a heading or link of the later parts returns.
  it("lists them in order with their summaries, with no preview key", () => {
    open(path);

    const links = within(group()).getAllByRole("link");
    expect(links.map((link) => [link.querySelector("b")?.textContent, link.getAttribute("href")])).toEqual([
      ["Water mechanics", "/preview/planned/water/"],
      ["Steel Industry (siex)", "/preview/planned/siex/"]
    ]);
    expect(within(group()).getByText("Water is counted.")).toBeInTheDocument();
    expect(within(group()).getByText(STRINGS.planned.intro)).toBeInTheDocument();
    expect(iiexLinks()).toEqual([]);
    expect(screen.getAllByRole("heading").map((heading) => heading.textContent)).not.toContain("Coming next in Iron Industry");
    expect(document.querySelector(".section-pages")).toBeNull();
  });

  it("shows no group without a planned page", () => {
    setSectionPagesForTest([]);
    open(path);

    expect(screen.queryByRole("heading", { name: STRINGS.planned.title })).toBeNull();
    expect(screen.queryByRole("link", { name: STRINGS.planned.roadmap })).toBeNull();
  });
});

describe("the preview section home", () => {
  // Fails if the link to the released mod's Roadmap is dropped or points elsewhere.
  it("links the Roadmap that says what later releases bring", () => {
    open("/preview/");

    expect(screen.getByRole("link", { name: STRINGS.planned.roadmap })).toHaveAttribute("href", "/current/iiex/Roadmap/");
  });
});

describe("a planned mod's page", () => {
  it("answers at /preview/planned/<key>/ with the planned mods alone in its sidebar", () => {
    open("/preview/planned/water/");

    expect(screen.getByRole("heading", { level: 1, name: "Water mechanics" })).toBeInTheDocument();
    expect(screen.getByText("water text")).toBeInTheDocument();
    const sidebar = screen.getByRole("navigation", { name: "Section pages" });
    expect(within(sidebar).getByText(STRINGS.planned.title)).toBeInTheDocument();
    expect(within(sidebar).getByRole("link", { name: "Water mechanics", hidden: true })).toHaveAttribute("aria-current", "page");
    expect(within(sidebar).queryByRole("link", { name: "Iron Industry", hidden: true })).toBeNull();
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
