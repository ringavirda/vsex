using System;
using System.Collections.Generic;
using IronIndustryExpanded.Structures.CastIron.Railings;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.CastIron.Stairs;

/// <summary>
/// What a railed stair holds, per side seen from the foot of the flight looking up it: a raking railing, a newel post on
/// the front corner and one on the back corner. Three 2-bit masks, bit 0 the left side and bit 1 the right.
/// </summary>
/// <param name="Rails">The sides holding a raking railing.</param>
/// <param name="Front">The sides holding a newel on the front corner, which stands on the lower tread.</param>
/// <param name="Back">The sides holding a newel on the back corner, which stands on the upper tread.</param>
public readonly record struct StairRails(int Rails, int Front, int Back) {
  /// <summary>The kinds of part a railed stair holds.</summary>
  public enum PartKind {
    /// <summary>A raking railing along a side.</summary>
    Rail,

    /// <summary>A newel post on the front corner of a side.</summary>
    FrontNewel,

    /// <summary>A newel post on the back corner of a side.</summary>
    BackNewel,
  }

  /// <summary>The failure code of a newel on the back corner of a stair that a railed stair continues above.</summary>
  public const string MidflightCode = "iiex-newelmidflight";

  /// <summary>The failure code of a newel on a game stair whose side carries no raking railing.</summary>
  public const string NeedsRailCode = "iiex-newelneedsrail";

  /// <summary>The side names in mask order.</summary>
  public static readonly string[] SideNames = ["left", "right"];

  /// <summary>One part of the stair.</summary>
  /// <param name="Kind">What the part is.</param>
  /// <param name="Side">0 for left, 1 for right.</param>
  public readonly record struct Part(PartKind Kind, int Side) {
    /// <summary>The id of the part's control in the layouts of the stairs and the raking railing.</summary>
    public string Id =>
      Kind switch {
        PartKind.Rail => "rail",
        PartKind.FrontNewel => "frontnewel",
        _ => "backnewel",
      } + SideNames[Side];
  }

  /// <summary>One shape the stair draws.</summary>
  /// <param name="Name">The shape under <c>castiron/railing-parts</c>.</param>
  /// <param name="RotationY">The turn about the cell's middle, in degrees.</param>
  /// <param name="Lift">The rise of the shape above where it is drawn for, in voxels.</param>
  public readonly record struct Piece(string Name, int RotationY, int Lift);

  /// <summary>Whether the stair holds nothing.</summary>
  public bool IsEmpty => Rails == 0 && Front == 0 && Back == 0;

  /// <summary>The turn, in degrees, of the shapes of a flight climbing toward <paramref name="facing"/>, which are drawn for one climbing north.</summary>
  public static int FacingAngle(string facing) =>
    facing switch {
      "west" => 90,
      "south" => 180,
      "east" => 270,
      _ => 0,
    };

  /// <summary>The step in x and z a flight climbing toward <paramref name="facing"/> takes.</summary>
  public static (int X, int Z) Climb(string facing) =>
    facing switch {
      "east" => (1, 0),
      "south" => (0, 1),
      "west" => (-1, 0),
      _ => (0, -1),
    };

  /// <summary>Whether a hit on a stair lies over the front half of the climb, the lower tread.</summary>
  /// <param name="facing">The way the flight climbs.</param>
  /// <param name="hit">The hit position, each axis 0..1.</param>
  public static bool FrontHalf(string facing, Vec3d hit) =>
    facing switch {
      "north" => hit.Z >= 0.5,
      "east" => hit.X < 0.5,
      "south" => hit.Z < 0.5,
      _ => hit.X >= 0.5,
    };

  /// <summary>Whether the stair holds a part.</summary>
  public bool Has(PartKind kind, int side) => (Mask(kind) & (1 << side)) != 0;

  private int Mask(PartKind kind) =>
    kind switch {
      PartKind.Rail => Rails,
      PartKind.FrontNewel => Front,
      _ => Back,
    };

  /// <summary>The stair with a part added.</summary>
  public StairRails With(PartKind kind, int side) =>
    kind switch {
      PartKind.Rail => this with { Rails = Rails | (1 << side) },
      PartKind.FrontNewel => this with { Front = Front | (1 << side) },
      _ => this with { Back = Back | (1 << side) },
    };

  /// <summary>The stair with a part taken out.</summary>
  public StairRails Without(PartKind kind, int side) =>
    kind switch {
      PartKind.Rail => this with { Rails = Rails & ~(1 << side) },
      PartKind.FrontNewel => this with { Front = Front & ~(1 << side) },
      _ => this with { Back = Back & ~(1 << side) },
    };

  /// <summary>The kind of each part the stair holds, one per railing and newel.</summary>
  public IEnumerable<PartKind> PlacedKinds() {
    foreach (PartKind kind in Enum.GetValues<PartKind>())
      for (int side = 0; side < 2; side++)
        if (Has(kind, side))
          yield return kind;
  }

  /// <summary>The parts in the order of their boxes after the block's own: newels first, so a hit at a corner takes the newel, then the railings, each listed twice for its two strips.</summary>
  public List<Part> Parts() {
    var parts = new List<Part>();
    foreach (PartKind kind in new[] { PartKind.FrontNewel, PartKind.BackNewel })
      for (int side = 0; side < 2; side++)
        if (Has(kind, side))
          parts.Add(new(kind, side));
    for (int side = 0; side < 2; side++)
      if (Has(PartKind.Rail, side)) {
        parts.Add(new(PartKind.Rail, side));
        parts.Add(new(PartKind.Rail, side));
      }
    return parts;
  }

  /// <summary>The shapes the stair draws.</summary>
  /// <param name="facing">The way the flight climbs.</param>
  /// <param name="lift">1 for a stair that holds its parts in its own cell, 0 for a railing standing in the cell above a game stair.</param>
  /// <param name="lowerStub">The sides on which the stair below holds a railing that ends at the cell face, which a front newel takes the last length of.</param>
  /// <param name="levelStubs">The level railing stubs a back newel on a corner takes, as the masks of <see cref="RailingCell.StubMask"/> for leave and arrive, given the corner of the cell above the stair.</param>
  public List<Piece> Pieces(
    string facing,
    int lift,
    int lowerStub,
    Func<int, (int Leave, int Arrive)> levelStubs
  ) {
    var pieces = new List<Piece>();
    int angle = FacingAngle(facing);
    int rise = 16 * lift;
    for (int side = 0; side < 2; side++) {
      string set = side == 0 ? "raker" : "rakel";
      int rot = ((side == 0 ? 90 : 270) + angle) % 360;
      bool front = Has(PartKind.FrontNewel, side);
      bool back = Has(PartKind.BackNewel, side);
      if (Has(PartKind.Rail, side)) {
        pieces.Add(
          new(
            $"{set}-{(front ? "newel" : "face")}-{(back ? "newel" : "face")}",
            rot,
            rise
          )
        );
        if (!front && !back)
          pieces.Add(new($"{set}-stanchion", rot, rise));
      }
      if (front) {
        pieces.Add(
          new(
            "newel",
            RailingCell.RotationOfCorner(
              RailingCell.TurnedCorner(side == 0 ? 3 : 2, angle)
            ),
            rise - 8
          )
        );
        if ((lowerStub & (1 << side)) != 0)
          pieces.Add(new($"{set}-stub", rot, rise));
      }
      if (back) {
        int corner = RailingCell.TurnedCorner(side == 0 ? 0 : 1, angle);
        (int leave, int arrive) = levelStubs(corner);
        foreach (
          RailingCell.Piece piece in new RailingCell(0, 1 << corner).Pieces(
            leave,
            arrive
          )
        )
          pieces.Add(new(piece.Name, piece.RotationY, rise));
      }
    }
    return pieces;
  }
}
