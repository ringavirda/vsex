using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>The puddling furnace's stack foot: the 23 laid cells under the stack, their bricks and lining, the
/// kinds they are turned into as their casing is fitted and the code of the block a cell takes.</summary>
public static class StackFoot {
  /// <summary>One cell of the foot.</summary>
  /// <param name="Cell">The cell's offset from the hearth's principal cell, in the north frame.</param>
  /// <param name="Kind">The code of its <see cref="FurnaceCasing.Kind"/> in <see cref="Kinds"/>.</param>
  /// <param name="Side">The wall it faces in the north frame, <c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>.</param>
  /// <param name="Wall">Whether the side away from <paramref name="Side"/> meets the throat or the bore and takes
  /// a lining.</param>
  /// <param name="Floor">Whether the cell lies under the throat or the bore and takes its lining on top. It is
  /// turned for no iron.</param>
  public sealed record Row(
    Vec3i Cell,
    string Kind,
    string Side,
    bool Wall = false,
    bool Floor = false
  ) {
    /// <summary>Whether the cell takes a lining.</summary>
    public bool Lines => Wall || Floor;
  }

  /// <summary>Ends the type code of a kind's lined form.</summary>
  public const string LinedSuffix = "lined";

  private const string PlainKind = "stackfoot";

  private static readonly string[] Top =
  [
    "Brick",
    FurnaceCasing.BuckstayElement,
    "PlateUpper",
    "Bolts",
  ];
  private static readonly string[] Corner =
  [
    .. Top,
    "SidePlateUpper",
    "SideBolts",
    "CornerAngle",
  ];
  private static readonly string[] Column =
  [
    "Brick",
    FurnaceCasing.BuckstayElement,
  ];

  /// <summary>The common bricks of the foot: fire brick and the brick course colours; rough clinker is not one.</summary>
  public static readonly string[] CommonBricks =
  [
    .. BandedBrick.CommonBricks.Where(b => b != "clinkerrough"),
  ];

  /// <summary>The bricks a foot cell is laid in, elements of <see cref="BandedBrick.Bricks"/>.</summary>
  public static readonly string[] Bricks =
  [
    .. BandedBrick.RefractoryBricks,
    .. CommonBricks,
  ];

  /// <summary>The codes of the kinds that have a lined form.</summary>
  public static readonly string[] LinedKinds =
  [
    PlainKind,
    "stackfootframe",
    "stackfootcolumne",
    "stackfootcolumnw",
  ];

  /// <summary>Whether a cell of a kind in a brick is turned into a foot block; a plain cell of a brick course
  /// colour stays the vanilla or lined brick it is.</summary>
  public static bool Turns(string kind, string brick) =>
    kind != PlainKind
    || brick == "fire"
    || BandedBrick.RefractoryBricks.Contains(brick);

  /// <summary>The ten kinds of the foot, in code order.</summary>
  public static readonly FurnaceCasing.Kind[] Kinds =
  [
    new("stackfoot", 0, false, false, ["Brick"], 0, 0, 0),
    new(
      "stackfootframe",
      1,
      false,
      false,
      ["Brick", "PlateUpper", "Bolts"],
      BoltBundles.Of(4),
      0,
      0
    ),
    new("stackfootcolumnbasee", 0, true, false, Column, 0, 0, 0),
    new("stackfootcolumnbasew", 0, true, false, Column, 0, 0, 0),
    new("stackfootcolumne", 0, true, false, Column, 0, 0, 0),
    new("stackfootcolumnw", 0, true, false, Column, 0, 0, 0),
    new("stackfootcolumntope", 1, true, false, Top, BoltBundles.Of(4), 0, 0),
    new("stackfootcolumntopw", 1, true, false, Top, BoltBundles.Of(4), 0, 0),
    new(
      "stackfootcolumntopcornere",
      2,
      true,
      false,
      Corner,
      BoltBundles.Of(8),
      0,
      0
    ),
    new(
      "stackfootcolumntopcornerw",
      2,
      true,
      false,
      Corner,
      BoltBundles.Of(8),
      0,
      0
    ),
  ];

  /// <summary>The 23 cells, course by course from the lowest, west to east within a wall.</summary>
  public static readonly Row[] Rows =
  [
    new(new(2, 0, -2), "stackfootcolumnbasew", "n"),
    new(new(3, 0, -2), "stackfoot", "n"),
    new(new(4, 0, -2), "stackfootcolumnbasee", "n"),
    new(new(2, 0, -1), "stackfoot", "n", Floor: true),
    new(new(3, 0, -1), "stackfoot", "n", Floor: true),
    new(new(4, 0, -1), "stackfoot", "e"),
    new(new(2, 0, 0), "stackfootcolumnbasee", "s"),
    new(new(3, 0, 0), "stackfoot", "s"),
    new(new(4, 0, 0), "stackfootcolumnbasew", "s"),
    new(new(2, 1, -2), "stackfootcolumnw", "n", true),
    new(new(3, 1, -2), "stackfoot", "n", true),
    new(new(4, 1, -2), "stackfootcolumne", "n"),
    new(new(4, 1, -1), "stackfoot", "e", true),
    new(new(2, 1, 0), "stackfootcolumne", "s", true),
    new(new(3, 1, 0), "stackfoot", "s", true),
    new(new(4, 1, 0), "stackfootcolumnw", "s"),
    new(new(2, 2, -2), "stackfootcolumntopw", "n"),
    new(new(3, 2, -2), "stackfootframe", "n", true),
    new(new(4, 2, -2), "stackfootcolumntopcornere", "n"),
    new(new(4, 2, -1), "stackfootframe", "e", true),
    new(new(2, 2, 0), "stackfootcolumntope", "s"),
    new(new(3, 2, 0), "stackfootframe", "s", true),
    new(new(4, 2, 0), "stackfootcolumntopcornerw", "s"),
  ];

