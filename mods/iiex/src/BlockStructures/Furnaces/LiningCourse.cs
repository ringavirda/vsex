using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>A cell of a lining course, by its place in the furnace; what stands there is not read.</summary>
/// <param name="Pos">The cell.</param>
/// <param name="Kind"><see cref="BandedBrick.Lined"/>, <see cref="BandedBrick.LinedCorner"/> or <see cref="BandedBrick.LinedTop"/>.</param>
/// <param name="Side">A letter of <see cref="BandedBrick.Sides"/>: the side away from the lining, turned as the
/// kind is drawn.</param>
/// <param name="Faces">The full sides lined, two half sides counting as one: 1 to 3.</param>
/// <param name="Outward">Whether a side away from the lining looks out of the furnace's layout.</param>
internal sealed record LiningCell(
  BlockPos Pos,
  string Kind,
  string Side,
  int Faces,
  bool Outward
);

/// <summary>One course of the brick a furnace lines, as its <see cref="LiningFurnace"/> row gives it.</summary>
internal sealed class LiningCourse {
  private static readonly AssetLocation FullBrick = new(IiexCodes.Lining);

  private static readonly AssetLocation LinedBrick = new(
    "*:@(bandedbrick-(lined|linedcorner|linedface|linedtop)-.*|hoopedbrick-linedface-.*)"
  );

  // A stack foot's lined forms, and its blocks of refractory brick.
  private static readonly AssetLocation LinedFoot = new(
    "*:@(furnace-stackfoot[a-z]*lined-.*|furnace-stackfoot[a-z]*-[nesw]-[a-z]+-tier[123])"
  );

  private LiningCourse(
    LiningFurnace furnace,
    BlockPos hearth,
    int y,
    ILinedPart? part = null
  ) {
    Part = part;
    Furnace = furnace;
    Hearth = hearth;
    Y = y;
    Cells = CellsAt(furnace, hearth, y);
  }

  private static readonly object Gate = new();

  private static readonly Dictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    LiningFurnace
  > Claims = [];

  private static volatile FrozenDictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    (BlockFacing First, BlockFacing Second)?
  > _corners = FrozenDictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    (BlockFacing First, BlockFacing Second)?
  >.Empty;

  /// <summary>Claims the corner cells of <paramref name="furnace"/> on the hearth part at
  /// <paramref name="hearth"/> on <paramref name="api"/>'s side, replacing that hearth's earlier claim. On the
  /// client the cells are marked for a redraw.</summary>
  public static void ClaimCorners(
    ICoreAPI api,
    BlockPos hearth,
    LiningFurnace furnace
  ) {
    lock (Gate) {
      Claims[Key(api.Side, hearth)] = furnace;
      Publish();
    }
    Redraw(api, hearth, furnace);
  }

  /// <summary>Lets go of the corner cells claimed by the hearth part at <paramref name="hearth"/> on
  /// <paramref name="api"/>'s side and, on the client, marks them for a redraw. Does nothing for a hearth that
  /// claimed none.</summary>
  public static void ReleaseCorners(ICoreAPI api, BlockPos hearth) {
    LiningFurnace? furnace;
    lock (Gate) {
      if (!Claims.Remove(Key(api.Side, hearth), out furnace))
        return;
      Publish();
    }
    Redraw(api, hearth, furnace);
  }

  /// <summary>Drops every corner claim of <paramref name="side"/>.</summary>
  public static void ClearCorners(EnumAppSide side) {
    lock (Gate) {
      foreach (var key in Claims.Keys.Where(k => k.Side == side).ToList())
        Claims.Remove(key);
      Publish();
    }
  }

  /// <summary>The corner of a lining course at <paramref name="cell"/>, by place; what stands there or beside it
  /// is not read. Takes no lock and is safe on the tesselation thread.</summary>
  /// <returns>The two sides toward the lined cells whose edge meets the lining's opening; null where no hearth
  /// claims a corner here, or where two claim different ones.</returns>
  public static (BlockFacing First, BlockFacing Second)? CornerAt(
    EnumAppSide side,
    BlockPos cell
  ) => _corners.GetValueOrDefault(Key(side, cell));

