import { afterAll, beforeAll, beforeEach, describe, expect, it } from "vitest";
import { act, cleanup, render, screen } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { Page, PageIndex } from "@exwiki/content";
import { appRoutes } from "../src/App.js";
import { setIndexesForTest, setTextsForTest } from "../src/content.js";

// A fixture page carries no html, as in the written index.
function bare(slug: string, title: string): Page {
  return { slug, title, headings: [], kind: "wiki" } as unknown as Page;
}

const modders09: PageIndex = {
  section: "modders",
  key: "0.9",
  title: "0.9",
  nav: [
    { title: "Home", slug: "", children: [] },
    { title: "One", slug: "One", children: [] },
    { title: "Two", slug: "Two", children: [] }
  ],
  pages: [bare("Home", "Home"), bare("One", "One"), bare("Two", "Two")],
  summary: null,
  counts: { pages: 3, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: "/brand/modders-0.9.jpg"
};

// Node's Request refuses jsdom's AbortSignal, which a router with loaders hands it.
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

const path = (slug: string) => `./content/modders/0.9/text/${slug}.html`;

function deferred(): { promise: Promise<string>; resolve: (text: string) => void; reject: (error: Error) => void } {
  let resolve: (text: string) => void = () => undefined;
  let reject: (error: Error) => void = () => undefined;
  const promise = new Promise<string>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

describe("page text loaded on demand", () => {
  const NativeRequest = globalThis.Request;
  beforeAll(() => {
    globalThis.Request = SignalRequest as unknown as typeof Request;
  });
  afterAll(() => {
    globalThis.Request = NativeRequest;
  });

  beforeEach(() => {
    cleanup();
    setIndexesForTest([modders09]);
  });

  it("keeps the old page on screen until the new text has arrived", async () => {
    const two = deferred();
    setTextsForTest({
      [path("Home")]: () => Promise.resolve("<p>home text</p>"),
      [path("One")]: () => Promise.resolve("<p>one text</p>"),
      [path("Two")]: () => two.promise
    });
    const router = createMemoryRouter(appRoutes(true), { initialEntries: ["/modders/0.9/One/"] });
    render(<RouterProvider router={router} />);
    expect(await screen.findByText("one text")).toBeInTheDocument();

    await act(() => {
      void router.navigate("/modders/0.9/Two/");
      return Promise.resolve();
    });
    expect(screen.getByRole("heading", { level: 1, name: "One" })).toBeInTheDocument();
    expect(screen.getByText("one text")).toBeInTheDocument();

    await act(() => {
      two.resolve("<p>two text</p>");
      return Promise.resolve();
    });
    expect(await screen.findByText("two text")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "Two" })).toBeInTheDocument();
    expect(screen.queryByText("one text")).toBeNull();
  });

  it("shows the not-found page when the text cannot be loaded", async () => {
    const two = deferred();
    setTextsForTest({
      [path("One")]: () => Promise.resolve("<p>one text</p>"),
      [path("Two")]: () => two.promise
    });
    const router = createMemoryRouter(appRoutes(true), { initialEntries: ["/modders/0.9/One/"] });
    render(<RouterProvider router={router} />);
    await screen.findByText("one text");
    await act(() => {
      void router.navigate("/modders/0.9/Two/");
      return Promise.resolve();
    });
    await act(() => {
      two.reject(new Error("offline"));
      return Promise.resolve();
    });

    expect(await screen.findByRole("heading", { level: 1, name: /not found/i })).toBeInTheDocument();
    expect(screen.queryByText("one text")).toBeNull();
  });
});
