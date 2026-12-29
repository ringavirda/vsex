import { beforeEach, describe, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { createMemoryRouter, MemoryRouter, RouterProvider, useLocation, useRoutes } from "react-router-dom";
import type { PageIndex } from "@exwiki/content";
import { routes } from "../src/App.js";
import { setIndexesForTest } from "../src/content.js";

const modders09: PageIndex = {
  section: "modders",
  key: "0.9",
  title: "0.9",
  nav: [
    // The key's index is the one Home route, which is the slug the generator
    // writes for it.
    { title: "Home", slug: "", children: [] },
    { title: "Getting Started", slug: "Getting-Started", children: [] },
    { title: "Block Networks", slug: "Block-Networks", children: [] }
  ],
  pages: [
    { slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" },
    {
      slug: "Getting-Started",
      title: "Getting Started",
      html: "<p>Declare the dependency.</p>",
      headings: [{ id: "setup", text: "Setup", depth: 2 }],
      kind: "wiki"
    },
    { slug: "Block-Networks", title: "Block Networks", html: "<p>net</p>", headings: [], kind: "wiki" }
  ],
  summary: "Welcome to the fixture wiki.",
  counts: { pages: 2, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: "/brand/modders-0.9.jpg"
};

const modders07: PageIndex = {
  section: "modders",
  key: "0.7",
  title: "0.7",
  nav: [
    { title: "Home", slug: "", children: [] },
    { title: "Getting Started", slug: "Getting-Started", children: [] }
  ],
  pages: [
    { slug: "Home", title: "Home", html: "<p>old home</p>", headings: [], kind: "wiki" },
    { slug: "Getting-Started", title: "Getting Started", html: "<p>old</p>", headings: [], kind: "wiki" }
  ],
  summary: null,
  counts: { pages: 0, mechanics: 0, structures: 0, megablocks: 0, blocks: 0, items: 0 },
  logo: "/brand/modders-0.7.jpg"
};

const currentSmex: PageIndex = {
  section: "current",
  key: "smex",
  title: "smex",
  nav: [
    {
      title: "Start",
      children: [
        { title: "Home", slug: "", children: [] },
        { title: "Casting", slug: "Casting", children: [] }
      ]
    },
    {
      title: "Structures",
      children: [{ title: "Bessemer converter", slug: "structures/control", children: [] }]
    }
  ],
  pages: [
    { slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" },
    { slug: "Casting", title: "Casting", html: "<p>casting</p>", headings: [], kind: "wiki" },
    {
      slug: "structures/control",
      title: "Bessemer converter",
      html: "<p>steel</p>",
      headings: [],
      kind: "structure"
    }
  ],
  summary: null,
  counts: { pages: 2, mechanics: 0, structures: 1, megablocks: 0, blocks: 0, items: 0 },
  logo: null
};

const previewIiex: PageIndex = {
  section: "preview",
  key: "iiex",
  title: "iiex",
  nav: [
    { title: "Start", children: [{ title: "Home", slug: "", children: [] }] },
    { title: "Mechanics", children: [{ title: "Hot blast", slug: "mechanics/hot-blast", children: [] }] },
    { title: "Structures", children: [{ title: "Furnace Core", slug: "structures/core", children: [] }] },
    { title: "Megablocks", children: [{ title: "Beam Engine", slug: "blocks/engine/beam", children: [] }] },
    { title: "Blocks", children: [{ title: "Handmill", slug: "blocks/mill/handmill", children: [] }] },
    { title: "Items", children: [{ title: "Gear", slug: "items/gear", children: [] }] }
  ],
  pages: [
    { slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" },
    {
      slug: "mechanics/hot-blast",
      title: "Hot blast",
      html: "<p>air</p>",
      headings: [],
      kind: "mechanic",
      version: "0.9.8"
    },
    {
      slug: "structures/core",
      title: "Furnace Core",
      html:
        '<p>the core</p><h2 id="made-by">Made by</h2>' +
        '<table class="recipe"><tbody><tr><td>x</td></tr></tbody></table>' +
        '<h2 id="materials">Materials</h2>',
      headings: [{ id: "materials", text: "Materials", depth: 2 }],
      kind: "structure",
      version: "0.9.8",
      card: {
        facts: {
          id: "iiex:furnacecore",
          variants: [{ name: "Furnace Core", codes: ["furnacecore-tier1", "furnacecore-tier2"] }],
          variantCount: 2,
          variantSummary: "tier1 or tier2",
          stack: 1,
          material: "Ceramic",
          miningTier: 2
        },
        groups: [
          { title: "Part of", links: [{ slug: "blocks/mill/handmill", title: "Handmill", count: 3 }] },
          { title: "Made by", links: [{ slug: "", title: "Furnace core", anchor: "#made-by" }] },
          {
            title: "Used in",
            links: [
              { slug: "items/gear", title: "Gear" },
              { slug: "", title: "Iron ingot" },
              { slug: "blocks/pipes/outlet", title: "Pipe Outlet", route: "/preview/siex/blocks/pipes/outlet/" }
            ]
          },
          { title: "Mechanics", links: [{ slug: "mechanics/hot-blast", title: "Hot blast" }] }
        ]
      }
    },
    { slug: "blocks/mill/handmill", title: "Handmill", html: "<p>mill</p>", headings: [], kind: "block" },
    { slug: "blocks/engine/beam", title: "Beam Engine", html: "<p>engine</p>", headings: [], kind: "megablock" },
    { slug: "items/gear", title: "Gear", html: "<p>gear</p>", headings: [], kind: "item" },
    {
      slug: "mechanics/bare",
      title: "Bare rule",
      html: "<p>rule</p>",
      headings: [{ id: "why", text: "Why", depth: 2 }],
      kind: "mechanic",
      card: { groups: [] }
    },
    {
      slug: "parts/shaft",
      title: "Cast iron shaft",
      html: "<p>shaft</p>",
      headings: [{ id: "shaft", text: "Shaft", depth: 2 }],
      kind: "part",
      card: { groups: [{ title: "Design", links: [{ slug: "items/gear", title: "Gear" }] }] }
    }
  ],
  summary: null,
  counts: { pages: 1, mechanics: 1, structures: 1, megablocks: 1, blocks: 1, items: 1 },
  logo: null
};

function Where() {
  return <span data-testid="where">{useLocation().pathname}</span>;
}

describe("Wiki", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it("renders a wiki page with breadcrumbs, sidebar, version switch and page nav", () => {
    setIndexesForTest([modders09, modders07]);
    const router = createMemoryRouter(routes, {
      initialEntries: ["/modders/0.9/Getting-Started/"]
    });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("heading", { level: 1, name: "Getting Started" })).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Breadcrumb" })).toHaveTextContent(
      "For modders0.9Getting Started"
    );
    expect(screen.getByRole("navigation", { name: "Wiki pages" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Block Networks" })).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "On this page" })).toHaveTextContent("Setup");

    const versionSwitch = screen.getByRole("navigation", { name: "Version" });
    expect(versionSwitch).toHaveTextContent("0.9");
    expect(versionSwitch).toHaveTextContent("0.7");

    expect(screen.getByRole("link", { name: /Previous:/ })).toHaveAttribute("href", "/modders/0.9/");
    expect(screen.getByRole("link", { name: /Next:/ })).toHaveAttribute(
      "href",
      "/modders/0.9/Block-Networks/"
    );
    expect(document.title).toBe("Getting Started - 0.9 - exmods wiki");
  });

  // Fails if the version switch offers a version the page does not exist in.
  it("offers only the versions that have the page", () => {
    setIndexesForTest([modders09, modders07]);
    const router = createMemoryRouter(routes, { initialEntries: ["/modders/0.9/Block-Networks/"] });
    const { container } = render(<RouterProvider router={router} />);

    expect(screen.queryByRole("navigation", { name: "Version" })).not.toBeInTheDocument();
    expect(container.querySelector('a[href="/modders/0.7/Block-Networks/"]')).toBeNull();
  });

  // Fails if the route of a page folded into another renders the not-found page, or does not land on the page that answers now.
  it("sends the route of a folded page to the page that took it", async () => {
    setIndexesForTest([{ ...modders09, redirects: { "blocks/old": "Block-Networks" } }]);
    function Routed() {
      return useRoutes(routes);
    }
    render(
      <MemoryRouter initialEntries={["/modders/0.9/blocks/old/"]}>
        <Routed />
        <Where />
      </MemoryRouter>
    );

    expect(await screen.findByRole("heading", { level: 1, name: "Block Networks" })).toBeInTheDocument();
    expect(screen.getByTestId("where")).toHaveTextContent("/modders/0.9/Block-Networks/");
  });

  it("walks prev/next in the sidebar's order, across the groups", () => {
    setIndexesForTest([currentSmex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/current/smex/Casting/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("link", { name: /Previous: Home/ })).toHaveAttribute("href", "/current/smex/");
    expect(screen.getByRole("link", { name: /Next: Bessemer converter/ })).toHaveAttribute(
      "href",
      "/current/smex/structures/control/"
    );
  });

  // Fails if the withheld-content line is dropped, or shown on a preview mod that has no released side.
  it("opens a coming-next page of a released mod with the line that it is not in the alpha", () => {
    const released: PageIndex = {
      ...modders09,
      section: "current",
      key: "iiex",
      releases: [{ id: "alpha", title: "Alpha", line: "The workshop." }]
    };
    setIndexesForTest([previewIiex, released]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/mechanics/hot-blast/"] });
    render(<RouterProvider router={router} />);
    expect(screen.getByText("Not in this alpha.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Which release brings it" })).toHaveAttribute("href", "/current/iiex/Roadmap/");
    cleanup();
    render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/current/iiex/Getting-Started/"] })} />);
    expect(screen.queryByText("Not in this alpha.")).toBeNull();
    cleanup();
    setIndexesForTest([previewIiex]);
    render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: ["/preview/iiex/mechanics/hot-blast/"] })} />);
    expect(screen.queryByText("Not in this alpha.")).toBeNull();
  });

  // Fails if a part page keeps a right column (card or headings list), or drops what the column held.
  it("gives a part page the whole width and its card as lines under the article", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/parts/shaft/"] });
    const { container } = render(<RouterProvider router={router} />);
    expect(container.querySelector(".wiki")).toHaveClass("wide");
    expect(container.querySelector(".wiki-card")).toBeNull();
    expect(screen.queryByRole("complementary", { name: "At a glance" })).toBeNull();
    expect(screen.queryByRole("navigation", { name: "On this page" })).toBeNull();
    const lines = screen.getByRole("navigation", { name: "Related pages" });
    expect(within(lines).getByText("Design")).toBeInTheDocument();
    expect(within(lines).getByRole("link", { name: "Gear" })).toHaveAttribute("href", "/preview/iiex/items/gear/");
  });

  // Fails if a card with no facts and no groups is drawn as an empty box, or its page loses the headings list.
  it("draws no card box where the card holds nothing", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/mechanics/bare/"] });
    const { container } = render(<RouterProvider router={router} />);
    expect(container.querySelector(".card")).toBeNull();
    expect(container.querySelector(".wiki")).not.toHaveClass("wide");
    expect(screen.getByRole("navigation", { name: "On this page" })).toHaveTextContent("Why");
  });

  // Fails if a structure page loses its right column to the wide switch.
  it("keeps the card column on a structure page", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/structures/core/"] });
    const { container } = render(<RouterProvider router={router} />);
    expect(container.querySelector(".wiki")).not.toHaveClass("wide");
    expect(container.querySelector(".wiki-card")).not.toBeNull();
  });

  it("shows a structure page's card above the headings list, and its kind", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/structures/core/"] });
    render(<RouterProvider router={router} />);

    const card = screen.getByRole("complementary", { name: "At a glance" });
    expect(card).toHaveTextContent("iiex:furnacecore");
    expect(card).toHaveTextContent("Ceramic");
    expect(within(card).getByRole("link", { name: "Handmill" })).toHaveAttribute(
      "href",
      "/preview/iiex/blocks/mill/handmill/"
    );
    expect(within(card).getByText(/3 cells/)).toBeInTheDocument();
    expect(within(card).getByRole("link", { name: "Hot blast" })).toBeInTheDocument();
    // An entry of another mod's page carries the whole route.
    expect(within(card).getByRole("link", { name: "Pipe Outlet" })).toHaveAttribute(
      "href",
      "/preview/siex/blocks/pipes/outlet/"
    );
    // The recipe itself renders in the article, not the card; the card only
    // links to it.
    expect(card.querySelector("table.recipe")).toBe(null);
    expect(within(card).getByRole("link", { name: "Furnace core" })).toHaveAttribute("href", "#made-by");
    expect(document.querySelector("table.recipe")).not.toBe(null);
    // A used-in entry with no slug is a vanilla output: named, never linked.
    expect(within(card).getByText("Iron ingot")).toBeInTheDocument();
    expect(within(card).queryByRole("link", { name: "Iron ingot" })).not.toBeInTheDocument();

    // The headings list keeps its place under the card.
    expect(screen.getByRole("navigation", { name: "On this page" })).toHaveTextContent("Materials");
    expect(screen.getByRole("navigation", { name: "Breadcrumb" })).toHaveTextContent("Structures");
    expect(screen.getByText("as of 0.9.8")).toBeInTheDocument();
  });

  it("labels a megablock page with its own group", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/blocks/engine/beam/"] });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("heading", { level: 1, name: "Beam Engine" })).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Breadcrumb" })).toHaveTextContent("Megablocks");
  });

  it("groups the sidebar by kind, Start first and Items last", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/structures/core/"] });
    render(<RouterProvider router={router} />);

    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    const groups = [...sidebar.querySelectorAll(".sidebar-group-title")].map((node) => node.textContent);
    expect(groups).toEqual(["Start", "Mechanics", "Structures", "Megablocks", "Blocks", "Items"]);
    expect(within(sidebar).getByRole("link", { name: "Furnace Core" })).toHaveAttribute(
      "aria-current",
      "page"
    );
  });

  it("opens Start and the current page's group, collapses the rest, and remembers a toggle", () => {
    setIndexesForTest([previewIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/structures/core/"] });
    render(<RouterProvider router={router} />);

    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    const button = (title: string) => within(sidebar).getByRole("button", { name: title });

    expect(button("Start")).toHaveAttribute("aria-expanded", "true");
    expect(button("Structures")).toHaveAttribute("aria-expanded", "true");
    expect(button("Mechanics")).toHaveAttribute("aria-expanded", "false");
    expect(within(sidebar).queryByRole("link", { name: "Hot blast" })).not.toBeInTheDocument();

    fireEvent.click(button("Mechanics"));
    expect(button("Mechanics")).toHaveAttribute("aria-expanded", "true");
    expect(within(sidebar).getByRole("link", { name: "Hot blast" })).toBeInTheDocument();
    expect(window.localStorage.getItem("exwiki.sidebar.preview.iiex.Mechanics")).toBe("1");
  });
});

