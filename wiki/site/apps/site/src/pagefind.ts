import { rank, searchWords, TIERS, type Found } from "./searchRank.js";
import { OLDER_MODS } from "./sectionMeta.js";

export interface SearchData {
  url: string;
  excerpt: string;
  meta: Record<string, string>;
  sub_results?: { title: string; url: string; excerpt: string }[];
}

export interface SearchHit {
  id: string;
  data: () => Promise<SearchData>;
}

export interface Pagefind {
  init: () => Promise<void>;
  search: (
    query: string,
    options?: { filters?: Record<string, string | string[]> }
  ) => Promise<{ results: (SearchHit & { score: number })[] }>;
}

// Pagefind writes this into dist/pagefind/ during `pnpm dist`; a dev server has none.
const SCRIPT = "/pagefind/pagefind.js";

let loading: Promise<Pagefind | null> | null = null;

export function setPagefindForTest(next: Pagefind | null): void {
  loading = next === null ? null : Promise.resolve(next);
}

// The index's script, loaded and started once; null where the build holds none.
export function loadPagefind(): Promise<Pagefind | null> {
  loading ??= import(/* @vite-ignore */ SCRIPT)
    .then(async (found: Pagefind) => {
      await found.init();
      return found;
    })
    .catch(() => null);
  return loading;
}

// Every page that matches `query`, best first; `mod` (`<section>/<key>`) keeps to the pages that mod shows. `home` is
// the mod the reader stands in, whose pages lead when it is an older one.
export async function searchPages(
  pagefind: Pagefind,
  query: string,
  mod: string | null,
  home: string | null
): Promise<SearchHit[]> {
  const scope: Record<string, string> = mod === null ? {} : { mod };
  const words = searchWords(query);
  const ids = async (filters: Record<string, string | string[]>): Promise<Set<string>> =>
    new Set((await pagefind.search(query, { filters: { ...scope, ...filters } })).results.map((hit) => hit.id));
  const [says, named, titled, old, own, ...tiers] = await Promise.all([
    ids({ says: words.join(" ") }),
    ids({ name: words.join(" ") }),
    ids({ word: words }),
    ids({ age: "old" }),
    home !== null && OLDER_MODS.includes(home) ? ids({ mod: home }) : Promise.resolve(new Set<string>()),
    ...TIERS.map((tier) => pagefind.search(query, { filters: { ...scope, tier: String(tier) } }))
  ]);
  const found: Found<SearchHit>[] = tiers.flatMap((answer, at) =>
    answer.results.map((hit) => ({ result: hit, id: hit.id, tier: TIERS[at]!, score: hit.score }))
  );
  return rank(found, { says, named, titled, old, own }).map((entry) => entry.result);
}
