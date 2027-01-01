import * as THREE from "three";
import { OrbitControls } from "three/addons/controls/OrbitControls.js";
import type { Box, DocBox, Kind, Mesh } from "../api";
import { dragSteps, dragValue } from "./drag";
import { faceName, type Face } from "../ops";
import { groundAxes, type Step } from "../state";
import { buildMesh } from "./mesh";

export const KIND_COLOR: Record<Kind, number> = {
  body: 0x4f8fd9,
  collision: 0xd94f4f,
  selection: 0x4fd96b,
  control: 0xe9a23b,
  door: 0xc44fd9,
  particle: 0x4fd9d3,
};

export interface DrawnBox {
  at: [number, number, number];
  /** The kind the box is coloured and filtered by. */
  kind: Kind;
  /** Drawn with a hatched fill: a door leaf that is not the shut one. */
  hatched: boolean;
  box: DocBox;
}

export type MeshMode = "solid" | "ghost" | "off";

/** A cell's faces as the Faces mode draws them: the letters offered and those among them turned on. */
export interface CellFaces {
  at: [number, number, number];
  outer: string;
  on: string;
}

const FACE_ON = 0xffd21f;
const FACE_OFF = 0xc3cbdb;
const FACE_MEANT = 0xffffff;

/** The outward normal of each face letter. */
const FACE_NORMALS: Record<string, [number, number, number]> = {
  n: [0, 0, -1],
  e: [1, 0, 0],
  s: [0, 0, 1],
  w: [-1, 0, 0],
  u: [0, 1, 0],
  d: [0, -1, 0],
};

/** What a click, not a drag, ended on. */
export interface ClickHit {
  /** The nearest box under the cursor, null over none. */
  uid: string | null;
  /** Every box under the cursor, nearest first. */
  under: string[];
  /** The cell of the box, or of the mesh surface or footprint cell under the cursor; null over none. */
  cell: [number, number, number] | null;
  alt: boolean;
  ctrl: boolean;
  shift: boolean;
}

export interface ViewportEvents {
  click(hit: ClickHit): void;
  /** A drag of a face handle ended on a new whole-sixteenth value. */
  face(uid: string, face: Face, value: number): void;
  /** A drag of a move arrow ended on a whole-sixteenth shift. */
  move(uid: string, d: Step): void;
  /** A click ended on a face square of the Faces mode. */
  attach(at: [number, number, number], face: string): void;
  /** The cell under the cursor changed: the cell of the box or of the mesh surface it is over, null over neither. */
  cell(at: [number, number, number] | null): void;
  /** The camera turned. */
  camera(): void;
}

/** Where the camera is: its position and the point it looks at, in blocks. */
export interface CameraPose {
  position: [number, number, number];
  target: [number, number, number];
}

/** Which side of the block the camera stands on, or above it. */
export type Look = "top" | "N" | "E" | "S" | "W";

interface Handle {
  hit: THREE.Mesh[];
  kind: "face" | "arrow";
  axis: 0 | 1 | 2;
  max: boolean;
}

export interface Marks {
  /** The chosen cell, outlined white. */
  chosen: number[] | null;
  /** Every chosen cell, filled blue. */
  set: number[][];
  /** The cell the pointer is over on the footprint map. */
  mapHover: number[] | null;
}

const HANDLE_SIZE = 0.09;
const ARROW = [
  { color: 0xff5a5a, label: "E" },
  { color: 0x5ade6e, label: "Up" },
  { color: 0x5a9cff, label: "S" },
];

const key = (c: number[]) => c.join(",");

/** The three.js scene: the staged mesh, the boxes by kind, the cells and the gizmo of the selected box. */
export class Viewport {
  private renderer = new THREE.WebGLRenderer({
    antialias: true,
    preserveDrawingBuffer: true,
  });
  private scene = new THREE.Scene();
  private camera = new THREE.PerspectiveCamera(45, 1, 0.01, 200);
  private orbit: OrbitControls;
  private meshGroup = new THREE.Group();
  private boxGroup = new THREE.Group();
  private ghostGroup = new THREE.Group();
  private handleGroup = new THREE.Group();
  private faceGroup = new THREE.Group();
  private arrows = false;
  private cellGroup = new THREE.Group();
  private cells: [number, number, number][] = [];
  private showCells = true;
  private meshMode: MeshMode = "solid";
  private hoverUid: string | null = null;
  private hoverCell: [number, number, number] | null = null;
  private hoverFace: string | null = null;
  private marks: Marks = { chosen: null, set: [], mapHover: null };
  private handles: Handle[] = [];
  private selected: DrawnBox | null = null;
  private drag: {
    handle: Handle;
    start: [number, number];
    value: number;
    live: number;
  } | null = null;
  private ray = new THREE.Raycaster();
  private downAt: [number, number] | null = null;
  private frame_ = 0;
  private readout = document.createElement("div");
  private labels = document.createElement("div");
  private labelCells: { el: HTMLElement; at: number[] }[] = [];

