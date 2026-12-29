// Reads a draw.io file into boxes, runs and text cells for the Plant
// component. Boxes and edges keep the drawing's positions; the properties
// (UserObject attributes) carry the block codes, recorded ids and media.
import { readFile } from "node:fs/promises";
import { inflateRawSync } from "node:zlib";
import type {
  PlantBinding,
  PlantBox,
  PlantDrawio,
  PlantEdge,
  PlantLabel,
  PlantPage,
  PlantRun,
  PlantText,
  Point
} from "./model.js";

interface XmlElement {
  name: string;
  attrs: Record<string, string>;
  children: XmlElement[];
  text: string;
}

const ENTITIES: Record<string, string> = { lt: "<", gt: ">", amp: "&", quot: '"', apos: "'", nbsp: " " };

function decodeEntities(s: string): string {
  return s.replace(/&(#x[0-9a-fA-F]+|#[0-9]+|[a-zA-Z]+);/g, (whole, body: string) => {
    if (body.startsWith("#x")) return String.fromCodePoint(parseInt(body.slice(2), 16));
    if (body.startsWith("#")) return String.fromCodePoint(parseInt(body.slice(1), 10));
    return ENTITIES[body] ?? whole;
  });
}

// Enough XML for draw.io files: elements, attributes, text, comments, CDATA and
// the prolog. No namespaces, DTDs or mixed-content ordering.
function parseXml(source: string): XmlElement {
  const root: XmlElement = { name: "", attrs: {}, children: [], text: "" };
  const stack: XmlElement[] = [root];
  const token = /<!--[\s\S]*?-->|<!\[CDATA\[([\s\S]*?)\]\]>|<\?[\s\S]*?\?>|<!DOCTYPE[^>]*>|<(\/?)([^\s/>]+)((?:\s+[^\s=/>]+\s*=\s*(?:"[^"]*"|'[^']*'))*)\s*(\/?)>|([^<]+)/g;
  const attr = /([^\s=/>]+)\s*=\s*(?:"([^"]*)"|'([^']*)')/g;
  for (const m of source.matchAll(token)) {
    const top = stack[stack.length - 1]!;
    if (m[1] !== undefined) top.text += m[1];
    else if (m[6] !== undefined) top.text += decodeEntities(m[6]);
    else if (m[3] !== undefined) {
      if (m[2] === "/") {
        if (stack.length > 1) stack.pop();
        continue;
      }
      const el: XmlElement = { name: m[3], attrs: {}, children: [], text: "" };
      for (const a of (m[4] ?? "").matchAll(attr)) el.attrs[a[1]!] = decodeEntities(a[2] ?? a[3] ?? "");
      top.children.push(el);
      if (m[5] !== "/") stack.push(el);
    }
  }
  if (root.children.length !== 1) throw new Error("draw.io: no single root element");
  return root.children[0]!;
}

// A diagram's content is either a mxGraphModel element or, compressed, the
// base64 of its raw-deflated, URI-encoded XML.
function diagramModel(diagram: XmlElement): XmlElement {
  const inline = diagram.children.find((c) => c.name === "mxGraphModel");
  if (inline !== undefined) return inline;
  const packed = diagram.text.trim();
  if (packed === "") throw new Error(`draw.io: page "${diagram.attrs["name"] ?? ""}" is empty`);
  const xml = decodeURIComponent(inflateRawSync(Buffer.from(packed, "base64")).toString("utf8"));
  return parseXml(xml);
}

// HTML label to lines: br and a raw newline always break, div and p open and
// close a line. A br that ends a block's text is that line's own break, so
// `<div><br></div>` is one blank line.
function labelLines(value: string, html: boolean): string[] {
  if (!html) return trimLines(value.split(/\r?\n/));
  const lines: string[] = [];
  let line = "";
  let broke = false;
  const push = (): void => {
    lines.push(line);
    line = "";
  };
  for (const m of value.matchAll(/<(\/?)([a-zA-Z][a-zA-Z0-9]*)\b[^>]*>|([^<]+|<)/g)) {
    if (m[3] !== undefined) {
      const parts = m[3].split(/\r?\n/);
      parts.forEach((part, index) => {
        if (index > 0) {
          push();
          broke = true;
        }
        if (part !== "") broke = false;
        line += part;
      });
      continue;
    }
    const tag = m[2]!.toLowerCase();
    if (tag === "br") {
      push();
      broke = true;
    } else if (tag === "div" || tag === "p") {
      if (m[1] === "/" && broke && line === "") {
        broke = false;
        continue;
      }
      if (m[1] === "/" || line.trim() !== "") push();
      broke = false;
    }
  }
  if (line.trim() !== "") push();
  return trimLines(lines.map((l) => decodeEntities(l).replace(/\s+/g, " ").trim()));
}

function trimLines(lines: string[]): string[] {
  let a = 0;
  let b = lines.length;
  while (a < b && lines[a]!.trim() === "") a++;
  while (b > a && lines[b - 1]!.trim() === "") b--;
  return lines.slice(a, b);
}

function parseStyle(style: string): { tokens: string[]; props: Map<string, string> } {
  const tokens: string[] = [];
  const props = new Map<string, string>();
  for (const part of style.split(";")) {
    if (part === "") continue;
    const eq = part.indexOf("=");
    if (eq < 0) tokens.push(part);
    else props.set(part.slice(0, eq), part.slice(eq + 1));
  }
  return { tokens, props };
}

interface Cell {
  id: string;
  parent?: string;
  value: string;
  style: ReturnType<typeof parseStyle>;
  vertex: boolean;
  edge: boolean;
  source?: string;
  target?: string;
  // The properties of a UserObject wrapper: every attribute but id and label.
  props: Record<string, string>;
  geometry?: XmlElement;
}

function readCell(el: XmlElement): Cell | undefined {
  const wrapped = el.name === "UserObject" || el.name === "object";
  const inner = wrapped ? el.children.find((c) => c.name === "mxCell") : el;
  if (inner === undefined || (!wrapped && el.name !== "mxCell")) return undefined;
  const props: Record<string, string> = {};
  if (wrapped) {
    for (const [k, v] of Object.entries(el.attrs)) if (k !== "id" && k !== "label") props[k] = v;
  }
  const cell: Cell = {
    id: (wrapped ? el.attrs["id"] : inner.attrs["id"]) ?? "",
    value: (wrapped ? el.attrs["label"] : inner.attrs["value"]) ?? "",
    style: parseStyle(inner.attrs["style"] ?? ""),
    vertex: inner.attrs["vertex"] === "1",
    edge: inner.attrs["edge"] === "1",
    props,
    geometry: inner.children.find((c) => c.name === "mxGeometry")
  };
  if (inner.attrs["parent"] !== undefined) cell.parent = inner.attrs["parent"];
  if (inner.attrs["source"] !== undefined) cell.source = inner.attrs["source"];
  if (inner.attrs["target"] !== undefined) cell.target = inner.attrs["target"];
  return cell;
}

function num(s: string | undefined, fallback: number): number {
  const n = s === undefined ? NaN : Number(s);
  return Number.isFinite(n) ? n : fallback;
}

interface Rect {
  x: number;
  y: number;
  width: number;
  height: number;
}

type Side = "left" | "right" | "top" | "bottom";

// One end of an edge. A floating end has a box and no point yet; the others
// are fixed at `point`, on `side` of a box when the end is anchored.
interface End {
  point?: Point;
  side?: Side;
  box?: Rect;
}

const EPS = 0.01;

// How far an edge runs out of a box side before turning, px, when both its
// ends are anchored to the same side.
const STUB = 20;

function sideOf(fx: number, fy: number): Side {
  const d: [number, Side][] = [
    [fx, "left"],
    [1 - fx, "right"],
    [fy, "top"],
    [1 - fy, "bottom"]
  ];
  return d.reduce((a, b) => (b[0] < a[0] ? b : a))[1];
}

const horizontal = (s: Side): boolean => s === "left" || s === "right";

function facing(r: Rect, p: Point): Side {
  const dx = p.x - (r.x + r.width / 2);
  const dy = p.y - (r.y + r.height / 2);
  if (Math.abs(dx) * r.height >= Math.abs(dy) * r.width) return dx >= 0 ? "right" : "left";
  return dy >= 0 ? "bottom" : "top";
}

// The middle of a box side, or `along` projected onto the side when it falls
// within the side's extent, which keeps a straight run straight.
function sidePoint(r: Rect, side: Side, along: number | undefined): Point {
  if (horizontal(side)) {
    const y = along !== undefined && along >= r.y && along <= r.y + r.height ? along : r.y + r.height / 2;
    return { x: side === "left" ? r.x : r.x + r.width, y };
  }
  const x = along !== undefined && along >= r.x && along <= r.x + r.width ? along : r.x + r.width / 2;
  return { x, y: side === "top" ? r.y : r.y + r.height };
}

const centre = (r: Rect): Point => ({ x: r.x + r.width / 2, y: r.y + r.height / 2 });

function dedupe(points: Point[]): Point[] {
  const out: Point[] = [];
  for (const p of points) {
    const last = out[out.length - 1];
    if (last === undefined || Math.abs(last.x - p.x) > EPS || Math.abs(last.y - p.y) > EPS) out.push(p);
  }
  return out;
}

// Both ends floating and nothing between: a straight run across the boxes'
// overlap on the facing axis, else a Z through the midpoint of the gap.
function inferRoute(a: Rect, b: Rect): Point[] {
  const gapX = Math.max(b.x - (a.x + a.width), a.x - (b.x + b.width));
  const gapY = Math.max(b.y - (a.y + a.height), a.y - (b.y + b.height));
  if (gapX >= gapY) {
    const aSide: Side = centre(b).x >= centre(a).x ? "right" : "left";
    const ax = sidePoint(a, aSide, undefined).x;
    const bx = sidePoint(b, aSide === "right" ? "left" : "right", undefined).x;
    const lo = Math.max(a.y, b.y);
    const hi = Math.min(a.y + a.height, b.y + b.height);
    if (hi > lo) {
      const y = (lo + hi) / 2;
      return [
        { x: ax, y },
        { x: bx, y }
      ];
    }
    const ay = centre(a).y;
    const by = centre(b).y;
    const mx = (ax + bx) / 2;
    return [
      { x: ax, y: ay },
      { x: mx, y: ay },
      { x: mx, y: by },
      { x: bx, y: by }
    ];
  }
  const aSide: Side = centre(b).y >= centre(a).y ? "bottom" : "top";
  const ay = sidePoint(a, aSide, undefined).y;
  const by = sidePoint(b, aSide === "bottom" ? "top" : "bottom", undefined).y;
  const lo = Math.max(a.x, b.x);
  const hi = Math.min(a.x + a.width, b.x + b.width);
  if (hi > lo) {
    const x = (lo + hi) / 2;
    return [
      { x, y: ay },
      { x, y: by }
    ];
  }
  const ax = centre(a).x;
  const bx = centre(b).x;
  const my = (ay + by) / 2;
  return [
    { x: ax, y: ay },
    { x: ax, y: my },
    { x: bx, y: my },
    { x: bx, y: by }
  ];
}

// Joins the fixed points with axis-aligned legs. A leg whose ends are not on
// one axis gets one elbow: along the start side's normal for the first leg,
// arriving along the end side's normal for the last, else turning from the
// leg before it.
function orthogonal(points: Point[], startSide: Side | undefined, endSide: Side | undefined): Point[] {
  const out: Point[] = [points[0]!];
  let prev: "h" | "v" | undefined = startSide === undefined ? undefined : horizontal(startSide) ? "h" : "v";
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!;
    const b = points[i]!;
    if (Math.abs(a.x - b.x) > EPS && Math.abs(a.y - b.y) > EPS) {
      let first: "h" | "v";
      if (i === 1 && startSide !== undefined) first = horizontal(startSide) ? "h" : "v";
      else if (i === points.length - 1 && endSide !== undefined) first = horizontal(endSide) ? "v" : "h";
      else first = prev === "h" ? "v" : "h";
      out.push(first === "h" ? { x: b.x, y: a.y } : { x: a.x, y: b.y });
      prev = first === "h" ? "v" : "h";
    } else prev = Math.abs(a.y - b.y) <= EPS ? "h" : "v";
    out.push(b);
  }
  return dedupe(out);
}

