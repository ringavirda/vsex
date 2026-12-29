// The links between the guide and the pages of things, read from a guide page's own directives: what it
// gives (`:::have`), what it needs (`:::need`) and what it shows being built or crafted.
import { graphHtml, type GraphContext } from "../graphHtml.js";
import type { PlannedPage } from "../generate.js";
import { escapeHtml } from "../naming.js";
import { stripTurn, type Graph, type RouteStep } from "../routes.js";
import { matchesSelector } from "../selectors.js";
import { STRINGS } from "../strings.js";
import { stepsOfMachine } from "./machine.js";
import { graphLabels } from "./routeText.js";

export interface GuideCodes {
  // Codes of the items listed under `:::have`, `domain:code`.
  have: string[];
  need: string[];
  // Codes named by `::takes{block=}` and `::grid{pick=}`.
  shown: string[];
}

const THING_KINDS = new Set(["machine", "station", "part", "material"]);

function listed(body: string, name: string, full: (code: string) => string): string[] {
  const block = new RegExp(`^:::${name}[ \\t]*\\r?\\n([\\s\\S]*?)\\r?\\n:::[ \\t]*$`, "gm");
  return [...body.matchAll(block)].flatMap((match) => [...(match[1] as string).matchAll(/:item\[([^\]]+)\]/g)].map((item) => full(item[1] as string)));
}

/**
 * Reads the codes a guide page names.
 *
 * @param body The page's markdown.
 * @param domain The domain of a code written without one.
 * @returns The codes by where the page names them; a `pick=` that is a number names no code.
 */
export function guideCodes(body: string, domain: string): GuideCodes {
  const full = (code: string): string => (code.includes(":") ? code : `${domain}:${code}`);
  const shown = [
    ...[...body.matchAll(/^[ \t]*::takes\{[^}\n]*\bblock=([^ }]+)/gm)].map((match) => match[1] as string),
    ...[...body.matchAll(/^[ \t]*::grid\{[^}\n]*\bpick=([^ }]+)/gm)].map((match) => match[1] as string).filter((pick) => !/^\d+$/.test(pick))
  ];
  return { have: listed(body, "have", full), need: listed(body, "need", full), shown: shown.map(full) };
}

interface Guide {
  page: PlannedPage;
  codes: GuideCodes;
}

/**
 * The guide page of a thing: the first that lists one of its blocks or items under `:::have`, else the first that
 * shows one being built or crafted.
 *
 * @param codes The codes of the thing's page.
 * @param guides The guide pages in their order, each with what it names.
 * @returns The guide page, or undefined where none names the thing.
 */
export function guideOf<T extends { codes: GuideCodes }>(codes: string[], guides: T[]): T | undefined {
  const own = new Set(codes.map(stripTurn));
  const names = (list: string[]): boolean => list.some((code) => own.has(stripTurn(code)));
  return guides.find((guide) => names(guide.codes.have)) ?? guides.find((guide) => names(guide.codes.shown));
}

// Whether the later page needs the item, or gives something made from it or at it.
function fedBy(item: string, later: GuideCodes, steps: RouteStep[]): boolean {
  const bare = stripTurn(item);
  if (later.need.some((code) => stripTurn(code) === bare)) return true;
  const atItem = new Set(stepsOfMachine(steps, [item]));
  const through = steps.filter(
    (step) =>
      atItem.has(step) ||
      (step.station !== undefined && matchesSelector(stripTurn(step.station), bare)) ||
      step.takes.some((take) => matchesSelector(stripTurn(take.code), bare))
  );
  return through.some((step) => later.have.some((code) => matchesSelector(stripTurn(step.makes.code), stripTurn(code))));
}

/**
 * The graph at the foot of a guide page: what it gives, and the later pages each of those feeds.
 *
 * @param at Index of the page in `guides`.
 * @param guides The guide pages in their order, each with its name and what it names.
 * @param steps The steps of the route export.
 * @returns The graph, its page nodes coded `guide:<name>`; null where the page feeds none.
 */
export function feedsGraph(at: number, guides: { name: string; codes: GuideCodes }[], steps: RouteStep[]): Graph | null {
  const own = guides[at];
  if (own === undefined) return null;
  const edges = [...new Set(own.codes.have)].flatMap((item) =>
    guides
      .slice(at + 1)
      .filter((later) => !later.codes.have.includes(item) && fedBy(item, later.codes, steps))
      .map((later) => ({ from: item, to: `guide:${later.name}` }))
  );
  if (edges.length === 0) return null;
  const ids = [...new Set([...edges.map((edge) => edge.from), ...edges.map((edge) => edge.to)])];
  return { end: `guide:${own.name}`, nodes: ids.map((id) => ({ id, kind: "item", role: "input", code: id })), edges };
}

export interface GuideLinkSetup {
  domain: string;
  steps: RouteStep[];
  // The address of a planned page.
  href(slug: string): string;
  item: {
    name(code: string): string;
    href(code: string): string | undefined;
    // The URL of the item's picture, or undefined where it has none.
    picture(code: string): Promise<string | undefined>;
  };
}

/**
 * Adds to each machine, station, part and material page the line naming its guide step, and to each guide page
 * the graph of what it feeds, above its links to the neighbouring pages.
 *
 * @param planned The key's planned pages, changed in place.
 * @param setup What names and links the codes.
 */
export async function linkGuides(planned: PlannedPage[], setup: GuideLinkSetup): Promise<void> {
  const guides: (Guide & { name: string })[] = planned
    .filter((page) => page.kind === "guide")
    .sort((a, b) => (a.order ?? 0) - (b.order ?? 0))
    .map((page) => ({ page, name: page.slug.slice(page.slug.indexOf("/") + 1), codes: guideCodes(page.body, setup.domain) }));

  for (const page of planned) {
    if (!THING_KINDS.has(page.kind)) continue;
    const guide = guideOf(page.codes ?? [], guides);
    if (guide === undefined) continue;
    const text = STRINGS.guidePage.from.replace("{n}", String(guide.page.order)).replace("{title}", guide.page.title);
    page.body = `<div class="guideline"><a href="${escapeHtml(setup.href(guide.page.slug))}">${escapeHtml(text)}</a></div>\n\n${page.body}`;
  }

  for (const [at, guide] of guides.entries()) {
    const graph = feedsGraph(at, guides, setup.steps);
    if (graph === null) continue;
    const pictures = new Map<string, string>();
    for (const { id } of graph.nodes) {
      const other = guides.find((entry) => `guide:${entry.name}` === id);
      const picture = other === undefined ? await setup.item.picture(id) : other.page.picture;
      if (picture !== undefined) pictures.set(id, picture);
    }
    const target = (code: string): PlannedPage | undefined => guides.find((entry) => `guide:${entry.name}` === code)?.page;
    const context: GraphContext = {
      labels: graphLabels(),
      name: (code) => {
        const other = target(code);
        return other === undefined ? setup.item.name(code) : `${other.order}. ${other.title}`;
      },
      href: (code) => {
        const other = target(code);
        return other === undefined ? setup.item.href(code) : setup.href(other.slug);
      },
      pic: (code) => pictures.get(code)
    };
    const block = `<div class="feeds">\n\n## ${STRINGS.guidePage.feeds}\n\n${graphHtml(graph, context, "own")}\n\n</div>\n\n`;
    const turn = guide.page.body.indexOf('<nav class="turn">');
    guide.page.body = turn < 0 ? `${guide.page.body}\n\n${block}` : `${guide.page.body.slice(0, turn)}${block}${guide.page.body.slice(turn)}`;
  }
}
