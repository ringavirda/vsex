// The playback of a live setup figure and the dots that run along its pipes:
// a recorded value at a second, the flow a pipe's dots follow, and where along
// the pipe each dot sits. Distances are draw.io page pixels.
import type { Point, RecordedSeries } from "./model.js";

/** Recorded seconds played per real second. */
export const PLAY_RATE = 30;

/** Seconds of recorded flow a pipe's dots follow the mean of. */
export const FLOW_WINDOW = 5;

/** Dot speed: px/s per L/s of flow, clamped to [min, max] px/s. */
export const DOT_SPEED = { perFlow: 4, min: 12, max: 120 };

/** Dot spacing: `over` px divided by the flow in L/s, clamped to [min, max] px. */
export const DOT_SPACING = { over: 240, min: 14, max: 48 };

/** Dot radius in px. */
export const DOT_RADIUS = 3;

const clamp = (value: number, min: number, max: number): number =>
  Math.min(max, Math.max(min, value));

/**
 * A series' value at a second: the last change written at or before it.
 * @returns Undefined for an absent series or a second before its first change.
 */
export function valueAt(
  series: RecordedSeries | undefined,
  second: number
): number | string | undefined {
  let value: number | string | undefined;
  for (const [at, entry] of series ?? []) {
    if (at > second) break;
    value = entry;
  }
  return value;
}

/**
 * The mean of a flow series over the `FLOW_WINDOW` whole seconds ending at
 * `second`, fewer near second 0. A word or missing value counts as 0.
 */
export function trailingFlow(series: RecordedSeries | undefined, second: number): number {
  const end = Math.floor(second);
  const start = Math.max(0, end - FLOW_WINDOW + 1);
  let sum = 0;
  for (let at = start; at <= end; at++) {
    const value = valueAt(series, at);
    sum += typeof value === "number" ? value : 0;
  }
  return sum / (end - start + 1);
}

/** The pace of a pipe's dots at a flow in L/s; null when nothing flows. */
export function dotPace(flow: number): { speed: number; spacing: number } | null {
  if (!(flow > 0)) return null;
  return {
    speed: clamp(DOT_SPEED.perFlow * flow, DOT_SPEED.min, DOT_SPEED.max),
    spacing: clamp(DOT_SPACING.over / flow, DOT_SPACING.min, DOT_SPACING.max)
  };
}

/** The dash offset in px of a shaft line `clock` seconds in; 0 while nothing turns (null pace). */
export function shaftOffset(pace: { speed: number } | null, clock: number): number {
  return pace === null ? 0 : -clock * pace.speed;
}

/**
 * Dots along a polyline from its first point, one every `spacing` px, the
 * first `offset` px in (taken modulo the spacing).
 */
export function dotsAlong(points: Point[], spacing: number, offset: number): Point[] {
  const dots: Point[] = [];
  let next = ((offset % spacing) + spacing) % spacing;
  let walked = 0;
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!;
    const b = points[i]!;
    const length = Math.hypot(b.x - a.x, b.y - a.y);
    while (length > 0 && next <= walked + length) {
      const t = (next - walked) / length;
      dots.push({ x: a.x + (b.x - a.x) * t, y: a.y + (b.y - a.y) * t });
      next += spacing;
    }
    walked += length;
  }
  return dots;
}

/** Where the playback stands: the recorded second, whether it plays, and the dots' clock in real seconds. */
export interface Playback {
  second: number;
  playing: boolean;
  clock: number;
}

/**
 * The playback `dt` real seconds on. A playing figure advances `PLAY_RATE`
 * recorded seconds per second and stops at `last`; the dots' clock stands
 * still under reduced motion.
 */
export function advance(playback: Playback, dt: number, reduced: boolean, last: number): Playback {
  const second = playback.playing
    ? Math.min(last, playback.second + dt * PLAY_RATE)
    : playback.second;
  return {
    second,
    playing: playback.playing && second < last,
    clock: reduced ? playback.clock : playback.clock + dt
  };
}
