using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>An op was refused; the document is unchanged.</summary>
public sealed class BoxOpException(string message) : Exception(message);

/// <summary>What an op did.</summary>
/// <param name="Doc">The document after the op.</param>
/// <param name="Changed">The offset of the cell the op changed, null when none.</param>
public sealed record OpResult(BoxDoc Doc, int[]? Changed);

/// <summary>The edits, each a pure function of the document. An edit pins its whole cell first. Values are sixteenths
/// of the cell.</summary>
public static class BoxOps {
  private static readonly string[] Faces = ["x1", "y1", "z1", "x2", "y2", "z2"];
  private static readonly string[] Leaves = ["shut", "open", "opening"];
  internal const string DoorStands =
    "a door's leaf stands at every stage; it cannot be a refit's or gone from one";

  /// <summary>Runs one named op.</summary>
  /// <param name="doc">The document.</param>
  /// <param name="op">addBox, deleteBox, duplicateBox, moveBox, setFace, setBox, setDoes, setKind, bindControl, setRole, setUntil, setDoorFlag, unpin, fillBody, clearBoxes or batch. A box's particle switch follows it through addBox (when <c>particles</c> is given), deleteBox, duplicateBox, moveBox, setFace, setBox and setDoes.</param>
  /// <param name="args">The op's arguments by name.</param>
  /// <exception cref="BoxOpException">The document is read-only, the op is unknown or its arguments are refused.</exception>
  public static OpResult Apply(BoxDoc doc, string op, JObject args) {
    if (doc.ReadOnly)
      throw new BoxOpException($"{doc.Machine} is read-only");
    return op switch {
      "addBox" when args["particles"] != null => Particled(
        doc,
        CellArg(args),
        d => AddBoxArgs(d, args),
        (_, after) => new() { [after.Boxes[^1].Uid] = (bool)args["particles"]! }
      ),
      "addBox" => AddBoxArgs(doc, args),
      "deleteBox" => Particled(
        doc,
        UidCell(doc, UidArg(args)),
        d => DeleteBox(d, UidArg(args))
      ),
      "duplicateBox" => DuplicateParticled(
        doc,
        UidArg(args),
        args["cell"] == null ? null : CellArg(args)
      ),
      "moveBox" => Particled(
        doc,
        UidCell(doc, UidArg(args)),
        d => MoveBox(d, UidArg(args), ShiftArg(args["d"]))
      ),
      "setFace" => Particled(
        doc,
        UidCell(doc, UidArg(args)),
        d =>
          SetFace(
            d,
            UidArg(args),
            (string)args["face"]!,
            NumberArg(args["value"])
          )
      ),
      "setDoes" => SetDoes(
        doc,
        UidArg(args),
        BoolArg(args["collides"]),
        BoolArg(args["selects"]),
        BoolArg(args["particles"]),
        args.ContainsKey("control"),
        (string?)args["control"],
        (string?)args["leaf"]
      ),
      "setKind" => SetKind(doc, UidArg(args), KindArg(args["kind"])),
      "bindControl" => BindControl(doc, UidArg(args), (string?)args["id"]),
      "setUntil" => SetUntil(
        doc,
        UidArg(args),
        args["until"] is { Type: not JTokenType.Null } until
          ? (int)NumberArg(until)
          : null
      ),
      "setDoorFlag" => SetDoorFlag(
        doc,
        UidArg(args),
        (bool?)args["openCollides"] ?? false
      ),
      "setBox" => Particled(
        doc,
        UidCell(doc, UidArg(args)),
        d => SetBox(d, UidArg(args), BoxArg(args["box"]))
      ),
      "setRole" => SetRole(
        doc,
        UidArg(args),
        KindArg(args["kind"]),
        (string?)args["control"],
        (string?)args["leaf"]
      ),
      "batch" => Batch(doc, args["ops"] as JArray),
      "toggleAttach" => ToggleAttach(
        doc,
        CellArg(args),
        (string?)args["face"] ?? ""
      ),
      "unpin" => Unpin(doc, CellArg(args)),
      "fillBody" => FillBody(doc, args["cell"] == null ? null : CellArg(args)),
      "clearBoxes" => ClearBoxes(
        doc,
        args["cell"] == null ? null : CellArg(args)
      ),
      _ => throw new BoxOpException($"no op {op}"),
    };
  }

