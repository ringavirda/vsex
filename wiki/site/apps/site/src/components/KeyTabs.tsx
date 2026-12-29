import { Fragment, useEffect, useRef } from "react";
import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { PageIndex } from "@exwiki/content";
import { activeTab, hasKindTabs } from "../navOrder.js";
import { FAULTS_SLUG } from "../searchRank.js";
import { libraryHref, pageHref, tabHref } from "../pageHref.js";

interface KeyTabsProps {
  index: PageIndex;
  currentSlug?: string;
  // The tab the page is on when it is no page of a tab: a kind's index page by the kind's id, or `library`.
  view?: string;
}

// The row of a tabbed key's sections above the wiki frame; nothing on a key
// without tabs. The tab holding the current page, or the Wiki on the key's
// home, is the current one. A key with kind tabs starts the row with its
// emblem and name, a tab to its home, gives the faults page a tab of its own
// and ends it, set apart on the right, with the Design tab and the Library
// inside the key.
export function KeyTabs({ index, currentSlug, view }: KeyTabsProps) {
  const row = useRef<HTMLElement>(null);
  // Below 800px the row scrolls sideways: the current tab is brought to its middle, the page left where it is.
  useEffect(() => {
    const nav = row.current;
    const current = nav?.querySelector('[aria-current="page"]');
    if (!nav || !current) return;
    const box = current.getBoundingClientRect();
    nav.scrollLeft += box.left - nav.getBoundingClientRect().left - (nav.clientWidth - box.width) / 2;
  }, [index, currentSlug, view]);
  if (index.tabs === undefined) return null;
  const kinds = hasKindTabs(index);
  const faults = kinds ? index.pages.find((page) => page.slug === FAULTS_SLUG) : undefined;
  const onFaults = faults !== undefined && view === undefined && currentSlug === FAULTS_SLUG;
  const active = onFaults ? undefined : view !== undefined ? index.tabs.find((tab) => tab.id === view) : activeTab(index, currentSlug);
  const atHome = kinds && view === undefined && currentSlug === undefined;

  const faultsTab = faults !== undefined && (
    <Link to={pageHref(index.section, index.key, faults.slug)} aria-current={onFaults ? "page" : undefined}>
      {faults.title}
    </Link>
  );

  return (
    <nav ref={row} className="key-tabs" aria-label="Sections">
      {kinds && (
        <Link
          className="key-home-tab"
          to={pageHref(index.section, index.key, "")}
          aria-current={atHome ? "page" : undefined}
        >
          {index.logo !== null && <img src={index.logo} alt="" width={22} height={22} />}
          {index.title}
        </Link>
      )}
      {index.tabs.map((tab) => (
        <Fragment key={tab.id}>
          {tab.id === "design" && faultsTab}
          <Link
            to={tabHref(index.section, index.key, tab)}
            aria-current={tab === active ? "page" : undefined}
            {...(kinds && tab.id === "design" ? { className: "set-apart" } : {})}
          >
            {tab.title}
          </Link>
        </Fragment>
      ))}
      {!index.tabs.some((tab) => tab.id === "design") && faultsTab}
      {kinds && (
        <Link
          to={libraryHref(index.section, index.key)}
          aria-current={view === "library" ? "page" : undefined}
          {...(index.tabs.some((tab) => tab.id === "design") ? {} : { className: "set-apart" })}
        >
          {STRINGS.pageTable.tabs.library}
        </Link>
      )}
    </nav>
  );
}
