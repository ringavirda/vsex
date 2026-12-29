import { describe, expect, it } from "vitest";
import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { readFigure } from "../src/plant/figure.js";
import type { PlantPage } from "../src/plant/model.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const pilot = JSON.parse(readFileSync(path.join(here, "fixtures/figure/casting-plant-blast.json"), "utf8")) as unknown as Obj;

interface Run {
  routes: Record<string, unknown>[];
  [key: string]: unknown;
}
interface Cell {
  at: number[];
  size: number[];
  [key: string]: unknown;
}
interface Obj {
  figure: { cells: Cell[]; runs: Run[]; pace: Record<string, number>; frame?: number; [key: string]: unknown };
  record: { runs: Record<string, unknown>; machines: Record<string, unknown> };
  [key: string]: unknown;
}

function read(change: (setup: Obj) => void = () => {}): { page: PlantPage | null; errors: string[] } {
  const setup = structuredClone(pilot);
  change(setup);
  const errors: string[] = [];
  return { page: readFigure(setup, errors), errors };
}

function refused(change: (setup: Obj) => void, text: string): void {
  const { page, errors } = read(change);
  expect(page).toBeNull();
  expect(errors.some((e) => e.includes(text))).toBe(true);
}

const corners = (page: PlantPage, id: string): [number, number][] => {
  const edge = [...page.runs.flatMap((r) => r.edges), ...page.decorative].find((e) => e.id === id)!;
  return edge.points.map((p) => [p.x / 20, p.y / 20]);
};

describe("readFigure, the pilot", () => {
  const { page, errors } = read();

  it("reads without error into 6 boxes and 4 runs", () => {
    expect(errors).toEqual([]);
    expect(page!.name).toBe("Blast half of the casting plant");
    expect(page!.boxes).toHaveLength(6);
    expect(page!.runs.map((r) => `${r.kind}:${r.id}:${r.medium}`)).toEqual([
      "run:blast:air",
      "run:iron-run:molten-pigiron",
      "run:slag-run:molten-slag",
      "machine:blower-a:mechanical"
    ]);
    expect(page!.counts).toEqual({ vertices: 6, edges: 7 });
  });

  it("routes to the corners of the design table", () => {
    expect(corners(page!, "blast#0")).toEqual([[6, 35], [2, 35], [2, 25], [10, 25], [10, 20], [16, 20]]);
    expect(corners(page!, "blast#1")).toEqual([[6, 28], [2, 28]]);
    expect(corners(page!, "blast#2")).toEqual([[10, 25], [31, 25], [31, 20], [26, 20]]);
    expect(corners(page!, "iron-run#0")).toEqual([[26, 21], [34, 21], [34, 4]]);
    expect(corners(page!, "slag-run#0")).toEqual([[16, 21], [8, 21], [8, 4]]);
    expect(corners(page!, "blower-a#0")).toEqual([[8, 40], [8, 37]]);
    expect(corners(page!, "blower-a#1")).toEqual([[8, 33], [8, 30]]);
  });

  it("places cells in px with the code from the file", () => {
    const furnace = page!.boxes.find((b) => b.id === "furnace")!;
    expect(furnace).toMatchObject({ x: 320, y: 160, width: 200, height: 320, code: "iiex:furnace-blastcore-tier1-n", machine: "furnace", page: "structures/blastcore", structure: "blastcore", line: ["state", "temp"], lines: [] });
    expect(page!.boxes.find((b) => b.id === "wheel")).toMatchObject({ lines: ["Waterwheel"], line: [], code: "game:waterwheel-3m-south" });
  });

  it("marks the shaft run mechanical without an arrowhead and carries its series and pace", () => {
    const shaft = page!.runs[3]!;
    expect(shaft.series).toBe("speed");
    expect(shaft.edges.every((e) => !e.endArrow)).toBe(true);
    expect(page!.runs[0]!.edges.every((e) => e.endArrow)).toBe(true);
    expect(page!.pace).toEqual({ "l/s": 0.3, "u/s": 0.25, "rad/s": 20 });
  });

  it("places a port at the point its side and offset name, with the code of its machine", () => {
    const ports = page!.boxes.find((b) => b.id === "furnace")!.ports!;
    expect(ports.map((p) => [p.id, p.side, p.x / 20, p.y / 20])).toEqual([
      ["tuyere-s", "w", 16, 20],
      ["tuyere-n", "e", 26, 20],
      ["slag-tap", "w", 16, 21],
      ["iron-tap", "e", 26, 21]
    ]);
    expect(ports[3]).toMatchObject({ machine: "iron-tap", code: "iiex:furnace-irontap-w", run: "iron-run", line: ["state"], inset: 0.255, under: true });
  });

  it("reads the figure's scale and frame", () => {
    expect(page!.scale).toBe(20);
    expect(page!.frame).toBe(60);
  });

  it("binds a text that holds a number", () => {
    const { page: texted } = read((s) => {
      s.figure.texts = [{ at: [28, 10], size: [9, 2], text: "Main holds ~2.2 atm", run: "blast", show: ["pressure"] }];
    });
    expect(texted!.texts[0]!.binding).toEqual({ kind: "run", id: "blast", show: ["pressure"] });
    expect(texted!.texts[0]!.lines).toEqual(["Main holds ~2.2 atm"]);
  });
});

