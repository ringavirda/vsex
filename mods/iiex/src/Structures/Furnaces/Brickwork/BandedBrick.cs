using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// The banded brick family: its bricks, its kinds, what a kind costs in bands and which a cell's open faces pick.
/// Blocks are <c>bandedbrick-{kind}-{brick}-{side}</c> and <c>bandedbrick-plain-{brick}</c>; lined kinds take <see cref="CommonBricks"/>, <see cref="LinedTop"/> only <see cref="StackFoot.CommonBricks"/>.
/// </summary>
public static class BandedBrick {
  /// <summary>The kind a brick wears with no face showing outside; it carries no bands.</summary>
  public const string Plain = "plain";

  /// <summary>One band along a face, drawn on the north.</summary>
  public const string Face = "face";

  /// <summary>Bands on two adjacent faces round an outer corner, drawn on the north and east.</summary>
  public const string Corner = "corner";

  /// <summary>A corner with its north band left off, for the cell beside a door.</summary>
  public const string CornerLeft = "cornerleft";

  /// <summary>A corner with its east band left off, for the cell beside a door.</summary>
  public const string CornerRight = "cornerright";

  /// <summary>Bands on three faces round a free end, drawn on the west, north and east.</summary>
  public const string End = "end";

  /// <summary>A common brick with a refractory lining let into one side, drawn on the south.</summary>
  public const string Lined = "lined";

  /// <summary>A common brick lined on two sides that meet, drawn on the south and west.</summary>
  public const string LinedCorner = "linedcorner";

  /// <summary>A common brick lined on one side, drawn on the south, and banded on the far side.</summary>
  public const string LinedFace = "linedface";

  /// <summary>A common brick, never rough clinker, with a refractory lining let into its top.</summary>
  public const string LinedTop = "linedtop";

  /// <summary>A face of the thin stack, a 6-voxel shell banded on the north.</summary>
  public const string Thin = "thin";

  /// <summary>A corner of the thin stack, banded on the north and east.</summary>
  public const string ThinCorner = "thincorner";

  /// <summary>A face of the course between a wide shaft and a narrow one, four steps of 4 voxels, banded on the north.</summary>
  public const string Step = "step";

  /// <summary>A corner of the stepped course, banded on the north and east.</summary>
  public const string StepCorner = "stepcorner";

  /// <summary>A face of the narrow shaft's last course, corbelled out twice over its band on the north.</summary>
  public const string Head = "head";

  /// <summary>A corner of the last course, banded on the north and east.</summary>
  public const string HeadCorner = "headcorner";

  /// <summary>The refractory tiers, then fire brick, rough clinker and vanilla's eight brick course colours.</summary>
  public static readonly string[] Bricks =
  [
    "tier1",
    "tier2",
    "tier3",
    "fire",
    "clinkerrough",
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "clinker",
  ];

  /// <summary>The bricks a lining takes.</summary>
  public static readonly string[] RefractoryBricks = [.. Bricks.Take(3)];

  /// <summary>The bricks a lined kind is made of: fire brick, rough clinker and the brick course colours.</summary>
  public static readonly string[] CommonBricks = [.. Bricks.Skip(3)];

  /// <summary>The kinds with a refractory lining, in code order.</summary>
  public static readonly string[] LinedKinds =
  [
    Lined,
    LinedCorner,
    LinedFace,
    LinedTop,
  ];

  /// <summary>The kinds without a lining that carry a side, in code order.</summary>
  public static readonly string[] SidedKinds =
  [
    Face,
    Corner,
    CornerLeft,
    CornerRight,
    End,
    Thin,
    ThinCorner,
    Step,
    StepCorner,
    Head,
    HeadCorner,
  ];

  /// <summary>The side letters in the order a quarter turn takes them: a block turned 90 degrees faces west.</summary>
  public static readonly string[] Sides = ["n", "w", "s", "e"];

  /// <summary>Faces that wear bands when a block is drawn on the north, by the kind a cell picks.</summary>
  private static readonly (string Kind, string[] Banded)[] Drawn =
  [
    (Face, ["n"]),
    (Corner, ["n", "e"]),
    (End, ["w", "n", "e"]),
  ];

  private static readonly Regex Placed = new(
    @"^(?:refractorybricks-good-(?<tier>tier[123])|claybricks-(?:good-(?<clay>fire)|(?<clay>clinkerrough))|brickcourse-(?:four|eight)-[a-z]+-(?<colour>black|brown|cream|gray|orange|red|tan|clinker))$",
    RegexOptions.Compiled | RegexOptions.CultureInvariant
  );

