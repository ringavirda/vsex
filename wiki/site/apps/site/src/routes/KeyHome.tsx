import { Link, useParams } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { PageIndex, Section } from "@exwiki/content";
import { index, pageHtml } from "../content.js";
import { KeyTabs } from "../components/KeyTabs.js";
import { Sidebar } from "../components/Sidebar.js";
import { Breadcrumbs } from "../components/Breadcrumbs.js";
import { Article } from "../components/Article.js";
import { WikiFrame } from "../components/WikiFrame.js";
import { HomeMap } from "../components/HomeMap.js";
import { Notice } from "../components/Notice.js";
import { stagesOf } from "../components/GuideGrid.js";
import { SECTION_META } from "../sectionMeta.js";
import { hasKindTabs } from "../navOrder.js";
import { pageHref } from "../pageHref.js";
import { SearchMarks } from "../components/SearchMarks.js";
import { useDocumentTitle } from "../useDocumentTitle.js";
import { NotFound } from "./NotFound.js";

// The page a mod keeps for server owners, linked from its home when it has one.
const SERVER_SETTINGS = "mechanics/server-settings";

function ReleaseLine({ status }: { status: NonNullable<PageIndex["status"]> }) {
  const words = STRINGS.release;
  const needs = [
    words.game.replace("{version}", status.game),
    ...status.needs.map((need) => `${need.mod} ${need.version}`)
  ];
  return (
    <p className="key-status" data-pagefind-ignore="">
      {status.download === null ? <strong>{words.testing}.</strong> : <a href={status.download}>{words.download}</a>}{" "}
      {words.version.replace("{version}", status.version)} {words.needs.replace("{list}", needs.join(words.and))}
    </p>
  );
}

// A version's or a mod's own home: its Home page and the sidebar, nothing
// generated. A mod with kind tabs and a guide shows its picture map at the full
// width in place of the Home text; any other key leaves the reader to the writer's own contents
// section on that page.
export function KeyHome({ section }: { section: Section }) {
  const { key } = useParams();
  const pageIndex = key !== undefined ? index(section, key) : undefined;
  useDocumentTitle(`Home - ${key ?? ""} - exmods wiki`);

  if (key === undefined || pageIndex === undefined) return <NotFound />;

  const home = pageIndex.pages.find((page) => page.slug === "Home");
  const oldWorlds = STRINGS.oldWorlds[`${section}/${pageIndex.key}`];
  const mapped = hasKindTabs(pageIndex) && stagesOf(pageIndex).length > 0;

  return (
    <>
      <KeyTabs index={pageIndex} />
      <WikiFrame sidebar={<Sidebar index={pageIndex} section={section} />} {...(mapped ? { wide: true } : {})} indexed>
        <div className="key-home">
          <Breadcrumbs
            items={[
              { label: SECTION_META[section].title, to: `/${section}/` },
              { label: pageIndex.title }
            ]}
          />
          <h1>{pageIndex.title}</h1>
          {pageIndex.status !== undefined && <ReleaseLine status={pageIndex.status} />}
          {section === "current" && <Notice />}
          {oldWorlds !== undefined && (
            <p className="key-roadmap">
              <Link to={oldWorlds.to}>{oldWorlds.link}</Link>
            </p>
          )}
          {pageIndex.pages.some((page) => page.slug === "Roadmap") && (
            <p className="key-roadmap">
              <Link to={pageHref(section, pageIndex.key, "Roadmap")}>{STRINGS.front.roadmapLink}</Link>
            </p>
          )}
          {pageIndex.pages.some((page) => page.slug === SERVER_SETTINGS) && (
            <p className="key-roadmap key-server">
              <Link to={pageHref(section, pageIndex.key, SERVER_SETTINGS)}>{STRINGS.front.serverLink}</Link>
            </p>
          )}
          {home !== undefined && !mapped && <Article html={pageHtml(home, section, key)} source={home.source} />}
          {mapped && (
            <div data-pagefind-ignore="">
              <HomeMap index={pageIndex} />
            </div>
          )}
          <SearchMarks mods={[`${section}/${key}`]} kind="wiki" slug="Home" title={pageIndex.title} />
        </div>
      </WikiFrame>
    </>
  );
}
