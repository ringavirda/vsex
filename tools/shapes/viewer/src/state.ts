import type {
  Box,
  Composed,
  ControlInfo,
  ControlState,
  Doc,
  DocBox,
  DocCell,
  Upgrade,
} from "./api";
import { drawKind } from "./role";
import type { DrawnBox } from "./scene/viewport";

/** The stages built, by index in `stageNames`: a number is every stage up to it, a set the stages themselves. */
export type Built = number | ReadonlySet<number>;

/** Whether the stage at `index` is built. */
export function reached(built: Built, index: number): boolean {
  return typeof built === "number" ? index <= built : built.has(index);
}

/** The refits shown: the last built stage of each refit begun, by refit name, as `stageNames` has it. */
export type Upgraded = Record<string, string>;

/** Why a refit cannot be put on now, null when it can. */
export function barred(
  upgrades: Upgrade[],
  on: Upgraded,
  refit: Upgrade,
): string | null {
  const need = upgrades.find((u) => u.name === refit.need);
  return !need || on[need.name] === need.stages.at(-1)?.name
    ? null
    : `needs ${need.name} complete`;
}

/** The refits shown once `refit` is set to a stage, null taking it off: another refit of its slot goes, and one
 * whose need is no longer complete. */
export function withUpgrade(
  upgrades: Upgrade[],
  on: Upgraded,
  refit: Upgrade,
  stage: string | null,
): Upgraded {
  const next = { ...on };
  if (stage) {
    for (const u of upgrades) if (u.slot === refit.slot) delete next[u.name];
    next[refit.name] = stage;
  } else delete next[refit.name];
  for (const u of upgrades) if (barred(upgrades, next, u)) delete next[u.name];
  return next;
}

/** The stages built with the base at `stage` and the refits `on` it. */
export function builtStages(
  upgrades: Upgrade[],
  on: Upgraded,
  stage: number,
): Built {
  const refits = upgrades.flatMap((u) => {
    const last = u.stages.findIndex((s) => s.name === on[u.name]);
    return u.stages.slice(0, last + 1).map((s) => s.index);
  });
  return refits.length === 0
    ? stage
    : new Set([...Array(stage + 1).keys(), ...refits]);
}

/** The state a control is held at: above the stage it is Hidden whatever was chosen. With nothing chosen a form that is
 * not the plain one is Hidden. */
export function effectiveState(
  control: ControlInfo,
  stage: Built,
  chosen: Record<string, ControlState>,
): ControlState {
  if (!reached(stage, control.stage)) return "Hidden";
  const other = control.form !== null && control.form.name !== "plain";
  return chosen[control.id] ?? (other ? "Hidden" : "Shown");
}

/** The controls that are forms of the same place as `control`, itself included; empty when it is no form. */
export function formsOf(
  controls: ControlInfo[],
  control: ControlInfo,
): ControlInfo[] {
  const of = control.form?.of;
  return of === undefined ? [] : controls.filter((c) => c.form?.of === of);
}

/** The states with `form` Shown and every other form of its place Hidden. */
export function withForm(
  controls: ControlInfo[],
  chosen: Record<string, ControlState>,
  form: ControlInfo,
): Record<string, ControlState> {
  const next = { ...chosen };
  for (const c of formsOf(controls, form))
    next[c.id] = c.id === form.id ? "Shown" : "Hidden";
  return next;
}

/** The `states` query value, `id:State` for every control. */
export function stateQuery(
  controls: ControlInfo[],
  stage: Built,
  chosen: Record<string, ControlState>,
): string {
  return controls
    .map((c) => `${c.id}:${effectiveState(c, stage, chosen)}`)
    .join(",");
}

/** The `states` query value of the states the panel set at this stage: a control above the stage is left to the
 * stage, so the mesh keeps the elements the game draws for it. */
export function chosenQuery(
  controls: ControlInfo[],
  stage: Built,
  chosen: Record<string, ControlState>,
): string {
  return controls
    .filter((c) => reached(stage, c.stage) && chosen[c.id])
    .map((c) => `${c.id}:${chosen[c.id]}`)
    .join(",");
}

/** The boxes the view draws: the composed collision, selection and particle boxes, each under its list's kind with its
 * document box's control when the uid names one; a box both lists hold at the same place is drawn once, as body. */
