// Reads the `figure` of a setup file into the PlantPage the draw.io reader
// produces: cells become boxes, routes become orthogonal polylines, all on a
// 20 px grid. The reader is pure over the parsed JSON; the file's own errors
// are collected here, the comparison with the recording stays in check.ts.
import { FIGURE_MEDIA } from "./model.js";
import type { PlantBinding, PlantBox, PlantEdge, PlantPage, PlantPort, PlantRun, PlantText, Point } from "./model.js";

const GRID = 20;

type Obj = Record<string, unknown>;
type Side = "n" | "e" | "s" | "w";
type NamedPort = { side: Side; c: number; r: number };
type Cell = { id: string; c: number; r: number; w: number; h: number; ports: Map<string, NamedPort> };
type Anchor = { c: number; r: number; port?: { cell: Cell; side: Side } };
type Seg = { a: [number, number]; b: [number, number] };

const isObj = (v: unknown): v is Obj => typeof v === "object" && v !== null && !Array.isArray(v);
const isWhole = (v: unknown): v is number => typeof v === "number" && Number.isInteger(v) && v >= 0;
const isPair = (v: unknown): v is [number, number] => Array.isArray(v) && v.length === 2 && v.every(isWhole);
const isStrings = (v: unknown): v is string[] => Array.isArray(v) && v.every((s) => typeof s === "string");

function unknownKeys(o: Obj, allowed: string[], where: string, errors: string[]): void {
  for (const key of Object.keys(o)) {
    if (!allowed.includes(key)) errors.push(`${where}: unknown key "${key}"`);
  }
}

/** The id space of a setup file: every id declared in `steps` or `layout`, with its code when it has one. */
function idSpace(setup: Obj): Map<string, string | undefined> {
  const space = new Map<string, string | undefined>();
  const walk = (node: unknown): void => {
    if (Array.isArray(node)) {
      node.forEach(walk);
    } else if (isObj(node)) {
      if (typeof node["id"] === "string") {
        const code = typeof node["code"] === "string" ? node["code"] : undefined;
        if (!space.has(node["id"]) || code !== undefined) space.set(node["id"], code);
      }
      Object.values(node).forEach(walk);
    }
  };
  walk(setup["steps"]);
  walk(setup["layout"]);
  return space;
}

function parsePort(text: string): { cell: string; side: Side; offset?: number } | null {
  const m = /^(.+)\.([nesw])(\d+)?$/.exec(text);
  if (m === null) return null;
  const port: { cell: string; side: Side; offset?: number } = { cell: m[1]!, side: m[2] as Side };
  if (m[3] !== undefined) port.offset = Number(m[3]);
  return port;
}

function portPoint(cell: Cell, side: Side, offset: number | undefined): [number, number] {
  if (side === "n" || side === "s") {
    return [cell.c + (offset ?? Math.floor(cell.w / 2)), side === "n" ? cell.r : cell.r + cell.h];
  }
  return [side === "w" ? cell.c : cell.c + cell.w, cell.r + (offset ?? Math.floor(cell.h / 2))];
}

/** The named port a route end `<cell>.<port id>` names, or null when it names none. */
function namedPort(text: string, cells: Map<string, Cell>): { cell: Cell; port: NamedPort } | null {
  const dot = text.lastIndexOf(".");
  if (dot <= 0) return null;
  const cell = cells.get(text.slice(0, dot));
  const port = cell?.ports.get(text.slice(dot + 1));
  return cell === undefined || port === undefined ? null : { cell, port };
}

