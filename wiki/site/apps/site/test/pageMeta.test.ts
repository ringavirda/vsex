import { beforeEach, describe, expect, it } from "vitest";
import { applyPageMeta } from "@exwiki/content/pageMeta";

const OPTIONS = { route: "/preview/iiex/blocks/pipe/", origin: "https://wiki.test", siteName: "exmods wiki", fallback: "The fallback." };

function content(name: string, property = false): string | null {
  const key = property ? "property" : "name";
  return document.head.querySelector(`meta[${key}="${name}"]`)?.getAttribute("content") ?? null;
}

function page(body: string): void {
  document.title = "Pipe - iiex - exmods wiki";
  document.head.querySelectorAll("meta, link[rel=canonical]").forEach((element) => element.remove());
  document.body.innerHTML = `<article><div class="wiki-body">${body}</div></article>`;
}

describe("applyPageMeta", () => {
  beforeEach(() => page(""));

  // Fails if the description is taken from a callout label, a figure caption or a short stub rather than the first paragraph.
  it("describes the page by its first paragraph of prose", () => {
    page(
      '<div class="callout"><p class="callout-label">Note</p></div>' +
        '<figure><p>Caption text that is long enough to count.</p></figure>' +
        "<p>Stub.</p><p>Pipes carry\n   steam between machines.</p><p>Second paragraph.</p>"
    );
    applyPageMeta(OPTIONS);
    expect(content("description")).toBe("Pipes carry steam between machines.");
    expect(content("og:description", true)).toBe("Pipes carry steam between machines.");
  });

  // Fails if a long paragraph is written whole.
  it("cuts a long paragraph at a word and marks the cut", () => {
    page(`<p>${"word ".repeat(80)}</p>`);
    applyPageMeta(OPTIONS);
    const description = content("description")!;
    expect(description.length).toBeLessThanOrEqual(203);
    expect(description).toMatch(/word\.\.\.$/);
  });

  // Fails if a column title or a station label of a part page is taken for its description.
  it("passes over the column titles and station labels of a part page", () => {
    page('<div class="cols"><p class="coltitle">What it takes</p><p class="station">Rolling mill</p></div>');
    applyPageMeta(OPTIONS);
    expect(content("description")).toBe("The fallback.");
  });

  it("falls back when the page has no paragraph", () => {
    page("<h2>Only a heading</h2>");
    applyPageMeta(OPTIONS);
    expect(content("description")).toBe("The fallback.");
  });

  // Fails if any of title, site name, url or canonical is left out, or the url is not the route under the origin.
  it("writes the title, site name, url and canonical link", () => {
    page("<p>Pipes carry steam between machines.</p>");
    applyPageMeta(OPTIONS);
    expect(content("og:title", true)).toBe("Pipe - iiex - exmods wiki");
    expect(content("og:site_name", true)).toBe("exmods wiki");
    expect(content("og:url", true)).toBe("https://wiki.test/preview/iiex/blocks/pipe/");
    expect(document.head.querySelector('link[rel="canonical"]')).toHaveAttribute(
      "href",
      "https://wiki.test/preview/iiex/blocks/pipe/"
    );
  });

  // Fails if the page's first image is not offered as og:image, or a page with none gets one.
  it("offers the page's first image, and none when it has no image", () => {
    page('<p>Pipes carry steam between machines.</p><figure><img src="/renders/ab12/pipe-iso.png" alt=""></figure>');
    applyPageMeta(OPTIONS);
    expect(content("og:image", true)).toBe("https://wiki.test/renders/ab12/pipe-iso.png");

    page("<p>Pipes carry steam between machines.</p>");
    applyPageMeta(OPTIONS);
    expect(content("og:image", true)).toBeNull();
  });

  // Fails if a page-relative image is offered, or an absolute one is rewritten under the origin.
  it("offers an absolute image as written and ignores a page-relative one", () => {
    page('<p>Pipes carry steam between machines.</p><img src="https://example.org/a.png" alt="">');
    applyPageMeta(OPTIONS);
    expect(content("og:image", true)).toBe("https://example.org/a.png");

    page('<p>Pipes carry steam between machines.</p><img src="a.png" alt="">');
    applyPageMeta(OPTIONS);
    expect(content("og:image", true)).toBeNull();
  });

  it("writes root-relative URLs without an origin and no url for the 404 page", () => {
    page("<p>Pipes carry steam between machines.</p>");
    applyPageMeta({ ...OPTIONS, origin: "" });
    expect(content("og:url", true)).toBe("/preview/iiex/blocks/pipe/");

    page("<p>Pipes carry steam between machines.</p>");
    applyPageMeta({ ...OPTIONS, route: "/404.html" });
    expect(content("og:url", true)).toBeNull();
    expect(document.head.querySelector('link[rel="canonical"]')).toBeNull();
  });

  it("updates its tags in place when run twice", () => {
    page("<p>Pipes carry steam between machines.</p>");
    applyPageMeta(OPTIONS);
    applyPageMeta(OPTIONS);
    expect(document.head.querySelectorAll('meta[name="description"]')).toHaveLength(1);
    expect(document.head.querySelectorAll('meta[property="og:title"]')).toHaveLength(1);
  });
});
