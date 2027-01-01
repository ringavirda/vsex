import type { Kind } from "../api";
import type { Look, MeshMode } from "../scene/viewport";
import { KIND_COLOR } from "../scene/viewport";
import { worldName, type Step } from "../state";

export interface Hit {
  shift: boolean;
}

interface Props {
  allBoxes: boolean;
  mesh: MeshMode;
  cut: boolean;
  borders: boolean;
  arrows: boolean;
  legend: boolean;
  off: ReadonlySet<Kind>;
  axes: { away: Step; right: Step };
  hasBox: boolean;
  faces: boolean;
  note: string;
  toast: string;
  status: string;
  onFaces(on: boolean): void;
  onAllBoxes(on: boolean): void;
  onMesh(mode: MeshMode): void;
  onCut(on: boolean): void;
  onBorders(on: boolean): void;
  onArrows(on: boolean): void;
  onKind(kind: Kind): void;
  onStep(d: Step, shift: boolean): void;
  onLook(side: Look): void;
  onFrame(): void;
  onFrameBlock(): void;
}

const LEGEND: { kind: Kind; says: string }[] = [
  { kind: "body", says: "collides, selects" },
  { kind: "collision", says: "collides only" },
  { kind: "selection", says: "selects only" },
  { kind: "control", says: "selects, uses control" },
  { kind: "particle", says: "stops particles" },
];

const hex = (c: number) => `#${c.toString(16).padStart(6, "0")}`;

/** The controls laid over the view: view options, view cube, the move pad and the legend. None edits the document. */
export function ViewOverlays(p: Props) {
  const neg = (v: Step): Step => [-v[0] || 0, -v[1] || 0, -v[2] || 0];
  const pad: { id: string; text: string; d: Step; title: string }[] = [
    { id: "up", text: "^", d: p.axes.away, title: "Up arrow" },
    { id: "left", text: "<", d: neg(p.axes.right), title: "Left arrow" },
    { id: "right", text: ">", d: p.axes.right, title: "Right arrow" },
    { id: "down", text: "v", d: neg(p.axes.away), title: "Down arrow" },
    { id: "pgup", text: "PgUp", d: [0, 1, 0], title: "PageUp" },
    { id: "pgdn", text: "PgDn", d: [0, -1, 0], title: "PageDown" },
  ];
  const seg = (modes: [MeshMode, string][]) =>
    modes.map(([m, label]) => (
      <button
        key={m}
        id={`mesh-${m}`}
        className={p.mesh === m ? "on" : ""}
        onClick={() => p.onMesh(m)}
      >
        {label}
      </button>
    ));
  return (
    <>
      <div className="over" id="viewopts">
        <span>
          Edit{" "}
          <span className="seg">
            <button
              id="edit-boxes"
              className={p.faces ? "" : "on"}
              onClick={() => p.onFaces(false)}
            >
              Boxes
            </button>
            <button
              id="edit-faces"
              className={p.faces ? "on" : ""}
              onClick={() => p.onFaces(true)}
            >
              Faces
            </button>
          </span>
          <kbd>A</kbd>
        </span>
        <span>
          Boxes{" "}
          <span className="seg">
            <button
              id="boxes-game"
              className={p.allBoxes ? "" : "on"}
              onClick={() => p.onAllBoxes(false)}
            >
              Game view
            </button>
            <button
              id="boxes-all"
              className={p.allBoxes ? "on" : ""}
              onClick={() => p.onAllBoxes(true)}
            >
              All boxes
            </button>
          </span>
        </span>
        <span>
          Mesh{" "}
          <span className="seg">
            {seg([
              ["solid", "Solid"],
              ["ghost", "Ghost"],
              ["off", "Off"],
            ])}
          </span>
          <kbd>M</kbd>
        </span>
        <label>
          <input
            id="cut"
            type="checkbox"
            checked={p.cut}
            onChange={(e) => p.onCut(e.target.checked)}
          />
          Cut above layer<kbd>C</kbd>
        </label>
        <label>
          <input
            id="cellborders"
            type="checkbox"
            checked={p.borders}
            onChange={(e) => p.onBorders(e.target.checked)}
          />
          Cell borders<kbd>B</kbd>
        </label>
        <label>
          <input
            id="arrows"
            type="checkbox"
            checked={p.arrows}
            onChange={(e) => p.onArrows(e.target.checked)}
          />
          Move arrows<kbd>G</kbd>
        </label>
        {p.note ? (
          <span className="amber" id="viewnote">
            {p.note}
          </span>
        ) : null}
      </div>

      <div className="over" id="cube">
        <div className="cube">
          <button id="look-top" onClick={() => p.onLook("top")}>
            Top
          </button>
          {(["N", "E", "S", "W"] as Look[]).map((s) => (
            <button key={s} id={`look-${s}`} onClick={() => p.onLook(s)}>
              {s}
            </button>
          ))}
        </div>
        <div className="muted small">
          <button id="frame" onClick={p.onFrame}>
            F frame
          </button>{" "}
          <button id="frameblock" onClick={p.onFrameBlock}>
            Home block
          </button>
        </div>
      </div>

      <div className={`over${p.hasBox ? "" : " idle"}`} id="pad">
        <div className="row">
          <b>Move</b>
          <span className="muted small hint-text">turns with the camera</span>
        </div>
        <div className="padgrid">
          {pad.map((b) => (
            <button
              key={b.id}
              id={`pad-${b.id}`}
              className={`pad-${b.id}`}
              title={b.title}
              disabled={!p.hasBox}
              onClick={(e) => p.onStep(b.d, e.shiftKey)}
            >
              <b>{b.text}</b>
              {worldName(b.d)}
            </button>
          ))}
          <span className="pad-step muted">1/16</span>
        </div>
        <div className="muted small hint-text">
          arrows move, Shift x4, Alt grows, Alt+Shift shrinks
        </div>
      </div>

      {p.legend ? (
        <div className="over" id="legend">
          {LEGEND.map((l) => (
            <div key={l.kind} data-kind={l.kind}>
              <input
                type="checkbox"
                title={`show ${l.kind} boxes`}
                checked={!p.off.has(l.kind)}
                onChange={() => p.onKind(l.kind)}
              />
              <i
                style={{
                  background: hex(KIND_COLOR[l.kind]),
                  opacity: p.off.has(l.kind) ? 0.4 : 1,
                }}
              />
              <b>{l.kind}</b>
              <span className="muted">{l.says}</span>
            </div>
          ))}
        </div>
      ) : null}
      {p.toast ? (
        <div id="toast" role="alert">
          {p.toast}
        </div>
      ) : null}
      <div id="status">{p.status}</div>
    </>
  );
}