/** Reads a cell's `ports`: fills `cell.ports` and returns them placed in px; every refusal goes to `problems`. */
function readPorts(
  raw: unknown,
  cell: Cell,
  where: string,
  space: Map<string, string | undefined>,
  runs: Obj,
  problems: string[]
): PlantPort[] {
  if (raw === undefined) return [];
  if (!Array.isArray(raw)) {
    problems.push(`${where}: ports must be a list`);
    return [];
  }
  const ports: PlantPort[] = [];
  raw.forEach((entry: unknown, i: number) => {
    if (!isObj(entry)) {
      problems.push(`${where}: ports[${i}] must be an object`);
      return;
    }
    const id = entry["id"];
    const label = `${where} port ${typeof id === "string" ? `"${id}"` : i}`;
    unknownKeys(entry, ["id", "at", "label", "machine", "line", "run", "series", "inset", "under"], label, problems);
    if (typeof id !== "string" || id === "" || /^[nesw]\d*$/.test(id)) {
      problems.push(`${label}: id must be text that is not a side`);
      return;
    }
    if (cell.ports.has(id)) problems.push(`${label}: duplicate id`);
    if (typeof entry["label"] !== "string" || entry["label"] === "") problems.push(`${label}: label is required`);
    const machine = entry["machine"];
    const run = entry["run"];
    if (machine === undefined && run === undefined) problems.push(`${label}: names neither machine nor run`);
    if (machine !== undefined && (typeof machine !== "string" || !space.has(machine))) problems.push(`${label}: machine ${JSON.stringify(machine)} is not in the file's id space`);
    else if (typeof machine === "string" && space.get(machine) === undefined) problems.push(`${label}: the file declares no code for machine "${machine}"`);
    if (run !== undefined && (typeof run !== "string" || runs[run] === undefined)) problems.push(`${label}: run ${JSON.stringify(run)} is not in record.runs`);
    if (entry["line"] !== undefined && !isStrings(entry["line"])) problems.push(`${label}: line must be a list of series names`);
    if (entry["series"] !== undefined && typeof entry["series"] !== "string") problems.push(`${label}: series must be text`);
    if (entry["series"] !== undefined && run === undefined) problems.push(`${label}: series needs a run`);
    const inset = entry["inset"];
    if (inset !== undefined && (typeof inset !== "number" || !(inset > 0 && inset < 1))) problems.push(`${label}: inset must be a number above 0 and below 1`);
    if (entry["under"] !== undefined && typeof entry["under"] !== "boolean") problems.push(`${label}: under must be true or false`);
    const at = typeof entry["at"] === "string" ? /^([nesw])(\d+)?$/.exec(entry["at"]) : null;
    if (at === null) {
      problems.push(`${label}: at must be a side with an optional offset`);
      return;
    }
    const side = at[1] as Side;
    const offset = at[2] === undefined ? undefined : Number(at[2]);
    const length = horizontal(side) ? cell.h : cell.w;
    if (offset !== undefined && offset > length) {
      problems.push(`${label}: at "${String(entry["at"])}" is beyond the side's length ${length}`);
      return;
    }
    const [c, r] = portPoint(cell, side, offset);
    cell.ports.set(id, { side, c, r });
    const port: PlantPort = { id, side, x: c * GRID, y: r * GRID, label: String(entry["label"]) };
    if (typeof machine === "string") {
      port.machine = machine;
      const code = space.get(machine);
      if (code !== undefined) port.code = code;
    }
    if (isStrings(entry["line"])) port.line = entry["line"];
    if (typeof run === "string") port.run = run;
    if (typeof entry["series"] === "string") port.series = entry["series"];
    if (typeof inset === "number") port.inset = inset;
    if (entry["under"] === true) port.under = true;
    ports.push(port);
  });
  return ports;
}

const horizontal = (side: Side): boolean => side === "e" || side === "w";

/** The corners between two anchors; `first`/`last` say the anchor is the route's own port end. */
function leg(a: Anchor, b: Anchor, first: boolean, last: boolean): [number, number][] {
  if (a.c === b.c || a.r === b.r) return [[b.c, b.r]];
  const out = first && a.port ? (horizontal(a.port.side) ? "h" : "v") : undefined;
  const arrive = last && b.port ? (horizontal(b.port.side) ? "v" : "h") : undefined;
  if (out !== undefined && arrive !== undefined && a.port && b.port && horizontal(a.port.side) === horizontal(b.port.side)) {
    if (horizontal(a.port.side)) {
      const mid = Math.floor((a.c + b.c) / 2);
      return [[mid, a.r], [mid, b.r], [b.c, b.r]];
    }
    const mid = Math.floor((a.r + b.r) / 2);
    return [[a.c, mid], [b.c, mid], [b.c, b.r]];
  }
  const start = out ?? arrive ?? "h";
  return [start === "h" ? [b.c, a.r] : [a.c, b.r], [b.c, b.r]];
}

