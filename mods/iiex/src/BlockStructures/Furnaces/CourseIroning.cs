using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>What a band or a hoop does to the courses of a <see cref="CourseRing"/> and to lined bricks.</summary>
internal static class CourseIroning {
  /// <summary>The refusal code for a hoop on a course that holds rough clinker it would have to ring, resolved through <c>placefailure-</c>.</summary>
  internal const string ClinkerCode = "iiex-hoop-clinker";

  private const string Clinker = "clinkerrough";

  /// <param name="Swaps">The cells that take another block.</param>
  /// <param name="Parts">The parts that take the iron, one cell and course each.</param>
  /// <param name="Bricks">The filled cells of the ring's course.</param>
  /// <param name="Refusal">Why nothing is laid; null when the course takes the iron, or has nothing to do.</param>
  internal sealed record Plan(
    List<(BlockPos Pos, Block Ironed)> Swaps,
    List<(
      ICourseIron Part,
      BlockPos Cell,
      IReadOnlyList<BlockPos> Course
    )> Parts,
    List<BlockPos> Bricks,
    string? Refusal
  );

  /// <summary>The plan for <paramref name="iron"/> on the course of <paramref name="ring"/> at the height of <paramref name="pos"/>; changes nothing.</summary>
  internal static Plan Plot(
    IWorldAccessor world,
    CourseRing ring,
    BlockPos pos,
    CourseIron iron
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    List<BlockPos> bricks =
    [
      .. ring.Cells(pos.Y).Where(p => blocks.GetBlock(p).BlockId != 0),
    ];
    Plan Refused(string code) => new([], [], bricks, code);
    if (CourseRing.Refusal(blocks, pos, iron) is { } owned)
      return Refused(owned);
    bool hoop = iron is CourseIron.Hoop or CourseIron.ThinHoop;
    bool thin = iron is CourseIron.SmallBand or CourseIron.ThinHoop;
    Plan plan = new([], [], bricks, null);
    string? partRefusal = null;
    foreach (BlockPos at in bricks) {
      if (CourseIrons.At(blocks, at) is { } part) {
        if (plan.Parts.Any(p => p.Course.Contains(at)))
          continue;
        if (part.Asks(at, iron).Refusal is { } refusal)
          partRefusal = refusal;
        else
          plan.Parts.Add((part, at, part.Course(at)));
        continue;
      }
      if (BlockHoopedBrick.IsDoorCell(blocks, at))
        continue;
      Block block = blocks.GetBlock(at);
      if (
        iron == CourseIron.Band
        && BandedPassthrough.BandedOf(
          block,
          BandedPassthrough.SideOf(blocks, at, block, bricks)
        )
          is { } banded
      ) {
        if (world.GetBlock(banded) is { } swapped)
          plan.Swaps.Add((at, swapped));
        continue;
      }
      Block? next = null;
      if (block is BlockBandedBrick { Kind: BandedBrick.Lined } lined) {
        if (hoop && lined.Brick == Clinker)
          return Refused(ClinkerCode);
        BlockPos beyond = at.AddCopy(Lettered(lined));
        if (
          System.Math.Abs(beyond.X - ring.Bore.X) > 1
          || System.Math.Abs(beyond.Z - ring.Bore.Z) > 1
        )
          next = LinedFace(world, lined, hoop);
      } else {
        string? brick = block is BlockHoopedBrick hooped
          ? hoop
          && HoopedBrick.IsPicked(hooped.Kind)
          && HoopedBrick.IsThin(hooped.Kind) == thin
            ? hooped.Brick
            : null
          : BandedBrick.BrickOf(BandedBrick.VanillaPath(block));
        if (brick == null)
          continue;
        if (hoop && brick == Clinker)
          return Refused(ClinkerCode);
        (string kind, string side) = ring.Wears(at, thin);
        next = world.GetBlock(
          new AssetLocation(
            hoop
              ? HoopedBrick.Code(kind, brick, side)
              : BandedBrick.Code(kind, brick, side)
          )
        );
      }
      if (next != null && next.BlockId != block.BlockId)
        plan.Swaps.Add((at, next));
    }
    return plan.Swaps.Count == 0 && plan.Parts.Count == 0
      ? plan with {
        Refusal = partRefusal,
      }
      : plan;
  }

  /// <summary>The side of a lined brick its code names, where a band or hoop would lie.</summary>
  internal static BlockFacing Lettered(Block lined) =>
    BlockFacing.FromFirstLetter(lined.LastCodePart());

  /// <summary>The ironed form of a <see cref="BandedBrick.Lined"/> brick: the same brick and side in the hooped or banded family.</summary>
  internal static Block? LinedFace(
    IWorldAccessor world,
    BlockBandedBrick lined,
    bool hoop
  ) =>
    world.GetBlock(
      new AssetLocation(
        hoop
          ? HoopedBrick.Code(
            HoopedBrick.LinedFace,
            lined.Brick,
            lined.LastCodePart()
          )
          : BandedBrick.Code(
            BandedBrick.LinedFace,
            lined.Brick,
            lined.LastCodePart()
          )
      )
    );
}
