import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { layoutGraph } from "../src/graphLayout.js";
import {
  missingWays,
  missingWaysAnywhere,
  ownGraph,
  parseRoutes,
  RouteError,
  stepsShown,
  stripTurn,
  waysFrom,
  waysOf,
  withoutWithheld,
  wholeRoute,
  type Graph,
  type GraphNode,
  type RouteFile
} from "../src/routes.js";

const sample = parseRoutes(
  readFileSync(
    new URL("./fixtures/routes/small.json", import.meta.url),
    "utf8"
  )
);

const real = parseRoutes(
  readFileSync(new URL("../../../../pages/iiex/_generated/routes.json", import.meta.url), "utf8")
);

const steps = (g: Graph): string[] =>
  g.nodes
    .filter((n) => n.kind === "step")
    .map((n) => n.step!.id)
    .sort();
const items = (g: Graph): string[] =>
  g.nodes
    .filter((n) => n.kind === "item")
    .map((n) => n.id)
    .sort();
const xOf = (g: Graph, id: string): number =>
  layoutGraph(g, "lr").nodes.find((p) => p.node.id === id)!.x;
const yOf = (g: Graph, id: string): number =>
  layoutGraph(g, "tb").nodes.find((p) => p.node.id === id)!.y;

describe("withoutWithheld", () => {
  const step = (id: string, makes: string, take: string, station?: string): object => ({
    id,
    makes: { code: makes, count: 1 },
    takes: [{ code: "x:rod", count: 1 }, { code: take, count: 1 }],
    mode: "hand",
    ...(station === undefined ? {} : { station })
  });
  const file = parseRoutes(
    JSON.stringify({
      steps: [
        step("made", "x:late", "x:a"),
        step("taken", "x:b", "x:late"),
        step("worked", "x:b", "x:a", "x:late"),
        step("each", "x:b", "x:@(late|late)"),
        step("choice", "x:b", "x:@(late|a)"),
        step("free", "x:b", "x:a", "x:bench")
      ]
    })
  );

  // Fails if a step stays that makes, takes or is worked at a withheld code, or one with another choice goes.
  it("leaves out the steps a withheld code stands in", () => {
    expect(withoutWithheld(file, (code) => code === "x:late").steps.map((one) => one.id)).toEqual(["choice", "free"]);
    expect(file.steps).toHaveLength(6);
  });
});

describe("parseRoutes", () => {
  // Fails if neighbouring jobs of one tool stay apart, or jobs of two tools, two measures or a gap between are summed.
  it("sums neighbouring jobs of one tool", () => {
    const work = [
      { tool: "a:hammer", hits: 5 },
      { tool: "a:hammer", hits: 3 },
      { tool: "a:hammer", seconds: 2 },
      { tool: "a:hammer", seconds: 1 },
      { tool: "a:file", seconds: 1 },
      { tool: "a:hammer", hits: 2 }
    ];
    const text = JSON.stringify({ steps: [{ id: "a", makes: { code: "a:x", count: 1 }, takes: [{ code: "a:y", count: 1 }], mode: "hand", work }] });
    expect(parseRoutes(text).steps[0]!.work).toEqual([
      { tool: "a:hammer", hits: 8 },
      { tool: "a:hammer", seconds: 3 },
      { tool: "a:file", seconds: 1 },
      { tool: "a:hammer", hits: 2 }
    ]);
  });

  it("names every bad step at once", () => {
    const text = JSON.stringify({
      steps: [
        {
          id: "a",
          makes: { code: "x:a", count: 1 },
          takes: [{ code: "x:b", count: 1 }],
          mode: "hand"
        },
        {
          id: "a",
          makes: { code: "x:a", count: 1 },
          takes: [{ code: "x:b", count: 1 }],
          mode: "hand"
        },
        { id: "b", makes: { code: "x:b" }, takes: [], mode: "walk" }
      ]
    });
    try {
      parseRoutes(text, "r.json");
      expect.unreachable();
    } catch (error) {
      expect(error).toBeInstanceOf(RouteError);
      expect((error as RouteError).problems).toEqual([
        "r.json: step a is listed twice",
        "r.json: step b makes no code with a count",
        "r.json: step b takes nothing",
        "r.json: step b is neither hand nor machine"
      ]);
    }
  });

  it("rejects text that is not a steps list", () => {
    expect(() => parseRoutes("{}")).toThrow(/no "steps" list/);
    expect(() => parseRoutes("{")).toThrow(/not JSON/);
  });
});