// An edge anchored at both ends with no waypoint: opposite sides facing each
// other meet in two elbows at the midpoint, one side twice makes a U out a
// stub. Other pairs have no such route and answer undefined.
function anchoredRoute(a: Point, sa: Side, b: Point, sb: Side): Point[] | undefined {
  if (sa === sb) {
    if (horizontal(sa)) {
      const x = sa === "right" ? Math.max(a.x, b.x) + STUB : Math.min(a.x, b.x) - STUB;
      return dedupe([a, { x, y: a.y }, { x, y: b.y }, b]);
    }
    const y = sa === "bottom" ? Math.max(a.y, b.y) + STUB : Math.min(a.y, b.y) - STUB;
    return dedupe([a, { x: a.x, y }, { x: b.x, y }, b]);
  }
  if (horizontal(sa) && horizontal(sb)) {
    if ((sa === "right" ? b.x - a.x : a.x - b.x) <= 0) return undefined;
    const mx = (a.x + b.x) / 2;
    return dedupe([a, { x: mx, y: a.y }, { x: mx, y: b.y }, b]);
  }
  if (!horizontal(sa) && !horizontal(sb)) {
    if ((sa === "bottom" ? b.y - a.y : a.y - b.y) <= 0) return undefined;
    const my = (a.y + b.y) / 2;
    return dedupe([a, { x: a.x, y: my }, { x: b.x, y: my }, b]);
  }
  return undefined;
}

