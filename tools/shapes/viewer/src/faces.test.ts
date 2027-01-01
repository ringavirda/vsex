import { describe, expect, it } from "vitest";
import type { DocCell } from "./api";
import { faceLine } from "./faces";

const cell = (at: [number, number, number], attachFaces: string | null) =>
  ({ at, attachFaces }) as DocCell;

describe("faceLine", () => {
  it("names the letters in words", () => {
    expect(faceLine(cell([0, 0, -1], "nu"))).toBe("Cell 0, 0, -1: north, up");
  });

  it("tells the principal's own rule from a cell that takes none", () => {
    expect(faceLine(cell([0, 0, 0], null))).toBe(
      "Cell 0, 0, 0: none listed, the block's own rule holds",
    );
    expect(faceLine(cell([1, 0, 0], null))).toBe("Cell 1, 0, 0: none");
  });
});