describe("own graph", () => {
  it("shaft: the four steps between its states, inputs as leaves", () => {
    const g = ownGraph(sample, ["iiex:castshaft", "iiex:castshaft-faced", "iiex:shaft"]);
    expect(g.end).toBe("iiex:shaft");
    expect(steps(g)).toEqual(["drill-shaft", "pour-castshaft", "shape-castshaft", "vice-shaft"]);
    expect(items(g)).toEqual([
      "iiex:castshaft",
      "iiex:castshaft-faced",
      "iiex:greensand",
      "iiex:pattern-castshaft",
      "iiex:pig",
      "iiex:shaft"
    ]);
    const state = g.nodes
      .filter((n) => n.role === "state")
      .map((n) => n.id)
      .sort();
    expect(state).toEqual(["iiex:castshaft", "iiex:castshaft-faced", "iiex:shaft"]);
  });

  it("shaft: layers run from the pour to the finished shaft", () => {
    const g = ownGraph(sample, ["iiex:castshaft", "iiex:castshaft-faced", "iiex:shaft"]);
    const order = [
      "step:pour-castshaft",
      "iiex:castshaft",
      "step:shape-castshaft",
      "iiex:castshaft-faced",
      "step:drill-shaft",
      "iiex:shaft"
    ];
    const xs = order.map((id) => xOf(g, id));
    expect(xs).toEqual([...xs].sort((a, b) => a - b));
    expect(new Set(xs).size).toBe(xs.length);
    const ys = order.map((id) => yOf(g, id));
    expect(ys).toEqual([...ys].sort((a, b) => a - b));
    expect(xOf(g, "iiex:pig")).toBe(xOf(g, "iiex:pattern-castshaft"));
    expect(xOf(g, "iiex:pig")).toBeLessThan(xOf(g, "step:pour-castshaft"));
  });

  it("drilling machine head: pour and bench, the dry core a leaf", () => {
    const g = ownGraph(sample, ["iiex:cast-drillpress-head", "iiex:drillpress-head"]);
    expect(steps(g)).toEqual(["bench-drillpress-head", "pour-drillpress-head"]);
    expect(items(g)).toContain("iiex:drysandcore");
    expect(g.nodes.find((n) => n.id === "iiex:drysandcore")!.role).toBe("input");
    expect(
      g.edges
        .filter((e) => e.to === "step:pour-drillpress-head")
        .map((e) => e.kept ?? false)
        .sort()
    ).toEqual([false, false, false, true]);
  });

  it("flat top roll: the lathe job from the blank, the blank's pour", () => {
    const g = ownGraph(sample, ["iiex:castrollerblank", "iiex:roll-flat-top"]);
    expect(steps(g)).toEqual(["lathe-roll-flat-top", "pour-rollerblank"]);
    expect(g.edges.find((e) => e.from === "step:pour-rollerblank")).toMatchObject({
      to: "iiex:castrollerblank",
      count: 2
    });
  });

  it("iron plate: two steps, each with its pile as a leaf", () => {
    const g = ownGraph(sample, ["game:metalplate-iron"]);
    expect(steps(g)).toEqual(["roll-plate", "shingle-plate"]);
    expect(items(g)).toEqual(["game:metalplate-iron", "iiex:stock-bloompile4", "iiex:stock-pile4"]);
  });

  it("refuses a state that no step names", () => {
    expect(() => ownGraph(sample, ["iiex:nothing"])).toThrow(RouteError);
  });
});

