// The live setup figure: a draw.io page drawn in the site's tokens, its boxes
// drawn as cards (the machine's render, its name and a live state line) linked
// to their pages, its pipes running dots at their recorded flow beside their
// rate, a legend under it, and a time slider that plays the recording from second 0. The directive renders
// the same component once as the figure's static frame.
import {
  useCallback,
  useEffect,
  useId,
  useMemo,
  useRef,
  useState,
  type MouseEvent,
  type ReactNode
} from "react";
import { STRINGS } from "../strings.js";
import { FALLBACK, REGULAR, SEMIBOLD } from "./advances.js";
import type { PlantData } from "./directive.js";
import type {
  PlantBox,
  PlantEdge,
  PlantLabel,
  PlantPage,
  PlantPicture,
  PlantPort,
  PlantRecording,
  PlantRun,
  Point,
  RecordedMachine,
  RecordedRun
} from "./model.js";
import {
  advance,
  DOT_RADIUS,
  dotPace,
  dotsAlong,
  shaftOffset,
  trailingFlow,
  valueAt,
  type Playback
} from "./motion.js";

/** Props of {@link Plant}. */
export interface PlantProps {
  /** The figure's data file as the plant directive wrote it. */
  data: PlantData;
  /**
   * Renders the static frame: the figure's frame second, the dots at a fixed phase and
   * the controls disabled. Nothing is scheduled and the figure is left as it is.
   */
  placeholder?: boolean;
}

// Inner padding of a cell, where its text is anchored, and the line height of its text, as draw.io sets them.
const PAD = 2;
const LINE_HEIGHT = 1.2;
// The share of the font size from a line's middle down to its baseline.
const BASELINE = 0.35;
// Margin around the drawing, px.
const MARGIN = 8;
// How far a line may run past its cell before it wraps, px: less than a pixel of overrun is not seen.
const WRAP_SLACK = 1;
// Arrowhead length and half width, px.
const ARROW = { length: 8, half: 4 };
// Width of the invisible stroke that takes a pipe's hover, px.
const HIT_WIDTH = 10;
// A card's name and state line sizes, px.
const NAME_SIZE = 12;
const STATE_SIZE = 11;
const CARD_LABEL_HEIGHT = (NAME_SIZE + STATE_SIZE) * LINE_HEIGHT;
// The gap between a box and a card label set outside it, px.
const CARD_GAP = 3;
// How far a pipe's dots and arrowheads reach either side of its line, px.
const PIPE_REACH = Math.max(DOT_RADIUS, ARROW.half);
// The gap under a card label set inside its box, px: a pipe's dot on the box's edge clears it.
const INSIDE_GAP = DOT_RADIUS + 1;
// The gap from a port's point to its label, and the radius of its marker, px.
const PORT_GAP = 8;
const PORT_MARK = 4;
// The longest side a render keeps however small its machine, px.
const MIN_SIDE = 32;
// How far the figure's renders may grow together past their scale: at most this many times it,
// and no further once the longest side among them reaches GROWN_SIDE px.
const MAX_GROWTH = 2;
const GROWN_SIDE = 96;
// The step the growth is tried down by, as a share of the scale.
const GROWTH_STEP = 0.05;
// A pipe's rate size, px.
const RATE_SIZE = 11;
// The legend's text size, the gap above it, between its rows and between its entries, the
// width of an entry's sample and of the dot-spacing sample, and the gap after a sample, px.
const LEGEND = { size: 11, top: 12, row: 6, entry: 18, sample: 28, spacing: 46, after: 6 };
// The values a state line may show after the state word; a machine shows the first it records.
const HEADLINE = ["pressure", "vent"];

const ACTIVE = new Set(["boiling", "running", "drawing", "venting", "turning", "melting", "firing", "pouring"]);
const FAULT = new Set(["choked", "blowing", "broken"]);

/** The text token of a machine's state word. */
function stateFill(state: unknown): string {
  if (typeof state === "string" && ACTIVE.has(state)) return "var(--accent-2)";
  if (typeof state === "string" && FAULT.has(state)) return "var(--accent)";
  return "var(--muted)";
}

function mediumColour(medium: string | undefined): string {
  if (medium === undefined) return "var(--line)";
  return `var(--medium-${medium.toLowerCase().replace(/[^a-z0-9]+/g, "-")}, var(--line))`;
}

/** The width of a string in px at `fontSize`, by the advances of IBM Plex Sans. */
function textWidth(text: string, fontSize: number, bold: boolean): number {
  const table = bold ? SEMIBOLD : REGULAR;
  const fallback = bold ? FALLBACK.semibold : FALLBACK.regular;
  let units = 0;
  for (const char of text) {
    const code = char.codePointAt(0)!;
    units += code >= 32 && code < 127 ? table[code - 32]! : fallback;
  }
  return (units * fontSize) / 1000;
}

/** Breaks each line at spaces so it fits `width` px (plus WRAP_SLACK) in IBM Plex Sans; a longer word keeps a line of its own. */
export function wrapLines(
  lines: string[],
  width: number,
  fontSize: number,
  bold = false
): string[] {
  const wrapped: string[] = [];
  for (const line of lines) {
    let current = "";
    for (const word of line.split(/\s+/).filter((part) => part !== "")) {
      if (current === "") current = word;
      else if (textWidth(`${current} ${word}`, fontSize, bold) <= width + WRAP_SLACK)
        current += ` ${word}`;
      else {
        wrapped.push(current);
        current = word;
      }
    }
    wrapped.push(current);
  }
  return wrapped;
}

interface Frame {
  x: number;
  y: number;
  width: number;
  height: number;
}

function Label({ label, frame, fill }: { label: PlantLabel; frame: Frame; fill: string }) {
  const lines = wrapLines(label.lines, frame.width, label.fontSize, label.bold === true);
  const step = label.fontSize * LINE_HEIGHT;
  const block = lines.length * step;
  const top =
    label.verticalAlign === "top"
      ? frame.y + PAD
      : label.verticalAlign === "bottom"
        ? frame.y + frame.height - PAD - block
        : frame.y + (frame.height - block) / 2;
  const [anchor, x] =
    label.align === "left"
      ? (["start", frame.x + PAD] as const)
      : label.align === "right"
        ? (["end", frame.x + frame.width - PAD] as const)
        : (["middle", frame.x + frame.width / 2] as const);
  return (
    <text
      textAnchor={anchor}
      fontSize={label.fontSize}
      fontWeight={label.bold ? 600 : undefined}
      fontStyle={label.italic ? "italic" : undefined}
      style={{ fill, fontFamily: "var(--font-body)" }}
    >
      {lines.map((line, index) => (
        <tspan key={index} x={x} y={top + step * (index + 0.5) + label.fontSize * BASELINE}>
          {line}
        </tspan>
      ))}
    </text>
  );
}

function arrowhead(tip: Point, from: Point): string {
  const length = Math.hypot(tip.x - from.x, tip.y - from.y) || 1;
  const ux = (tip.x - from.x) / length;
  const uy = (tip.y - from.y) / length;
  const bx = tip.x - ux * ARROW.length;
  const by = tip.y - uy * ARROW.length;
  return [
    `${tip.x},${tip.y}`,
    `${bx - uy * ARROW.half},${by + ux * ARROW.half}`,
    `${bx + uy * ARROW.half},${by - ux * ARROW.half}`
  ].join(" ");
}

const polyline = (points: Point[]): string =>
  points.map((point) => `${point.x},${point.y}`).join(" ");

