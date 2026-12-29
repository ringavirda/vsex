export interface PageMetaOptions {
  // The route the page is served at, "/preview/iiex/" or "/404.html"; a route ending in ".html" gets no canonical link and no og:url.
  route: string;
  // The site's origin, "https://host" with no trailing slash, or "" to write root-relative URLs.
  origin: string;
  siteName: string;
  // The description of a page with no paragraph of its own.
  fallback: string;
}

/**
 * Writes the description, canonical link and Open Graph tags of the page the
 * global `document` holds, from what is rendered in it: the title, the first
 * paragraph of the article (else of the landing or section page), and the
 * first image of the article. A tag already in the head is updated in place.
 *
 * Runs inside the browser through `page.evaluate`, so it reads only its
 * argument and the DOM and calls nothing declared outside it.
 *
 * @param options The route, origin, site name and fallback description.
 */
export function applyPageMeta({ route, origin, siteName, fallback }: PageMetaOptions): void {
  const LIMIT = 200;
  const area = document.querySelector(".wiki-body, .landing, .section-home, .not-found");
  const SKIPPED = ".callout, figure, table, .edit-link, .page-version, .coltitle, .station";
  const paragraphs = [...(area?.querySelectorAll("p") ?? [])]
    .filter((paragraph) => paragraph.closest(SKIPPED) === null)
    .map((paragraph) => (paragraph.textContent ?? "").replace(/\s+/g, " ").trim());
  const first = paragraphs.find((text) => text.length >= 20) ?? paragraphs.find((text) => text !== "") ?? fallback;
  const cut = first.length > LIMIT ? first.slice(0, LIMIT).replace(/\s+\S*$/, "") : first;
  const description = cut === first ? first : `${cut}...`;

  const set = (selector: string, tag: string, attributes: Record<string, string>, content: [string, string]): void => {
    let element = document.head.querySelector(selector);
    if (element === null) {
      element = document.createElement(tag);
      document.head.appendChild(element);
    }
    for (const [name, value] of Object.entries(attributes)) element.setAttribute(name, value);
    element.setAttribute(content[0], content[1]);
  };
  const meta = (key: "name" | "property", name: string, value: string): void =>
    set(`meta[${key}="${name}"]`, "meta", { [key]: name }, ["content", value]);

  meta("name", "description", description);
  meta("property", "og:title", document.title);
  meta("property", "og:description", description);
  meta("property", "og:site_name", siteName);
  meta("property", "og:type", "website");
  if (!route.endsWith(".html")) {
    meta("property", "og:url", `${origin}${route}`);
    set('link[rel="canonical"]', "link", { rel: "canonical" }, ["href", `${origin}${route}`]);
  }
  const picture = area?.querySelector("img[src]")?.getAttribute("src");
  if (picture !== null && picture !== undefined) {
    if (picture.startsWith("/")) meta("property", "og:image", `${origin}${picture}`);
    else if (/^https?:\/\//.test(picture)) meta("property", "og:image", picture);
  }
}
