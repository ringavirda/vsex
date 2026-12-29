import { STRINGS } from "@exwiki/content/strings";
import type { Heading } from "@exwiki/content";

// The on-page headings list at the article's right, from 1100px up. Empty
// for a page with no sub-headings (nothing renders).
export function Toc({ headings }: { headings: Heading[] }) {
  if (headings.length === 0) return null;
  return (
    <nav className="toc" aria-label={STRINGS.ui.onThisPage}>
      <span className="toc-title">{STRINGS.ui.onThisPage}</span>
      <ul>
        {headings.map((heading) => (
          <li key={heading.id} className={`toc-depth-${heading.depth}`}>
            <a href={`#${heading.id}`}>{heading.text}</a>
          </li>
        ))}
      </ul>
    </nav>
  );
}
