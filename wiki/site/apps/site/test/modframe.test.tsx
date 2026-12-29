import { afterEach, describe, expect, it } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { NavNode, Page, PageIndex } from "@exwiki/content";
import { appRoutes } from "../src/App.js";
import { setIndexesForTest, setSectionPagesForTest } from "../src/content.js";

const leaf = (title: string, slug: string): NavNode => ({ title, slug, children: [] });

const page = (slug: string, title: string, kind: Page["kind"], picture?: string): Page => ({
  slug,
  title,
  html: `<p>${title}</p>`,
  headings: [],
  kind,
  ...(picture !== undefined ? { picture } : {})
});

const guideNav = [leaf("Iron Industry Expanded", "guide/ironworking"), leaf("The Cupola", "guide/cupola"), leaf("Roadmap", "Roadmap")];
const machineNav: NavNode[] = [
  { title: "Furnaces", children: [leaf("Cupola", "machines/cupola"), leaf("Puddling furnace", "machines/puddlingfurnace")] },
  { title: "Machine tools", children: [leaf("Lathe", "machines/lathe")] }
];
const stationNav: NavNode[] = [{ title: "Benches", children: [leaf("Vice bench", "stations/workbench")] }];
const partNav: NavNode[] = [
  { title: "Shafts and gears", children: [leaf("Shaft", "parts/shaft"), leaf("Gear", "parts/gear"), leaf("Bevel", "parts/bevel")] },
  { title: "Hand tools", children: [leaf("Tongs", "parts/tongs")] }
];

const iiex: PageIndex = {
  section: "current",
  key: "iiex",
  title: "Iron Industry Expanded",
  nav: [],
  tabs: [
    { id: "guide", title: "Guide", slug: "guide/ironworking", nav: guideNav },
    { id: "machines", title: "Machines and furnaces", slug: "machines/cupola", nav: machineNav },
    { id: "stations", title: "Stations", slug: "stations/workbench", nav: stationNav },
    { id: "parts", title: "Parts", slug: "parts/shaft", nav: partNav },
    { id: "design", title: "Design", slug: "design/pig", nav: [leaf("Pig", "design/pig")] }
  ],
  pages: [
    page("guide/ironworking", "Iron Industry Expanded", "guide", "/images/workbench.webp"),
    page("guide/cupola", "The Cupola", "guide", "/images/cupola.webp"),
    page("Roadmap", "Roadmap", "wiki"),
    page("machines/cupola", "Cupola", "machine", "/images/cupola.webp"),
    page("machines/puddlingfurnace", "Puddling furnace", "machine"),
    page("machines/lathe", "Lathe", "machine", "/images/lathe.webp"),
    page("stations/workbench", "Vice bench", "station", "/images/workbench.webp"),
    page("parts/shaft", "Shaft", "part"),
    page("parts/gear", "Gear", "part", "/renders/gear.webp"),
    page("parts/bevel", "Bevel", "part"),
    page("parts/tongs", "Tongs", "part", "/renders/tongs.webp"),
    page("design/pig", "Pig", "design")
  ],
  summary: null,
  counts: { pages: 1, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0, machines: 3, stations: 1, parts: 4 },
  logo: "/brand/current-iiex.jpg",
  books: ["kirk"],
  releases: [
    { id: "alpha", title: "Alpha", line: "The iron works." },
    { id: "beta", title: "Beta", line: "Feature complete." }
  ]
};

const book = (slug: string, title: string): Page => ({ ...page(slug, title, "book"), html: `<p>${title} text</p>` });

function open(path: string): void {
  setIndexesForTest([iiex]);
  setSectionPagesForTest([
    { section: "library", pages: [book("kirk", "The Cupola Furnace"), book("overman", "Overman on Iron")] }
  ]);
  render(<RouterProvider router={createMemoryRouter(appRoutes(), { initialEntries: [path] })} />);
}

const tabs = (): HTMLElement => document.querySelector("nav.key-tabs") as HTMLElement;
const sidebar = (): HTMLElement => screen.getByRole("navigation", { name: "Wiki pages" });

afterEach(cleanup);

