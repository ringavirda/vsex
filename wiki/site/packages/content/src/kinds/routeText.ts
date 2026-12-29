// The words of a route step as a page prints them: what a step takes, its
// work and heat, and the lists of what uses a code. Codes in, HTML out; names
// and links are the caller's.
import type { GraphContext, GraphLabels } from "../graphHtml.js";
import { choiceCodes, choiceShape, escapeHtml, wordKind } from "../naming.js";
import { canonOf, stripTurn, type RouteFile, type RouteStep, type RouteTake } from "../routes.js";
import { STRINGS } from "../strings.js";

// Entries a list shows before the rest folds.
export const FOLD_LIST_AT = 12;

export type NameContext = Pick<GraphContext, "name" | "href" | "pic">;

export function fill(template: string, values: Record<string, string | number>): string {
  return template.replace(/\{(\w+)\}/g, (_, key: string) => String(values[key]));
}

export function graphLabels(): GraphLabels {
  const part = STRINGS.part;
  return {
    hand: part.hand,
    machine: part.machine,
    kept: part.kept,
    bed: part.bed,
    loop: part.loop,
    folded: (n) => fill(n === 1 ? part.foldedOne : part.folded, { n }),
    hits: (n) => fill(n === 1 ? part.hit : part.hits, { n }),
    bareHands: part.bareHands,
    seconds: (n) => fill(part.seconds, { n }),
    passes: (gaps) => fill(part.passes, { list: gaps.join(", ") }),
    heat: (n) => fill(part.heat, { n }),
    per: (n) => fill(part.per, { n }),
    any: (words) => fill(part.any, { kind: part.kinds[wordKind(words)] }),
    scroll: part.scroll
  };
}

export function reference(context: NameContext, code: string): string {
  const name = escapeHtml(context.name(code));
  const href = context.href(code);
  return href === undefined ? name : `<a href="${escapeHtml(href)}">${name}</a>`;
}

function quantity(take: { count: number; unit?: string }): string {
  return take.count !== 1 || take.unit ? `${take.count}${take.unit ? ` ${take.unit}` : ""} ` : "";
}

// What a take that is not spent says of itself.
function held(take: RouteTake): string {
  const says = take.kept ? STRINGS.part.kept : take.bed ? STRINGS.part.bed : "";
  return says === "" ? "" : ` (${escapeHtml(says)})`;
}

export function takeText(context: NameContext, take: RouteTake): string {
  const kept = held(take);
  return `${quantity(take)}${reference(context, take.code)}${kept}`;
}

// A number and its unit stay on one line.
function unbroken(text: string): string {
  return escapeHtml(text).replace(/ /g, "&nbsp;");
}

// The jobs of a step, one clause each and a semicolon between, so a tool and its amount read together. A step whose
// every job is done with one tool it keeps names no tool, since its takes list already does.
function workText(step: RouteStep, context: NameContext): string {
  const labels = graphLabels();
  const jobs = step.work ?? [];
  const tools = new Set(jobs.map((work) => work.tool));
  const one = tools.size === 1 ? jobs[0]?.tool : undefined;
  const listed = one !== undefined && step.takes.some((take) => take.kept === true && take.code === one);
  const clauses: string[] = [];
  for (const work of jobs) {
    const parts: string[] = [];
    if (work.tool && !listed) parts.push(reference(context, work.tool));
    else if (!work.tool && work.hits !== undefined) parts.push(escapeHtml(labels.bareHands));
    if (work.hits !== undefined) parts.push(unbroken(labels.hits(work.hits)));
    if (work.seconds !== undefined) parts.push(unbroken(labels.seconds(work.seconds)));
    if (work.passes) parts.push(escapeHtml(labels.passes(work.passes)));
    if (parts.length > 0) clauses.push(parts.join(", "));
  }
  if (step.heat !== undefined) clauses.push(escapeHtml(fill(STRINGS.part.heatNeeded, { n: step.heat })));
  return clauses.join("; ");
}

// Steps that differ only in the colour, wood, metal or tier of what they take.
function alikeSteps(steps: RouteStep[]): RouteStep[][] {
  const groups = new Map<string, RouteStep[]>();
  for (const step of steps) {
    const takes = step.takes.map((take) => [choiceShape(take.code), take.count, take.unit, take.kept]);
    const key = JSON.stringify([step.station, step.mode, step.makes.count, step.work, step.heat, takes]);
    groups.set(key, [...(groups.get(key) ?? []), step]);
  }
  return [...groups.values()];
}

// One take of alike steps: the code they share, or the choice between their codes and what the choice is of.
export function alikeTake(context: NameContext, steps: readonly Pick<RouteStep, "takes">[], at: number): string {
  const take = steps[0]!.takes[at]!;
  const codes = [...new Set(steps.map((step) => step.takes[at]!.code))];
  if (codes.length < 2) return takeText(context, take);
  const words = [...new Set(codes.flatMap(choiceCodes))].map((code) => code.slice(code.indexOf(":") + 1).split("-"));
  const apart = words.flatMap((list) => list.filter((word, place) => !words.every((other) => other[place] === word)));
  const kind = STRINGS.part.kinds[wordKind(apart)];
  const one = takeText(context, { ...take, code: `@(${[...new Set(codes.flatMap(choiceCodes))].join("|")})`, kept: false, bed: false });
  const kept = held(take);
  return `${one} ${escapeHtml(fill(STRINGS.part.ofOne, { kind }))}${kept}`;
}

