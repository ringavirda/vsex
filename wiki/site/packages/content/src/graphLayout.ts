// Places a route graph on a plane from fixed node sizes: layers from raw to
// finished, an order across each layer that keeps neighbours near, and
// positions in both directions. No node is measured and none is placed by hand.
import type { Graph, GraphNode } from "./routes.js";

export type Direction = "lr" | "tb";

export interface Size {
  w: number;
  h: number;
}

// Pixels. An item holds a picture and a name; a step a station, work and heat.
export const NODE_SIZE: Readonly<Record<"item" | "step", Size>> = {
  item: { w: 104, h: 52 },
  step: { w: 120, h: 68 }
};

// A step: the mode label, then a line each for the station, every piece of work and the heat.
const STEP_HEAD = 26;
const STEP_LINE = 17;
// A station name and a line of work wrap at about this many characters.
const STEP_NAME_CHARS = 15;
const STEP_WORK_CHARS = 17;

/**
 * What a card holds besides what the graph says: the name it shows as the page writes it, whether it has a
 * picture, and the texts under the name (an item's notes, a step's lines of work).
 */
export interface ItemContent {
  name: string;
  picture: boolean;
  // Absent for a card whose lines are counted from its node: one line for each piece of work, the heat and the
  // count made of a step, one for an item that has a note.
  notes?: string[];
}

// Pixels of an item card: padding and border, the picture, a line of a name, the line under the name. A name
// wraps at about this many characters.
const ITEM_FRAME = 14;
const ITEM_PICTURE = 30;
const ITEM_LINE = 17;
const ITEM_NOTE = 17;
const NAME_CHARS = 11;
const NOTE_CHARS = 14;

/**
 * The box a node takes on the plane, in pixels.
 *
 * @param node The node.
 * @param content What the node holds: an item's name and notes, a step's station name and lines of work; absent for one with a one-line name and no
 *   picture. A node is at least `NODE_SIZE` high and grows to hold its picture and its wrapped name, an item the line
 *   under the name (an amount other than one, kept, made again, folded, or variants) and a step its lines of work.
 */
export function nodeSize(node: GraphNode, content?: ItemContent): Size {
  if (node.kind === "step") {
    const lines =
      content?.notes?.reduce((sum, text) => sum + wrappedLines(text, STEP_WORK_CHARS), 0) ??
      (node.step?.work?.length ?? 0) + (node.step?.heat !== undefined ? 1 : 0) + ((node.step?.makes.count ?? 1) > 1 ? 1 : 0);
    const name = wrappedLines(content?.name ?? "", STEP_NAME_CHARS);
    const h = STEP_HEAD + STEP_LINE * (lines + name) + (content?.picture ? ITEM_PICTURE : 0);
    return { w: NODE_SIZE.step.w, h: Math.max(NODE_SIZE.step.h, h) };
  }
  const note =
    (node.count !== undefined && (node.count !== 1 || node.unit !== undefined)) ||
    node.kept === true ||
    node.variants !== undefined ||
    node.role === "loop" ||
    node.role === "folded";
  const noteLines = content?.notes?.reduce((sum, text) => sum + wrappedLines(text, NOTE_CHARS), 0) ?? (note ? 1 : 0);
  const h = ITEM_FRAME + (content?.picture ? ITEM_PICTURE : 0) + wrappedLines(content?.name ?? "", NAME_CHARS) * ITEM_LINE + noteLines * ITEM_NOTE;
  return { w: NODE_SIZE.item.w, h: Math.max(NODE_SIZE.item.h, h) };
}

// The lines a name takes when words wrap at `chars` characters and a longer word breaks; one for an empty name.
function wrappedLines(name: string, chars: number): number {
  let lines = 1;
  let used = 0;
  for (const word of name.split(/\s+/).filter((part) => part !== "")) {
    const rows = Math.ceil(word.length / chars);
    if (used > 0 && used + 1 + word.length <= chars) used += 1 + word.length;
    else {
      if (used > 0) lines += 1;
      lines += rows - 1;
      used = word.length - (rows - 1) * chars;
    }
  }
  return lines;
}

const GAP_CROSS = 14;
const GAP_MAIN = 32;
const MARGIN = 8;
const HEAD = 8;
const SWEEPS = 4;
const RELAX = 6;

