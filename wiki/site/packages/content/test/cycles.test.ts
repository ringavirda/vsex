import { describe, expect, it } from "vitest";
import { layoutGraph } from "../src/graphLayout.js";
import { ownGraph, wholeRoute, type RouteStep } from "../src/routes.js";

const step = (id: string, makes: string, takes: string[], mode: "hand" | "machine" = "hand"): RouteStep => ({
  id,
  makes: { code: makes, count: 1 },
  takes: takes.map((code) => ({ code, count: 1 })),
  mode
});

describe("routes that close a cycle", () => {
  // A railing is made of a stanchion and a rod, and a step splits it back into the stanchion.
  const railing = {
    steps: [
      step("cast", "x:stanchion", ["x:iron"]),
      step("rail", "x:railing", ["x:stanchion", "x:rod"]),
      step("split", "x:stanchion", ["x:railing"])
    ],
    names: {}
  };

  // Fails if the splitting step is drawn as a way to the stanchion, which makes the layout throw.
  it("leaves out the step that takes a thing apart", () => {
    const g = ownGraph(railing, ["x:stanchion", "x:railing"]);
    expect(g.nodes.filter((n) => n.kind === "step").map((n) => n.step!.id).sort()).toEqual(["cast", "rail"]);
    expect(() => layoutGraph(g, "lr")).not.toThrow();
    expect(() => layoutGraph(wholeRoute(railing, "x:railing"), "tb")).not.toThrow();
  });

  // Three things made from one another in a ring: no pair rule applies, and the graph still has no cycle.
  const ring = {
    steps: [
      step("a", "x:a", ["x:c"]),
      step("b", "x:b", ["x:a"]),
      step("c", "x:c", ["x:b"]),
      step("raw", "x:a", ["x:iron"])
    ],
    names: {}
  };

  // Fails if a step whose input is already on the path back from the finished item is kept.
  it("never re-enters an item on the path", () => {
    const g = ownGraph(ring, ["x:a", "x:b", "x:c"]);
    expect(() => layoutGraph(g, "lr")).not.toThrow();
    expect(() => layoutGraph(g, "tb")).not.toThrow();
    expect(g.nodes.some((n) => n.id === "x:a")).toBe(true);
  });
});
