using System;
using System.Collections.Generic;
using System.Linq;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// The hooped brick family: the round-tower brick with wrought hoops, its bricks, its kinds and which a cell's
/// open faces pick. Blocks are <c>hoopedbrick-{kind}-{brick}-{side}</c>; the lined kind takes <see cref="CommonBricks"/>.
/// </summary>
public static class HoopedBrick {
  /// <summary>One hoop course along a face, drawn on the north.</summary>
  public const string Face = "face";

  /// <summary>Hoops round an outer quarter-round corner, drawn on the north and east.</summary>
  public const string Corner = "corner";

  /// <summary>A face of the thin stack, a 6-voxel shell round the bore, drawn on the north.</summary>
  public const string Thin = "thin";

  /// <summary>A corner of the thin stack, drawn on the north and east.</summary>
  public const string ThinCorner = "thincorner";

  /// <summary>A brick whose open faces fit no face or corner: the wide brick alone, no hoops drawn.</summary>
  public const string Plain = "plain";

  /// <summary>A thin-stack brick whose open faces fit no face or corner: the thin brick alone, no hoops drawn.</summary>
  public const string ThinPlain = "thinplain";

  /// <summary>A common brick with a refractory lining let into the south side and hoops on the north.</summary>
  public const string LinedFace = "linedface";

  /// <summary>The unlined kinds, in code order.</summary>
  public static readonly string[] Kinds =
  [
    Face,
    Corner,
    Thin,
    ThinCorner,
    Plain,
    ThinPlain,
  ];

  /// <summary>The kinds with a refractory lining.</summary>
  public static readonly string[] LinedKinds = [LinedFace];

  /// <summary>The refractory tiers, the bricks a roof arch is made of.</summary>
  public static readonly string[] Tiers = ["tier1", "tier2", "tier3"];

  /// <summary>The bricks a hooped brick is made of: the refractory tiers, fire brick and vanilla's eight brick course colours.</summary>
  public static readonly string[] Bricks =
  [
    .. BandedBrick.Bricks.Where(b => b != "clinkerrough"),
  ];

  /// <summary>The bricks a lined kind is made of: fire brick and the brick course colours.</summary>
  public static readonly string[] CommonBricks =
  [
    .. Bricks.Where(b => !Tiers.Contains(b)),
  ];

  /// <summary>The brick a placed vanilla block is, in the family's naming.</summary>
  /// <param name="path">The block's code path, such as <c>refractorybricks-good-tier2</c>.</param>
  /// <returns>An element of <see cref="Bricks"/>, or null when the block is no good brick of the family (damaged refractory brick and rough clinker included).</returns>
  public static string? BrickOf(string path) {
    string? brick = BandedBrick.BrickOf(path);
    return brick == "clinkerrough" ? null : brick;
  }

  /// <summary>The code of a family block.</summary>
  /// <param name="brick">An element of <see cref="Bricks"/>.</param>
  /// <param name="side">A letter of <see cref="BandedBrick.Sides"/>; <c>n</c> for the plain kinds.</param>
  public static string Code(string kind, string brick, string side) =>
    $"iiex:hoopedbrick-{kind}-{brick}-{side}";

  /// <summary>Whether a kind is picked from a cell's neighbours; the lined kind stays as placed.</summary>
  public static bool IsPicked(string kind) => !LinedKinds.Contains(kind);

  /// <summary>Whether a kind belongs to the thin stack, which re-picks within its own pair.</summary>
  public static bool IsThin(string kind) =>
    kind is Thin or ThinCorner or ThinPlain;

  /// <summary>The kind and side a cell takes from the faces of it that are open to the outside.</summary>
  /// <param name="open">Side letters of <see cref="BandedBrick.Sides"/> whose neighbour is open air reached from outside.</param>
  /// <param name="thin">Whether the cell is a thin-stack brick, picking <see cref="Thin"/>, <see cref="ThinCorner"/> and <see cref="ThinPlain"/>.</param>
  /// <returns>The kind and its side letter; <see cref="Plain"/> or <see cref="ThinPlain"/> with side <c>n</c> when one open face and an adjacent pair do not fit: no face open, opposite faces open, three or four open.</returns>
  public static (string Kind, string Side) Look(
    IReadOnlyCollection<string> open,
    bool thin
  ) {
    (string kind, string side) = BandedBrick.Look(open);
    return kind switch {
      BandedBrick.Face => (thin ? Thin : Face, side),
      BandedBrick.Corner => (thin ? ThinCorner : Corner, side),
      _ => (thin ? ThinPlain : Plain, "n"),
    };
  }
}
