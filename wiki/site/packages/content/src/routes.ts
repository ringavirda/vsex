// The route export read as graphs: the steps of routes.json, and from them a
// part's own graph and the whole route back to raw goods. Codes and numbers
// only; names, pictures and links are the caller's.
import { choiceCodes } from "./naming.js";

export interface RouteTake {
  code: string;
  count: number;
  // Absent for a count of pieces.
  unit?: string;
  // The step uses it and gives it back.
  kept?: boolean;
  // It stands in the furnace while charge after charge is worked on it, and burns by the hour.
  bed?: boolean;
}

export interface RouteWork {
  tool?: string;
  hits?: number;
  seconds?: number;
  // Roll gaps in order, in the mill's own unit.
  passes?: number[];
}

export interface RouteStep {
  id: string;
  makes: { code: string; count: number };
  takes: RouteTake[];
  byproducts?: { code: string; count: number }[];
  // Code of the station block; absent for a hand grid.
  station?: string;
  mode: "hand" | "machine";
  work?: RouteWork[];
  // Degrees Celsius the work needs.
  heat?: number;
}

export interface RouteFile {
  steps: RouteStep[];
  // The game's name of each code of the export, in the language of the lang file.
  names: Record<string, string>;
}

export class RouteError extends Error {
  readonly problems: string[];

  constructor(problems: string[]) {
    super(problems.join("; "));
    this.name = "RouteError";
    this.problems = problems;
  }
}

// Neighbouring jobs of one tool, each only hits or each only seconds, as one job.
function summedWork(jobs: readonly RouteWork[]): RouteWork[] {
  const out: RouteWork[] = [];
  for (const job of jobs) {
    const last = out.at(-1);
    const measure = (["hits", "seconds"] as const).find((key) => job[key] !== undefined && last?.[key] !== undefined);
    const bare = (work: RouteWork): boolean => Object.keys(work).every((key) => key === "tool" || key === measure);
    if (last !== undefined && measure !== undefined && last.tool === job.tool && bare(last) && bare(job))
      out[out.length - 1] = { ...last, [measure]: (last[measure] as number) + (job[measure] as number) };
    else out.push(job);
  }
  return out;
}

// The steps of a routes.json text. Throws RouteError listing every step with
// no id, a repeated id, no made code or count, no takes, or a mode other than
// hand or machine.
export function parseRoutes(text: string, source = "routes.json"): RouteFile {
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch (error) {
    throw new RouteError([`${source}: not JSON (${(error as Error).message})`]);
  }
  const steps = (raw as { steps?: unknown } | null)?.steps;
  if (!Array.isArray(steps)) throw new RouteError([`${source}: no "steps" list`]);

  const problems: string[] = [];
  const seen = new Set<string>();
  const number = (value: unknown): boolean =>
    typeof value === "number" && Number.isFinite(value) && value > 0;
  steps.forEach((step: Partial<RouteStep> | null, index) => {
    const at = `${source}: step ${typeof step?.id === "string" ? step.id : `#${index}`}`;
    if (!step || typeof step.id !== "string" || step.id === "") {
      problems.push(`${at} has no id`);
      return;
    }
    if (seen.has(step.id)) problems.push(`${at} is listed twice`);
    seen.add(step.id);
    if (typeof step.makes?.code !== "string" || !number(step.makes.count))
      problems.push(`${at} makes no code with a count`);
    if (!Array.isArray(step.takes) || step.takes.length === 0) problems.push(`${at} takes nothing`);
    else
      for (const take of step.takes)
        if (typeof take?.code !== "string" || !number(take.count))
          problems.push(`${at} takes a code without a count`);
    if (step.mode !== "hand" && step.mode !== "machine")
      problems.push(`${at} is neither hand nor machine`);
  });
  if (problems.length > 0) throw new RouteError(problems);
  const names = (raw as { names?: unknown }).names;
  return {
    steps: (steps as RouteStep[]).map((step) => (step.work === undefined ? step : { ...step, work: summedWork(step.work) })),
    names: typeof names === "object" && names !== null ? (names as Record<string, string>) : {}
  };
}