// Where an edge missing one end closes when nothing else places it: a stub
// out of the known end, to the left of a box when the start is missing and
// to the right when the end is, or out of an anchored end's side.
function stubEnd(known: End | undefined, startMissing: boolean): Point | undefined {
  if (known === undefined) return undefined;
  if (known.box !== undefined) {
    const c = centre(known.box);
    return { x: startMissing ? known.box.x - STUB : known.box.x + known.box.width + STUB, y: c.y };
  }
  const p = known.point;
  if (p === undefined || known.side === undefined) return p;
  const dx = known.side === "left" ? -STUB : known.side === "right" ? STUB : 0;
  const dy = known.side === "top" ? -STUB : known.side === "bottom" ? STUB : 0;
  return { x: p.x + dx, y: p.y + dy };
}

function routeEdge(start: End, end: End, via: Point[], inferred: () => void): Point[] {
  if (via.length === 0 && start.side !== undefined && end.side !== undefined && start.box === undefined && end.box === undefined) {
    const route = anchoredRoute(start.point!, start.side, end.point!, end.side);
    if (route !== undefined) return route;
  }
  if (start.box !== undefined && end.box !== undefined && via.length === 0) {
    inferred();
    return inferRoute(start.box, end.box);
  }
  const resolve = (e: End, other: End): End => {
    if (e.box === undefined) return e;
    const toward = via.length > 0 ? (e === start ? via[0]! : via[via.length - 1]!) : (other.point ?? centre(other.box!));
    const side = facing(e.box, toward);
    return { box: e.box, side, point: sidePoint(e.box, side, horizontal(side) ? toward.y : toward.x) };
  };
  const s = resolve(start, end);
  const e = resolve(end, start);
  return orthogonal([s.point!, ...via, e.point!], s.side, e.side);
}

