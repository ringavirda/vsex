import { Link, Navigate, useParams } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { NavNode, PageKind, Section } from "@exwiki/content";
import { index, keys, pageHtml, page as pageOf } from "../content.js";
import { anchorMessages, messagesOf, quotedOf, SearchMarks } from "../components/SearchMarks.js";
import { FAULTS_SLUG } from "../searchRank.js";
import { KeyTabs } from "../components/KeyTabs.js";
import { Sidebar } from "../components/Sidebar.js";
import { PageNav } from "../components/PageNav.js";
import { Breadcrumbs, type Crumb } from "../components/Breadcrumbs.js";
import { Card, CardLines } from "../components/Card.js";
import { Toc } from "../components/Toc.js";
import { Article } from "../components/Article.js";
import { WikiFrame } from "../components/WikiFrame.js";
import { SECTION_META } from "../sectionMeta.js";
import { activeTab, hasKindTabs, sidebarOrder } from "../navOrder.js";
import { GuideBar } from "../components/GuideBar.js";
import { pageHref, tabHref } from "../pageHref.js";
import { useDocumentTitle } from "../useDocumentTitle.js";
import { NotFound } from "./NotFound.js";

interface WikiProps {
  section: Section;
}

// The group a page belongs to, shown as its own breadcrumb and indexed as the
// search result's kind. A plain wiki page has none.
const KIND_LABEL: Partial<Record<PageKind, string>> = { ...STRINGS.kinds, ...STRINGS.pageTable.kinds };

// The page of recipe marks, the same text under every mod that has recipes.
const NOTATION_SLUG = "notation";

// The mods that show the notation page, `<section>/<key>` each; the index holds the first one's copy for all of them.
function notationMods(): string[] {
  return (["current", "preview", "modders"] as const).flatMap((section) =>
    keys(section)
      .filter((key) => index(section, key)?.pages.some((page) => page.slug === NOTATION_SLUG) === true)
      .sort()
      .map((key) => `${section}/${key}`)
  );
}

function flattenNav(nodes: NavNode[]): NavNode[] {
  const out: NavNode[] = [];
  for (const node of nodes) {
    if (node.slug !== undefined) out.push(node);
    out.push(...flattenNav(node.children));
  }
  return out;
}

// Pages that take the whole width beside the sidebar: their graph and panels
// need it, and what a right column held goes under the article.
const WIDE_KINDS: ReadonlySet<PageKind> = new Set(["part", "material", "machine", "station"]);

export function Wiki({ section }: WikiProps) {
  const params = useParams();
  const key = params["key"];
  const slug = (params["*"] ?? "").replace(/\/$/, "");
  const pageIndex = key !== undefined ? index(section, key) : undefined;
  const page = pageIndex?.pages.find((candidate) => candidate.slug === slug);

  useDocumentTitle(`${page?.title ?? "Not found"} - ${key ?? ""} - exmods wiki`);

  const moved = pageIndex?.redirects?.[slug];
  if (key !== undefined && moved !== undefined && page === undefined) {
    return <Navigate to={moved.startsWith("/") ? moved : `/${section}/${key}/${moved}/`} replace />;
  }

  if (key === undefined || slug === "" || pageIndex === undefined || page === undefined) {
    return <NotFound />;
  }

  // The key's own index route is the one canonical Home; anyone who follows
  // an older link to /<key>/Home/ is sent there.
  if (slug === "Home") return <Navigate to={`/${section}/${key}/`} replace />;

  const flat = flattenNav(sidebarOrder(pageIndex, slug));
  const at = flat.findIndex((node) => node.slug === slug);
  const prev = at > 0 ? flat[at - 1] : undefined;
  const next = at !== -1 && at < flat.length - 1 ? flat[at + 1] : undefined;

  const versions =
    section === "modders" ? keys("modders").filter((version) => pageOf("modders", version, slug) !== undefined) : [];
  const withheld = section === "preview" && index("current", key)?.releases !== undefined;
  const kindLabel = KIND_LABEL[page.kind];
  const kindTab = hasKindTabs(pageIndex) ? activeTab(pageIndex, slug) : undefined;
  const crumbs: Crumb[] = [
    { label: SECTION_META[section].title, to: `/${section}/` },
    { label: pageIndex.title, to: `/${section}/${key}/` },
    ...(kindLabel !== undefined
      ? [
          {
            label: kindLabel,
            meta: "kind",
            ...(kindTab !== undefined ? { to: tabHref(section, key, kindTab) } : {})
          }
        ]
      : []),
    { label: page.title }
  ];

  // The right column: the card first when it has anything to show, the headings
  // list under it, or the headings list alone.
  const wide = WIDE_KINDS.has(page.kind);
  const headings = <Toc headings={page.headings} />;
  const drawn = page.card !== undefined && (page.card.facts !== undefined || page.card.groups.length > 0);
  const aside =
    wide ? undefined : drawn && page.card !== undefined ? (
      <>
        <Card card={page.card} section={section} mod={key} />
        {headings}
      </>
    ) : undefined;

  const html = pageHtml(page, section, key);
  const shownBy = slug === NOTATION_SLUG ? notationMods() : [`${section}/${key}`];

  return (
    <>
      <KeyTabs index={pageIndex} currentSlug={slug} />
      <WikiFrame
        sidebar={<Sidebar index={pageIndex} section={section} currentSlug={slug} />}
        indexed={shownBy[0] === `${section}/${key}`}
        {...(wide ? { wide: true } : aside !== undefined ? { card: aside } : { toc: headings })}
      >
        <Breadcrumbs items={crumbs} />
        {versions.length > 1 && (
          <nav className="version-switch" aria-label="Version">
            {versions.map((version) => (
              <Link
                key={version}
                to={`/modders/${version}/${slug}/`}
                aria-current={version === key ? "page" : undefined}
              >
                {version}
              </Link>
            ))}
          </nav>
        )}
        {page.kind === "guide" && <GuideBar index={pageIndex} slug={slug} />}
        <h1>{page.title}</h1>
        {withheld && (
          <p className="later-line">
            {STRINGS.later.line} <Link to={pageHref("current", key, "Roadmap")}>{STRINGS.later.link}</Link>
          </p>
        )}
        {page.version !== undefined && <p className="page-version">as of {page.version}</p>}
        <Article html={slug === FAULTS_SLUG ? anchorMessages(html) : html} source={page.source} comments={page.kind === "design"} />
        {wide && page.card !== undefined && page.card.groups.length > 0 && (
          <CardLines card={page.card} section={section} mod={key} />
        )}
        <PageNav prev={prev} next={next} section={section} mod={key} />
        <SearchMarks
          mods={shownBy}
          kind={page.kind}
          slug={slug}
          title={page.title}
          {...(slug === FAULTS_SLUG ? { says: messagesOf(html), quoted: quotedOf(html) } : {})}
        />
      </WikiFrame>
    </>
  );
}