  /// <summary>Adds a box to a cell.</summary>
  /// <param name="doc">The document.</param>
  /// <param name="cell">The cell offset; the block must have the cell.</param>
  /// <param name="kind">The kind of the box.</param>
  /// <param name="box">Six whole sixteenths.</param>
  /// <param name="control">The control or door id; required for Control and Door.</param>
  /// <param name="leaf">For a Door box shut, open or opening.</param>
  /// <param name="openCollides">For a Door box, the open-collides flag the cell takes for the door; null keeps the cell's flag, false when it has none.</param>
  /// <exception cref="BoxOpException">A value is refused, or a min face is not below its max face.</exception>
  public static OpResult AddBox(
    BoxDoc doc,
    int[] cell,
    BoxKind kind,
    double[] box,
    string? control = null,
    string? leaf = null,
    bool? openCollides = null
  ) {
    foreach (double v in box)
      CheckValue(v);
    CheckOrder(box);
    if (
      kind is BoxKind.Door or BoxKind.Control
      && string.IsNullOrEmpty(control)
    )
      throw new BoxOpException($"a {kind} box needs a control id");
    if (kind == BoxKind.Door && !Leaves.Contains(leaf))
      throw new BoxOpException(
        "a door box needs a leaf: shut, open or opening"
      );
    if (kind != BoxKind.Door)
      leaf = null;
    if (kind is not (BoxKind.Door or BoxKind.Control or BoxKind.Body))
      control = null;
    int at = CellAt(doc, cell);
    return Edit(
      doc,
      at,
      c => {
        Cell next = c with {
          Boxes = c.Boxes.Add(
            new DocBox($"{c.X},{c.Y},{c.Z}/{c.Next}", kind, box, control, leaf)
          ),
          Next = c.Next + 1,
        };
        return
          kind == BoxKind.Door
          && (openCollides != null || !c.OpenCollides.ContainsKey(control!))
          ? next with {
            OpenCollides = c.OpenCollides.SetItem(
              control!,
              openCollides ?? false
            ),
          }
          : next;
      }
    );
  }

  /// <summary>Removes a box. The last leaf of a door takes the door's flag with it.</summary>
  /// <exception cref="BoxOpException">The uid names no box.</exception>
  public static OpResult DeleteBox(BoxDoc doc, string uid) {
    (int at, DocBox box) = Find(doc, uid);
    return Edit(
      doc,
      at,
      c => {
        Cell next = c with { Boxes = c.Boxes.RemoveAll(b => b.Uid == uid) };
        return
          box.Kind == BoxKind.Door
          && !next.Boxes.Any(b =>
            b.Kind == BoxKind.Door && b.Control == box.Control
          )
          ? next with {
            OpenCollides = next.OpenCollides.Remove(box.Control!),
          }
          : next;
      }
    );
  }

  /// <summary>Copies a box into a cell, the same one when <paramref name="cell"/> is null.</summary>
  /// <exception cref="BoxOpException">The uid names no box or the cell is not the block's.</exception>
  public static OpResult DuplicateBox(BoxDoc doc, string uid, int[]? cell) {
    (int from, DocBox box) = Find(doc, uid);
    int to = cell == null ? from : CellAt(doc, cell);
    return Edit(
      doc,
      to,
      c => {
        DocBox source = from == to ? c.Boxes.First(b => b.Uid == uid) : box;
        Cell next = c with {
          Boxes = c.Boxes.Add(
            source with {
              Uid = $"{c.X},{c.Y},{c.Z}/{c.Next}",
            }
          ),
          Next = c.Next + 1,
        };
        return
          box.Kind == BoxKind.Door && !c.OpenCollides.ContainsKey(box.Control!)
          ? next with {
            OpenCollides = c.OpenCollides.Add(box.Control!, false),
          }
          : next;
      }
    );
  }

  /// <summary>Moves a box by whole sixteenths.</summary>
  /// <param name="d">The shift on x, y and z; whole numbers.</param>
  /// <exception cref="BoxOpException">A shift is not whole.</exception>
  public static OpResult MoveBox(BoxDoc doc, string uid, double[] d) {
    foreach (double v in d)
      if (v != Math.Round(v))
        throw new BoxOpException($"{v} is not a whole sixteenth");
    (int at, DocBox box) = Find(doc, uid);
    return Replace(
      doc,
      at,
      uid,
      b => b with { Box = [.. b.Box.Select((v, i) => v + d[i % 3])] }
    );
  }