/**
 * The routes without the ways the game does not register.
 *
 * @param routes The export; it is not changed.
 * @param withheld Whether a full code is withheld.
 * @returns The routes, less each step whose station, product or one of whose takes is withheld; a take that is a choice
 *   is withheld when each of its codes is.
 */
export function withoutWithheld(routes: RouteFile, withheld: (code: string) => boolean): RouteFile {
  const gone = (code: string): boolean => choiceCodes(code).every(withheld);
  return {
    ...routes,
    steps: routes.steps.filter(
      (step) => !gone(step.makes.code) && !(step.station !== undefined && gone(step.station)) && !step.takes.some((take) => gone(take.code))
    )
  };
}

export type NodeRole = "state" | "input" | "loop" | "folded";

export interface GraphNode {
  // An item's code, or `step:<id>`, or `<code>~loop~<step id>` for a loop end.
  id: string;
  kind: "item" | "step";
  role?: NodeRole;
  code?: string;
  step?: RouteStep;
  // Steps behind a folded node.
  hidden?: number;
  // What the one step that takes a raw input takes of it; the edge from such a node carries no count.
  count?: number;
  unit?: string;
  kept?: boolean;
  bed?: boolean;
  // A whole route goes no further back from it, though steps make it: a kept thing, or one the page shows itself.
  ends?: boolean;
  // On an item that stands for several variants of one code: the words that differ, and every code it stands for.
  variants?: string[];
  codes?: string[];
  // On a step that stands for several: the others it stands for.
  also?: RouteStep[];
}

export interface GraphEdge {
  from: string;
  to: string;
  count?: number;
  unit?: string;
  kept?: boolean;
  bed?: boolean;
}

// Nodes are in discovery order, finished item first. Edges run from raw to
// finished and never close a cycle.
export interface Graph {
  end: string;
  nodes: GraphNode[];
  edges: GraphEdge[];
}

export interface GraphOptions {
  // Maps a code to the code its turned variants share.
  canon?: (code: string) => string;
  // Consuming parts from which an item is folded in a whole route.
  foldAt?: number;
  // Folded items to expand anyway.
  open?: ReadonlySet<string>;
  // Whether a whole route stops at a code, given as `canon` maps it: the steps that make it are left out.
  stop?: (code: string) => boolean;
  // Keep each step that differs from another only by a variant word of one input its own (see `foldVariants`).
  unfolded?: boolean;
}

// Consuming parts from which an item is folded, from the spread of the export's own counts: at 5
// the left-to-right plane fits the column for 880 of the 970 made codes, and lower values gain 4.
export const FOLD_AT = 5;

export const TURN_SUFFIXES = ["north", "east", "south", "west", "up", "down", "ns", "ew", "we", "ud"];

const TURNS = new RegExp(`-(${TURN_SUFFIXES.join("|")})$`);

// The code without the suffix that only turns the block.
export function stripTurn(code: string): string {
  return code.replace(TURNS, "");
}

// A step that takes a thing apart: it makes what another step needs to make the thing, and that
// step takes more than it does. It closes a cycle in the export and is no way to the thing from
// raw goods.
function withoutDismantling(steps: readonly RouteStep[], canon: (code: string) => string): RouteStep[] {
  const takenOf = (step: RouteStep): Set<string> =>
    new Set(step.takes.filter((take) => !take.kept).map((take) => canon(take.code)));
  const makers = new Map<string, RouteStep[]>();
  for (const step of steps) {
    const code = canon(step.makes.code);
    let list = makers.get(code);
    if (!list) makers.set(code, (list = []));
    list.push(step);
  }
  return steps.filter((step) => {
    const made = canon(step.makes.code);
    const taken = takenOf(step);
    for (const code of taken)
      for (const other of makers.get(code) ?? []) {
        const needs = takenOf(other);
        if (needs.has(made) && needs.size > taken.size) return false;
      }
    return true;
  });
}

