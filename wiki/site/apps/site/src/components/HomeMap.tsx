import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { KeyTab, NavNode, PageIndex } from "@exwiki/content";
import { GuideGrid, stagesOf } from "./GuideGrid.js";
import { Tile } from "./Tile.js";
import { groupId, kindHref, pageHref } from "../pageHref.js";

function leaves(nodes: NavNode[]): NavNode[] {
  return nodes.flatMap((node) => (node.slug !== undefined ? [node] : leaves(node.children)));
}

function pictureOf(index: PageIndex, slug: string | undefined): string | undefined {
  return index.pages.find((page) => page.slug === slug)?.picture;
}

function countOf(n: number): string {
  return n === 1 ? STRINGS.pageTable.map.page : STRINGS.pageTable.map.pages.replace("{n}", String(n));
}

// The tiles of a kind's pages, one block for each of its groups.
export function GroupTiles({ index, tab }: { index: PageIndex; tab: KeyTab }) {
  return (
    <>
      {tab.nav.map((group) => (
        <div className="tile-group" key={group.title}>
          <h3 id={groupId(group.title)}>{group.title}</h3>
          <div className="tiles">
            {leaves(group.children.length > 0 ? group.children : [group]).map((node) => (
              <Tile
                key={node.slug}
                to={pageHref(index.section, index.key, node.slug ?? "")}
                title={node.title}
                picture={pictureOf(index, node.slug)}
              />
            ))}
          </div>
        </div>
      ))}
    </>
  );
}

// One tile for each group of a kind, with how many pages it holds, each opening the kind's index page at the group.
function GroupDoors({ index, tab }: { index: PageIndex; tab: KeyTab }) {
  return (
    <div className="tiles">
      {tab.nav.map((group) => {
        const pages = leaves(group.children.length > 0 ? group.children : [group]);
        const first = pages.map((node) => pictureOf(index, node.slug)).find((picture) => picture !== undefined);
        return (
          <Tile
            key={group.title}
            to={`${kindHref(index.section, index.key, tab.id)}#${groupId(group.title)}`}
            title={group.title}
            picture={first}
            note={countOf(pages.length)}
          />
        );
      })}
    </div>
  );
}

function Guide({ index, guide }: { index: PageIndex; guide: KeyTab }) {
  return (
    <section className="home-guide">
      <h2>
        <Link to={pageHref(index.section, index.key, guide.slug)}>{STRINGS.pageTable.map.strip}</Link>
      </h2>
      <GuideGrid index={index} stages={stagesOf(index)} />
    </section>
  );
}

function Releases({ index }: { index: PageIndex }) {
  if (index.releases === undefined) return null;
  const roadmap = pageHref(index.section, index.key, "Roadmap");
  return (
    <section className="home-releases">
      <h2>
        <Link to={roadmap}>{STRINGS.pageTable.map.releases}</Link>
      </h2>
      <ol>
        {index.releases.map((release) => (
          <li key={release.id}>
            <Link to={`${roadmap}#release-${release.id}`}>{release.title}</Link>
            <span>{release.line}</span>
          </li>
        ))}
      </ol>
    </section>
  );
}

// The picture map of a mod with kind tabs: the guide's steps by goal, the releases, and one tile a group for the machines,
// the stations, the parts and the materials, each opening the kind's index page where the pages are.
export function HomeMap({ index }: { index: PageIndex }) {
  const tabs = index.tabs ?? [];
  const tab = (id: string): KeyTab | undefined => tabs.find((candidate) => candidate.id === id);
  const guide = tab("guide");
  const kind = (id: string) => {
    const found = tab(id);
    return (
      found !== undefined && (
        <section key={id} className="home-kind" style={{ flexGrow: found.nav.length }}>
          <h2>
            <Link to={kindHref(index.section, index.key, id)}>{found.title}</Link>
          </h2>
          <GroupDoors index={index} tab={found} />
        </section>
      )
    );
  };
  return (
    <div className="home-map">
      {guide !== undefined && <Guide index={index} guide={guide} />}
      <Releases index={index} />
      <div className="home-pair">
        {kind("machines")}
        {kind("stations")}
      </div>
      <div className="home-pair">
        {kind("parts")}
        {kind("materials")}
      </div>
    </div>
  );
}
