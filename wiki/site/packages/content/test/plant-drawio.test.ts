import { describe, expect, it } from "vitest";
import { existsSync } from "node:fs";
import { readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { readDrawio, readDrawioFile } from "../src/plant/drawio.js";
import type { PlantEdge, PlantPage, Point } from "../src/plant/model.js";
import { workspaceRoot } from "../src/sources.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtures = path.resolve(here, "fixtures/plant-workspace");
const steelmaking = path.join(workspaceRoot(), "legacy/docs/steelmaking.drawio");

async function live(file: string): Promise<{ page: PlantPage; warnings: string[] }> {
  const warnings: string[] = [];
  const drawio = await readDrawioFile(path.join(fixtures, file), warnings);
  return { page: drawio.pages[0]!, warnings };
}

function edge(page: PlantPage, id: string): PlantEdge {
  const all = [...page.runs.flatMap((r) => r.edges), ...page.decorative];
  return all.find((e) => e.id === id)!;
}

function anchored(a: number[], exit: string, b: number[], entry: string): PlantEdge {
  const box = (id: string, [x, y, w, h]: number[]) =>
    `<mxCell id="${id}" parent="1" style="rounded=0;" vertex="1"><mxGeometry x="${x}" y="${y}" width="${w}" height="${h}" as="geometry" /></mxCell>`;
  const xml =
    `<mxfile><diagram name="Anchored"><mxGraphModel><root><mxCell id="0" /><mxCell id="1" parent="0" />${box("A", a)}${box("B", b)}` +
    `<mxCell id="E" edge="1" parent="1" source="A" target="B" style="edgeStyle=orthogonalEdgeStyle;${exit};${entry};"><mxGeometry relative="1" as="geometry" /></mxCell>` +
    `</root></mxGraphModel></diagram></mxfile>`;
  return edge(readDrawio(xml).pages[0]!, "E");
}

function page(cells: string, name = "One"): string {
  return `<mxfile><diagram name="${name}"><mxGraphModel><root><mxCell id="0" /><mxCell id="1" parent="0" />${cells}</root></mxGraphModel></diagram></mxfile>`;
}

function labelled(value: string, html = true): string[] {
  const cell = `<mxCell id="L" parent="1" value="${value}" style="rounded=0;${html ? "html=1;" : ""}" vertex="1"><mxGeometry x="0" y="0" width="80" height="40" as="geometry" /></mxCell>`;
  return readDrawio(page(cell)).pages[0]!.boxes[0]!.lines;
}

function oneEnded(attrs: string, style = "html=1;"): Point[] {
  const box = '<mxCell id="B" parent="1" style="rounded=0;" vertex="1"><mxGeometry x="100" y="50" width="80" height="40" as="geometry" /></mxCell>';
  const e = `<mxCell id="E" edge="1" parent="1" ${attrs} style="${style}"><mxGeometry relative="1" as="geometry" /></mxCell>`;
  return edge(readDrawio(page(box + e)).pages[0]!, "E").points;
}

describe("readDrawio", () => {
  // Fails if an edge anchored on opposite sides at offset heights gets one elbow, or the elbows leave the midpoint.
  it("routes opposite anchored sides through two elbows at the midpoint", () => {
    expect(anchored([0, 0, 80, 60], "exitX=1;exitY=0.5", [200, 100, 80, 60], "entryX=0;entryY=0.5").points).toEqual([
      { x: 80, y: 30 },
      { x: 140, y: 30 },
      { x: 140, y: 130 },
      { x: 200, y: 130 }
    ]);
    expect(anchored([0, 0, 80, 60], "exitX=0.5;exitY=1", [100, 200, 80, 60], "entryX=0.5;entryY=0").points).toEqual([
      { x: 40, y: 60 },
      { x: 40, y: 130 },
      { x: 140, y: 130 },
      { x: 140, y: 200 }
    ]);
  });

  // Fails if two anchors on one side do not go out a stub and back, or the stub is measured from the nearer box.
  it("routes the same anchored side out a stub and back", () => {
    expect(anchored([0, 0, 80, 60], "exitX=1;exitY=0.5", [200, 100, 80, 60], "entryX=1;entryY=0.5").points).toEqual([
      { x: 80, y: 30 },
      { x: 300, y: 30 },
      { x: 300, y: 130 },
      { x: 280, y: 130 }
    ]);
    expect(anchored([0, 0, 80, 60], "exitX=0.5;exitY=1", [200, 100, 80, 60], "entryX=0.5;entryY=1").points).toEqual([
      { x: 40, y: 60 },
      { x: 40, y: 180 },
      { x: 240, y: 180 },
      { x: 240, y: 160 }
    ]);
  });

  it("reads boxes with their properties and group offsets; the layer adds none", async () => {
    const { page } = await live("plain.drawio");
    expect(page.name).toBe("Live setup");
    expect(page.boxes.map((b) => [b.id, b.x, b.y, b.width, b.height])).toEqual([
      ["A", 110, 120, 80, 60],
      ["N", 255, 115, 20, 20],
      ["B", 400, 110, 80, 60],
      ["C", 100, 300, 60, 40],
      ["D", 300, 400, 60, 40],
      ["P", 500, 300, 60, 40],
      ["Q", 520, 420, 60, 40],
      ["R", 600, 300, 60, 40],
      ["S", 700, 420, 60, 40]
    ]);
    expect(page.boxes[0]).toMatchObject({ code: "ppex:boilercornish-north", machine: "boiler" });
    expect(page.boxes.find((b) => b.id === "C")!.code).toBeUndefined();
    expect(page.layers).toEqual([{ id: "R-1" }]);
    expect(page.counts).toEqual({ vertices: 13, edges: 9 });
  });

  it("breaks html labels at div and br and drops other markup", async () => {
    const { page } = await live("plain.drawio");
    expect(page.boxes[0]!.lines).toEqual(["Boiler", "(Cornish)", "x"]);
    expect(page.boxes.find((b) => b.id === "C")!.lines).toEqual(["Pond", "pit", "west"]);
  });

  // Fails if a blank line typed in draw.io reads as two empty lines, or as none.
  it("reads <div><br></div> as one blank line", () => {
    expect(labelled("a&lt;div&gt;&lt;br&gt;&lt;/div&gt;&lt;div&gt;b&lt;/div&gt;")).toEqual(["a", "", "b"]);
    expect(labelled("a&lt;br&gt;&lt;br&gt;b")).toEqual(["a", "", "b"]);
  });

  // Fails if a raw newline in an html label collapses to a space; mxGraph draws it as a break.
  it("breaks an html label at a raw newline", () => {
    expect(labelled("one&#xa;two")).toEqual(["one", "two"]);
  });

  // Fails if a one-ended edge runs inside its own box, or an anchored one leaves its side's normal.
  it("closes an edge with one end missing in a stub outside the known box or anchor", () => {
    expect(oneEnded('target="B"')).toEqual([
      { x: 80, y: 70 },
      { x: 100, y: 70 }
    ]);
    expect(oneEnded('source="B"')).toEqual([
      { x: 180, y: 70 },
      { x: 200, y: 70 }
    ]);
    expect(oneEnded('source="B"', "exitX=0.5;exitY=0;")).toEqual([
      { x: 140, y: 50 },
      { x: 140, y: 30 }
    ]);
  });

  it("rejects an empty page, a page with no root and text that is not one XML element", () => {
    expect(() => readDrawio('<mxfile><diagram name="P"></diagram></mxfile>')).toThrow(/is empty/);
    expect(() => readDrawio('<mxfile><diagram name="P"><mxGraphModel></mxGraphModel></diagram></mxfile>')).toThrow(/has no root/);
    expect(() => readDrawio("<mxfile/><mxfile/>")).toThrow(/no single root/);
  });

  it("reads a compressed page to the same result as the plain one", async () => {
    const plain = await live("plain.drawio");
    const packed = await live("compressed.drawio");
    expect(packed.page).toEqual(plain.page);
    expect(packed.warnings).toEqual(plain.warnings);
  });

  it("reads text cells with font and alignment, binding only those holding a digit", async () => {
    const { page } = await live("plain.drawio");
    const [t1, t2] = page.texts;
    expect(t1).toMatchObject({
      lines: ["Steam 2-4 atm"],
      fontSize: 14,
      bold: true,
      italic: true,
      color: "#FF0000",
      align: "left",
      verticalAlign: "top",
      binding: { kind: "run", id: "steam", show: ["engage", "break"] }
    });
    expect(t2!.binding).toBeUndefined();
    expect(t2).toMatchObject({ fontSize: 12, bold: false, align: "center", verticalAlign: "middle" });
  });

  it("groups edges by run and sends run=- and unbound edges to decorative", async () => {
    const { page } = await live("plain.drawio");
    expect(page.runs.map((r) => [r.kind, r.id, r.medium, r.edges.map((e) => e.id)])).toEqual([
      ["run", "steam", "steam", ["E1"]],
      ["run", "exhaust", "exhaust", ["E2"]],
      ["run", "feed", "water", ["E4"]],
      ["run", "pond", "water", ["E5"]],
      ["run", "intake", "water", ["E7"]],
      ["run", "drain", "water", ["E8"]],
      ["run", "sluice", "water", ["E9"]]
    ]);
    expect(page.decorative.map((e) => e.id)).toEqual(["E3", "E6"]);
  });

  it("runs two floating ends straight across the boxes' overlap and warns naming the cell", async () => {
    const { page, warnings } = await live("plain.drawio");
    const e1 = edge(page, "E1");
    expect(e1.points).toEqual([
      { x: 190, y: 145 },
      { x: 400, y: 145 }
    ]);
    expect(e1).toMatchObject({ source: "A", target: "B", startArrow: false, endArrow: true, dashed: false });
    expect(warnings.some((w) => w.includes("cell E1") && w.includes("Live setup"))).toBe(true);
  });

  it("runs two floating ends with no overlap as a Z through the midpoint", async () => {
    const { page, warnings } = await live("plain.drawio");
    expect(edge(page, "E5").points).toEqual([
      { x: 160, y: 320 },
      { x: 230, y: 320 },
      { x: 230, y: 420 },
      { x: 300, y: 420 }
    ]);
    expect(warnings.some((w) => w.includes("cell E5"))).toBe(true);
  });

  it("infers vertical runs the same way: straight across the overlap, else a Z", async () => {
    const { page } = await live("plain.drawio");
    expect(edge(page, "E8").points).toEqual([
      { x: 540, y: 340 },
      { x: 540, y: 420 }
    ]);
    expect(edge(page, "E9").points).toEqual([
      { x: 630, y: 340 },
      { x: 630, y: 380 },
      { x: 730, y: 380 },
      { x: 730, y: 420 }
    ]);
  });

  it("leaves a floating end by the side facing the first waypoint and keeps the dangling end's point", async () => {
    const { page, warnings } = await live("plain.drawio");
    const e2 = edge(page, "E2");
    expect(e2.points).toEqual([
      { x: 450, y: 170 },
      { x: 450, y: 300 },
      { x: 600, y: 300 },
      { x: 600, y: 350 }
    ]);
    expect(e2).toMatchObject({ startArrow: true, endArrow: false, dashed: true });
    expect(e2.target).toBeUndefined();
    expect(warnings.some((w) => w.includes("cell E2"))).toBe(false);
  });

  it("leaves a floating end at the waypoint's height when it falls within the side", async () => {
    const { page } = await live("plain.drawio");
    expect(edge(page, "E7").points).toEqual([
      { x: 480, y: 125 },
      { x: 600, y: 125 },
      { x: 600, y: 20 }
    ]);
  });

  it("ignores a stale terminal point on an end attached to a box", async () => {
    const { page } = await live("plain.drawio");
    expect(edge(page, "E1").points.every((p) => p.x < 900)).toBe(true);
  });

  it("starts an anchored end at the anchor and goes out along the side's normal first", async () => {
    const { page, warnings } = await live("plain.drawio");
    expect(edge(page, "E4").points).toEqual([
      { x: 190, y: 150 },
      { x: 300, y: 150 },
      { x: 300, y: 50 }
    ]);
    expect(warnings.some((w) => w.includes("cell E4"))).toBe(false);
  });

  it("keeps a dangling edge between its two terminal points", async () => {
    const { page } = await live("plain.drawio");
    expect(edge(page, "E3")).toMatchObject({
      points: [
        { x: 50, y: 400 },
        { x: 200, y: 400 }
      ],
      endArrow: false
    });
  });

  it("places an edge label at its relative position on the route, offset perpendicular", async () => {
    const { page } = await live("plain.drawio");
    expect(edge(page, "E2").label).toEqual({ lines: ["vent"], at: { x: 485, y: 290 } });
    expect(edge(page, "E1").label).toBeUndefined();
  });

  it("warns and closes an edge with no start on the nearest known point", async () => {
    const { page, warnings } = await live("plain.drawio");
    expect(warnings.some((w) => w.includes("cell E6") && w.includes("no start"))).toBe(true);
    expect(edge(page, "E6").points.length).toBeGreaterThan(1);
  });

  it("rejects a file that is not an mxfile", () => {
    expect(() => readDrawio("<svg/>")).toThrow(/mxfile/);
  });
});

describe.skipIf(!existsSync(steelmaking))("steelmaking.drawio", () => {
  it("reads every page of the drawing, plain, with Page-2 and Page-3 at their cell counts", async () => {
    const warnings: string[] = [];
    const { pages } = readDrawio(await readFile(steelmaking, "utf8"), warnings);
    const byName = new Map(pages.map((p) => [p.name, p]));
    expect(pages.map((p) => p.name)).toEqual(["Page-1", "Page-2", "Page-3", "Page-4", "Page-5", "Starter steam power setup"]);
    expect(byName.get("Page-2")!.counts).toEqual({ vertices: 78, edges: 37 });
    expect(byName.get("Page-3")!.counts).toEqual({ vertices: 99, edges: 54 });
    for (const page of pages) {
      expect(page.layers).toHaveLength(1);
      const edges = [...page.runs.flatMap((r) => r.edges), ...page.decorative];
      expect(edges.length).toBeGreaterThan(0);
      for (const e of edges) expect(e.points.length).toBeGreaterThanOrEqual(2);
    }
    expect(byName.get("Page-3")!.layers[0]!.id).toBe("N3N-RfWJmq3yOfmEteNa-1");
  });
});
