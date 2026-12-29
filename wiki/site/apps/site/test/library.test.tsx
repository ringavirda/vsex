import { describe, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { Page, PageIndex, SectionIndex } from "@exwiki/content";
import { appRoutes } from "../src/App.js";
import { setIndexesForTest, setSectionPagesForTest } from "../src/content.js";

const BOOK: Page = {
  slug: "cupolafurnace01kirk",
  title: "The Cupola Furnace",
  html: '<p>Kirk on cupolas.</p><p><a href="/books/cupolafurnace01kirk.pdf">PDF</a></p>',
  headings: [],
  kind: "book"
};
const NOTE: Page = {
  slug: "notes/kirk-book",
  title: "Kirk, The Cupola Furnace (1884)",
  html: "<p>Kirk's blast figures.</p>",
  headings: [],
  kind: "note"
};
const SOURCES: Page = { slug: "sources", title: "Other sources", html: "<p>Turner.</p>", headings: [], kind: "library" };

const LIBRARY: SectionIndex = {
  section: "library",
  pages: [BOOK, NOTE, SOURCES],
  nav: [
    { title: "Books", children: [{ title: BOOK.title, slug: BOOK.slug, children: [] }] },
    { title: "Notes", children: [{ title: NOTE.title, slug: NOTE.slug, children: [] }] },
    { title: "Other sources", children: [{ title: SOURCES.title, slug: SOURCES.slug, children: [] }] }
  ]
};

function modIndex(key: string): PageIndex {
  return {
    section: "preview",
    key,
    title: key,
    pages: [],
    nav: [],
    tabs: [
      { id: "wiki", title: "Wiki", slug: "", nav: [] }
    ]
  } as unknown as PageIndex;
}

function visitWithMods(path: string, indexes: PageIndex[]) {
  setIndexesForTest(indexes);
  setSectionPagesForTest([LIBRARY]);
  render(<RouterProvider router={createMemoryRouter(appRoutes(), { initialEntries: [path] })} />);
}

function visit(path: string) {
  setIndexesForTest([]);
  setSectionPagesForTest([LIBRARY]);
  render(<RouterProvider router={createMemoryRouter(appRoutes(), { initialEntries: [path] })} />);
}

describe("Library pages", () => {
  // Fails with the Library missing from HEADER_LINKS.
  it("are linked from the header and its menu, current on a Library route", () => {
    visit("/library/notes/kirk-book/");

    const bar = within(screen.getByRole("navigation", { name: "Sections" }));
    expect(bar.getByRole("link", { name: "Library" })).toHaveAttribute("href", "/library/");
    expect(bar.getByRole("link", { name: "Library" })).toHaveClass("active");
    fireEvent.click(screen.getByRole("button", { name: "Menu" }));
    expect(screen.getAllByRole("link", { name: "Library" }).some((link) => link.getAttribute("href") === "/library/")).toBe(true);
  });

  // Fails with a mod's tab row put above a Library page again.
  it("show no mod's tabs on the front page, a note or a book", () => {
    for (const path of ["/library/", "/library/notes/kirk-book/", "/library/cupolafurnace01kirk/"]) {
      visitWithMods(path, [modIndex("iiex")]);

      expect(document.querySelector(".key-tabs")).not.toBeInTheDocument();
      cleanup();
    }
  });
});

describe("Library routes", () => {
  // Fails with the /library/ routes left out of appRoutes (every path is NotFound).
  it("routes a book at /library/<id>/ with the three sidebar groups", () => {
    visit("/library/cupolafurnace01kirk/");

    expect(screen.getByRole("heading", { level: 1, name: "The Cupola Furnace" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "PDF" })).toHaveAttribute("href", "/books/cupolafurnace01kirk.pdf");
    const sidebar = within(screen.getByRole("navigation", { name: "Section pages" }));
    expect(sidebar.getByText("Books", { selector: "summary" })).toBeInTheDocument();
    expect(sidebar.getByText("Notes", { selector: "summary" })).toBeInTheDocument();
    expect(sidebar.getByText("Other sources", { selector: "summary" })).toBeInTheDocument();
    expect(sidebar.getByRole("link", { name: BOOK.title })).toHaveAttribute("href", "/library/cupolafurnace01kirk/");
    expect(sidebar.getByRole("link", { name: NOTE.title })).toHaveAttribute("href", "/library/notes/kirk-book/");
    expect(document.title).toBe("The Cupola Furnace - Library - exmods wiki");
  });

  // Fails with the notes route dropped or its prefix emptied (the slug no longer matches a page).
  it("routes a note at /library/notes/<slug>/", () => {
    visit("/library/notes/kirk-book/");

    expect(screen.getByRole("heading", { level: 1, name: NOTE.title })).toBeInTheDocument();
    expect(screen.getByText("Kirk's blast figures.")).toBeInTheDocument();
  });

  it("routes the other sources at /library/sources/", () => {
    visit("/library/sources/");

    expect(screen.getByRole("heading", { level: 1, name: "Other sources" })).toBeInTheDocument();
  });

  // Fails with LibraryHome left out: /library/ would be a book id with no page.
  it("lists books, notes and other sources at /library/", () => {
    visit("/library/");

    expect(screen.getByRole("heading", { level: 1, name: "Library" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: BOOK.title })).toHaveAttribute("href", "/library/cupolafurnace01kirk/");
    expect(screen.getByRole("link", { name: NOTE.title })).toHaveAttribute("href", "/library/notes/kirk-book/");
  });

  it("answers an unknown book with the not-found page", () => {
    visit("/library/nosuchbook/");

    expect(screen.queryByRole("heading", { level: 1, name: "The Cupola Furnace" })).not.toBeInTheDocument();
    expect(document.title).toMatch(/^Not found/);
  });
});