function Pipe({ edge, colour, opacity }: { edge: PlantEdge; colour: string; opacity: number }) {
  const first = edge.points[0];
  const last = edge.points[edge.points.length - 1];
  return (
    <g>
      <polyline
        points={polyline(edge.points)}
        fill="none"
        strokeWidth={2}
        strokeDasharray={edge.dashed ? "6 4" : undefined}
        style={{ stroke: colour, strokeOpacity: opacity }}
      />
      {edge.startArrow && first !== undefined && edge.points[1] !== undefined && (
        <polygon points={arrowhead(first, edge.points[1])} style={{ fill: colour }} />
      )}
      {edge.endArrow && last !== undefined && edge.points.length > 1 && (
        <polygon
          points={arrowhead(last, edge.points[edge.points.length - 2]!)}
          style={{ fill: colour }}
        />
      )}
      {edge.label !== undefined && (
        <Label
          label={{
            lines: edge.label.lines,
            fontSize: 12,
            bold: false,
            italic: false,
            align: "center",
            verticalAlign: "middle"
          }}
          frame={{ x: edge.label.at.x - 60, y: edge.label.at.y - 20, width: 120, height: 40 }}
          fill="var(--muted)"
        />
      )}
    </g>
  );
}

// The point a run is ordered and its tooltip placed by: its topmost, then leftmost, corner.
function topLeft(points: Point[]): Point {
  return points.reduce((best, point) =>
    point.y < best.y || (point.y === best.y && point.x < best.x) ? point : best
  );
}

const byTopLeft = (a: Point, b: Point): number => a.y - b.y || a.x - b.x;

// Turns a minute to one unit of the game's axle speed, which is 5 rad/s (exlib's NetworkUnit.RadPerSecond).
const TURNS_PER_SPEED = (5 * 60) / (2 * Math.PI);
const KPA_PER_ATM = 101.325;

// A recorded value as an iiex player reads it: turns a minute, kPa over the outside air, L/s and whole units.
// A value that whole numbers would show as 0 keeps one decimal.
function playerNumber(value: number, unit: string | undefined): string {
  const [shown, label] =
    unit === "rad/s"
      ? [value * TURNS_PER_SPEED, "turns a minute"]
      : unit === "atm"
        ? [(value - 1) * KPA_PER_ATM, "kPa"]
        : unit === "l/s"
          ? [value, "L/s"]
          : unit === "u"
            ? [value, "units"]
            : unit === "u/s"
              ? [value, "units a second"]
              : [value, unit];
  if (unit === "flag") return value === 0 ? "no" : "yes";
  const whole = Math.round(shown);
  const text = String(whole !== 0 || shown === 0 ? whole : Math.round(shown * 10) / 10 || 0);
  return label === undefined || label === "" ? text : `${text} ${label}`;
}

// An absolute pressure as the game's metric panels print it: over the outside air and never under 0, in kPa at one
// decimal under 1 atm. At the outside air it is "0 atm", as the pages write it.
function shownPressure(value: number, digits: number): string {
  const gauge = Math.max(0, value - 1);
  if (gauge > 0 && gauge < 1) return `${(gauge * KPA_PER_ATM).toFixed(1)} kPa`;
  return `${gauge.toLocaleString("en-US", { maximumFractionDigits: digits, useGrouping: false })} atm`;
}

function formatNumber(value: number, unit: string | undefined, digits = 2, player = false): string {
  if (player) return playerNumber(value, unit);
  if (unit === "atm") return shownPressure(value, digits);
  const text = value.toLocaleString("en-US", { maximumFractionDigits: digits, useGrouping: false });
  return unit === undefined || unit === "" ? text : `${text} ${unit}`;
}

/** The decimals a recording rounds a value in `unit` to, as the exmods-legacy writer sets them. */
export function unitDigits(unit: string | undefined): number {
  if (unit === "L" || unit === "l/s") return 2;
  if (unit === "C") return 1;
  return 3;
}

/** Whether a recording is read in a player's units: one of the iiex mod. */
export function inPlayerUnits(recording: Pick<PlantRecording, "mods">): boolean {
  return "iiex" in (recording.mods ?? {});
}

/**
 * A recorded number at its unit's decimals, trailing zeros dropped, then the unit, e.g. "32.5 l/s". A pressure
 * in atm is taken as absolute and shown over the outside air, "2.333 atm", or in kPa under 1 atm, "50.7 kPa". With `player`,
 * a whole number in the units the game's player reads: turns a minute for an axle speed, kPa over the outside air for
 * a pressure, e.g. "5 kPa", and yes or no for a flag.
 */
export function formatRecorded(value: number, unit: string | undefined, player = false): string {
  return formatNumber(value, unit, unitDigits(unit), player);
}

// The series a run's dots and rate follow: its own, else a pipe run's flow, a vent's or spill's vent.
const flowSeries = (run: PlantRun): string => run.series ?? (run.kind === "run" ? "flow" : "vent");

/**
 * The second a figure rests at: its steady window's end, or the last second when
 * that lies beyond the recording.
 */
export function holdSecond(recording: Pick<PlantRecording, "seconds" | "steady">): number {
  return Math.min(recording.steady[1], recording.seconds);
}

/** The second the still picture and the opening paint show: the figure's `frame`, else `holdSecond`. */
export function stillSecond(page: Pick<PlantPage, "frame">, recording: Pick<PlantRecording, "seconds" | "steady">): number {
  return page.frame ?? holdSecond(recording);
}

/** The second playback stops at from `second`: `hold` while before it, else the last second. */
export function playStop(second: number, hold: number, last: number): number {
  return second < hold ? hold : last;
}

/**
 * The rate a run draws at a second: its recorded flow at that second with its unit, e.g. "32 l/s".
 * Null for a run that is not recorded, records no flow, or records none above 0 at that second.
 */
export function rateText(
  run: PlantRun,
  recorded: RecordedRun | RecordedMachine | undefined,
  second: number,
  player = false
): string | null {
  const name = flowSeries(run);
  const value = valueAt(recorded?.series[name], second);
  if (typeof value !== "number" || !(value > 0)) return null;
  return formatRecorded(value, recorded!.units[name], player);
}

// The widest rate a run draws over its recording, px; 0 for one that never draws one.
function widestRate(run: PlantRun, recorded: RecordedRun | RecordedMachine | undefined, player: boolean): number {
  const widths = (recorded?.series[flowSeries(run)] ?? []).map(([at]) => {
    const text = rateText(run, recorded, at, player);
    return text === null ? 0 : textWidth(text, RATE_SIZE, false);
  });
  return Math.max(0, ...widths);
}

/** The minutes and seconds of a recorded second, as the slider reads it out. */
export function clockText(second: number): string {
  const whole = Math.floor(second);
  const minutes = Math.floor(whole / 60);
  const seconds = `${whole % 60} ${STRINGS.plant.seconds}`;
  return minutes === 0 ? seconds : `${minutes} ${STRINGS.plant.minutes} ${seconds}`;
}

/**
 * The lines a box or run describes itself with at a second: each recorded
 * series, a number with its steady mean while the second is inside the steady
 * window, then a machine's constants.
 */
