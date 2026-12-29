// The shapes the draw.io reader produces for the Plant component: boxes,
// runs of pipe polylines and text cells, all in draw.io page pixels (y grows
// downward) with every group offset already applied.

/** A position in draw.io page pixels. */
export interface Point {
  x: number;
  y: number;
}

/** How a cell's text is set: its lines and the font the drawing gave it. */
export interface PlantLabel {
  /** The label's plain text, broken at br, div and p; other markup is dropped. */
  lines: string[];
  /** Font size in px; 12 when the style names none. */
  fontSize: number;
  bold: boolean;
  italic: boolean;
  /** CSS colour from the style's fontColor, absent for the default. */
  color?: string;
  align: "left" | "center" | "right";
  verticalAlign: "top" | "middle" | "bottom";
}

/** A machine or other block of the drawing: any vertex not styled `text`. */
export interface PlantBox extends PlantLabel {
  id: string;
  /** Top-left corner and size in px. */
  x: number;
  y: number;
  width: number;
  height: number;
  /** The full placed block code from the `code` property, e.g. `ppex:boilercornish-north`. */
  code?: string;
  /** The recording's machine id from the `machine` property. */
  machine?: string;
  /** The series names the card's state line prints, in order; set by a live figure's cell. */
  line?: string[];
  /** The page slug of the section that overrides the page the code resolves to; set by a live figure's cell. */
  page?: string;
  /** The as-built structure whose picture the card shows in place of the block's own; set by a live figure's cell. */
  structure?: string;
  /** The labelled ports of a machine drawn as one picture; set by a live figure's cell. */
  ports?: PlantPort[];
}

/** A labelled connection on one side of a box, drawn on the box's edge with its own state line. */
export interface PlantPort {
  /** Unique within the box; a route names it as `<cell>.<id>`. */
  id: string;
  side: "n" | "e" | "s" | "w";
  /** The point on the box's edge, px. */
  x: number;
  y: number;
  label: string;
  /** The recorded machine the state line reads and hover describes. */
  machine?: string;
  /** The machine's placed block code, from the file. */
  code?: string;
  /** The machine series the state line prints; absent means as a card's default line. */
  line?: string[];
  /** The recorded run whose series the state line appends. */
  run?: string;
  /** The run's series appended to the state line; absent means `flow`. */
  series?: string;
  /** How far in from this side of the box's render the port sits, as a share of the render's extent along the side's normal, above 0 and below 1; absent means on the box's edge. */
  inset?: number;
  /** The port's two lines go under its pipe on an east or west side, not above it. */
  under?: boolean;
}

/** A free text cell; bound when it holds a digit and names a run or machine. */
export interface PlantText extends PlantLabel {
  id: string;
  /** Top-left corner and size in px. */
  x: number;
  y: number;
  width: number;
  height: number;
  binding?: PlantBinding;
}

/** Ties the numbers of a text cell to a recorded value. */
export interface PlantBinding {
  kind: "run" | "machine";
  /** The recorded run id or machine id. */
  id: string;
  /** Value or constant names, one per number in the label, in order. */
  show: string[];
}

/** The label an edge carries, placed on its route. */
export interface PlantEdgeLabel {
  lines: string[];
  /** Centre of the label in px. */
  at: Point;
}

/** One drawn pipe: a polyline from its start to its end as drawn. */
export interface PlantEdge {
  id: string;
  /** Corner points in px from the start to the end; axis-aligned unless drawn otherwise. */
  points: Point[];
  /** An arrowhead at the first point. */
  startArrow: boolean;
  /** An arrowhead at the last point. */
  endArrow: boolean;
  dashed: boolean;
  /** The `medium` property of the edge, when it names one. */
  medium?: string;
  /** Set on an edge that names neither `run` nor `machine`, as opposed to `run="-"`. */
  unbound?: true;
  /** The id of the box the start is attached to, when attached. */
  source?: string;
  /** The id of the box the end is attached to, when attached. */
  target?: string;
  label?: PlantEdgeLabel;
}

/** The edges that share one `run` or `machine` id. */
export interface PlantRun {
  kind: "run" | "machine";
  /** The recorded run id, or the machine id of a vent or spill to open air. */
  id: string;
  /** The `medium` property: steam, water, air, exhaust or molten-iron. */
  medium?: string;
  /** The numeric series that drives the run's motion; absent means `flow` for a run and `vent` for a machine. */
  series?: string;
  edges: PlantEdge[];
}

/** One draw.io page. */
export interface PlantPage {
  /** The page name; for a live figure it is the caption. */
  name: string;
  boxes: PlantBox[];
  runs: PlantRun[];
  /** Edges with `run="-"`, and edges that name no run or machine. */
  decorative: PlantEdge[];
  texts: PlantText[];
  /** What the reader inferred or could not place on this page, each naming the cell. */
  warnings: string[];
  /** Cells of the page as drawn: vertices (boxes, texts, groups) and edges. */
  counts: { vertices: number; edges: number };
  /** Each parentless-root child (layer); a layer adds no offset to its children. */
  layers: { id: string }[];
  /** Dot pace multiplier per recorded unit; set by a live figure. */
  pace?: Record<string, number>;
  /** The whole second of the recording the still picture shows; set by a live figure. */
  frame?: number;
  /** Px per block every picture of the figure is drawn at; absent keeps the fitted scale. */
  scale?: number;
}

/** The media a live figure's run may name; each needs a `--medium-*` token in every scheme block. */
export const FIGURE_MEDIA = [
  "steam",
  "water",
  "air",
  "exhaust",
  "molten-iron",
  "molten-pigiron",
  "molten-slag",
  "mechanical"
] as const;

/** The iso render a box's card shows. */
export interface PlantPicture {
  /** The PNG's URL under "/renders/". */
  src: string;
  /** The PNG's size in px. */
  width: number;
  height: number;
  /** The PNG's px per block, as the render tool drew it. */
  block: number;
}

/** A draw.io file read. */
export interface PlantDrawio {
  pages: PlantPage[];
}

/** One recorded series: [second, value] written whenever the rounded value changed. */
export type RecordedSeries = [number, number | string][];

/** What a recording holds of one pipe run. */
export interface RecordedRun {
  at: [number, number, number];
  units: Record<string, string>;
  series: Record<string, RecordedSeries>;
  /** Window means; `medium` is a word, every other value a number. */
  steady: Record<string, number | string>;
}

/** What a recording holds of one machine. */
export interface RecordedMachine {
  /** The full placed block code. */
  code: string;
  units: Record<string, string>;
  series: Record<string, RecordedSeries>;
  /** Window means; `state` is a word, every other value a number. */
  steady: Record<string, number | string>;
  /** Figures the machine's code fixes: name to [value, unit]. */
  constants: Record<string, [number, string]>;
}

/** A setup recording as the exmods-legacy writer saves it (schema 1). */
export interface PlantRecording {
  schema: 1;
  setup: string;
  game: string;
  mods: Record<string, string>;
  seconds: number;
  /** The steady window, [from, to] in seconds. */
  steady: [number, number];
  runs: Record<string, RecordedRun>;
  machines: Record<string, RecordedMachine>;
}
