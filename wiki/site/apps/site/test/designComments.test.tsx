import { beforeEach, describe, expect, it } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

const iiex: PageIndex = {
  section: "preview",
  key: "iiex",
  title: "iiex",
  nav: [{ title: "Home", slug: "", children: [] }],
  pages: [
    { slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" },
    { slug: "design/machines/coke-oven", title: "Coke oven", html: "<p>design</p>", headings: [], kind: "design" },
    { slug: "Casting", title: "Casting", html: "<p>casting</p>", headings: [], kind: "wiki" }
  ],
  summary: null,
  counts: { pages: 2, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: "/brand/iiex.jpg"
};

const NAME = /Comment or suggest/;

function visit(url: string): void {
  setIndexesForTest([iiex]);
  render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: [url] })} />);
}

describe("the comment link", () => {
  beforeEach(cleanup);

  it("sends a reader of a design page to the Discord thread", () => {
    visit("/preview/iiex/design/machines/coke-oven/");

    expect(screen.getByRole("link", { name: NAME })).toHaveAttribute(
      "href",
      "https://discord.com/channels/302152934249070593/1514596011081994331"
    );
  });

  it("is not on a wiki page", () => {
    visit("/preview/iiex/Casting/");

    expect(screen.getByRole("heading", { level: 1, name: "Casting" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: NAME })).toBeNull();
  });
});
