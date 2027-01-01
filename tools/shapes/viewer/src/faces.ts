import type { DocCell } from "./api";

/** The face letters of a layout cell and their names, north frame. */
export const FACE_WORDS: Record<string, string> = {
  n: "north",
  e: "east",
  s: "south",
  w: "west",
  u: "up",
  d: "down",
};

/** What the side panel says of a cell's faces. The principal's cell without a letter takes blocks by the block's own
 * rule, any other cell takes none. */
export function faceLine(cell: DocCell): string {
  const on = [...(cell.attachFaces ?? "")].map((l) => FACE_WORDS[l]);
  const principal = cell.at.every((v) => v === 0);
  const words = on.length
    ? on.join(", ")
    : principal
      ? "none listed, the block's own rule holds"
      : "none";
  return `Cell ${cell.at.join(", ")}: ${words}`;
}