// The graph without the steps that close a cycle: walking from the finished item back along what
// each step takes, a step whose input is already on the path is left out with its edges, and
// items left with no edge go too (the end stays).
function breakCycles(graph: Graph): Graph {
  const into = new Map<string, GraphEdge[]>();
  for (const edge of graph.edges) {
    const list = into.get(edge.to) ?? [];
    list.push(edge);
    into.set(edge.to, list);
  }
  const dropped = new Set<string>();
  const done = new Set<string>();
  const path = new Set<string>();
  const kind = new Map(graph.nodes.map((node) => [node.id, node.kind]));
  const walk = (id: string): void => {
    if (done.has(id)) return;
    path.add(id);
    for (const edge of into.get(id) ?? []) {
      if (dropped.has(edge.from) || dropped.has(edge.to)) continue;
      if (path.has(edge.from)) {
        dropped.add(kind.get(edge.from) === "step" ? edge.from : edge.to);
        continue;
      }
      walk(edge.from);
    }
    path.delete(id);
    done.add(id);
  };
  walk(graph.end);
  if (dropped.size === 0) return graph;
  const edges = graph.edges.filter((edge) => !dropped.has(edge.from) && !dropped.has(edge.to));
  const used = new Set(edges.flatMap((edge) => [edge.from, edge.to]));
  const nodes = graph.nodes.filter((node) => !dropped.has(node.id) && (used.has(node.id) || node.id === graph.end));
  return { end: graph.end, nodes, edges };
}

function wordsOf(code: string): string[] {
  return code.slice(code.indexOf(":") + 1).split("-");
}

function withWord(code: string, at: number, to: string): string {
  const colon = code.indexOf(":") + 1;
  const words = code.slice(colon).split("-");
  words[at] = to;
  return code.slice(0, colon) + words.join("-");
}

interface Candidate {
  step: string;
  word: string;
  input: number;
  at: number;
}

