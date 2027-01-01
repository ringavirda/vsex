import { describe, expect, it } from "vitest";

import { designNav } from "../src/sidebar.js";

describe("designNav stages", () => {
  const page = (slug: string, stage: string | null, order: number | null) => ({
    slug,
    title: slug,
    kind: "design" as const,
    order,
    stage
  });

  // Fails if stages sort by title: "Coke" would then come before "The workshop".
  it("files staged pages under their stage, in progression order, after the folder groups", () => {
    const nav = designNav([
      page("design/explained/practices/coking", "Coke", 30),
      page("design/explained/machines/oven", "Coke", 20),
      page("design/explained/machines/bench", "The workshop", 10),
      page("design/foundations/scale", null, null)
    ]);

    expect(nav.map((group) => group.title)).toEqual(["Foundations", "The workshop", "Coke"]);
    expect(nav[2]?.children.map((node) => node.slug)).toEqual([
      "design/explained/machines/oven",
      "design/explained/practices/coking"
    ]);
  });

  // Fails if `joined` is left out: the ladder would then stand in a second Foundations group.
  it("adds a page whose stage names a folder's group to that group, after the folder's own", () => {
    const nav = designNav([
      page("design/explained/materials/ladder", "Foundations", 5),
      page("design/explained/materials/ore", "Ore", 10),
      page("design/foundations/scale", null, 9)
    ]);

    expect(nav.map((group) => group.title)).toEqual(["Foundations", "Ore"]);
    expect(nav[0]?.children.map((node) => node.slug)).toEqual([
      "design/foundations/scale",
      "design/explained/materials/ladder"
    ]);
  });
});