export function composedBoxes(doc: Doc, composed: Composed): DrawnBox[] {
  const own = new Map<string, DocBox>();
  for (const c of doc.cells) for (const b of c.boxes) own.set(b.uid, b);
  const lists = ["collision", "selection", "particle"] as const;
  return composed.cells.flatMap((c) => {
    const key = (box: number[]) => box.join(",");
    const selected = new Set(c.selection.map((p) => key(p.box)));
    const solid = new Set(c.collision.map((p) => key(p.box)));
    return lists.flatMap((list) =>
      c[list].flatMap((p) => {
        const both = selected.has(key(p.box)) && solid.has(key(p.box));
        if (both && list === "selection") return [];
        const kind = both && list === "collision" ? "body" : list;
        return [
          {
            at: c.at,
            kind,
            hatched: hatched(own.get(p.uid)),
            box: {
              uid: p.uid,
              kind,
              box: p.box,
              control: own.get(p.uid)?.control ?? p.id,
              leaf: own.get(p.uid)?.leaf ?? null,
              stage: own.get(p.uid)?.stage ?? 0,
              until: own.get(p.uid)?.until ?? null,
              collides: kind === "body" || kind === "collision",
              selects: kind === "body" || kind === "selection",
              particles: kind === "particle",
            },
          },
        ];
      }),
    );
  });
}

/** The doors set in a door that is not shut at this stage and these states: their leaves are not drawn. */
export function nestedHidden(
  controls: ControlInfo[],
  stage: Built,
  chosen: Record<string, ControlState>,
): Set<string> {
  const of = new Map(controls.map((c) => [c.id, c]));
  return new Set(
    controls
      .filter((c) => {
        const outer = c.within ? of.get(c.within) : undefined;
        return outer && effectiveState(outer, stage, chosen) !== "Shown";
      })
      .map((c) => c.id),
  );
}

/** Every box of the document, drawn under its own kind, but the leaves of the doors in `hidden`. */
export function rawBoxes(
  doc: Doc,
  hidden: Set<string> = new Set(),
): DrawnBox[] {
  return doc.cells.flatMap((c) =>
    c.boxes
      .filter((box) => !(box.kind === "door" && hidden.has(box.control ?? "")))
      .map((box) => ({
        at: c.at,
        kind: drawKind(box, c),
        hatched: hatched(box),
        box,
      })),
  );
}

/** The boxes a cell's golden ships, drawn as the preview of a reset. */
export function generatedBoxes(cells: DocCell[]): DrawnBox[] {
  return cells.flatMap((c) =>
    (c.generated ?? []).map((box) => ({
      at: c.at,
      kind: drawKind(box, c),
      hatched: false,
      box,
    })),
  );
}

/** A door leaf that is not the shut one draws hatched. */
export function hatched(box: DocBox | undefined): boolean {
  return box?.kind === "door" && box.leaf !== "shut";
}

export const keyOf = (at: number[]): string => at.join(",");

export const uidCell = (uid: string): number[] =>
  uid.split("/")[0].split(",").map(Number);

/** The cells on the layer of `a` inside the rectangle `a`..`b`, in the document's order. */
export function rectangle(doc: Doc, a: number[], b: number[]): number[][] {
  const [x0, x1] = [Math.min(a[0], b[0]), Math.max(a[0], b[0])];
  const [z0, z1] = [Math.min(a[2], b[2]), Math.max(a[2], b[2])];
  return doc.cells
    .map((c) => c.at as number[])
    .filter(
      (c) =>
        c[1] === a[1] && c[0] >= x0 && c[0] <= x1 && c[2] >= z0 && c[2] <= z1,
    );
}

/** The box after `uid` in a cell, wrapping; `back` takes the one before. Null for a cell with no box. */
export function nextBox(
  boxes: DocBox[],
  uid: string | null,
  back: boolean,
): string | null {
  if (boxes.length === 0) return null;
  const at = boxes.findIndex((b) => b.uid === uid);
  const to = at < 0 ? (back ? boxes.length - 1 : 0) : at + (back ? -1 : 1);
  return boxes[(to + boxes.length) % boxes.length].uid;
}