describe("readFigure, routing", () => {
  it("bends a port-to-port route with parallel normals at the floored middle of the span", () => {
    const { page } = read((s) => {
      s.figure.runs[1]!.routes[0] = { from: "furnace.iron-tap", to: "iron-bed.w" };
    });
    expect(corners(page!, "iron-run#0")).toEqual([[26, 21], [28, 21], [28, 2], [30, 2]]);
  });

  it("goes horizontal first between two points", () => {
    const { page, errors } = read((s) => {
      s.figure.runs[0]!.routes.push({ from: [10, 22], to: [2, 30] });
    });
    expect(errors).toEqual([]);
    expect(corners(page!, "blast#3")).toEqual([[10, 22], [2, 22], [2, 30]]);
  });

  it("accepts a tee end that lies on an earlier route and a crossing of two runs at a point", () => {
    expect(read().errors).toEqual([]);
  });
});

describe("readFigure, a port's placing", () => {
  const port = { id: "p", at: "e1", label: "P", run: "blast" };

  // Fails if inset or under are dropped on the way to the page.
  it("keeps inset and under on the page", () => {
    const { page, errors } = read((s) => { s.figure.cells[0]!.ports = [{ ...port, inset: 0.25, under: true }]; });
    expect(errors).toEqual([]);
    expect(page!.boxes[0]!.ports![0]).toMatchObject({ inset: 0.25, under: true });
  });
  // Fails if the lower bound is opened to 0.
  it("refuses an inset of 0", () => refused((s) => { s.figure.cells[0]!.ports = [{ ...port, inset: 0 }]; }, "inset must be"));
  // Fails if the upper bound is opened to 1.
  it("refuses an inset of 1", () => refused((s) => { s.figure.cells[0]!.ports = [{ ...port, inset: 1 }]; }, "inset must be"));
  // Fails if under accepts anything but a boolean.
  it("refuses an under that is not a boolean", () => refused((s) => { s.figure.cells[0]!.ports = [{ ...port, under: "yes" }]; }, "under must be"));
});

describe("readFigure, a cell's ports", () => {
  const furnacePorts = (s: Obj): Record<string, unknown>[] => s.figure.cells[3]!.ports as Record<string, unknown>[];

  // Fails if a port's machine is not looked up in the file's id space.
  it("refuses a port machine outside the id space", () =>
    refused((s) => { furnacePorts(s)[3]!.machine = "iron-tapx"; }, 'machine "iron-tapx" is not in the file\'s id space'));
  // Fails if a port's run is not looked up in record.runs.
  it("refuses a port run the recording lacks", () =>
    refused((s) => { furnacePorts(s)[0]!.run = "blasts"; }, 'run "blasts" is not in record.runs'));
  // Fails if a port's side is not matched against the sides n e s w.
  it("refuses a malformed at", () => refused((s) => { furnacePorts(s)[0]!.at = "x12"; }, "at must be a side"));
  // Fails if a port's offset is not held to its side's length.
  it("refuses an at beyond the side", () => refused((s) => { furnacePorts(s)[0]!.at = "w17"; }, "beyond the side's length 16"));
});