  private static (EnumAppSide Side, int X, int Y, int Z) Key(
    EnumAppSide side,
    BlockPos pos
  ) => (side, pos.X, pos.InternalY, pos.Z);

  private static void Publish() {
    var corners =
      new Dictionary<
        (EnumAppSide Side, int X, int Y, int Z),
        (BlockFacing First, BlockFacing Second)?
      >();
    foreach (((EnumAppSide side, int x, int y, int z), var furnace) in Claims)
      foreach (
        (Vec3i at, BlockFacing first, BlockFacing second) in furnace.Corners
      ) {
        var key = (side, x + at.X, y + at.Y, z + at.Z);
        corners[key] =
          corners.TryGetValue(key, out var was) && was != (first, second)
            ? null
            : (first, second);
      }
    _corners = corners.ToFrozenDictionary();
  }

  private static void Redraw(
    ICoreAPI api,
    BlockPos hearth,
    LiningFurnace furnace
  ) {
    if (api.Side != EnumAppSide.Client)
      return;
    foreach ((Vec3i at, _, _) in furnace.Corners)
      api.World.BlockAccessor.MarkBlockDirty(hearth.AddCopy(at.X, at.Y, at.Z));
  }

  /// <summary>The row of the furnace the course is part of.</summary>
  public LiningFurnace Furnace { get; }

  /// <summary>The part that keeps the course; null for a course of laid brick.</summary>
  public ILinedPart? Part { get; }

  /// <summary>The hearth part's principal cell.</summary>
  public BlockPos Hearth { get; }

  /// <summary>The course, by its level above <see cref="Hearth"/>.</summary>
  public int Y { get; }

  /// <summary>False on a level that takes no lining.</summary>
  public bool Takes => Cells.Count > 0;

  /// <summary>The cells to line; empty when <see cref="Takes"/> is false.</summary>
  public IReadOnlyList<LiningCell> Cells { get; }

  /// <summary>The course <paramref name="cell"/> asks for: a cell of a lining course, or of a level that refuses,
  /// of a furnace of <see cref="LiningFurnace.All"/> whose hearth part stands under it at any stage. Of several
  /// such hearths the nearest below wins, then the nearest to the side.</summary>
  /// <returns>Null for every other cell.</returns>
  public static LiningCourse? At(IBlockAccessor accessor, BlockPos cell) =>
    Find(accessor, cell, AllAsked);

  /// <summary><see cref="At(IBlockAccessor, BlockPos)"/> over the rows of <paramref name="furnaces"/>.</summary>
  public static LiningCourse? At(
    IBlockAccessor accessor,
    BlockPos cell,
    IReadOnlyList<LiningFurnace> furnaces
  ) => Find(accessor, cell, Nearest(furnaces));

  /// <summary>The course a megablock part asks at <paramref name="cell"/>, see
  /// <see cref="ILinedPart.CourseAt"/>.</summary>
  /// <param name="cell">The part's principal cell or one of its fillers.</param>
  /// <returns>Null for a cell of no part that lines courses, and where the part names none.</returns>
  public static LiningCourse? OfPart(IBlockAccessor accessor, BlockPos cell) {
    BlockEntity? entity = accessor.GetBlockEntity(cell);
    if (entity is BlockEntityStructureFiller { Principal: { } principal })
      entity = accessor.GetBlockEntity(principal);
    return entity is ILinedPart part && part.CourseAt(cell) is { } course
      ? new LiningCourse(part.Lining, entity.Pos, course, part)
      : null;
  }

  // Built once: the trowel's preview asks on every held tick.
  private static readonly (
    LiningFurnace Furnace,
    Vec3i At,
    int Course
  )[] AllAsked = Nearest(LiningFurnace.All);

