// remark plugin: rewrites the wiki's own link forms to the site's routes.
// `[text](Page-Name)` and `[text](Page-Name#anchor)` are the GitHub-wiki form;
// `[[Page]]` names a page by slug or by title. Anything that already looks
// like a URL or a relative file path is left untouched, since those are not
// wiki page references. Applies to link and text nodes only, so images
// (`![alt](Page-Name.png)`) are never rewritten.
import { visit } from "unist-util-visit";
import type { PhrasingContent, Root, Text } from "mdast";
import type { PageKind, PageRef } from "./pages.js";
import type { Section } from "./sources.js";

export interface WikiLinksOptions {
  section: Section;
  // Empty for a section's own page, whose `[text](Page-Name)` siblings answer
  // at `/<section>/<slug>/`.
  key: string;
  validSlugs: Set<string>;
  warnings: string[];
  // Receives the broken links; `warnings` when absent.
  broken?: string[];
  // The key's pages, for `[[title]]` resolution and auto-linking.
  pages?: PageRef[];
  // The title of the page being rendered: never auto-linked to itself.
  selfTitle?: string;
  // Titles the key's writers keep out of prose, from its `_groups.md`.
  nolink?: string[];
  // Titles of the key's hidden families (and the structures they start): a
  // `[[Title]]` naming one of these resolves to no page, same as a broken
  // link, but warns of nothing, since no page was ever meant to answer it.
  hiddenTitles?: string[];
  // Every route of the run with the element ids its page carries, or null for
  // a page whose ids are not known (its fragments go unchecked). When given, a
  // root-relative link (`/current/smex/mechanics/casting/#cooling`) is checked
  // against it and a broken one dropped as a broken page link is; absent, such
  // a link is left untouched.
  routes?: Map<string, Set<string> | null>;
  // Answers every relative link that is not a bare wiki page name, `#hash`
  // included, with the link's route, or null to render it as its text.
  resolveLink?: (url: string) => string | null;
}

// The key's own index route answers for its Home page, so a link to "Home"
// goes there rather than to a second copy of it.
const HOME_SLUG = "Home";

function hrefFor(options: WikiLinksOptions, slug: string, hash: string): string {
  if (options.key === "") return `/${options.section}/${slug}/${hash}`;
  const tail = slug === HOME_SLUG ? "" : `${slug}/`;
  return `/${options.section}/${options.key}/${tail}${hash}`;
}

const HAS_SCHEME = /^[a-z][a-z0-9+.-]*:/i;

// A title as it compares: case folded, with hyphens and runs of whitespace
// both reading as one space, so "Blast furnace door" and
// "blast-furnace-door" are the same name.
export function normalizeTitle(title: string): string {
  return title.toLowerCase().replace(/[-\s_]+/g, " ").trim();
}

// The kind that answers a title several pages carry, in order. A structure
// and a mechanic are named by their owner and take the bare name; the block,
// megablock or item of that name carries its kind in its title.
const KIND_ORDER: PageKind[] = ["structure", "mechanic", "megablock", "block", "item"];

// A page of a kind this order does not name (a wiki page) answers last.
function kindRank(kind: PageKind): number {
  const at = KIND_ORDER.indexOf(kind);
  return at < 0 ? KIND_ORDER.length : at;
}

// The one page that carries `wanted` among its aliases, or null when none or
// several do.
function soleAlias(pages: PageRef[], wanted: string): PageRef | null {
  const named = pages.filter((page) => (page.aliases ?? []).some((alias) => normalizeTitle(alias) === wanted));
  const played = named.filter((page) => page.kind !== "design");
  const hits = played.length > 0 ? played : named;
  return hits.length === 1 ? (hits[0] ?? null) : null;
}

// The page a `[[...]]` target names: an exact slug first, then a title, then a
// page whose alias it is when only one is. A design page answers only where no
// player page does. Two pages of one key can carry the
// same title (the start of a brick canal and of a cobblestone one); the kinds
// above decide which answers. `ambiguous` is
// called with every slug that matched, unless a structure or a mechanic won
// over pages of other kinds alone.
export function resolvePageRef(
  pages: PageRef[],
  target: string,
  ambiguous?: (slugs: string[]) => void
): PageRef | null {
  const exact = pages.find((page) => page.slug === target);
  if (exact !== undefined) return exact;
  const wanted = normalizeTitle(target);
  const titled = pages.filter((page) => normalizeTitle(page.title) === wanted);
  const played = titled.filter((page) => page.kind !== "design");
  const matches = played.length > 0 ? played : titled;
  const first = [...matches].sort((a, b) => kindRank(a.kind) - kindRank(b.kind))[0];
  if (first === undefined) return soleAlias(pages, wanted);
  const owned = first.kind === "structure" || first.kind === "mechanic";
  const ofItsKind = matches.filter((page) => page.kind === first.kind).length;
  if (matches.length > 1 && (!owned || ofItsKind > 1) && ambiguous !== undefined) {
    ambiguous(matches.map((page) => page.slug));
  }
  return first;
}