  constructor(
    private host: HTMLElement,
    private events: ViewportEvents,
  ) {
    this.scene.background = new THREE.Color(0x20242b);
    this.scene.add(
      this.meshGroup,
      this.cellGroup,
      this.boxGroup,
      this.ghostGroup,
      this.handleGroup,
      this.faceGroup,
    );
    this.scene.add(new THREE.GridHelper(8, 8, 0x555b66, 0x333840));
    this.camera.position.set(4, 3.5, 5);
    host.appendChild(this.renderer.domElement);
    this.readout.className = "readout";
    this.labels.className = "labels";
    host.append(this.labels, this.readout);
    this.orbit = new OrbitControls(this.camera, this.renderer.domElement);
    this.orbit.mouseButtons = {
      LEFT: null,
      MIDDLE: THREE.MOUSE.ROTATE,
      RIGHT: THREE.MOUSE.PAN,
    };
    this.orbit.target.set(0.5, 1, 0.5);
    this.orbit.update();
    this.orbit.addEventListener("change", () => {
      this.draw();
      this.events.camera();
    });
    const el = this.renderer.domElement;
    el.addEventListener("pointerdown", this.onDown);
    el.addEventListener("pointermove", this.onMove);
    el.addEventListener("pointerup", this.onUp);
    el.addEventListener("pointerleave", this.onLeave);
    new ResizeObserver(() => this.resize()).observe(host);
    this.resize();
  }

