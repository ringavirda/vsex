// A laid-out route graph as HTML and SVG: the top-to-bottom plane always, the
// left-to-right one too when it fits the article column. Words, names, pictures and links come
// from the caller; this file holds none.
import { layoutGraph, type ItemContent, type Layout, type PlacedNode } from "./graphLayout.js";
import { type Graph, type GraphNode, type RouteStep, type RouteWork } from "./routes.js";

export interface GraphLabels {
  hand: string;
  machine: string;
  kept: string;
  bed: string;
  loop: string;
  folded(hidden: number): string;
  hits(n: number): string;
  bareHands: string;
  seconds(n: number): string;
  passes(gaps: number[]): string;
  // Degrees Celsius.
  heat(n: number): string;
  // The amounts of a step are for this many of what it makes.
  per(n: number): string;
  // What an item that stands for several variants says of them, given the words that tell them apart.
  any(words: string[]): string;
  // The line under a graph wider than the screen it scrolls in.
  scroll: string;
}

export interface GraphContext {
  name(code: string): string;
  // Where a node leads, or undefined for plain text.
  href(code: string): string | undefined;
  // A picture's URL, or undefined when there is none: no box is written.
  pic(code: string): string | undefined;
  labels: GraphLabels;
}

// Pixels: the room inside the graph's box on a part page at 1440 px. A
// left-to-right plane wider than this is not written.
export const COLUMN = 1070;

