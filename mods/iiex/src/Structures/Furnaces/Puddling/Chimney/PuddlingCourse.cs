using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

/// <summary>The courses of the ring over a puddling hearth, known from the hearth below them: which eight cells
/// are a course and what iron one takes.</summary>
internal static class PuddlingCourse {
  /// <summary>The refusal code for a wide band or hoop, resolved through <c>placefailure-</c>.</summary>
  internal const string NarrowOnlyCode = "iiex-chimneynarrow";

  /// <summary>The refusal code for a small band on a ring that holds a thin hoop.</summary>
  internal const string HoopedCode = "iiex-chimneyhooped";

  /// <summary>The refusal code for a thin hoop on a ring that holds a small band.</summary>
  internal const string BandedCode = "iiex-chimneybanded";

  // Heights of the lowest and highest course over the hearth's principal.
  private const int FootCourse = 3;
  private const int LastCourse = 16;

  // The highest a top is sought over its hearth; above it the top is over no furnace.
  private const int SoughtUnder = 32;

  // Cells of a standing hearth in the column over its principal, the principal's own included.
  private const int HearthTall = 4;

  private static readonly AssetLocation _brick = new(IiexCodes.AnyLaidBrick);

  // The bore's column from the principal, in the hearth's frame.
  private static Vec3i Bore(PuddlingFrame frame) =>
    frame.Offset(new Vec3i(3, 0, -1));

  // Every frame a hearth can stand in.
  private static IEnumerable<PuddlingFrame> Frames() {
    for (int angle = 0; angle < 360; angle += 90) {
      yield return new(angle, false);
      yield return new(angle, true);
    }
  }

  // The hearths 3 to highest cells under the cell in the column its bore has in this frame, the nearest first. One
  // cell in every HearthTall is read, as the hearth or a filler of it stands there.
  private static IEnumerable<(
    BlockPos Principal,
    BlockPuddlingHearth Hearth
  )> Under(
    IBlockAccessor blocks,
    BlockPos cell,
    PuddlingFrame frame,
    int highest
  ) {
    Vec3i off = Bore(frame);
    for (int down = FootCourse; down <= highest; down += HearthTall) {
      BlockPos at = cell.AddCopy(-off.X, -down, -off.Z);
      Block block = blocks.GetBlock(at);
      if (
        block is BlockStructureFiller
        && blocks.GetBlockEntity(at)
          is BlockEntityStructureFiller { Principal: { } of }
        && of.X == at.X
        && of.Z == at.Z
      ) {
        at = of;
        block = blocks.GetBlock(of);
      }
      if (block is BlockPuddlingHearth hearth && cell.Y - at.Y <= highest)
        yield return (at, hearth);
    }
  }

  /// <summary>The ring of the puddling hearth that holds <paramref name="cell"/>, sought under each cell beside it
  /// that is an open bore.</summary>
  /// <returns>Null when no hearth has the cell in its ring.</returns>
  internal static (
    CourseRing Ring,
    ICourseRingOwner Owner,
    BlockPos Principal
  )? At(IBlockAccessor blocks, BlockPos cell) {
    foreach ((int x, int z) in CourseRing.Round) {
      BlockPos bore = cell.AddCopy(x, 0, z);
      if (!CourseRing.IsOpenBore(blocks.GetBlock(bore)))
        continue;
      foreach (PuddlingFrame frame in Frames())
        foreach (
          (BlockPos principal, BlockPuddlingHearth hearth) in Under(
            blocks,
            bore,
            frame,
            LastCourse
          )
        )
          if (RingAt(blocks, principal, cell) is { } ring)
            return (ring, hearth, principal);
    }
    return null;
  }

  /// <summary>Courses over the foot under a chimney top with its principal at <paramref name="cell"/>, by its
  /// height over the puddling hearth whose bore column it is in.</summary>
  /// <returns>Null when no hearth has the cell in its bore column.</returns>
  internal static int? CoursesUnder(IBlockAccessor blocks, BlockPos cell) {
    foreach (PuddlingFrame frame in Frames())
      foreach (
        (BlockPos principal, BlockPuddlingHearth hearth) in Under(
          blocks,
          cell,
          frame,
          SoughtUnder
        )
      )
        if (PuddlingFrame.Of(hearth) == frame)
          return cell.Y - principal.Y - FootCourse;
    return null;
  }

