using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>A box a cell answers with, in sixteenths of the cell.</summary>
/// <param name="Box">x1, y1, z1, x2, y2, z2.</param>
/// <param name="Uid">The document box it comes from; empty for the one body box derived over several.</param>
/// <param name="Id">The control or door id a selection box answers to, null for none.</param>
public sealed record Placed(double[] Box, string Uid, string? Id);

/// <summary>What one cell collides and selects with.</summary>
/// <param name="Collision">Door leaves then body, in compose order.</param>
/// <param name="Selection">Door leaves, control boxes, then body, in compose order.</param>
/// <param name="Particle">The box the cell's particles hit: its Particle boxes, else its collision.</param>
public sealed record ComposedCell(
  IReadOnlyList<Placed> Collision,
  IReadOnlyList<Placed> Selection,
  IReadOnlyList<Placed> Particle
);

/// <summary>A problem the editor can see in the document without the game.</summary>
/// <param name="Code">grid, unknownControl, overlap or idlessSelection.</param>
/// <param name="Uid">The box at fault.</param>
/// <param name="Message">What is wrong, for the page.</param>
public sealed record Finding(string Code, string Uid, string Message);

/// <summary>The port of exlib's <c>ControlBoxes.Compose</c> over document boxes, the checks the page shows, and the
/// states a stage and a list of overrides give.</summary>
public static class Compose {
  /// <summary>The state of each control for a stage: Hidden above its stage, else the override or Shown.</summary>
  /// <param name="doc">The document.</param>
  /// <param name="stage">The stages built.</param>
  /// <param name="overrides">Control or door id to the state it is held at; wins over the stage.</param>
  public static Func<string, ControlState> States(
    BoxDoc doc,
    Built stage,
    IReadOnlyDictionary<string, ControlState> overrides
  ) =>
    id =>
      overrides.TryGetValue(id, out ControlState s) ? s
      : doc.Controls.Any(c => c.Id == id && !stage.Reached(c.Stage))
        ? ControlState.Hidden
      : ControlState.Shown;

  /// <summary>One cell's boxes for the given states, as exlib composes them: door leaves, control boxes, then the
  /// body. A Hidden control or door drops its box. With no selection left and something hidden, the body box stands
  /// unless <paramref name="keepEmpty"/>.</summary>
  /// <param name="within">Door id to the door it is set in: its leaves drop while that door is not Shown. Null is
  /// none.</param>
  /// <param name="stage">The stages built; a box of a layout file that stands from a later stage or is gone
  /// by this one is left out. The default shows every box of the document.</param>
  public static ComposedCell Of(
    Cell cell,
    Func<string, ControlState> state,
    bool keepEmpty,
    IReadOnlyDictionary<string, string>? within = null,
    Built? stage = null
  ) {
    cell = AtStage(cell, stage ?? int.MaxValue);
    var collision = new List<Placed>();
    var selection = new List<Placed>();
    bool hidden = false;

    IEnumerable<DocBox> doors = cell.Boxes.Where(b => b.Kind == BoxKind.Door);
    foreach (string control in doors.Select(b => b.Control!).Distinct()) {
      if (
        within?.GetValueOrDefault(control) is { } outer
        && state(outer) != ControlState.Shown
      )
        continue;
      ControlState s = state(control);
      if (s == ControlState.Hidden) {
        hidden = true;
        continue;
      }
      bool open = s == ControlState.Open;
      foreach (
        DocBox leaf in doors.Where(b =>
          b.Control == control && b.Leaf == (open ? "open" : "shut")
        )
      ) {
        selection.Add(new Placed(leaf.Box, leaf.Uid, control));
        if (!open || cell.OpenCollides.GetValueOrDefault(control))
          collision.Add(new Placed(leaf.Box, leaf.Uid, null));
      }
    }

    List<DocBox> body =
    [
      .. cell.Boxes.Where(b =>
        b.Kind is BoxKind.Body or BoxKind.Collision
        && (b.Control == null || state(b.Control) != ControlState.Hidden)
      ),
    ];
    collision.AddRange(body.Select(b => new Placed(b.Box, b.Uid, null)));

    List<DocBox> controls = [.. cell.Boxes.Where(IsControl)];
    foreach (DocBox control in controls)
      if (state(control.Control!) == ControlState.Hidden)
        hidden = true;
      else
        selection.Add(new Placed(control.Box, control.Uid, control.Control));

    int doorCount = doors.Select(b => b.Control).Distinct().Count();
    if (cell.SelectionNull)
      selection.AddRange(BodyBoxes(body, doorCount + controls.Count));
    else
      selection.AddRange(
        cell.Boxes.Where(b =>
            b.Kind == BoxKind.Selection
            || (b.Kind == BoxKind.Body && b.Control == null)
          )
          .Select(b => new Placed(b.Box, b.Uid, null))
      );

    if (selection.Count == 0 && hidden && !keepEmpty)
      selection.AddRange(BodyBoxes(body, doorCount + controls.Count));

    List<DocBox> particles =
    [
      .. cell.Boxes.Where(b => b.Kind == BoxKind.Particle),
    ];
    return new ComposedCell(
      collision,
      selection,
      particles.Count > 0
        ? [.. particles.Select(b => new Placed(b.Box, b.Uid, null))]
        : collision
    );
  }