const tabbedIiex: PageIndex = {
  section: "preview",
  key: "iiex",
  title: "iiex",
  nav: [],
  tabs: [
    {
      id: "wiki",
      title: "Wiki",
      slug: "",
      nav: [
        { title: "Home", slug: "", children: [] },
        {
          title: "Blocks",
          children: [{ title: "Handmill", slug: "blocks/mill/handmill", children: [] }]
        },
        { title: "Pipe Outlet", route: "/preview/siex/blocks/pipes/outlet/", children: [] }
      ]
    },
    {
      id: "guides",
      title: "Guides",
      slug: "mechanics/burden",
      nav: [
        {
          title: "Mechanics",
          children: [
            { title: "Burden", slug: "mechanics/burden", children: [] },
            { title: "Hot blast", slug: "mechanics/hot-blast", children: [] }
          ]
        }
      ]
    }
  ],
  pages: [
    { slug: "Home", title: "Home", html: "<p>home</p>", headings: [], kind: "wiki" },
    {
      slug: "blocks/mill/handmill",
      title: "Handmill",
      html: "<p>mill</p>",
      headings: [],
      kind: "block"
    },
    {
      slug: "mechanics/burden",
      title: "Burden",
      html: "<p>burden</p>",
      headings: [],
      kind: "mechanic"
    },
    {
      slug: "mechanics/hot-blast",
      title: "Hot blast",
      html: "<p>air</p>",
      headings: [],
      kind: "mechanic"
    }
  ],
  summary: null,
  counts: { pages: 1, mechanics: 2, structures: 0, megablocks: 0, blocks: 1, items: 0 },
  logo: null
};