function pointAlong(route: Point[], fraction: number): { at: Point; normal: Point } {
  let total = 0;
  for (let i = 1; i < route.length; i++) total += Math.hypot(route[i]!.x - route[i - 1]!.x, route[i]!.y - route[i - 1]!.y);
  let want = Math.min(Math.max(fraction, 0), 1) * total;
  for (let i = 1; i < route.length; i++) {
    const a = route[i - 1]!;
    const b = route[i]!;
    const len = Math.hypot(b.x - a.x, b.y - a.y);
    if (len > 0 && (want <= len || i === route.length - 1)) {
      const t = want / len;
      return { at: { x: a.x + (b.x - a.x) * t, y: a.y + (b.y - a.y) * t }, normal: { x: -(b.y - a.y) / len, y: (b.x - a.x) / len } };
    }
    want -= len;
  }
  return { at: route[0]!, normal: { x: 0, y: 1 } };
}

function labelOf(cell: Cell): PlantLabel {
  const p = cell.style.props;
  const style = num(p.get("fontStyle"), 0);
  const label: PlantLabel = {
    lines: labelLines(cell.value, p.get("html") === "1"),
    fontSize: num(p.get("fontSize"), 12),
    bold: (style & 1) !== 0,
    italic: (style & 2) !== 0,
    align: p.get("align") === "left" ? "left" : p.get("align") === "right" ? "right" : "center",
    verticalAlign: p.get("verticalAlign") === "top" ? "top" : p.get("verticalAlign") === "bottom" ? "bottom" : "middle"
  };
  const color = p.get("fontColor");
  if (color !== undefined && color !== "none") label.color = color;
  return label;
}