/** The step of a movement key: arrows follow the camera's ground axes, PageUp and PageDown go up and down. Null for
 * any other key. */
export function keyStep(
  key: string,
  axes: { away: Step; right: Step },
): Step | null {
  const neg = (v: Step): Step => [-v[0] || 0, -v[1] || 0, -v[2] || 0];
  switch (key) {
    case "ArrowUp":
      return axes.away;
    case "ArrowDown":
      return neg(axes.away);
    case "ArrowRight":
      return axes.right;
    case "ArrowLeft":
      return neg(axes.right);
    case "PageUp":
      return [0, 1, 0];
    case "PageDown":
      return [0, -1, 0];
    default:
      return null;
  }
}

/** The box with the face on the side of `dir` moved out by `amount` sixteenths, or in when `shrink`. */
export function resized(
  box: Box | number[],
  dir: Step,
  amount: number,
  shrink: boolean,
): number[] {
  const out = [...box];
  const sign = shrink ? -1 : 1;
  for (let a = 0; a < 3; a++) {
    if (dir[a] > 0) out[a + 3] += sign * amount;
    if (dir[a] < 0) out[a] -= sign * amount;
  }
  return out;
}

/** The compass name of a world step: E and W on x, N and S on z, Up and Down on y. */
export function worldName(d: Step): string {
  if (d[0]) return d[0] > 0 ? "E x+" : "W x-";
  if (d[2]) return d[2] > 0 ? "S z+" : "N z-";
  return d[1] > 0 ? "up y+" : "down y-";
}

/** A stage as the page names it: a refit's by its layout name, a base one by its number. */
export const stageLabel = (names: string[], i: number): string =>
  names[i]?.includes(":") ? names[i] : `${i}`;

/** The stages a box can be set gone from, by index in `stageNames`: those after the one it stands from, and of
 * `editing` alone while a refit is edited. Empty for a door leaf. */
export function goneFrom(
  box: DocBox,
  names: string[],
  editing: Upgrade | null,
): number[] {
  if (box.kind === "door") return [];
  const of = editing ? editing.stages.map((s) => s.index) : [...names.keys()];
  return of.filter((i) => i > box.stage);
}

/** Whether the box is one an edit of `editing` may change: any while no refit is edited, else a box that stands from
 * one of its stages. */
export const ownBox = (box: DocBox, editing: Upgrade | null): boolean =>
  !editing || editing.stages.some((s) => s.index === box.stage);

/** Why a control's boxes are not in the game now, null when they are: the stage is below it or it is set Hidden. */
export function hiddenBy(
  box: DocBox,
  controls: ControlInfo[],
  stage: Built,
  chosen: Record<string, ControlState>,
  names: string[] = [],
): string | null {
  const named = (i: number) => stageLabel(names, i);
  if (!reached(stage, box.stage))
    return `stands from stage ${named(box.stage)}`;
  if (box.until !== null && reached(stage, box.until))
    return `gone from stage ${named(box.until)}`;
  const c = controls.find((x) => x.id === box.control);
  if (!c) return null;
  if (!reached(stage, c.stage))
    return typeof stage === "number"
      ? `${c.id} above stage ${stage}`
      : `${c.id} stands from stage ${named(c.stage)}`;
  return effectiveState(c, stage, chosen) === "Hidden"
    ? `${c.id} Hidden`
    : null;
}

/** The box's size as `w x h x d` in sixteenths. */
export const sizeText = (b: number[]): string =>
  `${b[3] - b[0]} x ${b[4] - b[1]} x ${b[5] - b[2]}`;

/** A move of one sixteenth on x, y and z. */
export type Step = [number, number, number];

/** The world axis nearest a view direction on the ground (`fx`, `fz`, any length), as a step of one, and the axis to its
 * right; at exactly 45 degrees x wins, and a direction straight down counts as looking north (-z). */
export function groundAxes(
  fx: number,
  fz: number,
): { away: Step; right: Step } {
  const away: Step =
    fx !== 0 && Math.abs(fx) >= Math.abs(fz)
      ? [Math.sign(fx), 0, 0]
      : [0, 0, Math.sign(fz) || -1];
  return { away, right: [-away[2], 0, away[0]] };
}
