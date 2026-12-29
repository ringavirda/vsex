using System;
using ExpandedLib.Industry.Molten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkMolten;

/// <summary>Where a stream's foot stands: on the metal of the receiver under the spout at its current level, or on
/// the floor it falls to. Heights are in voxels (16 to a block), measured from the floor of the cell they are read in.</summary>
internal static class MoltenFeet {
  private const float Voxel = 16f;

  /// <summary>Height of a fill surface drawn as a <see cref="MoltenRenderer"/> draws it: from <paramref name="fillStartVoxels"/>
  /// at no fill up by <paramref name="fillHeightLevels"/> voxels at full.</summary>
  /// <param name="ratio">Fill share; clamped to 0 to 1.</param>
  public static float Surface(
    float fillStartVoxels,
    float fillHeightLevels,
    float ratio
  ) => fillStartVoxels + Math.Clamp(ratio, 0f, 1f) * (fillHeightLevels - 0.01f);

  /// <summary>Height of the metal surface a placed shank ladle, a canal cell or a ladle support's launder holds, in
  /// its own cell.</summary>
  /// <returns>Null when <paramref name="receiver"/> is none of them.</returns>
  public static float? Over(BlockEntity? receiver) =>
    receiver switch {
      BlockEntityShankLadle ladle => ShankLadleSurface.Level(
        ladle.Held,
        ladle.MaxUnitAmount,
        BlockShankLadle.ConstructionOf(ladle.Block)
      ),
      BlockEntityMoltenCanal canal => canal.MetalSurfaceVoxels,
      BlockEntityLadleSupport support => support.SurfaceVoxels,
      _ => null,
    };

  /// <summary>Height of the floor a stream entering <paramref name="from"/> falls to by <see cref="MoltenSpill.FallCell"/>,
  /// measured from the floor of the cell <paramref name="origin"/>.</summary>
  /// <returns>Null when the stream cannot enter <paramref name="from"/>.</returns>
  public static float? Floor(
    IBlockAccessor blocks,
    BlockPos from,
    BlockPos origin
  ) =>
    MoltenSpill.FallCell(blocks, from) is { } cell
      ? (cell.Y - origin.Y) * Voxel
      : null;

  /// <summary>Height of the surface a stream entering <paramref name="from"/> lands on by <see cref="MoltenSpill.CatchCell"/>:
  /// the floor of its landing cell, with the puddle lying there at its current level, measured from the floor of the
  /// cell <paramref name="origin"/>.</summary>
  /// <returns>Null when the stream cannot enter <paramref name="from"/> or its floor loses the metal.</returns>
  public static float? Spill(ICoreAPI api, BlockPos from, BlockPos origin) {
    IBlockAccessor blocks = api.World.BlockAccessor;
    if (MoltenSpill.CatchCell(blocks, from) is not { } cell)
      return null;
    float surface =
      blocks.GetBlockEntity(cell) is not BlockEntityMoltenPuddle puddle ? 0f
      : PuddleShapes.Get(api, 0) is { } entry
        ? PuddleShapes.Bounds(entry.Levels[puddle.Level - 1]).Y2 * Voxel
      : 1f;
    return (cell.Y - origin.Y) * Voxel + surface;
  }
}
