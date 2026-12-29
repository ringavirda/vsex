import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { Page, PageIndex } from "@exwiki/content";
import { appRoutes, routes } from "../src/App.js";
import { setIndexesForTest, setSectionPagesForTest } from "../src/content.js";

const HOME_PAGE: Page = { slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" };

// The index build.ts writes for a source with a Home page. `title` defaults
// to the key, the fallback for a source with no Home page; a test overrides
// it with the human name that page's heading gives.
function indexWithHome(
  section: PageIndex["section"],
  key: string,
  extra: Partial<PageIndex> = {}
): PageIndex {
  return {
    section,
    key,
    title: key,
    pages: [HOME_PAGE],
    nav: [],
    summary: null,
    counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
    logo: null,
    ...extra
  };
}

function emptyIndex(section: PageIndex["section"], key: string): PageIndex {
  return { section, key, title: key, pages: [], nav: [], summary: null, counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 }, logo: null };
}

describe("SectionHome", () => {
  it("renders one card per key with its name, id, summary and counts", () => {
    setIndexesForTest([
      indexWithHome("current", "smex", {
        title: "Steelmaking Expanded",
        summary: "Smelts ore into ingots.",
        counts: { pages: 1, mechanics: 2, structures: 4, megablocks: 0, blocks: 21, items: 1 }
      }),
      indexWithHome("current", "ppex")
    ]);
    const router = createMemoryRouter(routes, { initialEntries: ["/current/"] });
    render(<RouterProvider router={router} />);

    const smexCard = screen.getByRole("link", { name: "Steelmaking Expanded" });
    expect(smexCard).toHaveAttribute("href", "/current/smex/");
    expect(smexCard).toHaveTextContent("Steelmaking Expanded");
    expect(smexCard).toHaveTextContent("smex");
    expect(smexCard).toHaveTextContent("Smelts ore into ingots.");
    expect(smexCard).toHaveTextContent("2 mechanics, 4 structures, 21 blocks, 1 item, 1 page");

    expect(screen.getByRole("link", { name: "ppex" })).toBeInTheDocument();
    expect(document.title).toBe("Current mods - exmods wiki");
  });

  it("notes that preview mods are in development", () => {
    setIndexesForTest([indexWithHome("preview", "iiex")]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("link", { name: "iiex" })).toBeInTheDocument();
    expect(screen.getByText(/in development/i)).toBeInTheDocument();
  });

  it("lists the modders versions with 0.9 first", () => {
    setIndexesForTest([indexWithHome("modders", "0.7"), indexWithHome("modders", "0.9")]);
    const router = createMemoryRouter(routes, { initialEntries: ["/modders/"] });
    render(<RouterProvider router={router} />);

    const links = screen.getAllByRole("link").map((link) => link.getAttribute("href"));
    expect(links.indexOf("/modders/0.9/")).toBeLessThan(links.indexOf("/modders/0.7/"));
  });

  it("does not link a card whose index has no Home page", () => {
    setIndexesForTest([emptyIndex("current", "exlib")]);
    const router = createMemoryRouter(routes, { initialEntries: ["/current/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getAllByText("exlib").length).toBeGreaterThan(0);
    expect(screen.queryByRole("link", { name: "exlib" })).not.toBeInTheDocument();
  });
});

const NOTES_PAGE: Page = {
  slug: "Recent-changes",
  title: "Recent changes",
  html: '<p>What plays differently.</p><h2 id="older">Older</h2>',
  headings: [{ id: "older", text: "Older", depth: 2 }],
  kind: "wiki",
  source: "exmods-legacy/wiki/Recent-changes.md"
};

describe("section pages", () => {
  // Fails with the section page list removed from SectionHome, and with it
  // moved below the key cards.
  it("are listed on the section home above the key cards", () => {
    setIndexesForTest([indexWithHome("current", "smex")]);
    setSectionPagesForTest([{ section: "current", pages: [NOTES_PAGE] }]);
    const router = createMemoryRouter(appRoutes(), { initialEntries: ["/current/"] });
    render(<RouterProvider router={router} />);

    const pageLink = screen.getByRole("link", { name: "Recent changes" });
    expect(pageLink).toHaveAttribute("href", "/current/Recent-changes/");
    const card = screen.getByRole("link", { name: "smex" });
    expect(pageLink.compareDocumentPosition(card) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  // Fails with the section routes left out of appRoutes (the path falls to
  // KeyHome, which finds no key of that name).
  it("are routed at /<section>/<slug>/ ahead of a key's home", () => {
    setIndexesForTest([indexWithHome("current", "smex", { title: "Steelmaking Expanded" })]);
    setSectionPagesForTest([{ section: "current", pages: [NOTES_PAGE] }]);
    const router = createMemoryRouter(appRoutes(), { initialEntries: ["/current/Recent-changes/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("heading", { level: 1, name: "Recent changes" })).toBeInTheDocument();
    expect(screen.getByText("What plays differently.")).toBeInTheDocument();
    const crumbs = within(screen.getByRole("navigation", { name: "Breadcrumb" }));
    expect(crumbs.getByRole("link", { name: "Current mods" })).toHaveAttribute("href", "/current/");
    expect(screen.getByRole("link", { name: "Steelmaking Expanded" })).toHaveAttribute("href", "/current/smex/");
    expect(document.title).toBe("Recent changes - Current mods - exmods wiki");
  });
});