export function describeRecorded(
  recorded: RecordedRun | RecordedMachine | undefined,
  second: number,
  window: [number, number],
  player = false
): string[] {
  if (recorded === undefined) return [];
  const inWindow = second >= window[0] && second <= window[1];
  const rows: string[] = [];
  const names = Object.keys(recorded.series).sort((a, b) =>
    a === "state" || a === "medium" ? -1 : b === "state" || b === "medium" ? 1 : 0
  );
  for (const name of names) {
    const value = valueAt(recorded.series[name], second);
    if (value === undefined) continue;
    if (typeof value === "string") {
      if (name === "state" && value === "x") continue;
      rows.push(`${name}: ${value === "" ? "-" : value}`);
      continue;
    }
    const unit = recorded.units[name];
    const steady = recorded.steady[name];
    const mean =
      inWindow && typeof steady === "number"
        ? `, ${STRINGS.plant.steady} ${formatNumber(steady, unit, 2, player)}`
        : "";
    // A blower's load is a share of its drive, recorded in the unit of a tank.
    const shown = player && name === "load" ? String(Math.round(value * 100) / 100) : formatNumber(value, unit, 2, player);
    rows.push(`${name}: ${shown}${mean}`);
  }
  if ("constants" in recorded) {
    for (const [name, [value, unit]] of Object.entries(recorded.constants)) {
      rows.push(`${name}: ${formatNumber(value, unit, 2, player)}`);
    }
  }
  return rows;
}

/**
 * A card's state line at a second: the state word, then the first value of
 * HEADLINE the machine records, to one decimal, e.g. "boiling, 2.5 atm".
 * With `line`, those series in that order instead: a word as it stands, a
 * number at one decimal with its unit. A state that is only "x" is not printed.
 * Empty for a machine that is not recorded or records none of them.
 */
export function stateLine(
  machine: RecordedMachine | undefined,
  second: number,
  line?: string[],
  player = false
): string {
  if (machine === undefined) return "";
  const parts: string[] = [];
  if (line !== undefined) {
    for (const name of line) {
      const value = valueAt(machine.series[name], second);
      if (typeof value === "string") {
        if (value !== "" && !(name === "state" && value === "x")) parts.push(value);
      } else if (typeof value === "number") {
        parts.push(formatNumber(value, machine.units[name], 1, player));
      }
    }
    return parts.join(", ");
  }
  const state = valueAt(machine.series["state"], second);
  if (typeof state === "string" && state !== "" && state !== "x") parts.push(state);
  for (const name of HEADLINE) {
    const value = valueAt(machine.series[name], second);
    if (typeof value !== "number") continue;
    parts.push(formatNumber(value, machine.units[name], 1, player));
    break;
  }
  return parts.join(", ");
}

/**
 * A port's state line at a second: its machine's line, then its run's series
 * at one decimal with its unit. The run's part is left out at 0 or below.
 */
export function portLine(
  port: PlantPort,
  recording: Pick<PlantRecording, "machines" | "runs">,
  second: number,
  player = false
): string {
  const parts: string[] = [];
  if (port.machine !== undefined) {
    const text = stateLine(recording.machines[port.machine], second, port.line, player);
    if (text !== "") parts.push(text);
  }
  if (port.run !== undefined) {
    const run = recording.runs[port.run];
    const series = port.series ?? "flow";
    const value = valueAt(run?.series[series], second);
    if (typeof value === "number" && value > 0) parts.push(formatNumber(value, run!.units[series], 1, player));
  }
  return parts.join(", ");
}

// The widest a port's two lines get over the recording, px.
function widestPort(port: PlantPort, recording: Pick<PlantRecording, "machines" | "runs">, player: boolean): number {
  const seconds = new Set([0]);
  const series = [
    ...(port.machine === undefined ? [] : Object.values(recording.machines[port.machine]?.series ?? {})),
    ...(port.run === undefined ? [] : [recording.runs[port.run]?.series[port.series ?? "flow"] ?? []])
  ];
  for (const entries of series) for (const [at] of entries) seconds.add(at);
  return Math.max(
    textWidth(port.label, NAME_SIZE, true),
    ...[...seconds].map((at) => textWidth(portLine(port, recording, at, player), STATE_SIZE, false))
  );
}

/** Where a port's two lines go: above the pipe on an east or west side, or under it when the port says so; beside it on a north or south side. */
export function portLabel(port: PlantPort, width: number): { frame: Frame; anchor: Card["anchor"] } {
  const height = CARD_LABEL_HEIGHT;
  const across = port.under === true ? port.y + PORT_MARK : port.y - height - PORT_MARK;
  if (port.side === "e") return { frame: { x: port.x + PORT_GAP, y: across, width, height }, anchor: "start" };
  if (port.side === "w") return { frame: { x: port.x - PORT_GAP - width, y: across, width, height }, anchor: "end" };
  const y = port.side === "n" ? port.y - height - PORT_MARK : port.y + PORT_MARK;
  return { frame: { x: port.x + PORT_GAP, y, width, height }, anchor: "start" };
}

/**
 * Where a port's marker sits: moved along its side's normal into `image` by the
 * port's inset, on the box's edge for a port with no inset or a box with no render.
 */
export function portMark(port: PlantPort, image: Frame | undefined): Point {
  if (port.inset === undefined || image === undefined) return { x: port.x, y: port.y };
  if (port.side === "w") return { x: image.x + image.width * port.inset, y: port.y };
  if (port.side === "e") return { x: image.x + image.width * (1 - port.inset), y: port.y };
  if (port.side === "n") return { x: port.x, y: image.y + image.height * port.inset };
  return { x: port.x, y: image.y + image.height * (1 - port.inset) };
}

/** A pipe's points with each end that stops on a moved port carried on to its marker; `marks` holds a moved port's edge point and marker. */
export function reachMarks(points: Point[], marks: { from: Point; to: Point }[]): Point[] {
  const at = (point: Point): Point[] => {
    const mark = marks.find(({ from }) => from.x === point.x && from.y === point.y);
    return mark === undefined ? [] : [mark.to];
  };
  if (points.length < 2) return points;
  return [...at(points[0]!), ...points, ...at(points[points.length - 1]!)];
}

// The widest state line a machine shows over its recording, px.
function widestStateLine(machine: RecordedMachine | undefined, line: string[] | undefined, player: boolean): number {
  if (machine === undefined) return 0;
  const seconds = new Set([0]);
  for (const name of line ?? ["state", ...HEADLINE]) {
    for (const [at] of machine.series[name] ?? []) seconds.add(at);
  }
  return Math.max(
    ...[...seconds].map((at) => textWidth(stateLine(machine, at, line, player), STATE_SIZE, false))
  );
}

// A card's name: the box's label on one line, else its page title, else its id.
function cardName(box: PlantBox, links: PlantData["links"]): string {
  return box.lines.join(" ") || (links[box.id]?.title ?? box.id);
}

/** Where a box's card draws its render and its two lines, in draw.io px. */
export interface Card {
  /** The render's rect, its aspect kept; absent for a box with no picture. */
  image?: Frame;
  /** The rect the name and state line take. */
  label: Frame;
  anchor: "start" | "middle" | "end";
}

const overlaps = (a: Frame, b: Frame): boolean =>
  a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height;

// The bounding rect of a pipe segment, PIPE_REACH wider on each side.
function segmentFrame(from: Point, to: Point): Frame {
  const x = Math.min(from.x, to.x);
  const y = Math.min(from.y, to.y);
  return {
    x: x - PIPE_REACH,
    y: y - PIPE_REACH,
    width: Math.abs(to.x - from.x) + 2 * PIPE_REACH,
    height: Math.abs(to.y - from.y) + 2 * PIPE_REACH
  };
}

/**
 * The figure's scale, px per block: the render longest in blocks, fitted to its
 * box; among equals, the one its box holds smallest.
 * @returns Null when no box has a picture.
 */