function escape(text: string): string {
  return text
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function box(p: PlacedNode): string {
  return `style="left:${p.x}px;top:${p.y}px;width:${p.w}px;height:${p.h}px"`;
}

function picture(ctx: GraphContext, code: string | undefined): string {
  const src = code === undefined ? undefined : ctx.pic(code);
  return src === undefined ? "" : `<img class="gpic" src="${escape(src)}" alt="" loading="lazy">`;
}

export function workLine(work: RouteWork, ctx: GraphContext): string {
  const parts: string[] = [];
  if (work.tool) parts.push(ctx.name(work.tool));
  else if (work.hits !== undefined) parts.push(ctx.labels.bareHands);
  if (work.hits !== undefined) parts.push(ctx.labels.hits(work.hits));
  if (work.seconds !== undefined) parts.push(ctx.labels.seconds(work.seconds));
  if (work.passes) parts.push(ctx.labels.passes(work.passes));
  return parts.join(", ");
}

// The notes under an item's name: its amount, kept and variants in one, then what its role says.
function itemNotes(node: GraphNode, ctx: GraphContext): { held: string; role: string } {
  const amount =
    node.count !== undefined && (node.count !== 1 || node.unit)
      ? `${node.count}${node.unit ? ` ${node.unit}` : ""}`
      : "";
  const any = node.variants === undefined ? "" : ctx.labels.any(node.variants);
  const held = [amount, node.kept ? ctx.labels.kept : node.bed ? ctx.labels.bed : "", any].filter((part) => part !== "").join(", ");
  const role = node.role === "loop" ? ctx.labels.loop : node.role === "folded" ? ctx.labels.folded(node.hidden ?? 0) : "";
  return { held, role };
}

function itemNode(p: PlacedNode, ctx: GraphContext): string {
  const { node } = p;
  const code = node.code!;
  const role = node.role ?? "input";
  const name = escape(ctx.name(code));
  const notes = itemNotes(node, ctx);
  let note = notes.role === "" ? "" : `<span class="gnote">${escape(notes.role)}</span>`;
  if (notes.held !== "") note = `<span class="gnote${node.count !== undefined && (node.count !== 1 || node.unit) ? " gcountn" : ""}">${escape(notes.held)}</span>${note}`;
  const sample = node.codes?.[0] ?? code;
  const href = role === "loop" ? undefined : ctx.href(sample);
  const inner = `${picture(ctx, sample)}<span class="gname">${name}</span>${note}`;
  const attrs = `class="gnode gitem g${role}" data-code="${escape(code)}" ${box(p)}`;
  return href === undefined
    ? `<div ${attrs}>${inner}</div>`
    : `<a ${attrs} href="${escape(href)}">${inner}</a>`;
}

// The texts of a step under its station name: each piece of work, the heat, the count made.
function stepTexts(step: RouteStep, ctx: GraphContext): string[] {
  const texts = (step.work ?? []).map((work) => workLine(work, ctx)).filter((line) => line !== "");
  if (step.heat !== undefined) texts.push(ctx.labels.heat(step.heat));
  if (step.makes.count > 1) texts.push(ctx.labels.per(step.makes.count));
  return texts;
}

function stepNode(p: PlacedNode, ctx: GraphContext): string {
  const step = p.node.step!;
  const lines: string[] = [];
  if (step.station !== undefined) lines.push(`<span class="gname">${escape(ctx.name(step.station))}</span>`);
  for (const text of stepTexts(step, ctx)) lines.push(`<span class="gwork">${escape(text)}</span>`);
  const kind = step.mode === "machine" ? ctx.labels.machine : ctx.labels.hand;
  const inner = `${picture(ctx, step.station)}<span class="gkind">${escape(kind)}</span>${lines.join("")}`;
  return `<div class="gnode gstep g${step.mode}" data-step="${escape(step.id)}" ${box(p)}>${inner}</div>`;
}

function edges(layout: Layout, graph: Graph, ctx: GraphContext): string {
  return layout.edges
    .map((placed, i) => {
      const edge = graph.edges[i]!;
      const kept = edge.kept ? " gkept" : "";
      const count =
        edge.count !== undefined && (edge.count !== 1 || edge.unit)
          ? `${edge.count}${edge.unit ? ` ${edge.unit}` : ""}`
          : "";
      const text = count
        ? `<text class="gcount" x="${Math.round(placed.at.x)}" y="${Math.round(placed.at.y)}">${escape(count)}</text>`
        : "";
      const title = edge.kept ? `<title>${escape(ctx.labels.kept)}</title>` : "";
      return `<path class="gedge${kept}" d="${placed.d}" fill="none">${title}</path><polygon class="ghead${kept}" points="${placed.head}"/>${text}`;
    })
    .join("");
}

function plane(layout: Layout, graph: Graph, ctx: GraphContext): string {
  const nodes = layout.nodes
    .map((p) => (p.node.kind === "step" ? stepNode(p, ctx) : itemNode(p, ctx)))
    .join("");
  const svg = `<svg class="gedges" width="${layout.width}" height="${layout.height}" viewBox="0 0 ${layout.width} ${layout.height}" aria-hidden="true">${edges(layout, graph, ctx)}</svg>`;
  return `<div class="graph-${layout.dir}" style="width:${layout.width}px;height:${layout.height}px">${svg}${nodes}</div>`;
}

// The graph as one `div.graph` holding a `div.graph-tb` and, when it is at most
// COLUMN wide, a `div.graph-lr` before it, each with an svg of the arrows and a
// positioned node per item and step. `data-lr` is on `div.graph` when the
// left-to-right plane is there. `div.graph` is in a `div.graphscroll`, which scrolls
// sideways, and that in a `div.graphframe` with a hint line a script shows when it scrolls.
export function graphHtml(graph: Graph, ctx: GraphContext, kind: "own" | "whole"): string {
  const content = (node: GraphNode): ItemContent => {
    if (node.kind === "step") {
      const station = node.step!.station;
      return { name: station === undefined ? "" : ctx.name(station), picture: station !== undefined && ctx.pic(station) !== undefined, notes: stepTexts(node.step!, ctx) };
    }
    const notes = itemNotes(node, ctx);
    return { name: ctx.name(node.code!), picture: ctx.pic(node.codes?.[0] ?? node.code!) !== undefined, notes: [notes.held, notes.role].filter((text) => text !== "") };
  };
  const lr = layoutGraph(graph, "lr", content);
  const fits = lr.width <= COLUMN;
  const planes = (fits ? plane(lr, graph, ctx) : "") + plane(layoutGraph(graph, "tb", content), graph, ctx);
  return `<div class="graphframe"><div class="graphscroll"><div class="graph" data-graph="${kind}" data-end="${escape(graph.end)}"${fits ? " data-lr" : ""}>${planes}</div></div><p class="graphhint" hidden>${escape(ctx.labels.scroll)}</p></div>`;
}
