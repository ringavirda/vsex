export type Box = [number, number, number, number, number, number];

export type Kind =
  "body" | "collision" | "selection" | "control" | "door" | "particle";

export const KINDS: Kind[] = [
  "body",
  "collision",
  "selection",
  "control",
  "door",
  "particle",
];

export type ControlState = "Shown" | "Open" | "Hidden";

export interface ControlInfo {
  id: string;
  kind: string;
  stage: number;
  words: string | null;
  tracked: boolean;
  /** The door this door is set in; null when none. */
  within: string | null;
  /** The form this part is of a place that stands in one of several; null for a control that replaces nothing. */
  form: ControlForm | null;
}

export interface ControlForm {
  /** The place, the stem its forms' ids share. */
  of: string;
  /** "plain" for the form that stands when none is chosen. */
  name: string;
}

export interface LayoutInfo {
  file: string;
  /** The key of the golden's `attributesByType` this block is; null when it has none. */
  type: string | null;
  /** The other types that name the same file, and so change with it. */
  sharedWith: string[];
}

export interface MachineInfo {
  machine: string;
  stages: number;
  finishedStage: number;
  readOnly: boolean;
  /** Why the sheet cannot be edited, null when it gives no reason. */
  readOnlyReason: string | null;
  /** The layout file the block is saved to; null for a block with none. */
  layout: LayoutInfo | null;
  /** The construction's stage names; empty for a block with no layout file. */
  stageNames: string[];
  dirty: boolean;
  canUndo: boolean;
  canRedo: boolean;
  cells: number;
  /** The offsets of the cells that differ from the saved layout file. */
  unsavedCells: number[][];
  /** When the draft file was first written (ISO), null when none. */
  draftSince: string | null;
  controls: ControlInfo[];
  /** The refits the construction declares, each built on the finished machine stage by stage. */
  upgrades: Upgrade[];
  /** Each place the player fits a part into the built machine. */
  refits: RefitSlot[];
}

export interface Upgrade {
  /** `domain:refit`. */
  name: string;
  /** A slot holds one refit. */
  slot: string;
  /** The refit that is complete before this one, null for none. */
  need: string | null;
  /** In build order; `index` is the stage's place in `stageNames`. */
  stages: { name: string; index: number }[];
}

export interface RefitSlot {
  slot: string;
  /** The parts the slot takes, in the code's order. */
  choices: string[];
  /** The choice the finished stage draws, "none" when it draws none. */
  drawn: string;
}

export interface DocBox {
  uid: string;
  kind: Kind;
  box: Box;
  control: string | null;
  leaf: string | null;
  /** The stage the box first stands at, and the first it is gone at; 0 and null for a block with no layout file. */
  stage: number;
  until: number | null;
  collides: boolean;
  selects: boolean;
  particles: boolean;
}

export interface DocCell {
  at: [number, number, number];
  pinned: boolean;
  boxes: DocBox[];
  doors: { control: string; openCollides: boolean }[];
  /** Letters of the faces a block may be laid against, north frame; null without any. */
  attachFaces: string | null;
  /** Letters of the faces no other cell of the block stands against. */
  outerFaces: string;
  /** The boxes the golden ships for the cell; null while the cell is not edited. */
  generated: DocBox[] | null;
}

export interface Doc {
  machine: string;
  readOnly: boolean;
  dirty: boolean;
  canUndo: boolean;
  canRedo: boolean;
  cells: DocCell[];
}

export interface Placed {
  box: Box;
  uid: string;
  id: string | null;
}

export interface ComposedCell {
  at: [number, number, number];
  collision: Placed[];
  selection: Placed[];
  particle: Placed[];
}

export interface Finding {
  code: string;
  uid: string | null;
  message: string;
}

export interface Composed {
  cells: ComposedCell[];
  red: string[];
  findings: Finding[];
}

export interface Picked {
  uid: string | null;
  distance: number | null;
  tie: string[];
}

export interface Quad {
  path: string;
  face: string;
  points: [number, number, number][];
  normal: [number, number, number];
  uv: [number, number, number, number];
  rotation: number;
  texture: string;
}

export interface Mesh {
  stage: number;
  noOpenPose: string[];
  quads: Quad[];
}

export interface OpAnswer {
  document: Doc;
  changed: number[] | null;
}

export interface SaveAnswer {
  path: string;
  changed: number;
}

export interface OpRequest {
  op: string;
  args: Record<string, unknown>;
  /** The refit stage edited: added boxes stand from it, and other boxes are refused. */
  refit?: string;
}

async function call<T>(url: string, init?: RequestInit): Promise<T> {
  const r = await fetch(url, init);
  const body = await r.json();
  if (!r.ok) throw new Error(body.error ?? r.statusText);
  return body as T;
}

const m = (code: string) => encodeURIComponent(code);

export const api = {
  machines: () => call<string[]>("/api/machines"),
  machine: (code: string) => call<MachineInfo>(`/api/machine/${m(code)}`),
  boxes: (code: string) => call<Doc>(`/api/boxes/${m(code)}`),
  /** `fitted` is `slot:choice` pairs joined by commas; a choice is a part, `none` or `all`. */
  mesh: (
    code: string,
    stage: number,
    states: string,
    fitted: string,
    built: string,
  ) =>
    call<Mesh>(
      `/api/mesh/${m(code)}?stage=${stage}&states=${encodeURIComponent(states)}&fitted=${encodeURIComponent(fitted)}&built=${encodeURIComponent(built)}`,
    ),
  compose: (code: string, stage: number, states: string, built: string) =>
    call<Composed>(
      `/api/compose/${m(code)}?stage=${stage}&states=${encodeURIComponent(states)}&built=${encodeURIComponent(built)}`,
    ),
  pick: (code: string, stage: number, states: string, ray: number[]) =>
    call<Picked>(
      `/api/pick/${m(code)}?stage=${stage}&states=${encodeURIComponent(states)}&ray=${ray.join(",")}`,
    ),
  op: (code: string, req: OpRequest) =>
    call<OpAnswer>(`/api/op/${m(code)}`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(req),
    }),
  save: (code: string) =>
    call<SaveAnswer>(`/api/save/${m(code)}`, { method: "POST" }),
  textureUrl: (key: string) => `/api/tex/${encodeURIComponent(key)}`,
};
