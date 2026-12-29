import { useParams } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { Section } from "@exwiki/content";
import { index } from "../content.js";
import { KeyTabs } from "../components/KeyTabs.js";
import { Sidebar } from "../components/Sidebar.js";
import { Breadcrumbs } from "../components/Breadcrumbs.js";
import { GroupTiles } from "../components/HomeMap.js";
import { WikiFrame } from "../components/WikiFrame.js";
import { SECTION_META } from "../sectionMeta.js";
import { hasKindTabs } from "../navOrder.js";
import { pageHref } from "../pageHref.js";
import { useDocumentTitle } from "../useDocumentTitle.js";
import { NotFound } from "./NotFound.js";

type Kind = "machines" | "stations" | "parts" | "materials";

// A kind's index page: its pages as tiles, under the heading of each group, in the mod's frame.
export function KindIndex({ section, kind }: { section: Section; kind: Kind }) {
  const { key } = useParams();
  const pageIndex = key !== undefined ? index(section, key) : undefined;
  const tab = pageIndex?.tabs?.find((candidate) => candidate.id === kind);
  useDocumentTitle(`${tab?.title ?? "Not found"} - ${key ?? ""} - exmods wiki`);

  if (key === undefined || pageIndex === undefined || tab === undefined || !hasKindTabs(pageIndex)) return <NotFound />;

  return (
    <>
      <KeyTabs index={pageIndex} view={kind} />
      <WikiFrame sidebar={<Sidebar index={pageIndex} section={section} view={kind} />} wide>
        <Breadcrumbs
          items={[
            { label: SECTION_META[section].title, to: `/${section}/` },
            { label: pageIndex.title, to: pageHref(section, key, "") },
            { label: tab.title }
          ]}
        />
        <h1>{tab.title}</h1>
        <p className="kind-lead">{STRINGS.pageTable.cards[kind]}</p>
        <div className="kind-index">
          <GroupTiles index={pageIndex} tab={tab} />
        </div>
      </WikiFrame>
    </>
  );
}