  private static (LiningFurnace Furnace, Vec3i At, int Course)[] Nearest(
    IReadOnlyList<LiningFurnace> furnaces
  ) =>
    [
      .. furnaces
        .SelectMany(f => f.Asked.Select(a => (f, a.At, a.Course)))
        .OrderBy(p => p.At.Y)
        .ThenBy(p => p.At.X * p.At.X + p.At.Z * p.At.Z),
    ];

  private static LiningCourse? Find(
    IBlockAccessor accessor,
    BlockPos cell,
    (LiningFurnace Furnace, Vec3i At, int Course)[] asked
  ) {
    foreach ((LiningFurnace furnace, Vec3i at, int course) in asked) {
      BlockPos hearth = cell.AddCopy(-at.X, -at.Y, -at.Z);
      if (furnace.IsHearth(accessor.GetBlock(hearth)))
        return new LiningCourse(furnace, hearth, course);
    }
    return null;
  }

  /// <summary>How far the furnace on <paramref name="hearth"/> is lined. A course is bare while one of its cells
  /// holds neither a lining nor a full refractory block, an empty cell included.</summary>
  /// <param name="hearth">The hearth part's principal cell; its block is not read.</param>
  /// <returns>The bare courses, and all courses that take a lining.</returns>
  public static (int Bare, int Total) ToLine(
    IBlockAccessor accessor,
    BlockPos hearth,
    LiningFurnace furnace
  ) =>
    (
      furnace.Levels.Count(y =>
        CellsAt(furnace, hearth, y)
          .Any(c => !IsLining(accessor.GetBlock(c.Pos)))
      ),
      furnace.Courses
    );

  /// <summary>How far <paramref name="part"/> is lined.</summary>
  /// <returns>The bare courses, and all courses of the part.</returns>
  public static (int Bare, int Total) ToLine(ILinedPart part) =>
    (part.Lining.Levels.Count(y => !part.IsLined(y)), part.Lining.Courses);

  /// <summary>The shape groups of a part with each lined course's <c>Bare</c> groups named <c>Lined</c>.</summary>
  /// <param name="groups">The groups drawn, with or without a subtree selector.</param>
  /// <param name="places">The places of each course: its groups' names without <c>Bare</c> or <c>Lined</c>.</param>
  /// <param name="lined">The lined courses, a mask as <see cref="PartLining.Lined"/>.</param>
  public static IEnumerable<string> Drawn(
    IEnumerable<string> groups,
    IEnumerable<(int Course, string[] Places)> places,
    int lined
  ) {
    HashSet<string> bare =
    [
      .. places
        .Where(c => (lined >> c.Course & 1) == 1)
        .SelectMany(c => c.Places)
        .Select(p => "Bare" + p),
    ];
    return groups.Select(g =>
      bare.Contains(g.Split('/')[0]) ? "Lined" + g["Bare".Length..] : g
    );
  }

  /// <summary>The price of lining <paramref name="faces"/> sides in one act: 1.5 refractory bricks a side and
  /// 1 mortar for each started 8 sides, both rounded up.</summary>
  public static (int Bricks, int Mortar) Bill(int faces) =>
    ((3 * faces + 1) / 2, (faces + 7) / 8);

  private static IReadOnlyList<LiningCell> CellsAt(
    LiningFurnace furnace,
    BlockPos hearth,
    int y
  ) =>
    [
      .. furnace
        .CellsOf(y)
        .Select(c =>
          c with
          {
            Pos = hearth.AddCopy(c.Pos.X, c.Pos.Y, c.Pos.Z),
          }
        ),
    ];

  /// <summary>Whether a block is a common brick with no lining, banded or not.</summary>
  public static bool IsBare(Block block) =>
    !IsLining(block)
    && (
      block is BlockBandedBrick || BandedBrick.BrickOf(block.Code.Path) != null
    );

  /// <summary>Whether a block is a lining: a lined kind, or a full refractory block.</summary>
  public static bool IsLining(Block block) =>
    WildcardUtil.Match(FullBrick, block.Code)
    || WildcardUtil.Match(LinedBrick, block.Code)
    || WildcardUtil.Match(LinedFoot, block.Code);
}
