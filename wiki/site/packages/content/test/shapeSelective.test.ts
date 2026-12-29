import { describe, expect, it } from "vitest";

import { selectiveElementsOf } from "../src/shape.js";

const lists = {
  shapeByType: {
    "*-ns": { base: "iiex:x", selectiveElements: ["A/*", "B/*"] },
    "*-we": { base: "iiex:x", selectiveElements: ["C/*"] }
  },
  shape: { base: "iiex:x", selectiveElements: ["Z/*"] }
};

describe("selectiveElementsOf", () => {
  // Fails if the entry is taken by position and not by the code it matches.
  it("takes the shapeByType entry the code matches", () => {
    expect(selectiveElementsOf(JSON.stringify(lists), "bevel-we")).toEqual(["C/*"]);
  });

  // Fails if a code with a `*` is matched against the selectors instead of taking the first listed entry.
  it("takes the first listed entry for a code that names no one variant", () => {
    expect(selectiveElementsOf(JSON.stringify(lists), "bevel-*")).toEqual(["A/*", "B/*"]);
  });

  // Fails if the plain shape's list is ignored when no entry matches.
  it("falls back to the shape's own list", () => {
    expect(selectiveElementsOf(JSON.stringify(lists), "bevel-ud")).toEqual(["Z/*"]);
  });

  // Fails if a shape with no list, or text that is no definition, is given a list.
  it("answers an empty list for a shape that keeps every element", () => {
    expect(selectiveElementsOf(JSON.stringify({ shape: { base: "iiex:x" } }), "a")).toEqual([]);
    expect(selectiveElementsOf("not json", "a")).toEqual([]);
  });

  // Fails if the lower-case key the game files use is not read.
  it("reads shapebytype in lower case", () => {
    expect(selectiveElementsOf(JSON.stringify({ shapebytype: lists.shapeByType }), "x-ns")).toEqual(["A/*", "B/*"]);
  });
});
