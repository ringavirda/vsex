import { beforeAll, describe, expect, it } from "vitest";
import { checkPlant, drawnNumbers, numberMatches, type PlantResolver } from "../src/plant/check.js";
import {
  fixtureResolver,
  pageOf,
  readDrawingText,
  readRecordingText,
  recordingOf,
  swap
} from "./plant-fixture.js";

let drawing: string;
let recording: string;
let resolve: PlantResolver;

beforeAll(async () => {
  drawing = await readDrawingText();
  recording = await readRecordingText();
  resolve = await fixtureResolver();
});

function run(draw: string = drawing, record: string = recording) {
  return checkPlant(pageOf(draw), recordingOf(record), resolve);
}

describe("drawnNumbers", () => {
  // Fails if a range is read as one number.
  it("reads a range as two numbers sharing the unit", () => {
    expect(drawnNumbers("2-4atm")).toEqual([
      { value: 2, decimals: 0, approximate: false, unit: "atm" },
      { value: 4, decimals: 0, approximate: false, unit: "atm" }
    ]);
  });

  // Fails if the tilde is ignored or the decimals are counted wrong.
  it("reads a tilde as approximate and counts the written decimals", () => {
    expect(drawnNumbers("~0.50 l/s of water, 3 L")).toEqual([
      { value: 0.5, decimals: 2, approximate: true, unit: "l/s" },
      { value: 3, decimals: 0, approximate: false, unit: "L" }
    ]);
  });

  // Fails if a unit letter that starts a word ("Cornish", "lines") is read as a unit.
  it("takes a unit only when no letter follows it", () => {
    expect(drawnNumbers("2 Cornish, 3 lines")).toEqual([
      { value: 2, decimals: 0, approximate: false },
      { value: 3, decimals: 0, approximate: false }
    ]);
  });
});

describe("drawnNumbers units and signs", () => {
  // Fails if the degree sign between a number and its unit hides the unit.
  it("reads a unit written after a degree sign", () => {
    expect(drawnNumbers("1550 \u00b0C")).toEqual([{ value: 1550, decimals: 0, approximate: false, unit: "C" }]);
    expect(drawnNumbers("1550\u00b0C")).toEqual([{ value: 1550, decimals: 0, approximate: false, unit: "C" }]);
  });

  // Fails if a leading minus is dropped, or a hyphen after a word is read as one.
  it("reads a leading minus as part of the number and a hyphen after a word as none", () => {
    expect(drawnNumbers("-5 C")).toEqual([{ value: -5, decimals: 0, approximate: false, unit: "C" }]);
    expect(drawnNumbers("Pipe-5")).toEqual([{ value: 5, decimals: 0, approximate: false }]);
  });

  // Fails if "l/sec" is read as the unit "l" or kept as written.
  it("reads l/sec as l/s", () => {
    expect(drawnNumbers("2l/sec")).toEqual([{ value: 2, decimals: 0, approximate: false, unit: "l/s" }]);
  });

  // Fails if the first number of a range is left without the range's unit.
  it("gives the first number of a range the range's unit", () => {
    expect(drawnNumbers("2-4atm")[0]).toEqual({ value: 2, decimals: 0, approximate: false, unit: "atm" });
  });
});

describe("numberMatches", () => {
  const plain = (value: number, decimals: number) => ({ value, decimals, approximate: false });

  // Fails if the tolerance is a whole unit, or the 1e-9 slack is dropped: 0.155 - 0.15 is
  // a hair over 0.005 in floating point and a value exactly half a unit off must still match.
  it("accepts half a unit of the last written digit and no more", () => {
    expect(numberMatches(plain(32, 0), 32.5)).toBe(true);
    expect(numberMatches(plain(0.15, 2), 0.155)).toBe(true);
    expect(numberMatches(plain(32, 0), 32.6)).toBe(false);
    expect(numberMatches(plain(0.75, 2), 0.754)).toBe(true);
    expect(numberMatches(plain(0.75, 2), 0.7)).toBe(false);
  });

  // Fails if an approximate number keeps the half-unit tolerance.
  it("accepts an approximate number within 10% of itself", () => {
    expect(numberMatches({ value: 20, decimals: 0, approximate: true }, 21.5)).toBe(true);
    expect(numberMatches({ value: 20, decimals: 0, approximate: true }, 22.5)).toBe(false);
  });
});

