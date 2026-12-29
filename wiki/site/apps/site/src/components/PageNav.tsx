import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { NavNode, Section } from "@exwiki/content";
import { pageHref } from "../pageHref.js";

interface PageNavProps {
  prev?: NavNode;
  next?: NavNode;
  section: Section;
  mod: string;
}

export function PageNav({ prev, next, section, mod }: PageNavProps) {
  if (prev === undefined && next === undefined) return null;
  return (
    <nav data-pagefind-ignore="" className="page-nav" aria-label="Page">
      {prev?.slug !== undefined ? (
        <Link to={pageHref(section, mod, prev.slug)} rel="prev">
          {STRINGS.ui.previous}: {prev.title}
        </Link>
      ) : (
        <span />
      )}
      {next?.slug !== undefined ? (
        <Link to={pageHref(section, mod, next.slug)} rel="next">
          {STRINGS.ui.next}: {next.title}
        </Link>
      ) : (
        <span />
      )}
    </nav>
  );
}