// The header's section links carry the same aria-label, so the tab row is found by its class.
function keyTabs(): HTMLElement {
  const tabs = document.querySelector<HTMLElement>("nav.key-tabs");
  if (tabs === null) throw new Error("no key-tabs nav");
  return tabs;
}

describe("Key tabs", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it("shows the tabs with the holding tab current, and the sidebar of that tab only", () => {
    setIndexesForTest([tabbedIiex]);
    const router = createMemoryRouter(routes, {
      initialEntries: ["/preview/iiex/mechanics/burden/"]
    });
    render(<RouterProvider router={router} />);

    const tabs = keyTabs();
    expect(within(tabs).getByRole("link", { name: "Guides" })).toHaveAttribute(
      "aria-current",
      "page"
    );
    expect(within(tabs).getByRole("link", { name: "Wiki" })).not.toHaveAttribute("aria-current");
    expect(within(tabs).getByRole("link", { name: "Wiki" })).toHaveAttribute(
      "href",
      "/preview/iiex/"
    );
    expect(within(tabs).getByRole("link", { name: "Guides" })).toHaveAttribute(
      "href",
      "/preview/iiex/mechanics/burden/"
    );
    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(within(sidebar).getByRole("link", { name: "Hot blast" })).toBeInTheDocument();
    expect(within(sidebar).queryByRole("link", { name: "Handmill" })).not.toBeInTheDocument();
  });

  it("keeps prev/next inside the tab", () => {
    setIndexesForTest([tabbedIiex]);
    const router = createMemoryRouter(routes, {
      initialEntries: ["/preview/iiex/mechanics/burden/"]
    });
    render(<RouterProvider router={router} />);

    expect(screen.queryByRole("link", { name: /Previous:/ })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Next: Hot blast/ })).toHaveAttribute(
      "href",
      "/preview/iiex/mechanics/hot-blast/"
    );
  });

  it("ends a tab's prev/next at its last page, not at the next tab", () => {
    setIndexesForTest([tabbedIiex]);
    const router = createMemoryRouter(routes, {
      initialEntries: ["/preview/iiex/mechanics/hot-blast/"]
    });
    render(<RouterProvider router={router} />);

    expect(screen.getByRole("link", { name: /Previous: Burden/ })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /Next:/ })).not.toBeInTheDocument();
  });

  it("opens the Wiki tab on the key's home and links an entry outside the key by its route", () => {
    setIndexesForTest([tabbedIiex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/"] });
    render(<RouterProvider router={router} />);

    const tabs = keyTabs();
    expect(within(tabs).getByRole("link", { name: "Wiki" })).toHaveAttribute(
      "aria-current",
      "page"
    );
    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(within(sidebar).getByRole("link", { name: "Pipe Outlet" })).toHaveAttribute(
      "href",
      "/preview/siex/blocks/pipes/outlet/"
    );
    expect(within(sidebar).getByRole("link", { name: "Pipe Outlet" })).not.toHaveAttribute(
      "aria-current"
    );
  });

  // Fails if storageBase drops the tab id: both Start groups then share one storage key.
  it("keeps a group's collapsed state per tab", () => {
    const start = { title: "Start", children: [{ title: "Intro", slug: "intro", children: [] }] };
    const twoStarts: PageIndex = {
      ...tabbedIiex,
      tabs: tabbedIiex.tabs?.map((tab) => ({ ...tab, nav: [start, ...tab.nav] }))
    };
    setIndexesForTest([twoStarts]);
    const router = createMemoryRouter(routes, { initialEntries: ["/preview/iiex/"] });
    render(<RouterProvider router={router} />);

    const sidebar = screen.getByRole("navigation", { name: "Wiki pages" });
    fireEvent.click(within(sidebar).getByRole("button", { name: "Start" }));
    expect(window.localStorage.getItem("exwiki.sidebar.preview.iiex.wiki.Start")).toBe("0");

    cleanup();
    const guides = createMemoryRouter(routes, {
      initialEntries: ["/preview/iiex/mechanics/burden/"]
    });
    render(<RouterProvider router={guides} />);
    const guidesBar = screen.getByRole("navigation", { name: "Wiki pages" });
    expect(within(guidesBar).getByRole("button", { name: "Start" })).toHaveAttribute(
      "aria-expanded",
      "true"
    );
  });

  it("renders no tabs on a key without them", () => {
    setIndexesForTest([currentSmex]);
    const router = createMemoryRouter(routes, { initialEntries: ["/current/smex/Casting/"] });
    render(<RouterProvider router={router} />);

    expect(document.querySelector("nav.key-tabs")).toBeNull();
  });
});

describe("the notation page", () => {
  // Fails if each mod's copy is indexed, or the indexed copy does not count for every mod that shows it.
  it("is indexed under one mod for all that show it", () => {
    const notation = { slug: "notation", title: "Reading this wiki", html: "<p>marks</p>", headings: [], kind: "wiki" as const };
    setIndexesForTest(
      ["smex", "iiex"].map((key) => ({ ...currentSmex, key, title: key, nav: [], pages: [notation] }))
    );
    const show = (key: string) =>
      render(<RouterProvider router={createMemoryRouter(routes, { initialEntries: [`/current/${key}/notation/`] })} />);

    show("iiex");
    expect(document.querySelector("[data-pagefind-body]")).not.toBeNull();
    expect(
      [...document.querySelectorAll('[data-pagefind-filter^="mod:"]')].map((mark) => mark.getAttribute("data-pagefind-filter"))
    ).toEqual(["mod:current/iiex", "mod:current/smex"]);
    cleanup();

    show("smex");
    expect(document.querySelector("[data-pagefind-body]")).toBeNull();
  });
});
