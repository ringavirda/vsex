import { searchWords, tierOf } from "../searchRank.js";
import { OLDER_MODS } from "../sectionMeta.js";
import type { PageKind } from "@exwiki/content";

const MESSAGE = /<span class="msg"[^>]*>(.*?)<\/span>/gs;

// A list entry that opens with a message: its opening, the message and what follows it.
const ENTRY = /<li>((?:\s*<p>)?\s*<span class="msg"[^>]*>(.*?)<\/span>)(.*?)<\/li>/gs;

const ENTITIES: Record<string, string> = { amp: "&", lt: "<", gt: ">", quot: '"', apos: "'" };

function plain(html: string): string {
  return html
    .replace(/<[^>]*>/g, "")
    .replace(/&(#x?[0-9a-f]+|[a-z]+);/gi, (all, name: string) =>
      name.startsWith("#")
        ? String.fromCodePoint(Number(name[1] === "x" ? `0${name.slice(1)}` : name.slice(1)))
        : (ENTITIES[name] ?? " ")
    )
    .replace(/\s+/g, " ")
    .trim();
}

// A message a page lists, with the anchor of its entry and the words that follow it.
export interface Quoted {
  id: string;
  message: string;
  advice: string;
}

const entryId = (message: string): string => `msg-${searchWords(message).join("-")}`;

// The entries of a page that open with a message.
export function quotedOf(html: string): Quoted[] {
  return [...html.matchAll(ENTRY)].map((match) => {
    const message = plain(match[2]!);
    return { id: entryId(message), message, advice: plain(match[3]!) };
  });
}

// The page with each such entry carrying its anchor.
export function anchorMessages(html: string): string {
  return html.replace(ENTRY, (entry: string, _opening: string, message: string) => `<li id="${entryId(plain(message))}">${entry.slice(4)}`);
}

// The entry a query quotes: the whole message, or three or more of its words in a row.
export function quotedBy(entries: Quoted[], query: string): Quoted | undefined {
  const words = searchWords(query).join(" ");
  if (words === "") return undefined;
  const of = (entry: Quoted): string => searchWords(entry.message).join(" ");
  return (
    entries.find((entry) => of(entry) === words) ??
    (words.split(" ").length < 3 ? undefined : entries.find((entry) => ` ${of(entry)} `.includes(` ${words} `)))
  );
}

// The messages a page quotes, as the words a search for one compares.
export function messagesOf(html: string): string[] {
  const found = [...html.matchAll(MESSAGE)].map((match) => searchWords(match[1]!.replace(/<[^>]*>/g, "").replace(/&(#39|apos);/g, "'").replace(/&[#a-z0-9]+;/g, " ")).join(" "));
  return [...new Set(found.filter(Boolean))];
}

interface SearchMarksProps {
  // The mods that show the page, `<section>/<key>` each.
  mods: string[];
  kind: PageKind;
  slug: string;
  title: string;
  // The messages the page answers for: a search for one puts it first.
  says?: string[];
  // Those messages' entries: a result for one shows the entry and leads to it.
  quoted?: Quoted[];
}

// What the search index files a page under, read by pagefind from the built page.
export function SearchMarks({ mods, kind, slug, title, says = [], quoted = [] }: SearchMarksProps) {
  const words = searchWords(title);
  const marks = [
    ...mods.map((mod) => `mod:${mod}`),
    `tier:${tierOf(kind, slug)}`,
    ...(mods.length > 0 && mods.every((mod) => OLDER_MODS.includes(mod)) ? ["age:old"] : []),
    `name:${words.join(" ")}`,
    ...[...new Set(words)].map((word) => `word:${word}`),
    ...says.map((message) => `says:${message}`)
  ];
  return (
    <div hidden>
      {marks.map((mark) => (
        <span key={mark} data-pagefind-filter={mark} />
      ))}
      {quoted.length > 0 && <span data-pagefind-meta="said[data-said]" data-said={JSON.stringify(quoted)} />}
    </div>
  );
}
