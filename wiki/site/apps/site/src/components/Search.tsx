import { useEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { Section } from "@exwiki/content";
import { index } from "../content.js";
import { quotedBy, type Quoted } from "./SearchMarks.js";
import { loadPagefind, searchPages, type SearchData, type SearchHit } from "../pagefind.js";

const SHOWN = 10;

// Milliseconds after the last keystroke before the index is asked.
const PAUSE = 150;

// The mod a path stands in, or null outside every mod.
function modOf(pathname: string): { id: string; title: string } | null {
  const [, section, key] = pathname.split("/");
  const found = section !== undefined && key !== undefined ? index(section as Section, key) : undefined;
  return found === undefined ? null : { id: `${found.section}/${found.key}`, title: found.title };
}

function Result({ data, query, onOpen }: { data: SearchData; query: string; onOpen: () => void }) {
  const kind = data.meta["kind"];
  const title = data.meta["title"] ?? data.url;
  const said = data.meta["said"];
  const quoted = said === undefined ? undefined : quotedBy(JSON.parse(said) as Quoted[], query);
  const url = quoted === undefined ? data.url : `${data.url}#${quoted.id}`;
  const parts = quoted !== undefined ? [] : (data.sub_results ?? []).filter((part) => part.url.includes("#")).slice(0, 2);
  return (
    <li className="search-result">
      <Link className="search-title" to={url} onClick={onOpen}>
        {kind === undefined || kind === "" ? title : `${title} (${kind})`}
      </Link>
      {quoted === undefined ? (
        // Pagefind's excerpt of our own page, its matches in <mark>.
        <p dangerouslySetInnerHTML={{ __html: data.excerpt }} />
      ) : (
        <p>
          <mark>{quoted.message}</mark> {quoted.advice}
        </p>
      )}
      {parts.map((part) => (
        <Link key={part.url} className="search-part" to={part.url} onClick={onOpen}>
          {part.title}
        </Link>
      ))}
    </li>
  );
}

// The search field and its results. Inside a mod the mod's pages are searched, with a switch to every page.
// The results hide on Escape and on a press outside the box, and show again when the field takes focus or its
// text changes. The index loads once the browser is idle; a build without one leaves the field with no results.
export function Search() {
  const box = useRef<HTMLDivElement>(null);
  const location = useLocation();
  const mod = modOf(location.pathname);
  const [query, setQuery] = useState("");
  const [everything, setEverything] = useState(false);
  const [dismissed, setDismissed] = useState(false);
  const [count, setCount] = useState(SHOWN);
  const [hits, setHits] = useState<SearchHit[] | null>(null);
  const [shown, setShown] = useState<SearchData[]>([]);
  const home = mod?.id ?? null;
  const scope = everything ? null : home;

  useEffect(() => {
    if (typeof window.requestIdleCallback === "function") {
      const id = window.requestIdleCallback(() => void loadPagefind());
      return () => window.cancelIdleCallback(id);
    }
    const id = window.setTimeout(() => void loadPagefind(), 1000);
    return () => window.clearTimeout(id);
  }, []);

  useEffect(() => {
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === "Escape") setDismissed(true);
    };
    const onPress = (event: Event): void => {
      if (event.target instanceof Node && box.current !== null && !box.current.contains(event.target)) setDismissed(true);
    };
    document.addEventListener("keydown", onKey);
    document.addEventListener("pointerdown", onPress);
    return () => {
      document.removeEventListener("keydown", onKey);
      document.removeEventListener("pointerdown", onPress);
    };
  }, []);

  useEffect(() => {
    setCount(SHOWN);
    if (query.trim() === "") {
      setHits(null);
      return undefined;
    }
    let cancelled = false;
    const id = window.setTimeout(() => {
      void loadPagefind().then(async (pagefind) => {
        if (pagefind === null || cancelled) return;
        const found = await searchPages(pagefind, query, scope, home);
        if (!cancelled) setHits(found);
      });
    }, PAUSE);
    return () => {
      cancelled = true;
      window.clearTimeout(id);
    };
  }, [query, scope, home]);

  useEffect(() => {
    let cancelled = false;
    void Promise.all((hits ?? []).slice(0, count).map((hit) => hit.data())).then((data) => {
      if (!cancelled) setShown(data);
    });
    return () => {
      cancelled = true;
    };
  }, [hits, count]);

  const open = !dismissed && hits !== null;

  return (
    <div className="search-box" ref={box} onFocus={() => setDismissed(false)}>
      <input
        type="search"
        aria-label={STRINGS.front.lookSearchLabel}
        placeholder={STRINGS.search.placeholder}
        value={query}
        onChange={(event) => {
          setQuery(event.target.value);
          setDismissed(false);
        }}
      />
      {open && (
        <div className="search-drawer">
          {mod !== null && (
            <div className="search-scope" role="group" aria-label={STRINGS.search.scope}>
              <button type="button" aria-pressed={!everything} onClick={() => setEverything(false)}>
                {mod.title}
              </button>
              <button type="button" aria-pressed={everything} onClick={() => setEverything(true)}>
                {STRINGS.search.everything}
              </button>
            </div>
          )}
          <p className="search-count" role="status">
            {hits.length === 0 ? STRINGS.search.none : STRINGS.search.count.replace("{n}", String(hits.length))}
          </p>
          <ol>
            {shown.map((data) => (
              <Result key={data.url} data={data} query={query} onOpen={() => setDismissed(true)} />
            ))}
          </ol>
          {hits.length > count && (
            <button type="button" className="search-more" onClick={() => setCount((value) => value + SHOWN)}>
              {STRINGS.search.more}
            </button>
          )}
        </div>
      )}
    </div>
  );
}
