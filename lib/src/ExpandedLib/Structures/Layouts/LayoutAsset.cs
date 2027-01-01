using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>One box of a layout cell.</summary>
/// <param name="Box">Cell units 0..1, north frame; the file holds it in sixteenths.</param>
/// <param name="Stage">The name of the first stage the box stands at, or null for the first.</param>
/// <param name="Until">The name of the first stage the box is gone at, or null for never.</param>
/// <param name="Pinned">Set by hand in the editor, not derived.</param>
public sealed record LayoutBox(
  Cuboidf Box,
  string? Stage = null,
  string? Until = null,
  bool Pinned = false
);

/// <summary>A control's box in one layout cell.</summary>
/// <param name="Id">A control id declared in the layout's <see cref="LayoutAsset.Controls"/>.</param>
/// <param name="Box">The control's selection box.</param>
public sealed record LayoutCellControl(string Id, LayoutBox Box);

/// <summary>The leaves of one door in a layout cell, boxes in cell units 0..1.</summary>
/// <param name="Control">The id of the door's control.</param>
/// <param name="Shut">The leaves while shut.</param>
/// <param name="Open">The leaves while open.</param>
/// <param name="Opening">The opening the door clears.</param>
/// <param name="OpenCollides">Whether the open leaves still collide.</param>
/// <param name="Within">The id of the door this one is set in, or null.</param>
/// <param name="Pinned">Set by hand in the editor, not derived.</param>
public sealed record LayoutDoor(
  string Control,
  IReadOnlyList<Cuboidf> Shut,
  IReadOnlyList<Cuboidf> Open,
  IReadOnlyList<Cuboidf> Opening,
  bool OpenCollides,
  string? Within = null,
  bool Pinned = false
);

/// <summary>The boxes a layout cell carries over a free cell.</summary>
/// <param name="Offset">The free cell from the carrying cell, never (0, 0, 0).</param>
/// <param name="Cell">The pieces in the free cell's units; it carries no reaches of its own.</param>
public sealed record LayoutReach(Vec3i Offset, LayoutAssetCell Cell);

/// <summary>One cell of a layout. A null box list is the key absent from the file: collision then stands
/// for the full cube and selection for one box over the collision, as in <see cref="CellBoxes"/>.</summary>
/// <param name="Pinned">The whole cell was set by hand.</param>
/// <param name="Emptied">The machine holds the cell from its first stage with no collision and no selection; the boxes
/// listed beside it all start at a refit's stage.</param>
public sealed record LayoutAssetCell(
  bool Pinned = false,
  bool Emptied = false,
  IReadOnlyList<LayoutBox>? Collision = null,
  IReadOnlyList<LayoutBox>? Selection = null,
  IReadOnlyList<LayoutBox>? Particle = null,
  IReadOnlyList<LayoutCellControl>? Controls = null,
  IReadOnlyList<LayoutDoor>? Doors = null,
  IReadOnlyList<LayoutReach>? Reach = null
) {
  /// <summary>Face letters from <c>neswud</c>, in the north frame, naming the faces of the cell another block may be
  /// placed against with a plain right click; empty for none.</summary>
  /// <value>Null is the key absent from the file: a filler cell then follows its <c>fillerOffsets</c> row, and the
  /// principal's own cell takes blocks as any block does. Always null on a reach.</value>
  public string? AttachFaces { get; init; }
}

/// <summary>A control the layout places.</summary>
/// <param name="Id">The control id, unique in the layout.</param>
/// <param name="Kind">As <see cref="BlockControl.Kind"/>; empty when the file names none.</param>
/// <param name="AlsoIds">As <see cref="BlockControl.AlsoIds"/>; null for none.</param>
/// <param name="Stage">The name of the stage that builds the control's part, or null for the first.</param>
/// <param name="Elements">Paths of the shape's elements from its root that the control's box is measured from,
/// one after <c>-</c> left out of the paths before it; null for none.</param>
public sealed record LayoutControl(
  string Id,
  string Kind = "",
  IReadOnlyList<string>? AlsoIds = null,
  string? Stage = null,
  IReadOnlyList<string>? Elements = null
);

