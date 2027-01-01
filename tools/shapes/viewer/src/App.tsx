import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  api,
  type Composed,
  type ControlState,
  type Doc,
  type DocBox,
  type DocCell,
  type Kind,
  type MachineInfo,
  type OpRequest,
} from "./api";
import * as ops from "./ops";
import type { Role } from "./role";
import { faceLine } from "./faces";
import {
  chosenQuery,
  composedBoxes,
  generatedBoxes,
  hiddenBy,
  keyOf,
  keyStep,
  nextBox,
  nestedHidden,
  withForm,
  withUpgrade,
  builtStages,
  type Upgraded,
  rawBoxes,
  rectangle,
  resized,
  sizeText,
  stateQuery,
  uidCell,
  type Step,
} from "./state";
import { load, save } from "./store";
import {
  Viewport,
  type CameraPose,
  type ClickHit,
  type Look,
  type MeshMode,
} from "./scene/viewport";
import { CellActions, CellsColumn, type PickMods } from "./panels/CellsColumn";
import { DocBar } from "./panels/DocBar";
import { GameStrip } from "./panels/GameStrip";
import { Inspector } from "./panels/Inspector";
import { KeysList } from "./panels/KeysList";
import { ViewOverlays } from "./panels/ViewOverlays";

const NEW_BOX = [4, 4, 4, 12, 12, 12];

interface ViewSettings {
  mesh: MeshMode;
  cut: boolean;
  borders: boolean;
  off: Kind[];
  layer: number | null;
  /** The Faces mode: clicks turn the cells' faces on and off, and no box is shown. */
  faces: boolean;
}

const VIEW_DEFAULT: ViewSettings = {
  mesh: "solid",
  cut: false,
  borders: true,
  off: ["particle"],
  layer: null,
  faces: false,
};

type Clip =
  | { kind: "box"; box: DocBox; doors: DocCell["doors"] }
  | { kind: "cell"; boxes: DocBox[]; at: number[]; doors: DocCell["doors"] }
  | null;

