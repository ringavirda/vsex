using System.Collections.Generic;
using System.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>What a box does as three switches: collides, selects, stops particles. The switches are read from the box's
/// kind. A cell with no Particle box gives particles its collision, so a colliding box stops
/// particles there and nothing else does; a cell with Particle boxes gives particles those alone. A Particle box with
/// the same corners as another box of the cell is that box's particle switch; one with no such box is a box of its
/// own that only stops particles.</summary>
public static class BoxDoes {
  /// <summary>Whether the game collides with the box: a body or collision box, a shut door leaf, an open one when its
  /// door's flag is set.</summary>
  public static bool Collides(Cell c, DocBox b) =>
    b.Kind switch {
      BoxKind.Body or BoxKind.Collision => true,
      BoxKind.Door => b.Leaf == "shut"
        || (b.Leaf == "open" && c.OpenCollides.GetValueOrDefault(b.Control!)),
      _ => false,
    };

  /// <summary>Whether the box can be selected.</summary>
  public static bool Selects(DocBox b) =>
    b.Kind
      is BoxKind.Body
        or BoxKind.Control
        or BoxKind.Selection
        or BoxKind.Door;

  /// <summary>Whether a Particle box is the particle switch of another box of the cell.</summary>
  public static bool IsRecord(Cell c, DocBox b) =>
    b.Kind == BoxKind.Particle
    && c.Boxes.Any(o =>
      o.Kind != BoxKind.Particle && o.Box.SequenceEqual(b.Box)
    );

  /// <summary>The box whose particle switch a Particle box is; the box itself when it is no other's.</summary>
  public static DocBox Copied(Cell c, DocBox b) =>
    b.Kind == BoxKind.Particle
      ? c.Boxes.Find(o =>
        o.Kind != BoxKind.Particle && o.Box.SequenceEqual(b.Box)
      ) ?? b
      : b;

  /// <summary>Whether the box stops particles.</summary>
  public static bool Particles(Cell c, DocBox b) =>
    b.Kind == BoxKind.Particle
    || (
      c.Boxes.Any(o => o.Kind == BoxKind.Particle)
        ? c.Boxes.Any(r => IsRecord(c, r) && r.Box.SequenceEqual(b.Box))
        : Collides(c, b)
    );

  /// <summary>The particle switch of every box of the cell that is not a record, by uid.</summary>
  public static Dictionary<string, bool> Map(Cell c) =>
    c
      .Boxes.Where(b => !IsRecord(c, b))
      .ToDictionary(b => b.Uid, b => Particles(c, b));

  /// <summary>The cell without the Particle boxes that are another box's particle switch.</summary>
  public static Cell Strip(Cell c) =>
    c with {
      Boxes = c.Boxes.RemoveAll(b => IsRecord(c, b)),
    };

  /// <summary>Writes the cell's particle switches as Particle boxes: none while every colliding box stops particles
  /// and no other box does, else one for each box whose switch is on. Existing ones that still match are kept.</summary>
  /// <param name="c">The cell.</param>
  /// <param name="on">The particle switch by uid; a box not listed stops particles when it collides.</param>
  public static Cell Sync(Cell c, IReadOnlyDictionary<string, bool> on) {
    bool On(DocBox b) => on.TryGetValue(b.Uid, out bool v) ? v : Collides(c, b);
    List<DocBox> primaries =
    [
      .. c.Boxes.Where(b => b.Kind != BoxKind.Particle),
    ];
    List<DocBox> own =
    [
      .. c.Boxes.Where(b => b.Kind == BoxKind.Particle && !IsRecord(c, b)),
    ];
    List<DocBox> have = [.. c.Boxes.Where(b => IsRecord(c, b))];
    List<DocBox> boxes = [.. c.Boxes.Where(b => !IsRecord(c, b))];
    int next = c.Next;
    if (own.Count > 0 || primaries.Any(b => Collides(c, b) != On(b)))
      foreach (DocBox b in primaries.Where(On))
        if (
          !boxes.Any(r =>
            r.Kind == BoxKind.Particle && r.Box.SequenceEqual(b.Box)
          )
        )
          boxes.Add(
            have.FirstOrDefault(r => r.Box.SequenceEqual(b.Box))
              ?? new DocBox(
                $"{c.X},{c.Y},{c.Z}/{next++}",
                BoxKind.Particle,
                [.. b.Box],
                Stage: b.Stage,
                Until: b.Until
              )
          );
    return c with { Boxes = [.. boxes], Next = next };
  }
}
