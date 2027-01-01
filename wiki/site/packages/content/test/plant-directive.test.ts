import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build, main } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";
import { renderMarkdown } from "../src/markdown.js";
import { defaultPlantOptions, exportName, recordedValue, type PlantData, type PlantOptions } from "../src/plant/directive.js";
import type { PlantPicture, PlantRecording } from "../src/plant/model.js";
import {
  drawioFile,
  fixtureResolver,
  plantWorkspace,
  readDrawingText,
  readRecordingText,
  recordingsDir,
  swap
} from "./plant-fixture.js";

const stub = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "fixtures/stub-exlib-shapes.mjs");
const savedInstall = process.env["VINTAGE_STORY"];

const figureDir = path.join(path.dirname(fileURLToPath(import.meta.url)), "fixtures/figure");
const SETUP = '::plant{setup="casting-plant-blast"}';

const CORE: PlantPicture = { src: "/renders/abc/blastcore.png", width: 120, height: 240, block: 12 };

const DIRECTIVE = '::plant{page="Starter setup" recording="starter"}';

let temp: string;
let options: PlantOptions;

beforeAll(async () => {
  temp = await mkdtemp(path.join(os.tmpdir(), "exwiki-plant-"));
  options = {
    ...defaultPlantOptions([]),
    plants: { drawio: drawioFile, setups: null, recordings: recordingsDir },
    publicDir: path.join(temp, "plants"),
    resolve: await fixtureResolver()
  };
});

afterAll(async () => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  await rm(temp, { recursive: true, force: true });
});

function fresh(overrides: Partial<PlantOptions> = {}): PlantOptions {
  return { ...options, errors: [], warnings: [], reads: new Map(), ...overrides };
}

function render(source: string, plant: PlantOptions) {
  return renderMarkdown(source, { section: "current", key: "ppex", validSlugs: new Set(), warnings: [], selfTitle: "Setup" }, undefined, plant);
}

describe("exportName", () => {
  // Fails if runs of other characters stay or the ends keep a dash.
  it("lowercases the name and joins its words with dashes", () => {
    expect(exportName("Starter steam power setup")).toBe("starter-steam-power-setup");
    expect(exportName(" Page (2) ")).toBe("page-2");
  });
});