function simplify(points: [number, number][]): [number, number][] {
  const kept: [number, number][] = [];
  for (const p of points) {
    const last = kept[kept.length - 1];
    if (last !== undefined && last[0] === p[0] && last[1] === p[1]) continue;
    const before = kept[kept.length - 2];
    if (before !== undefined && last !== undefined && ((before[0] === last[0] && last[0] === p[0]) || (before[1] === last[1] && last[1] === p[1]))) {
      kept[kept.length - 1] = p;
    } else {
      kept.push(p);
    }
  }
  return kept;
}

const segmentsOf = (points: [number, number][]): Seg[] => points.slice(1).map((b, i) => ({ a: points[i]!, b }));

const onSegment = (p: [number, number], s: Seg): boolean =>
  p[0] >= Math.min(s.a[0], s.b[0]) && p[0] <= Math.max(s.a[0], s.b[0]) && p[1] >= Math.min(s.a[1], s.b[1]) && p[1] <= Math.max(s.a[1], s.b[1]);

/** The length two collinear segments share; 0 when they cross at a point or lie apart. */
function sharedLength(s: Seg, t: Seg): number {
  if (s.a[1] === s.b[1] && t.a[1] === t.b[1] && s.a[1] === t.a[1]) {
    return Math.min(Math.max(s.a[0], s.b[0]), Math.max(t.a[0], t.b[0])) - Math.max(Math.min(s.a[0], s.b[0]), Math.min(t.a[0], t.b[0]));
  }
  if (s.a[0] === s.b[0] && t.a[0] === t.b[0] && s.a[0] === t.a[0]) {
    return Math.min(Math.max(s.a[1], s.b[1]), Math.max(t.a[1], t.b[1])) - Math.max(Math.min(s.a[1], s.b[1]), Math.min(t.a[1], t.b[1]));
  }
  return 0;
}

interface Resolved {
  label: string;
  medium: string | undefined;
  decorative: boolean;
  kind: "run" | "machine";
  id: string;
  series: string | undefined;
  routes: [number, number][][];
}

/**
 * Reads the `figure` key of a parsed setup file.
 * @param setup The setup file's parsed JSON; anything else yields an error.
 * @param errors Receives one message per refusal, each naming the cell, run or text; the caller prefixes the file.
 * @returns The page, with `name` the caption and every cell, run and text placed in px; null when any error was pushed.
 */
