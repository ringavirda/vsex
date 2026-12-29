using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>Takes and gives back filler cells of a part that stands already, all of them or none.</summary>
public static class FootprintClaims {
  /// <summary>The cells a claim cannot take: not loaded, holding a block the filler cannot replace, or with an
  /// interactable entity in the box the finished part has there. A filler already linked to
  /// <paramref name="pos"/> refuses nothing.</summary>
  /// <param name="world">The world read, on either side; nothing is changed.</param>
  /// <param name="principal">The part's block, whose boxes an entity is tested against.</param>
  /// <param name="pos">The part's principal cell, in world coordinates.</param>
  /// <param name="cells">The cells asked for, at their world positions.</param>
  /// <returns>The refusing positions, in the order of <paramref name="cells"/>; empty when every cell is free.
  /// Every cell not already held is refused when the filler block is not registered.</returns>
  public static List<BlockPos> Refusing(
    IWorldAccessor world,
    Block principal,
    BlockPos pos,
    IReadOnlyList<FillerCell> cells
  ) =>
    [
      .. cells
        .Where(cell =>
          !Holds(world, pos, cell.Pos)
          && (
            world.BlockAccessor.GetChunkAtBlockPos(cell.Pos) == null
            || StructureFillers.RefusingCells(world, [cell]).Count > 0
            || StructureFillers.EntityInTheWay(
              world,
              principal,
              pos,
              [cell],
              built: true
            ) != null
          )
        )
        .Select(cell => cell.Pos),
    ];

  /// <summary>Lays a filler linked to <paramref name="pos"/> in every one of <paramref name="cells"/> when none
  /// refuses, see <see cref="Refusing"/>; a cell already held stays as it is. Server only: a client lays
  /// nothing.</summary>
  /// <param name="world">The world the cells are laid in.</param>
  /// <param name="pos">The part's principal cell, in world coordinates; its block is the one claiming.</param>
  /// <param name="cells">The cells asked for, at their world positions.</param>
  /// <returns>The refusing positions; empty when every cell is now held.</returns>
  public static List<BlockPos> Claim(
    IWorldAccessor world,
    BlockPos pos,
    IReadOnlyList<FillerCell> cells
  ) {
    List<BlockPos> refusing = Refusing(
      world,
      world.BlockAccessor.GetBlock(pos),
      pos,
      cells
    );
    if (refusing.Count == 0)
      StructureFillers.PlaceFillers(
        world,
        pos,
        [.. cells.Where(cell => !Holds(world, pos, cell.Pos))]
      );
    return refusing;
  }

  /// <summary>Clears those of <paramref name="cells"/> that hold a filler linked to <paramref name="pos"/>.
  /// Server only.</summary>
  /// <param name="world">The world the cells are cleared in.</param>
  /// <param name="pos">The part's principal cell, in world coordinates.</param>
  /// <param name="cells">The cells given back, at their world positions.</param>
  public static void Free(
    IWorldAccessor world,
    BlockPos pos,
    IReadOnlyList<FillerCell> cells
  ) => StructureFillers.RemoveFillers(world, pos, cells);

  private static bool Holds(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos cell
  ) =>
    world.BlockAccessor.GetBlockEntity(cell) is BlockEntityStructureFiller be
    && pos.Equals(be.Principal);
}
