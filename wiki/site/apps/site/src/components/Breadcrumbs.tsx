import { useEffect, useRef } from "react";
import { Link } from "react-router-dom";

export interface Crumb {
  label: string;
  to?: string;
  // A `data-pagefind-meta` key: the crumb's text becomes that field of the
  // page's search entry.
  meta?: string;
}

// Hides a crumb of which only its trailing separator is left in the scrolled line.
function trim(list: HTMLOListElement): void {
  const { left } = list.getBoundingClientRect();
  for (const item of list.querySelectorAll("li")) {
    // 16px: the "/" and its margin.
    const gone = list.scrollLeft > 0 && item.getBoundingClientRect().right - left < 16;
    item.style.visibility = gone ? "hidden" : "";
  }
}

// Section, key, kind, page, above an article's or a key home's h1. The last
// crumb is never a link, whether or not it carries a `to`.
export function Breadcrumbs({ items }: { items: Crumb[] }) {
  const list = useRef<HTMLOListElement>(null);
  // Where the trail is one scrolling line, it starts at its end.
  useEffect(() => {
    if (list.current === null) return;
    list.current.scrollLeft = list.current.scrollWidth;
    trim(list.current);
  }, [items]);
  return (
    <nav className="breadcrumbs" aria-label="Breadcrumb">
      <ol ref={list} onScroll={(e) => trim(e.currentTarget)}>
        {items.map((item, i) => (
          <li key={`${item.label}-${i}`} data-pagefind-meta={item.meta}>
            {i < items.length - 1 && item.to !== undefined ? (
              <Link to={item.to}>{item.label}</Link>
            ) : (
              <span aria-current={i === items.length - 1 ? "page" : undefined}>{item.label}</span>
            )}
          </li>
        ))}
      </ol>
    </nav>
  );
}
