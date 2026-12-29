import type { Box, ControlInfo, DocBox, DocCell, Kind } from "./api";

export type Switch = "collides" | "selects" | "particles";

export const SWITCHES: { id: Switch; label: string; short: string }[] = [
  { id: "collides", label: "Collides", short: "C" },
  { id: "selects", label: "Selects", short: "S" },
  { id: "particles", label: "Stops particles", short: "P" },
];

/** The leaf of a door control's box the page offers; `opening` exists only on boxes that already have it. */
export type Shown = "shut" | "open" | "opening";

export interface Role {
  /** The control id the box belongs to, null for the block. */
  control: string | null;
  collides: boolean;
  selects: boolean;
  particles: boolean;
  /** The door leaf, null when the control is not a door. */
  shown: Shown | null;
}

/** The controls a box can belong to: those of a moving part follow a pose and are listed, not chosen. */
export const belongsTo = (controls: ControlInfo[]): ControlInfo[] =>
  controls.filter((c) => !c.tracked);

export const isDoor = (controls: ControlInfo[], id: string | null): boolean =>
  id != null && controls.find((c) => c.id === id)?.kind === "door";

/** The three switches, the control and the door leaf of a box of the document. */
export const roleOf = (box: DocBox): Role => ({
  control: box.control,
  collides: box.collides,
  selects: box.selects,
  particles: box.particles,
  shown: box.kind === "door" ? ((box.leaf ?? "shut") as Shown) : null,
});

/** Why a switch cannot be changed, null when it can: a door's position sets what it collides with and selects, a
 * control's box selects, and a block's box keeps one switch on. */
export function lockedBy(
  controls: ControlInfo[],
  role: Role,
  sw: Switch,
): string | null {
  if (isDoor(controls, role.control))
    return sw === "particles" ? null : "set by the door's position";
  if (role.control != null && sw === "selects")
    return "a control's box selects";
  if (
    role.control == null &&
    role[sw] &&
    !SWITCHES.some((s) => s.id !== sw && role[s.id])
  )
    return "a box collides, selects or stops particles";
  return null;
}

/** The role a change of control leads to: a control's box selects; a door control starts shut. */
export function withControl(
  controls: ControlInfo[],
  role: Role,
  control: string | null,
): Role {
  if (isDoor(controls, control))
    return { ...role, control, shown: role.shown ?? "shut" };
  return {
    ...role,
    control,
    selects: control != null ? true : role.selects,
    shown: null,
  };
}

/** The short form of a box's switches, a dash for each one off, and a door leaf's position after them. */
export const kindText = (box: DocBox): string =>
  SWITCHES.map((s) => (box[s.id] ? s.short : "-")).join(" ") +
  (box.kind === "door" ? ` ${box.leaf ?? "shut"}` : "");

/** What the game does with a box of this role. */
export function says(role: Role, openCollides: boolean): string {
  if (role.shown === "shut")
    return "collides and selects while the door is shut";
  if (role.shown === "open")
    return openCollides
      ? "selects, and collides while the door is open"
      : "selects while the door is open; collides only with the open collides tick";
  if (role.shown === "opening") return "plan only, not used in game";
  const parts = [
    role.collides ? "collides" : "",
    role.selects ? "selects" : "",
    role.particles && role.collides
      ? "particles follow its collision"
      : role.particles
        ? "stops particles"
        : role.collides
          ? "particles pass through it"
          : "",
  ].filter(Boolean);
  return parts.join(", ") || "does nothing";
}

/** The kind a box draws as: a door's boxes take the colour of what the game does with that position. */
export function drawKind(box: DocBox, cell: DocCell | undefined): Kind {
  if (box.kind !== "door") return box.kind;
  if (box.leaf === "shut") return "body";
  if (box.leaf === "open")
    return cell?.doors.find((d) => d.control === box.control)?.openCollides
      ? "body"
      : "control";
  return "selection";
}

const FACES = [
  "west face",
  "bottom face",
  "north face",
  "east face",
  "top face",
  "south face",
];

/** The "reaches 7/16 past the west face" lines of a box that leaves its cell. */
export function reaches(box: Box | number[]): string[] {
  const out: string[] = [];
  for (let i = 0; i < 6; i++) {
    const past = i < 3 ? -box[i] : box[i] - 16;
    if (past > 0) out.push(`reaches ${past}/16 past the ${FACES[i]}`);
  }
  return out;
}