// The graph with the steps that differ only by one variant word of one input made one: they share the
// station, mode, work, heat, amounts and every other input, and name that word in the input's code (not its
// first word) and, where it names it, in the made code; an input a step in the graph makes is never folded. The inputs become one item with the word as `*`, the
// made items likewise, the steps the first of them with the rest in `also`.
function foldVariants(graph: Graph): Graph {
  const nodeOf = new Map(graph.nodes.map((node) => [node.id, node]));
  const into = new Map<string, GraphEdge[]>();
  const outOf = new Map<string, GraphEdge>();
  for (const edge of graph.edges) {
    if (nodeOf.get(edge.to)?.kind === "step") {
      const list = into.get(edge.to) ?? [];
      list.push(edge);
      into.set(edge.to, list);
    }
    if (nodeOf.get(edge.from)?.kind === "step") outOf.set(edge.from, edge);
  }
  const made = new Set(graph.edges.map((edge) => edge.to));
  const groups = new Map<string, Candidate[]>();
  for (const node of graph.nodes) {
    if (node.kind !== "step") continue;
    const ins = into.get(node.id) ?? [];
    const outEdge = outOf.get(node.id);
    const out = outEdge === undefined ? undefined : nodeOf.get(outEdge.to);
    if (out?.code === undefined || ins.some((edge) => (nodeOf.get(edge.from)?.role ?? "loop") === "loop")) continue;
    const step = node.step!;
    ins.forEach((edge, input) => {
      if (made.has(edge.from)) return;
      const words = wordsOf(nodeOf.get(edge.from)!.code!);
      for (let j = 1; j < words.length; j++) {
        const word = words[j]!;
        const at = wordsOf(out.code!).indexOf(word);
        const key = JSON.stringify([
          step.station,
          step.mode,
          step.makes.count,
          step.work,
          step.heat,
          out.role,
          outEdge!.count,
          at < 0 ? out.code : withWord(out.code!, at, "*"),
          ins.map((other, k) => {
            const code = nodeOf.get(other.from)!.code!;
            return [k === input ? withWord(code, j, "*") : code, other.count, other.unit, other.kept];
          })
        ]);
        const list = groups.get(key) ?? [];
        list.push({ step: node.id, word, input, at });
        groups.set(key, list);
      }
    });
  }
  const taken = new Set<string>();
  const chosen = [...groups.values()]
    .filter((list) => new Set(list.map((c) => c.word)).size >= 2)
    .sort((a, b) => b.length - a.length);
  let edges = graph.edges;
  const dropped = new Set<string>();
  const added = new Map<string, GraphNode>();
  const replaced = new Map<string, string>();
  for (const list of chosen) {
    const members = list.filter((c, i) => !taken.has(c.step) && list.findIndex((o) => o.step === c.step) === i);
    if (new Set(members.map((c) => c.word)).size < 2) continue;
    for (const c of members) taken.add(c.step);
    const ordered = graph.nodes.filter((n) => members.some((c) => c.step === n.id));
    const first = members.find((c) => c.step === ordered[0]!.id)!;
    const byStep = new Map(members.map((c) => [c.step, c]));
    const inputOf = (id: string): GraphNode => nodeOf.get(into.get(id)![byStep.get(id)!.input]!.from)!;
    const outputOf = (id: string): GraphNode => nodeOf.get(outOf.get(id)!.to)!;
    const input = inputOf(first.step);
    const inputCode = withWord(input.code!, wordsOf(input.code!).indexOf(first.word), "*");
    const output = outputOf(first.step);
    const sameOut = members.every((c) => outputOf(c.step) === output);
    const outputCode = sameOut || first.at < 0 ? output.code! : withWord(output.code!, first.at, "*");
    const words = members.map((c) => c.word);
    const mergedInput: GraphNode = { id: inputCode, kind: "item", role: input.role, code: inputCode, variants: words, codes: members.map((c) => inputOf(c.step).code!), ...(members.some((c) => inputOf(c.step).ends) ? { ends: true } : {}) };
    const mergedOutput: GraphNode | undefined = sameOut
      ? undefined
      : { id: outputCode, kind: "item", role: output.role, code: outputCode, variants: words, codes: members.map((c) => outputOf(c.step).code!) };
    if ((nodeOf.has(inputCode) && !members.some((c) => inputOf(c.step).id === inputCode)) || (mergedOutput !== undefined && nodeOf.has(outputCode))) continue;
    const gone = new Map<string, string>();
    const varied = new Map<string, string>();
    for (const c of members) {
      if (c.step !== first.step) {
        gone.set(c.step, first.step);
        dropped.add(c.step);
      }
      varied.set(c.step, inputOf(c.step).id);
      if (mergedOutput !== undefined) {
        gone.set(outputOf(c.step).id, outputCode);
        replaced.set(outputOf(c.step).id, outputCode);
      }
    }
    added.set(inputCode, mergedInput);
    for (const c of members) replaced.set(inputOf(c.step).id, inputCode);
    if (mergedOutput !== undefined) added.set(outputCode, mergedOutput);
    const seen = new Set<string>();
    const next: GraphEdge[] = [];
    for (const edge of edges) {
      const from = varied.get(edge.to) === edge.from ? inputCode : (gone.get(edge.from) ?? edge.from);
      const to = gone.get(edge.to) ?? edge.to;
      const key = JSON.stringify([from, to, edge.count, edge.unit, edge.kept]);
      if (seen.has(key)) continue;
      seen.add(key);
      next.push({ ...edge, from, to });
    }
    edges = next;
    const head = nodeOf.get(first.step)!;
    nodeOf.set(first.step, { ...head, also: members.filter((c) => c.step !== first.step).map((c) => nodeOf.get(c.step)!.step!) });
  }
  if (taken.size === 0) return graph;
  const used = new Set(edges.flatMap((edge) => [edge.from, edge.to]));
  const nodes: GraphNode[] = [];
  const placed = new Set<string>();
  for (const node of graph.nodes) {
    if (dropped.has(node.id)) continue;
    const to = replaced.get(node.id);
    if (to !== undefined && added.has(to)) {
      if (!placed.has(to)) nodes.push(added.get(to)!);
      placed.add(to);
      if (!used.has(node.id) || to === node.id) continue;
    }
    if (used.has(node.id) || node.id === graph.end) nodes.push(nodeOf.get(node.id)!);
  }
  return { end: replaced.get(graph.end) ?? graph.end, nodes, edges };
}