  /// <summary>The cell with the boxes a layout file stands at another stage than <paramref name="stage"/> taken out.</summary>
  public static Cell AtStage(Cell cell, Built stage) =>
    cell.Boxes.All(b => Stands(b, stage))
      ? cell
      : cell with {
        Boxes = cell.Boxes.RemoveAll(b => !Stands(b, stage)),
      };

  private static bool Stands(DocBox b, Built stage) =>
    stage.Reached(b.Stage) && !(b.Until is { } until && stage.Reached(until));

  /// <summary>Door id to the door it is set in, for <see cref="Of"/>.</summary>
  public static IReadOnlyDictionary<string, string> Within(BoxDoc doc) =>
    doc
      .Controls.Where(c => c.Within != null)
      .ToDictionary(c => c.Id, c => c.Within!);

  /// <summary>Whether a box is a control's selection box.</summary>
  public static bool IsControl(DocBox b) =>
    b.Kind == BoxKind.Control || (b.Kind == BoxKind.Body && b.Control != null);

  private static IEnumerable<Placed> BodyBoxes(
    List<DocBox> body,
    int doorsAndControls
  ) {
    if (doorsAndControls > 0)
      return body.Select(b => new Placed(b.Box, b.Uid, null));
    if (body.Count == 0)
      return [];
    double[] bounds = [.. body[0].Box];
    foreach (DocBox b in body)
      for (int i = 0; i < 3; i++) {
        bounds[i] = Math.Min(bounds[i], b.Box[i]);
        bounds[i + 3] = Math.Max(bounds[i + 3], b.Box[i + 3]);
      }
    return [new Placed(bounds, "", null)];
  }

  /// <summary>The ids of controls with no box in any cell, in the order the block declares them. A control a moving
  /// part carries is not asked for one.</summary>
  public static IReadOnlyList<string> Unbound(BoxDoc doc) =>
    [
      .. doc
        .Controls.Where(c =>
          !c.Tracked
          && !doc.Cells.Any(cell =>
            cell.Boxes.Any(b =>
              b.Control == c.Id && b.Kind != BoxKind.Selection
            )
          )
        )
        .Select(c => c.Id),
    ];

  /// <summary>How many selecting boxes with no control id a cell holding a control box may carry, its one box cut
  /// around the control; a cell with no control box may carry one.</summary>
  public const int IdlessBesideControl = 4;

  /// <summary>The cheap checks on the pinned cells: a face off the sixteenth grid or outside -8..24, a control id
  /// the block does not declare, control boxes of different ids overlapping in structure space, and a selection
  /// box with no id in a cell that selects through more boxes with no id than the game's box law takes (one, or
  /// <see cref="IdlessBesideControl"/> beside a control box).</summary>
  public static IReadOnlyList<Finding> Findings(BoxDoc doc) {
    var found = new List<Finding>();
    HashSet<string> known = [.. doc.Controls.Select(c => c.Id)];
    foreach (Cell cell in doc.Cells.Where(c => c.Pinned))
      foreach (DocBox b in cell.Boxes) {
        if (b.Box.Any(v => v != Math.Round(v)))
          found.Add(
            new Finding("grid", b.Uid, "a face is off the sixteenth grid")
          );
        if (b.Control != null && !known.Contains(b.Control))
          found.Add(
            new Finding(
              "unknownControl",
              b.Uid,
              $"the block has no control {b.Control}"
            )
          );
      }

    foreach (Cell cell in doc.Cells.Where(c => c.Pinned)) {
      int idless = cell.Boxes.Count(b =>
        b.Kind == BoxKind.Selection
        || (b.Kind == BoxKind.Body && b.Control == null)
      );
      int allowed = cell.Boxes.Any(IsControl) ? IdlessBesideControl : 1;
      if (idless <= allowed)
        continue;
      foreach (DocBox b in cell.Boxes.Where(b => b.Kind == BoxKind.Selection))
        found.Add(
          new Finding(
            "idlessSelection",
            b.Uid,
            $"the cell selects through {idless} boxes with no control id; the game takes {allowed}"
          )
        );
    }

    var all = doc
      .Cells.SelectMany(c =>
        c.Boxes.Where(IsControl)
          .Select(b => (Cell: c, Box: b, Pinned: c.Pinned))
      )
      .ToList();
    for (int i = 0; i < all.Count; i++)
      for (int j = i + 1; j < all.Count; j++) {
        var a = all[i];
        var b = all[j];
        if ((!a.Pinned && !b.Pinned) || a.Box.Control == b.Box.Control)
          continue;
        if (Overlap(a.Cell, a.Box, b.Cell, b.Box))
          found.Add(
            new Finding(
              "overlap",
              (a.Pinned ? a : b).Box.Uid,
              $"controls {a.Box.Control} and {b.Box.Control} overlap"
            )
          );
      }
    return found;
  }

  private static bool Overlap(Cell ca, DocBox a, Cell cb, DocBox b) {
    int[] oa = [ca.X, ca.Y, ca.Z];
    int[] ob = [cb.X, cb.Y, cb.Z];
    for (int i = 0; i < 3; i++) {
      double lo = Math.Max(a.Box[i] + oa[i] * 16, b.Box[i] + ob[i] * 16);
      double hi = Math.Min(
        a.Box[i + 3] + oa[i] * 16,
        b.Box[i + 3] + ob[i] * 16
      );
      if (hi - lo <= 1e-9)
        return false;
    }
    return true;
  }
}
