using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>Lays a run of level flues without naming the form of each: the forms a player would pick to join them.</summary>
internal static class FlueJoining {
  private const int MostOpenings = 3;

  /// <summary>Puts the level flue in <paramref name="pos"/>, those beside it and every one beside a flue so changed in the form that
  /// joins its neighbours. A flue with nothing to join keeps its form, and one with four neighbours joins three.</summary>
  internal static void Join(TestWorld world, BlockPos pos) {
    var open = new Queue<BlockPos>([pos, .. Beside(pos)]);
    while (open.TryDequeue(out BlockPos? at)) {
      if (
        world.GetBlock(at) is not BlockBrickFlue flue
        || !IsLevel(flue)
        || !Beside(at).All(p => FlueOpenings.IsLoaded(world.Accessor, p))
      )
        continue;
      string form = FormAt(world.Accessor, at, flue);
      if (form == flue.Variant["orientation"])
        continue;
      world.Place(
        at,
        world.World.GetBlock(
          new AssetLocation(
            $"iiex:flue-{TypeOf(form)}-{flue.Variant["brick"]}-{form}"
          )
        ) ?? throw new ArgumentException(form)
      );
      foreach (BlockPos beside in Beside(at))
        open.Enqueue(beside);
    }
  }

  private static IEnumerable<BlockPos> Beside(BlockPos pos) =>
    BlockFacing.HORIZONTALS.Select(f => pos.AddCopy(f));

  private static bool IsLevel(BlockBrickFlue flue) =>
    !flue.OpensTo(BlockFacing.UP) && !flue.OpensTo(BlockFacing.DOWN);

  private static string FormAt(
    IBlockAccessor blocks,
    BlockPos pos,
    BlockBrickFlue flue
  ) {
    BlockFacing[] joined =
    [
      .. BlockFacing
        .HORIZONTALS.Where(f => Joins(blocks, pos, f, flue))
        .OrderByDescending(flue.OpensTo)
        .Take(MostOpenings),
    ];
    string current = flue.Variant["orientation"];
    if (joined.Length == 0 && !flue.IsJunction)
      return current;
    if (joined.Length < 2) {
      BlockFacing first =
        joined.FirstOrDefault() ?? BlockFacing.HORIZONTALS.First(flue.OpensTo);
      joined = [first, first.Opposite];
    }
    return BrickFlueDefinitions
      .Straights.Concat(BrickFlueDefinitions.Junctions)
      .First(o =>
        o.Length == joined.Length && joined.All(f => o.Contains(f.Code[0]))
      );
  }

  private static string TypeOf(string form) =>
    BrickFlueDefinitions.Straights.Contains(form)
      ? BrickFlueDefinitions.Straight
      : BrickFlueDefinitions.Junction;

  private static bool Joins(
    IBlockAccessor blocks,
    BlockPos pos,
    BlockFacing face,
    BlockBrickFlue flue
  ) {
    BlockPos beside = pos.AddCopy(face);
    BlockFacing back = face.Opposite;
    if (blocks.GetBlock(beside) is BlockBrickFlue other)
      return IsLevel(other)
        && (
          other.OpensTo(back)
          || other.Variant["orientation"].Length < MostOpenings
        );
    return FlueOpenings.At(blocks, beside, back) is { } opening
      && flue.Fits(opening);
  }
}
