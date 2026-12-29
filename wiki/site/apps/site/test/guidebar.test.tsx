import { afterEach, describe, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { NavNode, Page, PageIndex } from "@exwiki/content";
import { appRoutes } from "../src/App.js";
import { setIndexesForTest, setSectionPagesForTest } from "../src/content.js";

const names = ["start", "ledger", "furnace", "cupola", "lathe"];
const titles = ["Start", "The Ledger", "The Furnace", "The Cupola", "The Lathe"];
const leaf = (title: string, slug: string): NavNode => ({ title, slug, children: [] });
const guidePage = (name: string, at: number): Page => ({
  slug: `guide/${name}`,
  title: titles[at] ?? name,
  html: `<p>${name} text</p>`,
  headings: [],
  kind: "guide",
  picture: `/images/${name}.webp`
});

// Three goals in the guide's order; the middle one holds a single step.
const index: PageIndex = {
  section: "current",
  key: "iiex",
  title: "Iron Industry Expanded",
  nav: [],
  tabs: [{ id: "guide", title: "Guide", slug: "guide/start", nav: names.map((name, at) => leaf(titles[at] ?? name, `guide/${name}`)) }],
  pages: names.map(guidePage),
  guide: [
    { title: "Start here", slugs: ["guide/start", "guide/ledger"] },
    { title: "Liquid iron", slugs: ["guide/furnace"] },
    { title: "The machine shop", slugs: ["guide/cupola", "guide/lathe"] }
  ],
  summary: null,
  counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: null
};

function open(path: string): void {
  setIndexesForTest([index]);
  setSectionPagesForTest([]);
  render(<RouterProvider router={createMemoryRouter(appRoutes(), { initialEntries: [path] })} />);
}

// Node's Request refuses jsdom's AbortSignal, which a router navigation hands it.
class SignalRequest {
  readonly url: string;
  readonly signal: AbortSignal | undefined;
  readonly method = "GET";
  readonly headers = new Headers();

  constructor(url: string | URL, init?: { signal?: AbortSignal }) {
    this.url = String(url);
    this.signal = init?.signal;
  }
}

const bar = (): HTMLElement => document.querySelector(".guide-bar") as HTMLElement;

afterEach(cleanup);

describe("The mod's home guide grid", () => {
  // Fails if a step is dropped or doubled, the steps leave the guide's order, or a goal with one step loses its group.
  it("shows every step once in the guide's order, under its goal", () => {
    open("/current/iiex/");

    const grid = document.querySelector(".home-guide .guide-grid") as HTMLElement;
    expect(within(grid).getAllByRole("link").map((link) => link.textContent)).toEqual(
      titles.map((title, at) => `${at + 1}. ${title}`)
    );
    expect(Array.from(grid.querySelectorAll(".guide-stage")).map((group) => [group.querySelector("h3")?.textContent, group.querySelectorAll("a").length])).toEqual([
      ["Start here", 2],
      ["Liquid iron", 1],
      ["The machine shop", 2]
    ]);
  });
});

describe("The guide page's bar", () => {
  // Fails if the strip of steps comes back above the text, the bar is missing, or the grid is open before it is asked for.
  it("shows one bar, no strip and no open grid", () => {
    open("/current/iiex/guide/ledger/");

    expect(document.querySelector("nav.strip")).toBeNull();
    expect(document.querySelectorAll(".guide-bar")).toHaveLength(1);
    expect(bar().querySelector(".guide-grid")).toBeNull();
    expect(within(bar()).getByRole("button", { name: "All steps" })).toHaveAttribute("aria-expanded", "false");
  });

  // Fails if the step number or title is wrong, or the previous and next links point at the wrong step.
  it("names the step and links the steps either side", () => {
    open("/current/iiex/guide/furnace/");

    expect(bar()).toHaveTextContent("Step 3 of 5: The Furnace");
    expect(within(bar()).getByRole("link", { name: "Previous step: The Ledger" })).toHaveAttribute("href", "/current/iiex/guide/ledger/");
    expect(within(bar()).getByRole("link", { name: "Next step: The Cupola" })).toHaveAttribute("href", "/current/iiex/guide/cupola/");
  });

  // Fails if the first step links to a step before it or loses its next link.
  it("gives the first step a next link only", () => {
    open("/current/iiex/guide/start/");

    expect(bar()).toHaveTextContent("Step 1 of 5: Start");
    expect(within(bar()).queryByRole("link", { name: /^Previous step/ })).toBeNull();
    expect(within(bar()).getByRole("link", { name: "Next step: The Ledger" })).toBeInTheDocument();
  });

  // Fails if the last step links past the end or loses its previous link.
  it("gives the last step a previous link only", () => {
    open("/current/iiex/guide/lathe/");

    expect(bar()).toHaveTextContent("Step 5 of 5: The Lathe");
    expect(within(bar()).queryByRole("link", { name: /^Next step/ })).toBeNull();
    expect(within(bar()).getByRole("link", { name: "Previous step: The Cupola" })).toBeInTheDocument();
  });

  // Fails if the button does not open the same grid as the home, or the page does not close it on Escape.
  it("opens the grid from the button and closes it on Escape", () => {
    open("/current/iiex/guide/ledger/");
    const button = within(bar()).getByRole("button", { name: "All steps" });

    fireEvent.click(button);
    expect(button).toHaveAttribute("aria-expanded", "true");
    const grid = bar().querySelector(".guide-grid") as HTMLElement;
    expect(within(grid).getAllByRole("link")).toHaveLength(5);

    fireEvent.keyDown(document, { key: "Escape" });
    expect(bar().querySelector(".guide-grid")).toBeNull();
    expect(button).toHaveAttribute("aria-expanded", "false");
    expect(button).toHaveFocus();
  });

  // Fails if choosing a step leaves the grid open over the next page.
  it("closes the grid when a step is chosen", async () => {
    const NativeRequest = globalThis.Request;
    globalThis.Request = SignalRequest as unknown as typeof Request;
    try {
      open("/current/iiex/guide/ledger/");
      fireEvent.click(within(bar()).getByRole("button", { name: "All steps" }));

      fireEvent.click(within(bar().querySelector(".guide-grid") as HTMLElement).getByRole("link", { name: "4. The Cupola" }));

      expect(await screen.findByRole("heading", { level: 1, name: "The Cupola" })).toBeInTheDocument();
      expect(bar().querySelector(".guide-grid")).toBeNull();
    } finally {
      globalThis.Request = NativeRequest;
    }
  });
});