  dispose(): void {
    cancelAnimationFrame(this.frame_);
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  setMesh(mesh: Mesh): void {
    this.meshGroup.clear();
    this.meshGroup.add(buildMesh(mesh.quads, () => this.applyMeshMode()));
    this.renderer.domElement.dataset.quads = String(mesh.quads.length);
    this.applyMeshMode();
  }

  /** Draws the mesh solid, ghosted to a third of its opacity, or not at all. */
  setMeshMode(mode: MeshMode): void {
    this.meshMode = mode;
    this.renderer.domElement.dataset.meshMode = mode;
    this.applyMeshMode();
  }

  private applyMeshMode(): void {
    this.meshGroup.visible = this.meshMode !== "off";
    this.meshGroup.traverse((o) => {
      if (!(o instanceof THREE.Mesh)) return;
      const m = o.material as THREE.MeshBasicMaterial;
      m.transparent = this.meshMode === "ghost";
      const ghost = this.faceGroup.children.length ? 0.2 : 0.3;
      m.opacity = this.meshMode === "ghost" ? ghost : 1;
      m.depthWrite = this.meshMode !== "ghost";
      m.needsUpdate = true;
    });
    this.draw();
  }

  /** Hides everything above a layer: the mesh, the boxes, the cells. Null shows all. */
  setCut(layer: number | null): void {
    this.renderer.clippingPlanes =
      layer == null
        ? []
        : [new THREE.Plane(new THREE.Vector3(0, -1, 0), layer + 1)];
    this.renderer.domElement.dataset.cut = String(layer ?? "");
    this.draw();
  }

  /** Draws the boxes as outlines, the selected and the hovered one filled; boxes of a kind in `off` are left out. */
  setBoxes(
    boxes: DrawnBox[],
    selected: string | null,
    off: ReadonlySet<Kind>,
  ): void {
    this.boxGroup.clear();
    this.selected = null;
    for (const d of boxes) {
      if (off.has(d.kind)) continue;
      const isSel = d.box.uid === selected;
      if (isSel) this.selected = d;
      this.boxGroup.add(boxObject(d, isSel));
    }
    this.fill();
    this.setHandles();
    this.setCellGroup();
    this.draw();
  }

  /** Draws boxes as grey dashed outlines under the real ones; none clears them. */
  setGhosts(boxes: DrawnBox[]): void {
    this.ghostGroup.clear();
    for (const d of boxes) {
      const geo = boxGeometry(d.box.box);
      const line = new THREE.LineSegments(
        new THREE.EdgesGeometry(geo),
        new THREE.LineDashedMaterial({
          color: 0xb0b6c0,
          dashSize: 0.04,
          gapSize: 0.03,
          depthTest: false,
        }),
      );
      line.computeLineDistances();
      line.position.copy(centreOf(d.at, d.box.box));
      line.renderOrder = 5;
      this.ghostGroup.add(line);
    }
    this.renderer.domElement.dataset.ghosts = String(boxes.length);
    this.draw();
  }

  /** Shows or hides the selected box's move arrows; the face handles stay. */
  setArrows(on: boolean): void {
    this.arrows = on;
    this.setHandles();
    this.draw();
  }

  /** Draws each footprint cell as a wire cube when `show`; the marked cells are lit. */
  setCells(cells: [number, number, number][], show: boolean): void {
    this.cells = cells;
    this.showCells = show;
    this.setCellGroup();
    this.draw();
  }

  /** Draws a framed square on every offered face, the one under the pointer lit; an empty list takes them away. */
  setFaces(cells: CellFaces[]): void {
    this.faceGroup.clear();
    for (const c of cells)
      for (const l of c.outer)
        this.faceGroup.add(faceSquare(c.at, l, c.on.includes(l)));
    this.renderer.domElement.dataset.faces = String(
      this.faceGroup.children.length,
    );
    this.lightFace();
    this.applyMeshMode();
  }

  /** The face square the pointer is on, past what the cut hides; squares turned away from the camera are passed. */
  private faceOnRay(): THREE.Object3D | null {
    return (
      this.ray
        .intersectObjects(this.faceGroup.children, false)
        .find((h) =>
          this.renderer.clippingPlanes.every(
            (c) => c.distanceToPoint(h.point) >= 0,
          ),
        )?.object ?? null
    );
  }

  private lightFace(): void {
    for (const s of this.faceGroup.children)
      paintFace(s as THREE.Mesh, faceKey(s) === this.hoverFace);
    const el = this.renderer.domElement;
    el.dataset.hoverFace = this.hoverFace ?? "";
    el.style.cursor = this.hoverFace ? "pointer" : "";
  }

  /** Marks the chosen cell, the chosen set and the cell the map's pointer is over. */
  setMarks(marks: Marks): void {
    this.marks = marks;
    this.setCellGroup();
    this.draw();
  }

  /** The world axis closest to the camera's view direction on the ground, and the one to its right, each a step of one
   * along x or z; arrow keys move along these so that Up is away from the viewer whatever the camera's turn. */
  groundAxes(): { away: Step; right: Step } {
    const f = this.forward();
    return groundAxes(f.x, f.z);
  }

  /** The camera's view direction on the ground, not normalised. */
  forwardGround(): [number, number] {
    const f = this.forward();
    return [f.x, f.z];
  }

  private forward(): THREE.Vector3 {
    const f = new THREE.Vector3();
    this.camera.getWorldDirection(f);
    return f;
  }

  getCamera(): CameraPose {
    return {
      position: this.camera.position.toArray(),
      target: this.orbit.target.toArray(),
    };
  }

  setCamera(pose: CameraPose): void {
    this.camera.position.fromArray(pose.position);
    this.orbit.target.fromArray(pose.target);
    this.orbit.update();
    this.draw();
  }

  /** Puts the camera on a side of the target, or above it, at the distance it has now. */
  look(side: Look): void {
    const t = this.orbit.target;
    const d = Math.max(2, this.camera.position.distanceTo(t));
    const e = 0.45;
    const at: Record<Look, [number, number, number]> = {
      top: [0, 1, 0.001],
      N: [0, e, -1],
      E: [1, e, 0],
      S: [0, e, 1],
      W: [-1, e, 0],
    };
    const v = new THREE.Vector3(...at[side]).normalize().multiplyScalar(d);
    this.camera.position.copy(t).add(v);
    this.orbit.update();
    this.draw();
  }

  /** Aims the camera at a box in blocks, keeping its direction; the distance fits the box. */
  frame(min: [number, number, number], max: [number, number, number]): void {
    const box = new THREE.Box3(
      new THREE.Vector3(...min),
      new THREE.Vector3(...max),
    );
    const c = box.getCenter(new THREE.Vector3());
    const r = box.getSize(new THREE.Vector3()).length() / 2;
    const dir = this.forward();
    const dist = Math.max(1.6, r * 2.6);
    this.orbit.target.copy(c);
    this.camera.position.copy(c).addScaledVector(dir, -dist);
    this.orbit.update();
    this.draw();
  }

  /** The nearest footprint cell the ray enters, for a cell with nothing drawn in it; null when it misses them all. */
  private cellOnRay(): [number, number, number] | null {
    let best: [number, number, number] | null = null;
    let bestD = Infinity;
    const at = new THREE.Vector3();
    for (const c of this.cells) {
      const box = new THREE.Box3(
        new THREE.Vector3(c[0], c[1], c[2]),
        new THREE.Vector3(c[0] + 1, c[1] + 1, c[2] + 1),
      );
      if (!this.ray.ray.intersectBox(box, at)) continue;
      const d = at.distanceTo(this.ray.ray.origin);
      if (d < bestD) {
        bestD = d;
        best = c;
      }
    }
    return best;
  }

  private setCellGroup(): void {
    this.cellGroup.clear();
    this.labels.replaceChildren();
    this.labelCells = [];
    const m = this.marks;
    const inSet = new Set(m.set.map(key));
    const edges = new THREE.EdgesGeometry(new THREE.BoxGeometry(1, 1, 1));
    const fillGeo = new THREE.BoxGeometry(1, 1, 1);
    const lit = new Map<string, number>();
    for (const k of inSet) lit.set(k, 0x6aa8ff);
    if (this.selected) lit.set(key(this.selected.at), 0xffffff);
    if (m.chosen) lit.set(key(m.chosen), 0xffffff);
    if (m.mapHover) lit.set(key(m.mapHover), 0xffd54a);
    if (this.hoverCell) lit.set(key(this.hoverCell), 0xffd54a);
    const all = new Map<string, number[]>(
      this.cells.map((c) => [key(c), c as number[]]),
    );
    if (this.hoverCell) all.set(key(this.hoverCell), this.hoverCell);
    for (const [k, c] of all) {
      if (!this.showCells && !lit.has(k)) continue;
      const color = lit.get(k);
      const line = new THREE.LineSegments(
        edges,
        new THREE.LineBasicMaterial({
          color: color ?? 0x59606c,
          transparent: color === undefined,
          opacity: color === undefined ? 0.5 : 1,
        }),
      );
      line.position.set(c[0] + 0.5, c[1] + 0.5, c[2] + 0.5);
      this.cellGroup.add(line);
      if (inSet.has(k)) {
        const fill = new THREE.Mesh(
          fillGeo,
          new THREE.MeshBasicMaterial({
            color: 0x4f8fd9,
            transparent: true,
            opacity: 0.12,
            depthWrite: false,
          }),
        );
        fill.position.copy(line.position);
        this.cellGroup.add(fill);
      }
    }
    const over = this.hoverCell ?? m.mapHover;
    if (over && key(over) !== (m.chosen ? key(m.chosen) : ""))
      this.addLabel(over, `${over.join(", ")}`, "hover");
  }

  private addLabel(at: number[], text: string, which: string): void {
    const el = document.createElement("div");
    el.className = `cell-label ${which}`;
    el.textContent = text;
    this.labels.append(el);
    this.labelCells.push({ el, at });
  }

  private fill(): void {
    for (const g of this.boxGroup.children) {
      const mesh = g.children[0] as THREE.Mesh;
      const mat = mesh.material as THREE.MeshBasicMaterial;
      const uid = g.userData.uid as string;
      const hatched = g.userData.hatched as boolean;
      mat.opacity =
        uid === this.selected?.box.uid
          ? hatched
            ? 0.75
            : 0.35
          : uid === this.hoverUid
            ? hatched
              ? 0.65
              : 0.22
            : hatched
              ? 0.45
              : 0;
    }
  }

  /** The pixel position of a world point. */
  private project(p: THREE.Vector3): [number, number] {
    const v = p.clone().project(this.camera);
    const r = this.renderer.domElement.getBoundingClientRect();
    return [((v.x + 1) / 2) * r.width, ((1 - v.y) / 2) * r.height];
  }

  private worldBox(d: DrawnBox, b: Box = d.box.box): THREE.Box3 {
    const [x, y, z] = d.at;
    return new THREE.Box3(
      new THREE.Vector3(x + b[0] / 16, y + b[1] / 16, z + b[2] / 16),
      new THREE.Vector3(x + b[3] / 16, y + b[4] / 16, z + b[5] / 16),
    );
  }

  private setHandles(live?: Box, shift?: Step): void {
    this.handleGroup.clear();
    this.handles = [];
    if (!this.selected) return;
    const wb = this.worldBox(this.selected, live);
    if (shift) wb.translate(new THREE.Vector3(...shift).divideScalar(16));
    const c = wb.getCenter(new THREE.Vector3());
    for (const axis of [0, 1, 2] as const) {
      for (const max of [false, true]) {
        const p = c.clone();
        p.setComponent(
          axis,
          max ? wb.max.getComponent(axis) : wb.min.getComponent(axis),
        );
        const mesh = new THREE.Mesh(
          new THREE.BoxGeometry(HANDLE_SIZE, HANDLE_SIZE, HANDLE_SIZE),
          new THREE.MeshBasicMaterial({ color: 0xffffff, depthTest: false }),
        );
        mesh.renderOrder = 10;
        mesh.position.copy(p);
        this.handleGroup.add(mesh);
        this.handles.push({ hit: [mesh], kind: "face", axis, max });
      }
    }
    if (!this.arrows) return;
    for (const axis of [0, 1, 2] as const) {
      const reach = wb.max.getComponent(axis) - c.getComponent(axis);
      const len = reach + 0.28;
      const dir = new THREE.Vector3();
      dir.setComponent(axis, 1);
      const mat = new THREE.MeshBasicMaterial({
        color: ARROW[axis].color,
        depthTest: false,
      });
      const shaft = new THREE.Mesh(
        new THREE.CylinderGeometry(0.014, 0.014, len, 8),
        mat,
      );
      const head = new THREE.Mesh(new THREE.ConeGeometry(0.05, 0.12, 12), mat);
      const q = new THREE.Quaternion().setFromUnitVectors(
        new THREE.Vector3(0, 1, 0),
        dir,
      );
      for (const m of [shaft, head]) {
        m.quaternion.copy(q);
        m.renderOrder = 11;
      }
      shaft.position.copy(c).addScaledVector(dir, len / 2);
      head.position.copy(c).addScaledVector(dir, len + 0.06);
      const tag = letterSprite(ARROW[axis].label, ARROW[axis].color);
      tag.position.copy(c).addScaledVector(dir, len + 0.2);
      this.handleGroup.add(shaft, head, tag);
      this.handles.push({
        hit: [shaft, head],
        kind: "arrow",
        axis,
        max: true,
      });
    }
  }

  private pointer(e: PointerEvent): [number, number] {
    const r = this.renderer.domElement.getBoundingClientRect();
    return [e.clientX - r.left, e.clientY - r.top];
  }

  private aim(p: [number, number]): void {
    const r = this.renderer.domElement.getBoundingClientRect();
    this.ray.setFromCamera(
      new THREE.Vector2((p[0] / r.width) * 2 - 1, 1 - (p[1] / r.height) * 2),
      this.camera,
    );
  }

  private boxHits(p: [number, number]): THREE.Intersection[] {
    this.aim(p);
    return this.ray
      .intersectObjects(this.boxGroup.children, true)
      .filter((h) => h.object instanceof THREE.Mesh);
  }

  /** The cell under the pointer: the cell of the box, else of the mesh surface, else of the footprint cell on the ray. */
  private cellAtPoint(
    hit: THREE.Intersection | undefined,
  ): [number, number, number] | null {
    if (hit) return hit.object.parent?.userData.at ?? null;
    const m = this.ray.intersectObject(this.meshGroup, true)[0];
    if (m)
      return [
        Math.floor(m.point.x),
        Math.floor(m.point.y),
        Math.floor(m.point.z),
      ];
    return this.cellOnRay();
  }

  private track(p: [number, number]): void {
    const hit = this.boxHits(p)[0];
    const uid =
      (hit?.object.parent?.userData.uid as string | undefined) ?? null;
    const face = this.faceOnRay();
    const cell =
      (face?.userData.at as [number, number, number] | undefined) ??
      this.cellAtPoint(hit);
    const same = cell?.join(",") === this.hoverCell?.join(",");
    const meant = face ? faceKey(face) : null;
    if (uid === this.hoverUid && same && meant === this.hoverFace) return;
    this.hoverFace = meant;
    this.lightFace();
    this.hoverUid = uid;
    this.hoverCell = cell;
    this.fill();
    this.setCellGroup();
    this.events.cell(cell);
    this.draw();
  }

  private onDown = (e: PointerEvent): void => {
    if (e.button !== 0) return;
    const p = this.pointer(e);
    this.downAt = p;
    this.aim(p);
    const hit = this.ray.intersectObjects(
      this.handles.flatMap((h) => h.hit),
    )[0];
    if (!hit || !this.selected) return;
    const handle = this.handles.find((h) =>
      h.hit.includes(hit.object as THREE.Mesh),
    )!;
    const value =
      handle.kind === "face"
        ? this.selected.box.box[handle.axis + (handle.max ? 3 : 0)]
        : 0;
    this.drag = { handle, start: p, value, live: value };
    this.orbit.enabled = false;
    this.renderer.domElement.setPointerCapture(e.pointerId);
  };

  private onLeave = (): void => {
    if (this.drag || (this.hoverUid === null && this.hoverCell === null))
      return;
    this.hoverFace = null;
    this.lightFace();
    this.hoverUid = null;
    this.hoverCell = null;
    this.fill();
    this.setCellGroup();
    this.events.cell(null);
    this.draw();
  };

  private onMove = (e: PointerEvent): void => {
    const p = this.pointer(e);
    if (!this.drag || !this.selected) {
      this.track(p);
      return;
    }
    const { handle, start, value } = this.drag;
    const a = this.selected;
    const origin = this.worldBox(a).getCenter(new THREE.Vector3());
    const step = new THREE.Vector3();
    step.setComponent(handle.axis, 1 / 16);
    const s0 = this.project(origin);
    const s1 = this.project(origin.clone().add(step));
    const delta: [number, number] = [p[0] - start[0], p[1] - start[1]];
    const axis: [number, number] = [s1[0] - s0[0], s1[1] - s0[1]];
    const name = "xyz"[handle.axis];
    let box = [...a.box.box] as Box;
    let shift: Step | undefined;
    if (handle.kind === "arrow") {
      const steps = dragSteps(delta, axis);
      this.drag.live = steps;
      shift = [0, 0, 0];
      shift[handle.axis] = steps;
      box = box.map((v, i) => v + shift![i % 3]) as Box;
      this.showReadout(`${name} ${steps >= 0 ? "+" : ""}${steps}`, p);
    } else {
      const live = dragValue(value, delta, axis);
      this.drag.live = live;
      box[handle.axis + (handle.max ? 3 : 0)] = live;
      this.showReadout(
        `${faceName(handle.axis, handle.max)} = ${live} (${live - value >= 0 ? "+" : ""}${live - value})`,
        p,
      );
    }
    this.boxGroup.clear();
    this.boxGroup.add(boxObject({ ...a, box: { ...a.box, box } }, true));
    this.setHandles(box);
    this.draw();
  };

  private showReadout(text: string, p: [number, number]): void {
    this.readout.textContent = text;
    this.readout.style.display = "block";
    this.readout.style.left = `${p[0] + 14}px`;
    this.readout.style.top = `${p[1] + 14}px`;
  }

  private onUp = (e: PointerEvent): void => {
    if (e.button !== 0) return;
    const p = this.pointer(e);
    this.readout.style.display = "none";
    if (this.drag && this.selected) {
      const { handle, live, value } = this.drag;
      this.drag = null;
      this.orbit.enabled = true;
      if (live !== value) {
        const uid = this.selected.box.uid;
        if (handle.kind === "arrow") {
          const d: Step = [0, 0, 0];
          d[handle.axis] = live;
          this.events.move(uid, d);
        } else this.events.face(uid, faceName(handle.axis, handle.max), live);
      } else this.setBoxesFromSelected();
      return;
    }
    if (
      this.downAt &&
      Math.hypot(p[0] - this.downAt[0], p[1] - this.downAt[1]) < 4
    ) {
      this.aim(p);
      const face = this.faceOnRay();
      if (face) {
        this.downAt = null;
        this.events.attach(face.userData.at, face.userData.face);
        return;
      }
      const hits = this.boxHits(p);
      const under: string[] = [];
      for (const h of hits) {
        const uid = h.object.parent?.userData.uid as string;
        if (!under.includes(uid)) under.push(uid);
      }
      this.events.click({
        uid: under[0] ?? null,
        under,
        cell: this.cellAtPoint(hits[0]),
        alt: e.altKey,
        ctrl: e.ctrlKey || e.metaKey,
        shift: e.shiftKey,
      });
    }
    this.downAt = null;
  };

  private setBoxesFromSelected(): void {
    if (this.selected) this.setHandles();
    this.draw();
  }

  private resize(): void {
    const w = this.host.clientWidth || 800;
    const h = this.host.clientHeight || 600;
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    this.draw();
  }

  private draw(): void {
    cancelAnimationFrame(this.frame_);
    this.frame_ = requestAnimationFrame(() => {
      this.renderer.render(this.scene, this.camera);
      for (const l of this.labelCells) {
        const [px, py] = this.project(
          new THREE.Vector3(l.at[0] + 0.5, l.at[1] + 1, l.at[2] + 0.5),
        );
        l.el.style.left = `${px}px`;
        l.el.style.top = `${py - 6}px`;
      }
      const d = this.renderer.domElement.dataset;
      d.boxes = JSON.stringify(
        this.boxGroup.children.map((g) => ({
          uid: g.userData.uid as string,
          kind: g.userData.kind as string,
          hatched: g.userData.hatched as boolean,
          at: this.project(g.position),
        })),
      );
      d.textured = String(
        this.meshGroup.children.flatMap((g) =>
          g.children.filter(
            (m) =>
              ((m as THREE.Mesh).material as THREE.MeshBasicMaterial).map !=
              null,
          ),
        ).length,
      );
      d.handles = JSON.stringify(
        this.handles
          .filter((h) => h.kind === "face")
          .map((h) => ({
            face: faceName(h.axis, h.max),
            at: this.project(h.hit[0].position),
          })),
      );
      d.arrows = JSON.stringify(
        this.handles
          .filter((h) => h.kind === "arrow")
          .map((h) => ({
            axis: "xyz"[h.axis],
            at: this.project(h.hit[1].position),
          })),
      );
      d.labels = JSON.stringify(this.labelCells.map((l) => l.el.textContent));
    });
  }
}

function boxGeometry(b: number[]): THREE.BoxGeometry {
  return new THREE.BoxGeometry(
    (b[3] - b[0]) / 16,
    (b[4] - b[1]) / 16,
    (b[5] - b[2]) / 16,
  );
}

function centreOf(at: number[], b: number[]): THREE.Vector3 {
  return new THREE.Vector3(
    at[0] + (b[0] + b[3]) / 32,
    at[1] + (b[1] + b[4]) / 32,
    at[2] + (b[2] + b[5]) / 32,
  );
}

function letterSprite(text: string, color: number): THREE.Sprite {
  const c = document.createElement("canvas");
  c.width = c.height = 64;
  const g = c.getContext("2d")!;
  g.fillStyle = "#181b20";
  g.beginPath();
  g.arc(32, 32, 28, 0, Math.PI * 2);
  g.fill();
  g.lineWidth = 4;
  g.strokeStyle = `#${color.toString(16).padStart(6, "0")}`;
  g.stroke();
  g.fillStyle = g.strokeStyle;
  g.font = "bold 26px sans-serif";
  g.textAlign = "center";
  g.textBaseline = "middle";
  g.fillText(text, 32, 34);
  const s = new THREE.Sprite(
    new THREE.SpriteMaterial({
      map: new THREE.CanvasTexture(c),
      depthTest: false,
    }),
  );
  s.scale.set(0.2, 0.2, 1);
  s.renderOrder = 12;
  return s;
}

const hatchTextures = new Map<number, THREE.Texture>();

function hatchTexture(color: number): THREE.Texture {
  const have = hatchTextures.get(color);
  if (have) return have;
  const c = document.createElement("canvas");
  c.width = c.height = 16;
  const g = c.getContext("2d")!;
  g.strokeStyle = `#${color.toString(16).padStart(6, "0")}`;
  g.lineWidth = 3;
  g.beginPath();
  g.moveTo(-2, 18);
  g.lineTo(18, -2);
  g.moveTo(-10, 18);
  g.lineTo(10, -2);
  g.moveTo(6, 18);
  g.lineTo(26, -2);
  g.stroke();
  const t = new THREE.CanvasTexture(c);
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.repeat.set(3, 3);
  hatchTextures.set(color, t);
  return t;
}

function boxObject(d: DrawnBox, selected: boolean): THREE.Object3D {
  const b = d.box.box;
  const geo = boxGeometry(b);
  const color = KIND_COLOR[d.kind];
  const g = new THREE.Group();
  g.userData.uid = d.box.uid;
  g.userData.at = d.at;
  g.userData.kind = d.kind;
  g.userData.hatched = d.hatched;
  g.position.copy(centreOf(d.at, b));
  const edges = new THREE.EdgesGeometry(geo);
  const parts: THREE.Object3D[] = [
    new THREE.Mesh(
      geo,
      new THREE.MeshBasicMaterial({
        color: d.hatched ? 0xffffff : color,
        map: d.hatched ? hatchTexture(color) : null,
        transparent: true,
        opacity: selected ? 0.35 : d.hatched ? 0.45 : 0,
        depthWrite: false,
      }),
    ),
    new THREE.LineSegments(
      edges,
      new THREE.LineBasicMaterial({ color: selected ? 0xffffff : color }),
    ),
  ];
  if (selected) {
    const dashed = new THREE.LineSegments(
      edges,
      new THREE.LineDashedMaterial({
        color: 0xffffff,
        dashSize: 0.04,
        gapSize: 0.03,
        depthTest: false,
        transparent: true,
        opacity: 0.7,
      }),
    );
    dashed.computeLineDistances();
    dashed.renderOrder = 9;
    parts.push(dashed);
  }
  g.add(...parts);
  return g;
}

function faceKey(square: THREE.Object3D): string {
  return `${square.userData.at.join(",")}/${square.userData.face}`;
}

/** A square of side 0.8 with a band along its edge; both are seen from the front only, a thin line from either side. */
function faceSquare(
  at: [number, number, number],
  face: string,
  on: boolean,
): THREE.Mesh {
  const normal = new THREE.Vector3(...FACE_NORMALS[face]);
  const flat = () =>
    new THREE.MeshBasicMaterial({ transparent: true, depthWrite: false });
  const square = new THREE.Mesh(new THREE.PlaneGeometry(0.8, 0.8), flat());
  square.position
    .set(at[0] + 0.5, at[1] + 0.5, at[2] + 0.5)
    .addScaledVector(normal, 0.505);
  square.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, 1), normal);
  const band = new THREE.Mesh(
    new THREE.RingGeometry(0.4 * Math.SQRT2 - 0.06, 0.4 * Math.SQRT2, 4, 1),
    flat(),
  );
  band.rotation.z = Math.PI / 4;
  const line = new THREE.LineSegments(
    new THREE.EdgesGeometry(square.geometry),
    new THREE.LineBasicMaterial({ transparent: true, opacity: 0.2 }),
  );
  square.add(band, line);
  square.renderOrder = 5;
  band.renderOrder = 6;
  line.renderOrder = 6;
  square.userData = { at, face, on };
  paintFace(square, false);
  return square;
}

function paintFace(square: THREE.Mesh, meant: boolean): void {
  const on = square.userData.on as boolean;
  const [band, line] = square.children as [THREE.Mesh, THREE.LineSegments];
  const fill = square.material as THREE.MeshBasicMaterial;
  fill.color.set(on ? FACE_ON : FACE_OFF);
  fill.opacity = meant ? 0.8 : on ? 0.3 : 0.12;
  (band.material as THREE.MeshBasicMaterial).color.set(
    meant ? FACE_MEANT : on ? FACE_ON : FACE_OFF,
  );
  (line.material as THREE.LineBasicMaterial).color.set(on ? FACE_ON : FACE_OFF);
}