  /// <summary>The <see cref="ICourseRingOwner.RingAt"/> of the puddling hearth at <paramref name="principal"/>:
  /// the courses from 3 to 16 over it, ending under a chimney top and under the first course that has an upright
  /// flue in the bore, fewer than eight bricks round it and no ironed course over it.</summary>
  internal static CourseRing? RingAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell
  ) {
    CourseRing foot = Foot(blocks, principal);
    int x = cell.X - foot.Bore.X,
      z = cell.Z - foot.Bore.Z;
    if (
      System.Math.Max(System.Math.Abs(x), System.Math.Abs(z)) != 1
      || cell.Y < foot.FootY
      || cell.Y > foot.LastY
    )
      return null;
    int last = foot.FootY - 1;
    while (last < foot.LastY && !Ends(blocks, foot, last + 1))
      last++;
    if (cell.Y > last)
      return null;
    return foot with {
      Bore = new BlockPos(
        foot.Bore.X,
        cell.Y,
        foot.Bore.Z,
        principal.dimension
      ),
      LastY = last,
    };
  }

  /// <summary>The <see cref="ICourseRingOwner.Refusal"/> of the puddling hearth at <paramref name="principal"/>:
  /// a narrow iron only, and one kind of it on the whole ring. A wide iron on the ring sets no kind.</summary>
  internal static string? Refusal(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    CourseIron iron
  ) {
    if (iron is not (CourseIron.SmallBand or CourseIron.ThinHoop))
      return NarrowOnlyCode;
    if (RingAt(blocks, principal, cell) is not { } ring)
      return null;
    CourseIron other =
      iron == CourseIron.SmallBand ? CourseIron.ThinHoop : CourseIron.SmallBand;
    bool held = Enumerable
      .Range(ring.FootY, ring.LastY - ring.FootY + 1)
      .Any(y => ring.Cells(y).Any(p => Narrow(blocks.GetBlock(p)) == other));
    return !held ? null
      : other == CourseIron.ThinHoop ? HoopedCode
      : BandedCode;
  }

  /// <summary>Draws the hooped and banded bricks over the hearth at <paramref name="principal"/> again, by the
  /// ring while the hearth stands and by their neighbours once it is gone; server only.</summary>
  internal static void Redraw(
    IWorldAccessor world,
    BlockPos principal,
    Block hearth
  ) {
    Vec3i off = Bore(PuddlingFrame.Of(hearth));
    BlockPos bore = principal.AddCopy(off.X, FootCourse, off.Z);
    CourseRing ring = new(bore, bore.Y, principal.Y + LastCourse, true);
    for (int y = ring.FootY; y <= ring.LastY; y++)
      foreach (BlockPos at in ring.Cells(y))
        switch (world.BlockAccessor.GetBlock(at)) {
          case BlockHoopedBrick hooped:
            hooped.Settle(world, at);
            break;
          case BlockBandedBrick banded:
            banded.Settle(world, at);
            break;
        }
  }

  /// <summary>Irons every course of the ring over the hearth at <paramref name="principal"/> that takes a narrow
  /// iron, thin hoops unless the ring holds small bands; lays no brick. Server only.</summary>
  internal static void IronBare(IWorldAccessor world, BlockPos principal) {
    IBlockAccessor blocks = world.BlockAccessor;
    CourseRing foot = Foot(blocks, principal);
    for (int y = foot.FootY; y <= foot.LastY; y++) {
      BlockPos at = foot.Cells(y)[0];
      if (RingAt(blocks, principal, at) is not { } ring)
        return;
      CourseIroning.Plan plan = CourseIroning.Plot(
        world,
        ring,
        at,
        CourseIron.ThinHoop
      );
      if (plan.Refusal != null)
        plan = CourseIroning.Plot(world, ring, at, CourseIron.SmallBand);
      foreach ((BlockPos pos, Block ironed) in plan.Swaps) {
        blocks.ExchangeBlock(ironed.BlockId, pos);
        blocks.MarkBlockDirty(pos);
      }
    }
  }

  /// <summary>Every cell the rings over <paramref name="hearth"/> at <paramref name="principal"/> may take, bricks or not.</summary>
  internal static IEnumerable<BlockPos> Cells(BlockPos principal, Block hearth) {
    CourseRing foot = Foot(principal, hearth);
    return Enumerable
      .Range(foot.FootY, foot.LastY - foot.FootY + 1)
      .SelectMany(foot.Cells);
  }

  // The ring at its lowest course, with the highest a chimney can reach.
  private static CourseRing Foot(IBlockAccessor blocks, BlockPos principal) =>
    Foot(principal, blocks.GetBlock(principal));

  private static CourseRing Foot(BlockPos principal, Block hearth) {
    Vec3i off = Bore(PuddlingFrame.Of(hearth));
    BlockPos bore = principal.AddCopy(off.X, FootCourse, off.Z);
    return new(bore, bore.Y, principal.Y + LastCourse, true);
  }

  private static bool Ends(IBlockAccessor blocks, CourseRing ring, int y) =>
    HasTop(blocks, ring, y)
    || (
      BlockBrickFlue.IsUpright(blocks.GetBlock(BoreAt(ring, y)))
      && ring.Cells(y)
        .Count(p => WildcardUtil.Match(_brick, blocks.GetBlock(p).Code)) < 8
      && !IronedOver(blocks, ring, y)
    );

  private static BlockPos BoreAt(CourseRing ring, int y) =>
    ring.Bore.AddCopy(0, y - ring.Bore.Y, 0);

  private static bool HasTop(IBlockAccessor blocks, CourseRing ring, int y) =>
    ring.Cells(y)
      .Append(BoreAt(ring, y))
      .Any(p =>
        blocks.GetBlock(
          blocks.GetBlockEntity(p)
            is BlockEntityStructureFiller { Principal: { } of }
            ? of
            : p
        ) is BlockPuddlingTop
      );

  private static bool IronedOver(IBlockAccessor blocks, CourseRing ring, int y) {
    for (int over = y + 1; over <= ring.LastY; over++) {
      if (HasTop(blocks, ring, over))
        return false;
      if (
        ring.Cells(over).All(p => Narrow(blocks.GetBlock(p)) != CourseIron.None)
      )
        return true;
    }
    return false;
  }

  private static CourseIron Narrow(Block block) =>
    block switch {
      BlockHoopedBrick hooped when HoopedBrick.IsThin(hooped.Kind) =>
        CourseIron.ThinHoop,
      BlockBandedBrick banded when BandedBrick.IsThin(banded.Kind) =>
        CourseIron.SmallBand,
      _ => CourseIron.None,
    };
}