function readPage(diagram: XmlElement, warnings: string[]): PlantPage {
  const name = diagram.attrs["name"] ?? "";
  const pageWarnings: string[] = [];
  const warn = (id: string, what: string): void => {
    const line = `draw.io page "${name}", cell ${id}: ${what}`;
    pageWarnings.push(line);
    warnings.push(line);
  };
  const cells: Cell[] = [];
  const model = diagramModel(diagram);
  const rootEl = model.children.find((c) => c.name === "root");
  if (rootEl === undefined) throw new Error(`draw.io: page "${name}" has no root`);
  for (const el of rootEl.children) {
    const cell = readCell(el);
    if (cell !== undefined) cells.push(cell);
  }
  const byId = new Map(cells.map((c) => [c.id, c]));
  const rootCell = cells.find((c) => c.parent === undefined);
  const layers = cells.filter((c) => rootCell !== undefined && c.parent === rootCell.id && !c.vertex && !c.edge);

  // A vertex parent offsets its children; a layer or the root adds nothing.
  const origins = new Map<string, Point>();
  const originOf = (id: string | undefined): Point => {
    if (id === undefined) return { x: 0, y: 0 };
    const known = origins.get(id);
    if (known !== undefined) return known;
    const cell = byId.get(id);
    let origin: Point = { x: 0, y: 0 };
    if (cell !== undefined && cell.vertex && cell.geometry !== undefined) {
      const parent = originOf(cell.parent);
      origin = { x: parent.x + num(cell.geometry.attrs["x"], 0), y: parent.y + num(cell.geometry.attrs["y"], 0) };
    } else if (cell !== undefined && cell.vertex) origin = originOf(cell.parent);
    origins.set(id, origin);
    return origin;
  };

  const rects = new Map<string, Rect>();
  const boxes: PlantBox[] = [];
  const texts: PlantText[] = [];
  let vertices = 0;
  let edgeCount = 0;
  for (const cell of cells) {
    if (cell.edge) {
      edgeCount++;
      continue;
    }
    if (!cell.vertex) continue;
    vertices++;
    const parent = byId.get(cell.parent ?? "");
    if (parent?.edge === true || cell.geometry === undefined) continue;
    const o = originOf(cell.parent);
    const rect: Rect = {
      x: o.x + num(cell.geometry.attrs["x"], 0),
      y: o.y + num(cell.geometry.attrs["y"], 0),
      width: num(cell.geometry.attrs["width"], 0),
      height: num(cell.geometry.attrs["height"], 0)
    };
    rects.set(cell.id, rect);
    if (cell.style.tokens.includes("group")) continue;
    if (cell.style.tokens.includes("text")) {
      const text: PlantText = { id: cell.id, ...rect, ...labelOf(cell) };
      const kind = cell.props["run"] !== undefined ? "run" : cell.props["machine"] !== undefined ? "machine" : undefined;
      if (kind !== undefined && /\d/.test(text.lines.join(" "))) {
        const binding: PlantBinding = {
          kind,
          id: cell.props[kind]!,
          show: (cell.props["show"] ?? "").split(",").map((s) => s.trim()).filter((s) => s !== "")
        };
        text.binding = binding;
      }
      texts.push(text);
    } else {
      const box: PlantBox = { id: cell.id, ...rect, ...labelOf(cell) };
      if (cell.props["code"] !== undefined) box.code = cell.props["code"];
      if (cell.props["machine"] !== undefined) box.machine = cell.props["machine"];
      boxes.push(box);
    }
  }

  const labelCells = new Map<string, Cell[]>();
  for (const cell of cells) {
    if (cell.vertex && byId.get(cell.parent ?? "")?.edge === true) {
      const list = labelCells.get(cell.parent!) ?? [];
      list.push(cell);
      labelCells.set(cell.parent!, list);
    }
  }

  const runs: PlantRun[] = [];
  const decorative: PlantEdge[] = [];
  for (const cell of cells) {
    if (!cell.edge) continue;
    const g = cell.geometry;
    const o = originOf(cell.parent);
    const shift = (p: XmlElement): Point => ({ x: o.x + num(p.attrs["x"], 0), y: o.y + num(p.attrs["y"], 0) });
    const terminal = (as: string): Point | undefined => {
      const p = g?.children.find((c) => c.name === "mxPoint" && c.attrs["as"] === as);
      return p === undefined ? undefined : shift(p);
    };
    const via = (g?.children.find((c) => c.name === "Array" && c.attrs["as"] === "points")?.children ?? [])
      .filter((c) => c.name === "mxPoint")
      .map(shift);
    const style = cell.style.props;
    const end = (prefix: "exit" | "entry", id: string | undefined, as: string): End | undefined => {
      const rect = id === undefined ? undefined : rects.get(id);
      if (rect !== undefined) {
        const fx = style.get(`${prefix}X`);
        const fy = style.get(`${prefix}Y`);
        if (fx === undefined && fy === undefined) return { box: rect };
        const x = num(fx, 0.5);
        const y = num(fy, 0.5);
        return {
          point: {
            x: rect.x + x * rect.width + num(style.get(`${prefix}Dx`), 0),
            y: rect.y + y * rect.height + num(style.get(`${prefix}Dy`), 0)
          },
          side: sideOf(x, y),
          box: undefined
        };
      }
      const point = terminal(as);
      return point === undefined ? undefined : { point };
    };
    let start = end("exit", cell.source, "sourcePoint");
    let finish = end("entry", cell.target, "targetPoint");
    if (start === undefined || finish === undefined) {
      warn(cell.id, `no ${start === undefined ? "start" : "end"} point; closed on the nearest known point`);
      const known = start ?? finish;
      const fallback = via.length > 0 ? (start === undefined ? via[0]! : via[via.length - 1]!) : stubEnd(known, start === undefined);
      if (fallback === undefined) continue;
      if (start === undefined) start = { point: fallback };
      else finish = { point: fallback };
    }
    const points = routeEdge(start, finish!, via, () => {
      warn(cell.id, "both ends float with no waypoint; route inferred");
    });

    const edge: PlantEdge = {
      id: cell.id,
      points,
      startArrow: (style.get("startArrow") ?? "none") !== "none",
      endArrow: (style.get("endArrow") ?? "classic") !== "none",
      dashed: style.get("dashed") === "1"
    };
    if (cell.source !== undefined && rects.has(cell.source)) edge.source = cell.source;
    if (cell.target !== undefined && rects.has(cell.target)) edge.target = cell.target;
    const labelCell = cell.value.trim() !== "" ? cell : labelCells.get(cell.id)?.find((c) => c.value.trim() !== "");
    if (labelCell !== undefined) {
      const lg = labelCell.geometry;
      const along = pointAlong(points, (num(lg?.attrs["x"], 0) + 1) / 2);
      const dy = num(lg?.attrs["y"], 0);
      const offset = lg?.children.find((c) => c.name === "mxPoint" && c.attrs["as"] === "offset");
      edge.label = {
        lines: labelLines(labelCell.value, labelCell.style.props.get("html") === "1"),
        at: {
          x: along.at.x + along.normal.x * dy + num(offset?.attrs["x"], 0),
          y: along.at.y + along.normal.y * dy + num(offset?.attrs["y"], 0)
        }
      };
    }

    const runId = cell.props["run"];
    const machineId = cell.props["machine"];
    const id = runId ?? machineId;
    if (id === undefined || id === "-") {
      if (id === undefined) edge.unbound = true;
      decorative.push(edge);
      continue;
    }
    if (runId !== undefined && machineId !== undefined) warn(cell.id, 'names both "run" and "machine"; run wins');
    const kind = runId !== undefined ? "run" : "machine";
    const medium = cell.props["medium"];
    if (medium !== undefined) edge.medium = medium;
    let run = runs.find((r) => r.kind === kind && r.id === id);
    if (run === undefined) {
      run = { kind, id, edges: [] };
      if (medium !== undefined) run.medium = medium;
      runs.push(run);
    } else if (medium !== undefined && run.medium !== medium) warn(cell.id, `medium "${medium}" differs from "${run.medium ?? ""}" on run ${id}`);
    run.edges.push(edge);
  }

  return {
    name,
    boxes,
    runs,
    decorative,
    texts,
    warnings: pageWarnings,
    counts: { vertices, edges: edgeCount },
    layers: layers.map((l) => ({ id: l.id }))
  };
}

