import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

function indexWith(section: PageIndex["section"], key: string, counts: PageIndex["counts"]): PageIndex {
  return { section, key, title: key, pages: [], nav: [], summary: null, counts, logo: null };
}

describe("Landing", () => {
  // Fails if a band is not a link to its section, a band's tiles are not the keys of the section,
  // or the framework's own key shows under Current mods as well as For modders.
  it("lists the keys of each section in its band, linked to their homes, with the framework under For modders only", () => {
    const home = { slug: "Home", title: "Home", html: "", headings: [], kind: "wiki" as const };
    setIndexesForTest([
      { ...indexWith("modders", "0.9", { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 }), title: "Expanded Library" },
      { ...indexWith("current", "smex", { pages: 1, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 }), title: "Steelmaking", pages: [home], summary: "Smelts ore." },
      { ...indexWith("current", "exlib", { pages: 1, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 }), title: "Framework", pages: [home] },
      { ...indexWith("preview", "siex", { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 }), title: "Steel Industry" }
    ]);
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    render(<RouterProvider router={router} />);

    const main = within(screen.getByRole("main"));
    expect(main.getByRole("link", { name: "For modders" })).toHaveAttribute("href", "/modders/");
    expect(main.getByRole("link", { name: "Current mods" })).toHaveAttribute("href", "/current/");
    expect(main.getByRole("link", { name: "Coming next" })).toHaveAttribute("href", "/preview/");
    expect(document.title).toBe("exmods wiki");
    const smex = main.getByRole("link", { name: /Steelmaking/ });
    expect(smex).toHaveAttribute("href", "/current/smex/");
    expect(smex).toHaveTextContent("Older mod");
    expect(smex).toHaveTextContent("Smelts ore.");
    expect(main.queryByRole("link", { name: /Framework/ })).not.toBeInTheDocument();
    expect(main.getByText("Steel Industry")).toBeInTheDocument();
    expect(main.getByRole("link", { name: /Expanded Library/ })).toHaveAttribute("href", "/modders/");
  });

  // Fails if an older mod's tile does not name its successor and lead to it, if another tile does, or if the
  // released mod's tile keeps its home's first sentence.
  it("marks each older mod with its successor and states what Iron Industry does", () => {
    const home = { slug: "Home", title: "Home", html: "", headings: [], kind: "wiki" as const };
    const counts = { pages: 1, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 };
    setIndexesForTest(
      ["iiex", "smex", "ppex"].map((key) => ({ ...indexWith("current", key, counts), pages: [home], summary: "Iron and coal." }))
    );
    const tiles = () =>
      [...document.querySelectorAll(".successor")].map((line) => [
        line.parentElement?.querySelector("a, .mod")?.getAttribute("href"),
        line.textContent,
        line.querySelector("a")?.getAttribute("href")
      ]);
    const expected = [
      ["/current/smex/", "Successor: Steel Industry Expanded", "/preview/planned/siex/"],
      ["/current/ppex/", "Successor: Iron Industry Expanded", "/current/iiex/"]
    ];

    for (const path of ["/", "/current/"]) {
      const view = render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: [path] })} />);
      expect(tiles()).toEqual(expected);
      const main = screen.getByRole("main");
      const tile = main.querySelector('.mods > div > a[href="/current/iiex/"], .section-card > a[href="/current/iiex/"]');
      expect(tile).toHaveTextContent("from ore to wrought iron");
      expect(tile).not.toHaveTextContent("Iron and coal.");
      view.unmount();
    }
  });

  // Fails if the door's field does not open the header's search, or the kinds are not the start mod's tabs in order.
  it("opens the header's search from the second door and lists the start mod's kinds", () => {
    const leaf = (title: string, slug: string) => ({ title, slug, children: [] });
    setIndexesForTest([
      {
        ...indexWith("current", "iiex", { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 }),
        tabs: [
          { id: "guide", title: "Guide", slug: "Roadmap", nav: [leaf("Roadmap", "Roadmap")] },
          { id: "machines", title: "Machines and furnaces", slug: "machines/cupola", nav: [leaf("Cupola", "machines/cupola")] },
          { id: "parts", title: "Parts", slug: "parts/gear", nav: [leaf("Gear", "parts/gear")] },
          { id: "design", title: "Design", slug: "design/pig", nav: [leaf("Pig", "design/pig")] }
        ]
      }
    ]);
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    render(<RouterProvider router={router} />);

    const main = within(screen.getByRole("main"));
    const doors = Array.from(document.querySelectorAll(".door"));
    const second = within(doors[1] as HTMLElement);
    expect(second.getAllByRole("link").map((link) => [link.textContent, link.getAttribute("href")])).toEqual([
      ["Machines and furnaces", "/current/iiex/machines/"],
      ["Parts", "/current/iiex/parts/"]
    ]);
    expect(main.getByRole("link", { name: /^Design/ })).toHaveAttribute("href", "/current/iiex/design/pig/");
    expect(document.querySelector(".site-search")).not.toHaveClass("open");
    fireEvent.click(main.getByRole("button", { name: "Search the wiki" }));
    expect(document.querySelector(".site-search")).toHaveClass("open");
  });

  it("shows the mascot whole in the hero and leads each door to the mod's home", () => {
    setIndexesForTest([
      indexWith("current", "iiex", { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 })
    ]);
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    render(<RouterProvider router={router} />);

    const main = within(screen.getByRole("main"));
    expect(main.getByRole("img", { name: /mascot/i })).toHaveAttribute("src", "/brand/mascot.webp");
    expect(main.getByRole("link", { name: "Open the mod's guide" })).toHaveAttribute("href", "/current/iiex/");
    expect(main.getByRole("link", { name: "Browse by kind" })).toHaveAttribute("href", "/current/iiex/");
    expect(main.getByRole("link", { name: /^Library/ })).toHaveAttribute("href", "/library/");
  });

  it("offers no start link while no section holds the mod", () => {
    setIndexesForTest([
      indexWith("modders", "0.9", { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 })
    ]);
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    render(<RouterProvider router={router} />);

    expect(screen.queryByRole("link", { name: "Open the mod's guide" })).not.toBeInTheDocument();
  });

  // Fails if the first door does not link the start mod's Roadmap page, or links one the mod lacks.
  it("links the start mod's Roadmap from the first door only when the mod has the page", () => {
    const roadmap = { slug: "Roadmap", title: "Roadmap", html: "", headings: [], kind: "wiki" as const };
    const counts = { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 };
    setIndexesForTest([{ ...indexWith("current", "iiex", counts), pages: [roadmap] }]);
    const first = () => within(document.querySelector(".door.first") as HTMLElement);
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    const view = render(<RouterProvider router={router} />);
    expect(first().getByRole("link", { name: "What each release brings" })).toHaveAttribute(
      "href",
      "/current/iiex/Roadmap/"
    );
    view.unmount();

    setIndexesForTest([indexWith("current", "iiex", counts)]);
    render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/"] })} />);
    expect(first().queryByRole("link", { name: "What each release brings" })).not.toBeInTheDocument();
  });
});