describe("whole route", () => {
  it("iron plate: the loop of pile and bar ends where the path meets itself", () => {
    const g = wholeRoute(sample, "game:metalplate-iron");
    const loops = g.nodes.filter((n) => n.role === "loop");
    expect(loops.map((n) => [n.code, n.id])).toEqual([
      ["iiex:stock-pile4", "iiex:stock-pile4~loop~cut-pile4"]
    ]);
    expect(g.edges.find((e) => e.from === loops[0]!.id)!.to).toBe("step:cut-pile4");
    expect(g.nodes.filter((n) => n.id === "iiex:stock-pile4")).toHaveLength(1);
    expect(steps(g)).toContain("smelt-pig");
    expect(() => layoutGraph(g, "lr")).not.toThrow();
  });

  it("folds an item that many parts take, and opens it on request", () => {
    const folded = wholeRoute(sample, "iiex:castshaft", { foldAt: 3 });
    const pig = folded.nodes.find((n) => n.id === "iiex:pig")!;
    expect(pig.role).toBe("folded");
    expect(pig.hidden).toBe(4);
    expect(steps(folded)).not.toContain("smelt-pig");

    const open = wholeRoute(sample, "iiex:castshaft", { foldAt: 3, open: new Set(["iiex:pig"]) });
    expect(open.nodes.find((n) => n.id === "iiex:pig")!.role).toBe("input");
    expect(steps(open)).toContain("smelt-pig");
  });

  // Fails if the steps that make a kept thing, or one the caller stops at, are drawn or counted behind a folded item,
  // or are called missing (mutants: `stops` reads no kept take; it reads no `stop`; `behind` goes on through both;
  // `missingWays` expands an item that ends).
  it("goes no further back from a kept thing or a stop", () => {
    const step = (id: string, code: string, ...takes: object[]): object => ({ id, makes: { code, count: 1 }, takes, mode: "hand" });
    const one = (code: string, kept = false): object => ({ code, count: 1, ...(kept ? { kept } : {}) });
    const file = parseRoutes(
      JSON.stringify({
        steps: [
          step("bush", "t:bush", one("t:blank"), one("t:lathe", true), one("t:pin")),
          step("blank", "t:blank", one("t:brass")),
          step("lathe", "t:lathe", one("t:bed")),
          step("bed", "t:bed", one("t:iron")),
          step("pin", "t:pin", one("t:rod"), one("t:lathe", true), one("t:blank")),
          step("rod", "t:rod", one("t:iron"))
        ]
      })
    );
    const stop = (code: string): boolean => code === "t:blank";
    const g = wholeRoute(file, "t:bush", { stop });
    expect(steps(g).sort()).toEqual(["bush", "pin", "rod"]);
    expect(g.nodes.filter((n) => n.ends).map((n) => [n.id, n.role])).toEqual([["t:blank", "input"], ["t:lathe", "input"]]);
    expect(missingWays(file, g, ["state", "input"])).toEqual([]);
    const folded = wholeRoute(file, "t:bush", { stop, foldAt: 1 });
    expect(folded.nodes.find((n) => n.id === "t:pin")).toMatchObject({ role: "folded", hidden: 2 });
    expect(steps(wholeRoute(file, "t:bush")).sort()).toEqual(["blank", "bush", "pin", "rod"]);
  });

  // Fails if a thing met first as kept stays an end where another step spends it (mutant: `ends` is never taken off).
  it("goes on through a kept thing that another step spends", () => {
    const file = parseRoutes(
      JSON.stringify({
        steps: [
          { id: "a", makes: { code: "t:a", count: 1 }, takes: [{ code: "t:m", count: 1, kept: true }, { code: "t:b", count: 1 }], mode: "hand" },
          { id: "b", makes: { code: "t:b", count: 1 }, takes: [{ code: "t:m", count: 1 }], mode: "hand" },
          { id: "m", makes: { code: "t:m", count: 1 }, takes: [{ code: "t:raw", count: 1 }], mode: "hand" }
        ]
      })
    );
    const g = wholeRoute(file, "t:a");
    expect(steps(g).sort()).toEqual(["a", "b", "m"]);
    expect(g.nodes.some((n) => n.ends)).toBe(false);
    const folded = wholeRoute(file, "t:a", { foldAt: 2 }).nodes.find((n) => n.id === "t:m")!;
    expect([folded.role, folded.hidden, folded.ends]).toEqual(["folded", 1, undefined]);
  });

  // Fails if kept things folded together as variants are held to their ways (mutant: the one item loses `ends`).
  it("keeps the end of variants folded together", () => {
    const file = parseRoutes(
      JSON.stringify({
        steps: ["oak", "pine"].flatMap((wood) => [
          { id: `box-${wood}`, makes: { code: "t:box", count: 1 }, takes: [{ code: `t:form-${wood}`, count: 1, kept: true }], mode: "hand" },
          { id: `form-${wood}`, makes: { code: `t:form-${wood}`, count: 1 }, takes: [{ code: `t:log-${wood}`, count: 1 }], mode: "hand" }
        ])
      })
    );
    const g = wholeRoute(file, "t:box");
    expect(g.nodes.find((n) => n.id === "t:form-*")).toMatchObject({ ends: true, kept: true });
    expect(missingWays(file, g, ["state", "input"])).toEqual([]);
  });

  it("refuses an end that no step names", () => {
    expect(() => wholeRoute(sample, "iiex:nothing")).toThrow(RouteError);
  });
});