  /// <summary>The cells that meet the bore at an edge only, with the sides of the north frame toward the two
  /// lined cells that edge lies between.</summary>
  public static readonly (Vec3i Cell, string First, string Second)[] Corners =
  [
    (new(4, 1, -2), "w", "s"),
    (new(4, 1, 0), "w", "n"),
    (new(4, 2, -2), "w", "s"),
    (new(4, 2, 0), "w", "n"),
  ];

  /// <summary>What a foot cell holds.</summary>
  /// <param name="At">The index of the fit in the kind's <see cref="FurnaceCasing.Kind.ReachableFits"/>, or -1 for a
  /// brick with no iron of the casing: as laid, banded, hooped or lined.</param>
  /// <param name="Brick">An element of <see cref="Bricks"/>.</param>
  /// <param name="Lined">Whether the cell is lined, a refractory brick included.</param>
  public readonly record struct Held(int At, string Brick, bool Lined);

  /// <summary>Reads a placed block against a row.</summary>
  /// <param name="block">The block at the row's cell.</param>
  /// <param name="row">The row.</param>
  /// <param name="side">The row's side turned with the structure.</param>
  /// <returns>Null when the block is no brick or foot block the row takes.</returns>
  public static Held? Read(
    Block block,
    Row row,
    string side,
    string? kind = null
  ) {
    if (block.Code is not { } location)
      return null;
    string code = location.ToString();
    string placed = kind ?? row.Kind;
    string[] reach = KindOf(row.Kind).ReachableFits;
    string? laid =
      location.Domain == "game" ? BandedBrick.BrickOf(location.Path) : null;
    foreach (string brick in Bricks) {
      bool refractory = BandedBrick.RefractoryBricks.Contains(brick);
      if (laid == brick || Straps(block, brick, lined: false))
        return new(-1, brick, refractory);
      if (row.Wall && Straps(block, brick, lined: true))
        return new(-1, brick, true);
      if (
        row.Lines
        && BandedBrick.Sides.Any(s =>
          code
          == BandedBrick.Code(
            row.Floor ? BandedBrick.LinedTop : BandedBrick.Lined,
            brick,
            s
          )
        )
      )
        return new(-1, brick, true);
      if (row.Floor && !refractory)
        continue;
      for (int i = 0; i < reach.Length; i++) {
        if (code == CodeFor(placed, side, reach[i], brick))
          return new(i, brick, refractory);
        if (
          row.Wall
          && code == CodeFor(placed + LinedSuffix, side, reach[i], brick)
        )
          return new(i, brick, true);
      }
    }
    return null;
  }

  // Whether a block is the brick under a band or a hoop, a plain kind of either included.
  private static bool Straps(Block block, string brick, bool lined) =>
    block switch {
      BlockBandedBrick banded => banded.Brick == brick
        && (
          lined
            ? banded.Kind == BandedBrick.LinedFace
            : !BandedBrick.IsLined(banded.Kind)
        ),
      BlockHoopedBrick hooped => hooped.Brick == brick
        && lined == (hooped.Kind == HoopedBrick.LinedFace),
      _ => false,
    };

  /// <summary>The common bricks the cells hold, the one in most cells first; more than one makes a foot that takes
  /// no iron and is not whole.</summary>
  public static string[] CommonHeld(IEnumerable<Held?> cells) =>
    [
      .. cells
        .OfType<Held>()
        .Select(c => c.Brick)
        .Where(CommonBricks.Contains)
        .GroupBy(b => b)
        .OrderByDescending(g => g.Count())
        .Select(g => g.Key),
    ];

  /// <summary>The kind with a code.</summary>
  /// <param name="code">An element of <see cref="Kinds"/>' codes.</param>
  /// <exception cref="KeyNotFoundException">No kind has the code.</exception>
  public static FurnaceCasing.Kind KindOf(string code) =>
    Kinds.FirstOrDefault(k => k.Code == code)
    ?? throw new KeyNotFoundException(code);

  /// <summary>The path of the block of a kind, side, fit state and brick.</summary>
  /// <param name="kind">An element of <see cref="Kinds"/>' codes, or one of <see cref="LinedKinds"/> ending in
  /// <see cref="LinedSuffix"/>.</param>
  /// <param name="side">An element of <see cref="BandedBrick.Sides"/>, the wall in the frame the block is placed in.</param>
  /// <param name="fit">An element of the kind's <see cref="FurnaceCasing.Kind.ReachableFits"/>.</param>
  /// <param name="brick">An element of <see cref="Bricks"/>.</param>
  public static string CodeFor(
    string kind,
    string side,
    string fit,
    string brick
  ) => $"iiex:furnace-{kind}-{side}-{fit}-{brick}";
}