export function figureScale(boxes: PlantBox[], pictures: Record<string, PlantPicture>): number | null {
  let longest = 0;
  let scale: number | null = null;
  for (const box of boxes) {
    const picture = pictures[box.id];
    if (picture === undefined) continue;
    const side = Math.max(picture.width, picture.height) / picture.block;
    const fit = Math.min(box.width / picture.width, box.height / picture.height) * picture.block;
    if (side > longest || (side === longest && fit < scale!)) {
      longest = side;
      scale = fit;
    }
  }
  return scale;
}

// A render's size at `scale` px per block, its aspect kept and its longest side at least MIN_SIDE.
function scaled(picture: PlantPicture, scale: number): { width: number; height: number } {
  const width = (picture.width / picture.block) * scale;
  const height = (picture.height / picture.block) * scale;
  const raise = Math.max(1, MIN_SIDE / Math.max(width, height));
  return { width: width * raise, height: height * raise };
}

// A rect of `size` centred on `area`.
function centred(size: { width: number; height: number }, area: Frame): Frame {
  return { x: area.x + (area.width - size.width) / 2, y: area.y + (area.height - size.height) / 2, ...size };
}

// The smallest rect holding both frames.
function union(a: Frame, b: Frame): Frame {
  const x = Math.min(a.x, b.x);
  const y = Math.min(a.y, b.y);
  return {
    x,
    y,
    width: Math.max(a.x + a.width, b.x + b.width) - x,
    height: Math.max(a.y + a.height, b.y + b.height) - y
  };
}

// The rect two frames share, or null when they do not meet.
function intersection(a: Frame, b: Frame): Frame | null {
  const x = Math.max(a.x, b.x);
  const y = Math.max(a.y, b.y);
  const right = Math.min(a.x + a.width, b.x + b.width);
  const bottom = Math.min(a.y + a.height, b.y + b.height);
  return right > x && bottom > y ? { x, y, width: right - x, height: bottom - y } : null;
}

const contains = (outer: Frame, inner: Frame): boolean =>
  inner.x >= outer.x &&
  inner.y >= outer.y &&
  inner.x + inner.width <= outer.x + outer.width &&
  inner.y + inner.height <= outer.y + outer.height;

// Where a render of `size` goes: centred on `area`, else flush to its sides or corners, the first
// place that meets nothing in `others` outside `box` and nothing of `own`, when given, at all.
// Null when none does.
function clearPlace(
  size: { width: number; height: number },
  area: Frame,
  box: Frame,
  others: Frame[],
  own?: Frame
): Frame | null {
  const clear = (frame: Frame): boolean =>
    (own === undefined || !overlaps(frame, own)) &&
    others.every((other) => {
      const shared = intersection(frame, other);
      return shared === null || contains(box, shared);
    });
  const xs = [area.x + (area.width - size.width) / 2, area.x, area.x + area.width - size.width];
  const ys = [area.y + (area.height - size.height) / 2, area.y, area.y + area.height - size.height];
  for (const y of ys) {
    for (const x of xs) {
      const frame = { x, y, ...size };
      if (clear(frame)) return frame;
    }
  }
  return null;
}

// What the drawing itself takes: its text cells, every pipe segment with the
// reach of its dots and arrowheads, and every pipe label.
function drawnFrames(page: PlantPage, portWidth: Record<string, number>): Frame[] {
  return [
    ...page.boxes.flatMap((box) =>
      (box.ports ?? []).map((port) => portLabel(port, portWidth[`${box.id}.${port.id}`] ?? 0).frame)
    ),
    ...page.texts,
    ...[...page.runs.flatMap((run) => run.edges), ...page.decorative].flatMap((edge) => [
      ...edge.points.slice(1).map((point, index) => segmentFrame(edge.points[index]!, point)),
      ...(edge.label === undefined
        ? []
        : [
            (() => {
              const width = Math.max(...edge.label.lines.map((line) => textWidth(line, 12, false)));
              const height = edge.label.lines.length * 12 * LINE_HEIGHT;
              return {
                x: edge.label.at.x - width / 2,
                y: edge.label.at.y - height / 2,
                width,
                height
              };
            })()
          ])
    ])
  ];
}

/**
 * Lays out the cards of a page. Every render is drawn at the figure's one
 * scale, the page's own when it sets one (see {@link figureScale} otherwise), its longest side at least MIN_SIDE px, so
 * it may stand past its box or short of it. Each goes centred on its box, else
 * flush to the box's sides or corners, the first place that meets nothing
 * outside the box: no pipe, text, box or render placed before it; else
 * centred. A card's lines then go to the first place that meets no other box,
 * text cell, pipe, pipe label, card label placed before it or render, nor its
 * own render, or, when every place meets one, the place that meets fewest.
 * With no picture those places are its box's middle, below, above, to the
 * right, to the left, then below and above to the right of the box's middle
 * and to its left. With one they are below the box and its render, inside
 * along the box's bottom while the render fits above them (it moves to the
 * part they leave), above, to the right, to the left, the four set off from
 * the middle, else inside over the render. Once every card's lines are placed,
 * all the renders grow together, by the most that leaves each one a clear
 * place in its box or the part the lines leave, clear of its own lines too.
 * The box stays where pipes meet the card. A page that sets its scale skips
 * the growth, so its px per block holds.
 * @param boxes The boxes in placing order.
 * @param labelWidth The width each box's lines take by box id, px.
 * @param portWidth The width each port's lines take by `box.port`, px; a port absent from it takes none.
 */