describe("variants that only turn", () => {
  const step = (id: string, code: string, take: string): RouteFile["steps"][number] => ({
    id,
    makes: { code, count: 1 },
    takes: [{ code: take, count: 1 }],
    mode: "hand"
  });
  const routes: RouteFile = {
    steps: [
      step("north", "iiex:post-north", "iiex:post-raw"),
      step("south", "iiex:post-south", "iiex:post-raw"),
      step("fit", "iiex:frame", "iiex:post-east")
    ],
    names: {}
  };

  it("strips the suffix of a turn only", () => {
    expect(stripTurn("iiex:mpenergy-shaft-main-ns")).toBe("iiex:mpenergy-shaft-main");
    expect(stripTurn("iiex:castshaft-faced")).toBe("iiex:castshaft-faced");
  });

  it("makes one node and one step of variants that differ only in turn", () => {
    const g = ownGraph(routes, ["iiex:post-north", "iiex:frame"], { canon: stripTurn });
    expect(steps(g)).toEqual(["fit", "north"]);
    expect(items(g)).toEqual(["iiex:frame", "iiex:post", "iiex:post-raw"]);
  });

  it("joins the taken variant to the same node", () => {
    const g = wholeRoute(routes, "iiex:frame", { canon: stripTurn });
    expect(items(g)).toEqual(["iiex:frame", "iiex:post", "iiex:post-raw"]);
    expect(steps(g)).toEqual(["fit", "north"]);
  });
});

