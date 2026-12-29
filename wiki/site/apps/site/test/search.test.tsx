import { afterEach, describe, expect, it } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { Search } from "../src/components/Search.js";
import { anchorMessages, quotedBy, quotedOf, SearchMarks } from "../src/components/SearchMarks.js";
import { revealHash } from "../src/reveal.js";
import { searchPages, setPagefindForTest, type Pagefind } from "../src/pagefind.js";
import { rank, searchWords, tierOf, type Found } from "../src/searchRank.js";

const page = { url: "/current/iiex/guide/belts/", excerpt: "a <mark>belt</mark>", meta: { title: "Belts" } };
const fake: Pagefind = {
  init: () => Promise.resolve(),
  search: (_query, options) =>
    Promise.resolve({
      results: options?.filters?.["tier"] === "1" ? [{ id: "belts", score: 1, data: () => Promise.resolve(page) }] : []
    })
};

async function mount() {
  setPagefindForTest(fake);
  render(
    <MemoryRouter>
      <Search />
      <button type="button">elsewhere</button>
    </MemoryRouter>
  );
  const input = screen.getByRole("searchbox");
  fireEvent.change(input, { target: { value: "belt" } });
  await screen.findByRole("link", { name: "Belts" });
  return input;
}

const drawer = () => document.querySelector(".search-drawer");

describe("Search", () => {
  afterEach(() => setPagefindForTest(null));

  // Fails if Escape leaves the results showing, or typing does not bring them back.
  it("hides the results on Escape and shows them again on typing", async () => {
    const input = await mount();
    fireEvent.keyDown(document, { key: "Escape" });
    expect(drawer()).toBeNull();
    fireEvent.change(input, { target: { value: "belts" } });
    expect(drawer()).not.toBeNull();
  });

  // Fails if a press outside the box leaves the results showing, or one inside closes them.
  it("hides the results on a press outside the box only", async () => {
    const input = await mount();
    fireEvent.pointerDown(input);
    expect(drawer()).not.toBeNull();
    fireEvent.pointerDown(screen.getByRole("button", { name: "elsewhere" }));
    expect(drawer()).toBeNull();
    fireEvent.focus(input);
    expect(drawer()).not.toBeNull();
  });
});

describe("rank", () => {
  const found = (id: string, tier: number, score = 1): Found<string> => ({ result: id, id, tier, score });
  const none = new Set<string>();

  // Fails if the tier, the title levels, the last tier or the score is dropped from the order.
  it("orders by last tier, title, tier and score", () => {
    const hits = [
      found("design", 8, 9),
      found("part", 5, 9),
      found("guide", 1, 1),
      found("guide-better", 1, 2),
      found("titled", 7),
      found("named", 7),
      found("quoting", 2)
    ];
    const matches = { says: new Set(["quoting"]), named: new Set(["named", "design"]), titled: new Set(["titled"]), old: none, own: none };
    expect(rank(hits, matches).map((hit) => hit.id)).toEqual([
      "quoting",
      "named",
      "titled",
      "guide-better",
      "guide",
      "part",
      "design"
    ]);
    expect(rank(hits, { says: none, named: none, titled: none, old: none, own: none })[0]!.id).toBe("guide-better");
  });

  const smex = new Set(["smex"]);
  const byAge: [string, Found<string>[], Set<string>, Set<string>][] = [
    ["blast furnace", [found("smex", 1, 9), found("iiex", 3)], new Set(["smex"]), new Set(["smex", "iiex"])],
    ["burden", [found("smex", 1, 9), found("iiex", 5)], none, new Set(["smex", "iiex"])]
  ];

  // Fails if the age step is dropped, or an older mod's page leads for being named by the query: it has the better
  // tier and score in both, and the exact title in the first.
  it.each(byAge)("puts a current mod's page before an older mod's for %s", (_query, hits, named, titled) => {
    const order = (own: Set<string>) => rank(hits, { says: none, named, titled, old: smex, own }).map((hit) => hit.id);
    expect(order(none)).toEqual(["iiex", "smex"]);
    expect(order(smex)).toEqual(["smex", "iiex"]);
  });

  // Fails if the age step goes ahead of the title: the older mod's page alone is named by the query.
  it("keeps an older mod's page first when only its title is the query", () => {
    const hits = [found("iiex", 1, 9), found("smex", 7)];
    const matches = { says: none, named: smex, titled: smex, old: smex, own: none };
    expect(rank(hits, matches).map((hit) => hit.id)).toEqual(["smex", "iiex"]);
  });

  // Fails if a plural keeps its s or the faults page ranks as a guide step.
  it("reads words and tiers", () => {
    expect(searchWords("No coke at the Tuyeres.")).toEqual(["no", "coke", "at", "the", "tuyere"]);
    expect(tierOf("guide", "guide/faults")).toBe(2);
    expect(tierOf("guide", "guide/belts")).toBe(1);
  });
});

