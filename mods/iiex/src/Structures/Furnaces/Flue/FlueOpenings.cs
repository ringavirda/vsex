using System;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Flue;

/// <summary>Finds the openings brick flues join, whichever structure they belong to.</summary>
public static class FlueOpenings {
  /// <summary>How many cells over its principal's level a chimney's open column still answers a flue.</summary>
  public const int ColumnReach = 2;

  /// <summary>The opening on side <paramref name="face"/> of <paramref name="cell"/>.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  /// <param name="cell">Any cell; a filler cell answers through its principal, an air cell through an
  /// <see cref="IFlueAnswer"/> beside it at its level or up to <see cref="ColumnReach"/> under.</param>
  /// <param name="face">The side of <paramref name="cell"/> the flue would stand on.</param>
  /// <returns>The opening; null when the cell has none there.</returns>
  public static FlueOpening? At(
    IBlockAccessor blocks,
    BlockPos cell,
    BlockFacing face
  ) {
    if (blocks.GetBlock(cell).BlockId != 0) {
      BlockPos principal = PrincipalOf(blocks, cell);
      return (blocks.GetBlock(principal) as IFlueAnswer)?.FlueOpeningAt(
        blocks,
        principal,
        cell,
        face
      );
    }
    for (int down = 0; down <= ColumnReach; down++)
      foreach (BlockFacing side in BlockFacing.HORIZONTALS) {
        BlockPos beside = Beside(cell, side, down);
        if (
          blocks.GetBlock(beside) is IFlueAnswer answer
          && answer.FlueOpeningAt(blocks, beside.Copy(), cell, face)
            is { } opening
        )
          return opening;
      }
    return null;
  }

  // Whether every chunk At reads for `cell` is loaded.
  internal static bool IsLoaded(IBlockAccessor blocks, BlockPos cell) {
    if (
      blocks.GetChunkAtBlockPos(cell) == null
      || blocks.GetChunkAtBlockPos(PrincipalOf(blocks, cell)) == null
    )
      return false;
    if (blocks.GetBlock(cell).BlockId != 0)
      return true;
    foreach (BlockFacing side in BlockFacing.HORIZONTALS)
      if (
        blocks.GetChunkAtBlockPos(Beside(cell, side, 0)) == null
        || blocks.GetChunkAtBlockPos(Beside(cell, side, ColumnReach)) == null
      )
        return false;
    return true;
  }

  [ThreadStatic]
  private static BlockPos? _beside;

  // One position a thread, good until the next call.
  private static BlockPos Beside(BlockPos cell, BlockFacing side, int down) {
    BlockPos at = _beside ??= new BlockPos(cell.dimension);
    at.dimension = cell.dimension;
    return at.Set(
      cell.X + side.Normali.X,
      cell.Y - down,
      cell.Z + side.Normali.Z
    );
  }

  private static BlockPos PrincipalOf(IBlockAccessor blocks, BlockPos cell) =>
    blocks.GetBlockEntity(cell)
      is BlockEntityStructureFiller { Principal: { } principal }
      ? principal
      : cell;
}