describe("ways in the real export", () => {
  const ids = (code: string): string[] => waysOf(real, code).map((step) => step.id).sort();

  // Fails if a finish of the cast shaft is dropped from the graph's makers.
  it("the cast shaft is finished by the shaper and by the planer", () => {
    expect(ids("iiex:castshaft-faced")).toEqual([
      "castshaft-faced@forming-planer-n",
      "castshaft-faced@forming-shaper-n"
    ]);
    const g = ownGraph(real, ["iiex:castshaft", "iiex:castshaft-faced"], { canon: stripTurn });
    expect(steps(g)).toEqual(
      expect.arrayContaining(["castshaft-faced@forming-planer-n", "castshaft-faced@forming-shaper-n"])
    );
  });

  // Fails if the bench route or the drilling machine route of the shaft block is dropped.
  it("the shaft block is made at the workbench and in the drilling machine", () => {
    expect(ids("iiex:mpenergy-shaft-main-ns")).toEqual([
      "mpenergy-shaft-main-ns@crafting-workbench-x",
      "mpenergy-shaft-main-ns@forming-drillingpress-n"
    ]);
  });

  // Fails if the shaft page's graph shows one of the two ways from the cast shaft blank to the shaft (by hand at the
  // vice bench, or faced and then drilled), or the shaft's turned code finds no step.
  it("the cast shaft reaches the shaft by hand and by machine", () => {
    const g = ownGraph(
      real,
      ["iiex:castshaft", "iiex:castshaft-faced", "iiex:mpenergy-shaft-main-ns"],
      { canon: stripTurn }
    );
    const bench = "step:mpenergy-shaft-main-ns@crafting-workbench-x";
    const drill = "step:mpenergy-shaft-main-ns@forming-drillingpress-n";
    const into = (to: string): string[] => g.edges.filter((e) => e.to === to).map((e) => e.from).sort();
    const shaft = "iiex:mpenergy-shaft-main";
    expect(into(bench)).toContain("iiex:castshaft");
    expect(into(drill)).toContain("iiex:castshaft-faced");
    expect(into(shaft)).toEqual([bench, drill]);
    expect(missingWays(real, g)).toEqual([]);
  });

  // Fails if the thread of a bolt by screw plate or by the bolt cutter is dropped.
  it("a bolt is threaded by the screw plate and by the bolt cutter", () => {
    const stations = waysOf(real, "iiex:bolt").map((step) => step.station);
    expect(stations).toContain(undefined);
    expect(stations).toContain("iiex:forming-boltcutter-*");
  });

  // Fails if the cast canal plate or the forged one is dropped from the canal plate's graph.
  it("both canal plates are made", () => {
    const g = ownGraph(real, ["iiex:canalplate", "iiex:canalplateforged"], { canon: stripTurn });
    expect(steps(g)).toEqual(
      expect.arrayContaining(["canalplate@casting-smallflask-n", "canalplateforged@anvil-x"])
    );
  });

  // Fails if a step that takes a railing apart counts as a way to make the stanchion.
  it("a railing taken apart is no way to make the stanchion", () => {
    expect(ids("iiex:caststanchion")).toEqual(["caststanchion@casting-floorflask-floor-n"]);
    const g = ownGraph(real, ["iiex:caststanchion", "iiex:castiron-railing-straight"], { canon: stripTurn });
    expect(() => layoutGraph(g, "lr")).not.toThrow();
  });

  // Fails if steps of the mill and shear carry passes the export does not give.
  it("steps of the mill and shear have no passes", () => {
    const works = real.steps
      .filter((step) => step.station?.startsWith("iiex:forming-rollingmill") || step.station?.startsWith("iiex:forming-shear"))
      .flatMap((step) => step.work ?? []);
    expect(works.every((work) => work.passes === undefined)).toBe(true);
  });

  // Fails if a made code has an own graph or a whole route that does not lay out.
  it("every made code has an own graph and a whole route that lay out", () => {
    for (const code of new Set(real.steps.map((step) => stripTurn(step.makes.code)))) {
      expect(() => layoutGraph(ownGraph(real, [code], { canon: stripTurn }), "lr"), code).not.toThrow();
      expect(() => layoutGraph(wholeRoute(real, code, { canon: stripTurn }), "lr"), code).not.toThrow();
    }
  });
});

describe("missingWays", () => {
  // Fails if the own graph of a made code of the real export leaves a way out, or the check names one it holds (mutant:
  // the onward check counts every item node, the folded and raw ones too).
  it("finds no way missing from the own graph of any made code", () => {
    for (const code of new Set(real.steps.map((step) => stripTurn(step.makes.code))))
      expect(missingWays(real, ownGraph(real, [code], { canon: stripTurn })), code).toEqual([]);
  });

  // Fails if a graph with a way taken out is called complete, or a complete one is not.
  it("names a way the graph leaves out", () => {
    const g = ownGraph(real, ["iiex:castshaft-faced"], { canon: stripTurn });
    expect(missingWays(real, g)).toEqual([]);
    const cut: Graph = { ...g, nodes: g.nodes.filter((n) => n.id !== "step:castshaft-faced@forming-planer-n") };
    expect(missingWays(real, cut)).toEqual([
      "iiex:castshaft-faced is made by step castshaft-faced@forming-planer-n, which the graph does not show"
    ]);
  });

  // Fails if an item the own graph does not expand is held to its ways.
  it("holds only the states of an own graph to their ways unless asked", () => {
    const g = ownGraph(real, ["iiex:castshaft-faced"], { canon: stripTurn });
    expect(g.nodes.some((n) => n.id === "iiex:castshaft" && n.role === "input")).toBe(true);
    expect(missingWays(real, g)).toEqual([]);
    expect(missingWays(real, g, ["state", "input"])).not.toEqual([]);
  });

  // Fails if a way that goes on from an expanded item into another item of the graph is not held to be shown.
  it("names an onward way the graph leaves out", () => {
    const two = parseRoutes(
      JSON.stringify({
        steps: [
          { id: "a-c", makes: { code: "t:c", count: 1 }, takes: [{ code: "t:a", count: 1 }], mode: "hand" },
          { id: "a-c-press", makes: { code: "t:c", count: 1 }, takes: [{ code: "t:a", count: 1 }], station: "t:press", mode: "machine" }
        ]
      })
    );
    const g: Graph = {
      end: "t:c",
      nodes: [
        { id: "t:c", kind: "item", role: "input", code: "t:c" },
        { id: "step:a-c", kind: "step", step: two.steps[0]! },
        { id: "t:a", kind: "item", role: "state", code: "t:a" }
      ],
      edges: []
    };
    expect(waysFrom(two, "t:a").map((step) => step.id)).toEqual(["a-c", "a-c-press"]);
    expect(missingWays(two, g)).toEqual([]);
    expect(missingWays(two, g, ["state", "input"])).toEqual([
      "t:c is made by step a-c-press, which the graph does not show",
      "t:a goes into step a-c-press, which the graph does not show"
    ]);
    const whole = { ...g, nodes: [...g.nodes, { id: "step:a-c-press", kind: "step", step: two.steps[1]! } as GraphNode] };
    expect(missingWays(two, whole, ["state", "input"])).toEqual([]);
  });
});