export interface PlacedNode {
  node: GraphNode;
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface PlacedEdge {
  from: string;
  to: string;
  // SVG path from the source's exit to the target's entry.
  d: string;
  // Where a count is written: the middle of the path's bend.
  at: { x: number; y: number };
  // Arrowhead as SVG polygon points, its tip on the target's edge.
  head: string;
}

export interface Layout {
  dir: Direction;
  width: number;
  height: number;
  nodes: PlacedNode[];
  edges: PlacedEdge[];
}

// Layer of each node: its longest distance to a sink, counted back from the
// last layer, so a raw input sits next to the step that takes it.
function layers(graph: Graph): Map<string, number> {
  const out = new Map<string, string[]>();
  for (const node of graph.nodes) out.set(node.id, []);
  for (const edge of graph.edges) out.get(edge.from)!.push(edge.to);

  const depth = new Map<string, number>();
  const active = new Set<string>();
  const walk = (id: string): number => {
    const known = depth.get(id);
    if (known !== undefined) return known;
    if (active.has(id)) throw new Error(`route graph has a cycle at ${id}`);
    active.add(id);
    let d = 0;
    for (const next of out.get(id)!) d = Math.max(d, walk(next) + 1);
    active.delete(id);
    depth.set(id, d);
    return d;
  };
  let max = 0;
  for (const node of graph.nodes) max = Math.max(max, walk(node.id));
  return new Map(graph.nodes.map((n) => [n.id, max - depth.get(n.id)!]));
}

// Node ids by layer, ordered by sweeps of the mean position of the neighbours
// on the side swept from.
function order(graph: Graph, layer: Map<string, number>): string[][] {
  const count = Math.max(...layer.values()) + 1;
  const rows: string[][] = Array.from({ length: count }, () => []);
  for (const node of graph.nodes) rows[layer.get(node.id)!]!.push(node.id);

  const before = new Map<string, string[]>();
  const after = new Map<string, string[]>();
  for (const node of graph.nodes) {
    before.set(node.id, []);
    after.set(node.id, []);
  }
  for (const edge of graph.edges) {
    before.get(edge.to)!.push(edge.from);
    after.get(edge.from)!.push(edge.to);
  }

  const index = new Map<string, number>();
  const reindex = (): void => rows.forEach((row) => row.forEach((id, i) => index.set(id, i)));
  reindex();
  const nodeOf = new Map(graph.nodes.map((n) => [n.id, n]));
  // Among equals a hand step lies before a machine step, so branches stack by hand above, by machine below.
  const rank = (id: string): number => {
    const mode = nodeOf.get(id)!.step?.mode;
    return mode === "hand" ? 0 : mode === "machine" ? 1 : 0;
  };
  const sweep = (row: string[], from: Map<string, string[]>): void => {
    const key = new Map<string, number>();
    row.forEach((id, i) => {
      const near = from.get(id)!;
      key.set(
        id,
        near.length === 0 ? i : near.reduce((sum, n) => sum + index.get(n)!, 0) / near.length
      );
    });
    row.sort((a, b) => key.get(a)! - key.get(b)! || rank(a) - rank(b) || index.get(a)! - index.get(b)!);
  };
  for (let n = 0; n < SWEEPS; n++) {
    for (let l = 1; l < count; l++) {
      sweep(rows[l]!, before);
      reindex();
    }
    for (let l = count - 2; l >= 0; l--) {
      sweep(rows[l]!, after);
      reindex();
    }
  }
  return rows;
}

// Positions along the cross axis, one layer after another pulled toward the
// mean of its neighbours and then pushed apart, never past each other.
function spread(rows: string[][], graph: Graph, size: Map<string, number>): Map<string, number> {
  const pos = new Map<string, number>();
  for (const row of rows) {
    let at = 0;
    for (const id of row) {
      pos.set(id, at);
      at += size.get(id)! + GAP_CROSS;
    }
  }
  const near = new Map<string, string[]>();
  for (const node of graph.nodes) near.set(node.id, []);
  for (const edge of graph.edges) {
    near.get(edge.from)!.push(edge.to);
    near.get(edge.to)!.push(edge.from);
  }
  const centre = (id: string): number => pos.get(id)! + size.get(id)! / 2;
  const pass = (row: string[]): void => {
    const wanted = row.map((id) => {
      const list = near.get(id)!;
      return (
        (list.length === 0
          ? centre(id)
          : list.reduce((sum, n) => sum + centre(n), 0) / list.length) -
        size.get(id)! / 2
      );
    });
    const placed: number[] = [];
    row.forEach((id, i) => {
      const least = i === 0 ? -Infinity : placed[i - 1]! + size.get(row[i - 1]!)! + GAP_CROSS;
      placed.push(Math.max(wanted[i]!, least));
    });
    const shift = row.reduce((sum, _, i) => sum + wanted[i]! - placed[i]!, 0) / row.length;
    row.forEach((id, i) => pos.set(id, placed[i]! + shift));
  };
  for (let n = 0; n < RELAX; n++) {
    rows.forEach(pass);
    [...rows].reverse().forEach(pass);
  }
  return pos;
}

// The graph laid out in one direction: layers run left to right for "lr",
// top to bottom for "tb". Boxes of one layer never overlap, and no two layers
// share a band. `content` says what each item holds, as `nodeSize` takes it.
export function layoutGraph(graph: Graph, dir: Direction, content?: (node: GraphNode) => ItemContent): Layout {
  const layer = layers(graph);
  const rows = order(graph, layer);
  const lr = dir === "lr";
  const nodes = new Map(graph.nodes.map((n) => [n.id, n]));
  const sizeOf = (id: string): Size => {
    const node = nodes.get(id)!;
    return nodeSize(node, content?.(node));
  };
  const crossOf = new Map([...nodes.keys()].map((id) => [id, lr ? sizeOf(id).h : sizeOf(id).w]));
  const mainOf = (id: string): number => (lr ? sizeOf(id).w : sizeOf(id).h);

  const cross = spread(rows, graph, crossOf);
  const low = Math.min(...cross.values());
  const bands: number[] = [];
  let main = MARGIN;
  rows.forEach((row) => {
    bands.push(main);
    main += Math.max(...row.map(mainOf)) + GAP_MAIN;
  });
  main -= GAP_MAIN;

  const placed = new Map<string, PlacedNode>();
  let across = 0;
  for (const [id, node] of nodes) {
    const { w, h } = sizeOf(id);
    const band = bands[layer.get(id)!]!;
    const along = band + (Math.max(...rows[layer.get(id)!]!.map(mainOf)) - mainOf(id)) / 2;
    const offset = cross.get(id)! - low + MARGIN;
    const [x, y] = lr ? [along, offset] : [offset, along];
    placed.set(id, { node, x: Math.round(x), y: Math.round(y), w, h });
    across = Math.max(across, offset + crossOf.get(id)!);
  }

  const edges = graph.edges.map((edge): PlacedEdge => {
    const a = placed.get(edge.from)!;
    const b = placed.get(edge.to)!;
    if (lr) {
      const sx = a.x + a.w;
      const sy = a.y + a.h / 2;
      const ex = b.x;
      const ey = b.y + b.h / 2;
      const mx = Math.round((sx + ex) / 2);
      return {
        from: edge.from,
        to: edge.to,
        d: `M${sx} ${sy}H${mx}V${ey}H${ex}`,
        at: { x: mx, y: (sy + ey) / 2 },
        head: `${ex},${ey} ${ex - HEAD},${ey - HEAD / 2} ${ex - HEAD},${ey + HEAD / 2}`
      };
    }
    const sx = a.x + a.w / 2;
    const sy = a.y + a.h;
    const ex = b.x + b.w / 2;
    const ey = b.y;
    const my = Math.round((sy + ey) / 2);
    return {
      from: edge.from,
      to: edge.to,
      d: `M${sx} ${sy}V${my}H${ex}V${ey}`,
      at: { x: (sx + ex) / 2, y: my },
      head: `${ex},${ey} ${ex - HEAD / 2},${ey - HEAD} ${ex + HEAD / 2},${ey - HEAD}`
    };
  });

  const width = (lr ? main : across) + MARGIN;
  const height = (lr ? across : main) + MARGIN;
  return {
    dir,
    width: Math.round(width),
    height: Math.round(height),
    nodes: [...placed.values()],
    edges
  };
}