  private static void CheckOrder(double[] box) {
    for (int a = 0; a < 3; a++)
      if (box[a] >= box[a + 3])
        throw new BoxOpException($"{Faces[a]} must stay below {Faces[a + 3]}");
  }

  /// <summary>Sets one face of a box.</summary>
  /// <param name="face">x1, y1, z1, x2, y2 or z2.</param>
  /// <param name="value">A whole sixteenth.</param>
  /// <exception cref="BoxOpException">The face is unknown, the value is not whole, or a min face would reach its max face.</exception>
  public static OpResult SetFace(
    BoxDoc doc,
    string uid,
    string face,
    double value
  ) {
    int f = Array.IndexOf(Faces, face);
    if (f < 0)
      throw new BoxOpException($"no face {face}");
    CheckValue(value);
    (int at, DocBox box) = Find(doc, uid);
    return Replace(
      doc,
      at,
      uid,
      b => {
        double[] set = [.. b.Box];
        set[f] = value;
        CheckOrder(set);
        return b with { Box = set };
      }
    );
  }

  /// <summary>Sets all six faces of a box at once.</summary>
  /// <param name="box">Six whole sixteenths, each min face below its max face.</param>
  /// <exception cref="BoxOpException">The uid names no box, or a value is refused.</exception>
  public static OpResult SetBox(BoxDoc doc, string uid, double[] box) {
    foreach (double v in box)
      CheckValue(v);
    CheckOrder(box);
    (int at, _) = Find(doc, uid);
    return Replace(doc, at, uid, b => b with { Box = box });
  }

  /// <summary>Sets the kind, the control id and the door leaf of a box together, checked as <see cref="AddBox"/>
  /// checks them. A control id a kind does not carry is dropped, a leaf of a non-door box is dropped, and the cell's
  /// door flags follow the leaves it still has.</summary>
  /// <exception cref="BoxOpException">The uid names no box, a Control or Door box has no control id, a Door box
  /// has no leaf, or one is asked of a box that does not stand at every stage.</exception>
  public static OpResult SetRole(
    BoxDoc doc,
    string uid,
    BoxKind kind,
    string? control,
    string? leaf
  ) {
    if (string.IsNullOrEmpty(control))
      control = null;
    if (kind is BoxKind.Door or BoxKind.Control && control == null)
      throw new BoxOpException($"a {kind} box needs a control id");
    if (kind == BoxKind.Door && !Leaves.Contains(leaf))
      throw new BoxOpException(
        "a door box needs a leaf: shut, open or opening"
      );
    if (kind != BoxKind.Door)
      leaf = null;
    if (kind is not (BoxKind.Door or BoxKind.Control or BoxKind.Body))
      control = null;
    (int at, DocBox box) = Find(doc, uid);
    if (kind == BoxKind.Door && (box.Stage > 0 || box.Until != null))
      throw new BoxOpException(DoorStands);
    return Edit(
      doc,
      at,
      c =>
        DoorFlags(
          c with {
            Boxes = c
              .Boxes.Select(b =>
                b.Uid == uid
                  ? b with {
                    Kind = kind,
                    Control = control,
                    Leaf = leaf,
                  }
                  : b
              )
              .ToImmutableList(),
          }
        )
    );
  }

