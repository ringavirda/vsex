// What a mod's home and its kind index pages need beside the pages themselves:
// each page's lead picture, the guide's page pictures, the books a key's
// pages cite.
import type { CitedBy } from "./citations.js";
import type { PageIndex } from "./pages.js";
import type { Section } from "./sources.js";

const IMG = /<img\s(?![^>]*\bclass="gpic")[^>]*?\bsrc="([^"]+)"/;

/**
 * The first picture of a page's body; the `gpic` thumbnails a graph or list draws for what it links to are not
 * pictures of the page.
 *
 * @param html A page body.
 * @returns The `src` of its first image, a public path; null when the body shows none.
 */
export function leadPicture(html: string): string | null {
  return IMG.exec(html)?.[1] ?? null;
}

/**
 * Sets `picture` on each page of `index` that shows one. A guide page that `strip` names takes the picture of the page
 * given there, or the image itself where `strip` gives a public path, and not the first one it shows, which is often
 * the icon of an item it asks for.
 *
 * @param index The key's index; its pages are changed in place.
 * @param strip Guide page name to the slug of the page whose picture stands for it, or to a public image path
 *   starting with "/".
 * @param rel The workspace-relative file `strip` was read from, named in the errors.
 * @param errors Receives a message for a strip entry that names no guide page, or a page that has no picture, for a
 *   guide page that ends up with no picture, and for two guide pages that end up with the same picture.
 */
export function placePictures(index: PageIndex, strip: Record<string, string>, rel: string, errors: string[]): void {
  for (const page of index.pages) {
    const own = leadPicture(page.html);
    if (own !== null) page.picture = own;
  }
  for (const [name, target] of Object.entries(strip)) {
    const guide = index.pages.find((page) => page.slug === `guide/${name}`);
    if (guide === undefined) {
      errors.push(`${rel}: strip names ${name}, which is no guide page`);
      continue;
    }
    const picture = target.startsWith("/") ? target : index.pages.find((page) => page.slug === target)?.picture;
    if (picture === undefined) errors.push(`${rel}: strip gives ${name} the page ${target}, which has no picture`);
    else guide.picture = picture;
  }
  const owner = new Map<string, string>();
  for (const page of index.pages) {
    if (page.kind !== "guide") continue;
    if (page.picture === undefined) {
      errors.push(`${rel}: guide page ${page.slug} has no picture`);
      continue;
    }
    const first = owner.get(page.picture);
    if (first === undefined) owner.set(page.picture, page.slug);
    else errors.push(`${rel}: guide pages ${first} and ${page.slug} show the same picture`);
  }
}

/**
 * The books the pages of a key cite.
 *
 * @param cited Every citation of the run, by book.
 * @param section The key's section.
 * @param key The key.
 * @returns The book ids in the order the run first met them; empty when none is cited.
 */
export function citedBooks(cited: CitedBy, section: Section, key: string): string[] {
  return [...cited].filter(([, entries]) => entries.some((entry) => entry.section === section && entry.key === key)).map(([id]) => id);
}