describe("missingWaysAnywhere", () => {
  const manyWays = [...new Set(real.steps.map((step) => stripTurn(step.makes.code)))].filter((code) => waysOf(real, code).length >= 2);
  const everyStep = new Set(real.steps.map((step) => step.id));

  // Fails if a made code with two ways is held to fewer, or the real export has a way no page could show.
  it("finds nothing missing when every step is shown", () => {
    expect(manyWays.length).toBeGreaterThan(100);
    expect(missingWaysAnywhere(real, everyStep)).toEqual([]);
  });

  // Fails if one way of a code left out is not named with the code and all its ways (mutant: the check asks for
  // four ways, or counts a way hidden by its turned spelling as another code).
  it("names the code and its ways when a way is shown nowhere", () => {
    const shown = new Set(everyStep);
    shown.delete("castwallbox@casting-longflask-fire-n");
    expect(missingWaysAnywhere(real, shown)).toEqual([
      "iiex:castwallbox has 3 ways (castwallbox@casting-floorflask-floor-n, castwallbox@casting-longflask-fire-n, castwallbox@casting-floorflask-pit-n) and no page shows all of them"
    ]);
  });

  // Fails if a code with one way is reported when its step is left out.
  it("holds a code with one way to nothing", () => {
    expect(waysOf(real, "iiex:caststanchion")).toHaveLength(1);
    const shown = new Set(everyStep);
    shown.delete("caststanchion@casting-floorflask-floor-n");
    expect(missingWaysAnywhere(real, shown)).toEqual([]);
  });

  // Fails if the turned codes of the main shaft (-ns and -we) are two codes, so that neither has two ways.
  it("counts the turned spellings of a block as one code", () => {
    expect(stripTurn("iiex:mpenergy-shaft-main-we")).toBe("iiex:mpenergy-shaft-main");
    expect(waysOf(real, "iiex:mpenergy-shaft-main-ns").length).toBeGreaterThanOrEqual(2);
    const shown = new Set(everyStep);
    shown.delete("mpenergy-shaft-main-ns@forming-drillingpress-n");
    expect(missingWaysAnywhere(real, shown)).toEqual([
      expect.stringContaining("iiex:mpenergy-shaft-main has")
    ]);
  });
});