// One item for each way, ways that differ only in a colour, a wood, a metal or a tier as one.
export function takesList(steps: RouteStep[], context: NameContext): string {
  const items = alikeSteps(steps).map((alike) => {
    const step = alike[0]!;
    const mode = step.mode === "machine" ? STRINGS.part.machine : STRINGS.part.hand;
    const at = step.station === undefined ? "" : `, ${reference(context, step.station)}`;
    const makes = step.makes.count > 1 ? ` (${escapeHtml(fill(STRINGS.part.makes, { n: step.makes.count }))})` : "";
    const work = workText(step, context);
    return `<li>${escapeHtml(mode)}${at}${makes}: ${step.takes.map((_, at) => alikeTake(context, alike, at)).join(", ")}${work === "" ? "" : `${(step.work ?? []).length === 0 ? ", " : ". "}${work}`}</li>`;
  });
  return items.length === 0 ? "" : `<ul>${items.join("")}</ul>`;
}

export interface Use {
  code: string;
  count: number;
  unit?: string;
  station: string | undefined;
}

// `via` names the way the use is made, for a code that several ways make from the same thing.
export function useItem(use: Use, context: NameContext, via = false): string {
  const count =
    use.count !== 1 || use.unit ? `<span class="n">${use.count}${use.unit ? ` ${escapeHtml(use.unit)}` : ""}</span> ` : "";
  const way = !via
    ? ""
    : ` <span class="via">${
        use.station === undefined
          ? escapeHtml(STRINGS.part.viaHand)
          : escapeHtml(fill(STRINGS.part.viaAt, { name: context.name(use.station) }))
      }</span>`;
  return `<li>${count}${reference(context, use.code)}${way}</li>`;
}

// The first `FOLD_LIST_AT` items open and the rest in a `details`.
export function foldedList(items: string[]): string {
  if (items.length === 0) return "";
  const head = items.slice(0, FOLD_LIST_AT).join("");
  if (items.length <= FOLD_LIST_AT) return `<ul>${head}</ul>`;
  const rest = items.slice(FOLD_LIST_AT);
  return `<ul>${head}</ul><details class="more"><summary>${escapeHtml(fill(STRINGS.part.more, { n: rest.length }))}</summary><ul>${rest.join("")}</ul></details>`;
}

function useKey(made: string, station: string | undefined, take: RouteTake): string {
  return [made, station ?? "", take.count, take.unit ?? ""].join("|");
}

/**
 * What a thing is used for: each step that takes one of `codes` and makes another thing.
 *
 * @param routes The export.
 * @param codes The turned-variant-free codes of the thing; a take of `X-*` counts as a take of `X` where the routes make `X`.
 * @returns One use for each different made code, station, count and unit of a take of the thing, in the
 *   export's order; two ways to make one thing from it are two uses.
 */
export function usesOf(routes: RouteFile, codes: ReadonlySet<string>): Use[] {
  const canon = canonOf(routes, stripTurn);
  const found = new Map<string, Use>();
  for (const step of routes.steps) {
    const made = canon(step.makes.code);
    if (codes.has(made)) continue;
    for (const take of step.takes) {
      if (!codes.has(canon(take.code))) continue;
      const key = useKey(made, step.station, take);
      if (!found.has(key))
        found.set(key, { code: step.makes.code, count: take.count, ...(take.unit !== undefined ? { unit: take.unit } : {}), station: step.station });
    }
  }
  return [...found.values()];
}

/**
 * The uses of a thing that the routes know and `uses` leaves out.
 *
 * @param routes The export `uses` was read from.
 * @param codes The codes of the thing, as given to `usesOf`.
 * @param uses What `usesOf` returned.
 * @returns A line for each take of one of `codes` in a step that makes a code outside `codes` with no use of its
 *   made code, station, count and unit; empty when every such take is a use.
 */
export function missingUses(routes: RouteFile, codes: ReadonlySet<string>, uses: readonly Use[]): string[] {
  const canon = canonOf(routes, stripTurn);
  const listed = new Set(uses.map((use) => [canon(use.code), use.station ?? "", use.count, use.unit ?? ""].join("|")));
  const lines: string[] = [];
  for (const step of routes.steps) {
    const made = canon(step.makes.code);
    if (codes.has(made)) continue;
    for (const take of step.takes)
      if (codes.has(canon(take.code)) && !listed.has(useKey(made, step.station, take)))
        lines.push(`${take.code} is taken by step ${step.id}, which its uses do not list`);
  }
  return lines;
}

export function routeCodes(routes: RouteFile): string[] {
  const codes = new Set<string>();
  for (const step of routes.steps) {
    codes.add(stripTurn(step.makes.code));
    for (const take of step.takes) codes.add(stripTurn(take.code));
  }
  return [...codes];
}

