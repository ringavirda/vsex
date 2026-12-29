import { Link, useParams } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { NavNode, PageKind, Section } from "@exwiki/content";
import { citing, index, keys, pageHtml, plannedMods, sectionNav, sectionPages } from "../content.js";
import { SearchMarks } from "../components/SearchMarks.js";
import { Breadcrumbs } from "../components/Breadcrumbs.js";
import { Toc } from "../components/Toc.js";
import { Article } from "../components/Article.js";
import { WikiFrame } from "../components/WikiFrame.js";
import { SECTION_META } from "../sectionMeta.js";
import { useDocumentTitle } from "../useDocumentTitle.js";
import { NotFound } from "./NotFound.js";

// The group a page belongs to, shown as its own breadcrumb and indexed as the
// search result's kind.
const KIND_LABEL: Partial<Record<PageKind, string>> = STRINGS.kinds;

function NavGroups({ section, nav, slug }: { section: Section; nav: NavNode[]; slug: string }) {
  return (
    <nav className="sidebar" aria-label="Section pages">
      {nav.map((group) => (
        <details
          className="sidebar-group"
          key={group.title}
          open={group.children.some((entry) => entry.slug === slug) || undefined}
        >
          <summary className="sidebar-group-title">{group.title}</summary>
          <ul>
            {group.children.map((entry) => (
              <li key={entry.slug}>
                <Link to={`/${section}/${entry.slug}/`} aria-current={entry.slug === slug ? "page" : undefined}>
                  {entry.title}
                </Link>
              </li>
            ))}
          </ul>
        </details>
      ))}
    </nav>
  );
}

// A Library page routed as `/library/<prefix><param>/`; `prefix` is the slug
// folder the route stands for (`notes/`).
export function LibraryPage({ prefix }: { prefix: string }) {
  const params = useParams();
  return <SectionPage section="library" slug={`${prefix}${params.slug ?? params.id ?? ""}`} />;
}

// The sidebar of a planned mod's page: the planned mods, then the keys under their heading.
function plannedNav(section: Section): NavNode[] | undefined {
  const planned = plannedMods(section);
  if (planned.length === 0) return undefined;
  const entry = (slug: string, title: string): NavNode => ({ slug, title, children: [] });
  return [
    { title: STRINGS.planned.title, children: planned.map((page) => entry(page.slug, page.title)) },
    { title: STRINGS.planned.later, children: keys(section).map((key) => entry(key, index(section, key)?.title ?? key)) }
  ];
}

// A page of the section itself rather than of one key (the current mods'
// recent changes, their changelog, a Library book or note). The sidebar lists
// the section's pages, then its keys; a section with its own nav shows that
// instead and no keys, and a planned mod's page groups both.
export function SectionPage({ section, slug }: { section: Section; slug: string }) {
  const pages = sectionPages(section);
  const nav = sectionNav(section) ?? plannedNav(section);
  const page = pages.find((candidate) => candidate.slug === slug);
  const meta = SECTION_META[section];
  useDocumentTitle(`${page?.title ?? "Not found"} - ${meta.title} - exmods wiki`);

  if (page === undefined) return <NotFound />;

  const kindLabel = KIND_LABEL[page.kind];

  const sidebar = nav !== undefined ? (
    <NavGroups section={section} nav={nav} slug={slug} />
  ) : (
    <nav className="sidebar" aria-label="Section pages">
      <div className="sidebar-group">
        <ul>
          {pages.map((entry) => (
            <li key={entry.slug}>
              <Link to={`/${section}/${entry.slug}/`} aria-current={entry.slug === slug ? "page" : undefined}>
                {entry.title}
              </Link>
            </li>
          ))}
        </ul>
      </div>
      <div className="sidebar-group">
        <ul>
          {keys(section).map((key) => (
            <li key={key}>
              <Link to={`/${section}/${key}/`}>{index(section, key)?.title ?? key}</Link>
            </li>
          ))}
        </ul>
      </div>
    </nav>
  );

  return (
    <>
      <WikiFrame sidebar={sidebar} toc={<Toc headings={page.headings} />} indexed>
        <Breadcrumbs
          items={[
            { label: meta.title, to: `/${section}/` },
            ...(kindLabel !== undefined ? [{ label: kindLabel, meta: "kind" }] : []),
            { label: page.title }
          ]}
        />
        <h1>{page.title}</h1>
        <Article html={pageHtml(page, section, null)} source={page.source} />
        <SearchMarks mods={section === "library" ? citing(slug) : []} kind={page.kind} slug={slug} title={page.title} />
      </WikiFrame>
    </>
  );
}