// Marks each raw input that one step takes with its count, and takes the count off its edge.
function countLeaves(graph: Graph): Graph {
  const made = new Set(graph.edges.map((edge) => edge.to));
  const taken = new Map<string, number>();
  for (const edge of graph.edges) taken.set(edge.from, (taken.get(edge.from) ?? 0) + 1);
  const leaf = (id: string): boolean => {
    const node = graph.nodes.find((n) => n.id === id);
    return node?.kind === "item" && node.role === "input" && !made.has(id) && taken.get(id) === 1;
  };
  const nodes = graph.nodes.map((node) => ({ ...node }));
  const edges = graph.edges.map((edge) => {
    if (!leaf(edge.from)) return edge;
    const node = nodes.find((n) => n.id === edge.from)!;
    if (edge.count !== undefined) node.count = edge.count;
    if (edge.unit !== undefined) node.unit = edge.unit;
    if (edge.kept) node.kept = true;
    if (edge.bed) node.bed = true;
    return { from: edge.from, to: edge.to, ...(edge.kept ? { kept: true } : {}), ...(edge.bed ? { bed: true } : {}) };
  });
  return { end: graph.end, nodes, edges };
}

/**
 * The distinct steps that make a code, as a graph shows them.
 *
 * @param routes The export.
 * @param code A code of the export; a turned variant counts as its plain code.
 * @returns The steps that make `code`, one for each different station, work and takes; a step
 *   that only takes a made thing apart again is not one. Empty for a code no step makes.
 */
export function waysOf(routes: RouteFile, code: string): RouteStep[] {
  return builderOf(routes).byMaker.get(stripTurn(code)) ?? [];
}

function builderOf(routes: RouteFile): Builder {
  let builder = builders.get(routes);
  if (!builder) builders.set(routes, (builder = new Builder(routes, { canon: stripTurn })));
  return builder;
}

/**
 * The distinct steps that take a code, as a graph shows them.
 *
 * @param routes The export.
 * @param code A code of the export; a turned variant counts as its plain code.
 * @returns The steps that take `code` and are not ones that take a made thing apart, one for each different
 *   station, work and takes; empty for a code no step takes.
 */
export function waysFrom(routes: RouteFile, code: string): RouteStep[] {
  const builder = builderOf(routes);
  const wanted = builder.canon(code);
  return [...builder.byMaker.values()].flat().filter((step) => step.takes.some((take) => builder.canon(take.code) === wanted));
}

/**
 * The ways to make a thing, and to go on from it, that the routes know and a graph leaves out.
 *
 * @param routes The export the graph was built from.
 * @param graph A graph from `ownGraph` or `wholeRoute`.
 * @param roles The roles of the item nodes the graph expands: the states for an own graph, the states and plain items
 *   for a whole route. An item a whole route stops at (`ends`) is not expanded.
 * @returns A line for each such item of the graph with a way (see `waysOf`) that has no step node in it, and for
 *   each such item with a way (see `waysFrom`) into another such item that has no step node in it; empty when the
 *   graph shows every way of every thing it expands.
 */
export function missingWays(routes: RouteFile, graph: Graph, roles: readonly NodeRole[] = ["state"]): string[] {
  const shown = new Set(stepsShown(graph));
  const codesOf = (node: GraphNode): string[] => node.codes ?? [node.code!];
  const expanded = graph.nodes.filter((node) => node.kind === "item" && node.role !== undefined && roles.includes(node.role) && !node.ends);
  const here = new Set(expanded.flatMap((node) => codesOf(node).map(stripTurn)));
  const lines: string[] = [];
  for (const node of expanded) {
    for (const code of codesOf(node)) {
      for (const way of waysOf(routes, code))
        if (!shown.has(way.id)) lines.push(`${code} is made by step ${way.id}, which the graph does not show`);
      for (const way of waysFrom(routes, code)) {
        const made = stripTurn(way.makes.code);
        if (here.has(made) && !shown.has(way.id))
          lines.push(`${code} goes into step ${way.id}, which the graph does not show`);
      }
    }
  }
  return lines;
}