describe("readFigure, the file's refusals", () => {
  it("refuses a setup with no figure", () => refused((s) => { (s as Record<string, unknown>)["figure"] = undefined; }, "no figure"));
  it("refuses an unknown key", () => refused((s) => { s.figure.runs[0]!.vias = []; }, 'unknown key "vias"'));
  it("refuses a cell id outside the id space", () => refused((s) => { s.figure.cells[1]!.id = "blower-c"; }, "not in the file's id space"));
  it("refuses a cell id declared with no code", () =>
    refused((s) => {
      s.record.machines["bare"] = {};
      s.figure.cells[1]!.id = "bare";
    }, "declares no code"));
  it("refuses a duplicate cell id", () => refused((s) => { s.figure.cells[2]!.id = "blower-a"; s.figure.cells[2]!.at = [20, 20]; }, "duplicate id"));
  it("refuses a cell at a fractional position", () => refused((s) => { s.figure.cells[0]!.at = [6.5, 32]; }, "at must be"));
  it("refuses an odd size", () => refused((s) => { s.figure.cells[0]!.size = [5, 6]; }, "even whole"));
  it("refuses two overlapping cells", () => refused((s) => { s.figure.cells[2]!.at = [6, 30]; }, "overlaps"));
  // Fails if a name after the cell that is no port of a cell with ports reads as a side.
  it("refuses a route end naming no port of the cell", () =>
    refused((s) => { s.figure.runs[1]!.routes[0]!.from = "furnace.nozzle"; }, 'names no port of cell "furnace"'));
  it("refuses a port naming no cell", () => refused((s) => { s.figure.runs[1]!.routes[0]!.from = "ghost.e"; }, "names no cell"));
  it("refuses a malformed port", () => refused((s) => { s.figure.runs[1]!.routes[0]!.from = "iron-bed.x"; }, "is not a port"));
  it("refuses an offset beyond the side", () => refused((s) => { s.figure.runs[0]!.routes[0]!.to = "furnace.s17"; }, "beyond the side"));
  it("refuses a route crossing a cell", () =>
    refused((s) => { s.figure.runs[1]!.routes[0] = { from: "furnace.iron-tap", to: "iron-bed.s", via: [[32, 21], [32, 2], [40, 2]] }; }, 'runs into cell "iron-bed"'));
  it("refuses a route running along a cell's edge", () =>
    refused((s) => { s.figure.runs[1]!.routes[0] = { from: "furnace.iron-tap", to: "iron-bed.s", via: [[34, 21], [34, 2], [38, 2]] }; }, "runs into cell"));
  it("refuses a tee end on no earlier route", () => refused((s) => { s.figure.runs[0]!.routes[1]!.to = [3, 28]; }, "on no earlier route"));
  it("refuses two runs sharing a segment", () =>
    refused((s) => { s.figure.runs.push({ decorative: true, routes: [{ from: "furnace.iron-tap", to: "iron-bed.s" }] }); }, "share a segment"));
  it("refuses a run absent from record.runs", () => refused((s) => { delete s.record.runs["slag-run"]; }, "not in record.runs"));
  it("refuses a machine run absent from record.machines", () => refused((s) => { s.figure.runs[3]!.machine = "ghost"; }, "not in record.machines"));
  it("refuses a run that sets both run and machine", () => refused((s) => { s.figure.runs[1]!.machine = "wheel"; }, "both run and machine"));
  it("refuses a run that sets neither", () => refused((s) => { delete s.figure.runs[1]!.run; }, "neither run nor machine"));
  it("refuses a machine run with no series", () => refused((s) => { delete s.figure.runs[3]!.series; }, "needs a series"));
  it("refuses a medium off the list", () => refused((s) => { s.figure.runs[1]!.medium = "molten-pig"; }, "molten-pig"));
  it("refuses a missing medium", () => refused((s) => { delete s.figure.runs[1]!.medium; }, "medium undefined"));
  it("refuses a pace not above 0", () => refused((s) => { s.figure.pace["u/s"] = 0; }, 'pace "u/s"'));
  it("refuses a frame outside the recording", () => refused((s) => { s.figure.frame = 471; }, "outside the recording"));
  it("refuses a fractional frame", () => refused((s) => { s.figure.frame = 100.5; }, "whole second"));

  it("reads a frame inside the recording", () => {
    expect(read((s) => { s.figure.frame = 100; }).page!.frame).toBe(100);
  });
});