/// <summary>Where a moving part of a layout takes its pose from.</summary>
public enum LayoutMotionSource {
  /// <summary>The clips the machine plays.</summary>
  Clip,

  /// <summary>A named number, mapped to a turn or a shift of the element.</summary>
  Value,

  /// <summary>A named angle, times a ratio.</summary>
  Spin,

  /// <summary>A stack or mesh the block supplies by name, riding on an element.</summary>
  Attachment,
}

/// <summary>A part of a layout's <c>moving</c> section, boxes at rest.</summary>
/// <param name="Name">The part's key, unique in the layout.</param>
/// <param name="Source">Where the pose comes from.</param>
/// <param name="Element">Path of the moving element; for an attachment the one whose place it takes.</param>
/// <param name="Parent">Path of the element an attachment rides on when it names none.</param>
/// <param name="Control">The control the selection boxes carry, or null.</param>
/// <param name="Selection">Voxels, north frame from the principal cell; one box may span cells.</param>
/// <param name="Collision">Collision boxes.</param>
/// <param name="Sweeps">Whether a click counts in the box swept since the last tick.</param>
/// <param name="Value">The name the block supplies; null for a clip part.</param>
/// <param name="From">A value and the degrees or voxels there; value parts only.</param>
/// <param name="To">The other end; past either end the element stays at it.</param>
/// <param name="Axis">The axis turned about or moved along.</param>
/// <param name="Slides">Whether a value part slides along the axis.</param>
/// <param name="Ratio">Turns of a spin part per turn of its angle.</param>
/// <param name="Stage">The name of the stage the part first stands at, or null for the first.</param>
public sealed record LayoutMovingPart(
  string Name,
  LayoutMotionSource Source,
  string? Element = null,
  string? Parent = null,
  string? Control = null,
  IReadOnlyList<Cuboidf>? Selection = null,
  IReadOnlyList<Cuboidf>? Collision = null,
  bool Sweeps = false,
  string? Value = null,
  (float Value, float At)? From = null,
  (float Value, float At)? To = null,
  EnumAxis Axis = EnumAxis.X,
  bool Slides = false,
  float Ratio = 1f,
  string? Stage = null
);

/// <summary>A construction stage of the layout and the shape elements it draws.</summary>
/// <param name="Name">A stage name of the definition.</param>
/// <param name="Elements">Paths of the shape's elements from its root (<c>Root/Base</c>), each drawn with
/// everything below it.</param>
/// <param name="Removes">Paths an earlier stage drew that this one draws no more; null for none.</param>
public sealed record LayoutStage(
  string Name,
  IReadOnlyList<string> Elements,
  IReadOnlyList<string>? Removes = null
);