describe("checkPlant", () => {
  // Fails if any check misfires on the fixture drawing, which agrees with its recording.
  it("passes the fixture drawing with no error and no warning", () => {
    const result = run();
    expect(result.errors).toEqual([]);
    expect(result.warnings).toEqual([]);
  });

  // Fails if a game: code is looked up in a mod's families, or a linked box loses its route.
  it("links an owned code to its page and leaves a game: box unlinked, without error or warning", () => {
    const result = run();
    expect(result.links["boiler"]).toEqual({ route: "/current/ppex/boilercornish/", title: "Cornish Boiler" });
    expect(result.links["engine"]?.title).toBe("Watt Engine");
    expect(result.links["chimney"]).toBeUndefined();
  });

  // Fails if a hidden family is linked, or warns more or less than once.
  it("renders a hidden family's box unlinked with one warning", () => {
    const result = run(
      swap(drawing, "ppex:enginewatt-north", "ppex:valvehidden-north"),
      swap(recording, "ppex:enginewatt-north", "ppex:valvehidden-north")
    );
    expect(result.errors).toEqual([]);
    expect(result.warnings).toHaveLength(1);
    expect(result.warnings[0]).toContain("hidden family");
    expect(result.links["engine"]).toBeUndefined();
  });

  // Fails if a box with no code passes.
  it("errors on a box without a code", () => {
    const result = run(swap(drawing, ' code="ppex:enginewatt-north"', ""));
    expect(result.errors).toEqual(["box engine has no code"]);
  });

  // Fails if a box with no machine passes.
  it("errors on a box without a machine", () => {
    const result = run(swap(drawing, ' machine="chimney" id="chimney"', ' id="chimney"'));
    expect(result.errors).toEqual(["box chimney has no machine"]);
  });

  // Fails if a code of an owned domain that no family matches is let through.
  it("errors on a code of an owned domain matching no family", () => {
    const result = run(
      swap(drawing, "ppex:enginewatt-north", "ppex:enginefoo-north"),
      swap(recording, "ppex:enginewatt-north", "ppex:enginefoo-north")
    );
    expect(result.errors).toEqual(["box engine: code ppex:enginefoo-north matches no family of its mod"]);
  });

  // Fails if the box code is not compared with the recorded machine's.
  it("errors on a code differing from the recorded machine's", () => {
    const result = run(drawing, swap(recording, '"code": "ppex:enginewatt-north"', '"code": "ppex:boilercornish-north"'));
    expect(result.errors).toEqual([
      "box engine: code ppex:enginewatt-north differs from recorded engine ppex:boilercornish-north"
    ]);
  });

  // Fails if a box's machine is not looked up in the recording.
  it("errors on a box machine the recording lacks", () => {
    const result = run(swap(drawing, 'machine="engine" id="engine"', 'machine="engines" id="engine"'));
    expect(result.errors).toEqual(["box engine: machine engines is not recorded"]);
  });

  // Fails if an edge's run is not looked up in the recording.
  it("errors on an edge run the recording lacks", () => {
    const result = run(swap(drawing, 'run="feed" medium="water"', 'run="feeder" medium="water"'));
    expect(result.errors).toEqual(["run feeder is not recorded"]);
  });

  // Fails if a vent edge's machine is not looked up in the recording.
  it("errors on an edge machine the recording lacks", () => {
    const result = run(swap(drawing, 'machine="boiler" medium="steam"', 'machine="boilers" medium="steam"'));
    expect(result.errors).toEqual(["machine boilers is not recorded"]);
  });

  // Fails if a text cell's bound run is not looked up in the recording.
  it("errors on a text binding the recording lacks", () => {
    const result = run(swap(drawing, 'run="steam" show="pressure"', 'run="steams" show="pressure"'));
    expect(result.errors).toEqual(["text t-approx: run steams is not recorded"]);
  });

  // Fails if an edge with neither run nor machine is taken for a decorative one.
  it("errors on an edge without a run or machine, and spares run=\"-\"", () => {
    const result = run(swap(drawing, 'run="-" id="e-line"', 'id="e-line"'));
    expect(result.errors).toEqual(["edge e-line names no run or machine"]);
  });

  // Fails if an edge without a medium passes.
  it("errors on an edge without a medium", () => {
    const result = run(swap(drawing, 'run="steam" medium="steam"', 'run="steam"'));
    expect(result.errors).toEqual(["edge e-steam of run steam names no medium"]);
  });

  // Fails if the medium is not compared with the run's steady medium.
  it("errors on a medium differing from the run's", () => {
    const result = run(swap(drawing, 'run="feed" medium="water"', 'run="feed" medium="air"'));
    expect(result.errors).toEqual(["edge e-feed: medium air differs from run feed Water"]);
  });

  // Fails if a changed number on the drawing is not compared with the steady value.
  it("errors on a number that disagrees with the recording", () => {
    const result = run(swap(drawing, "32l/s steam out", "33l/s steam out"));
    expect(result.errors).toEqual(['text t-flow: "33" does not match steam flow 32']);
  });

  // Fails if a constant of the recording is not read, or the second of a range is not checked.
  it("errors on a drawn range and an efficiency that disagree with the recorded constants", () => {
    expect(run(swap(drawing, 'label="2-4atm"', 'label="2-5atm"')).errors).toEqual([
      'text t-range: "5" does not match engine break 4'
    ]);
    expect(run(swap(drawing, "* 0.75", "* 0.6")).errors).toEqual([
      'text t-eff: "0.6" does not match engine efficiency 0.75'
    ]);
  });

  // Fails if a text cell holding a number but no binding passes.
  it("errors on a number in a cell bound to nothing", () => {
    const result = run(swap(drawing, 'run="steam" show="flow"', 'show="flow"'));
    expect(result.errors).toEqual(['text t-flow: "32" is bound to no recorded value']);
  });

  // Fails if a number past the end of its show list passes.
  it("errors on a number with no show name", () => {
    const result = run(swap(drawing, 'show="engage,break"', 'show="engage"'));
    expect(result.errors).toEqual(['text t-range: "4" is bound to no recorded value']);
  });

  // Fails if a show name the recording lacks is skipped.
  it("errors on a show name the recording does not hold", () => {
    const result = run(swap(drawing, 'show="flow"', 'show="flux"'));
    expect(result.errors).toEqual(['text t-flow: "32" names "flux", which steam records no number of']);
  });

  // Fails if the numbers in a box's label are left unchecked.
  it("errors on a number in a box label", () => {
    const result = run(swap(drawing, 'label="Boiler"', 'label="Boiler 99 atm"'));
    expect(result.errors).toEqual(['box boiler: "99" is bound to no recorded value']);
  });

  // Fails if the numbers in an edge's label are left unchecked.
  it("errors on a number in an edge label", () => {
    const result = run(swap(drawing, '<UserObject label="" run="steam" medium="steam" id="e-steam">', '<UserObject label="99l/s steam" run="steam" medium="steam" id="e-steam">'));
    expect(result.errors).toEqual(['edge e-steam: "99" is bound to no recorded value']);
  });

  // Fails if a unit differing from the recorded one is let through.
  it("errors on a unit differing from the recorded one", () => {
    const result = run(swap(drawing, "32l/s steam out", "32atm steam out"));
    expect(result.errors).toEqual(["text t-flow: \"32\" is in atm, steam flow is in l/s"]);
  });

  // Fails if the unit comparison is case-sensitive.
  it("reads a unit case-insensitively", () => {
    expect(run(swap(drawing, "32l/s steam out", "32L/S steam out")).errors).toEqual([]);
  });

  // Fails if a run's series is not looked up in the recording.
  it("errors on a run series the recording lacks", () => {
    const page = pageOf(drawing);
    page.runs.find((r) => r.id === "feed")!.series = "speed";
    expect(checkPlant(page, recordingOf(recording), resolve).errors).toEqual(["run feed: series speed is not recorded"]);
  });

  // Fails if a run with no series is checked as though it named one.
  it("leaves a drawn run with no series clean", () => {
    expect(run().errors).toEqual([]);
  });

  // Fails if a cell's line names are not looked up in the machine's series.
  it("errors on a cell line the machine does not record", () => {
    const page = pageOf(drawing);
    page.boxes.find((b) => b.id === "engine")!.line = ["speed"];
    expect(checkPlant(page, recordingOf(recording), resolve).errors).toEqual(["box engine: line speed is not a series of engine"]);
  });

  // Fails if a pace key is not compared with the units of the drawn runs.
  it("errors on a pace key that is the unit of no drawn run", () => {
    const page = pageOf(drawing);
    page.pace = { "l/s": 2, "u/s": 3 };
    expect(checkPlant(page, recordingOf(recording), resolve).errors).toEqual(["pace u/s is the unit of no drawn run's series"]);
  });
});

