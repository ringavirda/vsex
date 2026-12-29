import type { MachineInfo } from "../api";

interface Props {
  machines: string[];
  code: string;
  info: MachineInfo;
  findings: number;
  saved: { at: string; changed: number } | null;
  hints: boolean;
  legend: boolean;
  onMachine(code: string): void;
  onHints(on: boolean): void;
  onLegend(on: boolean): void;
  onKeys(): void;
  onRevert(): void;
  onUndo(): void;
  onRedo(): void;
  onSave(): void;
  onFindings(): void;
}

const short = (path: string | null) =>
  path ? path.split("/").slice(-3).join(" / ") : "no file";

/** Only what concerns the file: the machine, where it saves, the unsaved state, the findings count, and the history
 * and save buttons. */
export function DocBar(p: Props) {
  const edit = !p.info.readOnly;
  const unsaved = p.info.unsavedCells.length;
  return (
    <header id="bar">
      <select
        id="machine"
        value={p.code}
        onChange={(e) => p.onMachine(e.target.value)}
      >
        {p.machines.map((m) => (
          <option key={m}>{m}</option>
        ))}
      </select>
      <span className="path" id="path" title={p.info.layout?.file ?? ""}>
        {short(p.info.layout?.file ?? null)}
      </span>
      {unsaved > 0 || p.info.dirty ? (
        <span className="chip" id="unsaved">
          {unsaved} {unsaved === 1 ? "cell" : "cells"} unsaved
          {p.info.layout ? "" : ", draft kept"}
        </span>
      ) : (
        <span className="chip ok" id="unsaved">
          {p.saved
            ? `saved ${p.saved.at}, ${p.saved.changed} lines changed`
            : "saved"}
        </span>
      )}
      <button
        className={`chip ${p.findings ? "bad" : "ok"}`}
        id="findingsbadge"
        onClick={p.onFindings}
      >
        findings {p.findings}
      </button>
      <span className="spacer" />
      <label title="Show the legend of the view">
        <input
          type="checkbox"
          id="legendtoggle"
          checked={p.legend}
          onChange={(e) => p.onLegend(e.target.checked)}
        />
        Legend
      </label>
      <label title="Show the hint lines">
        <input
          type="checkbox"
          id="hintstoggle"
          checked={p.hints}
          onChange={(e) => p.onHints(e.target.checked)}
        />
        Hints
      </label>
      <button id="keys" className="muted" onClick={p.onKeys}>
        Keys <kbd>?</kbd>
      </button>
      <button
        id="revert"
        disabled={!edit || !p.info.dirty}
        onClick={p.onRevert}
      >
        Revert
      </button>
      <button id="undo" disabled={!edit || !p.info.canUndo} onClick={p.onUndo}>
        Undo <kbd>Ctrl+Z</kbd>
      </button>
      <button id="redo" disabled={!edit || !p.info.canRedo} onClick={p.onRedo}>
        Redo <kbd>Ctrl+Y</kbd>
      </button>
      {p.info.readOnly ? (
        <b className="red" id="readonly">
          read-only{p.info.readOnlyReason ? `: ${p.info.readOnlyReason}` : ""}
        </b>
      ) : null}
      <button
        id="save"
        className="primary"
        disabled={!edit || !p.info.dirty}
        onClick={p.onSave}
      >
        Save <kbd>Ctrl+S</kbd>
      </button>
    </header>
  );
}