const clock = (d: Date) =>
  `${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;

/** The least and greatest corner of the cells, in blocks. */
const boundsOf = (cells: number[][]): [Step, Step] => [
  [0, 1, 2].map((a) => Math.min(...cells.map((c) => c[a]))) as Step,
  [0, 1, 2].map((a) => Math.max(...cells.map((c) => c[a])) + 1) as Step,
];

/** What the page says about a block saved to a layout file: the types that share the file. */
const layoutNote = (i: MachineInfo): string => {
  const l = i.layout;
  if (!l) return "";
  const parts = [];
  if (l.sharedWith.length)
    parts.push(
      `This layout file is also the layout of ${l.sharedWith.join(", ")}; a save changes them too.`,
    );
  return parts.join(" ");
};

export function App() {
  const [machines, setMachines] = useState<string[]>([]);
  const [code, setCode] = useState("");
  const [info, setInfo] = useState<MachineInfo | null>(null);
  const [doc, setDoc] = useState<Doc | null>(null);
  const [composed, setComposed] = useState<Composed | null>(null);
  const [stage, setStage] = useState(0);
  const [on, setOn] = useState<Upgraded>({});
  const [editing, setEditing] = useState<string | null>(null);
  const built = useMemo(
    () => builtStages(info?.upgrades ?? [], on, stage),
    [info, on, stage],
  );
  const upgraded = Object.values(on).join(",");
  const [ctl, setCtl] = useState<Record<string, ControlState>>({});
  const [fit, setFit] = useState<Record<string, string>>({});
  const [selected, setSelected] = useState<string | null>(null);
  const [set, setSet] = useState<number[][]>([[0, 0, 0]]);
  const [view, setView] = useState<ViewSettings>(VIEW_DEFAULT);
  const [ui, setUi] = useState(() => ({
    legend: true,
    hints: true,
    arrows: false,
    ...load<{ legend?: boolean; hints?: boolean; arrows?: boolean }>(
      "boxedit.ui",
      {},
    ),
  }));
  const [allBoxes, setAllBoxes] = useState(false);
  const [note, setNote] = useState("");
  const [mapHover, setMapHover] = useState<number[] | null>(null);
  const [noOpenPose, setNoOpenPose] = useState<string[]>([]);
  const [quads, setQuads] = useState(0);
  const [saved, setSaved] = useState<{ at: string; changed: number } | null>(
    null,
  );
  const [toast, setToast] = useState("");
  const [geoError, setGeoError] = useState("");
  const [banner, setBanner] = useState("");
  const [clip, setClip] = useState<Clip>(null);
  const [keysOpen, setKeysOpen] = useState(false);
  const [findingsOpen, setFindingsOpen] = useState(false);
  const [preview, setPreview] = useState<"set" | "block" | null>(null);
  const [axes, setAxes] = useState<{ away: Step; right: Step }>({
    away: [0, 0, -1],
    right: [1, 0, 0],
  });
  const [wedge, setWedge] = useState<[number, number]>([0, 1]);
  const host = useRef<HTMLDivElement>(null);
  const viewport = useRef<Viewport | null>(null);
  const toastTimer = useRef(0);
  const cameraTimer = useRef(0);
  const act = useRef<Record<string, (...a: never[]) => unknown>>({});

  const cellAt = set[0];

  const states = useMemo(
    () => (info ? stateQuery(info.controls, built, ctl) : ""),
    [info, built, ctl],
  );
  const meshStates = useMemo(
    () => (info ? chosenQuery(info.controls, built, ctl) : ""),
    [info, built, ctl],
  );
  const fitted = useMemo(
    () =>
      Object.entries(fit)
        .map(([slot, choice]) => `${slot}:${choice}`)
        .join(","),
    [fit],
  );

  const say = useCallback((message: string) => {
    setToast(message);
    clearTimeout(toastTimer.current);
    toastTimer.current = window.setTimeout(() => setToast(""), 5000);
  }, []);
  const fail = useCallback((e: unknown) => say(String(e)), [say]);

  const refreshInfo = useCallback(
    (c: string) =>
      api
        .machine(c)
        .then((i) =>
          setInfo((now) => (now && now.machine !== i.machine ? now : i)),
        )
        .catch(fail),
    [fail],
  );

  const chooseBox = useCallback((uid: string | null, cells?: number[][]) => {
    setSelected(uid);
    if (uid) {
      const at = uidCell(uid);
      setSet([at]);
      setView((v) => ({ ...v, layer: at[1] }));
    } else if (cells) setSet(cells);
  }, []);

  /** Runs an op; `after` sees the document before and after, `field` names the field a refusal is shown beside. */
  const apply = useCallback(
    async (
      req: OpRequest,
      after?: (old: Doc, now: Doc) => void,
      field?: "geo",
    ): Promise<boolean> => {
      try {
        const old = doc;
        const r = await api.op(
          code,
          editing && on[editing] ? { ...req, refit: on[editing] } : req,
        );
        setDoc((now) =>
          now && now.machine !== r.document.machine ? now : r.document,
        );
        setGeoError("");
        setToast("");
        setSaved(null);
        if (old && after) after(old, r.document);
        await refreshInfo(code);
        return true;
      } catch (e) {
        fail(e);
        if (field === "geo") setGeoError(String(e).replace(/^Error: /, ""));
        return false;
      }
    },
    [code, doc, editing, on, fail, refreshInfo],
  );

  useEffect(() => {
    api
      .machines()
      .then((m) => {
        setMachines(m);
        const want =
          new URLSearchParams(location.search).get("machine") ??
          location.hash.replace(/^#\/?/, "");
        setCode(
          want && m.includes(want)
            ? want
            : m.includes("cupolahearth")
              ? "cupolahearth"
              : (m[0] ?? ""),
        );
      })
      .catch(fail);
  }, [fail]);

  useEffect(() => {
    if (code) history.replaceState(null, "", `#/${code}`);
  }, [code]);

  useEffect(() => {
    if (!code) return;
    Promise.all([api.machine(code), api.boxes(code)])
      .then(([i, d]) => {
        setInfo(i);
        setDoc(d);
        setStage(i.finishedStage);
        setOn({});
        setEditing(null);
        setCtl({});
        setFit(drawnFit(i));
        setSelected(null);
        setSet([d.cells[0]?.at ?? [0, 0, 0]]);
        setSaved(null);
        setAllBoxes(false);
        setNote("");
        const v = {
          ...VIEW_DEFAULT,
          ...load<Partial<ViewSettings>>(`boxedit.view.${code}`, {}),
        };
        setView({ ...v, layer: v.layer ?? d.cells[0]?.at[1] ?? 0 });
        const pose = load<CameraPose | null>(`boxedit.camera.${code}`, null);
        if (pose) viewport.current?.setCamera(pose);
        else if (d.cells.length)
          viewport.current?.frame(...boundsOf(d.cells.map((c) => c.at)));
        setBanner(
          i.draftSince
            ? `Opened the unsaved draft of ${clock(new Date(i.draftSince))} (${i.unsavedCells.length} cells). Save to keep it, Revert to drop it.`
            : layoutNote(i),
        );
      })
      .catch(fail);
  }, [code, fail]);

  useEffect(() => {
    if (code) save(`boxedit.view.${code}`, view);
  }, [code, view]);
  useEffect(() => save("boxedit.ui", ui), [ui]);

  useEffect(() => {
    if (!viewport.current && host.current) {
      const v = new Viewport(host.current, {
        click: (hit) => (act.current.click as (h: ClickHit) => void)(hit),
        cell: (at) => setHoverCell(at),
        face: (uid, face, value) => {
          void (act.current.face as (u: string, f: string, v: number) => void)(
            uid,
            face,
            value,
          );
        },
        move: (uid, d) =>
          (act.current.moveBy as (u: string, d: Step) => void)(uid, d),
        attach: (at, face) =>
          (act.current.attach as (c: number[], f: string) => void)(at, face),
        camera: () => (act.current.camera as () => void)(),
      });
      viewport.current = v;
    }
  }, []);

  const [hoverCell, setHoverCell] = useState<number[] | null>(null);
  void hoverCell;

  useEffect(() => {
    if (!code || info?.machine !== code) return;
    let live = true;
    api
      .mesh(code, stage, meshStates, fitted, upgraded)
      .then((m) => {
        if (!live) return;
        viewport.current?.setMesh(m);
        setNoOpenPose(m.noOpenPose);
        setQuads(m.quads.length);
      })
      .catch(fail);
    return () => {
      live = false;
    };
  }, [code, stage, meshStates, fitted, upgraded, info?.machine, fail]);

  useEffect(() => {
    if (!code || !doc || info?.machine !== code) return;
    let live = true;
    api
      .compose(code, stage, states, upgraded)
      .then((c) => {
        if (live) setComposed(c);
      })
      .catch(fail);
    return () => {
      live = false;
    };
  }, [code, doc, stage, states, upgraded, info?.machine, fail]);

  const off = useMemo(() => new Set<Kind>(view.off), [view.off]);
  const drawn = useMemo(
    () =>
      !doc
        ? []
        : allBoxes || !composed
          ? rawBoxes(
              doc,
              info ? nestedHidden(info.controls, built, ctl) : new Set(),
            )
          : composedBoxes(doc, composed),
    [doc, composed, allBoxes, info, built, ctl],
  );
  const selectedBox: DocBox | null =
    doc?.cells.flatMap((c) => c.boxes).find((b) => b.uid === selected) ?? null;
  const sel = selectedBox?.uid ?? null;

  useEffect(() => {
    viewport.current?.setBoxes(
      view.faces ? [] : drawn,
      view.faces ? null : sel,
      off,
    );
  }, [drawn, sel, off, view.faces]);
  useEffect(() => {
    viewport.current?.setFaces(
      view.faces
        ? (doc?.cells.map((c) => ({
            at: c.at,
            outer: c.outerFaces,
            on: c.attachFaces ?? "",
          })) ?? [])
        : [],
    );
  }, [doc, view.faces]);
  useEffect(() => {
    viewport.current?.setCells(doc?.cells.map((c) => c.at) ?? [], view.borders);
  }, [doc, view.borders]);
  useEffect(() => {
    viewport.current?.setArrows(ui.arrows);
  }, [ui.arrows]);
  useEffect(() => {
    viewport.current?.setMarks({ chosen: cellAt, set, mapHover });
  }, [cellAt, set, mapHover]);
  useEffect(() => {
    viewport.current?.setMeshMode(
      view.faces && view.mesh !== "off" ? "ghost" : view.mesh,
    );
  }, [view.mesh, view.faces]);
  useEffect(() => {
    viewport.current?.setCut(view.cut ? (view.layer ?? 0) : null);
  }, [view.cut, view.layer]);
  useEffect(() => {
    if (!doc || !preview) return viewport.current?.setGhosts([]);
    const keys = new Set(set.map(keyOf));
    viewport.current?.setGhosts(
      generatedBoxes(
        preview === "block"
          ? doc.cells
          : doc.cells.filter((c) => keys.has(keyOf(c.at))),
      ),
    );
  }, [doc, preview, set]);

  useEffect(() => {
    const warn = (e: BeforeUnloadEvent) => {
      if (info?.dirty) e.preventDefault();
    };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [info?.dirty]);

  const cell = doc?.cells.find((c) => keyOf(c.at) === keyOf(cellAt));
  const composedCell = composed?.cells.find(
    (c) => keyOf(c.at) === keyOf(cellAt),
  );
  const readOnly = info?.readOnly ?? true;

  const added = (old: Doc, now: Doc) => {
    const had = new Set(old.cells.flatMap((c) => c.boxes.map((b) => b.uid)));
    const fresh = now.cells
      .flatMap((c) => c.boxes)
      .filter((b) => !had.has(b.uid));
    const own = fresh.find((b) => uidCell(b.uid).join(",") === keyOf(cellAt));
    const pick = own ?? fresh[0];
    if (pick) chooseBox(pick.uid);
  };

  const pickBox = (uid: string) => {
    const box = doc?.cells.flatMap((c) => c.boxes).find((b) => b.uid === uid);
    chooseBox(uid);
    if (box && info) {
      const why = hiddenBy(box, info.controls, built, ctl, info.stageNames);
      if (why && !allBoxes) {
        setAllBoxes(true);
        setNote(`all boxes: box ${uid} is hidden by ${why}`);
      }
    }
  };

  const allCells = doc?.cells.map((c) => c.at as number[]) ?? [];
  const ys = [...new Set(allCells.map((c) => c[1]))].sort((a, b) => b - a);
  const layer = view.layer ?? ys[0] ?? 0;

  const pickCell = (at: number[], mods: PickMods) => {
    if (!mods.ctrl && !mods.shift) setSelected(null);
    setView((v) => ({ ...v, layer: at[1] }));
    if (mods.shift && doc) setSet(rectangle(doc, cellAt, at));
    else if (mods.ctrl)
      setSet((was) =>
        was.some((c) => keyOf(c) === keyOf(at))
          ? was.length > 1
            ? was.filter((c) => keyOf(c) !== keyOf(at))
            : was
          : [...was, at],
      );
    else setSet([at]);
  };

  const frame = () => {
    if (!viewport.current) return;
    if (selectedBox) {
      const [x, y, z] = uidCell(selectedBox.uid);
      const b = selectedBox.box;
      viewport.current.frame(
        [x + b[0] / 16, y + b[1] / 16, z + b[2] / 16],
        [x + b[3] / 16, y + b[4] / 16, z + b[5] / 16],
      );
    } else {
      const [lo, hi] = boundsOf([cellAt]);
      viewport.current.frame(lo, hi);
    }
  };
  const frameBlock = () => {
    if (!viewport.current || allCells.length === 0) return;
    const [lo, hi] = boundsOf(allCells);
    viewport.current.frame(lo, hi);
  };

  const cellOps = (make: (c: number[]) => OpRequest, only?: DocBox[]) =>
    (only ? [] : set).map(make);

  const run = (list: OpRequest[], after?: (o: Doc, n: Doc) => void) =>
    list.length === 0
      ? Promise.resolve(false)
      : apply(list.length === 1 ? list[0] : ops.batch(list), after);

  const addHere = () =>
    void run(
      cellOps((c) => ops.addBox(c, "body", NEW_BOX, null, null, null, true)),
      added,
    );

  const copyNow = () => {
    if (selectedBox)
      setClip({ kind: "box", box: selectedBox, doors: cell?.doors ?? [] });
    else if (cell && cell.boxes.length)
      setClip({
        kind: "cell",
        boxes: cell.boxes,
        at: cell.at,
        doors: cell.doors,
      });
  };

  const flagOf = (b: DocBox, doors: DocCell["doors"]) =>
    b.kind === "door"
      ? (doors.find((d) => d.control === b.control)?.openCollides ?? false)
      : null;

  const addOf = (c: number[], b: DocBox, doors: DocCell["doors"]) =>
    ops.addBox(
      c,
      b.kind,
      b.box,
      b.control,
      b.leaf,
      flagOf(b, doors),
      b.particles,
    );

  const paste = () => {
    if (!clip) return;
    const boxes = clip.kind === "box" ? [clip.box] : clip.boxes;
    const openCollides = clip.doors;
    void run(
      set.flatMap((c) => boxes.map((b) => addOf(c, b, openCollides))),
      added,
    );
  };

  const toCells = (move: boolean) => {
    if (!selectedBox) return;
    const own = uidCell(selectedBox.uid).join(",");
    const to = set.filter((c) => keyOf(c) !== own);
    if (to.length === 0) return;
    const b = selectedBox;
    const ownDoors = doc?.cells.find((x) => keyOf(x.at) === own)?.doors ?? [];
    void run(
      [
        ...to.map((c) => addOf(c, b, ownDoors)),
        ...(move ? [ops.deleteBox(b.uid)] : []),
      ],
      move
        ? (o, n) => {
            const had = new Set(
              o.cells.flatMap((c) => c.boxes.map((x) => x.uid)),
            );
            const fresh = n.cells
              .flatMap((c) => c.boxes)
              .find((x) => !had.has(x.uid));
            chooseBox(fresh?.uid ?? null, fresh ? undefined : to);
          }
        : undefined,
    );
  };

  const editedIn = (cells: number[][]) =>
    cells.filter(
      (c) => doc?.cells.find((x) => keyOf(x.at) === keyOf(c))?.pinned,
    );

  const fillSet = () =>
    void run(
      set.map((c) => ops.fillBody(c)),
      () => setSelected(null),
    );
  const clearSet = () => {
    if (
      confirm(
        `Delete every box in ${set.length === 1 ? "this cell" : `these ${set.length} cells`}? Undo takes it back in one step.`,
      )
    )
      void run(
        set.map((c) => ops.clearBoxes(c)),
        () => setSelected(null),
      );
  };
  const resetSet = () =>
    void run(
      editedIn(set).map((c) => ops.unpin(c)),
      () => setSelected(null),
    );
  const fillBlock = () => {
    if (
      confirm(
        `Replace the boxes of all ${allCells.length} cells with one full body box each? Undo takes it back in one step.`,
      )
    )
      void apply(ops.fillBody(null), () => setSelected(null));
  };
  const seedBlock = () => {
    const open = allCells.filter(
      (c) => !doc?.cells.find((x) => keyOf(x.at) === keyOf(c))?.pinned,
    ).length;
    if (
      open &&
      confirm(
        `Seed the ${open} cells no pin holds from the drawn voxels? Pinned cells stay; nothing is saved until Save. Undo takes it back in one step.`,
      )
    )
      void apply(ops.coarseSeed(), () => setSelected(null));
  };
  const clearBlock = () => {
    if (
      confirm(
        `Delete every box in all ${allCells.length} cells? Undo takes it back in one step.`,
      )
    )
      void apply(ops.clearBoxes(null), () => setSelected(null));
  };
  const resetBlock = () => {
    const n = editedIn(allCells);
    if (
      n.length &&
      confirm(
        `Return ${n.length} edited cells to the generated boxes? Undo takes it back in one step.`,
      )
    )
      void run(
        n.map((c) => ops.unpin(c)),
        () => setSelected(null),
      );
  };
  const revert = () => {
    if (confirm("Drop every unsaved edit? Undo takes them back in one step."))
      void apply(ops.revert(), () => {
        setSelected(null);
        setBanner("");
      });
  };
  const saveNow = () =>
    api
      .save(code)
      .then((s) => {
        setSaved({ at: clock(new Date()), changed: s.changed });
        return api.machine(code).then((i) => {
          setInfo(i);
          setBanner(layoutNote(i));
        });
      })
      .catch(fail);

  const setRole = (role: Role, rebind: boolean) => {
    if (!selectedBox) return;
    void apply(
      ops.setDoes(
        selectedBox.uid,
        role.collides,
        role.selects,
        role.particles,
        rebind ? { control: role.control, leaf: role.shown } : undefined,
      ),
    );
  };

  const stepBox = (d: Step, shift: boolean, alt = false, shrink = false) => {
    if (!selectedBox) return;
    const n = shift ? 4 : 1;
    if (alt)
      void apply(
        ops.setBox(selectedBox.uid, resized(selectedBox.box, d, n, shrink)),
      );
    else void apply(ops.moveBox(selectedBox.uid, d.map((v) => v * n) as Step));
  };

  act.current.click = (hit: ClickHit) => {
    if (hit.alt && hit.under.length) {
      const at = sel ? hit.under.indexOf(sel) : -1;
      pickBox(hit.under[(at + 1) % hit.under.length]);
    } else if (hit.uid) pickBox(hit.uid);
    else if (
      hit.cell &&
      doc?.cells.some((c) => keyOf(c.at) === keyOf(hit.cell!))
    ) {
      setSelected(null);
      setSet([hit.cell]);
      setView((v) => ({ ...v, layer: hit.cell![1] }));
    } else setSelected(null);
  };
  act.current.attach = (at: number[], face: string) => {
    setSet([at]);
    setView((v) => (v.cut ? v : { ...v, layer: at[1] }));
    void apply(ops.toggleAttach(at, face));
  };
  const editFaces = (faces: boolean) => {
    if (faces) setSelected(null);
    setView((v) => ({ ...v, faces }));
  };
  act.current.face = (uid: string, face: string, value: number) =>
    apply(ops.setFace(uid, face as ops.Face, value));
  act.current.moveBy = (uid: string, d: Step) =>
    void apply(ops.moveBox(uid, d));
  act.current.camera = () => {
    const v = viewport.current;
    if (!v) return;
    setAxes(v.groundAxes());
    const [fx, fz] = v.forwardGround();
    const len = Math.hypot(fx, fz) || 1;
    setWedge([-fx / len, -fz / len]);
    clearTimeout(cameraTimer.current);
    cameraTimer.current = window.setTimeout(
      () => save(`boxedit.camera.${code}`, v.getCamera()),
      300,
    );
  };

  const onKey = (e: KeyboardEvent) => {
    const t = e.target as HTMLElement;
    const inField =
      t.tagName === "INPUT" ||
      t.tagName === "SELECT" ||
      t.tagName === "TEXTAREA";
    const mod = e.ctrlKey || e.metaKey;
    const k = e.key.toLowerCase();
    if (mod && k === "s") {
      e.preventDefault();
      if (info?.dirty) void saveNow();
      return;
    }
    if (mod && (k === "z" || k === "y")) {
      e.preventDefault();
      void apply(k === "y" || e.shiftKey ? ops.redo() : ops.undo());
      return;
    }
    if (inField || readOnlyOrNoInfo()) return;
    if (
      view.faces &&
      ((mod && (k === "c" || k === "v")) || ["n", "delete", "tab"].includes(k))
    )
      return;
    if (mod && k === "c") return copyNow();
    if (mod && k === "v") return paste();
    if (mod) return;
    if (e.key === "?") return setKeysOpen((o) => !o);
    if (e.key === "Escape") {
      setKeysOpen(false);
      if (sel) setSelected(null);
      else if (set.length > 1) setSet([cellAt]);
      return;
    }
    if (e.key === "Tab") {
      const next = nextBox(cell?.boxes ?? [], sel, e.shiftKey);
      if (next) {
        e.preventDefault();
        pickBox(next);
      }
      return;
    }
    if (e.key === "Delete") {
      if (e.shiftKey) clearSet();
      else if (sel) void apply(ops.deleteBox(sel), () => setSelected(null));
      return;
    }
    const step = keyStep(
      e.key,
      viewport.current?.groundAxes() ?? { away: [0, 0, -1], right: [1, 0, 0] },
    );
    if (step) {
      if (!sel || view.faces) return;
      e.preventDefault();
      stepBox(
        step,
        e.shiftKey && !e.altKey ? true : e.shiftKey,
        e.altKey,
        e.altKey && e.shiftKey,
      );
      return;
    }
    if (e.altKey) return;
    switch (k) {
      case "n":
        return addHere();
      case "[":
      case "]": {
        const at = ys.indexOf(layer);
        const to = ys[at + (k === "[" ? 1 : -1)];
        if (to != null) setView((v) => ({ ...v, layer: to }));
        return;
      }
      case "f":
        return frame();
      case "home":
        return frameBlock();
      case "m":
        return setView((v) => ({
          ...v,
          mesh:
            v.mesh === "solid" ? "ghost" : v.mesh === "ghost" ? "off" : "solid",
        }));
      case "c":
        return setView((v) => ({ ...v, cut: !v.cut }));
      case "b":
        return setView((v) => ({ ...v, borders: !v.borders }));
      case "g":
        return setUi((u) => ({ ...u, arrows: !u.arrows }));
      case "a":
        return editFaces(!view.faces);
    }
  };
  const readOnlyOrNoInfo = () => readOnly;
  const keyRef = useRef(onKey);
  keyRef.current = onKey;
  useEffect(() => {
    const h = (e: KeyboardEvent) => keyRef.current(e);
    window.addEventListener("keydown", h);
    return () => window.removeEventListener("keydown", h);
  }, []);

  const flagged = useMemo(
    () =>
      new Set(
        (composed?.findings ?? [])
          .filter((f) => f.uid)
          .map((f) => uidCell(f.uid!).join(",")),
      ),
    [composed],
  );
  const cellsOf = useMemo(() => {
    const out: Record<string, number> = {};
    for (const c of doc?.cells ?? [])
      for (const id of new Set(c.boxes.map((b) => b.control)))
        if (id) out[id] = (out[id] ?? 0) + 1;
    return out;
  }, [doc]);

  const clipText = !clip
    ? "empty"
    : clip.kind === "box"
      ? `box ${clip.box.kind}${clip.box.control ? " " + clip.box.control : ""} ${sizeText(clip.box.box)}`
      : `${clip.boxes.length} boxes of cell ${clip.at.join(", ")}`;
  const ownCell = selectedBox ? uidCell(selectedBox.uid).join(",") : "";

  const cellProps =
    doc && info
      ? {
          doc,
          layer,
          chosen: cellAt,
          set,
          flagged,
          camera: wedge,
          clipboard: clipText,
          readOnly,
          canPaste: clip != null,
          canReset: editedIn(set).length > 0,
          blockEdited: editedIn(allCells).length > 0,
          onLayer: (y: number) => setView((v) => ({ ...v, layer: y })),
          onPick: pickCell,
          onHover: setMapHover,
          onLayerAll: () => {
            setSelected(null);
            setSet(allCells.filter((c) => c[1] === layer));
          },
          onAll: () => {
            setSelected(null);
            setSet(allCells);
          },
          onAdd: addHere,
          onPaste: paste,
          onFill: fillSet,
          onClear: clearSet,
          onReset: resetSet,
          onFillBlock: fillBlock,
          onSeedBlock: seedBlock,
          onClearBlock: clearBlock,
          onResetBlock: resetBlock,
          onPreview: setPreview,
        }
      : null;

  return (
    <div id="app" className={ui.hints ? "" : "nohints"}>
      {info ? (
        <DocBar
          machines={machines}
          code={code}
          info={info}
          findings={composed?.findings.length ?? 0}
          saved={saved}
          hints={ui.hints}
          legend={ui.legend}
          onMachine={setCode}
          onHints={(hints) => setUi((u) => ({ ...u, hints }))}
          onLegend={(legend) => setUi((u) => ({ ...u, legend }))}
          onKeys={() => setKeysOpen((o) => !o)}
          onRevert={revert}
          onUndo={() => void apply(ops.undo())}
          onRedo={() => void apply(ops.redo())}
          onSave={() => void saveNow()}
          onFindings={() => setFindingsOpen(true)}
        />
      ) : (
        <header id="bar">loading</header>
      )}
      {banner ? (
        <div id="banner">
          <span>{banner}</span>
          <button id="bannerclose" onClick={() => setBanner("")}>
            Close
          </button>
        </div>
      ) : null}
      <main>
        {cellProps ? <CellsColumn {...cellProps} /> : <aside id="cells" />}
        <div id="centre">
          <div id="view">
            <div className="canvashost" ref={host} />
            <ViewOverlays
              allBoxes={allBoxes}
              mesh={view.mesh}
              cut={view.cut}
              borders={view.borders}
              arrows={ui.arrows}
              legend={ui.legend}
              off={off}
              axes={axes}
              hasBox={sel != null && !readOnly && !view.faces}
              faces={view.faces}
              onFaces={editFaces}
              note={note}
              toast={toast}
              status={`stage ${stage}${upgraded ? ` + ${upgraded}` : ""}   ${quads} quads`}
              onAllBoxes={(on) => {
                setAllBoxes(on);
                if (!on) setNote("");
              }}
              onMesh={(mesh) => setView((v) => ({ ...v, mesh }))}
              onCut={(cut) => setView((v) => ({ ...v, cut }))}
              onBorders={(borders) => setView((v) => ({ ...v, borders }))}
              onArrows={(arrows) => setUi((u) => ({ ...u, arrows }))}
              onKind={(kind) =>
                setView((v) => ({
                  ...v,
                  off: v.off.includes(kind)
                    ? v.off.filter((k) => k !== kind)
                    : [...v.off, kind],
                }))
              }
              onStep={(d, shift) => stepBox(d, shift)}
              onLook={(s: Look) => viewport.current?.look(s)}
              onFrame={frame}
              onFrameBlock={frameBlock}
            />
            {keysOpen ? <KeysList onClose={() => setKeysOpen(false)} /> : null}
          </div>
          {info ? (
            <GameStrip
              controls={info.controls}
              stageNames={info.stageNames}
              stages={info.stages}
              stage={stage}
              chosen={ctl}
              red={composed?.red ?? []}
              noOpenPose={noOpenPose}
              cellsOf={cellsOf}
              built={built}
              upgrades={info.upgrades}
              on={on}
              editing={editing}
              onUpgrade={(refit, to) => {
                const next = withUpgrade(info.upgrades, on, refit, to);
                setOn(next);
                setEditing(to ? refit.name : (Object.keys(next)[0] ?? null));
              }}
              onStage={(to) => {
                setStage(to);
                if (to < info.finishedStage) {
                  setOn({});
                  setEditing(null);
                }
              }}
              onState={(id, s) => setCtl({ ...ctl, [id]: s })}
              onForm={(form) => setCtl(withForm(info.controls, ctl, form))}
              refits={info.refits}
              finishedStage={info.finishedStage}
              fit={fit}
              onFit={(slot, choice) => setFit({ ...fit, [slot]: choice })}
              onReset={() => {
                setCtl({});
                setFit(drawnFit(info));
                setStage(info.finishedStage);
                setOn({});
                setEditing(null);
              }}
            />
          ) : null}
        </div>
        {info ? (
          <Inspector
            actions={cellProps ? <CellActions {...cellProps} fold /> : null}
            cell={cell}
            composed={composedCell}
            faceLine={view.faces && cell ? faceLine(cell) : null}
            selected={selectedBox}
            controls={info.controls}
            stage={built}
            stageNames={info.stageNames}
            editing={info.upgrades.find((u) => u.name === editing) ?? null}
            states={ctl}
            hasTargets={set.some((c) => keyOf(c) !== ownCell)}
            readOnly={readOnly}
            geoError={geoError}
            findings={composed?.findings ?? []}
            findingsOpen={findingsOpen}
            onFindings={setFindingsOpen}
            onSelect={pickBox}
            onDelete={() =>
              sel && void apply(ops.deleteBox(sel), () => setSelected(null))
            }
            onRole={setRole}
            onDoorFlag={(on) =>
              selectedBox && void apply(ops.setDoorFlag(selectedBox.uid, on))
            }
            onBox={(box) =>
              selectedBox &&
              void apply(ops.setBox(selectedBox.uid, box), undefined, "geo")
            }
            onUntil={(until) =>
              selectedBox && void apply(ops.setUntil(selectedBox.uid, until))
            }
            onCopyTo={() => toCells(false)}
            onMoveTo={() => toCells(true)}
            onCopy={copyNow}
            onFinding={pickBox}
          />
        ) : (
          <aside id="inspector" />
        )}
      </main>
    </div>
  );
}

/** The choice the finished stage draws in each refit slot. */
function drawnFit(info: MachineInfo): Record<string, string> {
  return Object.fromEntries(info.refits.map((r) => [r.slot, r.drawn]));
}
