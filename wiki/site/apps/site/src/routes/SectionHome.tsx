import { Link } from "react-router-dom";
import type { Section } from "@exwiki/content";
import { STRINGS } from "@exwiki/content/strings";
import { formatCounts, index, keys, plannedMods, sectionPages } from "../content.js";
import { PlannedMods } from "../components/PlannedMods.js";
import { Successor } from "../components/Successor.js";
import { SECTION_META } from "../sectionMeta.js";
import { useDocumentTitle } from "../useDocumentTitle.js";

export function SectionHome({ section }: { section: Section }) {
  const meta = SECTION_META[section];
  const sectionKeys = keys(section);
  const planned = plannedMods(section);
  const pages = sectionPages(section).filter((page) => page.kind !== "planned");
  useDocumentTitle(`${meta.title} - exmods wiki`);

  return (
    <main className="section-home">
      <h1>{meta.title}</h1>
      {pages.length > 0 && (
        <ul className="section-pages">
          {pages.map((page) => (
            <li key={page.slug}>
              <Link to={`/${section}/${page.slug}/`}>{page.title}</Link>
            </li>
          ))}
        </ul>
      )}
      {sectionKeys.length > 0 && (
        <ul className="section-cards">
          {sectionKeys.map((key) => {
            const pageIndex = index(section, key);
            const title = pageIndex?.title ?? key;
            const hasHome = pageIndex?.pages.some((page) => page.slug === "Home") ?? false;
            const line = STRINGS.front.lines[`${section}/${key}`] ?? pageIndex?.summary ?? null;
            const body = (
              <>
                <span className="section-card-logo">
                  {pageIndex?.logo !== null && pageIndex?.logo !== undefined ? (
                    <img src={pageIndex.logo} alt="" width={56} height={56} />
                  ) : (
                    <span className="section-card-tile">{key}</span>
                  )}
                </span>
                <span className="section-card-body">
                  <span className="section-card-name">{title}</span>
                  <span className="section-card-key">{key}</span>
                  {line !== null && <span className="section-card-summary">{line}</span>}
                  {pageIndex !== undefined && formatCounts(pageIndex.counts) !== "" && (
                    <span className="section-card-counts">{formatCounts(pageIndex.counts)}</span>
                  )}
                </span>
              </>
            );
            return (
              <li key={key} className="section-card">
                {hasHome ? (
                  <Link to={`/${section}/${key}/`} aria-label={title}>
                    {body}
                  </Link>
                ) : (
                  <span className="section-card-disabled">{body}</span>
                )}
                <Successor id={`${section}/${key}`} />
              </li>
            );
          })}
        </ul>
      )}
      {planned.length > 0 && (
        <>
          <PlannedMods pages={planned} heading="h2" />
          <p className="section-note">
            <Link to="/current/iiex/Roadmap/">{STRINGS.planned.roadmap}</Link>
          </p>
        </>
      )}
    </main>
  );
}
