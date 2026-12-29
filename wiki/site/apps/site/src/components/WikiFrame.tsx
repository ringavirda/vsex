import { useEffect, useState } from "react";
import type { ReactNode } from "react";
import { useLocation } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import { IconChevron } from "../icons.js";

interface WikiFrameProps {
  sidebar: ReactNode;
  // The page's card, in the right column from 1100px and above the article
  // below it.
  card?: ReactNode;
  toc?: ReactNode;
  // The article takes the whole width beside the sidebar: no right column.
  wide?: boolean;
  // The search index takes the article's text; a page without it is not found by a search.
  indexed?: boolean;
  children: ReactNode;
}

// The three-column wiki layout (sidebar, article, card or on-page headings),
// down to one column below 800px, where the sidebar hides behind a "Contents"
// button above the article; the panel closes when the route changes.
export function WikiFrame({ sidebar, card, toc, wide, indexed, children }: WikiFrameProps) {
  const [open, setOpen] = useState(false);
  const { pathname } = useLocation();

  useEffect(() => {
    setOpen(false);
  }, [pathname]);

  return (
    <div className={["wiki", card !== undefined ? "has-card" : "", wide === true ? "wide" : ""].filter(Boolean).join(" ")}>
      <button
        type="button"
        className="contents-toggle"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
      >
        {STRINGS.ui.contents}
        <IconChevron className={open ? "contents-toggle-icon open" : "contents-toggle-icon"} />
      </button>
      <div className={open ? "sidebar-panel open" : "sidebar-panel"}>{sidebar}</div>
      {card !== undefined && <div className="wiki-card">{card}</div>}
      <article className="wiki-page" {...(indexed === true ? { "data-pagefind-body": "" } : {})}>
        {children}
      </article>
      {toc}
    </div>
  );
}