  /// <summary>Sets what a box does as the three switches, and with them its kind. A box of a door control is a door
  /// leaf whose collision the leaf and the cell's flag decide; a box of another control selects; a box of the block
  /// is a body, collision or selection box, or a particle box when only particles are on. The cell's particle boxes
  /// are rewritten to match.</summary>
  /// <param name="collides">Whether the box collides; ignored for a door leaf.</param>
  /// <param name="selects">Whether the box selects; ignored for a door leaf, refused off for a control's box.</param>
  /// <param name="particles">Whether the box stops particles.</param>
  /// <param name="rebind">True to set the control and leaf from the next two arguments; false to keep them.</param>
  /// <param name="control">The control id the box belongs to, null or empty for the block.</param>
  /// <param name="leaf">For a door control shut, open or opening; null keeps the box's leaf, else shut.</param>
  /// <exception cref="BoxOpException">The uid names no box or a particle box that is another box's switch, a control's
  /// box does not select, a box does nothing, or the leaf is unknown.</exception>
  public static OpResult SetDoes(
    BoxDoc doc,
    string uid,
    bool collides,
    bool selects,
    bool particles,
    bool rebind = false,
    string? control = null,
    string? leaf = null
  ) {
    (int at, DocBox box) = Find(doc, uid);
    if (BoxDoes.IsRecord(doc.Cells[at], box))
      throw new BoxOpException("a particle box belongs to the box it copies");
    if (!rebind) {
      control = box.Control;
      leaf = box.Leaf;
    }
    if (string.IsNullOrEmpty(control))
      control = null;
    bool door = rebind
      ? doc.Controls.Any(c => c.Id == control && c.Kind == "door")
      : box.Kind == BoxKind.Door;
    BoxKind kind;
    if (door) {
      kind = BoxKind.Door;
      leaf ??= box.Kind == BoxKind.Door ? box.Leaf : "shut";
    } else if (control != null) {
      if (!selects)
        throw new BoxOpException("a control's box selects");
      kind = collides ? BoxKind.Body : BoxKind.Control;
      leaf = null;
    } else {
      leaf = null;
      kind =
        collides && selects ? BoxKind.Body
        : collides ? BoxKind.Collision
        : selects ? BoxKind.Selection
        : particles ? BoxKind.Particle
        : throw new BoxOpException(
          "a box needs to collide, select or stop particles"
        );
    }
    return Particled(
      doc,
      UidCell(doc, uid),
      d => SetRole(d, uid, kind, control, leaf),
      (_, _) => new() { [uid] = particles || kind == BoxKind.Particle }
    );
  }

  private static OpResult AddBoxArgs(BoxDoc doc, JObject args) =>
    AddBox(
      doc,
      CellArg(args),
      KindArg(args["kind"]),
      BoxArg(args["box"]),
      (string?)args["control"],
      (string?)args["leaf"],
      (bool?)args["openCollides"]
    );

  private static int[] UidCell(BoxDoc doc, string uid) {
    Cell c = doc.Cells[Find(doc, uid).Cell];
    return [c.X, c.Y, c.Z];
  }

  private static OpResult Particled(
    BoxDoc doc,
    int[] cell,
    Func<BoxDoc, OpResult> op,
    Func<Cell, Cell, Dictionary<string, bool>>? set = null
  ) {
    int at = CellAt(doc, cell);
    Cell before = doc.Cells[at];
    Dictionary<string, bool> on = BoxDoes.Map(before);
    OpResult r = op(
      doc with {
        Cells = doc.Cells.SetItem(at, BoxDoes.Strip(before)),
      }
    );
    Cell after = r.Doc.Cells[at];
    foreach ((string k, bool v) in set?.Invoke(before, after) ?? [])
      on[k] = v;
    return r with {
      Doc = r.Doc with {
        Cells = r.Doc.Cells.SetItem(at, BoxDoes.Sync(after, on)),
      },
    };
  }

  private static OpResult DuplicateParticled(
    BoxDoc doc,
    string uid,
    int[]? cell
  ) {
    (int from, _) = Find(doc, uid);
    bool particles = BoxDoes.Map(doc.Cells[from])[uid];
    return Particled(
      doc,
      cell ?? [doc.Cells[from].X, doc.Cells[from].Y, doc.Cells[from].Z],
      d => DuplicateBox(d, uid, cell),
      (_, after) => new() { [after.Boxes[^1].Uid] = particles }
    );
  }

  private static Cell DoorFlags(Cell c) {
    HashSet<string> doors =
    [
      .. c.Boxes.Where(b => b.Kind == BoxKind.Door).Select(b => b.Control!),
    ];
    var flags = ImmutableDictionary.CreateBuilder<string, bool>();
    foreach (string d in doors)
      flags[d] = c.OpenCollides.GetValueOrDefault(d);
    return c with { OpenCollides = flags.ToImmutable() };
  }

  /// <summary>Runs ops in order as one step.</summary>
  /// <param name="ops">An array of <c>{op, args}</c>; undo, redo, revert and batch are not allowed inside.</param>
  /// <returns>The document after every op; Changed is null.</returns>
  /// <exception cref="BoxOpException">An op is refused: the message names its place in the list and the cell it
  /// addressed, and the document is unchanged.</exception>
  public static OpResult Batch(BoxDoc doc, JArray? ops) {
    if (ops == null)
      throw new BoxOpException("a batch needs a list of ops");
    BoxDoc now = doc;
    for (int i = 0; i < ops.Count; i++) {
      string op = (string?)ops[i]?["op"] ?? "";
      JObject args = ops[i]?["args"] as JObject ?? [];
      try {
        if (op is "undo" or "redo" or "revert" or "batch")
          throw new BoxOpException($"{op} cannot run inside a batch");
        now = Apply(now, op, args).Doc;
      } catch (BoxOpException e) {
        throw new BoxOpException(
          $"op {i + 1} ({op}) at {Where(args)}: {e.Message}"
        );
      }
    }
    return new OpResult(now, null);
  }