/**
 * Reads every page of a draw.io file, plain or compressed.
 *
 * Positions and sizes are draw.io px with group offsets applied; layers add
 * none. An end attached to a box ignores a stale terminal point; an anchor
 * (exit/entry X and Y) fixes where it meets the box, a floating end leaves the
 * box side that faces the next point.
 *
 * @param source The `.drawio` file's text.
 * @param warnings Receives one line per cell the reader had to infer or could
 *   not place on any page, each naming the page and cell id; each page also
 *   keeps its own in `warnings`.
 * @returns The pages in file order.
 * @throws When the text is not a single XML element or not an `mxfile`; when
 *   a page holds no diagram content, has no parentless root cell, or is
 *   compressed and does not inflate.
 */
export function readDrawio(source: string, warnings: string[] = []): PlantDrawio {
  const file = parseXml(source);
  if (file.name !== "mxfile") throw new Error("draw.io: not an mxfile");
  return { pages: file.children.filter((c) => c.name === "diagram").map((d) => readPage(d, warnings)) };
}

/**
 * Reads a draw.io file from disk.
 *
 * @param file Absolute path of the `.drawio` file.
 * @param warnings Receives the reader's warnings, as for {@link readDrawio}.
 * @returns The pages in file order.
 */
export async function readDrawioFile(file: string, warnings: string[] = []): Promise<PlantDrawio> {
  return readDrawio(await readFile(file, "utf8"), warnings);
}