export function layoutCards(
  page: PlantPage,
  boxes: PlantBox[],
  pictures: Record<string, PlantPicture>,
  labelWidth: Record<string, number>,
  portWidth: Record<string, number> = {}
): Record<string, Card> {
  const fixed = drawnFrames(page, portWidth);
  const others = (box: PlantBox): Frame[] => [...fixed, ...page.boxes.filter((other) => other.id !== box.id)];
  const scale = page.scale ?? figureScale(boxes, pictures);
  const sizes: Record<string, { width: number; height: number }> = {};
  const images: Record<string, Frame> = {};
  for (const box of boxes) {
    const picture = pictures[box.id];
    if (picture === undefined || scale === null) continue;
    const size = scaled(picture, scale);
    sizes[box.id] = size;
    images[box.id] = clearPlace(size, box, box, [...others(box), ...Object.values(images)]) ?? centred(size, box);
  }
  const placed: Frame[] = [];
  const cards: Record<string, Card> = {};
  const areas: Record<string, Frame> = {};
  for (const box of boxes) {
    const width = labelWidth[box.id] ?? 0;
    const height = CARD_LABEL_HEIGHT;
    const centre = box.x + box.width / 2;
    const middle = box.y + box.height / 2;
    const size = sizes[box.id];
    const image = images[box.id];
    const card = image === undefined ? box : union(box, image);
    const below = {
      label: { x: centre - width / 2, y: card.y + card.height + CARD_GAP, width, height },
      anchor: "middle" as const,
      inside: false
    };
    const above = {
      label: { x: centre - width / 2, y: card.y - CARD_GAP - height, width, height },
      anchor: "middle" as const,
      inside: false
    };
    const right = {
      label: { x: card.x + card.width + CARD_GAP, y: middle - height / 2, width, height },
      anchor: "start" as const,
      inside: false
    };
    const left = {
      label: { x: card.x - CARD_GAP - width, y: middle - height / 2, width, height },
      anchor: "end" as const,
      inside: false
    };
    // Below and above, set off to one side of the box's middle, where a pipe leaving that face runs.
    const offset = [below, above].flatMap(({ label }) => [
      {
        label: { ...label, x: centre + PIPE_REACH + CARD_GAP },
        anchor: "start" as const,
        inside: false
      },
      {
        label: { ...label, x: centre - PIPE_REACH - CARD_GAP - width },
        anchor: "end" as const,
        inside: false
      }
    ]);
    const inside = {
      label: { x: centre - width / 2, y: box.y + box.height - INSIDE_GAP - height, width, height },
      anchor: "middle" as const,
      inside: true
    };
    const leaves = { ...box, height: box.height - height - INSIDE_GAP };
    const roomy = size !== undefined && width <= box.width && size.height <= leaves.height;
    const candidates: { label: Frame; anchor: Card["anchor"]; inside: boolean }[] =
      size === undefined
        ? [
            {
              label: { x: centre - width / 2, y: middle - height / 2, width, height },
              anchor: "middle",
              inside: true
            },
            below,
            above,
            right,
            left,
            ...offset
          ]
        : [below, ...(roomy ? [inside] : []), above, right, left, ...offset, inside];
    const around = [
      ...others(box),
      ...placed,
      ...Object.entries(images).flatMap(([id, frame]) => (id === box.id ? [] : [frame]))
    ];
    const own = (candidate: { inside: boolean }): Frame | undefined =>
      size === undefined ? undefined : candidate.inside ? centred(size, leaves) : image;
    const hits = candidates.map((candidate) => {
      const mine = own(candidate);
      return (
        around.filter((other) => overlaps(candidate.label, other)).length +
        (mine !== undefined && overlaps(candidate.label, mine) ? 1 : 0)
      );
    });
    const best = candidates[hits.indexOf(Math.min(...hits))]!;
    cards[box.id] = { label: best.label, anchor: best.anchor };
    areas[box.id] = best.inside ? leaves : box;
    if (best.inside && size !== undefined) images[box.id] = centred(size, leaves);
    placed.push(best.label);
  }
  // Every render at `growth` times its size in a clear place, or null when one has none.
  const grown = (growth: number): Record<string, Frame> | null => {
    const frames: Record<string, Frame> = {};
    for (const box of boxes) {
      const size = sizes[box.id];
      if (size === undefined) continue;
      const own = cards[box.id]!.label;
      const frame = clearPlace(
        { width: size.width * growth, height: size.height * growth },
        areas[box.id]!,
        box,
        [...others(box), ...placed.filter((label) => label !== own), ...Object.values(frames)],
        own
      );
      if (frame === null) return null;
      frames[box.id] = frame;
    }
    return frames;
  };
  const longest = Math.max(0, ...Object.values(sizes).map((size) => Math.max(size.width, size.height)));
  let final = images;
  for (let growth = page.scale !== undefined ? 1 : Math.min(MAX_GROWTH, GROWN_SIDE / longest); growth > 1; growth -= GROWTH_STEP) {
    const frames = grown(growth);
    if (frames !== null) {
      final = frames;
      break;
    }
  }
  for (const [id, image] of Object.entries(final)) cards[id] = { image, ...cards[id]! };
  return cards;
}

// Where along its segment a rate is tried, as a share of the segment's length from its start.
const RATE_ALONG = [0.5, 0.25, 0.75];

/**
 * Lays out the rates of a page's runs. Each goes beside the longest segment of
 * its run, the first in drawn order among equals: above it or below it for a
 * segment that runs across, to its right or its left for one that runs down,
 * at its middle, then a quarter of the way from either end, kept within the
 * segment where the segment is long enough. It takes the first of those places
 * that meets no text cell, pipe segment with its dots and arrowheads, pipe
 * label, box, card label, card render or rate placed before it, else the one
 * that meets fewest.
 * @param runs The runs in placing order.
 * @param cards The page's cards as {@link layoutCards} laid them out.
 * @param rateWidth The width each run's widest rate takes by `kind:id`, px; a run absent from it or at 0 gets no place.
 * @param portWidth The width each port's lines take by `box.port`, px; a port absent from it takes none.
 * @returns Each placed rate's rect by `kind:id`.
 */
export function layoutRates(
  page: PlantPage,
  runs: PlantRun[],
  cards: Record<string, Card>,
  rateWidth: Record<string, number>,
  portWidth: Record<string, number> = {}
): Record<string, Frame> {
  const fixed = [
    ...drawnFrames(page, portWidth),
    ...page.boxes,
    ...Object.values(cards).flatMap(({ label, image }) =>
      image === undefined ? [label] : [label, image]
    )
  ];
  const placed: Record<string, Frame> = {};
  const height = RATE_SIZE * LINE_HEIGHT;
  for (const run of runs) {
    const key = `${run.kind}:${run.id}`;
    const width = rateWidth[key] ?? 0;
    if (!(width > 0)) continue;
    let longest: [Point, Point] | undefined;
    let length = -1;
    for (const edge of run.edges) {
      for (let i = 1; i < edge.points.length; i++) {
        const a = edge.points[i - 1]!;
        const b = edge.points[i]!;
        const span = Math.hypot(b.x - a.x, b.y - a.y);
        if (span > length) {
          longest = [a, b];
          length = span;
        }
      }
    }
    if (longest === undefined) continue;
    const [a, b] = longest;
    const across = Math.abs(b.x - a.x) >= Math.abs(b.y - a.y);
    const off = PIPE_REACH + CARD_GAP;
    const within = (at: number, from: number, to: number, size: number): number => {
      const low = Math.min(from, to) + size / 2;
      const high = Math.max(from, to) - size / 2;
      return low <= high ? Math.min(high, Math.max(low, at)) : at;
    };
    const candidates = RATE_ALONG.flatMap((share) => {
      const x = a.x + (b.x - a.x) * share;
      const y = a.y + (b.y - a.y) * share;
      if (across) {
        const left = within(x, a.x, b.x, width) - width / 2;
        return [
          { x: left, y: y - off - height, width, height },
          { x: left, y: y + off, width, height }
        ];
      }
      const top = within(y, a.y, b.y, height) - height / 2;
      return [
        { x: x + off, y: top, width, height },
        { x: x - off - width, y: top, width, height }
      ];
    });
    const others = [...fixed, ...Object.values(placed)];
    const hits = candidates.map(
      (candidate) => others.filter((other) => overlaps(candidate, other)).length
    );
    placed[key] = candidates[hits.indexOf(Math.min(...hits))]!;
  }
  return placed;
}

/**
 * Which edge of the tooltip meets its anchor: its left edge in the drawing's
 * left 30%, its right edge in the right 30%, else its middle, so a tooltip
 * near either side stays over the drawing.
 * @param across The anchor's distance from the drawing's left edge as a share of its width, 0 to 1.
 */
export function tooltipAlign(across: number): "start" | "middle" | "end" {
  if (across < 0.3) return "start";
  if (across > 0.7) return "end";
  return "middle";
}

/** The media a page's runs carry, each once, in the order the runs are given. */
export function legendMedia(runs: PlantRun[]): string[] {
  const media: string[] = [];
  for (const run of runs) {
    for (const edge of run.edges) {
      const medium = (edge.medium ?? run.medium)?.toLowerCase();
      if (medium !== undefined && !media.includes(medium)) media.push(medium);
    }
  }
  return media;
}

interface LegendEntry {
  sample: "medium" | "spacing" | "arrow" | "state";
  medium?: string;
  text: string;
  /** The sample's width, px. */
  width: number;
  x: number;
  y: number;
}

