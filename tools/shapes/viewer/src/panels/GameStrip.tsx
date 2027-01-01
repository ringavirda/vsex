import type { ControlInfo, ControlState, RefitSlot, Upgrade } from "../api";
import {
  type Built,
  type Upgraded,
  barred,
  effectiveState,
  formsOf,
  reached,
  stageLabel,
} from "../state";

interface Props {
  controls: ControlInfo[];
  stages: number;
  stage: number;
  /** Each stage's name by its index, the refits' stages after the last base one. */
  stageNames: string[];
  chosen: Record<string, ControlState>;
  /** Controls with no box in any cell. */
  red: string[];
  /** Controls the mesh reports no open pose for, while they are set Open. */
  noOpenPose: string[];
  /** Cells holding a box of each control. */
  cellsOf: Record<string, number>;
  /** The stages built, the refits' included. */
  built: Built;
  upgrades: Upgrade[];
  on: Upgraded;
  /** The refit whose boxes the edits go to, null for the base build. */
  editing: string | null;
  /** Sets a refit to a stage and makes it the edited one; null takes it off. */
  onUpgrade(refit: Upgrade, stage: string | null): void;
  onStage(stage: number): void;
  onState(id: string, state: ControlState): void;
  onForm(form: ControlInfo): void;
  refits: RefitSlot[];
  finishedStage: number;
  /** The choice drawn in each refit slot. */
  fit: Record<string, string>;
  onFit(slot: string, choice: string): void;
  onReset(): void;
}

const DOOR_STATES: ControlState[] = ["Shown", "Open", "Hidden"];
const PLAIN_STATES: ControlState[] = ["Shown", "Hidden"];

/** The stage and the state of each control, which the view and the composed boxes follow. */
export function GameStrip(p: Props) {
  const last = p.stages - 1;
  const short = (stage: number) =>
    stageLabel(p.stageNames, stage).split("/").at(-1);
  return (
    <div id="strip">
      <div className="stagerow">
        <b id="stagelabel">Stage {p.stage}</b>
        <div className="slider">
          <input
            type="range"
            id="stage"
            min={0}
            max={last}
            value={p.stage}
            onChange={(e) => p.onStage(Number(e.target.value))}
          />
          <div className="ticks">
            {Array.from({ length: p.stages }, (_, s) => (
              <span key={s} style={{ left: `${last ? (s / last) * 100 : 0}%` }}>
                {s === last ? `${s} finished` : s}
              </span>
            ))}
          </div>
        </div>
        <button id="resetstates" onClick={p.onReset}>
          Reset states
        </button>
      </div>
      {p.upgrades.map((u) => {
        const early = p.stage < p.finishedStage;
        const why = early
          ? `stands on stage ${p.finishedStage}`
          : barred(p.upgrades, p.on, u);
        return (
          <div
            key={u.name}
            className={`upgraderow${why ? " forced" : ""}`}
            data-upgrade={u.name}
          >
            <b>{u.name}</b>
            <span className="seg">
              {[null, ...u.stages.map((s) => s.name)].map((s) => (
                <button
                  key={s ?? "off"}
                  data-upgrade-stage={s ?? `${u.name}/off`}
                  disabled={why !== null}
                  className={(p.on[u.name] ?? null) === s ? "on" : ""}
                  onClick={() => p.onUpgrade(u, s)}
                >
                  {s ? s.slice(u.name.length + 1) : "off"}
                </button>
              ))}
            </span>
            <span className="muted small">
              {why ??
                (p.editing === u.name
                  ? "edits go to its boxes only"
                  : p.on[u.name]
                    ? "shown; press its stage to edit it"
                    : `slot ${u.slot}`)}
            </span>
          </div>
        );
      })}
      <div className="ctlrows">
        {p.controls.map((c) => {
          if (c.form)
            return formsOf(p.controls, c)[0] === c ? (
              <FormRow key={c.id} {...p} place={c.form.of} />
            ) : null;
          const forced = !reached(p.built, c.stage);
          const now = effectiveState(c, p.built, p.chosen);
          const warns: [string, string][] = [];
          if (forced)
            warns.push(["muted", `hidden until stage ${short(c.stage)}`]);
          if (p.red.includes(c.id)) warns.push(["red", "no box"]);
          if (!forced && p.noOpenPose.includes(c.id))
            warns.push(["amber", "no open pose: Open draws shut"]);
          if (warns.length === 0)
            warns.push([
              "muted",
              c.tracked
                ? "tracked, read-only"
                : `boxes in ${p.cellsOf[c.id] ?? 0} cells`,
            ]);
          return (
            <div
              key={c.id}
              className={`ctl${forced ? " forced" : ""}`}
              data-control={c.id}
            >
              <div className="top">
                <span>
                  <b title={c.words ?? ""}>{c.id}</b>{" "}
                  <span className="muted small">
                    {c.kind}
                    {c.within ? `, inside ${c.within}` : ""}, st{" "}
                    {short(c.stage)}
                  </span>
                </span>
                <span className="seg">
                  {(c.kind === "door" ? DOOR_STATES : PLAIN_STATES).map((s) => (
                    <button
                      key={s}
                      data-state={`${c.id}:${s}`}
                      disabled={forced}
                      className={now === s ? "on" : ""}
                      onClick={() => p.onState(c.id, s)}
                    >
                      {s}
                    </button>
                  ))}
                </span>
              </div>
              {warns.map(([cls, text]) => (
                <div key={text} className={`warn ${cls}`}>
                  {text}
                </div>
              ))}
            </div>
          );
        })}
        {p.refits.map((r) => {
          const early = p.stage < p.finishedStage;
          const choices = [
            "none",
            ...r.choices,
            ...(r.choices.length > 1 ? ["all"] : []),
          ];
          return (
            <div
              key={r.slot}
              className={`ctl${early ? " forced" : ""}`}
              data-refit={r.slot}
            >
              <div className="top">
                <span>
                  <b>{r.slot}</b> <span className="muted small">fitted</span>
                </span>
                <span className="seg">
                  {choices.map((c) => (
                    <button
                      key={c}
                      data-fit={`${r.slot}:${c}`}
                      disabled={early}
                      className={p.fit[r.slot] === c ? "on" : ""}
                      onClick={() => p.onFit(r.slot, c)}
                    >
                      {c}
                    </button>
                  ))}
                </span>
              </div>
              <div className="warn muted">
                {early ? "fitted once built" : `game draws ${r.drawn}`}
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}

/** The one choice of a place whose forms replace each other. */
function FormRow(p: Props & { place: string }) {
  const forms = p.controls.filter((c) => c.form?.of === p.place);
  const now = forms.find(
    (c) => effectiveState(c, p.built, p.chosen) === "Shown",
  );
  const bare = forms.filter((c) => p.red.includes(c.id));
  return (
    <div className={`ctl${now ? "" : " forced"}`} data-place={p.place}>
      <div className="top">
        <span>
          <b>{p.place}</b> <span className="muted small">form</span>
        </span>
        <span className="seg">
          {forms.map((c) => (
            <button
              key={c.id}
              data-form={c.id}
              title={c.words ?? ""}
              disabled={!reached(p.built, c.stage)}
              className={now === c ? "on" : ""}
              onClick={() => p.onForm(c)}
            >
              {c.form?.name}
            </button>
          ))}
        </span>
      </div>
      {bare.length ? (
        <div className="warn red">
          {bare.map((c) => c.form?.name).join(", ")}: no box
        </div>
      ) : (
        <div className="warn muted">
          {now ? `boxes in ${p.cellsOf[now.id] ?? 0} cells` : "not built yet"}
        </div>
      )}
    </div>
  );
}
