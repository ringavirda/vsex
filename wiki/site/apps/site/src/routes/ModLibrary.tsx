import { Link, useParams } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { Section } from "@exwiki/content";
import { index, pageHtml, sectionPages } from "../content.js";
import { KeyTabs } from "../components/KeyTabs.js";
import { Sidebar } from "../components/Sidebar.js";
import { Breadcrumbs } from "../components/Breadcrumbs.js";
import { Article } from "../components/Article.js";
import { Toc } from "../components/Toc.js";
import { WikiFrame } from "../components/WikiFrame.js";
import { SECTION_META } from "../sectionMeta.js";
import { hasKindTabs } from "../navOrder.js";
import { libraryHref, pageHref } from "../pageHref.js";
import { useDocumentTitle } from "../useDocumentTitle.js";
import { NotFound } from "./NotFound.js";

// A mod's library inside its frame: the books its pages cite, and a link to all of them. With a book id in the
// route it is that book, the Library's own page of it shown under the mod's tabs.
export function ModLibrary({ section }: { section: Section }) {
  const { key, id } = useParams();
  const pageIndex = key !== undefined ? index(section, key) : undefined;
  const books = sectionPages("library");
  const book = id !== undefined ? books.find((candidate) => candidate.slug === id) : undefined;
  useDocumentTitle(`${book?.title ?? STRINGS.pageTable.tabs.library} - ${key ?? ""} - exmods wiki`);

  if (key === undefined || pageIndex === undefined || !hasKindTabs(pageIndex)) return <NotFound />;
  if (id !== undefined && book === undefined) return <NotFound />;

  const crumbs = [
    { label: SECTION_META[section].title, to: `/${section}/` },
    { label: pageIndex.title, to: pageHref(section, key, "") },
    ...(book !== undefined
      ? [{ label: STRINGS.pageTable.tabs.library, to: libraryHref(section, key) }, { label: book.title }]
      : [{ label: STRINGS.pageTable.tabs.library }])
  ];
  const cited = (pageIndex.books ?? []).flatMap((slug) => books.filter((candidate) => candidate.slug === slug));

  return (
    <>
      <KeyTabs index={pageIndex} view="library" />
      <WikiFrame
        sidebar={<Sidebar index={pageIndex} section={section} view="library" />}
        {...(book !== undefined ? { toc: <Toc headings={book.headings} /> } : { wide: true })}
      >
        <Breadcrumbs items={crumbs} />
        <h1>{book?.title ?? STRINGS.pageTable.tabs.library}</h1>
        {book !== undefined ? (
          <Article html={pageHtml(book, "library", null)} source={book.source} />
        ) : (
          <div className="mod-library">
            <p>{cited.length > 0 ? STRINGS.pageTable.library.intro : STRINGS.pageTable.library.none}</p>
            {cited.length > 0 && (
              <ul>
                {cited.map((entry) => (
                  <li key={entry.slug}>
                    <Link to={libraryHref(section, key, entry.slug)}>{entry.title}</Link>
                  </li>
                ))}
              </ul>
            )}
            <p>
              <Link to="/library/">{STRINGS.pageTable.library.all}</Link>
            </p>
          </div>
        )}
      </WikiFrame>
    </>
  );
}
