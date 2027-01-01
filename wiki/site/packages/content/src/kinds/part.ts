// The body of a part or material page: how it is made as a graph, then one
// panel for each state of the thing with what it takes, where it is used and
// what goes wrong. Codes come in; names, links and pictures are the caller's.
import { COLUMN, graphHtml, type GraphContext } from "../graphHtml.js";
import { layoutGraph } from "../graphLayout.js";
import { escapeHtml } from "../naming.js";
import { missingWays, ownGraph, stepsShown, stripTurn, wholeRoute, type Graph, type RouteFile } from "../routes.js";
import { STRINGS } from "../strings.js";
import { usedByStation } from "./material.js";
import {
  foldedList,
  graphLabels,
  missingUses,
  routeCodes,
  takesList,
  useItem,
  usesOf,
  type NameContext,
  type Use
} from "./routeText.js";

export interface PartFact {
  label: string;
  value: string;
  // Set for a value that is a code.
  code?: boolean;
}

export interface PartState {
  // The state's address: `<page>/#<id>`, also the panel's anchor.
  id: string;
  name: string;
  // Markdown of the state's picture, empty when it has none.
  figure: string;
  facts: PartFact[];
  // What the game says the thing is; empty when it says nothing.
  description: string;
  // Markdown of the writer's text of this state alone, its headings below level 2; empty when the page shows it elsewhere.
  text: string;
  // Markdown of what goes wrong with this state, empty when none is written.
  wrong: string;
  // HTML of the recipes that make the state, shown only where the routes know no step of it.
  recipes: string;
}

export interface PartInput {
  kind: "part" | "material";
  states: PartState[];
  // Null when the route export is missing.
  routes: RouteFile | null;
  // The id of the state of this page that a code of the routes stands for, as the routes write it
  // (a turned variant included); undefined for a code of another page.
  stateOf: (code: string) => string | undefined;
  context: NameContext;
}

export interface PartBody {
  // Markdown with raw HTML; each hand-written piece stands between blank lines.
  markdown: string;
  // Whether the page shows a graph.
  graphed: boolean;
  // Ways to make a thing of the page that the routes know and the graphs leave out, and uses of its states that the
  // panels leave out; empty when none.
  problems: string[];
  // The ids of the steps the page draws in its graphs or lists in its panels.
  shown: string[];
}

function column(title: string, content: string): string {
  return content === "" ? "" : `<div>\n\n<p class="coltitle">${escapeHtml(title)}</p>\n\n${content}\n\n</div>`;
}

// The state of this page of each code of the routes, the turned variants of a code as one.
function stateIndex(routes: RouteFile, stateOf: PartInput["stateOf"]): Map<string, string> {
  const index = new Map<string, string>();
  for (const step of routes.steps) {
    for (const code of [step.makes.code, ...step.takes.map((take) => take.code)]) {
      const id = stateOf(code);
      if (id !== undefined) index.set(stripTurn(code), id);
    }
  }
  return index;
}

function stateCodes(state: PartState, index: ReadonlyMap<string, string>): Set<string> {
  return new Set([...index].filter(([, id]) => id === state.id).map(([code]) => code));
}

// The uses as list items: a made code that is made at several stations names the way of each, and items that read alike are one.
function useItems(uses: Use[], context: NameContext): string[] {
  const stations = new Map<string, Set<string>>();
  for (const use of uses) {
    const made = stripTurn(use.code);
    stations.set(made, (stations.get(made) ?? new Set()).add(use.station ?? ""));
  }
  const items = uses.map((use) => useItem(use, context, (stations.get(stripTurn(use.code))?.size ?? 0) > 1));
  const read = (item: string): string => item.replace(/<[^>]*>/g, "");
  return items.filter((item, at) => items.findIndex((first) => read(first) === read(item)) === at);
}