export function readFigure(setup: unknown, errors: string[]): PlantPage | null {
  const problems: string[] = [];
  const done = (): null => {
    errors.push(...problems);
    return null;
  };
  if (!isObj(setup) || !isObj(setup["figure"])) {
    problems.push("setup holds no figure");
    return done();
  }
  const figure = setup["figure"];
  unknownKeys(figure, ["caption", "pace", "frame", "scale", "cells", "runs", "texts"], "figure", problems);
  const space = idSpace(setup);
  const record = isObj(setup["record"]) ? setup["record"] : {};
  const machines = isObj(record["machines"]) ? record["machines"] : {};
  const runsRecorded = isObj(record["runs"]) ? record["runs"] : {};
  for (const id of Object.keys(machines)) {
    const code = isObj(machines[id]) && typeof machines[id]["code"] === "string" ? machines[id]["code"] : undefined;
    if (!space.has(id) || code !== undefined) space.set(id, code);
  }

  const caption = figure["caption"];
  if (typeof caption !== "string" || caption === "") problems.push("figure: caption is required");

  const pace: Record<string, number> = {};
  if (figure["pace"] !== undefined) {
    if (!isObj(figure["pace"])) problems.push("figure: pace must be an object");
    else {
      for (const [unit, v] of Object.entries(figure["pace"])) {
        if (typeof v === "number" && v > 0) pace[unit] = v;
        else problems.push(`figure: pace "${unit}" must be a number above 0`);
      }
    }
  }

  let frame: number | undefined;
  if (figure["frame"] !== undefined) {
    const f = figure["frame"];
    const seconds = setup["seconds"];
    if (!isWhole(f)) problems.push("figure: frame must be a whole second");
    else if (typeof seconds === "number" && f > seconds) problems.push(`figure: frame ${f} is outside the recording (0 to ${seconds})`);
    else frame = f;
  }

  const scale = figure["scale"];
  if (scale !== undefined && (typeof scale !== "number" || !(scale > 0))) problems.push("figure: scale must be a number above 0");

  const boxes: PlantBox[] = [];
  const cells = new Map<string, Cell>();
  const cellList = Array.isArray(figure["cells"]) ? figure["cells"] : [];
  if (!Array.isArray(figure["cells"])) problems.push("figure: cells must be a list");
  cellList.forEach((raw, i) => {
    if (!isObj(raw)) {
      problems.push(`cells[${i}]: must be an object`);
      return;
    }
    const id = raw["id"];
    const where = `cell ${typeof id === "string" ? `"${id}"` : i}`;
    unknownKeys(raw, ["id", "at", "size", "label", "page", "line", "structure", "ports"], where, problems);
    if (typeof id !== "string") {
      problems.push(`${where}: id is required`);
      return;
    }
    if (cells.has(id)) problems.push(`${where}: duplicate id`);
    const code = space.get(id);
    if (!space.has(id)) problems.push(`${where}: id is not in the file's id space`);
    else if (code === undefined) problems.push(`${where}: the file declares no code for it`);
    const at = raw["at"];
    const size = raw["size"];
    if (!isPair(at)) problems.push(`${where}: at must be two whole numbers`);
    if (!isPair(size) || size[0] === 0 || size[1] === 0 || size[0] % 2 !== 0 || size[1] % 2 !== 0) {
      problems.push(`${where}: size must be two even whole numbers above 0`);
    }
    if (raw["label"] !== undefined && typeof raw["label"] !== "string") problems.push(`${where}: label must be text`);
    if (raw["page"] !== undefined && typeof raw["page"] !== "string") problems.push(`${where}: page must be text`);
    if (raw["line"] !== undefined && !isStrings(raw["line"])) problems.push(`${where}: line must be a list of series names`);
    if (raw["structure"] !== undefined && typeof raw["structure"] !== "string") problems.push(`${where}: structure must be text`);
    if (!isPair(at) || !isPair(size)) return;
    const cell: Cell = { id, c: at[0], r: at[1], w: size[0], h: size[1], ports: new Map() };
    const ports = readPorts(raw["ports"], cell, where, space, runsRecorded, problems);
    for (const other of cells.values()) {
      if (cell.c < other.c + other.w && other.c < cell.c + cell.w && cell.r < other.r + other.h && other.r < cell.r + cell.h) {
        problems.push(`${where}: overlaps cell "${other.id}"`);
      }
    }
    if (!cells.has(id)) cells.set(id, cell);
    const box: PlantBox = {
      id,
      x: cell.c * GRID,
      y: cell.r * GRID,
      width: cell.w * GRID,
      height: cell.h * GRID,
      lines: typeof raw["label"] === "string" && raw["label"] !== "" ? [raw["label"]] : [],
      fontSize: 12,
      bold: false,
      italic: false,
      align: "center",
      verticalAlign: "middle",
      machine: id
    };
    if (code !== undefined) box.code = code;
    if (typeof raw["page"] === "string") box.page = raw["page"];
    if (isStrings(raw["line"])) box.line = raw["line"];
    if (typeof raw["structure"] === "string") box.structure = raw["structure"];
    if (ports.length > 0) box.ports = ports;
    boxes.push(box);
  });

  const anchorOf = (v: unknown, where: string): Anchor | null => {
    if (isPair(v)) return { c: v[0], r: v[1] };
    if (typeof v !== "string") {
      problems.push(`${where}: must be a port or [column, row]`);
      return null;
    }
    const named = namedPort(v, cells);
    if (named !== null) return { c: named.port.c, r: named.port.r, port: { cell: named.cell, side: named.port.side } };
    const dot = v.lastIndexOf(".");
    const owner = dot > 0 ? cells.get(v.slice(0, dot)) : undefined;
    if (owner !== undefined && owner.ports.size > 0 && parsePort(v) === null) {
      problems.push(`${where}: "${v}" names no port of cell "${owner.id}"`);
      return null;
    }
    const port = parsePort(v);
    if (port === null) {
      problems.push(`${where}: "${v}" is not a port`);
      return null;
    }
    const cell = cells.get(port.cell);
    if (cell === undefined) {
      problems.push(`${where}: port "${v}" names no cell`);
      return null;
    }
    const length = horizontal(port.side) ? cell.h : cell.w;
    if (port.offset !== undefined && port.offset > length) {
      problems.push(`${where}: port "${v}" is beyond the side's length ${length}`);
      return null;
    }
    const [c, r] = portPoint(cell, port.side, port.offset);
    return { c, r, port: { cell, side: port.side } };
  };

  const resolved: Resolved[] = [];
  const runList = Array.isArray(figure["runs"]) ? figure["runs"] : [];
  if (!Array.isArray(figure["runs"])) problems.push("figure: runs must be a list");
  runList.forEach((raw, i) => {
    if (!isObj(raw)) {
      problems.push(`runs[${i}]: must be an object`);
      return;
    }
    const decorative = raw["decorative"] === true;
    const kind = raw["run"] !== undefined ? "run" : "machine";
    const named = raw["run"] !== undefined || raw["machine"] !== undefined;
    const id = typeof raw[kind] === "string" ? raw[kind] : "";
    const label = decorative ? `decorative run ${i}` : named ? `${kind} "${id}"` : `runs[${i}]`;
    unknownKeys(raw, ["run", "machine", "series", "medium", "routes", "decorative"], label, problems);
    if (raw["run"] !== undefined && raw["machine"] !== undefined) problems.push(`${label}: sets both run and machine`);
    else if (!decorative && !named) problems.push(`${label}: sets neither run nor machine`);
    else if (decorative && named) problems.push(`${label}: is decorative and names a ${kind}`);
    else if (named && id === "") problems.push(`${label}: ${kind} must be an id`);
    else if (named && raw["run"] !== undefined && runsRecorded[id] === undefined) problems.push(`${label}: not in record.runs`);
    else if (named && raw["run"] === undefined && machines[id] === undefined) problems.push(`${label}: not in record.machines`);
    if (raw["machine"] !== undefined && raw["run"] === undefined && typeof raw["series"] !== "string") {
      problems.push(`${label}: a machine run needs a series`);
    }
    if (raw["series"] !== undefined && typeof raw["series"] !== "string") problems.push(`${label}: series must be text`);
    const medium = raw["medium"];
    if (!decorative || medium !== undefined) {
      if (typeof medium !== "string" || !(FIGURE_MEDIA as readonly string[]).includes(medium)) {
        problems.push(`${label}: medium ${JSON.stringify(medium)} is not one of ${FIGURE_MEDIA.join(", ")}`);
      }
    }
    if (!Array.isArray(raw["routes"]) || raw["routes"].length === 0) {
      problems.push(`${label}: routes must be a list of one or more`);
      return;
    }
    const routes: [number, number][][] = [];
    raw["routes"].forEach((rawRoute: unknown, j: number) => {
      const where = `${label} route ${j}`;
      if (!isObj(rawRoute)) {
        problems.push(`${where}: must be an object`);
        return;
      }
      unknownKeys(rawRoute, ["from", "to", "via"], where, problems);
      const from = anchorOf(rawRoute["from"], `${where} from`);
      const to = anchorOf(rawRoute["to"], `${where} to`);
      const via = rawRoute["via"] === undefined ? [] : rawRoute["via"];
      if (!Array.isArray(via) || !via.every(isPair)) {
        problems.push(`${where}: via must be a list of [column, row]`);
        return;
      }
      if (from === null || to === null) return;
      const anchors: Anchor[] = [from, ...via.map((p): Anchor => ({ c: p[0], r: p[1] })), to];
      const points: [number, number][] = [[from.c, from.r]];
      anchors.slice(1).forEach((b, k) => {
        points.push(...leg(anchors[k]!, b, k === 0, k === anchors.length - 2));
      });
      const route = simplify(points);
      const own = (p: [number, number], a: Anchor, cell: Cell): boolean => a.port?.cell === cell && p[0] === a.c && p[1] === a.r;
      for (const s of segmentsOf(route)) {
        for (const cell of cells.values()) {
          const x0 = Math.max(Math.min(s.a[0], s.b[0]), cell.c);
          const x1 = Math.min(Math.max(s.a[0], s.b[0]), cell.c + cell.w);
          const y0 = Math.max(Math.min(s.a[1], s.b[1]), cell.r);
          const y1 = Math.min(Math.max(s.a[1], s.b[1]), cell.r + cell.h);
          if (x0 > x1 || y0 > y1) continue;
          const point: [number, number] = [x0, y0];
          if (x0 === x1 && y0 === y1 && (own(point, from, cell) || own(point, to, cell))) continue;
          problems.push(`${where}: runs into cell "${cell.id}" at (${x0}, ${y0}); add a via`);
        }
      }
      const earlier = routes.flatMap(segmentsOf);
      for (const [a, p] of [[rawRoute["from"], route[0]!], [rawRoute["to"], route[route.length - 1]!]] as const) {
        if (isPair(a) && !earlier.some((s) => onSegment(p, s))) problems.push(`${where}: its end (${p[0]}, ${p[1]}) is on no earlier route of the run`);
      }
      routes.push(route);
    });
    resolved.push({ label, medium: typeof medium === "string" ? medium : undefined, decorative, kind, id, series: typeof raw["series"] === "string" ? raw["series"] : undefined, routes });
  });

  for (let i = 0; i < resolved.length; i++) {
    for (let j = i + 1; j < resolved.length; j++) {
      const shares = resolved[i]!.routes.flatMap(segmentsOf).some((s) => resolved[j]!.routes.flatMap(segmentsOf).some((t) => sharedLength(s, t) > 0));
      if (shares) problems.push(`${resolved[i]!.label} and ${resolved[j]!.label} share a segment`);
    }
  }

  const texts: PlantText[] = [];
  const textList = figure["texts"] === undefined ? [] : figure["texts"];
  if (!Array.isArray(textList)) problems.push("figure: texts must be a list");
  else {
    textList.forEach((raw, i) => {
      const where = `text ${i}`;
      if (!isObj(raw)) {
        problems.push(`${where}: must be an object`);
        return;
      }
      unknownKeys(raw, ["at", "size", "text", "run", "machine", "show"], where, problems);
      const text = raw["text"];
      if (typeof text !== "string") problems.push(`${where}: text is required`);
      if (!isPair(raw["at"]) || !isPair(raw["size"])) problems.push(`${where}: at and size must be two whole numbers each`);
      if (raw["show"] !== undefined && !isStrings(raw["show"])) problems.push(`${where}: show must be a list of series names`);
      if (typeof text !== "string" || !isPair(raw["at"]) || !isPair(raw["size"])) return;
      const entry: PlantText = {
        id: `text-${i}`,
        x: raw["at"][0] * GRID,
        y: raw["at"][1] * GRID,
        width: raw["size"][0] * GRID,
        height: raw["size"][1] * GRID,
        lines: [text],
        fontSize: 12,
        bold: false,
        italic: false,
        align: "center",
        verticalAlign: "middle"
      };
      const kind = raw["run"] !== undefined ? "run" : raw["machine"] !== undefined ? "machine" : undefined;
      if (kind !== undefined && /\d/.test(text) && typeof raw[kind] === "string") {
        const binding: PlantBinding = { kind, id: raw[kind], show: isStrings(raw["show"]) ? raw["show"] : [] };
        entry.binding = binding;
      }
      texts.push(entry);
    });
  }

  if (problems.length > 0) return done();

  const runs: PlantRun[] = [];
  const decorative: PlantEdge[] = [];
  const px = (p: [number, number]): Point => ({ x: p[0] * GRID, y: p[1] * GRID });
  let edges = 0;
  for (const r of resolved) {
    const list: PlantEdge[] = r.routes.map((route, j) => {
      edges++;
      const edge: PlantEdge = {
        id: r.decorative ? `decorative#${decorative.length + j}` : `${r.id}#${j}`,
        points: route.map(px),
        startArrow: false,
        endArrow: r.medium !== "mechanical",
        dashed: false
      };
      if (r.medium !== undefined) edge.medium = r.medium;
      return edge;
    });
    if (r.decorative) {
      decorative.push(...list);
      continue;
    }
    const run: PlantRun = { kind: r.kind, id: r.id, edges: list };
    if (r.medium !== undefined) run.medium = r.medium;
    if (r.series !== undefined) run.series = r.series;
    runs.push(run);
  }

  const page: PlantPage = {
    name: caption as string,
    boxes,
    runs,
    decorative,
    texts,
    warnings: [],
    counts: { vertices: boxes.length + texts.length, edges },
    layers: []
  };
  if (Object.keys(pace).length > 0) page.pace = pace;
  if (frame !== undefined) page.frame = frame;
  if (typeof scale === "number") page.scale = scale;
  return page;
}