  /// <summary>The bands a brick of <paramref name="kind"/> is paid in, crafted or banded in place: none for <see cref="Plain"/>, <see cref="Lined"/>, <see cref="LinedCorner"/> and <see cref="LinedTop"/>, one for any other kind, whatever number of faces its look draws bands on.</summary>
  /// <exception cref="ArgumentException"><paramref name="kind"/> is not a kind of the family.</exception>
  public static int Bands(string kind) =>
    kind switch {
      Plain or Lined or LinedCorner or LinedTop => 0,
      Face or Corner or CornerLeft or CornerRight or End => 1,
      LinedFace or Thin or ThinCorner => 1,
      Step or StepCorner or Head or HeadCorner => 1,
      _ => throw new ArgumentException($"No banded brick kind '{kind}'."),
    };

  /// <summary>The brick a placed vanilla block is, in the family's naming.</summary>
  /// <param name="path">The block's code path, such as <c>refractorybricks-good-tier2</c>.</param>
  /// <returns>An element of <see cref="Bricks"/>, or null when the block is no good brick of the group (damaged refractory brick included).</returns>
  public static string? BrickOf(string path) {
    Match m = Placed.Match(path);
    if (!m.Success)
      return null;
    foreach (string group in new[] { "tier", "clay", "colour" })
      if (m.Groups[group].Success)
        return m.Groups[group].Value;
    return null;
  }

  /// <summary>The code of the placed vanilla block a brick of the family is made of.</summary>
  /// <param name="brick">An element of <see cref="Bricks"/>.</param>
  public static string PlacedCode(string brick) =>
    brick switch {
      "tier1" or "tier2" or "tier3" => $"game:refractorybricks-good-{brick}",
      "fire" => "game:claybricks-good-fire",
      "clinkerrough" => "game:claybricks-clinkerrough",
      _ => $"game:brickcourse-four-running-{brick}",
    };

  // A plain banded brick wears no band: the band and the hoop read it as the vanilla brick it is made of.
  internal static string VanillaPath(Block block) =>
    block is BlockBandedBrick { Kind: Plain } plain
      ? new AssetLocation(PlacedCode(plain.Brick)).Path
      : block.Code.Path;

  /// <summary>The code of a family block.</summary>
  /// <param name="side">A letter of <see cref="Sides"/>; ignored for <see cref="Plain"/>.</param>
  public static string Code(string kind, string brick, string side) =>
    kind == Plain
      ? $"iiex:bandedbrick-plain-{brick}"
      : $"iiex:bandedbrick-{kind}-{brick}-{side}";

  /// <summary>Whether a kind has a refractory lining, one of <see cref="LinedKinds"/>.</summary>
  public static bool IsLined(string kind) => LinedKinds.Contains(kind);

  /// <summary>Whether a kind wears the small band.</summary>
  public static bool IsThin(string kind) =>
    kind is Thin or ThinCorner or Step or StepCorner or Head or HeadCorner;

  /// <summary>The upright sides of a lined brick its lining is on: none for <see cref="LinedTop"/>, else across from <paramref name="side"/>, and on
  /// <see cref="LinedCorner"/> the one counterclockwise of it from above too.</summary>
  /// <param name="kind">One of <see cref="LinedKinds"/>.</param>
  /// <param name="side">A letter of <see cref="Sides"/>, as in the block's code.</param>
  internal static BlockFacing[] LiningSides(string kind, string side) {
    BlockFacing away = BlockFacing.FromFirstLetter(side);
    return kind switch {
      LinedTop => [],
      LinedCorner => [away.GetCCW(), away.Opposite],
      _ => [away.Opposite],
    };
  }

  /// <summary>Whether a kind is picked from a cell's neighbours; the door corners, the lined kinds and the small band's kinds stay as placed.</summary>
  public static bool IsPicked(string kind) =>
    kind is Plain or Face or Corner or End;

  /// <summary>The kind and side a cell takes from the faces of it that are open to the outside.</summary>
  /// <param name="open">Side letters of <see cref="Sides"/> whose neighbour is open air reached from outside.</param>
  /// <returns>The kind and its side letter; <see cref="Plain"/> with side <c>n</c> when no one-sided, adjacent-pair or three-sided shape fits: no face open, opposite faces open, or all four.</returns>
  public static (string Kind, string Side) Look(
    IReadOnlyCollection<string> open
  ) {
    foreach ((string kind, string[] banded) in Drawn)
      for (int turn = 0; turn < 4; turn++)
        if (
          banded.Length == open.Count
          && banded
            .Select(f => Sides[(Array.IndexOf(Sides, f) + turn) % 4])
            .ToHashSet()
            .SetEquals(open)
        )
          return (kind, Sides[turn]);
    return (Plain, "n");
  }
}