// `drawn` are the steps the state's graph shows, which "What it takes" leaves out.
function panel(
  state: PartState,
  input: PartInput,
  routes: RouteFile | null,
  index: ReadonlyMap<string, string>,
  graph: string,
  drawn: ReadonlySet<string>
): string {
  const codes = stateCodes(state, index);
  const steps = routes === null ? [] : routes.steps.filter((step) => codes.has(stripTurn(step.makes.code)));
  const takes =
    routes !== null && steps.length > 0
      ? takesList(
          steps.filter((step) => !drawn.has(step.id)),
          input.context
        )
      : state.recipes;
  const uses = routes === null ? [] : usesOf(routes, codes);
  const used =
    input.kind === "material"
      ? usedByStation(uses, input.context)
      : foldedList(useItems(uses, input.context));
  const facts = state.facts
    .map((fact) => `<div><dt>${escapeHtml(fact.label)}</dt><dd>${fact.code ? `<code>${escapeHtml(fact.value)}</code>` : escapeHtml(fact.value)}</dd></div>`)
    .join("");
  const columns = [
    column(STRINGS.part.takes, takes),
    column(STRINGS.part.usedIn, used),
    column(STRINGS.part.wrong, state.wrong)
  ].filter((entry) => entry !== "");
  return [
    `<section class="state" data-state="${escapeHtml(state.id)}">\n\n<div class="statehead">`,
    state.figure,
    `<div><h2 id="${escapeHtml(state.id)}">${escapeHtml(state.name)}</h2><dl class="facts">${facts}</dl></div></div>`,
    state.description === "" ? "" : `<p class="statelead">${escapeHtml(state.description)}</p>`,
    state.text,
    graph,
    columns.length === 0 ? "" : `<div class="cols">\n\n${columns.join("\n\n")}\n\n</div>`,
    input.states.length < 2
      ? ""
      : `<nav class="members"><p class="coltitle">${escapeHtml(STRINGS.part.members)}</p><ul>${input.states
          .filter((other, at, all) => other.name !== state.name && all.findIndex((first) => first.name === other.name) === at)
          .map((other) => `<li><a href="#${escapeHtml(other.id)}">${escapeHtml(other.name)}</a></li>`)
          .join("")}</ul></nav>`,
    "</section>"
  ]
    .filter((piece) => piece !== "")
    .join("\n\n");
}

// The state nothing in the graph takes: the finished thing. Of several, the one listed last.
function finishedCode(own: Graph, ordered: readonly string[]): string {
  const taken = new Set(own.edges.map((edge) => edge.from));
  const sinks = ordered.filter((code) => own.nodes.some((node) => node.id === code && node.role === "state") && !taken.has(code));
  return sinks[sinks.length - 1] ?? own.end;
}

// The graph the page's panels open on: every state's steps together, unfolded, whose finished state the page opens on.
function pageGraph(input: PartInput, routes: RouteFile, index: ReadonlyMap<string, string>): Graph | null {
  const codes = routeCodes(routes);
  const ordered = input.states.flatMap((state) => codes.filter((code) => index.get(code) === state.id));
  if (ordered.length === 0) return null;
  const found = ownGraph(routes, ordered, { canon: stripTurn, unfolded: true });
  if (found.edges.length === 0) return null;
  return { ...found, end: finishedCode(found, ordered.map(stripTurn)) };
}

// The graphs of one state alone: its own steps, with every other state of the page an input, and the whole route
// back to raw goods and to the other states of the page, where it stops. There is no whole route where it adds no step
// to the state's own, or the state is one of several variants drawn as one. Null for a state no step makes.
function stateGraphs(
  state: PartState,
  routes: RouteFile,
  index: ReadonlyMap<string, string>
): { own: Graph; whole: Graph | null } | null {
  const ordered = routeCodes(routes).filter((code) => index.get(code) === state.id);
  if (ordered.length === 0) return null;
  const found = ownGraph(routes, ordered, { canon: stripTurn });
  if (found.edges.length === 0) return null;
  const end = finishedCode(ownGraph(routes, ordered, { canon: stripTurn, unfolded: true }), ordered);
  const whole = fitted(routes, end, (code) => (index.get(code) ?? state.id) !== state.id);
  const drawn = new Set(stepsShown(found));
  const adds = stepsShown(whole).some((id) => !drawn.has(id));
  const folded = found.nodes.some((node) => node.role === "state" && node.variants !== undefined);
  return { own: found, whole: adds && !folded ? whole : null };
}

