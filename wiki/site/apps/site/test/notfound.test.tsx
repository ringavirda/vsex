import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

describe("NotFound", () => {
  it("renders the not-found page with a link home for an unknown route", () => {
    setIndexesForTest([]);
    const router = createMemoryRouter(routes, { initialEntries: ["/nope/for/sure/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("heading", { name: "Page not found" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /front page/ })).toHaveAttribute("href", "/");
    expect(document.title).toBe("Not found - exmods wiki");
  });

  // Fails if the page loses its search field, or lists a key without a home, or misses a mod's home.
  it("offers the search and every mod's home", () => {
    const home = { slug: "Home", title: "Home", html: "", headings: [], kind: "wiki" as const };
    const mod = (section: PageIndex["section"], key: string, pages: PageIndex["pages"]): PageIndex => ({
      section,
      key,
      title: `Mod ${section} ${key}`,
      pages,
      nav: [],
      summary: null,
      counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
      logo: null
    });
    setIndexesForTest([
      mod("modders", "0.9", [home]),
      mod("current", "iiex", [home]),
      mod("current", "exlib", []),
      mod("preview", "iiex", [home])
    ]);
    render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/nope/for/sure/"] })} />);

    const main = within(screen.getByRole("main"));
    expect(main.getByRole("searchbox", { name: "Search the wiki" })).toBeInTheDocument();
    expect(main.getAllByRole("link").map((link) => link.getAttribute("href"))).toEqual([
      "/modders/0.9/",
      "/current/iiex/",
      "/preview/iiex/",
      "/"
    ]);
  });
});