// The place a warning points at: the key, and the page being rendered when
// the caller named one.
function sourceOf(options: WikiLinksOptions): string {
  const page = options.selfTitle !== undefined ? ` (on "${options.selfTitle}")` : "";
  const owner = options.key === "" ? options.section : `${options.section}/${options.key}`;
  return `${owner}${page}`;
}

const WIKI_LINK = /\[\[([^\]]+)\]\]/g;

// Splits one text node on its `[[...]]` targets, each resolved to a link; an
// unresolved target stays as the text between the brackets and warns.
function expandWikiLinks(node: Text, options: WikiLinksOptions): PhrasingContent[] | null {
  const value = node.value;
  WIKI_LINK.lastIndex = 0;
  if (!WIKI_LINK.test(value)) return null;
  WIKI_LINK.lastIndex = 0;

  const out: PhrasingContent[] = [];
  let last = 0;
  let match: RegExpExecArray | null;
  while ((match = WIKI_LINK.exec(value)) !== null) {
    const target = match[1] ?? "";
    if (match.index > last) out.push({ type: "text", value: value.slice(last, match.index) });
    last = match.index + match[0].length;

    const hashAt = target.indexOf("#");
    const name = (hashAt === -1 ? target : target.slice(0, hashAt)).trim();
    const hash = hashAt === -1 ? "" : target.slice(hashAt);
    const page = resolvePageRef(options.pages ?? [], name, (slugs) => {
      options.warnings.push(`ambiguous wiki link to "${name}" in ${sourceOf(options)}: ${slugs.join(", ")}`);
    });
    if (page === null) {
      const hidden = (options.hiddenTitles ?? []).some((title) => normalizeTitle(title) === normalizeTitle(name));
      if (!hidden) (options.broken ?? options.warnings).push(`broken wiki link to "${name}" in ${sourceOf(options)}`);
      out.push({ type: "text", value: name });
      continue;
    }
    out.push({
      type: "link",
      url: hrefFor(options, page.slug, hash),
      children: [{ type: "text", value: name }]
    });
  }
  if (last < value.length) out.push({ type: "text", value: value.slice(last) });
  return out;
}

export function wikiLinks(options: WikiLinksOptions) {
  return (tree: Root): void => {
    visit(tree, "link", (node, index, parent) => {
      const url = node.url;
      if (url.startsWith("/") && options.routes !== undefined) {
        const hashAt = url.indexOf("#");
        const target = hashAt === -1 ? url : url.slice(0, hashAt);
        const fragment = hashAt === -1 ? "" : url.slice(hashAt + 1);
        const ids = options.routes.get(target);
        const found = ids !== undefined && (fragment === "" || ids === null || ids.has(fragment));
        if (!found) {
          (options.broken ?? options.warnings).push(`broken wiki link to "${url}" in ${sourceOf(options)}`);
          if (parent !== undefined && index !== undefined) parent.children.splice(index, 1, ...node.children);
        }
        return;
      }
      if (options.resolveLink !== undefined && !HAS_SCHEME.test(url) && !url.startsWith("#") && !url.startsWith("/")) {
        const resolved = options.resolveLink(url);
        if (resolved !== null) node.url = resolved;
        else if (parent !== undefined && index !== undefined) parent.children.splice(index, 1, ...node.children);
        return;
      }
      if (HAS_SCHEME.test(url) || url.startsWith("#") || url.startsWith("/") || url.includes("/")) {
        return;
      }

      const hashAt = url.indexOf("#");
      const page = hashAt === -1 ? url : url.slice(0, hashAt);
      const hash = hashAt === -1 ? "" : url.slice(hashAt);

      if (!options.validSlugs.has(page)) {
        (options.broken ?? options.warnings).push(`broken wiki link to "${page}" in ${sourceOf(options)}`);
        if (parent !== undefined && index !== undefined) {
          parent.children.splice(index, 1, ...node.children);
        }
        return;
      }

      node.url = hrefFor(options, page, hash);
    });

    visit(tree, "text", (node: Text, index, parent) => {
      if (index === undefined || parent === undefined || parent.type === "link") return;
      const replacement = expandWikiLinks(node, options);
      if (replacement !== null) parent.children.splice(index, 1, ...(replacement as never[]));
    });
  };
}
