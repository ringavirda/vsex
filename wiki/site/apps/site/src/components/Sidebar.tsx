import { useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { NavNode, PageIndex, Section } from "@exwiki/content";
import { activeTab, guideOrder, hasKindTabs, PLANT_SLUG, sidebarOrder } from "../navOrder.js";
import { pageHref } from "../pageHref.js";
import { IconChevron } from "../icons.js";

interface SidebarProps {
  index: PageIndex;
  section: Section;
  currentSlug?: string;
  // What the page is when it is no page of a tab: a kind's index page by the kind's id, or `library`. The sidebar
  // then lists that kind's groups, or every kind's, and the home line is not the current one.
  view?: string;
}

// The top-level titles `groupedNav` gives the generated kind groups, in the
// order it writes them. Anything ahead of the first of these in a key's own
// nav is the hand-written Start section, which opens by default.
const KIND_GROUPS = [STRINGS.groups.mechanics, STRINGS.groups.structures, STRINGS.groups.blocks, STRINGS.groups.items];

// Whether `slug` is `node`'s own, or lies somewhere under it.
function containsSlug(node: NavNode, slug: string | undefined): boolean {
  if (slug === undefined) return false;
  if (node.slug === slug) return true;
  return node.children.some((child) => containsSlug(child, slug));
}

// Whether `node` is a page of its own, in the key or outside it, and not a group.
function isLink(node: NavNode): boolean {
  return node.slug !== undefined || node.route !== undefined;
}

// A group's remembered open state. Null when storage has nothing under `key`,
// or throws (a private tab, a full quota) - the caller falls back to the
// group's own default then.
function readOpen(key: string): boolean | null {
  try {
    const raw = window.localStorage.getItem(key);
    return raw === null ? null : raw === "1";
  } catch {
    return null;
  }
}

function writeOpen(key: string, open: boolean): void {
  try {
    window.localStorage.setItem(key, open ? "1" : "0");
  } catch {
    // No storage to persist to: the toggle still works for this render.
  }
}

// The entries of `nodes` that match `words`, with the groups above them. An
// entry whose own title matches keeps everything under it.
function filterNodes(nodes: NavNode[], words: string[]): NavNode[] {
  return nodes.flatMap((node) => {
    const title = node.title.toLowerCase();
    if (words.every((word) => title.includes(word))) return [node];
    const children = filterNodes(node.children, words);
    return children.length > 0 ? [{ ...node, children }] : [];
  });
}

interface GroupProps {
  title: string;
  // Held open and not togglable while the filter narrows the list.
  filtering: boolean;
  storageKey: string;
  defaultOpen: boolean;
  children: ReactNode;
}

// One collapsible section of the sidebar: a toggle button as its title, its
// list underneath while open. The open state starts from `localStorage`
// under `storageKey`, else `defaultOpen`; every toggle after that is written
// back under the same key.
function Group({ title, filtering, storageKey, defaultOpen, children }: GroupProps) {
  const [stored, setOpen] = useState(() => readOpen(storageKey) ?? defaultOpen);
  const open = filtering || stored;

  return (
    <div className="sidebar-group">
      <button
        type="button"
        className="sidebar-group-title"
        aria-expanded={open}
        onClick={() =>
          !filtering &&
          setOpen((value) => {
            const next = !value;
            writeOpen(storageKey, next);
            return next;
          })
        }
      >
        <IconChevron className={open ? "sidebar-group-icon open" : "sidebar-group-icon"} />
        {title}
      </button>
      {open && children}
    </div>
  );
}

interface SidebarListProps {
  nodes: NavNode[];
  section: Section;
  mod: string;
  currentSlug?: string;
  // The storage key of the group this list sits in, so a nested folder group
  // gets a key of its own beneath it.
  storageBase: string;
  startsOpen: (node: NavNode) => boolean;
  filtering: boolean;
}

function SidebarList({ nodes, section, mod, currentSlug, storageBase, startsOpen, filtering }: SidebarListProps) {
  return (
    <ul>
      {nodes.map((node, i) => {
        const key = node.slug ?? node.route ?? `${node.title}-${i}`;
        if (isLink(node)) {
          return (
            <li key={key}>
              <Link
                to={node.route ?? pageHref(section, mod, node.slug ?? "")}
                aria-current={node.slug !== undefined && node.slug === currentSlug ? "page" : undefined}
              >
                {node.title}
              </Link>
              {node.children.length > 0 && (
                <SidebarList
                  nodes={node.children}
                  section={section}
                  mod={mod}
                  currentSlug={currentSlug}
                  storageBase={`${storageBase}.${node.title}`}
                  startsOpen={(child) => containsSlug(child, currentSlug)}
                  filtering={filtering}
                />
              )}
            </li>
          );
        }
        const storageKey = `${storageBase}.${node.title}`;
        return (
          <li key={key}>
            <Group title={node.title} filtering={filtering} storageKey={storageKey} defaultOpen={startsOpen(node)}>
              <SidebarList
                nodes={node.children}
                section={section}
                mod={mod}
                currentSlug={currentSlug}
                storageBase={storageKey}
                startsOpen={(child) => containsSlug(child, currentSlug)}
                filtering={filtering}
              />
            </Group>
          </li>
        );
      })}
    </ul>
  );
}

// A key's nav, top-level groups as blocks: Start and the parsed `_Sidebar.md`
// groups, then Mechanics, Structures, Blocks and Items. A top-level entry
// that is a page of its own renders as one link. Every group - top-level or a
// kind's folder - is a collapsible section: the one holding the current page,
// and its ancestors, start open; Start starts open too, except on a key with kind tabs, where a group
// is open only when it holds the current page; every other starts
// collapsed, remembered per key in `localStorage` after that. The Guide tab of a
// key with goals lists them all open, its steps numbered. The filter box
// above the list narrows it to the entries whose titles hold every word typed,
// their sections held open; Esc or an empty box brings the list back as it was.
export function Sidebar({ index, section, currentSlug, view }: SidebarProps) {
  const [query, setQuery] = useState("");
  const words = query.toLowerCase().split(/\s+/).filter(Boolean);
  const filtering = words.length > 0;
  const viewTab = index.tabs?.find((candidate) => candidate.id === view);
  const kindTabs = hasKindTabs(index);
  const tab =
    viewTab ??
    activeTab(index, currentSlug) ??
    (currentSlug === PLANT_SLUG ? index.tabs?.find((candidate) => candidate.id === "guide") : undefined);
  const guide = kindTabs && tab?.id === "guide" ? guideOrder(index) : undefined;
  const full = guide ?? (viewTab !== undefined ? viewTab.nav : sidebarOrder(index, currentSlug));
  const order = filtering ? filterNodes(full, words) : full;
  const storageBase = `exwiki.sidebar.${section}.${index.key}${tab === undefined ? "" : `.${tab.id}`}`;
  const firstKindIndex = order.findIndex((group) => KIND_GROUPS.includes(group.title));
  const clearOnEscape = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Escape") setQuery("");
  };

  return (
    <nav className={guide === undefined ? "sidebar" : "sidebar guide-sidebar"} aria-label="Wiki pages">
      {kindTabs && (
        <Link
          className="sidebar-home"
          to={pageHref(section, index.key, "")}
          aria-current={currentSlug === undefined && view === undefined ? "page" : undefined}
        >
          {index.title}
        </Link>
      )}
      <input
        type="search"
        className="sidebar-filter"
        aria-label={STRINGS.ui.filterPages}
        placeholder={STRINGS.ui.filterPages}
        value={query}
        onChange={(event) => setQuery(event.target.value)}
        onKeyDown={clearOnEscape}
      />
      {order.map((group, i) =>
        isLink(group) ? (
          <div className="sidebar-group" key={group.slug === "" ? group.title : (group.slug ?? group.route)}>
            <SidebarList
              nodes={[group]}
              section={section}
              mod={index.key}
              currentSlug={currentSlug}
              storageBase={storageBase}
              startsOpen={(child) => containsSlug(child, currentSlug)}
              filtering={filtering}
            />
          </div>
        ) : (
          <Group
            key={`${group.title}-${i}`}
            title={group.title}
            filtering={filtering}
            storageKey={`${storageBase}.${group.title}`}
            defaultOpen={
              guide !== undefined ||
              (kindTabs
                ? containsSlug(group, currentSlug)
                : firstKindIndex === -1 || i < firstKindIndex || containsSlug(group, currentSlug))
            }
          >
            <SidebarList
              nodes={group.children}
              section={section}
              mod={index.key}
              currentSlug={currentSlug}
              storageBase={`${storageBase}.${group.title}`}
              startsOpen={(child) => containsSlug(child, currentSlug)}
              filtering={filtering}
            />
          </Group>
        )
      )}
    </nav>
  );
}