// The legend's entries laid out in rows from (x, y), each row as wide as fits `width` px.
function layoutLegend(
  media: string[],
  x: number,
  y: number,
  width: number
): { entries: LegendEntry[]; height: number } {
  const words = STRINGS.plant.legend;
  const entries: Omit<LegendEntry, "x" | "y">[] = [
    ...media.map((medium) => ({
      sample: "medium" as const,
      medium,
      text:
        words.media[medium] ??
        medium.charAt(0).toUpperCase() + medium.slice(1).replace(/-/g, " "),
      width: LEGEND.sample
    })),
    { sample: "spacing", text: words.spacing, width: LEGEND.spacing },
    { sample: "arrow", text: words.arrow, width: LEGEND.sample },
    { sample: "state", text: words.state, width: textWidth(words.stateSample, LEGEND.size, false) }
  ];
  const row = LEGEND.size * LINE_HEIGHT + LEGEND.row;
  const placed: LegendEntry[] = [];
  let left = x;
  let top = y;
  for (const entry of entries) {
    const size = entry.width + LEGEND.after + textWidth(entry.text, LEGEND.size, false);
    if (left > x && left + size > x + width) {
      left = x;
      top += row;
    }
    placed.push({ ...entry, x: left, y: top });
    left += size + LEGEND.entry;
  }
  return { entries: placed, height: top + LEGEND.size * LINE_HEIGHT - y };
}

function LegendSample({ entry }: { entry: LegendEntry }) {
  const middle = entry.y + (LEGEND.size * LINE_HEIGHT) / 2;
  const end = entry.x + entry.width;
  if (entry.sample === "state") {
    return (
      <text
        fontSize={LEGEND.size}
        style={{ fill: "var(--accent-2)", fontFamily: "var(--font-body)" }}
      >
        <tspan x={entry.x} y={middle + LEGEND.size * BASELINE}>
          {STRINGS.plant.legend.stateSample}
        </tspan>
      </text>
    );
  }
  const colour = entry.medium === undefined ? "var(--muted)" : mediumColour(entry.medium);
  const dots =
    entry.sample === "medium"
      ? [entry.x + 7, entry.x + 21]
      : entry.sample === "spacing"
        ? [entry.x + 3, entry.x + 20, entry.x + 33, entry.x + 43]
        : [];
  return (
    <g>
      <line
        x1={entry.x}
        y1={middle}
        x2={end}
        y2={middle}
        strokeWidth={2}
        style={{ stroke: colour, strokeOpacity: entry.sample === "arrow" ? 1 : 0.45 }}
      />
      {dots.map((x) => (
        <circle key={x} cx={x} cy={middle} r={DOT_RADIUS} style={{ fill: colour }} />
      ))}
      {entry.sample === "arrow" && (
        <polygon
          points={arrowhead({ x: end, y: middle }, { x: entry.x, y: middle })}
          style={{ fill: colour }}
        />
      )}
    </g>
  );
}

interface Target {
  key: string;
  title: string;
  rows: string[];
  anchor: Point;
}

/**
 * A live setup figure. Boxes link to their pages; boxes and pipes show a
 * tooltip on hover and focus with their recorded values at the slider's
 * second. The first time it is in view it plays from second 0 and then holds
 * the steady window's end with the dots running; Play or a drag past it runs
 * on to the last second. Under prefers-reduced-motion it opens at the frame
 * second with the dots still. Animation frames run only while it
 * is in view and the tab is shown. Once mounted it sets `data-ready` on the
 * `figure.plant` it sits in, and removes it on unmount.
 */