describe("::plant", () => {
  // Fails if the directive is left as text, the figure loses its data path, export, drawn width or frame, or the caption its source line and exports.
  it("becomes a figure naming its data, its export, the recording's versions and the exports", async () => {
    const plant = fresh();
    const { html } = await render(`Before\n\n${DIRECTIVE}\n\nAfter\n`, plant);
    expect(plant.errors).toEqual([]);
    const figure = /<figure class="plant" style="--plant-width:([0-9.]+)" data-plant="(\/plants\/[0-9a-f]{12}\/starter-setup\.json)" data-export="starter-setup">(.*)<\/figure>/s.exec(html);
    expect(figure).not.toBeNull();
    expect(figure![2]).toMatch(/^\/plants\//);
    const viewBox = /viewBox="\S+ \S+ (\S+) \S+"/.exec(figure![3]!)![1];
    expect(figure![1]).toBe(viewBox);
    expect(figure![3]).toMatch(/^<div class="plant-frame"><div class="plant-view">.*<\/svg>.*<\/div><\/div><figcaption>/s);
    expect(figure![3]).toContain("Recorded on exlib 0.8.4, ppex 0.7.1, smex 0.10.1, game 1.22");
    const links = [...figure![3]!.matchAll(/<a href="([^"]+)">([^<]+)<\/a>/g)].map((m) => [m[1], m[2]]);
    expect(links).toEqual(
      ["light png", "light svg", "dark png", "dark svg"].map((text) => [
        `/plants/starter-setup-${text.replace(" ", ".")}`,
        text
      ])
    );
    expect(html).not.toContain("::plant");
  });

  // Fails if the data file is not written, keeps recorded machines the page does not draw, or drops the links.
  it("writes the layout, the links and the recording trimmed to the drawn ids", async () => {
    const plant = fresh();
    const { html } = await render(DIRECTIVE, plant);
    const dataPath = /data-plant="([^"]+)"/.exec(html)![1]!;
    const data = JSON.parse(await readFile(path.join(plant.publicDir, dataPath.replace("/plants/", "")), "utf8")) as PlantData;
    expect(data.page.name).toBe("Starter setup");
    expect(data.page.boxes).toHaveLength(3);
    expect(Object.keys(data.recording.machines).sort()).toEqual(["boiler", "chimney", "engine"]);
    expect(Object.keys(data.recording.runs).sort()).toEqual(["feed", "steam"]);
    expect(data.links.boiler).toEqual({ route: "/current/ppex/boilercornish/", title: "Cornish Boiler" });
  });

  // Fails if the data path does not depend on the recording's bytes.
  it("names its data by a key over the drawing and the recording", async () => {
    const recordings = path.join(temp, "recordings-changed");
    await cp(recordingsDir, recordings, { recursive: true });
    await writeFile(path.join(recordings, "starter.json"), swap(await readRecordingText(), '"game": "1.22"', '"game": "1.23"'));
    const a = await render(DIRECTIVE, fresh());
    const b = await render(DIRECTIVE, fresh({ plants: { drawio: drawioFile, setups: null, recordings } }));
    const pathOf = (html: string) => /data-plant="([^"]+)"/.exec(html)![1];
    expect(pathOf(b.html)).not.toBe(pathOf(a.html));
  });

  // Fails if the data path does not depend on the page as drawn.
  it("names its data by a key that follows the drawing", async () => {
    const drawing = path.join(temp, "moved.drawio");
    await writeFile(drawing, swap(await readDrawingText(), 'x="400" y="100"', 'x="410" y="100"'));
    const a = await render(DIRECTIVE, fresh());
    const b = await render(DIRECTIVE, fresh({ plants: { drawio: drawing, setups: null, recordings: recordingsDir } }));
    const pathOf = (html: string) => /data-plant="([^"]+)"/.exec(html)![1];
    expect(pathOf(b.html)).not.toBe(pathOf(a.html));
  });

  // Fails if a warning of a page the directive does not draw reaches the build, or the drawn page's is dropped or loses its prefix.
  it("reports the routing warnings of the drawn page only", async () => {
    const floating = (page: string, id: string) =>
      `<diagram id="${id}" name="${page}"><mxGraphModel><root><mxCell id="0" /><mxCell id="1" parent="0" />` +
      `<mxCell id="p" parent="1" style="rounded=0;" vertex="1"><mxGeometry x="0" y="0" width="80" height="60" as="geometry" /></mxCell>` +
      `<mxCell id="q" parent="1" style="rounded=0;" vertex="1"><mxGeometry x="200" y="0" width="80" height="60" as="geometry" /></mxCell>` +
      `<mxCell id="e-${id}" edge="1" parent="1" source="p" target="q" style="html=1;"><mxGeometry relative="1" as="geometry" /></mxCell>` +
      `</root></mxGraphModel></diagram>`;
    const drawing = path.join(temp, "pages.drawio");
    const text = swap(await readDrawingText(), "  </diagram>\n</mxfile>", `  </diagram>\n${floating("Other", "other")}\n</mxfile>`);
    const drawn = swap(text, "</root>", `<mxCell id="e-own" edge="1" parent="1" source="boiler" target="chimney" style="html=1;"><mxGeometry relative="1" as="geometry" /></mxCell></root>`);
    await writeFile(drawing, drawn);
    const plant = fresh({ plants: { drawio: drawing, setups: null, recordings: recordingsDir } });
    await render(DIRECTIVE, plant);
    expect(plant.warnings).toEqual(['current/ppex: Setup: draw.io page "Starter setup", cell e-own: both ends float with no waypoint; route inferred']);
  });

  // Fails if the data path does not depend on where the boxes link.
  it("names its data by a key that follows the resolved links", async () => {
    const elsewhere = fresh({
      resolve: (code) => (code === "ppex:boilercornish-north" ? { kind: "page", route: "/current/ppex/moved/", title: "Cornish Boiler" } : options.resolve(code))
    });
    const a = await render(DIRECTIVE, fresh());
    const b = await render(DIRECTIVE, elsewhere);
    const pathOf = (html: string) => /data-plant="([^"]+)"/.exec(html)![1];
    expect(pathOf(b.html)).not.toBe(pathOf(a.html));
  });

  // Fails if the data path does not depend on the boxes' pictures.
  it("names its data by a key that follows the pictures", async () => {
    const pictured = fresh({
      picture: (code) =>
        Promise.resolve(code === "ppex:boilercornish-north" ? { src: "/renders/abc/boilercornish-iso.png", width: 192, height: 192, block: 192 } : null)
    });
    const a = await render(DIRECTIVE, fresh());
    const b = await render(DIRECTIVE, pictured);
    const pathOf = (html: string) => /data-plant="([^"]+)"/.exec(html)![1];
    expect(pathOf(b.html)).not.toBe(pathOf(a.html));
  });

  // Fails if a page name the drawing lacks is let through.
  it("errors on a page the drawing lacks", async () => {
    const plant = fresh();
    const { html } = await render('::plant{page="Nowhere" recording="starter"}', plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('page "Nowhere" is not in ppex-setups.drawio');
    expect(html).not.toContain("<figure");
  });

  // Fails if a recording that is not there is let through.
  it("errors on a recording that is missing", async () => {
    const plant = fresh();
    await render('::plant{page="Starter setup" recording="absent"}', plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('recording "absent" is not found');
  });

  // Fails if a recording name can leave the recordings folder.
  it("errors on a recording name that is a path", async () => {
    const plant = fresh();
    await render('::plant{page="Starter setup" recording="../starter"}', plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain("is not a recording name");
  });

  // Fails if a recording that is not JSON throws out of the build instead of naming itself in an error.
  it("errors on a recording that is not valid JSON", async () => {
    const recordings = path.join(temp, "recordings-broken");
    await cp(recordingsDir, recordings, { recursive: true });
    await writeFile(path.join(recordings, "starter.json"), '{"schema": 1,');
    const plant = fresh({ plants: { drawio: drawioFile, setups: null, recordings } });
    await render(DIRECTIVE, plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('recording "starter" is not valid JSON');
  });

  // Fails if a recording that parses to a non-object reaches the schema check and throws.
  it("errors on a recording that is not a JSON object", async () => {
    const recordings = path.join(temp, "recordings-null");
    await cp(recordingsDir, recordings, { recursive: true });
    await writeFile(path.join(recordings, "starter.json"), "null");
    const plant = fresh({ plants: { drawio: drawioFile, setups: null, recordings } });
    await render(DIRECTIVE, plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('recording "starter" is not a JSON object');
  });

  // Fails if a recording of another schema is read.
  it("errors on a recording whose schema is not 1", async () => {
    const recordings = path.join(temp, "recordings-schema");
    await cp(recordingsDir, recordings, { recursive: true });
    await writeFile(path.join(recordings, "starter.json"), swap(await readRecordingText(), '"schema": 1', '"schema": 2'));
    const plant = fresh({ plants: { drawio: drawioFile, setups: null, recordings } });
    await render(DIRECTIVE, plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain("is schema 2, not 1");
  });

  // Fails if a directive missing an attribute draws anything or errors with no message.
  it("errors on a directive without its page or recording", async () => {
    const plant = fresh();
    await render("::plant{page=\"Starter setup\"}", plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('needs page="..." and recording="..."');
  });

  // Fails if a section that has no drawing accepts the directive.
  it("errors in a section with no drawing", async () => {
    const plant = fresh({ plants: null });
    await render(DIRECTIVE, plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain("this section has no drawing");
  });

  // Fails if a check's error is not carried to the options' errors with the page named.
  it("names the page and the directive's page in each check error", async () => {
    const drawing = path.join(temp, "wrong.drawio");
    await writeFile(drawing, swap(await readDrawingText(), "32l/s steam out", "33l/s steam out"));
    const plant = fresh({ plants: { drawio: drawing, setups: null, recordings: recordingsDir } });
    await render(DIRECTIVE, plant);
    expect(plant.errors).toEqual(['current/ppex: Setup: plant: "Starter setup": text t-flow: "33" does not match steam flow 32']);
  });
});

describe("::plant{setup}", () => {
  const withSetups = (overrides: Partial<PlantOptions> = {}): PlantOptions =>
    fresh({ plants: { drawio: null, setups: figureDir, recordings: path.join(figureDir, "recordings") }, structure: () => Promise.resolve(CORE), ...overrides });

  const blastcore = (slug: string) => (slug === "structures/blastcore" ? { route: "/current/iiex/structures/blastcore/", title: "Blast core" } : null);

  const dataOf = async (plant: PlantOptions, html: string): Promise<PlantData> => {
    const dataPath = /data-plant="\/plants\/([^"]+)"/.exec(html)![1]!;
    return JSON.parse(await readFile(path.join(plant.publicDir, dataPath), "utf8")) as PlantData;
  };

  // Fails if the setup form is not read through readFigure, or its caption and exports do not name the figure.
  it("renders the figure of a setup file over the recording of its name", async () => {
    const plant = withSetups({ pageRoute: blastcore });
    const { html } = await render(SETUP, plant);
    expect(plant.errors).toEqual([]);
    expect(html).toContain('data-export="blast-half-of-the-casting-plant"');
    expect(html).toContain("/plants/blast-half-of-the-casting-plant-dark.svg");
    expect(html).toContain("Blast half of the casting plant. Recorded on");
    expect((await dataOf(plant, html)).pipeline).toBe(5);
  });

  // Fails if a cell's structure picture is not the card's picture, or a plain cell takes it.
  it("gives a cell with a structure that structure's picture", async () => {
    const plant = withSetups({ pageRoute: blastcore });
    const { html } = await render(SETUP, plant);
    expect((await dataOf(plant, html)).pictures).toEqual({ furnace: CORE });
  });

  // Fails if a structure with no picture is let through with the box left bare.
  it("errors on a cell whose structure has no picture", async () => {
    const plant = withSetups({ pageRoute: blastcore, structure: () => Promise.resolve(null) });
    await render(SETUP, plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain("box furnace: structure blastcore has no picture");
  });

  // Fails if a directive naming both attributes is accepted.
  it("errors when both page and setup are given", async () => {
    const plant = withSetups();
    await render('::plant{page="Starter setup" setup="casting-plant-blast"}', plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('exactly one of page="..." and setup="..."');
  });

  // Fails if a directive naming neither attribute is accepted.
  it("errors when neither page nor setup is given", async () => {
    const plant = withSetups();
    await render('::plant{recording="casting-plant-blast"}', plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain('exactly one of page="..." and setup="..."');
  });

  // Fails if a setup file with no figure section renders.
  it("errors on a setup with no figure", async () => {
    const dir = path.join(temp, "setups-nofigure");
    await mkdir(dir, { recursive: true });
    await writeFile(path.join(dir, "bare.json"), JSON.stringify({ setup: "bare" }));
    const plant = withSetups({ plants: { drawio: null, setups: dir, recordings: path.join(figureDir, "recordings") } });
    await render('::plant{setup="bare"}', plant);
    expect(plant.errors).toEqual(['current/ppex: Setup: plant: setup "bare": setup holds no figure']);
  });

  // Fails if a section with no setups folder accepts the form.
  it("errors in a section with no setups", async () => {
    const plant = withSetups({ plants: { drawio: drawioFile, setups: null, recordings: recordingsDir } });
    await render(SETUP, plant);
    expect(plant.errors).toEqual(["current/ppex: Setup: plant: this section has no setups"]);
  });

  const staleRecordings = async (name: string): Promise<string> => {
    const dir = path.join(temp, name);
    await mkdir(dir, { recursive: true });
    const recording = JSON.parse(await readFile(path.join(figureDir, "recordings", "casting-plant-blast.json"), "utf8")) as PlantRecording;
    recording.machines["furnace"]!.code = "iiex:furnace-oldcore-tier1-n";
    await writeFile(path.join(dir, "casting-plant-blast.json"), JSON.stringify(recording));
    return dir;
  };

  // Fails if a figure whose recording holds another block than its setup places is drawn, or leaves no warning and no line on the page.
  it("leaves out a figure whose recording differs from its setup and needs the recording", async () => {
    const recordings = await staleRecordings("stale-needs");
    const plant = withSetups({ pageRoute: blastcore, plants: { drawio: null, setups: figureDir, recordings } });
    const { html } = await render(SETUP, plant);
    expect(plant.errors).toEqual([]);
    expect(html).not.toContain("<figure");
    expect(html).toContain("The figure of Blast half of the casting plant follows the next recording.");
    expect(plant.warnings).toHaveLength(1);
    expect(plant.warnings[0]).toContain("box furnace: iiex:furnace-blastcore-tier1-n is recorded as iiex:furnace-oldcore-tier1-n");
  });

  // Fails if a figure that reads nothing of its recording is left out, or keeps the recording's versions in its caption.
  it("builds a figure from its setup alone when the recording differs and the figure needs none of it", async () => {
    const setups = path.join(temp, "setups-alone");
    await mkdir(setups, { recursive: true });
    const base = JSON.parse(await readFile(path.join(figureDir, "casting-plant-blast.json"), "utf8")) as { figure: { cells: { id: string; line?: string[]; ports?: unknown[] }[]; pace?: unknown; runs?: unknown[]; texts?: unknown[] } };
    const furnace = base.figure.cells.find((cell) => cell.id === "furnace")!;
    furnace.line = [];
    furnace.ports = [];
    base.figure.cells = [furnace];
    base.figure.pace = undefined;
    base.figure.runs = [];
    base.figure.texts = [];
    await writeFile(path.join(setups, "casting-plant-blast.json"), JSON.stringify(base));
    const recordings = await staleRecordings("stale-alone");
    const plant = withSetups({ pageRoute: blastcore, plants: { drawio: null, setups, recordings } });
    const { html } = await render(SETUP, plant);
    expect(plant.errors).toEqual([]);
    expect(html).toContain("<figure");
    expect(html).toContain("Drawn from its setup");
    expect(html).not.toContain("Recorded on");
    expect(plant.warnings.join("\n")).toContain("built from the setup alone");
  });

  // Fails if a cell's page that no page answers is let through.
  it("errors on a cell page the section does not answer", async () => {
    const plant = withSetups();
    await render(SETUP, plant);
    expect(plant.errors).toHaveLength(1);
    expect(plant.errors[0]).toContain("box furnace: page structures/blastcore is not a page of this wiki");
  });

  // Fails if the cell's page does not replace the box's link with the page's route and title.
  it("takes the route and title of a cell's page override", async () => {
    const plant = withSetups({ pageRoute: blastcore });
    const { html } = await render(SETUP, plant);
    expect(plant.errors).toEqual([]);
    expect((await dataOf(plant, html)).links["furnace"]).toEqual({ route: "/current/iiex/structures/blastcore/", title: "Blast core" });
  });
});

describe(":plant", () => {
  // Fails if the inline directive is put back as its source text, or prints anything but the steady value.
  it("prints a recorded steady value and a constant in the page's prose", async () => {
    const plant = fresh();
    const { html } = await render(
      'The boiler holds :plant{recording="starter" value="boiler.pressure"} under :plant{recording="starter" value="boiler.max"}.',
      plant
    );
    expect(plant.errors).toEqual([]);
    expect(html).toContain("<p>The boiler holds 2.1 atm under 4 atm.</p>");
  });

  // Fails if a value is set at any decimals but its unit's: 2 for l/s and L, 1 for C, 3 for atm and the rest.
  it("sets each value at its unit's decimals", () => {
    const recording = {
      setup: "s",
      runs: {
        steam: {
          units: { flow: "l/s", temperature: "C" },
          steady: { flow: 32.256, temperature: 106.94, medium: "Steam" },
          series: {},
          at: [0, 0, 0]
        }
      },
      machines: {
        boiler: { code: "c", units: { pressure: "atm" }, steady: { pressure: 3.5114 }, series: {}, constants: { efficiency: [0.7512, ""] } }
      }
    } as unknown as PlantRecording;
    const texts = ["steam.flow", "steam.temperature", "steam.medium", "boiler.pressure", "boiler.efficiency"].map((key) =>
      recordedValue(recording, key)
    );
    expect(texts).toEqual([
      { text: "32.26 l/s" },
      { text: "106.9 C" },
      { text: "Steam" },
      { text: "2.511 atm" },
      { text: "0.751" }
    ]);
  });

  // Fails if a key the recording lacks prints as nothing instead of failing the build.
  it("errors on a key the recording lacks", async () => {
    const plant = fresh();
    await render('At :plant{recording="starter" value="boiler.nothing"}.', plant);
    expect(plant.errors).toEqual(['current/ppex: Setup: plant: recording "starter" has no steady value or constant "boiler.nothing"']);
  });

  // Fails if an id the recording lacks, or a setup with no recording, is let through.
  it("errors on a run or machine and on a setup the recordings lack", async () => {
    const plant = fresh();
    await render('At :plant{recording="starter" value="nobody.flow"} and :plant{recording="absent" value="boiler.max"}.', plant);
    expect(plant.errors).toHaveLength(2);
    expect(plant.errors[0]).toContain('recording "starter" has no run or machine "nobody"');
    expect(plant.errors[1]).toContain('recording "absent" is not found');
  });
});

describe("build with a plant directive", () => {
  async function buildFixture(workspace: string, name: string) {
    process.env["VINTAGE_STORY"] = path.join(workspace, ".game/none");
    const outDir = path.join(temp, `out-${name}`);
    const plantsDir = path.join(temp, `plants-${name}`);
    const opts = { workspace, outDir, plantsDir, brandDir: path.join(temp, "brand"), schematicsDir: path.join(temp, "schem"), rendersDir: path.join(temp, "renders"), shapesCommand: stub };
    return { result: await build(opts), outDir, plantsDir, opts };
  }

  // Fails if build does not resolve codes through the run's pages, so the figure's links come out empty,
  // or does not hand the directive the run's pictures, so the boiler's card has no render.
  it("resolves the figure's codes through the run's pages and writes its data", async () => {
    const { result, outDir, plantsDir } = await buildFixture(plantWorkspace, "good");
    expect(result.errors).toEqual([]);
    const index = (await readBuilt(path.join(outDir, "current/ppex/index.json"))) as { pages: { slug: string; html: string }[] };
    const html = index.pages.find((page) => page.slug === "Setup")!.html;
    const dataPath = /data-plant="\/plants\/([^"]+)"/.exec(html)![1]!;
    const data = JSON.parse(await readFile(path.join(plantsDir, dataPath), "utf8")) as PlantData;
    const slugs = index.pages.map((page) => page.slug);
    expect(slugs.some((slug) => data.links["boiler"]?.route === `/current/ppex/${slug}/`)).toBe(true);
    expect(data.links.chimney).toBeUndefined();
    expect(data.pictures["boiler"]).toEqual({
      src: expect.stringMatching(/^\/renders\/[0-9a-f]+\/boilercornish-iso\.[0-9a-f]+\.png$/) as unknown,
      width: 192,
      height: 192,
      block: 192
    });
    expect(data.pictures["chimney"]).toBeUndefined();
  });

  // Fails if a setup box's `page` is not looked up among the pages of its key.
  it("links a setup box to the page of its key that its `page` names", async () => {
    const workspace = path.join(temp, "setup-page");
    await cp(path.join(figureDir, "../workspace"), workspace, { recursive: true });
    const setups = path.join(workspace, "mods/iiex/tests/EndToEnd/live/setups");
    const recordings = path.join(workspace, "mods/iiex/tests/EndToEnd/Recordings/1.22");
    await mkdir(setups, { recursive: true });
    await mkdir(recordings, { recursive: true });
    const setup = JSON.parse(await readFile(path.join(figureDir, "casting-plant-blast.json"), "utf8")) as {
      steps: { place?: { id: string; code: string } }[];
      figure: { cells: { id: string; page?: string; structure?: string; line?: string[]; ports?: unknown[] }[]; pace?: unknown; runs?: unknown[]; texts?: unknown[] };
    };
    const furnace = setup.figure.cells.find((cell) => cell.id === "furnace")!;
    setup.steps.find((step) => step.place?.id === "furnace")!.place!.code = "iiex:furnacecore-tier1";
    Object.assign(furnace, { page: "Notes", structure: undefined, line: [], ports: [] });
    Object.assign(setup.figure, { cells: [furnace], pace: undefined, runs: [], texts: [] });
    await writeFile(path.join(setups, "casting-plant-blast.json"), JSON.stringify(setup));
    await cp(path.join(figureDir, "recordings", "casting-plant-blast.json"), path.join(recordings, "casting-plant-blast.json"));
    await writeFile(path.join(workspace, "wiki/pages/iiex/Notes.md"), "# Notes\n\nThe furnace.\n");
    await writeFile(path.join(workspace, "wiki/pages/iiex/Plant.md"), `# Plant\n\n${SETUP}\n`);

    const { result, plantsDir, outDir } = await buildFixture(workspace, "setup-page");

    expect(result.errors.filter((error) => error.includes("plant"))).toEqual([]);
    const index = (await readBuilt(path.join(outDir, "current/iiex/index.json"))) as { pages: { slug: string; html: string }[] };
    const html = index.pages.find((page) => page.slug === "Plant")!.html;
    const data = JSON.parse(await readFile(path.join(plantsDir, /data-plant="\/plants\/([^"]+)"/.exec(html)![1]!), "utf8")) as PlantData;
    expect(data.links["furnace"]).toEqual({ route: "/current/iiex/Notes/", title: "Notes" });
  });

  // Fails if a plant error does not reach the build's errors, or the CLI entry's exit code stays 0.
  it("collects a stale number as an error and main exits 1", async () => {
    const workspace = path.join(temp, "stale");
    await cp(plantWorkspace, workspace, { recursive: true });
    const file = path.join(workspace, "wiki/drawings/ppex-setups.drawio");
    await writeFile(file, swap(await readFile(file, "utf8"), "32l/s steam out", "33l/s steam out"));
    const { result, opts } = await buildFixture(workspace, "stale");
    expect(result.errors).toHaveLength(1);

    const saved = process.exitCode;
    const { log, warn, error } = console;
    console.log = console.warn = console.error = () => undefined;
    try {
      process.exitCode = undefined;
      await main(opts);
      expect(process.exitCode).toBe(1);
    } finally {
      Object.assign(console, { log, warn, error });
      process.exitCode = saved;
    }
  });
});