/**
 * The ids of the steps a graph draws.
 *
 * @param graph A graph from `ownGraph` or `wholeRoute`.
 * @returns The id of each step a step node stands for.
 */
export function stepsShown(graph: Graph): string[] {
  return graph.nodes.filter((node) => node.kind === "step").flatMap((node) => [node.step!, ...(node.also ?? [])].map((step) => step.id));
}

/**
 * The made codes of the export with two or more ways that the pages leave out.
 *
 * @param routes The export.
 * @param shown The ids of the steps the pages draw or list, whichever page does.
 * @returns A line for each made code with two or more ways (see `waysOf`) of which one is not in `shown`, naming the
 *   code and every one of its ways; turned variants of a code count as one. Empty when every way of every such code
 *   is shown somewhere.
 */
export function missingWaysAnywhere(routes: RouteFile, shown: ReadonlySet<string>): string[] {
  const lines: string[] = [];
  for (const code of new Set(routes.steps.map((step) => stripTurn(step.makes.code)))) {
    const ways = waysOf(routes, code);
    if (ways.length >= 2 && ways.some((way) => !shown.has(way.id)))
      lines.push(`${code} has ${ways.length} ways (${ways.map((way) => way.id).join(", ")}) and no page shows all of them`);
  }
  return lines;
}

/**
 * The code a take of the routes stands for.
 *
 * @param routes The export.
 * @param base Maps a code to the code its turned variants share; the code itself when absent.
 * @returns A function from a code to `base` of it, except that `X-*` is `X` when some step of `routes` makes `X`.
 */
export function canonOf(routes: RouteFile, base: (code: string) => string = (code) => code): (code: string) => string {
  const made = new Set(routes.steps.map((step) => base(step.makes.code)));
  return (code) => {
    const plain = base(code);
    return plain.endsWith("-*") && made.has(plain.slice(0, -2)) ? plain.slice(0, -2) : plain;
  };
}

const builders = new WeakMap<RouteFile, Builder>();

class Builder {
  readonly nodes = new Map<string, GraphNode>();
  readonly edges: GraphEdge[] = [];
  private readonly signatures = new Set<string>();
  readonly canon: (code: string) => string;
  readonly byMaker = new Map<string, RouteStep[]>();

  constructor(
    readonly routes: RouteFile,
    readonly options: GraphOptions
  ) {
    this.canon = canonOf(routes, options.canon);
    for (const step of withoutDismantling(routes.steps, this.canon)) {
      const code = this.canon(step.makes.code);
      let list = this.byMaker.get(code);
      if (!list) this.byMaker.set(code, (list = []));
      if (!list.some((other) => this.signature(other) === this.signature(step))) list.push(step);
    }
  }

  signature(step: RouteStep): string {
    const takes = step.takes.map(
      (t) => `${this.canon(t.code)}*${t.count}${t.unit ?? ""}${t.kept ? "!" : ""}`
    );
    return JSON.stringify([
      this.canon(step.makes.code),
      step.makes.count,
      step.station,
      step.mode,
      takes,
      step.work,
      step.heat
    ]);
  }

  item(code: string, role: NodeRole): GraphNode {
    let node = this.nodes.get(code);
    if (!node) this.nodes.set(code, (node = { id: code, kind: "item", role, code }));
    return node;
  }

  addStep(step: RouteStep, out: string): GraphNode {
    const id = `step:${step.id}`;
    const node: GraphNode = { id, kind: "step", step };
    this.nodes.set(id, node);
    this.edges.push({ from: id, to: out, count: step.makes.count });
    return node;
  }

  take(step: GraphNode, take: RouteTake, from: string): void {
    this.edges.push({ from, to: step.id, count: take.count, unit: take.unit, kept: take.kept, ...(take.bed ? { bed: true } : {}) });
  }

