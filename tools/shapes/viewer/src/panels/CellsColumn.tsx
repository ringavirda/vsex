import type { Doc, DocCell, Kind } from "../api";
import { KIND_COLOR } from "../scene/viewport";
import { keyOf } from "../state";

export interface PickMods {
  ctrl: boolean;
  shift: boolean;
}

interface Props {
  doc: Doc;
  layer: number;
  chosen: number[];
  set: number[][];
  /** Cells a finding names a box in. */
  flagged: ReadonlySet<string>;
  /** Where the camera stands on the map's frame, as -1..1 on x and z. */
  camera: [number, number];
  clipboard: string;
  readOnly: boolean;
  canPaste: boolean;
  /** Whether any chosen cell is edited, so Reset to generated has something to return. */
  canReset: boolean;
  blockEdited: boolean;
  onLayer(y: number): void;
  onPick(at: number[], mods: PickMods): void;
  onHover(at: number[] | null): void;
  onLayerAll(): void;
  onAll(): void;
  onAdd(): void;
  onPaste(): void;
  onFill(): void;
  onClear(): void;
  onReset(): void;
  onFillBlock(): void;
  onSeedBlock(): void;
  onClearBlock(): void;
  onResetBlock(): void;
  onPreview(on: "set" | "block" | null): void;
}

const bars = (c: DocCell): Kind[] => [...new Set(c.boxes.map((b) => b.kind))];

let hoverTimer = 0;

/** A Reset button previews while it is held, or after the pointer rests on it for a second. */
function holdPreview(p: Props, on: "set" | "block") {
  const stop = () => {
    clearTimeout(hoverTimer);
    p.onPreview(null);
  };
  return {
    onMouseDown: () => {
      clearTimeout(hoverTimer);
      p.onPreview(on);
    },
    onMouseUp: stop,
    onMouseEnter: () => {
      clearTimeout(hoverTimer);
      hoverTimer = window.setTimeout(() => p.onPreview(on), 1000);
    },
    onMouseLeave: stop,
  };
}

/** The actions on the chosen cells and on the whole block; `fold` is the copy shown in the inspector when the
 * window is too narrow for the cells column. */
export function CellActions(p: Props & { fold?: boolean }) {
  const sfx = p.fold ? "-fold" : "";
  const head =
    p.set.length === 1
      ? `1 cell: ${p.chosen.join(", ")}`
      : `${p.set.length} cells${
          p.set.length <= 4
            ? ": " + p.set.map((c) => `(${c.join(",")})`).join(" ")
            : ""
        }`;
  const off = p.readOnly;
  const cells = p.doc.cells;
  return (
    <>
      <section>
        <h2 id={`sethead${sfx}`}>{head}</h2>
        <div className="actions">
          <button id={`add${sfx}`} disabled={off} onClick={p.onAdd}>
            + Add box <kbd>N</kbd>
          </button>
          <button
            id={`paste${sfx}`}
            disabled={off || !p.canPaste}
            onClick={p.onPaste}
          >
            Paste <kbd>Ctrl+V</kbd>
          </button>
          <button id={`fillcells${sfx}`} disabled={off} onClick={p.onFill}>
            Fill with body
          </button>
          <button
            id={`clearcells${sfx}`}
            className="danger"
            disabled={off}
            onClick={p.onClear}
          >
            Clear <kbd>Shift+Del</kbd>
          </button>
          <button
            id={`resetcells${sfx}`}
            disabled={off || !p.canReset}
            onClick={p.onReset}
            {...holdPreview(p, "set")}
          >
            Reset to generated
          </button>
        </div>
        <div className="line muted hint-text">
          Ctrl+click or Shift+click squares to act on several cells at once.
        </div>
      </section>

      <div className="sep" />
      <section>
        <h2 id={`blockhead${sfx}`}>Whole block: {cells.length} cells</h2>
        <div className="actions">
          <button id={`fillblock${sfx}`} disabled={off} onClick={p.onFillBlock}>
            Fill block with body
          </button>
          <button id={`seedblock${sfx}`} disabled={off} onClick={p.onSeedBlock}>
            Coarse seed
          </button>
          <button
            id={`clearblock${sfx}`}
            className="danger"
            disabled={off}
            onClick={p.onClearBlock}
          >
            Clear block
          </button>
          <button
            id={`resetblock${sfx}`}
            disabled={off || !p.blockEdited}
            onClick={p.onResetBlock}
            {...holdPreview(p, "block")}
          >
            Reset block to generated
          </button>
        </div>
        <div className="line muted hint-text">
          Each asks once and is one undo step. Hold or hover Reset to see the
          generated boxes it brings back. Coarse seed boxes the cells no pin
          holds from the drawn voxels, into the draft.
        </div>
      </section>
    </>
  );
}

