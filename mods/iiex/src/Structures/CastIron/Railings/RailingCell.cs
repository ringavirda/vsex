using System;
using System.Collections.Generic;

namespace IronIndustryExpanded.Structures.CastIron.Railings;

/// <summary>What a railing cell holds: two 4-bit masks, edges in the order n, e, s, w and corners in the order nw, ne, se, sw.</summary>
/// <param name="Straight">The edges holding a railing.</param>
/// <param name="Newels">The corners holding a newel post.</param>
public readonly record struct RailingCell(int Straight, int Newels) {
  /// <summary>The kinds of part a cell holds.</summary>
  public enum PartKind {
    /// <summary>A straight railing on an edge.</summary>
    Straight,

    /// <summary>A newel post at a corner.</summary>
    Newel,
  }

  /// <summary>The failure code of a part that is already there or on an edge another part owns.</summary>
  public const string TakenCode = "iiex-railingtaken";

  /// <summary>The failure code of two railings that would meet at a corner with no newel there.</summary>
  public const string NeedsNewelCode = "iiex-railingneedsnewel";

  /// <summary>The edge names in mask order.</summary>
  public static readonly string[] EdgeNames = ["n", "e", "s", "w"];

  /// <summary>The corner names in mask order.</summary>
  public static readonly string[] CornerNames = ["nw", "ne", "se", "sw"];

  // Rotation about the cell's middle, in degrees, of the part drawn for the north edge or the north-west corner.
  private static readonly int[] RotY = [0, 270, 180, 90];

  // Step to the cell the edge runs on into, x then z.
  private static readonly (int X, int Z)[] Run =
  [
    (1, 0),
    (0, 1),
    (-1, 0),
    (0, -1),
  ];

  /// <summary>One part of the cell.</summary>
  /// <param name="Kind">What the part is.</param>
  /// <param name="Index">The edge for a straight railing, the corner otherwise.</param>
  public readonly record struct Part(PartKind Kind, int Index) {
    /// <summary>The id of the part's control in the railing's layout.</summary>
    public string Id =>
      Kind == PartKind.Newel
        ? "newel" + CornerNames[Index]
        : "rail" + EdgeNames[Index];
  }

  /// <summary>One shape the cell draws.</summary>
  /// <param name="Name">The shape under <c>castiron/railing-parts</c>.</param>
  /// <param name="RotationY">The turn about the cell's middle, in degrees.</param>
  public readonly record struct Piece(string Name, int RotationY);

  /// <summary>Whether the cell holds nothing.</summary>
  public bool IsEmpty => Straight == 0 && Newels == 0;

  /// <summary>The cell a world saved before corner railings went holds: each corner railing becomes the railings on
  /// the two edges it ran along and a newel post at its corner.</summary>
  /// <param name="straight">The saved edges holding a railing.</param>
  /// <param name="corner">The saved corners holding a corner railing; 0 in a world saved since.</param>
  /// <param name="newels">The saved corners holding a newel post.</param>
  public static RailingCell FromSaved(int straight, int corner, int newels) {
    for (int k = 0; k < 4; k++)
      if ((corner & (1 << k)) != 0) {
        straight |= (1 << LeavingEdge(k)) | (1 << ArrivingEdge(k));
        newels |= 1 << k;
      }
    return new(straight & 15, newels & 15);
  }

  /// <summary>The edge that a hit on the cell's top face lies nearest.</summary>
  /// <param name="x">0..1 from the cell's west side.</param>
  /// <param name="z">0..1 from the cell's north side.</param>
  /// <returns>The edge index; the least of z (n), 1 - x (e), 1 - z (s) and x (w), a tie going to the edge met first in that order.</returns>
  public static int EdgeAt(double x, double z) {
    double[] d = [z, 1 - x, 1 - z, x];
    int best = 0;
    for (int i = 1; i < 4; i++)
      if (d[i] < d[best])
        best = i;
    return best;
  }

  /// <summary>The corner of the quadrant a hit on the cell's top face lies in.</summary>
  /// <param name="x">0..1 from the cell's west side.</param>
  /// <param name="z">0..1 from the cell's north side.</param>
  /// <returns>The corner index; x at 0.5 or more is east, z at 0.5 or more is south.</returns>
  public static int CornerAt(double x, double z) =>
    z < 0.5 ? (x < 0.5 ? 0 : 1) : (x < 0.5 ? 3 : 2);

  /// <summary>The corner a corner turns to when the cell turns about its middle.</summary>
  /// <param name="corner">The corner index.</param>
  /// <param name="degrees">The turn in degrees, a multiple of 90, in the sense of the part rotations.</param>
  public static int TurnedCorner(int corner, int degrees) =>
    System.Array.IndexOf(RotY, ((RotY[corner] + degrees) % 360 + 360) % 360);

  /// <summary>The rotation, in degrees, that turns a part drawn for the north-west corner to a corner.</summary>
  public static int RotationOfCorner(int corner) => RotY[corner];

  /// <summary>The corner an edge is left from, walking the edges clockwise seen from above.</summary>
  public static int LeaveCorner(int edge) => edge;

  /// <summary>The corner an edge arrives at.</summary>
  public static int ArriveCorner(int edge) => (edge + 1) % 4;

  /// <summary>The edge that leaves from a corner.</summary>
  public static int LeavingEdge(int corner) => corner;

  /// <summary>The edge that arrives at a corner.</summary>
  public static int ArrivingEdge(int corner) => (corner + 3) % 4;

  /// <summary>The cell an edge's rail runs on from, as a step in x and z; the cell it arrives from is the opposite step.</summary>
  public static (int X, int Z) Along(int edge) => Run[edge];

  /// <summary>Whether a railing stands on the edge.</summary>
  public bool OwnsEdge(int edge) => (Straight & (1 << edge)) != 0;

  /// <summary>Whether two railings meet at the corner: one on the edge arriving there and one on the edge leaving.</summary>
  public bool MeetsAt(int corner) =>
    OwnsEdge(ArrivingEdge(corner)) && OwnsEdge(LeavingEdge(corner));

  /// <summary>The corners where two railings meet with no newel.</summary>
  public int Unmet {
    get {
      int mask = 0;
      for (int k = 0; k < 4; k++)
        if (MeetsAt(k) && (Newels & (1 << k)) == 0)
          mask |= 1 << k;
      return mask;
    }
  }

  /// <summary>The cell with a part added.</summary>
  /// <param name="kind">The kind of part.</param>
  /// <param name="index">The edge for a straight railing, the corner otherwise.</param>
  /// <param name="after">The cell once the part stands; unchanged on a refusal.</param>
  /// <returns>Null when it is taken, else <see cref="TakenCode"/> for a part already there, or <see cref="NeedsNewelCode"/> for a railing that would meet another at a corner with no newel.</returns>
  public string? TryAdd(PartKind kind, int index, out RailingCell after) {
    after = this;
    int bit = 1 << index;
    switch (kind) {
      case PartKind.Straight:
        if (OwnsEdge(index))
          return TakenCode;
        after = this with { Straight = Straight | bit };
        break;
      default:
        if ((Newels & bit) != 0)
          return TakenCode;
        after = this with { Newels = Newels | bit };
        break;
    }
    if (after.Unmet != 0 && kind != PartKind.Newel) {
      after = this;
      return NeedsNewelCode;
    }
    return null;
  }

  /// <summary>The cell with a part taken out.</summary>
  /// <returns>Null when it is taken, <see cref="NeedsNewelCode"/> for a newel between two railings that meet at its corner, <see cref="TakenCode"/> for a part that is not there.</returns>
  public string? TryRemove(PartKind kind, int index, out RailingCell after) {
    after = this;
    int bit = 1 << index;
    switch (kind) {
      case PartKind.Straight:
        if ((Straight & bit) == 0)
          return TakenCode;
        after = this with { Straight = Straight & ~bit };
        break;
      default:
        if ((Newels & bit) == 0)
          return TakenCode;
        if (MeetsAt(index))
          return NeedsNewelCode;
        after = this with { Newels = Newels & ~bit };
        break;
    }
    return null;
  }

  /// <summary>The item kind of each part the cell holds: one per railing and newel.</summary>
  public IEnumerable<PartKind> PlacedKinds() {
    for (int i = 0; i < 4; i++)
      if ((Straight & (1 << i)) != 0)
        yield return PartKind.Straight;
    for (int i = 0; i < 4; i++)
      if ((Newels & (1 << i)) != 0)
        yield return PartKind.Newel;
  }

  /// <summary>The parts in the order of the block's selection boxes: newels first, so a hit at a corner takes the newel, then one railing per edge holding one.</summary>
  public List<Part> Parts() {
    var parts = new List<Part>();
    for (int k = 0; k < 4; k++)
      if ((Newels & (1 << k)) != 0)
        parts.Add(new(PartKind.Newel, k));
    for (int e = 0; e < 4; e++)
      if ((Straight & (1 << e)) != 0)
        parts.Add(new(PartKind.Straight, e));
    return parts;
  }

  /// <summary>The kind of end an edge's rail has: <c>newel</c> at a newel post, else <c>face</c>.</summary>
  private string EndKind(int edge, bool leave) =>
    (Newels & (1 << (leave ? LeaveCorner(edge) : ArriveCorner(edge)))) != 0
      ? "newel"
      : "face";

  /// <summary>Whether the rail of an edge ends at the cell's face on the leave or the arrive side.</summary>
  public bool EndsAtFace(int edge, bool leave) =>
    OwnsEdge(edge) && EndKind(edge, leave) == "face";

  /// <summary>The edges, as a mask, whose rail in the cell before (<paramref name="leave"/>) or after a cell along the run ends at that cell's face.</summary>
  /// <param name="cellAt">The railing cell at a step in x and z from the cell; null where there is none.</param>
  /// <param name="leave">True for the cells before the cell along each edge's run.</param>
  public static int StubMask(Func<int, int, RailingCell?> cellAt, bool leave) {
    int mask = 0;
    for (int e = 0; e < 4; e++) {
      (int x, int z) = Along(e);
      int sign = leave ? -1 : 1;
      if (cellAt(sign * x, sign * z) is { } next && next.EndsAtFace(e, !leave))
        mask |= 1 << e;
    }
    return mask;
  }

  /// <summary>The shapes the cell draws.</summary>
  /// <param name="stubLeave">The edges whose previous cell along the run holds a rail that ends at its face.</param>
  /// <param name="stubArrive">The edges whose next cell along the run holds a rail that ends at its face.</param>
  public List<Piece> Pieces(int stubLeave, int stubArrive) {
    var pieces = new List<Piece>();
    for (int e = 0; e < 4; e++) {
      if (!OwnsEdge(e))
        continue;
      string leave = EndKind(e, true);
      string arrive = EndKind(e, false);
      pieces.Add(new($"rail-{leave}-{arrive}", RotY[e]));
      if (leave == "face" && arrive == "face")
        pieces.Add(new("stanchion", RotY[e]));
    }
    for (int k = 0; k < 4; k++) {
      if ((Newels & (1 << k)) == 0)
        continue;
      pieces.Add(new("newel", RotY[k]));
      if ((stubLeave & (1 << LeavingEdge(k))) != 0)
        pieces.Add(new("stub-leave", RotY[LeavingEdge(k)]));
      if ((stubArrive & (1 << ArrivingEdge(k))) != 0)
        pieces.Add(new("stub-arrive", RotY[ArrivingEdge(k)]));
    }
    return pieces;
  }
}
