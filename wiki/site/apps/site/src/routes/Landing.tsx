import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { PageIndex, Section } from "@exwiki/content";
import { SECTION_META, SECTION_ORDER } from "../sectionMeta.js";
import { index, keys, plannedMods, sections } from "../content.js";
import { PlannedMods } from "../components/PlannedMods.js";
import { Notice } from "../components/Notice.js";
import { Successor } from "../components/Successor.js";
import { OPEN_SEARCH } from "../components/Header.js";
import { pageHref, tabHref } from "../pageHref.js";
import { useDocumentTitle } from "../useDocumentTitle.js";

// The home of the mod the front page leads a new reader to: the first section
// that holds it, or null while no section does.
export function startPath(): string | null {
  for (const section of sections()) {
    if (keys(section).includes(START_KEY)) return `/${section}/${START_KEY}/`;
  }
  return null;
}

const START_KEY = "iiex";

// Kinds the second door lists, in this order; a key without tabs lists none.
const LOOK_TABS = ["machines", "stations", "parts", "materials", "mechanics"];

// A key the front page leaves to another band: the framework sits under For modders.
const ELSEWHERE: Record<string, string[]> = { current: ["exlib"] };

function startIndex(): PageIndex | undefined {
  for (const section of sections()) {
    const found = index(section, START_KEY);
    if (found !== undefined) return found;
  }
  return undefined;
}

function Tile({ section, pageIndex }: { section: Section; pageIndex: PageIndex }) {
  const id = `${section}/${pageIndex.key}`;
  const tag = STRINGS.front.tags[id];
  const line = STRINGS.front.lines[id] ?? pageIndex.summary;
  const body = (
    <>
      {pageIndex.logo !== null ? (
        <img src={pageIndex.logo} alt="" width={52} height={52} />
      ) : (
        <span className="tile">{pageIndex.key}</span>
      )}
      <span>
        {tag !== undefined && <span className="tagline">{tag}</span>}
        <b>{pageIndex.title}</b>
        {line !== null && <p>{line}</p>}
      </span>
    </>
  );
  const hasHome = pageIndex.pages.some((page) => page.slug === "Home");
  return (
    <div>
      {hasHome ? (
        <Link className="mod" to={`/${section}/${pageIndex.key}/`}>
          {body}
        </Link>
      ) : (
        <span className="mod">{body}</span>
      )}
      <Successor id={id} />
    </div>
  );
}

function Band({ section, to }: { section: Section; to: string }) {
  const hidden = ELSEWHERE[section] ?? [];
  const tiles = keys(section)
    .filter((key) => !hidden.includes(key))
    .flatMap((key) => index(section, key) ?? []);
  const planned = plannedMods(section);
  if (tiles.length === 0 && planned.length === 0) return null;
  return (
    <section className="band">
      <h2>
        <Link to={to}>{SECTION_META[section].title}</Link>
      </h2>
      {tiles.length > 0 && (
        <div className="mods">
          {section === "modders" ? (
            <Link className="mod" to={to}>
              {tiles[0]?.logo !== null && tiles[0]?.logo !== undefined && (
                <img src={tiles[0].logo} alt="" width={52} height={52} />
              )}
              <span>
                <b>{tiles[0]?.title}</b>
                <p>{STRINGS.front.modders}</p>
              </span>
            </Link>
          ) : (
            tiles.map((tile) => <Tile key={tile.key} section={section} pageIndex={tile} />)
          )}
        </div>
      )}
      {planned.length > 0 && <PlannedMods pages={planned} heading="h3" />}
    </section>
  );
}

function Picture({ name }: { name: string }) {
  return (
    <div className="pic">
      <img src={`/brand/door-${name}.webp`} alt="" width={240} height={160} />
    </div>
  );
}

export function Landing() {
  useDocumentTitle("exmods wiki");
  const start = startPath();
  const front = STRINGS.front;
  const kindTabs = (startIndex()?.tabs ?? []).filter((tab) => LOOK_TABS.includes(tab.id));
  const designTab = startIndex()?.tabs?.find((tab) => tab.id === "design");
  const startKey = startIndex();

  return (
    <main className="landing">
      <section className="hero">
        <div>
          <h1 className="hero-word">{STRINGS.ui.heroTitle}</h1>
          <p className="hero-line">{STRINGS.ui.heroLine}</p>
        </div>
        <img
          className="hero-figure"
          src="/brand/mascot.webp"
          alt={front.mascotAlt}
          width={300}
          height={600}
        />
      </section>
      <Notice />
      <div className="doors">
        <section className="door first">
          <Picture name="start" />
          <h2>{front.startTitle}</h2>
          <p>{front.startText}</p>
          {start !== null && (
            <Link className="more" to={start}>
              {front.startLink}
            </Link>
          )}
          {startKey?.pages.some((page) => page.slug === "Roadmap") === true && (
            <Link className="also" to={pageHref(startKey.section, startKey.key, "Roadmap")}>
              {front.roadmapLink}
            </Link>
          )}
        </section>
        <section className="door">
          <Picture name="look" />
          <h2>{front.lookTitle}</h2>
          <button
            type="button"
            className="searchbox"
            aria-label={front.lookSearchLabel}
            onClick={() => window.dispatchEvent(new Event(OPEN_SEARCH))}
          >
            {front.lookSearch}
          </button>
          {startKey !== undefined && kindTabs.length > 0 ? (
            <ul>
              {kindTabs.map((tab) => (
                <li key={tab.id}>
                  <Link to={tabHref(startKey.section, startKey.key, tab)}>{tab.title}</Link>
                </li>
              ))}
            </ul>
          ) : (
            start !== null && (
              <>
                <p>{front.lookText}</p>
                <Link className="more" to={start}>
                  {front.lookLink}
                </Link>
              </>
            )
          )}
        </section>
        <section className="door">
          <Picture name="why" />
          <h2>{front.whyTitle}</h2>
          <p>{front.whyText}</p>
          <ul>
            {startKey !== undefined && designTab !== undefined && (
              <li>
                <Link to={pageHref(startKey.section, startKey.key, designTab.slug)}>{front.whyDesign}</Link>
              </li>
            )}
            <li>
              <Link to="/library/">{front.whyLibrary}</Link>
            </li>
          </ul>
        </section>
      </div>
      {SECTION_ORDER.filter(({ section }) => section !== "modders").map(({ section, to }) => (
        <Band key={section} section={section} to={to} />
      ))}
      <Band section="modders" to="/modders/" />
    </main>
  );
}