export function Plant({ data, placeholder = false }: PlantProps) {
  const { page, links, pictures, recording } = data;
  const last = recording.seconds;
  const player = inPlayerUnits(recording);
  const hold = holdSecond(recording);
  const still = stillSecond(page, recording);
  const tipId = useId();
  const root = useRef<HTMLDivElement>(null);
  const tipRef = useRef<HTMLDivElement>(null);
  const started = useRef(false);
  const [reduced] = useState(
    () =>
      !placeholder &&
      typeof window !== "undefined" &&
      typeof window.matchMedia === "function" &&
      window.matchMedia("(prefers-reduced-motion: reduce)").matches
  );
  const [play, setPlay] = useState<Playback>(() => ({
    second: placeholder || reduced ? still : 0,
    playing: false,
    clock: 0
  }));
  const [visible, setVisible] = useState(() => typeof IntersectionObserver === "undefined");
  const [shown, setShown] = useState(
    () => typeof document === "undefined" || document.visibilityState !== "hidden"
  );
  const [hovered, setHovered] = useState<string | null>(null);

  const second = Math.floor(play.second);
  const machineOf = (id: string | undefined) =>
    id === undefined ? undefined : recording.machines[id];
  const recordedOf = (run: PlantRun) =>
    run.kind === "run" ? recording.runs[run.id] : recording.machines[run.id];

  const runs = page.runs
    .filter((run) => run.edges.some((edge) => edge.points.length > 0))
    .map((run) => {
      const recorded = recordedOf(run);
      const name = flowSeries(run);
      const flow =
        trailingFlow(recorded?.series[name], play.second) *
        (page.pace?.[recorded?.units[name] ?? ""] ?? 1);
      return {
        run,
        recorded,
        pace: dotPace(flow),
        corner: topLeft(run.edges.flatMap((edge) => edge.points))
      };
    })
    .sort((a, b) => byTopLeft(a.corner, b.corner));
  const boxes = useMemo(() => [...page.boxes].sort((a, b) => byTopLeft(a, b)), [page]);
  const portWidth = useMemo(
    () =>
      Object.fromEntries(
        page.boxes.flatMap((box) =>
          (box.ports ?? []).map((port) => [`${box.id}.${port.id}`, widestPort(port, recording, player)] as const)
        )
      ),
    [page, recording, player]
  );
  const ports = boxes.flatMap((box) =>
    (box.ports ?? []).map((port) => {
      const key = `${box.id}.${port.id}`;
      return { key, port, ...portLabel(port, portWidth[key] ?? 0) };
    })
  );
  const cards = useMemo(
    () =>
      layoutCards(
        page,
        boxes,
        pictures,
        Object.fromEntries(
          boxes.map((box) => [
            box.id,
            Math.max(
              textWidth(cardName(box, links), NAME_SIZE, true),
              widestStateLine(
                box.machine === undefined ? undefined : recording.machines[box.machine],
                box.line,
                player
              )
            )
          ])
        ),
        portWidth
      ),
    [page, boxes, pictures, links, recording, portWidth, player]
  );
  const rates = useMemo(() => {
    const order = page.runs
      .filter((run) => run.edges.some((edge) => edge.points.length > 0))
      .sort((a, b) =>
        byTopLeft(
          topLeft(a.edges.flatMap((edge) => edge.points)),
          topLeft(b.edges.flatMap((edge) => edge.points))
        )
      );
    return layoutRates(
      page,
      order,
      cards,
      Object.fromEntries(
        order.map((run) => {
          const printed = page.boxes.some((box) =>
            (box.ports ?? []).some((port) => port.run === run.id && (port.series ?? "flow") === flowSeries(run))
          );
          const recorded = run.kind === "run" ? recording.runs[run.id] : recording.machines[run.id];
          return [`${run.kind}:${run.id}`, printed ? 0 : widestRate(run, recorded, player)];
        })
      ),
      portWidth
    );
  }, [page, cards, recording, portWidth, player]);
  const moving = runs.some((entry) => entry.pace !== null);
  const marks = ports.flatMap((entry) => {
    const box = entry.key.slice(0, entry.key.lastIndexOf("."));
    const to = portMark(entry.port, cards[box]?.image);
    return to.x === entry.port.x && to.y === entry.port.y ? [] : [{ from: { x: entry.port.x, y: entry.port.y }, to }];
  });
  const reach = (edge: PlantEdge): PlantEdge => ({ ...edge, points: reachMarks(edge.points, marks) });

  const targets = new Map<string, Target>();
  for (const box of boxes) {
    targets.set(`box:${box.id}`, {
      key: `box:${box.id}`,
      title: links[box.id]?.title ?? box.lines[0] ?? box.id,
      rows: describeRecorded(machineOf(box.machine), second, recording.steady, player),
      anchor: {
        x: box.x + box.width / 2,
        y: Math.min(box.y, cards[box.id]!.label.y, cards[box.id]!.image?.y ?? box.y)
      }
    });
  }
  for (const { run, recorded, corner } of runs) {
    targets.set(`${run.kind}:${run.id}`, {
      key: `${run.kind}:${run.id}`,
      title: run.id,
      rows: describeRecorded(recorded, second, recording.steady, player),
      anchor: corner
    });
  }
  for (const { key, port } of ports) {
    targets.set(`port:${key}`, {
      key: `port:${key}`,
      title: port.label,
      rows: [
        ...describeRecorded(machineOf(port.machine), second, recording.steady, player),
        ...describeRecorded(port.run === undefined ? undefined : recording.runs[port.run], second, recording.steady, player)
      ],
      anchor: marks.find(({ from }) => from.x === port.x && from.y === port.y)?.to ?? { x: port.x, y: port.y }
    });
  }
  const tip = hovered === null ? undefined : targets.get(hovered);

  useEffect(() => {
    const figure = root.current?.closest("figure.plant");
    if (placeholder || figure == null) return;
    figure.setAttribute("data-ready", "true");
    return () => figure.removeAttribute("data-ready");
  }, [placeholder]);

  useEffect(() => {
    const element = root.current;
    if (placeholder || element === null || typeof IntersectionObserver === "undefined") return;
    const observer = new IntersectionObserver((entries) =>
      setVisible(entries.some((entry) => entry.isIntersecting))
    );
    observer.observe(element);
    return () => observer.disconnect();
  }, [placeholder]);

  useEffect(() => {
    if (placeholder) return;
    const onChange = (): void => setShown(document.visibilityState !== "hidden");
    document.addEventListener("visibilitychange", onChange);
    return () => document.removeEventListener("visibilitychange", onChange);
  }, [placeholder]);

  useEffect(() => {
    if (placeholder || reduced || !visible || started.current) return;
    started.current = true;
    setPlay((current) => ({ ...current, second: 0, playing: true }));
  }, [placeholder, reduced, visible]);

  const running = !placeholder && visible && shown && (play.playing || (!reduced && moving));
  useEffect(() => {
    if (!running) return;
    let frame = 0;
    let before: number | null = null;
    const step = (now: number): void => {
      const dt = before === null ? 0 : Math.min(0.1, (now - before) / 1000);
      before = now;
      setPlay((current) => advance(current, dt, reduced, playStop(current.second, hold, last)));
      frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [running, reduced, hold, last]);

  useEffect(() => {
    if (hovered === null) return;
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === "Escape") setHovered(null);
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [hovered]);

  const toggle = useCallback(() => {
    started.current = true;
    setPlay((current) =>
      current.playing
        ? { ...current, playing: false }
        : { ...current, second: current.second >= last ? 0 : current.second, playing: true }
    );
  }, [last]);

  const all = [
    ...page.boxes.map((box) => ({
      x: box.x,
      y: box.y,
      right: box.x + box.width,
      bottom: box.y + box.height
    })),
    ...Object.values(cards)
      .flatMap(({ label, image }) => (image === undefined ? [label] : [label, image]))
      .map((frame) => ({
        x: frame.x,
        y: frame.y,
        right: frame.x + frame.width,
        bottom: frame.y + frame.height
      })),
    ...[...page.texts, ...Object.values(rates), ...ports.map((entry) => entry.frame)].map((frame) => ({
      x: frame.x,
      y: frame.y,
      right: frame.x + frame.width,
      bottom: frame.y + frame.height
    })),
    ...[...page.runs.flatMap((run) => run.edges), ...page.decorative]
      .flatMap((edge) => [...edge.points, ...(edge.label !== undefined ? [edge.label.at] : [])])
      .map((point) => ({ x: point.x, y: point.y, right: point.x, bottom: point.y }))
  ];
  const minX = Math.min(...all.map((entry) => entry.x)) - MARGIN;
  const minY = Math.min(...all.map((entry) => entry.y)) - MARGIN;
  const width = Math.max(...all.map((entry) => entry.right)) + MARGIN - minX;
  const legend = layoutLegend(
    legendMedia(runs.map((entry) => entry.run)),
    minX + MARGIN,
    Math.max(...all.map((entry) => entry.bottom)) + LEGEND.top,
    width - 2 * MARGIN
  );
  const height = legend.entries[0]!.y + legend.height + MARGIN - minY;

  // A pointer that leaves a box or run for its tooltip keeps the tooltip up.
  const hover = (key: string) => ({
    onMouseEnter: () => setHovered(key),
    onMouseLeave: (event: MouseEvent) => {
      if (event.relatedTarget instanceof Node && tipRef.current?.contains(event.relatedTarget))
        return;
      setHovered((current) => (current === key ? null : current));
    },
    onFocus: () => setHovered(key),
    onBlur: () => setHovered((current) => (current === key ? null : current)),
    "aria-describedby": tip?.key === key ? tipId : undefined
  });

  const description = (key: string): ReactNode => {
    const target = targets.get(key);
    return target === undefined ? null : <desc>{[target.title, ...target.rows].join("; ")}</desc>;
  };

  const drawBox = (box: PlantBox) => {
    const key = `box:${box.id}`;
    const link = links[box.id];
    const title = targets.get(key)!.title;
    const visible = box.lines.join(" ");
    const name =
      link === undefined
        ? visible || title
        : visible === ""
          ? title
          : `${visible}, ${link.title} page`;
    const card = cards[box.id]!;
    const picture = pictures[box.id];
    const state = valueAt(machineOf(box.machine)?.series["state"], second);
    const x =
      card.anchor === "start"
        ? card.label.x
        : card.anchor === "end"
          ? card.label.x + card.label.width
          : card.label.x + card.label.width / 2;
    const top = card.label.y;
    const body = (
      <>
        {description(key)}
        {[box, card.label].map((frame, index) => (
          <rect
            key={index}
            x={frame.x}
            y={frame.y}
            width={frame.width}
            height={frame.height}
            style={{ fill: "transparent" }}
          />
        ))}
        {picture !== undefined && card.image !== undefined && (
          <image
            href={picture.src}
            x={card.image.x}
            y={card.image.y}
            width={card.image.width}
            height={card.image.height}
          />
        )}
        <text
          textAnchor={card.anchor}
          fontSize={NAME_SIZE}
          fontWeight={600}
          style={{ fill: "var(--text)", fontFamily: "var(--font-body)" }}
        >
          <tspan x={x} y={top + (NAME_SIZE * LINE_HEIGHT) / 2 + NAME_SIZE * BASELINE}>
            {cardName(box, links)}
          </tspan>
        </text>
        <text
          className="plant-state"
          textAnchor={card.anchor}
          fontSize={STATE_SIZE}
          style={{ fill: stateFill(state), fontFamily: "var(--font-body)" }}
        >
          <tspan
            x={x}
            y={
              top + NAME_SIZE * LINE_HEIGHT + (STATE_SIZE * LINE_HEIGHT) / 2 + STATE_SIZE * BASELINE
            }
          >
            {stateLine(machineOf(box.machine), second, box.line, player)}
          </tspan>
        </text>
      </>
    );
    return link !== undefined ? (
      <a key={box.id} className="plant-box" href={link.route} aria-label={name} {...hover(key)}>
        {body}
      </a>
    ) : (
      <g
        key={box.id}
        className="plant-box"
        tabIndex={0}
        role="group"
        aria-label={name}
        {...hover(key)}
      >
        {body}
      </g>
    );
  };

  const drawPort = ({ key, port, frame, anchor }: (typeof ports)[number]) => {
    const target = `port:${key}`;
    const link = links[key];
    const x = anchor === "start" ? frame.x : frame.x + frame.width;
    const mark = marks.find(({ from }) => from.x === port.x && from.y === port.y)?.to ?? port;
    const body = (
      <>
        {description(target)}
        <circle cx={mark.x} cy={mark.y} r={PORT_MARK} style={{ fill: "var(--bg)", stroke: "var(--text)", strokeWidth: 1.5 }} />
        <rect x={frame.x} y={frame.y} width={frame.width} height={frame.height} style={{ fill: "transparent" }} />
        <text textAnchor={anchor} fontSize={NAME_SIZE} fontWeight={600} style={{ fill: "var(--text)", fontFamily: "var(--font-body)" }}>
          <tspan x={x} y={frame.y + (NAME_SIZE * LINE_HEIGHT) / 2 + NAME_SIZE * BASELINE}>
            {port.label}
          </tspan>
        </text>
        <text
          className="plant-state"
          textAnchor={anchor}
          fontSize={STATE_SIZE}
          style={{ fill: stateFill(valueAt(machineOf(port.machine)?.series["state"], second)), fontFamily: "var(--font-body)" }}
        >
          <tspan x={x} y={frame.y + NAME_SIZE * LINE_HEIGHT + (STATE_SIZE * LINE_HEIGHT) / 2 + STATE_SIZE * BASELINE}>
            {portLine(port, recording, second, player)}
          </tspan>
        </text>
      </>
    );
    return link !== undefined ? (
      <a key={key} className="plant-box" href={link.route} aria-label={`${port.label}, ${link.title} page`} {...hover(target)}>
        {body}
      </a>
    ) : (
      <g key={key} className="plant-box" tabIndex={0} role="group" aria-label={port.label} {...hover(target)}>
        {body}
      </g>
    );
  };

  return (
    <div className="plant-view" ref={root}>
      <div className="plant-stage" style={{ position: "relative" }}>
        <svg
          className="plant-drawing"
          viewBox={`${minX} ${minY} ${width} ${height}`}
          width={width}
          height={height}
          role="group"
          aria-label={page.name}
        >
          {page.decorative.map((edge) => (
            <Pipe key={edge.id} edge={edge} colour="var(--line)" opacity={1} />
          ))}
          {boxes.map(drawBox)}
          {runs.map(({ run, pace }) => (
            <g key={`${run.kind}:${run.id}`} className="plant-pipe" aria-hidden="true">
              {run.edges.map(reach).map((edge) => {
                const colour = mediumColour(edge.medium ?? run.medium);
                return (
                  <g key={edge.id}>
                    <Pipe edge={edge} colour={colour} opacity={0.45} />
                    {(edge.medium ?? run.medium) === "mechanical" && (
                      <polyline
                        className="plant-shaft"
                        points={polyline(edge.points)}
                        fill="none"
                        strokeWidth={2}
                        strokeDasharray="2 10"
                        strokeDashoffset={shaftOffset(pace, play.clock)}
                        style={{ stroke: colour }}
                      />
                    )}
                    {pace !== null &&
                      (edge.medium ?? run.medium) !== "mechanical" &&
                      dotsAlong(edge.points, pace.spacing, play.clock * pace.speed).map(
                        (dot, index) => (
                          <circle
                            key={index}
                            className="plant-dot"
                            cx={dot.x}
                            cy={dot.y}
                            r={DOT_RADIUS}
                            style={{ fill: colour }}
                          />
                        )
                      )}
                  </g>
                );
              })}
            </g>
          ))}
          {page.texts.map((text) => (
            <g key={text.id} style={{ pointerEvents: "none" }}>
              <Label label={text} frame={text} fill="var(--muted)" />
            </g>
          ))}
          <g className="plant-rates" aria-hidden="true" style={{ pointerEvents: "none" }}>
            {runs.map(({ run, recorded }) => {
              const key = `${run.kind}:${run.id}`;
              const frame = rates[key];
              const text = rateText(run, recorded, second, player);
              if (frame === undefined || text === null) return null;
              return (
                <text
                  key={key}
                  className="plant-rate"
                  data-run={key}
                  textAnchor="middle"
                  fontSize={RATE_SIZE}
                  style={{ fill: "var(--text)", fontFamily: "var(--font-body)" }}
                >
                  <tspan
                    x={frame.x + frame.width / 2}
                    y={frame.y + (RATE_SIZE * LINE_HEIGHT) / 2 + RATE_SIZE * BASELINE}
                  >
                    {text}
                  </tspan>
                </text>
              );
            })}
          </g>
          <g className="plant-legend" style={{ pointerEvents: "none" }}>
            {legend.entries.map((entry) => (
              <g key={entry.text} data-sample={entry.sample}>
                <LegendSample entry={entry} />
                <text
                  fontSize={LEGEND.size}
                  style={{ fill: "var(--muted)", fontFamily: "var(--font-body)" }}
                >
                  <tspan
                    x={entry.x + entry.width + LEGEND.after}
                    y={entry.y + (LEGEND.size * LINE_HEIGHT) / 2 + LEGEND.size * BASELINE}
                  >
                    {entry.text}
                  </tspan>
                </text>
              </g>
            ))}
          </g>
          {runs.map(({ run }) => {
            const key = `${run.kind}:${run.id}`;
            return (
              <g
                key={key}
                className="plant-run"
                tabIndex={0}
                role="group"
                aria-label={run.id}
                {...hover(key)}
              >
                {description(key)}
                {run.edges.map(reach).map((edge) => (
                  <polyline
                    key={edge.id}
                    points={polyline(edge.points)}
                    fill="none"
                    strokeWidth={HIT_WIDTH}
                    style={{ stroke: "transparent", pointerEvents: "stroke" }}
                  />
                ))}
              </g>
            );
          })}
          {ports.map(drawPort)}
        </svg>
        {tip !== undefined && (
          <div
            ref={tipRef}
            id={tipId}
            role="tooltip"
            className="plant-tooltip"
            data-align={tooltipAlign((tip.anchor.x - minX) / width)}
            onMouseLeave={() => setHovered((current) => (current === tip.key ? null : current))}
            style={{
              position: "absolute",
              left: `${((tip.anchor.x - minX) / width) * 100}%`,
              top: `${((tip.anchor.y - minY) / height) * 100}%`
            }}
          >
            <strong>{tip.title}</strong>
            {tip.rows.map((row) => (
              <div key={row}>{row}</div>
            ))}
          </div>
        )}
      </div>
      <div className="plant-controls">
        <button type="button" disabled={placeholder} onClick={toggle}>
          {play.playing ? STRINGS.plant.pause : STRINGS.plant.play}
        </button>
        <input
          type="range"
          min={0}
          max={last}
          step={1}
          value={second}
          disabled={placeholder}
          aria-label={STRINGS.plant.time}
          aria-valuetext={clockText(second)}
          onChange={(event) => {
            started.current = true;
            setPlay((current) => ({
              ...current,
              second: Number(event.target.value),
              playing: false
            }));
          }}
        />
        <span className="plant-time">{clockText(second)}</span>
      </div>
    </div>
  );
}