describe("graph of variants and wildcard inputs", () => {
  const brick = (colour: string, extra: object = {}) => ({
    id: `pass-${colour}`,
    makes: { code: `x:pass-${colour}-ns`, count: 1 },
    takes: [
      { code: `g:brick-${colour}`, count: 2 },
      { code: "x:pipe-*", count: 1 },
      { code: "x:hammer", count: 1, kept: true }
    ],
    station: "x:bench",
    mode: "hand" as const,
    work: [{ hits: 2 }],
    ...extra
  });
  const straight = {
    id: "pipe",
    makes: { code: "x:pipe-ns", count: 1 },
    takes: [{ code: "x:plate", count: 3 }],
    mode: "hand" as const
  };
  const colours = ["black", "brown", "red"];
  const routes = { steps: [straight, ...colours.map((c) => brick(c))], names: {} };
  const own = (r = routes) => ownGraph(r, [...new Set(r.steps.map((s) => s.makes.code).filter((c) => c.includes("pass")))], { canon: stripTurn });

  // Fails if an input written as the wildcard of a made code stays a node of its own with no step behind it.
  it("takes a wildcard of a made code for that code", () => {
    const g = ownGraph(routes, ["x:pipe-ns", "x:pass-black-ns"], { canon: stripTurn });
    expect(g.nodes.some((n) => n.id === "x:pipe-*")).toBe(false);
    expect(g.edges.some((e) => e.from === "x:pipe" && e.to === "step:pass-black")).toBe(true);
    expect(g.nodes.find((n) => n.id === "x:pipe")?.role).toBe("state");
  });

  // Fails if the made code's own-family input is left out of the graph of a page that does not hold it as a state.
  it("keeps an input of the page's own family as an input", () => {
    const g = own();
    const pipe = g.nodes.find((n) => n.code === "x:pipe");
    expect(pipe?.role).toBe("input");
    expect(g.edges.some((e) => e.from === "x:pipe")).toBe(true);
  });

  // Fails if steps that differ only by the colour of one input stay one chain each.
  it("folds steps that differ in one variant word into one chain", () => {
    const g = own();
    expect(g.nodes.filter((n) => n.kind === "step")).toHaveLength(1);
    const input = g.nodes.find((n) => n.id === "g:brick-*")!;
    expect(input.variants).toEqual(colours);
    expect(input.codes).toEqual(colours.map((c) => `g:brick-${c}`));
    expect(input.count).toBe(2);
    expect(g.nodes.find((n) => n.id === "x:pass-*")?.role).toBe("state");
    expect(g.end).toBe("x:pass-*");
  });

  // Fails if a folded graph hides the other steps from the list of steps the page shows.
  it("still reports every step it stands for", () => {
    expect(stepsShown(own()).sort()).toEqual(colours.map((c) => `pass-${c}`));
    expect(missingWays(routes, own())).toEqual([]);
  });

  // Fails if steps at different stations fold (a cast part by flask is a different way, not a variant).
  it("keeps steps at different stations apart", () => {
    const g = own({ steps: [straight, brick("black"), brick("brown", { station: "x:other" })], names: {} });
    expect(g.nodes.filter((n) => n.kind === "step")).toHaveLength(2);
  });

  // Fails if steps that differ in an amount fold.
  it("keeps steps with different amounts apart", () => {
    const odd = { ...brick("brown"), takes: brick("brown").takes.map((t, i) => (i === 0 ? { ...t, count: 3 } : t)) };
    const g = own({ steps: [straight, brick("black"), odd], names: {} });
    expect(g.nodes.filter((n) => n.kind === "step")).toHaveLength(2);
  });

  // Fails if folding is applied when the caller asks for the steps apart.
  it("leaves steps apart when asked", () => {
    const g = ownGraph(routes, ["x:pass-black-ns", "x:pass-brown-ns", "x:pass-red-ns"], { canon: stripTurn, unfolded: true });
    expect(g.nodes.filter((n) => n.kind === "step")).toHaveLength(3);
  });

  // Fails if an input that the graph itself makes is folded, which would cut its chain from the steps that make it.
  it("keeps an input a step of the graph makes apart", () => {
    const makes = colours.map((c) => ({ id: `fire-${c}`, makes: { code: `g:brick-${c}`, count: 1 }, takes: [{ code: "x:clay", count: 1 }], mode: "hand" as const }));
    const r = { steps: [straight, ...colours.map((c) => brick(c)), ...makes], names: {} };
    const g = ownGraph(r, [...colours.map((c) => `x:pass-${c}-ns`), ...colours.map((c) => `g:brick-${c}`)], { canon: stripTurn });
    expect(g.nodes.some((n) => n.id === "g:brick-*")).toBe(false);
    expect(g.nodes.filter((n) => n.id.startsWith("step:fire-"))).toHaveLength(3);
    expect(missingWays(r, g)).toEqual([]);
  });
});