// The whole route folded at the export's usual count, or at a lower one while the left-to-right plane
// is wider than the column.
function fitted(routes: RouteFile, end: string, stop: (code: string) => boolean): Graph {
  let graph = wholeRoute(routes, end, { canon: stripTurn, stop });
  for (const foldAt of [3, 2]) {
    if (layoutGraph(graph, "lr").width <= COLUMN) break;
    graph = wholeRoute(routes, end, { canon: stripTurn, foldAt, stop });
  }
  return graph;
}

function graphBox(input: PartInput, graph: { own: Graph; whole: Graph | null }): string {
  const context: GraphContext = { ...input.context, labels: graphLabels() };
  const whole = graph.whole !== null && input.kind === "part";
  const button = whole
    ? `<button type="button" class="btn" data-whole hidden data-whole-text="${escapeHtml(STRINGS.part.showWhole)}" data-own-text="${escapeHtml(STRINGS.part.showOwn)}">${escapeHtml(STRINGS.part.showWhole)}</button>`
    : "";
  return [
    `<section class="graphbox"><div class="graphhead"><h3>${escapeHtml(STRINGS.part.how)}</h3>${button}</div>`,
    `<div class="graphview" data-view="own">${graphHtml(graph.own, context, "own")}</div>`,
    whole ? `<div class="graphview" data-view="whole">${graphHtml(graph.whole!, context, "whole")}</div>` : "",
    "</section>"
  ]
    .filter((piece) => piece !== "")
    .join("\n");
}

/**
 * The graph and the state panels of a part or material page.
 *
 * @param input The states in page order, the routes and how codes are named and linked.
 * @returns The page's markdown; the panels' container names the state that opens first
 *   (`data-open`): the finished one of the graph, where the page list says nothing. A page whose states no step makes or takes has no graph, and a
 *   state with no step shows its recipes in "What it takes". A material has the graph of its own
 *   steps only, and its uses are grouped by station.
 */
export function partBody(input: PartInput): PartBody {
  const routes = input.routes;
  const index = routes === null ? new Map<string, string>() : stateIndex(routes, input.stateOf);
  const page = routes === null ? null : pageGraph(input, routes, index);
  const graphs = new Map(input.states.map((state) => [state.id, routes === null ? null : stateGraphs(state, routes, index)]));
  const panels = input.states.map((state) => {
    const graph = graphs.get(state.id) ?? null;
    const drawn = new Set(graph === null ? [] : stepsShown(graph.own));
    return panel(state, input, routes, index, graph === null ? "" : graphBox(input, graph), drawn);
  });
  const open = page === null ? undefined : index.get(page.end);
  const opens = open === undefined ? "" : ` data-open="${escapeHtml(open)}"`;
  const drawn = [...graphs.values()].filter((graph) => graph !== null);
  const problems =
    routes === null
      ? []
      : [
          ...drawn.flatMap((graph) => [
            ...missingWays(routes, graph.own),
            ...(graph.whole === null || input.kind !== "part" ? [] : missingWays(routes, graph.whole, ["state", "input"]))
          ]),
          ...(page === null
            ? []
            : input.states.flatMap((state) => {
                const codes = stateCodes(state, index);
                return missingUses(routes, codes, usesOf(routes, codes));
              }))
        ];
  const listed =
    routes === null
      ? []
      : input.states.flatMap((state) => {
          const codes = stateCodes(state, index);
          return routes.steps.filter((step) => codes.has(stripTurn(step.makes.code))).map((step) => step.id);
        });
  const shown = [
    ...drawn.flatMap((graph) => [...stepsShown(graph.own), ...(graph.whole === null || input.kind !== "part" ? [] : stepsShown(graph.whole))]),
    ...listed
  ];
  return { markdown: `<div class="states"${opens}>\n\n${panels.join("\n\n")}\n\n</div>`, graphed: drawn.length > 0, problems, shown };
}
