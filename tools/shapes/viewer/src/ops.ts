import type { Kind, OpRequest } from "./api";

export type Face = "x1" | "y1" | "z1" | "x2" | "y2" | "z2";

/** The face a handle on an axis (0 x, 1 y, 2 z) and side (false min, true max) sets. */
export function faceName(axis: 0 | 1 | 2, max: boolean): Face {
  return `${"xyz"[axis]}${max ? 2 : 1}` as Face;
}

export const setFace = (uid: string, face: Face, value: number): OpRequest => ({
  op: "setFace",
  args: { uid, face, value },
});

export const moveBox = (
  uid: string,
  d: [number, number, number],
): OpRequest => ({ op: "moveBox", args: { uid, d } });

export const deleteBox = (uid: string): OpRequest => ({
  op: "deleteBox",
  args: { uid },
});

export const setBox = (uid: string, box: number[]): OpRequest => ({
  op: "setBox",
  args: { uid, box },
});

/** What a box does as three switches; `role` also sets the control and door leaf the box belongs to. */
export const setDoes = (
  uid: string,
  collides: boolean,
  selects: boolean,
  particles: boolean,
  role?: { control: string | null; leaf: string | null },
): OpRequest => ({
  op: "setDoes",
  args: { uid, collides, selects, particles, ...role },
});

/** Sets the first stage the box is gone at, by index in `stageNames`; null for a box that stays. */
export const setUntil = (uid: string, until: number | null): OpRequest => ({
  op: "setUntil",
  args: { uid, until },
});

export const setDoorFlag = (uid: string, openCollides: boolean): OpRequest => ({
  op: "setDoorFlag",
  args: { uid, openCollides },
});

export const unpin = (cell: number[]): OpRequest => ({
  op: "unpin",
  args: { cell },
});

/** Turns one outer face of a cell on or off; `face` is a letter of `neswud`. */
export const toggleAttach = (cell: number[], face: string): OpRequest => ({
  op: "toggleAttach",
  args: { cell, face },
});

export function addBox(
  cell: number[],
  kind: Kind,
  box: number[],
  control: string | null,
  leaf: string | null,
  openCollides: boolean | null = null,
  particles: boolean | null = null,
): OpRequest {
  const args: Record<string, unknown> = { cell, kind, box };
  if (control) args.control = control;
  if (leaf) args.leaf = leaf;
  if (openCollides != null) args.openCollides = openCollides;
  if (particles != null) args.particles = particles;
  return { op: "addBox", args };
}

/** One body box over a cell, or over every cell when `cell` is null. */
export const fillBody = (cell: number[] | null): OpRequest => ({
  op: "fillBody",
  args: cell ? { cell } : {},
});

/** Fills every unpinned cell of the block from its drawn voxels, into the draft; one undo step. */
export const coarseSeed = (): OpRequest => ({ op: "coarseSeed", args: {} });

/** The ops in order as one undo step; the first refusal refuses all. */
export const batch = (list: OpRequest[]): OpRequest => ({
  op: "batch",
  args: { ops: list },
});

export const revert = (): OpRequest => ({ op: "revert", args: {} });

/** Empties one cell, or every cell when `cell` is null. */
export const clearBoxes = (cell: number[] | null): OpRequest => ({
  op: "clearBoxes",
  args: cell ? { cell } : {},
});

export const undo = (): OpRequest => ({ op: "undo", args: {} });
export const redo = (): OpRequest => ({ op: "redo", args: {} });