describe("One frame for a mod", () => {
  // Fails if the tab bar does not start with the emblem and name, or the first tab is not the home.
  it("starts the tab bar with the emblem and name, a tab to the home", () => {
    open("/current/iiex/parts/shaft/");

    const first = within(tabs()).getAllByRole("link")[0] as HTMLElement;
    expect(first).toHaveTextContent("Iron Industry Expanded");
    expect(first).toHaveAttribute("href", "/current/iiex/");
    expect(first.querySelector("img")).toHaveAttribute("src", "/brand/current-iiex.jpg");
    expect(first).not.toHaveAttribute("aria-current");
  });

  // Fails if the home tab is not the current one at the home, or stays current on another page.
  it("marks the home tab current on the home only", () => {
    open("/current/iiex/");

    expect(tabs().querySelectorAll("[aria-current]")).toHaveLength(1);
    expect(within(tabs()).getByRole("link", { name: "Iron Industry Expanded" })).toHaveAttribute("aria-current", "page");
  });

  // Fails if the sidebar does not open with the home, on a page and on the home.
  it("opens the sidebar with the home", () => {
    open("/current/iiex/parts/gear/");

    const first = sidebar().firstElementChild as HTMLElement;
    expect(first).toHaveTextContent("Iron Industry Expanded");
    expect(first).toHaveAttribute("href", "/current/iiex/");
  });

  // Fails if the Library tab still leaves for the shared library.
  it("opens the Library tab inside the mod", () => {
    open("/current/iiex/parts/gear/");

    expect(within(tabs()).getByRole("link", { name: "Library" })).toHaveAttribute("href", "/current/iiex/library/");
  });

  // Fails if the in-mod library drops the cited books, lists one that is not cited, or loses the link to all books.
  it("shows the cited books and a link to all of them, under the mod's tabs", () => {
    open("/current/iiex/library/");

    const main = document.querySelector(".mod-library") as HTMLElement;
    expect(within(main).getAllByRole("listitem").map((item) => item.textContent)).toEqual(["The Cupola Furnace"]);
    expect(within(main).getByRole("link", { name: "The Cupola Furnace" })).toHaveAttribute(
      "href",
      "/current/iiex/library/kirk/"
    );
    expect(within(main).getByRole("link", { name: "All books in the Library" })).toHaveAttribute("href", "/library/");
    expect(within(tabs()).getByRole("link", { name: "Library" })).toHaveAttribute("aria-current", "page");
    expect(within(tabs()).getByRole("link", { name: "Iron Industry Expanded" })).toHaveAttribute("href", "/current/iiex/");
    expect(sidebar().firstElementChild).toHaveAttribute("href", "/current/iiex/");
  });

  // Fails if a cited book opens outside the frame.
  it("shows a book inside the frame", () => {
    open("/current/iiex/library/kirk/");

    expect(screen.getByText("The Cupola Furnace text")).toBeInTheDocument();
    expect(tabs()).toBeInTheDocument();
    expect(within(tabs()).getByRole("link", { name: "Library" })).toHaveAttribute("aria-current", "page");
  });

  // Fails if a path of the library under the mod answers for a book the library has not.
  it("answers not found for a book the library lacks", () => {
    open("/current/iiex/library/nobody/");

    expect(screen.getByText("Page not found")).toBeInTheDocument();
  });

  // Fails if the shared library takes a mod's tabs.
  it("leaves the shared library without a mod's tabs", () => {
    open("/library/");

    expect(document.querySelector("nav.key-tabs")).toBeNull();
  });
});

