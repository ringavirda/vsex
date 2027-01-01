import { useEffect, useRef } from "react";
import type {
  ComposedCell,
  ControlInfo,
  ControlState,
  DocBox,
  DocCell,
  Finding,
  Upgrade,
} from "../api";
import {
  SWITCHES,
  drawKind,
  isDoor,
  kindText,
  lockedBy,
  reaches,
  roleOf,
  says,
  type Role,
  type Shown,
  withControl,
} from "../role";
import { KIND_COLOR } from "../scene/viewport";
import {
  type Built,
  goneFrom,
  hiddenBy,
  ownBox,
  sizeText,
  stageLabel,
} from "../state";

interface Props {
  /** The cell actions, shown under the cell header when the cells column is folded away. */
  actions: React.ReactNode;
  cell: DocCell | undefined;
  composed: ComposedCell | undefined;
  /** What the Faces mode says of the chosen cell; null outside the mode. */
  faceLine: string | null;
  selected: DocBox | null;
  controls: ControlInfo[];
  stage: Built;
  stageNames: string[];
  /** The refit whose boxes the edits go to, null for the base build. */
  editing: Upgrade | null;
  states: Record<string, ControlState>;
  /** The chosen set holds a cell other than the selected box's own. */
  hasTargets: boolean;
  readOnly: boolean;
  geoError: string;
  findings: Finding[];
  findingsOpen: boolean;
  onFindings(open: boolean): void;
  onSelect(uid: string): void;
  onDelete(): void;
  /** `rebind` also sets the control and door leaf; else only the switches change. */
  onRole(role: Role, rebind: boolean): void;
  onDoorFlag(on: boolean): void;
  onBox(box: number[]): void;
  onUntil(until: number | null): void;
  onCopyTo(): void;
  onMoveTo(): void;
  onCopy(): void;
  onFinding(uid: string): void;
}

const swatch = (kind: Parameters<typeof drawKind>[0]["kind"]) => (
  <span
    className="sw"
    style={{ background: `#${KIND_COLOR[kind].toString(16).padStart(6, "0")}` }}
  />
);

const AXES = [
  { name: "x", dir: "W to E" },
  { name: "y", dir: "down to up" },
  { name: "z", dir: "N to S" },
];

const REPEAT_DELAY = 400;
const REPEAT_EVERY = 90;

function Step(p: {
  id: string;
  sign: 1 | -1;
  disabled: boolean;
  current(): number;
  onSet(v: number): void;
}) {
  const timers = useRef<{ wait?: number; tick?: number }>({});
  const stop = () => {
    window.clearTimeout(timers.current.wait);
    window.clearInterval(timers.current.tick);
  };
  useEffect(() => stop, []);
  const press = (e: React.PointerEvent) => {
    if (e.button !== 0) return;
    const by = p.sign * (e.shiftKey ? 4 : 1);
    let next = p.current() + by;
    p.onSet(next);
    stop();
    timers.current.wait = window.setTimeout(() => {
      timers.current.tick = window.setInterval(() => {
        next += by;
        p.onSet(next);
      }, REPEAT_EVERY);
    }, REPEAT_DELAY);
  };
  return (
    <button
      type="button"
      id={p.id}
      className="step"
      disabled={p.disabled}
      aria-label={p.sign > 0 ? "plus" : "minus"}
      onPointerDown={press}
      onPointerUp={stop}
      onPointerLeave={stop}
      onPointerCancel={stop}
      onClick={(e) => {
        if (e.detail === 0)
          p.onSet(p.current() + p.sign * (e.shiftKey ? 4 : 1));
      }}
    >
      {p.sign > 0 ? "+" : "\u2212"}
    </button>
  );
}

function Num(p: {
  id: string;
  value: number;
  disabled: boolean;
  onSet(v: number): void;
}) {
  const latest = useRef(p.value);
  latest.current = p.value;
  const step = (sign: 1 | -1) => (
    <Step
      id={`${p.id}-${sign > 0 ? "plus" : "minus"}`}
      sign={sign}
      disabled={p.disabled}
      current={() => latest.current}
      onSet={p.onSet}
    />
  );
  return (
    <span className="stepper">
      {step(-1)}
      <input
        key={`${p.id}/${p.value}`}
        id={p.id}
        type="number"
        step={1}
        disabled={p.disabled}
        defaultValue={p.value}
        onKeyDown={(e) => {
          if (e.key === "Enter") e.currentTarget.blur();
          if (e.shiftKey && (e.key === "ArrowUp" || e.key === "ArrowDown")) {
            e.preventDefault();
            e.currentTarget.value = String(
              Number(e.currentTarget.value) + (e.key === "ArrowUp" ? 4 : -4),
            );
          }
        }}
        onBlur={(e) => {
          const v = Number(e.currentTarget.value);
          if (e.currentTarget.value === "" || v === p.value) return;
          p.onSet(v);
        }}
      />
      {step(1)}
    </span>
  );
}

