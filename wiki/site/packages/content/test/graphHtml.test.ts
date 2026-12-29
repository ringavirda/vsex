import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { COLUMN, graphHtml, type GraphContext } from "../src/graphHtml.js";
import { layoutGraph, type Direction } from "../src/graphLayout.js";
import { ownGraph, parseRoutes, wholeRoute, type Graph } from "../src/routes.js";

const sample = parseRoutes(
  readFileSync(
    new URL("./fixtures/routes/small.json", import.meta.url),
    "utf8"
  )
);

const graphs: Record<string, Graph> = {
  shaft: ownGraph(sample, ["iiex:castshaft", "iiex:castshaft-faced", "iiex:shaft"]),
  shaftWhole: wholeRoute(sample, "iiex:shaft"),
  head: ownGraph(sample, ["iiex:cast-drillpress-head", "iiex:drillpress-head"]),
  headWhole: wholeRoute(sample, "iiex:drillpress-head"),
  roll: ownGraph(sample, ["iiex:castrollerblank", "iiex:roll-flat-top"]),
  rollWhole: wholeRoute(sample, "iiex:roll-flat-top"),
  plate: ownGraph(sample, ["game:metalplate-iron"]),
  plateWhole: wholeRoute(sample, "game:metalplate-iron")
};

describe("layout", () => {
  for (const dir of ["lr", "tb"] as Direction[])
    for (const [name, graph] of Object.entries(graphs))
      it(`${name}, ${dir}: no two boxes overlap and all lie inside the plane`, () => {
        const layout = layoutGraph(graph, dir);
        const boxes = layout.nodes;
        expect(boxes).toHaveLength(graph.nodes.length);
        for (const p of boxes) {
          expect(p.x).toBeGreaterThanOrEqual(0);
          expect(p.y).toBeGreaterThanOrEqual(0);
          expect(p.x + p.w).toBeLessThanOrEqual(layout.width);
          expect(p.y + p.h).toBeLessThanOrEqual(layout.height);
        }
        for (let i = 0; i < boxes.length; i++)
          for (let j = i + 1; j < boxes.length; j++) {
            const a = boxes[i]!;
            const b = boxes[j]!;
            const apart =
              a.x + a.w <= b.x || b.x + b.w <= a.x || a.y + a.h <= b.y || b.y + b.h <= a.y;
            expect(apart, `${a.node.id} and ${b.node.id}`).toBe(true);
          }
      });

  it("every arrow runs from an earlier layer to a later one", () => {
    const g = graphs.plateWhole!;
    const lr = layoutGraph(g, "lr");
    const at = new Map(lr.nodes.map((p) => [p.node.id, p.x]));
    for (const e of g.edges) expect(at.get(e.from)!).toBeLessThan(at.get(e.to)!);
  });
});

describe("arrows", () => {
  for (const dir of ["lr", "tb"] as Direction[])
    it(`${dir}: straight segments with corners, an arrowhead with its tip on the target`, () => {
      const g = graphs.plateWhole!;
      const layout = layoutGraph(g, dir);
      const at = new Map(layout.nodes.map((p) => [p.node.id, p]));
      for (const e of layout.edges) {
        expect(e.d).toMatch(/^M[-\d.]+ [-\d.]+([HV][-\d.]+)+$/);
        const to = at.get(e.to)!;
        const [tip] = e.head.split(" ")[0]!.split(",").map(Number);
        const [, tipY] = e.head.split(" ")[0]!.split(",").map(Number);
        if (dir === "lr") {
          expect(tip).toBe(to.x);
          expect(tipY).toBe(to.y + to.h / 2);
        } else {
          expect(tip).toBe(to.x + to.w / 2);
          expect(tipY).toBe(to.y);
        }
      }
    });

});