  private static string Where(JObject args) =>
    args["cell"] is JArray { Count: 3 } a
      ? $"cell {(int)a[0]},{(int)a[1]},{(int)a[2]}"
    : (string?)args["uid"] is { } uid ? $"cell {uid.Split('/')[0]}"
    : "the block";

  /// <summary>Changes what a box does. Control keeps its id and needs one; Body keeps it; the rest drop it.</summary>
  /// <exception cref="BoxOpException">A door box is involved, or Control is asked of a box with no id.</exception>
  public static OpResult SetKind(BoxDoc doc, string uid, BoxKind kind) {
    (int at, DocBox box) = Find(doc, uid);
    if (box.Kind == BoxKind.Door || kind == BoxKind.Door)
      throw new BoxOpException("a door leaf keeps its kind");
    if (kind == BoxKind.Control && box.Control == null)
      throw new BoxOpException(
        "a control box needs a control id; bind one first"
      );
    return Replace(
      doc,
      at,
      uid,
      b =>
        b with {
          Kind = kind,
          Control = kind is BoxKind.Control or BoxKind.Body ? b.Control : null,
        }
    );
  }

  /// <summary>Binds a Body or Control box to a control id, or frees a Body box with null.</summary>
  /// <exception cref="BoxOpException">The box is of another kind, or a Control box is freed.</exception>
  public static OpResult BindControl(BoxDoc doc, string uid, string? id) {
    (int at, DocBox box) = Find(doc, uid);
    if (box.Kind is not (BoxKind.Body or BoxKind.Control))
      throw new BoxOpException($"a {box.Kind} box takes no control id");
    if (string.IsNullOrEmpty(id))
      id = null;
    if (id == null && box.Kind == BoxKind.Control)
      throw new BoxOpException("a control box needs a control id");
    return Replace(doc, at, uid, b => b with { Control = id });
  }

  /// <summary>Sets the first stage a box is gone at, for the box and its particle switch.</summary>
  /// <param name="until">An index of <see cref="BoxDoc.Stages"/>; null for a box that stays.</param>
  /// <exception cref="BoxOpException">The uid names no box, the box is a door leaf, or the stage is not one after
  /// the stage the box stands from.</exception>
  public static OpResult SetUntil(BoxDoc doc, string uid, int? until) {
    (int at, DocBox box) = Find(doc, uid);
    if (box.Kind == BoxKind.Door)
      throw new BoxOpException(DoorStands);
    if (until <= box.Stage || until >= (doc.Stages?.Count ?? 0))
      throw new BoxOpException($"the box cannot be gone from stage {until}");
    Cell cell = doc.Cells[at];
    HashSet<string> with =
    [
      uid,
      .. cell
        .Boxes.Where(b =>
          BoxDoes.IsRecord(cell, b) && b.Box.SequenceEqual(box.Box)
        )
        .Select(b => b.Uid),
    ];
    return Edit(
      doc,
      at,
      c =>
        c with {
          Boxes = c.Boxes.ConvertAll(b =>
            with.Contains(b.Uid) ? b with { Until = until } : b
          ),
        }
    );
  }

  /// <summary>Sets whether a door's open leaves still collide.</summary>
  /// <exception cref="BoxOpException">The uid names no door leaf.</exception>
  public static OpResult SetDoorFlag(BoxDoc doc, string uid, bool openCollides) {
    (int at, DocBox box) = Find(doc, uid);
    if (box.Kind != BoxKind.Door)
      throw new BoxOpException("only a door leaf has the open-collides flag");
    return Edit(
      doc,
      at,
      c =>
        c with {
          OpenCollides = c.OpenCollides.SetItem(box.Control!, openCollides),
        }
    );
  }

