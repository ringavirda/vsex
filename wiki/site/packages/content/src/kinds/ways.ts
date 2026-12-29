// The ways to make a thing as a list, for the pages that draw no graph of it: a machine, a
// station or a tackle page. Codes in, HTML out; names and links are the caller's.
import { escapeHtml } from "../naming.js";
import { stripTurn, waysOf, type RouteFile } from "../routes.js";
import { foldedList, takesList, type NameContext } from "./routeText.js";

export interface WayEntry {
  // The made code, `domain:code`; a turned variant counts as its plain code.
  code: string;
  // What the list calls the code.
  label: string;
}

export interface WaysBlock {
  // The list; empty when no entry has two or more ways or a lone one asked for.
  html: string;
  // The ids of the steps the list shows.
  shown: string[];
  // The plain codes (turned spellings stripped) whose ways the list shows.
  codes: string[];
}

const VARYING = "\u0001";

// `html` with each whole word `word` of its text (not its tags), spelled with or without one space between any two
// letters, put as `to`, a word capitalised where the text's is; `to` may name several words, split by "/".
function replaceWord(html: string, word: string, to: string): string {
  const spelled = [...word].map((letter) => letter.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")).join("\\s?");
  const found = new RegExp(`(?<![\\p{L}\\p{N}])${spelled}(?![\\p{L}\\p{N}])`, "giu");
  return html
    .split(/(<[^>]*>)/)
    .map((part) =>
      part.startsWith("<")
        ? part
        : part.replace(found, (match) =>
            match.charAt(0) === match.charAt(0).toUpperCase() ? to.split("/").map((one) => one.charAt(0).toUpperCase() + one.slice(1)).join("/") : to
          )
    )
    .join("");
}

/**
 * The ways to make each of some codes, as one list.
 *
 * @param routes The export.
 * @param entries The codes of the page; turned variants of one code are one entry, the first label kept.
 * @param context Names and links the codes a way takes.
 * @param labelled Whether a single item carries its label; with more than one item every item does.
 * @param alone Plain codes whose way is listed though it is the only one.
 * @returns A list item for each way set of an entry with two or more ways (see `waysOf`); entries with the same ways
 *   share an item, and a list of more than twelve items folds. Entries that share a label are told apart by the
 *   dash-separated words of their codes that the entries do not all share. Entries whose lists differ only by the one
 *   such word (among entries of as many words) of their own, read in the names the lists use, share an item too, which names the words in place of the
 *   one, as "Oak/Birch".
 */
export function waysBlock(routes: RouteFile, entries: readonly WayEntry[], context: NameContext, labelled = false, alone: ReadonlySet<string> = new Set()): WaysBlock {
  const plain = new Map<string, string>();
  for (const entry of entries) if (!plain.has(stripTurn(entry.code))) plain.set(stripTurn(entry.code), entry.label);
  const words = (code: string): string[] => code.slice(code.indexOf(":") + 1).split("-");
  const given = new Map([...plain].filter(([code]) => waysOf(routes, code).length > 0));
  for (const [code, label] of given) {
    const alike = [...given].filter(([, other]) => other === label).map(([other]) => words(other));
    if (alike.length < 2) continue;
    const apart = words(code).filter((word) => !alike.every((list) => list.includes(word)));
    if (apart.length > 0) plain.set(code, apart.map((word) => word.charAt(0).toUpperCase() + word.slice(1)).join(" "));
  }
  const lists = new Map<string, string>();
  const shown: string[] = [];
  const codes: string[] = [];
  for (const code of plain.keys()) {
    const ways = waysOf(routes, code);
    if (ways.length < (alone.has(code) ? 1 : 2)) continue;
    codes.push(code);
    shown.push(...ways.map((way) => way.id));
    lists.set(code, takesList(ways, context));
  }
  const own = new Map(
    codes.map((code) => {
      const peers = codes.filter((other) => words(other).length === words(code).length);
      return [code, words(code).filter((word) => !peers.every((other) => words(other).includes(word)))];
    })
  );
  const groups = new Map<string, { labels: string[]; codes: string[] }>();
  for (const [code, list] of lists) {
    const only = own.get(code) ?? [];
    const key = only.length === 1 ? replaceWord(list, only[0] as string, VARYING) : list;
    const group = groups.get(key);
    if (group === undefined) groups.set(key, { labels: [plain.get(code) as string], codes: [code] });
    else {
      group.labels.push(plain.get(code) as string);
      group.codes.push(code);
    }
  }
  if (groups.size === 0) return { html: "", shown, codes };
  const items = [...groups.values()].map((group) => {
    const first = group.codes[0] as string;
    const varying = group.codes.map((code) => own.get(code) as string[]);
    const list =
      group.codes.length > 1 && varying.every((only) => only.length === 1)
        ? replaceWord(lists.get(first) as string, (varying[0] as string[])[0] as string, varying.map((only) => only[0]).join("/"))
        : (lists.get(first) as string);
    return groups.size === 1 && !labelled ? list : `<li><b>${escapeHtml(group.labels.join(", "))}</b>${list}</li>`;
  });
  return { html: groups.size === 1 && !labelled ? `<div class="ways">${items[0]}</div>` : `<div class="ways">${foldedList(items)}</div>`, shown, codes };
}

/**
 * The station the codes that have a way are made at, when each has one way and that way is worked at a station.
 *
 * @param routes The export.
 * @param codes The codes of one family, `domain:code`; turned variants count as their plain code.
 * @returns The station code, or undefined when no code has a way, a code has two or more, a way has no station, or
 *   the stations differ; a code with no way is passed over.
 */
export function benchOf(routes: RouteFile, codes: readonly string[]): string | undefined {
  const stations = new Set<string | undefined>();
  for (const code of codes) {
    const ways = waysOf(routes, code);
    if (ways.length === 0) continue;
    if (ways.length > 1) return undefined;
    stations.add(ways[0]?.station);
  }
  const [only] = [...stations];
  return stations.size === 1 ? only : undefined;
}