  graph(end: string): Graph {
    const whole: Graph = { end, nodes: [...this.nodes.values()], edges: this.edges };
    return countLeaves(breakCycles(this.options.unfolded ? whole : foldVariants(whole)));
  }
}

function known(routes: RouteFile, canon: (code: string) => string, code: string): boolean {
  return routes.steps.some(
    (s) => canon(s.makes.code) === code || s.takes.some((t) => canon(t.code) === code)
  );
}

// Every step that makes one of `states`, with what each takes. A taken code
// that is itself a state is expanded by its own steps; any other ends the graph.
export function ownGraph(
  routes: RouteFile,
  states: readonly string[],
  options: GraphOptions = {}
): Graph {
  const b = new Builder(routes, options);
  const set = new Set(states.map((s) => b.canon(s)));
  const problems = [...set]
    .filter((s) => !known(routes, b.canon, s))
    .map((s) => `part state ${s} is in no step`);
  if (problems.length > 0) throw new RouteError(problems);

  const end = b.canon(states[states.length - 1]!);
  for (const state of set) b.item(state, "state");
  for (const state of set) {
    for (const step of b.byMaker.get(state) ?? []) {
      const node = b.addStep(step, state);
      for (const take of step.takes) {
        const code = b.canon(take.code);
        b.item(code, "input");
        b.take(node, take, code);
      }
    }
  }
  return b.graph(end);
}

// The route from `end` back to raw goods. A code met again on its own path
// ends there as a loop node; a thing a step only keeps, and one `stop` names, ends there as an input;
// a code that many parts take is folded unless opened, with the count of the steps this route would go on through.
export function wholeRoute(routes: RouteFile, end: string, options: GraphOptions = {}): Graph {
  const b = new Builder(routes, options);
  const target = b.canon(end);
  if (!known(routes, b.canon, target)) throw new RouteError([`route end ${target} is in no step`]);

  const foldAt = options.foldAt ?? FOLD_AT;
  const users = new Map<string, Set<string>>();
  for (const step of routes.steps)
    for (const take of step.takes) {
      const code = b.canon(take.code);
      let set = users.get(code);
      if (!set) users.set(code, (set = new Set()));
      set.add(b.canon(step.makes.code));
    }
  const folded = (code: string): boolean =>
    (users.get(code)?.size ?? 0) >= foldAt &&
    !options.open?.has(code) &&
    (b.byMaker.get(code)?.length ?? 0) > 0;

  const stops = (take: RouteTake): boolean => take.kept === true || options.stop?.(b.canon(take.code)) === true;

  const behind = (code: string, seen = new Set<string>()): number => {
    for (const step of b.byMaker.get(code) ?? []) {
      if (seen.has(step.id)) continue;
      seen.add(step.id);
      for (const take of step.takes) if (!stops(take)) behind(b.canon(take.code), seen);
    }
    return seen.size;
  };

  const done = new Set<string>();
  const visit = (code: string, path: readonly string[]): void => {
    if (done.has(code)) return;
    done.add(code);
    const here = [...path, code];
    for (const step of b.byMaker.get(code) ?? []) {
      const node = b.addStep(step, code);
      for (const take of step.takes) {
        const taken = b.canon(take.code);
        if (here.includes(taken)) {
          const id = `${taken}~loop~${step.id}`;
          b.nodes.set(id, { id, kind: "item", role: "loop", code: taken });
          b.take(node, take, id);
        } else if (stops(take)) {
          if (!b.nodes.has(taken)) b.item(taken, "input").ends = true;
          b.take(node, take, taken);
        } else if (folded(taken)) {
          const item = b.item(taken, "folded");
          item.role = "folded";
          item.hidden = behind(taken);
          delete item.ends;
          b.take(node, take, taken);
        } else {
          delete b.item(taken, "input").ends;
          b.take(node, take, taken);
          visit(taken, here);
        }
      }
    }
  };

  b.item(target, "state");
  visit(target, []);
  return b.graph(target);
}