describe("raw inputs", () => {
  const shaft = graphs.shaft!;
  const node = (id: string) => shaft.nodes.find((n) => n.id === id)!;

  // Fails if a raw input loses its count, its unit or its kept mark, or stays a box that holds several.
  it("are nodes of their own with the count, unit and kept mark of what the step takes", () => {
    expect(shaft.nodes.some((n) => (n.kind as string) === "inputs")).toBe(false);
    expect(node("iiex:pig")).toMatchObject({ kind: "item", role: "input", count: 615, unit: "u" });
    expect(node("iiex:greensand")).toMatchObject({ role: "input", count: 8 });
    expect(node("iiex:pattern-castshaft")).toMatchObject({ role: "input", count: 1, kept: true });
  });

  // Fails if the count stays on the edge as well as the node, so it is written twice.
  it("leave no count on the edge into the step", () => {
    const edge = shaft.edges.find((e) => e.from === "iiex:pig")!;
    expect(edge).toEqual({ from: "iiex:pig", to: "step:pour-castshaft" });
  });

  // Fails if an input that two steps take is given one count, which would be wrong for one of them.
  it("keep the count on the edges of an input that two steps take", () => {
    const shared = ownGraph(
      {
        steps: [
          { id: "s", makes: { code: "x:a", count: 1 }, takes: [{ code: "x:r", count: 2 }], mode: "hand" },
          { id: "t", makes: { code: "x:a", count: 1 }, takes: [{ code: "x:r", count: 3 }], mode: "hand" }
        ],
        names: {}
      },
      ["x:a"]
    );
    expect(shared.nodes.find((n) => n.id === "x:r")!.count).toBeUndefined();
    expect(shared.edges.filter((e) => e.from === "x:r").map((e) => e.count)).toEqual([2, 3]);
  });
});

describe("branches", () => {
  // Fails if the machine branch is placed above the hand branch of the same finished part.
  it("stack by hand above, by machine below", () => {
    const found = graphs.shaft!;
    const layout = layoutGraph({ ...found, nodes: [...found.nodes].reverse() }, "lr");
    const y = (id: string): number => layout.nodes.find((p) => p.node.id === id)!.y;
    expect(y("step:vice-shaft")).toBeLessThan(y("step:drill-shaft"));
  });
});