/// <summary>
/// A layout file, checked against its block by <see cref="LayoutLoader"/>: the cells a block occupies, each
/// cell's boxes by stage and state, controls, doors, reaches into free cells and the
/// elements each construction stage draws.
/// </summary>
/// <param name="File">The file name the asset was read from.</param>
/// <param name="StageOrder">The definition's stage names in stage order; a box's stage name is its index here.</param>
/// <param name="Cells">The cells the block occupies, north frame, the principal at (0, 0, 0).</param>
/// <param name="Controls">The controls the cells and doors name.</param>
/// <param name="Stages">The elements each stage draws, one entry per stage of the definition.</param>
/// <param name="Moving">The parts that move, in file order; null for none.</param>
public sealed record LayoutAsset(
  string File,
  IReadOnlyList<string> StageOrder,
  IReadOnlyDictionary<(int X, int Y, int Z), LayoutAssetCell> Cells,
  IReadOnlyList<LayoutControl> Controls,
  IReadOnlyList<LayoutStage> Stages,
  IReadOnlyList<LayoutMovingPart>? Moving = null
) {
  /// <summary>The cells as <see cref="CellBoxes.Read"/> produces them from <c>fillerOffsets</c> rows.</summary>
  /// <returns>A cell with no box key and not emptied has no entry.</returns>
  public IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> ToCellBoxes() {
    var boxes = new Dictionary<(int X, int Y, int Z), CellBoxes>();
    foreach (var (at, cell) in Cells)
      if (CellBoxes.Read(new JsonObject(Row(cell))) is { } read)
        boxes[at] = read;
    return boxes;
  }

  /// <summary>The controls as rows of the block's table, each stage name as its index in
  /// <see cref="StageOrder"/>.</summary>
  public IReadOnlyList<BlockControl> ToControls() =>
    [
      .. Controls.Select(c => new BlockControl(
        c.Id,
        c.Kind,
        [.. c.AlsoIds ?? []],
        c.Stage == null ? 0 : IndexOf(c.Stage)
      )),
    ];

  /// <summary>The index of the first construction stage <paramref name="part"/> stands at: the later of its own
  /// stage and its control's, 0 with neither.</summary>
  internal int StageOf(LayoutMovingPart part) {
    int own = part.Stage == null ? 0 : IndexOf(part.Stage);
    string? held = Controls.FirstOrDefault(c => c.Id == part.Control)?.Stage;
    return held == null ? own : System.Math.Max(own, IndexOf(held));
  }

  private JObject Row(LayoutAssetCell cell) {
    var row = new JObject();
    if (cell.Collision != null || cell.Emptied)
      row["collisionBoxes"] = Boxes(cell.Collision ?? []);
    if (cell.Selection != null || (cell.Emptied && cell.Collision == null))
      row["selectionBoxes"] = Boxes(cell.Selection ?? []);
    if (cell.Particle != null)
      row["particleCollisionBoxes"] = Boxes(cell.Particle);
    if (cell.Controls is { Count: > 0 })
      row["controls"] = new JArray(
        cell.Controls.Select(c => new JObject {
          ["id"] = c.Id,
          ["box"] = Spanned(c.Box),
        })
      );
    if (cell.Doors is { Count: > 0 })
      row["doors"] = new JArray(
        cell.Doors.Select(d => {
          var door = new JObject {
            ["control"] = d.Control,
            ["opening"] = Corners(d.Opening),
            ["open"] = Corners(d.Open),
            ["shut"] = Corners(d.Shut),
            ["openCollides"] = d.OpenCollides,
          };
          if (d.Within != null)
            door["within"] = d.Within;
          return door;
        })
      );
    if (cell.Reach is { Count: > 0 })
      row["reach"] = new JArray(
        cell.Reach.Select(r => {
          JObject entry = Row(r.Cell);
          entry["x"] = r.Offset.X;
          entry["y"] = r.Offset.Y;
          entry["z"] = r.Offset.Z;
          return entry;
        })
      );
    return row;
  }

  private static JArray Corners(IEnumerable<Cuboidf> boxes) =>
    new(boxes.Select(ExBlockDef.Corners));

  private JArray Boxes(IEnumerable<LayoutBox> boxes) =>
    new(boxes.Select(Spanned));

  private JObject Spanned(LayoutBox box) {
    JObject corners = ExBlockDef.Corners(box.Box);
    int from = box.Stage == null ? 0 : IndexOf(box.Stage);
    if (from > 0)
      corners["stage"] = from;
    if (box.Until != null)
      corners["until"] = IndexOf(box.Until);
    return corners;
  }

  // A refit's stages follow the base's as domain:refit/stage, refit by refit in the order declared.
  private int IndexOf(string stage) {
    int refit = -1;
    int first = 0;
    string? of = null;
    for (int i = 0; i < StageOrder.Count; i++) {
      string? its = BlockLayouts.RefitOf(StageOrder[i]);
      if (its != of) {
        refit++;
        first = i;
        of = its;
      }
      if (StageOrder[i] == stage)
        return its == null ? i : StagePoint.Of(refit, i - first + 1);
    }
    throw new InvalidOperationException(
      $"layout '{File}': stage '{stage}' is not in the stage order."
    );
  }
}