describe("checkPlant, a box's ports", () => {
  const withPort = (extra: Record<string, unknown> = {}) => {
    const page = pageOf(drawing);
    page.boxes.find((b) => b.id === "engine")!.ports = [
      { id: "p", side: "e", x: 0, y: 0, label: "P", machine: "engine", line: ["state"], run: "feed", series: "flow", ...extra }
    ];
    return checkPlant(page, recordingOf(recording), resolve).errors;
  };

  // Fails if a port's machine, run, line or series is checked against nothing.
  it("passes a port naming recorded things", () => {
    expect(withPort()).toEqual([]);
  });

  // Fails if a port's machine is not looked up in the recording.
  it("errors on a port machine the recording lacks", () => {
    expect(withPort({ machine: "engines" })).toEqual(["box engine: port p: machine engines is not recorded"]);
  });

  // Fails if a port's line is not looked up in its machine's series.
  it("errors on a port line the machine does not record", () => {
    expect(withPort({ line: ["speed"] })).toEqual(["box engine: port p: line speed is not a series of engine"]);
  });

  // Fails if a port's run is not looked up in the recording.
  it("errors on a port run the recording lacks", () => {
    expect(withPort({ run: "feeds" })).toEqual(["box engine: port p: run feeds is not recorded"]);
  });

  // Fails if a port's series is not looked up in its run's series.
  it("errors on a port series the run does not record", () => {
    expect(withPort({ series: "speed" })).toEqual(["box engine: port p: series speed is not recorded on run feed"]);
  });

  // Fails if a port with no series is checked against anything but the run's flow.
  it("reads a port's missing series as flow", () => {
    expect(withPort({ series: undefined })).toEqual([]);
  });
});