/** What is chosen: the cell with its boxes, and the selected box's role, geometry and copy to cells. */
export function Inspector(p: Props) {
  const { cell, selected, controls } = p;
  const foreign = selected !== null && !ownBox(selected, p.editing);
  const off = p.readOnly || foreign;
  if (!cell) return <aside id="inspector" />;
  const index = selected
    ? cell.boxes.findIndex((b) => b.uid === selected.uid)
    : -1;
  const role = selected ? roleOf(selected) : null;
  const door = role ? isDoor(controls, role.control) : false;
  const ctl = controls.find((c) => c.id === role?.control);
  const collides =
    cell.doors.find((d) => d.control === role?.control)?.openCollides ?? false;
  const gone = selected ? goneFrom(selected, p.stageNames, p.editing) : [];
  const short = (stage: number) =>
    stageLabel(p.stageNames, stage).split("/").at(-1);
  const box = selected?.box ?? [];
  const six = `[${box.join(", ")}]`;
  const game = p.composed
    ? `in game now: collides ${p.composed.collision.length}, selects ${p.composed.selection.length}, particles ${p.composed.particle.length}`
    : "";
  return (
    <aside id="inspector">
      {p.faceLine != null ? (
        <section>
          <h3>Faces</h3>
          <p id="faceline">{p.faceLine}</p>
          <p className="muted small">
            Click a square: yellow takes a block, grey does not.
          </p>
        </section>
      ) : null}
      <section>
        <div className="cellhead">
          <h3 id="cellhead">Cell {cell.at.join(", ")}</h3>
          <span className="badge" id="badge">
            {cell.pinned ? "edited" : "generated"}
          </span>
        </div>
        <div className="foldactions">{p.actions}</div>
        <div className="muted" id="ingame">
          {game}
        </div>
        {cell.boxes.length === 0 ? (
          <div className="placeholder" id="nobox">
            <b>No boxes.</b> The game gives this cell no collision and nothing
            to select.
            <br />
            <br />
            <b>+ Add box</b> (N) or <b>Paste</b> (Ctrl+V) in the Cells column.
            {cell.generated ? (
              <>
                <br />
                <b>Reset to generated</b> brings back {cell.generated.length}{" "}
                {cell.generated.length === 1 ? "box" : "boxes"}.
              </>
            ) : null}
          </div>
        ) : (
          <table className="boxes" id="boxlist">
            <tbody>
              {cell.boxes.map((b, i) => {
                const why = hiddenBy(
                  b,
                  controls,
                  p.stage,
                  p.states,
                  p.stageNames,
                );
                const r = reaches(b.box);
                return (
                  <tr
                    key={b.uid}
                    data-uid={b.uid}
                    className={`${b.uid === selected?.uid ? "sel" : ""}${why ? " hidden" : ""}`}
                    title={why ? `hidden: ${why}` : ""}
                    onClick={() => p.onSelect(b.uid)}
                  >
                    <td>
                      {swatch(drawKind(b, cell))} {i}
                    </td>
                    <td>{kindText(b)}</td>
                    <td>{b.control ?? ""}</td>
                    <td className="muted">{sizeText(b.box)}</td>
                    <td className="muted">
                      {[
                        ...(r.length ? ["reaches out"] : []),
                        ...(b.stage ? [`from ${short(b.stage)}`] : []),
                        ...(b.until !== null
                          ? [`gone from ${short(b.until)}`]
                          : []),
                      ].join(", ")}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        )}
        {cell.boxes.length > 0 ? (
          <div className="muted small hint-text">
            Tab next box, Alt+click the box behind
          </div>
        ) : null}
      </section>

      <div className="sep" />

      {selected && role ? (
        <section id="boxsection" data-uid={selected.uid}>
          <div className="cellhead">
            <h3 id="boxhead">
              {swatch(drawKind(selected, cell))} Box {index}{" "}
              <span className="muted">in cell {cell.at.join(", ")}</span>
            </h3>
            <button
              id="delete"
              className="danger push"
              disabled={off}
              onClick={p.onDelete}
            >
              Delete <kbd>Del</kbd>
            </button>
          </div>

          {foreign ? (
            <div className="hint" id="foreign">
              Not a box of {p.editing?.name}. Press off to edit it here for
              every state, or set the stage it is gone from below.
            </div>
          ) : null}
          {gone.length || selected.until !== null ? (
            <div className="field">
              <span className="muted">Gone from</span>
              <select
                id="gonefrom"
                className="fake"
                disabled={p.readOnly}
                value={selected.until ?? ""}
                onChange={(e) =>
                  p.onUntil(
                    e.target.value === "" ? null : Number(e.target.value),
                  )
                }
              >
                <option value="">never, it stays</option>
                {selected.until !== null && !gone.includes(selected.until) ? (
                  <option value={selected.until} disabled>
                    {stageLabel(p.stageNames, selected.until)}
                  </option>
                ) : null}
                {gone.map((i) => (
                  <option key={i} value={i}>
                    {stageLabel(p.stageNames, i)}
                  </option>
                ))}
              </select>
            </div>
          ) : null}

          {door ? (
            <>
              <div className="field">
                <span className="muted">Shown when</span>
                <span className="seg">
                  {(["shut", "open"] as Shown[]).map((s) => (
                    <button
                      key={s}
                      id={`shown-${s}`}
                      disabled={off}
                      className={role.shown === s ? "on" : ""}
                      onClick={() => p.onRole({ ...role, shown: s }, true)}
                    >
                      {s}
                    </button>
                  ))}
                  {role.shown === "opening" ? (
                    <button id="shown-opening" className="on" disabled>
                      opening (plan only, not used in game)
                    </button>
                  ) : null}
                </span>
              </div>
              <div className="field">
                <span className="muted">Does</span>
                <span id="doesfixed">
                  {role.shown === "shut"
                    ? "Collide and select"
                    : role.shown === "open"
                      ? "Select; collide only if ticked"
                      : "nothing in game"}
                </span>
              </div>
              <label className="field">
                <span className="muted">Open collides</span>
                <span>
                  <input
                    id="opencollides"
                    type="checkbox"
                    checked={collides}
                    disabled={off}
                    onChange={(e) => p.onDoorFlag(e.target.checked)}
                  />{" "}
                  {role.control}'s boxes shown when open also collide
                </span>
              </label>
            </>
          ) : null}
          <div className="field">
            <span className="muted">{door ? "Particles" : "Does"}</span>
            <span className="seg" id="switches">
              {SWITCHES.filter((w) => !door || w.id === "particles").map(
                (w) => {
                  const no = lockedBy(controls, role, w.id);
                  return (
                    <button
                      key={w.id}
                      id={`does-${w.id}`}
                      title={no ?? w.label}
                      disabled={off || no != null}
                      className={`${role[w.id] ? "on" : ""}${no ? " off" : ""}`}
                      onClick={() =>
                        p.onRole({ ...role, [w.id]: !role[w.id] }, false)
                      }
                    >
                      {w.label}
                    </button>
                  );
                },
              )}
            </span>
          </div>
          <div className="field">
            <span className="muted">Belongs to</span>
            <select
              id="belongs"
              className="fake"
              disabled={off}
              value={role.control ?? ""}
              onChange={(e) =>
                p.onRole(
                  withControl(controls, role, e.target.value || null),
                  true,
                )
              }
            >
              <option value="">Block (no control)</option>
              {controls.map((c) => (
                <option key={c.id} value={c.id} disabled={c.tracked}>
                  {c.id} - {c.kind}, stage {short(c.stage)}
                  {c.tracked ? " (tracked, read-only)" : ""}
                </option>
              ))}
            </select>
          </div>
          <div className="muted small" id="kindline">
            {says(role, collides)}
          </div>
          {ctl && !door ? (
            <div className="hint hint-text" id="rolehint">
              {role.collides
                ? `Collides and selects, and is ${ctl.id}'s part.`
                : `Selects only; the player uses ${ctl.id} here.`}{" "}
              Hidden while {ctl.id} is Hidden or the stage is below{" "}
              {short(ctl.stage)}.
            </div>
          ) : null}
          {door ? (
            <div className="hint hint-text" id="rolehint">
              <b>{role.control}</b> is a door: its boxes follow the door's
              state. Shut collides and selects; open selects, and collides only
              with the open collides tick.
              {ctl?.within
                ? ` Inside ${ctl.within}: no box while ${ctl.within} is open.`
                : ""}
            </div>
          ) : null}

          <h2 className="geo-head">
            Geometry <span>(sixteenths)</span>
          </h2>
          <table className="geo" id="geo">
            <thead>
              <tr>
                <th />
                <th>from</th>
                <th>to</th>
                <th>size</th>
              </tr>
            </thead>
            <tbody>
              {AXES.map((a, i) => (
                <tr key={a.name}>
                  <td className="ax">
                    {a.name} <small>{a.dir}</small>
                  </td>
                  <td>
                    <Num
                      id={`geo-${a.name}-from`}
                      value={box[i]}
                      disabled={off}
                      onSet={(v) =>
                        p.onBox(box.map((x, j) => (j === i ? v : x)))
                      }
                    />
                  </td>
                  <td>
                    <Num
                      id={`geo-${a.name}-to`}
                      value={box[i + 3]}
                      disabled={off}
                      onSet={(v) =>
                        p.onBox(box.map((x, j) => (j === i + 3 ? v : x)))
                      }
                    />
                  </td>
                  <td>
                    <Num
                      id={`geo-${a.name}-size`}
                      value={box[i + 3] - box[i]}
                      disabled={off}
                      onSet={(v) =>
                        p.onBox(
                          box.map((x, j) => (j === i + 3 ? box[i] + v : x)),
                        )
                      }
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="six">
            <input
              key={`${selected.uid}/${six}`}
              id="six"
              defaultValue={six}
              disabled={off}
              onKeyDown={(e) => {
                if (e.key === "Enter") e.currentTarget.blur();
              }}
              onBlur={(e) => {
                const nums = e.currentTarget.value
                  .replace(/[[\]]/g, "")
                  .split(/[\s,]+/)
                  .filter((t) => t !== "")
                  .map(Number);
                if (e.currentTarget.value === six) return;
                if (nums.length === 6 && nums.every((n) => !Number.isNaN(n)))
                  p.onBox(nums);
                else e.currentTarget.value = six;
              }}
            />
            <button
              id="copysix"
              onClick={() => void navigator.clipboard?.writeText(six)}
            >
              Copy
            </button>
          </div>
          {reaches(box).map((r) => (
            <div key={r} className="amber small reach">
              {r}
            </div>
          ))}
          {p.geoError ? (
            <div className="red small" id="geoerror">
              {p.geoError}
            </div>
          ) : null}

          <h2 className="geo-head">To cells</h2>
          <div className="actions">
            <button
              id="copyto"
              disabled={p.readOnly || !p.hasTargets}
              onClick={p.onCopyTo}
            >
              Copy to chosen cells
            </button>
            <button
              id="moveto"
              disabled={off || !p.hasTargets}
              onClick={p.onMoveTo}
            >
              Move to chosen cells
            </button>
            <button id="copy" onClick={p.onCopy}>
              Copy <kbd>Ctrl+C</kbd>
            </button>
          </div>
          <div className="muted small hint-text">
            Choose target cells in the map (Ctrl+click, Layer, All), then Copy
            or Move.
          </div>
        </section>
      ) : (
        <section id="nobox-selected">
          <h3 className="muted">No box selected</h3>
          <div className="placeholder hint-text">
            Click a box in the view, press Tab, or add one with N.
            <br />
            Its role, geometry and copy to cells show here.
          </div>
        </section>
      )}

      <div className="fold" id="findingsfold">
        <button
          id="findingstoggle"
          onClick={() => p.onFindings(!p.findingsOpen)}
        >
          Findings ({p.findings.length}) {p.findingsOpen ? "(hide)" : "(show)"}
        </button>
      </div>
      {p.findingsOpen ? (
        <ul className="findings" id="findings">
          {p.findings.map((f, i) => (
            <li key={i} onClick={() => f.uid && p.onFinding(f.uid)}>
              {f.code}: {f.message}
            </li>
          ))}
        </ul>
      ) : null}
    </aside>
  );
}