describe("graphHtml", () => {
  const ctx: GraphContext = {
    name: (code) => code.split(":")[1]!,
    href: (code) => (code === "iiex:shaft" ? "#shaft" : undefined),
    pic: (code) => (code === "iiex:shaft" ? "/pics/shaft.webp" : undefined),
    labels: {
      hand: "by hand",
      machine: "machine",
      kept: "kept",
      bed: "in the bed",
      loop: "again",
      folded: (n) => `${n} steps`,
      hits: (n) => `${n} hits`,
      bareHands: "Bare hands",
      seconds: (n) => `${n} s`,
      passes: (g) => g.join("/"),
      heat: (n) => `${n} C`,
      per: (n) => `for ${n}`,
      any: (words) => `any of ${words.join("/")}`,
      scroll: "scroll"
    }
  };

  it("writes a link where there is a target and a picture only where there is one", () => {
    const html = graphHtml(graphs.shaft!, ctx, "own");
    expect(
      html.match(/<a class="gnode gitem gstate" data-code="iiex:shaft"[^>]*href="#shaft"/g)
    ).toHaveLength(2);
    expect(html.match(/<img class="gpic"/g)).toHaveLength(2);
    expect(html).toContain("4 hits");
    expect(html.match(/<polygon class="ghead/g)).toHaveLength(2 * graphs.shaft!.edges.length);
  });

  it("writes the left-to-right plane only where it fits the column", () => {
    const wide = graphHtml(graphs.shaftWhole!, ctx, "whole");
    expect(layoutGraph(graphs.shaftWhole!, "lr").width).toBeGreaterThan(COLUMN);
    expect(wide).not.toContain('class="graph-lr"');
    expect(wide).not.toContain("data-lr");
    expect(wide).toContain('class="graph-tb"');
    const small = graphHtml(graphs.plate!, ctx, "own");
    expect(layoutGraph(graphs.plate!, "lr").width).toBeLessThanOrEqual(COLUMN);
    expect(small).toContain('class="graph-lr"');
    expect(small).toContain('class="graph-tb"');
    expect(small).toContain(" data-lr>");
  });

  // Fails if an input is not a node of its own, or loses a name, an amount or the kept word.
  it("writes each raw input as a node with its amount", () => {
    const html = graphHtml(graphs.shaft!, ctx, "own");
    expect(html).not.toContain("ginputs");
    expect(html).not.toContain("Goes in");
    expect(html).toMatch(/data-code="iiex:pig"[^>]*><span class="gname">pig<\/span><span class="gnote gcountn">615 u<\/span>/);
    expect(html).toMatch(/data-code="iiex:pattern-castshaft"[^>]*><span class="gname">pattern-castshaft<\/span><span class="gnote">kept<\/span>/);
  });

  // Fails if the shaft's own graph, the page this width was made for, does not lie left to right in the column.
  it("lays the shaft's own graph left to right inside the column", () => {
    const html = graphHtml(graphs.shaft!, ctx, "own");
    expect(layoutGraph(graphs.shaft!, "lr").width).toBeLessThanOrEqual(COLUMN);
    expect(html).toContain(" data-lr>");
  });

  it("marks a kept take, writes counts with units and a loop end as text", () => {
    expect(graphHtml(graphs.shaftWhole!, ctx, "whole")).toContain("<title>kept</title>");
    const html = graphHtml(graphs.plateWhole!, ctx, "whole");
    expect(html).toContain('<text class="gcount"');
    expect(html).toMatch(/<div class="gnode gitem gloop" data-code="iiex:stock-pile4"/);
    expect(html).toContain("1.5/1/0.75/0.5");
    expect(graphHtml(graphs.shaft!, ctx, "own")).toContain(">615 u</span>");
  });

  it("escapes what a name carries", () => {
    const html = graphHtml(graphs.plate!, { ...ctx, name: () => '<b>"x"</b>' }, "own");
    expect(html).not.toContain("<b>");
    expect(html).toContain("&lt;b&gt;&quot;x&quot;&lt;/b&gt;");
  });
});

describe("step labels", () => {
  const ctx: GraphContext = {
    name: (code) => code.split(":")[1]!,
    href: () => undefined,
    pic: () => undefined,
    labels: {
      hand: "By hand",
      machine: "Machine",
      kept: "kept",
      bed: "in the bed",
      loop: "again",
      folded: (n) => `${n} steps`,
      hits: (n) => `${n} hits`,
      bareHands: "Bare hands",
      seconds: (n) => `${n} s`,
      passes: (g) => g.join("/"),
      heat: (n) => `${n} C`,
      per: (n) => `for ${n}`,
      any: (words) => `any of ${words.join("/")}`,
      scroll: "scroll"
    }
  };

  // Fails if a step with no station writes its mode twice, or one with a station leaves its name out.
  it("name the station once and the mode once", () => {
    const html = graphHtml(graphs.plate!, ctx, "own");
    expect(html.match(/By hand/g) ?? []).toHaveLength(0);
    const hand = graphHtml(ownGraph(sample, ["iiex:stock-bloompile4"]), ctx, "own");
    expect(hand.match(/By hand/g)).toHaveLength(hand.match(/class="graph-(lr|tb)"/g)!.length);
    expect(html).toContain('<span class="gname">forming-rollingmill-ns</span>');
  });

  // Fails if the amounts of a step that makes several are not marked as for that many.
  it("say how many a step's amounts make", () => {
    const html = graphHtml(graphs.shaft!, ctx, "own");
    expect(html).toContain("for 4");
  });

  // Fails if a mill step with no passes in the export shows a passes line.
  it("write no passes where the export has none", () => {
    const g = ownGraph(
      {
        steps: [
          {
            id: "roll",
            makes: { code: "x:plate", count: 1 },
            takes: [{ code: "x:pile", count: 1 }],
            station: "x:mill",
            mode: "machine"
          }
        ],
        names: {}
      },
      ["x:plate"]
    );
    const html = graphHtml(g, ctx, "own");
    expect(html).toContain('<span class="gname">mill</span>');
    expect(html).not.toContain("gwork");
  });
});

describe("step boxes", () => {
  // Fails if a step with several pieces of work keeps the height of a plain one and its text spills out.
  it("grow with the lines they hold", () => {
    const heights = new Map(layoutGraph(graphs.shaft!, "lr").nodes.map((p) => [p.node.id, p.h]));
    expect(heights.get("step:vice-shaft")).toBeGreaterThan(heights.get("step:drill-shaft")!);
  });

  // Fails if a step keeps the height of a one-line station name without a picture when its name wraps or it shows a picture.
  it("grow with the lines of their station name and with a picture", () => {
    const high = (content: { name: string; picture: boolean }): number =>
      layoutGraph(graphs.shaft!, "lr", (node) => (node.kind === "step" ? content : { name: "", picture: false })).nodes.find(
        (p) => p.node.id === "step:drill-shaft"
      )!.h;
    expect(high({ name: "Blast furnace hearth upper stage", picture: false })).toBeGreaterThan(high({ name: "Lathe", picture: false }));
    expect(high({ name: "Lathe", picture: true })).toBeGreaterThan(high({ name: "Lathe", picture: false }));
  });

  // Fails if a line of work that wraps to two lines is counted as one, so the step is cut at the bottom.
  it("count a line of work that wraps as the lines it takes", () => {
    const high = (notes: string[]): number =>
      layoutGraph(graphs.shaft!, "lr", (node) => ({ name: node.kind === "step" ? "Lathe" : "", picture: false, notes })).nodes.find(
        (p) => p.node.id === "step:vice-shaft"
      )!.h;
    expect(high(["Ratchet brace, 8 hits", "File, 2 s", "Chisel, 3 s"])).toBeGreaterThan(high(["Rasp, 8 hits", "File, 2 s", "Chisel, 3 s"]));
  });

  // Fails if the drawn step is sized without its station's picture, so the picture pushes its text out of the box.
  it("are drawn as high as their station's picture needs", () => {
    const ctx: GraphContext = {
      name: (code) => code,
      href: () => undefined,
      pic: () => undefined,
      labels: { hand: "", machine: "", kept: "", bed: "", loop: "", folded: () => "", hits: () => "", bareHands: "", seconds: () => "", passes: () => "", heat: () => "", per: () => "", any: () => "", scroll: "" }
    };
    const high = (context: GraphContext): number =>
      Number(/data-step="drill-shaft" style="[^"]*height:(\d+)px/.exec(graphHtml(graphs.shaft!, context, "own"))![1]);
    expect(high({ ...ctx, pic: () => "/station.png" })).toBeGreaterThan(high(ctx));
  });
});

describe("item boxes", () => {
  const count = (code: string, n: number) => ({
    id: "s",
    makes: { code: "x:made", count: 1 },
    takes: [{ code, count: n }],
    mode: "hand" as const
  });

  // Fails if an item with an amount keeps the height of a plain one, so the count under its name is cut off.
  it("grow by a line when they carry an amount", () => {
    const drawn = { name: "Brick", picture: true };
    const heights = new Map(
      layoutGraph(ownGraph({ steps: [count("x:pile", 2)], names: {} }, ["x:made"]), "tb", () => drawn).nodes.map((p) => [p.node.id, p.h])
    );
    const plain = new Map(
      layoutGraph(ownGraph({ steps: [count("x:pile", 1)], names: {} }, ["x:made"]), "tb", () => drawn).nodes.map((p) => [p.node.id, p.h])
    );
    expect(heights.get("x:pile")).toBeGreaterThan(plain.get("x:pile")!);
    expect(heights.get("x:made")).toBe(plain.get("x:made"));
  });

  // Fails if a name that wraps to several lines, or a picture, keeps the height of a one-line card with no picture.
  it("grow with the lines of their name and with a picture", () => {
    const graph = ownGraph({ steps: [count("x:pile", 1)], names: {} }, ["x:made"]);
    const high = (content: { name: string; picture: boolean }): number =>
      layoutGraph(graph, "tb", () => content).nodes.find((p) => p.node.id === "x:pile")!.h;
    expect(high({ name: "Shearing machine head", picture: true })).toBeGreaterThan(high({ name: "Shear", picture: true }));
    expect(high({ name: "Shear", picture: true })).toBeGreaterThan(high({ name: "Shear", picture: false }));
  });

  // Fails if a note under the name that wraps to two lines is counted as one, so the card is cut at the bottom.
  it("count a note that wraps as the lines it takes", () => {
    const graph = ownGraph({ steps: [count("x:pile", 1)], names: {} }, ["x:made"]);
    const high = (notes: string[]): number =>
      layoutGraph(graph, "tb", () => ({ name: "Pile", picture: true, notes })).nodes.find((p) => p.node.id === "x:pile")!.h;
    expect(high(["248 steps behind"])).toBeGreaterThan(high(["2 steps"]));
    expect(high(["10, any colour", "2 steps behind"])).toBeGreaterThan(high(["10, any colour"]));
  });

  // Fails if the lines of a name are counted from its length alone, so words that wrap early leave the card too low.
  it("count the lines a name wraps to by its words", () => {
    const graph = ownGraph({ steps: [count("x:pile", 1)], names: {} }, ["x:made"]);
    const high = (name: string): number =>
      layoutGraph(graph, "tb", () => ({ name, picture: false })).nodes.find((p) => p.node.id === "x:pile")!.h;
    expect(high("Iron merchant bar half")).toBeGreaterThan(high("Ironmerchantbarhalf"));
  });
});

describe("graph frame", () => {
  // Fails if the graph is not inside a sideways-scrolling frame with its hint line, which a script shows.
  it("wraps every graph in a scroll frame with a hidden hint", () => {
    const ctx: GraphContext = {
      name: (code) => code,
      href: () => undefined,
      pic: () => undefined,
      labels: { hand: "", machine: "", kept: "", bed: "", loop: "", folded: () => "", hits: () => "", bareHands: "", seconds: () => "", passes: () => "", heat: () => "", per: () => "", any: () => "", scroll: "Scroll sideways" }
    };
    const html = graphHtml(graphs.shaft!, ctx, "own");
    expect(html).toMatch(/^<div class="graphframe"><div class="graphscroll"><div class="graph" /);
    expect(html).toContain('<p class="graphhint" hidden>Scroll sideways</p>');
  });
});