  /// <summary>Returns a cell to what the golden ships.</summary>
  /// <exception cref="BoxOpException">The cell is not pinned or not the block's.</exception>
  public static OpResult Unpin(BoxDoc doc, int[] cell) {
    int at = CellAt(doc, cell);
    if (!doc.Cells[at].Pinned)
      throw new BoxOpException(
        $"cell {cell[0]},{cell[1]},{cell[2]} is not pinned"
      );
    return new OpResult(
      doc with {
        Cells = doc.Cells.SetItem(
          at,
          doc.Measured[at] with {
            AttachFaces = doc.Cells[at].AttachFaces,
          }
        ),
      },
      cell
    );
  }

  private static readonly (char Letter, int X, int Y, int Z)[] Sides =
  [
    ('n', 0, 0, -1),
    ('e', 1, 0, 0),
    ('s', 0, 0, 1),
    ('w', -1, 0, 0),
    ('u', 0, 1, 0),
    ('d', 0, -1, 0),
  ];

  /// <summary>The faces of a cell that no other cell of the block stands against, letters in the order
  /// <c>neswud</c>.</summary>
  public static string OuterFaces(BoxDoc doc, Cell c) =>
    string.Concat(
      Sides
        .Where(s => doc.IndexOf(c.X + s.X, c.Y + s.Y, c.Z + s.Z) < 0)
        .Select(s => s.Letter)
    );

  /// <summary>Turns one outer face of a cell on or off in its <c>attachFaces</c>. The letters are written in the
  /// order <c>neswud</c>, outer faces only; with none left the cell has no key. No box changes and the cell is not
  /// pinned.</summary>
  /// <param name="face">One letter of <c>neswud</c>, north frame.</param>
  /// <exception cref="BoxOpException">The block has no such cell, the letter is none of <c>neswud</c>, or another
  /// cell of the block stands against the face.</exception>
  public static OpResult ToggleAttach(BoxDoc doc, int[] cell, string face) {
    int at = CellAt(doc, cell);
    Cell c = doc.Cells[at];
    if (face.Length != 1 || !Sides.Any(s => s.Letter == face[0]))
      throw new BoxOpException($"a face is one of neswud, not '{face}'");
    string outer = OuterFaces(doc, c);
    if (!outer.Contains(face[0]))
      throw new BoxOpException(
        $"face {face} of cell {cell[0]},{cell[1]},{cell[2]} stands against another cell of the block"
      );
    string had = c.AttachFaces ?? "";
    string now = string.Concat(
      outer.Where(l => had.Contains(l) != (l == face[0]))
    );
    return new OpResult(
      doc with {
        Cells = doc.Cells.SetItem(
          at,
          c with {
            AttachFaces = now.Length == 0 ? null : now,
          }
        ),
      },
      cell
    );
  }

  /// <summary>Pins a cell, or every cell of the block, with no boxes: no collision and nothing to select there.</summary>
  /// <param name="cell">The cell offset; null for every cell.</param>
  /// <exception cref="BoxOpException">The document is read-only, or the block has no such cell.</exception>
  public static OpResult ClearBoxes(BoxDoc doc, int[]? cell) {
    if (doc.ReadOnly)
      throw new BoxOpException($"{doc.Machine} is read-only");
    int only = cell == null ? -1 : CellAt(doc, cell);
    return new OpResult(
      doc with {
        Cells = doc.Cells.ConvertAll(c =>
          only >= 0 && doc.Cells[only] != c
            ? c
            : c with {
              Pinned = true,
              SelectionNull = false,
              Boxes = [],
              OpenCollides = ImmutableDictionary<string, bool>.Empty,
            }
        ),
      },
      cell
    );
  }

  /// <summary>Pins a cell, or every cell of the block, as one full-cell body box with no control id; the cells' other
  /// boxes and door flags go.</summary>
  /// <param name="cell">The cell offset; null for every cell.</param>
  /// <exception cref="BoxOpException">The document is read-only, or the block has no such cell.</exception>
  public static OpResult FillBody(BoxDoc doc, int[]? cell = null) {
    if (doc.ReadOnly)
      throw new BoxOpException($"{doc.Machine} is read-only");
    int only = cell == null ? -1 : CellAt(doc, cell);
    return new OpResult(
      doc with {
        Cells = doc.Cells.ConvertAll(c =>
          only >= 0 && doc.Cells[only] != c
            ? c
            : c with {
              Pinned = true,
              SelectionNull = false,
              Boxes =
              [
                new DocBox(
                  $"{c.X},{c.Y},{c.Z}/{c.Next}",
                  BoxKind.Body,
                  [0, 0, 0, 16, 16, 16]
                ),
              ],
              OpenCollides = ImmutableDictionary<string, bool>.Empty,
              Next = c.Next + 1,
            }
        ),
      },
      cell
    );
  }