describe("searchPages", () => {
  // Two pages of one title, the older mod's in the better tier.
  const pages = [
    { id: "smex", mod: "current/smex", tier: "1", age: "old" },
    { id: "iiex", mod: "current/iiex", tier: "5", age: undefined }
  ];
  const index: Pagefind = {
    init: () => Promise.resolve(),
    search: (_query, options) => {
      const filters = options?.filters ?? {};
      const hits = pages.filter((entry) =>
        Object.entries(filters).every(([name, value]) => name === "name" || (entry as Record<string, unknown>)[name] === value)
      );
      return Promise.resolve({ results: hits.map(({ id }) => ({ id, score: 1, data: () => Promise.reject(new Error(id)) })) });
    }
  };
  const order = async (mod: string | null, home: string | null) =>
    (await searchPages(index, "burden", mod, home)).map((hit) => hit.id);

  // Fails if the older mods' pages are not asked for, if their own mod does not put them first, or if the
  // scope is dropped.
  it("puts the older mods last, but inside their own", async () => {
    expect(await order(null, null)).toEqual(["iiex", "smex"]);
    expect(await order(null, "current/iiex")).toEqual(["iiex", "smex"]);
    expect(await order(null, "current/smex")).toEqual(["smex", "iiex"]);
    expect(await order("current/smex", "current/smex")).toEqual(["smex"]);
  });
});

describe("SearchMarks", () => {
  const marks = (mods: string[]) => {
    const view = render(<SearchMarks mods={mods} kind="guide" slug="guide/belts" title="Belts" says={["no coke"]} />);
    const found = [...view.container.querySelectorAll("[data-pagefind-filter]")].map((mark) => mark.getAttribute("data-pagefind-filter"));
    view.unmount();
    return found;
  };

  // Fails if a mark is lost, or a page is filed as old when a current mod shows it too or no mod does.
  it("files a page under its mods, tier, title and messages, and under old when every mod is an older one", () => {
    expect(marks(["current/iiex"])).toEqual(["mod:current/iiex", "tier:1", "name:belt", "word:belt", "says:no coke"]);
    expect(marks(["current/smex"])).toContain("age:old");
    expect(marks(["current/smex", "current/iiex"])).not.toContain("age:old");
    expect(marks([])).not.toContain("age:old");
  });
});

const FAULTS = `<ul>
<li><span class="msg">No coke at the tuyeres.</span> Charge more fuel. See <a href="/x/">the furnace</a>.</li>
<li>
<p><span class="msg">Empty</span> Follow it back.</p>
</li>
<li>No message here.</li>
</ul>`;

describe("a quoted message", () => {
  // Fails if an entry loses its message, its advice or its anchor, or a plain entry is taken for one.
  it("is read off the page with an anchor", () => {
    expect(quotedOf(FAULTS)).toEqual([
      { id: "msg-no-coke-at-the-tuyere", message: "No coke at the tuyeres.", advice: "Charge more fuel. See the furnace." },
      { id: "msg-empty", message: "Empty", advice: "Follow it back." }
    ]);
    const html = anchorMessages(FAULTS);
    expect(html).toContain('<li id="msg-no-coke-at-the-tuyere"><span class="msg">No coke');
    expect(html).toContain('<li id="msg-empty">');
    expect(html).toContain("<li>No message here.</li>");
  });

  // Fails if a part of a message of under three words picks an entry, or a longer part picks none.
  it("is picked by the whole message or three of its words in a row", () => {
    const entries = quotedOf(FAULTS);
    expect(quotedBy(entries, "no coke at the tuyeres")?.id).toBe("msg-no-coke-at-the-tuyere");
    expect(quotedBy(entries, "coke at the")?.id).toBe("msg-no-coke-at-the-tuyere");
    expect(quotedBy(entries, "no coke")).toBeUndefined();
    expect(quotedBy(entries, "empty")?.id).toBe("msg-empty");
  });

  // Fails if the result shows the excerpt instead of the message, or leads to the top of the page.
  it("shows as the result's words, and the result leads to its entry", async () => {
    const said = JSON.stringify(quotedOf(FAULTS));
    const hit = { url: "/faults/", excerpt: "air and the line", meta: { title: "Faults", said } };
    setPagefindForTest({
      init: () => Promise.resolve(),
      search: (_query, options) =>
        Promise.resolve({
          results: options?.filters?.["tier"] === "1" ? [{ id: "f", score: 1, data: () => Promise.resolve(hit) }] : []
        })
    });
    render(
      <MemoryRouter>
        <Search />
      </MemoryRouter>
    );
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "No coke at the tuyeres" } });
    const link = await screen.findByRole("link", { name: "Faults" });

    expect(link.getAttribute("href")).toBe("/faults/#msg-no-coke-at-the-tuyere");
    expect(drawer()!.textContent).toContain("No coke at the tuyeres. Charge more fuel.");
    expect(drawer()!.textContent).not.toContain("air and the line");
    setPagefindForTest(null);
  });

  // Fails if the entries are not indexed with the page.
  it("is filed with the page", () => {
    const view = render(<SearchMarks mods={[]} kind="guide" slug="guide/faults" title="Faults" quoted={quotedOf(FAULTS)} />);
    const meta = view.container.querySelector("[data-pagefind-meta]")!;
    expect(meta.getAttribute("data-pagefind-meta")).toBe("said[data-said]");
    expect(JSON.parse(meta.getAttribute("data-said")!)).toHaveLength(2);
  });
});

describe("revealHash", () => {
  // Fails if a link to a row in a folded group leaves the group folded, or opens another.
  it("opens the groups around the named element", () => {
    document.body.innerHTML = '<details id="a"><details id="b"><p id="row">x</p></details></details><details id="c"></details>';
    revealHash(document, "#row");
    expect([...document.querySelectorAll("details")].map((node) => node.open)).toEqual([true, true, false]);
    revealHash(document, "#%");
    revealHash(document, "");
    document.body.innerHTML = "";
  });
});
