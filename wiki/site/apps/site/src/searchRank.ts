import type { PageKind } from "@exwiki/content";

// The page that lists the game's messages; it ranks right behind the guide, and first for a message it quotes.
export const FAULTS_SLUG = "guide/faults";

// Design and library pages; they stand below every other tier whatever their title says.
export const LAST_TIER = 8;

export const TIERS: readonly number[] = [1, 2, 3, 4, 5, 6, 7, LAST_TIER];

const TIER: Partial<Record<PageKind, number>> = {
  guide: 1,
  machine: 3,
  structure: 3,
  megablock: 3,
  station: 4,
  part: 5,
  block: 5,
  item: 5,
  material: 6,
  design: LAST_TIER,
  book: LAST_TIER,
  note: LAST_TIER,
  library: LAST_TIER
};

export function tierOf(kind: PageKind, slug: string): number {
  return slug === FAULTS_SLUG ? 2 : (TIER[kind] ?? 7);
}

// The words of a title, a query or a message as the index compares them: lower case, punctuation dropped, a
// plural `s` off the end of a word of four letters or more.
export function searchWords(text: string): string[] {
  return text
    .toLowerCase()
    .split(/[^\p{L}\p{N}]+/u)
    .filter(Boolean)
    .map((word) => (word.length > 3 && word.endsWith("s") && !word.endsWith("ss") ? word.slice(0, -1) : word));
}

export interface Found<T> {
  result: T;
  id: string;
  tier: number;
  score: number;
}

export interface Matches {
  // Ids of pages that quote the query as a message they list.
  says: ReadonlySet<string>;
  // Ids of pages whose title is the query.
  named: ReadonlySet<string>;
  // Ids of pages whose title holds every word of the query.
  titled: ReadonlySet<string>;
  // Ids of the older mods' pages.
  old: ReadonlySet<string>;
  // Ids of the pages of the older mod the reader stands in; empty anywhere else.
  own: ReadonlySet<string>;
}

function age(id: string, matches: Matches): number {
  if (matches.own.has(id)) return 0;
  return matches.old.has(id) ? 2 : 1;
}

// An older mod's page named by the query stands level with the titles that hold its words, but inside its own mod.
function level(id: string, matches: Matches): number {
  if (matches.says.has(id)) return 3;
  if (matches.named.has(id) && age(id, matches) < 2) return 2;
  return matches.titled.has(id) ? 1 : 0;
}

// Design and library last; above them by how the title answers, then the older mods' pages behind the rest (ahead
// of it inside their own mod), then by tier, then by pagefind's score.
export function rank<T>(found: Found<T>[], matches: Matches): Found<T>[] {
  return [...found].sort(
    (a, b) =>
      Number(a.tier === LAST_TIER) - Number(b.tier === LAST_TIER) ||
      level(b.id, matches) - level(a.id, matches) ||
      age(a.id, matches) - age(b.id, matches) ||
      a.tier - b.tier ||
      b.score - a.score
  );
}