describe("The mod's home as a picture map", () => {
  // Fails if the guide does not come first, loses a page of the guide, takes a page that is no guide page, or a key with no goals shows none.
  it("opens with the guide's pages as a picture grid, in order, with their pictures", () => {
    open("/current/iiex/");

    const home = document.querySelector(".home-map") as HTMLElement;
    expect(home.firstElementChild).toHaveClass("home-guide");
    const grid = within(home.querySelector(".guide-grid") as HTMLElement);
    expect(grid.getAllByRole("link").map((link) => link.textContent)).toEqual([
      "1. Iron Industry Expanded",
      "2. The Cupola"
    ]);
    expect(grid.getAllByRole("link")[1]?.querySelector("img")).toHaveAttribute("src", "/images/cupola.webp");
    expect(home.querySelector(".guide-grid h3")).toBeNull();
  });

  // Fails if the release line is left out, or a release does not lead to its place on the Roadmap.
  it("shows the release line, each release leading into the Roadmap", () => {
    open("/current/iiex/");

    const releases = within(document.querySelector(".home-releases") as HTMLElement);
    expect(releases.getByRole("link", { name: "Beta" })).toHaveAttribute("href", "/current/iiex/Roadmap/#release-beta");
    expect(releases.getByText("Feature complete.")).toBeInTheDocument();
  });

  // Fails if the machines are tiles of pages rather than one tile a group with its count, or a tile loses its name, count or picture.
  it("shows one tile a group for the machines, with the count, opening the index page", () => {
    open("/current/iiex/");

    const machines = within(document.querySelectorAll(".home-kind")[0] as HTMLElement);
    const tiles = machines.getAllByRole("link").filter((link) => link.classList.contains("tile"));
    expect(tiles.map((tile) => tile.textContent)).toEqual(["Furnaces2 pages", "Machine tools1 page"]);
    expect(tiles[0]).toHaveAttribute("href", "/current/iiex/machines/#group-furnaces");
    expect(tiles[0]?.querySelector("img")).toHaveAttribute("src", "/images/cupola.webp");
    expect(machines.queryByRole("link", { name: "Cupola" })).toBeNull();
  });

  // Fails if any kind on the home lists pages as tiles instead of groups: every tile of a kind opens a group anchor of its index.
  it("lists groups and no page under any kind", () => {
    open("/current/iiex/");

    const tiles = Array.from(document.querySelectorAll(".home-kind .tile"));
    expect(tiles).toHaveLength(2 + 1 + 2 + 0);
    for (const tile of tiles) expect(tile.getAttribute("href")).toMatch(/^\/current\/iiex\/(machines|stations|parts|materials)\/#group-/);
    expect(document.querySelector(".tile-group")).toBeNull();
  });

  // Fails if parts are tiles of pages rather than one tile a group with its count, or the tile opens anything but the kind's index at its group.
  it("shows one tile a group for the parts, with the count, opening the index page", () => {
    open("/current/iiex/");

    const parts = within(document.querySelectorAll(".home-kind")[2] as HTMLElement);
    const tiles = parts.getAllByRole("link").filter((link) => link.classList.contains("tile"));
    expect(tiles.map((tile) => tile.textContent)).toEqual(["Shafts and gears3 pages", "Hand tools1 page"]);
    expect(tiles[0]).toHaveAttribute("href", "/current/iiex/parts/#group-shafts-and-gears");
    expect(tiles[0]?.querySelector("img")).toHaveAttribute("src", "/renders/gear.webp");
    expect(parts.queryByRole("link", { name: "Shaft" })).toBeNull();
  });

  // Fails if the home lists its pages as text.
  it("lists no page as text", () => {
    open("/current/iiex/");

    expect(document.querySelector(".key-home ul, .key-home dl")).toBeNull();
  });
});

describe("A kind's index page", () => {
  // Fails if the index lacks a group, a page of one, or the anchor the home's tile opens at.
  it("shows every page of the kind as a tile under its group, in the mod's frame", () => {
    open("/current/iiex/parts/");

    const groups = Array.from(document.querySelectorAll(".kind-index .tile-group"));
    expect(groups.map((group) => group.querySelector("h3")?.id)).toEqual(["group-shafts-and-gears", "group-hand-tools"]);
    expect(within(groups[0] as HTMLElement).getAllByRole("link").map((link) => link.textContent)).toEqual([
      "Shaft",
      "Gear",
      "Bevel"
    ]);
    expect(within(tabs()).getByRole("link", { name: "Parts" })).toHaveAttribute("aria-current", "page");
    expect(sidebar().firstElementChild).toHaveAttribute("href", "/current/iiex/");
  });

  // Fails if a kind the mod has no pages of still answers.
  it("answers not found for a kind with no tab", () => {
    open("/current/iiex/materials/");

    expect(screen.getByText("Page not found")).toBeInTheDocument();
  });
});
