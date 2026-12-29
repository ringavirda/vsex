// rehype plugin: the first time a known block, item, structure or mechanic
// name appears in a section's prose it becomes a link to that page. A section
// runs from one heading to the next; headings, code, existing links and the
// page's own name are left alone.
import type { Element, ElementContent, Root, Text } from "hast";
import { normalizeTitle } from "./wikiLinks.js";
import type { PageKind, PageRef } from "./pages.js";
import type { Section } from "./sources.js";

export interface AutoLinkOptions {
  section: Section;
  key: string;
  pages?: PageRef[];
  selfTitle?: string;
  // Titles a key's writers keep out of prose, in `_groups.md`, beyond the
  // ordinary words seeded below.
  nolink?: string[];
}

// Only the pages that name a thing: a wiki page's title is prose of its own
// and reads as a false match.
const LINKABLE: PageKind[] = ["block", "megablock", "item", "structure", "mechanic"];

// A shorter name is a word of ordinary prose more often than a block's name.
const MIN_LENGTH = 4;

// One-word titles that are ordinary words: a mod names a block "Charge" and
// the prose then says "a rich charge blows easily", which is not a link. The
// writers add to this in the key's own `_groups.md`.
const NEVER_LINKED = ["Charge", "Slag", "Forming", "Die", "Gear", "Pattern", "Diagram"];

function isOneWord(title: string): boolean {
  return !/\s/.test(title.trim());
}

// A generated table (a recipe, a structure's materials, a schematic legend)
// carries the links it means to carry; prose is what auto-links belong in.
const SKIP_TAGS = new Set(["a", "code", "pre", "kbd", "figure", "table"]);

// The generator's own prose outside a table: a recipe's totals and lines, the
// variants a cell stands for, the note under a section, the per-state
// descriptions. Each already names and links what it means, and a name it
// prints is part of a longer one as often as not.
const SKIP_CLASSES = new Set([
  "recipe-total",
  "recipe-line",
  "recipe-variants",
  "recipe-note",
  "description-states"
]);
const HEADING_TAG = /^h[1-6]$/;

// The class names of one element, however hast carries them.
function classesOf(element: Element): string[] {
  const value: unknown = element.properties?.["className"];
  if (Array.isArray(value)) return value.map((entry) => String(entry));
  return typeof value === "string" ? value.split(/\s+/) : [];
}

function isGenerated(element: Element): boolean {
  return classesOf(element).some((name) => SKIP_CLASSES.has(name));
}

function escapeRegex(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

interface Candidate {
  title: string;
  slug: string;
  // Set on a one-word title, which links only where the prose spells it as
  // the page does.
  exactCase: boolean;
}

// The names to look for, longest first, so a regex alternation prefers the
// longest name that starts at a given position.
function candidates(options: AutoLinkOptions): Candidate[] {
  const own = options.selfTitle !== undefined ? normalizeTitle(options.selfTitle) : null;
  const denied = new Set(
    [...NEVER_LINKED, ...(options.nolink ?? [])].map((title) => normalizeTitle(title))
  );
  const seen = new Set<string>();
  const found: Candidate[] = [];
  for (const page of options.pages ?? []) {
    if (!LINKABLE.includes(page.kind)) continue;
    if (page.title.length < MIN_LENGTH) continue;
    const normalized = normalizeTitle(page.title);
    if (normalized === own || seen.has(normalized) || denied.has(normalized)) continue;
    seen.add(normalized);
    found.push({ title: page.title, slug: page.slug, exactCase: isOneWord(page.title) });
  }
  return found.sort((a, b) => b.title.length - a.title.length);
}

function anchor(section: Section, key: string, slug: string, text: string): Element {
  return {
    type: "element",
    tagName: "a",
    properties: { href: `/${section}/${key}/${slug}/`, className: ["auto-link"] },
    children: [{ type: "text", value: text }]
  };
}

export function autoLinks(options: AutoLinkOptions) {
  const names = candidates(options);
  if (names.length === 0) return (): void => undefined;
  // The words of a name are joined by `\s+`, so a name a source line wrap has
  // split still links and keeps the break it came with.
  const pattern = new RegExp(
    `(?<![\\w-])(${names.map((name) => escapeRegex(name.title).replace(/\s+/g, "\\s+")).join("|")})(?![\\w-])`,
    "gi"
  );
  const byName = new Map(names.map((name) => [normalizeTitle(name.title), name]));
  // Where the page's own name stands in a run of prose: a shorter name inside
  // one of those spans is part of this page's name, not another page's ("Hot
  // blast" within "Hot blast furnace" on the Hot blast furnace page).
  const ownName =
    options.selfTitle !== undefined && options.selfTitle.trim() !== ""
      ? new RegExp(`(?<![\\w-])${escapeRegex(options.selfTitle)}(?![\\w-])`, "gi")
      : null;

  const ownSpans = (value: string): [number, number][] => {
    if (ownName === null) return [];
    ownName.lastIndex = 0;
    const spans: [number, number][] = [];
    let found: RegExpExecArray | null;
    while ((found = ownName.exec(value)) !== null) spans.push([found.index, found.index + found[0].length]);
    return spans;
  };

  return (tree: Root): void => {
    // One set per section, cleared at every heading: a name links once
    // between two headings, not once per page.
    let used = new Set<string>();

    const linkText = (node: Text): ElementContent[] | null => {
      pattern.lastIndex = 0;
      const value = node.value;
      const spans = ownSpans(value);
      const out: ElementContent[] = [];
      let last = 0;
      let match: RegExpExecArray | null;
      while ((match = pattern.exec(value)) !== null) {
        const text = match[1] ?? "";
        const normalized = normalizeTitle(text);
        const name = byName.get(normalized);
        if (name === undefined || used.has(normalized)) continue;
        // A one-word title that is also an ordinary word links only where the
        // prose spells it as the page does.
        if (name.exactCase && text !== name.title) continue;
        const at = match.index;
        if (spans.some(([from, to]) => at >= from && at + text.length <= to)) continue;
        used.add(normalized);
        if (match.index > last) out.push({ type: "text", value: value.slice(last, match.index) });
        out.push(anchor(options.section, options.key, name.slug, text));
        last = match.index + text.length;
      }
      if (out.length === 0) return null;
      if (last < value.length) out.push({ type: "text", value: value.slice(last) });
      return out;
    };

    const walk = (parent: Root | Element, skip: boolean): void => {
      const children = parent.children;
      for (let index = 0; index < children.length; index++) {
        const child = children[index];
        if (child === undefined) continue;
        if (child.type === "element") {
          const heading = HEADING_TAG.test(child.tagName);
          if (heading) used = new Set<string>();
          walk(child, skip || heading || SKIP_TAGS.has(child.tagName) || isGenerated(child));
          continue;
        }
        if (child.type !== "text" || skip) continue;
        const replacement = linkText(child);
        if (replacement === null) continue;
        children.splice(index, 1, ...(replacement as never[]));
        index += replacement.length - 1;
      }
    };

    walk(tree, false);
  };
}
