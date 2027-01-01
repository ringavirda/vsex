// An item's hand-written text inside its panel on a page that joins several items.

const FENCE = /^\s{0,3}(?:```|~~~)/;
const HEADING = /^\s{0,3}(#{1,6})(?=\s)/;
const DEEPEST = 6;

const folded = (block: string): string => block.replace(/\s+/g, " ").trim();
const levelOf = (block: string): number => HEADING.exec(block)?.[1]?.length ?? 0;

// The text cut at its blank lines. A heading line stands alone and a fenced block stays whole.
function blocksOf(text: string): string[] {
  const blocks: string[] = [];
  let open: string[] = [];
  let fenced = false;
  const close = (): void => {
    if (open.length > 0) blocks.push(open.join("\n"));
    open = [];
  };
  for (const line of text.split(/\r?\n/)) {
    if (FENCE.test(line)) fenced = !fenced;
    if (fenced || (line.trim() !== "" && levelOf(line) === 0)) {
      open.push(line);
      continue;
    }
    close();
    if (line.trim() !== "") blocks.push(line);
  }
  close();
  return blocks;
}

/**
 * The paragraphs of a text, for {@link unseenText}.
 *
 * @param text Markdown the page prints outside its panels.
 * @returns Each paragraph with its white space folded. Headings are left out.
 */
export function paragraphsOf(text: string): Set<string> {
  return new Set(blocksOf(text).filter((block) => levelOf(block) === 0).map(folded));
}

/**
 * What a panel's text adds to the paragraphs its page shows whichever panel is open.
 *
 * @param text Markdown of one item, frontmatter removed.
 * @param seen The page's own paragraphs, as {@link paragraphsOf} returns them.
 * @returns The text without the paragraphs in `seen`, compared with white space folded, and without
 *   the headings that leaves empty. Empty when nothing is new.
 */
export function unseenText(text: string, seen: ReadonlySet<string>): string {
  const kept: string[] = [];
  const dropEmpty = (level: number): void => {
    while (kept.length > 0 && levelOf(kept[kept.length - 1]!) >= level) kept.pop();
  };
  for (const block of blocksOf(text)) {
    const level = levelOf(block);
    if (level > 0) {
      dropEmpty(level);
      kept.push(block);
    } else if (!seen.has(folded(block))) {
      kept.push(block);
    }
  }
  dropEmpty(1);
  return kept.join("\n\n");
}

/**
 * Moves the headings of a text below a panel's own.
 *
 * @param text Markdown of one item.
 * @param under The level of the panel's heading, 1 to 5.
 * @returns The text with its highest heading at `under + 1` and the others as far below it as they
 *   were, none deeper than 6. A text whose headings are all below `under` is returned as it is.
 */
export function headingsUnder(text: string, under: number): string {
  const blocks = blocksOf(text);
  const highest = Math.min(...blocks.map(levelOf).filter((level) => level > 0));
  const shift = under + 1 - highest;
  if (!(shift > 0)) return text;
  return blocks
    .map((block) => block.replace(HEADING, (_, marks: string) => "#".repeat(Math.min(DEEPEST, marks.length + shift))))
    .join("\n\n");
}