/** The "where" of the editor: the footprint map one layer at a time, and the actions on the chosen cells and on the
 * whole block. */
export function CellsColumn(p: Props) {
  const cells = p.doc.cells;
  const ys = [...new Set(cells.map((c) => c.at[1]))].sort((a, b) => b - a);
  const xs = cells.map((c) => c.at[0]);
  const zs = cells.map((c) => c.at[2]);
  const [x0, x1] = [Math.min(...xs), Math.max(...xs)];
  const [z0, z1] = [Math.min(...zs), Math.max(...zs)];
  const nx = x1 - x0 + 1;
  const size = Math.min(56, Math.floor(210 / nx));
  const at = new Map(cells.map((c) => [keyOf(c.at), c]));
  const inSet = new Set(p.set.map(keyOf));
  const grid: React.ReactNode[] = [];
  for (let z = z0; z <= z1; z++)
    for (let x = x0; x <= x1; x++) {
      const k = `${x},${p.layer},${z}`;
      const c = at.get(k);
      if (!c) {
        grid.push(<div key={k} className="sq none" />);
        continue;
      }
      const cls = [
        "sq",
        k === keyOf(p.chosen) ? "chosen" : "",
        inSet.has(k) ? "inset" : "",
        keyOf(c.at) === "0,0,0" ? "principal" : "",
        p.flagged.has(k) ? "flagged" : "",
      ].join(" ");
      grid.push(
        <div
          key={k}
          className={cls}
          data-cell={k}
          data-count={c.boxes.length}
          data-edited={c.pinned}
          onClick={(e) =>
            p.onPick(c.at, { ctrl: e.ctrlKey || e.metaKey, shift: e.shiftKey })
          }
          onMouseEnter={() => p.onHover(c.at)}
          onMouseLeave={() => p.onHover(null)}
        >
          <span className="xy">
            {x},{z}
          </span>
          {c.pinned ? <span className="dot" /> : null}
          {c.boxes.length}
          <span className="bars">
            {bars(c).map((kind) => (
              <i
                key={kind}
                style={{
                  background: `#${KIND_COLOR[kind].toString(16).padStart(6, "0")}`,
                }}
              />
            ))}
          </span>
        </div>,
      );
    }
  return (
    <aside id="cells">
      <section>
        <div className="row">
          <h2>Cells</h2>
          <span className="actions">
            <button id="sellayer" onClick={p.onLayerAll}>
              Layer
            </button>
            <button id="selall" onClick={p.onAll}>
              All
            </button>
          </span>
        </div>
        <div className="mapwrap">
          <div className="layers">
            {ys.map((y) => {
              const layer = cells.filter((c) => c.at[1] === y);
              return (
                <button
                  key={y}
                  data-layer={y}
                  className={y === p.layer ? "on" : ""}
                  onClick={() => p.onLayer(y)}
                >
                  y {y}
                  <small>
                    {layer.filter((c) => c.pinned).length}/{layer.length} ed.
                  </small>
                </button>
              );
            })}
            <span className="muted keys">[ ]</span>
          </div>
          <div className="map">
            <span className="compass n">N</span>
            <span className="compass s">S</span>
            <span className="compass w">W</span>
            <span className="compass e">E</span>
            <div
              className="grid"
              id="grid"
              style={{
                gridTemplateColumns: `repeat(${nx}, ${size}px)`,
                gridAutoRows: `${size}px`,
              }}
            >
              {grid}
            </div>
            <span
              className="wedge"
              id="wedge"
              title="where the camera stands"
              style={{
                left: `${50 + p.camera[0] * 50}%`,
                top: `${50 + p.camera[1] * 50}%`,
              }}
            />
          </div>
        </div>
        <div className="line muted" id="chosenline">
          chosen <b>{p.chosen.join(", ")}</b>
        </div>
        <div className="line muted" id="clipboard">
          clipboard: <span>{p.clipboard}</span>
        </div>
      </section>

      <div className="cellactions">
        <div className="sep" />
        <CellActions {...p} />
      </div>
    </aside>
  );
}