  /// <summary>The cell as a pinned one: a selection derived from the collision becomes boxes of its own.</summary>
  public static Cell Pin(Cell c) {
    if (c.Pinned)
      return c;
    var boxes = c.Boxes;
    if (c.SelectionNull) {
      bool controls = c.Boxes.Any(b =>
        b.Kind is BoxKind.Control or BoxKind.Door
      );
      List<DocBox> body = [.. c.Boxes.Where(b => b.Kind == BoxKind.Collision)];
      List<DocBox> bodies = [.. c.Boxes.Where(b => b.Kind == BoxKind.Body)];
      if (controls || body.Count + bodies.Count == 1)
        boxes = boxes.ConvertAll(b =>
          b.Kind == BoxKind.Collision ? b with { Kind = BoxKind.Body } : b
        );
      else if (body.Count > 0) {
        double[] bounds = [.. body[0].Box];
        foreach (DocBox b in body)
          for (int i = 0; i < 3; i++) {
            bounds[i] = Math.Min(bounds[i], b.Box[i]);
            bounds[i + 3] = Math.Max(bounds[i + 3], b.Box[i + 3]);
          }
        boxes = boxes.Add(
          new DocBox($"{c.X},{c.Y},{c.Z}/{c.Next}", BoxKind.Selection, bounds)
        );
        c = c with { Next = c.Next + 1 };
      }
    }
    return c with { Pinned = true, SelectionNull = false, Boxes = boxes };
  }

  private static OpResult Edit(BoxDoc doc, int at, Func<Cell, Cell> change) {
    Cell cell = change(Pin(doc.Cells[at]));
    return new OpResult(
      doc with {
        Cells = doc.Cells.SetItem(at, cell),
      },
      [cell.X, cell.Y, cell.Z]
    );
  }

  private static OpResult Replace(
    BoxDoc doc,
    int at,
    string uid,
    Func<DocBox, DocBox> change
  ) =>
    Edit(
      doc,
      at,
      c =>
        c with {
          Boxes = c
            .Boxes.Select(b => b.Uid == uid ? change(b) : b)
            .ToImmutableList(),
        }
    );

  private static (int Cell, DocBox Box) Find(BoxDoc doc, string uid) {
    for (int i = 0; i < doc.Cells.Count; i++)
      foreach (DocBox b in doc.Cells[i].Boxes)
        if (b.Uid == uid)
          return (i, b);
    throw new BoxOpException($"no box {uid}");
  }

  private static int CellAt(BoxDoc doc, int[] cell) {
    int at = doc.IndexOf(cell[0], cell[1], cell[2]);
    if (at < 0)
      throw new BoxOpException(
        $"the block has no cell {cell[0]},{cell[1]},{cell[2]}"
      );
    return at;
  }

  private static void CheckValue(double v) {
    if (v != Math.Round(v))
      throw new BoxOpException($"{v} is not a whole sixteenth");
  }

  private static string UidArg(JObject args) =>
    (string?)args["uid"] ?? throw new BoxOpException("the op needs a uid");

  private static int[] CellArg(JObject args) =>
    args["cell"] is JArray { Count: 3 } a
      ? [(int)a[0], (int)a[1], (int)a[2]]
      : throw new BoxOpException("the op needs a cell of three numbers");

  private static BoxKind KindArg(JToken? t) =>
    Enum.TryParse((string?)t, true, out BoxKind k) && Enum.IsDefined(k)
      ? k
      : throw new BoxOpException($"no kind {t}");

  private static bool BoolArg(JToken? t) =>
    t is { Type: JTokenType.Boolean }
      ? (bool)t
      : throw new BoxOpException("a true or false is needed");

  private static double NumberArg(JToken? t) =>
    t is { Type: JTokenType.Integer or JTokenType.Float }
      ? (double)t
      : throw new BoxOpException("a number is needed");

  private static double[] BoxArg(JToken? t) =>
    t is JArray { Count: 6 } a
      ? [.. a.Select(NumberArg)]
      : throw new BoxOpException("a box is six numbers");

  private static double[] ShiftArg(JToken? t) =>
    t is JArray { Count: 3 } a
      ? [.. a.Select(NumberArg)]
      : throw new BoxOpException("a shift is three numbers");
}
