import { describe, expect, it } from "vitest";
import { dragValue } from "./drag";

describe("dragValue", () => {
  it("rounds the movement along the axis to whole sixteenths", () => {
    expect(dragValue(8, [26, 0], [10, 0])).toBe(11);
    expect(dragValue(8, [-26, 0], [10, 0])).toBe(5);
  });

  it("projects the movement onto the face axis on screen", () => {
    expect(dragValue(8, [0, 50], [0, 10])).toBe(13);
    expect(dragValue(8, [50, 3], [0, 10])).toBe(8);
  });

  it("moves against the axis when the pointer goes the other way", () => {
    expect(dragValue(8, [10, 0], [-10, 0])).toBe(7);
  });

  it("goes past a face of the cell", () => {
    expect(dragValue(8, [1000, 0], [10, 0])).toBe(108);
    expect(dragValue(8, [-1000, 0], [10, 0])).toBe(-92);
  });
});
