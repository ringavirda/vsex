import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

const currentSmex: PageIndex = {
  section: "current",
  key: "smex",
  title: "smex",
  nav: [
    {
      title: "Start",
      children: [
        { title: "Home", slug: "Home", children: [] },
        { title: "Casting", slug: "Casting", children: [] }
      ]
    },
    {
      title: "Structures",
      children: [{ title: "Bessemer converter", slug: "structures/control", children: [] }]
    }
  ],
  pages: [
    { slug: "Home", title: "Home", html: "<p>Smelts ore into ingots.</p>", headings: [], kind: "wiki" },
    { slug: "Casting", title: "Casting", html: "<p>casting</p>", headings: [], kind: "wiki" },
    {
      slug: "structures/control",
      title: "Bessemer converter",
      html: "<p>steel</p>",
      headings: [],
      kind: "structure"
    }
  ],
  summary: "Smelts ore into ingots.",
  counts: { pages: 2, mechanics: 0, structures: 1, megablocks: 0, blocks: 0, items: 0 },
  logo: null
};

describe("KeyHome", () => {
  it("renders the mod's Home content and the sidebar, and generates no lists of its own", () => {
    setIndexesForTest([currentSmex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/current/smex/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getByText("Smelts ore into ingots.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Pages" })).not.toBeInTheDocument();
    // The pages are reached through the sidebar, not through a second list.
    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(within(sidebar).getByRole("link", { name: "Casting" })).toHaveAttribute(
      "href",
      "/current/smex/Casting/"
    );
    expect(screen.getAllByRole("link", { name: "Casting" })).toHaveLength(1);
    expect(document.title).toBe("Home - smex - exmods wiki");
  });

  // Fails if a key without kind tabs gets a picture map of its own.
  it("adds no picture map to a key without kind tabs", () => {
    setIndexesForTest([currentSmex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/current/smex/"] });
    render(<RouterProvider router={router} />);

    expect(document.querySelector(".home-map")).toBeNull();
  });

  // Fails if an unreleased mod is not marked so, or a released one still is or does not link its download.
  it("states the release under the title, and the download in its place once there is one", () => {
    const status = { version: "0.7.0", game: "1.22.0", needs: [{ mod: "exlib", version: "0.8.4" }], download: null };
    const facts = "Version 0.7.0. Needs Vintage Story 1.22.0 and exlib 0.8.4.";
    const show = (download: string | null) => {
      setIndexesForTest([{ ...currentSmex, status: { ...status, download } }]);
      return render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/current/smex/"] })} />);
    };
    const line = () => document.querySelector(".key-status") as HTMLElement;

    const view = show(null);
    expect(line().textContent).toBe(`Alpha, in testing, not released yet. ${facts}`);
    expect(line().querySelector("a")).toBeNull();
    view.unmount();

    show("https://example.org/iiex");
    expect(line().textContent).toBe(`Download ${facts}`);
    expect(within(line()).getByRole("link", { name: "Download" })).toHaveAttribute("href", "https://example.org/iiex");
  });

  // Fails if a current mod's home stops showing the warning, or a coming one shows it.
  it("warns of the game version on a current mod's home alone", () => {
    const show = (section: "current" | "preview") => {
      setIndexesForTest([{ ...currentSmex, section }]);
      return render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: [`/${section}/smex/`] })} />);
    };
    const view = show("current");
    expect(document.querySelector(".notice")?.textContent).toContain("Vintage Story 1.23");
    view.unmount();
    show("preview");
    expect(document.querySelector(".key-home")).not.toBeNull();
    expect(document.querySelector(".notice")).toBeNull();
  });

  // Fails if the line under the title does not lead to the Roadmap page, or shows on a key without one.
  it("links the Roadmap page under the title when the key has it", () => {
    const roadmap = { slug: "Roadmap", title: "Roadmap", html: "<p>stages</p>", headings: [], kind: "wiki" as const };
    setIndexesForTest([{ ...currentSmex, pages: [...currentSmex.pages, roadmap] }]);
    const view = render(
      <RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/current/smex/"] })} />
    );
    expect(
      within(document.querySelector(".key-roadmap") as HTMLElement).getByRole("link", {
        name: "What each release brings"
      })
    ).toHaveAttribute("href", "/current/smex/Roadmap/");
    view.unmount();

    setIndexesForTest([currentSmex]);
    render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/current/smex/"] })} />);
    expect(document.querySelector(".key-roadmap")).toBeNull();
  });

  // Fails if a mod's home does not lead to its page for server owners, or shows the line without one.
  it("links the server settings under the title when the key has them", () => {
    const settings = { slug: "mechanics/server-settings", title: "Settings", html: "<p>values</p>", headings: [], kind: "wiki" as const };
    const show = (pages: PageIndex["pages"]) => {
      setIndexesForTest([{ ...currentSmex, pages }]);
      return render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/current/smex/"] })} />);
    };
    const view = show([...currentSmex.pages, settings]);
    const line = document.querySelector(".key-server") as HTMLElement;
    expect(within(line).getByRole("link", { name: "Settings for server owners" })).toHaveAttribute(
      "href",
      "/current/smex/mechanics/server-settings/"
    );
    view.unmount();

    show(currentSmex.pages);
    expect(document.querySelector(".key-server")).toBeNull();
  });
});
