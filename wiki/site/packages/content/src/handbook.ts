// The game's handbook text as a page of the wiki. A handbook source is a page
// file of the mod: `hk` marks a key, `i`, `strong`, `a` and `br` mark the
// rest, and a link names a page of the handbook, a block or an item by its
// code, or a word to search for. A page of the site holds none of those marks.
import { createHash } from "node:crypto";
import { escapeHtml } from "./naming.js";

export interface HandbookContext {
  // The words a key of an `hk` mark stands for; undefined for a key it does not know.
  key(name: string): string | undefined;
  // The address of the guide page a handbook page code names; null when the
  // handbook page has none; undefined when no handbook page has that code.
  page(pageCode: string): string | null | undefined;
  // The address of the page a block or item code has; null when it has none;
  // undefined when no block or item has that code.
  code(code: string): string | null | undefined;
}

const ANCHOR = /<a\s+href="([^"]*)">([\s\S]*?)<\/a>/g;
const HOTKEY = /<hk>([\s\S]*?)<\/hk>/g;
const PARAGRAPH_BREAK = /\s*<br\s*\/?>\s*<br\s*\/?>\s*/;
const TAG = /<([a-z][a-z0-9]*)\b[^>]*>/gi;
const KEPT_TAGS = new Set(["a", "kbd", "i", "strong", "p", "br"]);

/**
 * The hash a guide page records of the handbook page it was read against.
 *
 * @param source The text of the handbook source file.
 * @returns Ten hex digits of the SHA-1 of the text with its line ends as `\n`.
 */
export function handbookHash(source: string): string {
  return createHash("sha1").update(source.replace(/\r\n/g, "\n")).digest("hex").slice(0, 10);
}

function plain(text: string): string {
  return text.replace(/\s+/g, " ").trim();
}

/**
 * Turns one handbook source into the HTML of a wiki page.
 *
 * Links to a handbook page, a block or an item become links to the wiki page that answers them, or plain
 * words where none does; a search link becomes its words; a key becomes `kbd`; a double `br` starts a
 * paragraph. A closing "Next:" paragraph is dropped, since the guide's frame carries the next page.
 *
 * @param source The text of the source file; quotes may also be written `\"`.
 * @param context What the marks name.
 * @param where The page's name, for the messages.
 * @param errors Receives one message for each unknown key, page code, block or item code, link scheme and
 *   each tag the output still holds that a page does not use.
 * @returns Paragraphs of HTML, with no tag or link scheme of the handbook left.
 */
export function handbookHtml(source: string, context: HandbookContext, where: string, errors: string[]): string {
  let text = source.replace(/\r\n/g, "\n").replace(/\\"/g, '"');
  text = text.replace(ANCHOR, (_whole, href: string, inner: string) => {
    const words = plain(inner);
    if (href.startsWith("handbooksearch://")) return words;
    if (!href.startsWith("handbook://")) {
      errors.push(`${where}: a link to ${href} is no handbook link`);
      return words;
    }
    const target = href.slice("handbook://".length);
    const kind = /^(block|item)-(.+)$/.exec(target);
    const at = kind?.[2] === undefined ? context.page(target) : context.code(kind[2]);
    if (at === undefined) {
      errors.push(`${where}: handbook://${target} names no ${kind === null ? "handbook page" : "block or item"}`);
      return words;
    }
    return at === null ? words : `<a href="${escapeHtml(at)}">${words}</a>`;
  });
  text = text.replace(HOTKEY, (_whole, name: string) => {
    const words = context.key(plain(name));
    if (words === undefined) {
      errors.push(`${where}: the key ${plain(name)} is not one the site names`);
      return escapeHtml(plain(name));
    }
    return `<kbd>${escapeHtml(words)}</kbd>`;
  });
  const paragraphs = text
    .split(PARAGRAPH_BREAK)
    .map((paragraph) => plain(paragraph.replace(/\s*<br\s*\/?>\s*/g, "<br>")))
    .filter((paragraph) => paragraph !== "");
  const last = paragraphs[paragraphs.length - 1];
  if (last !== undefined && /^Next:/.test(last)) paragraphs.pop();
  const html = paragraphs.map((paragraph) => `<p>${paragraph}</p>`).join("\n\n");
  for (const match of html.matchAll(TAG)) {
    const name = (match[1] ?? "").toLowerCase();
    if (!KEPT_TAGS.has(name)) errors.push(`${where}: the tag ${name} is left in the text`);
  }
  if (/handbook(search)?:\/\//.test(html)) errors.push(`${where}: a handbook link is left in the text`);
  return html;
}
